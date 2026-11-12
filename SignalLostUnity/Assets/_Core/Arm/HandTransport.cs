using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.WebSockets;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace SignalLost.Core.Arm
{
    [DefaultExecutionOrder(-90)]
    public sealed class HandTransport : MonoBehaviour
    {
        [SerializeField] private bool openConsoleOnStart = true;
        [SerializeField] private string chromePath = "";
        [SerializeField] private int handHz = 30;
        [SerializeField] private bool debugOverlay = true;
        public static HandTransport Instance { get; private set; }
        public bool Online => active != null;
        public HandPointData[] Hands { get; private set; } = Array.Empty<HandPointData>();
        public HandCameraData Camera { get; private set; } = new();
        public float LastFrameAt { get; private set; } = float.NegativeInfinity;
        public bool Fresh => Online && Time.unscaledTime - LastFrameAt < 0.25f;
        public string Status { get; private set; } = "等待手势控制台";
        public int FramesReceived { get; private set; }
        private readonly Dictionary<int, Session> sessions = new();
        private Session active;
        private float summaryAt;
        private int frameBurst;
        private sealed class Session { public int Id; public long Outgoing, Incoming; public float HeardAt; public bool Ready, Rejected; }
        private SocketServer Server => Terminal.Instance == null ? null : Terminal.Instance.Transport;

        private void Awake()
        {
            if (Instance != null && Instance != this) { enabled = false; return; }
            Instance = this;
        }
        private void Start()
        {
            if (openConsoleOnStart && Environment.GetEnvironmentVariable("SIGNALLOST_AUTOMATION") != "1") OpenConsole(false);
        }
        private void OnDestroy() { if (Instance == this) Instance = null; }
        private void Update()
        {
            var server = Server;
            if (server == null) return;
            while (server.HandEvents.TryDequeue(out var e)) Handle(e);
            foreach (var s in sessions.Values)
                if (Time.unscaledTime - s.HeardAt > Protocol.TimeoutSeconds)
                { s.HeardAt = float.MaxValue; server.Abort(s.Id); }
            if (Time.unscaledTime - summaryAt >= 1f)
            {
                if (frameBurst > 0) Debug.Log($"[HAND] ← hand ×{frameBurst}/s · {Hands.Length} hands");
                frameBurst = 0;
                summaryAt = Time.unscaledTime;
            }
        }
        private void Handle(SocketServer.Event e)
        {
            if (e.Kind == SocketServer.EventKind.Opened)
            {
                var s = new Session { Id = e.Connection, HeardAt = Time.unscaledTime };
                sessions[s.Id] = s;
                if (!e.Local) Reject(s, ErrorCode.NotLocal, "手势端只接受本机连接");
            }
            else if (e.Kind == SocketServer.EventKind.Closed)
            {
                if (sessions.Remove(e.Connection, out var closed) && closed == active)
                { active = null; Hands = Array.Empty<HandPointData>(); Status = "手势端未连接"; }
            }
            else if (e.Kind == SocketServer.EventKind.Text && sessions.TryGetValue(e.Connection, out var s) && !s.Rejected)
            {
                s.HeardAt = Time.unscaledTime;
                try
                {
                    var message = JObject.Parse(e.Text);
                    if (message["t"]?.Type != JTokenType.String || message["s"]?.Type != JTokenType.Integer || message["d"] is not JObject d) return;
                    var sequence = (long)message["s"];
                    if (sequence <= s.Incoming) return;
                    s.Incoming = sequence;
                    var type = (string)message["t"];
                    if (!s.Ready)
                    {
                        if (type != MsgType.Hello) return;
                        var hello = d.ToObject<HandHelloData>(Protocol.Serializer);
                        if (hello == null || hello.Proto != Protocol.Version || hello.Client != "hand" || hello.Camera == null || hello.Camera.W <= 0 || hello.Camera.H <= 0)
                        { Reject(s, "badProto", "手势协议或摄像头信息不兼容"); return; }
                        if (active != null && active != s) Reject(active, ErrorCode.Replaced, "已被新的手势控制台替代");
                        active = s;
                        s.Ready = true;
                        Camera = hello.Camera;
                        Hands = Array.Empty<HandPointData>();
                        LastFrameAt = float.NegativeInfinity;
                        Status = "手势端已连接";
                        Send(s, MsgType.Welcome, new HandWelcomeData { HandHz = handHz });
                        Send(s, MsgType.Config, new HandConfigData { HandHz = handHz, Debug = debugOverlay });
                        return;
                    }
                    if (s != active) return;
                    if (type == MsgType.Ping) Send(s, MsgType.Pong, new PongData { T = d.Value<long>("t") });
                    else if (type == MsgType.Hand)
                    {
                        var frame = d.ToObject<HandFrameData>(Protocol.Serializer);
                        if (frame?.Hands == null || frame.Hands.Length > 2) return;
                        foreach (var hand in frame.Hands)
                            if (hand == null || !hand.IsFinite || hand.X < 0 || hand.X > 1 || hand.Y < 0 || hand.Y > 1 || hand.Size <= 0 || hand.Size > 1 || hand.Pinch < 0 || hand.Pinch > 1 || hand.Grip < 0 || hand.Grip > 1 || Mathf.Abs(hand.Roll) > Mathf.PI + 0.001f) return;
                        Hands = frame.Hands;
                        LastFrameAt = Time.unscaledTime;
                        FramesReceived++;
                        frameBurst++;
                        Status = Hands.Length == 0 ? "未检测到手" : "手势跟踪中";
                    }
                }
                catch (Exception ex) when (ex is JsonException || ex is FormatException || ex is OverflowException || ex is InvalidCastException)
                { Debug.LogWarning("[HAND] 忽略无效消息：" + ex.GetType().Name); }
            }
        }
        private void Send(Session s, string type, object data)
        {
            var packet = new JObject { ["t"] = type, ["s"] = ++s.Outgoing, ["d"] = JToken.FromObject(data, Protocol.Serializer) };
            Server?.Send(s.Id, packet.ToString(Formatting.None));
        }
        private void Reject(Session s, string code, string message)
        {
            s.Rejected = true;
            Send(s, MsgType.Error, new ErrorData { Code = code, Msg = message });
            Server?.Close(s.Id, WebSocketCloseStatus.PolicyViolation, code);
            if (active == s) { active = null; Hands = Array.Empty<HandPointData>(); }
        }
        public void OpenConsole(bool simulate)
        {
            var port = Terminal.Instance == null ? Protocol.DefaultPort : Terminal.Instance.Port;
            var url = $"http://localhost:{port}/hand/" + (simulate ? "?sim=mouse" : "");
            var candidates = new[] { chromePath,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google/Chrome/Application/chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google/Chrome/Application/chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google/Chrome/Application/chrome.exe") };
            foreach (var candidate in candidates)
                if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
                {
                    var profile = Path.Combine(Application.persistentDataPath, "HandConsoleChrome");
                    Directory.CreateDirectory(profile);
                    // 用 ShellExecute 启动：UseShellExecute = false 时 Chrome 会继承 Unity 的句柄，包括正在监听的端口，
                    // 控制台窗口开着时端口一直被占，停 Play 甚至关掉 Unity 后再进 Play 都会报端口被占用
                    Process.Start(new ProcessStartInfo(candidate,
                        $"--app=\"{url}\" --user-data-dir=\"{profile}\" --disable-backgrounding-occluded-windows --disable-renderer-backgrounding --disable-background-timer-throttling") { UseShellExecute = true });
                    return;
                }
            Status = "请在 Chrome 打开 " + url;
            Application.OpenURL(url);
        }
    }
}
