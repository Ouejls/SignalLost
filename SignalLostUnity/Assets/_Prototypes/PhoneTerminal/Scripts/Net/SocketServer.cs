// 最小的 WebSocket 服务器：TcpListener 接连接，自己完成 HTTP 升级握手，帧的收发交给 .NET 的 WebSocket.CreateFromStream。
//
// 全部在后台线程运行，不调用任何 Unity API：收到的连接、消息、断开都放进 Events 队列，由 Terminal 在 Update() 里取出处理。
// 这一层只管传输，不懂协议内容；握手校验、单连接、心跳都在 Terminal 里做。

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SignalLost.Prototypes.PhoneTerminal
{
    public sealed class SocketServer : IDisposable
    {
        public enum EventKind
        {
            Opened,
            Text,
            /// <summary>二进制帧：协议只用文本帧，由上层警告并忽略</summary>
            Binary,
            Closed,
            /// <summary>服务器自身出错（例如端口被占用），Text 为说明</summary>
            ServerError,
        }

        public readonly struct Event
        {
            public readonly EventKind Kind;
            public readonly int Connection;
            /// <summary>Opened：对方地址；Text：消息内容；Closed、ServerError：原因</summary>
            public readonly string Text;
            public readonly string Route;
            public readonly bool Local;

            public Event(EventKind kind, int connection, string text, string route = null, bool local = true)
            {
                Kind = kind;
                Connection = connection;
                Text = text;
                Route = route;
                Local = local;
            }
        }

        private const string Guid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
        private const int MaxHeaderBytes = 8192;
        private const int HandshakeTimeoutMs = 5000;
        /// <summary>发出 close 帧后等对方回应的时间，超时直接断开</summary>
        private const int CloseTimeoutMs = 2000;

        public readonly ConcurrentQueue<Event> Events = new();
        public readonly ConcurrentQueue<Event> HandEvents = new();

        private readonly string path;
        private readonly string handRoot;
        private readonly ConcurrentDictionary<int, Connection> connections = new();
        private readonly CancellationTokenSource stopping = new();
        private TcpListener listener;
        private int nextId;

        public SocketServer(string path, string handRoot = null)
        {
            this.path = path;
            this.handRoot = string.IsNullOrEmpty(handRoot) ? null : System.IO.Path.GetFullPath(handRoot);
        }

        private void Queue(Event e) => (e.Route == Protocol.HandPath ? HandEvents : Events).Enqueue(e);

        /// <summary>开始监听所有网卡。端口被占用时抛 SocketException</summary>
        public void Start(int port)
        {
            listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            Task.Run(AcceptLoop);
        }

        /// <summary>排队发送一条文本消息；连接不存在或已关闭时忽略</summary>
        public void Send(int connection, string text)
        {
            if (connections.TryGetValue(connection, out var c)) c.Enqueue(new Outgoing(text));
        }

        /// <summary>正常关闭：已排队的消息先发完，再发 close 帧</summary>
        public void Close(int connection, WebSocketCloseStatus status, string reason)
        {
            if (connections.TryGetValue(connection, out var c)) c.Enqueue(new Outgoing(status, reason));
        }

        /// <summary>立即断开，不走关闭握手（用于超时）</summary>
        public void Abort(int connection)
        {
            if (connections.TryGetValue(connection, out var c)) c.Abort();
        }

        public void Dispose()
        {
            stopping.Cancel();
            try
            {
                listener?.Stop();
            }
            catch (SocketException)
            {
                // 已经停止
            }
            foreach (var c in connections.Values) c.Abort();
        }

        private async Task AcceptLoop()
        {
            while (!stopping.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                }
                catch (Exception e) when (e is ObjectDisposedException || e is SocketException || e is InvalidOperationException)
                {
                    // listener.Stop() 之后 Accept 会抛异常，正常退出
                    if (!stopping.IsCancellationRequested) Events.Enqueue(new Event(EventKind.ServerError, 0, e.Message));
                    return;
                }
                var id = Interlocked.Increment(ref nextId);
                _ = Task.Run(() => Serve(id, client));
            }
        }

        private async Task Serve(int id, TcpClient client)
        {
            Connection connection = null;
            var route = path;
            var local = client.Client.RemoteEndPoint is IPEndPoint endpoint && IPAddress.IsLoopback(endpoint.Address);
            try
            {
                client.NoDelay = true;
                var stream = client.GetStream();
                if (!Upgrade(stream, local, out route)) return;
                var socket = WebSocket.CreateFromStream(stream, isServer: true, subProtocol: null, keepAliveInterval: TimeSpan.Zero);
                connection = new Connection(socket, client);
                connections[id] = connection;
                Queue(new Event(EventKind.Opened, id, client.Client.RemoteEndPoint?.ToString() ?? "?", route, local));
                var sending = Task.Run(() => connection.SendLoop(stopping.Token));
                await ReceiveLoop(id, socket, route, local).ConfigureAwait(false);
                connection.ReceiveDone.TrySetResult(true);
                Queue(new Event(EventKind.Closed, id, CloseReason(socket), route, local));
                // 对方先发了 close：回一个 close 帧完成关闭握手（排在已排队的消息之后）。
                // 不看 socket.State：Mono 上发完 close 后状态不一定马上变成 Closed，所以自己记有没有发过
                if (!connection.CloseSent)
                {
                    connection.Enqueue(new Outgoing(WebSocketCloseStatus.NormalClosure, ""));
                    await Task.WhenAny(sending, Task.Delay(CloseTimeoutMs)).ConfigureAwait(false);
                }
            }
            catch (Exception e)
            {
                if (connection != null) Queue(new Event(EventKind.Closed, id, e.Message, route, local));
            }
            finally
            {
                connections.TryRemove(id, out _);
                connection?.ReceiveDone.TrySetResult(true);
                connection?.Abort();
                client.Close();
            }
        }

        private async Task ReceiveLoop(int id, WebSocket socket, string route, bool local)
        {
            var buffer = new byte[8192];
            using var message = new MemoryStream();
            while (socket.State == WebSocketState.Open || socket.State == WebSocketState.CloseSent)
            {
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), stopping.Token).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close) return;
                message.Write(buffer, 0, result.Count);
                if (!result.EndOfMessage) continue;
                if (result.MessageType == WebSocketMessageType.Text)
                    Queue(new Event(EventKind.Text, id, Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length), route, local));
                else
                    Queue(new Event(EventKind.Binary, id, null, route, local));
                message.SetLength(0);
            }
        }

        private static string CloseReason(WebSocket socket)
        {
            if (socket.CloseStatus is { } status)
                return string.IsNullOrEmpty(socket.CloseStatusDescription) ? $"{(int)status}" : $"{(int)status} {socket.CloseStatusDescription}";
            return "连接中断";
        }

        /// <summary>读 HTTP 升级请求并回 101；路径或请求不对时回 404 / 400 并返回 false</summary>
        private bool Upgrade(NetworkStream stream, bool local, out string route)
        {
            route = path;
            stream.ReadTimeout = HandshakeTimeoutMs;
            var header = ReadHeader(stream);
            if (header == null) return false;

            var lines = header.Split(new[] { "\r\n" }, StringSplitOptions.None);
            var request = lines[0].Split(' ');
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 1; i < lines.Length; i++)
            {
                var colon = lines[i].IndexOf(':');
                if (colon > 0) headers[lines[i].Substring(0, colon).Trim()] = lines[i].Substring(colon + 1).Trim();
            }

            var target = request.Length >= 2 ? request[1].Split('?')[0] : "";
            var isHand = handRoot != null && (target == Protocol.HandPath || target.StartsWith(Protocol.HandPath + "/", StringComparison.Ordinal));
            var upgrading = headers.TryGetValue("Upgrade", out var requestedUpgrade) && requestedUpgrade.Equals("websocket", StringComparison.OrdinalIgnoreCase);
            if (isHand && !upgrading && request[0] == "GET")
            {
                ServeHandFile(stream, target, local);
                return false;
            }
            if (request[0] != "GET" || (target != path && !(isHand && target == Protocol.HandPath)))
            {
                Respond(stream, "404 Not Found");
                return false;
            }
            route = target;
            if (!headers.TryGetValue("Upgrade", out var upgrade) || !upgrade.Equals("websocket", StringComparison.OrdinalIgnoreCase)
                || !headers.TryGetValue("Sec-WebSocket-Key", out var key))
            {
                Respond(stream, "400 Bad Request");
                return false;
            }

            string accept;
            using (var sha1 = SHA1.Create())
                accept = Convert.ToBase64String(sha1.ComputeHash(Encoding.ASCII.GetBytes(key + Guid)));
            Respond(stream, "101 Switching Protocols", $"Upgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n");
            stream.ReadTimeout = Timeout.Infinite;
            return true;
        }

        // The hand console is local-only. Phone WebSocket handling remains on /terminal.
        private void ServeHandFile(NetworkStream stream, string target, bool local)
        {
            if (!local) { Respond(stream, "403 Forbidden"); return; }
            if (target == Protocol.HandPath)
            {
                Respond(stream, "301 Moved Permanently", "Location: /hand/\r\n");
                return;
            }
            try
            {
                var relative = Uri.UnescapeDataString(target.Substring(Protocol.HandPath.Length + 1));
                if (relative.Length == 0) relative = "index.html";
                var filename = System.IO.Path.GetFullPath(System.IO.Path.Combine(handRoot, relative.Replace('/', System.IO.Path.DirectorySeparatorChar)));
                var prefix = handRoot.TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
                if (!filename.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || filename.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                { Respond(stream, "403 Forbidden"); return; }
                if (!File.Exists(filename)) { Respond(stream, "404 Not Found"); return; }
                var mime = System.IO.Path.GetExtension(filename).ToLowerInvariant() switch
                {
                    ".html" => "text/html; charset=utf-8", ".js" => "text/javascript; charset=utf-8",
                    ".css" => "text/css; charset=utf-8", ".json" => "application/json", ".wasm" => "application/wasm",
                    ".png" => "image/png", ".svg" => "image/svg+xml", _ => "application/octet-stream",
                };
                using var file = File.OpenRead(filename);
                var head = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: {mime}\r\nContent-Length: {file.Length}\r\nCache-Control: no-cache\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n");
                stream.Write(head, 0, head.Length);
                file.CopyTo(stream);
            }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is UnauthorizedAccessException)
            { Respond(stream, "404 Not Found"); }
        }

        /// <summary>逐字节读到空行，避免把握手之后的帧数据读走</summary>
        private static string ReadHeader(NetworkStream stream)
        {
            var bytes = new List<byte>(512);
            while (bytes.Count < MaxHeaderBytes)
            {
                int b;
                try
                {
                    b = stream.ReadByte();
                }
                catch (IOException)
                {
                    return null;
                }
                if (b < 0) return null;
                bytes.Add((byte)b);
                var n = bytes.Count;
                if (n >= 4 && bytes[n - 4] == '\r' && bytes[n - 3] == '\n' && bytes[n - 2] == '\r' && bytes[n - 1] == '\n')
                    return Encoding.ASCII.GetString(bytes.ToArray(), 0, n - 4);
            }
            return null;
        }

        private static void Respond(NetworkStream stream, string status, string headers = "")
        {
            var extra = status.StartsWith("101") ? "" : "Content-Length: 0\r\nConnection: close\r\n";
            var bytes = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\n{headers}{extra}\r\n");
            stream.Write(bytes, 0, bytes.Length);
        }

        private readonly struct Outgoing
        {
            public readonly string Text;
            public readonly WebSocketCloseStatus? Close;
            public readonly string Reason;

            public Outgoing(string text)
            {
                Text = text;
                Close = null;
                Reason = null;
            }

            public Outgoing(WebSocketCloseStatus close, string reason)
            {
                Text = null;
                Close = close;
                Reason = reason;
            }
        }

        /// <summary>一条连接。WebSocket 同一时间只允许一个发送，所以所有发送排队，由 SendLoop 逐条发出</summary>
        private sealed class Connection
        {
            private readonly WebSocket socket;
            private readonly TcpClient client;
            private readonly BlockingCollection<Outgoing> outgoing = new();

            /// <summary>接收循环结束（收到 close 或连接断开）</summary>
            public readonly TaskCompletionSource<bool> ReceiveDone = new(TaskCreationOptions.RunContinuationsAsynchronously);
            /// <summary>我们这边已经发出 close 帧</summary>
            public volatile bool CloseSent;

            public Connection(WebSocket socket, TcpClient client)
            {
                this.socket = socket;
                this.client = client;
            }

            public void Enqueue(Outgoing item)
            {
                try
                {
                    outgoing.Add(item);
                }
                catch (InvalidOperationException)
                {
                    // 已经关闭
                }
            }

            public async Task SendLoop(CancellationToken stopping)
            {
                try
                {
                    foreach (var item in outgoing.GetConsumingEnumerable(stopping))
                    {
                        if (item.Close is { } status)
                        {
                            outgoing.CompleteAdding();
                            CloseSent = true;
                            await socket.CloseOutputAsync(status, item.Reason, stopping).ConfigureAwait(false);
                            // 我们先关时等对方回 close（接收那一侧结束），超时就直接断开；对方先关时接收那一侧已经结束
                            await Task.WhenAny(ReceiveDone.Task, Task.Delay(CloseTimeoutMs, stopping)).ConfigureAwait(false);
                            Abort();
                            return;
                        }
                        var bytes = Encoding.UTF8.GetBytes(item.Text);
                        await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, stopping).ConfigureAwait(false);
                    }
                }
                catch (Exception)
                {
                    // 连接已断开或服务器在停止；接收那一侧会报告关闭
                    Abort();
                }
            }

            public void Abort()
            {
                outgoing.CompleteAdding();
                socket.Abort();
                client.Close();
            }
        }
    }
}
