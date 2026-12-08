using static SignalLost.Core.UI.ExhibitLanguage;
// 手机终端：WebSocket 服务器 + 协议处理。场景里放一个，关卡代码通过静态方法和事件使用：
//
//   Terminal.Connected += () => { Terminal.Screen(...); Terminal.Set(...); };   // 握手成功（含重连）后发完整状态
//   Terminal.MotionReceived += m => ...;                                        // 原始读数，换算见 PhoneAttitude
//   Terminal.InputReceived += i => { if (i.Widget == "valve2" && i.IsPress) ... };
//   Terminal.Vibrate(VibratePreset.Confirm);
//
// 网络在后台线程（SocketServer），消息在 Update() 里取出处理，所以事件都在主线程触发，可以直接用 Unity API。
// 单玩家：同一时间只有一台手机，新连接握手成功后顶替旧连接。

using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net.Sockets;
using System.Net.WebSockets;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SignalLost.Prototypes.PhoneTerminal
{
    [DefaultExecutionOrder(-100)]
    public sealed class Terminal : MonoBehaviour
    {
        // 去掉容易看错的 0 O 1 I
        private const string CodeChars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        private const int MaxDetail = 160;
        private const int HistorySize = 20;

        [SerializeField] private int port = Protocol.DefaultPort;
        [Tooltip("固定 4 位配对码（字母或数字），方便反复测试；留空则每次启动随机生成")]
        [SerializeField] private string fixedCode = "";
        [Tooltip("二维码和屏幕上显示的 IP；留空自动选择局域网 IPv4。手机走 USB（adb reverse）时填 127.0.0.1")]
        [SerializeField] private string hostOverride = "";
        [Tooltip("握手时告诉手机的 motion 频率，0 为不发")]
        [SerializeField] private int motionHz = 30;
        [SerializeField] private int touchHz = 30;
        [Tooltip("第一关的本机手势连接和控制台；手机协议不受影响")]
        [SerializeField] private bool enableHandEndpoint;

        public static Terminal Instance { get; private set; }

        /// <summary>握手成功（包括断线重连后）。在这里发 screen 和全量 set：手机不记任何状态</summary>
        public static event Action Connected;
        /// <summary>在线的终端断开，参数为原因</summary>
        public static event Action<string> Disconnected;
        public static event Action<MotionData> MotionReceived;
        public static event Action<TouchData> TouchReceived;
        public static event Action<InputData> InputReceived;
        /// <summary>true：手机切到后台；false：回到前台</summary>
        public static event Action<bool> LifecycleChanged;

        public static bool IsOnline => Instance != null && Instance.active != null;
        public SocketServer Transport => server;
        public bool HandEndpointEnabled => enableHandEndpoint;

        /// <summary>二维码里的地址，例如 192.168.1.23</summary>
        public string Host { get; private set; }
        public int Port => port;
        public string Code { get; private set; }
        public string ConnectUrl => Protocol.ConnectUrl(Host, port, Code);
        /// <summary>其他可能的地址（多网卡时显示出来备用）</summary>
        public IReadOnlyList<LanAddress.Candidate> OtherAddresses { get; private set; } = Array.Empty<LanAddress.Candidate>();
        /// <summary>服务器没能启动时的原因</summary>
        public string ServerError { get; private set; }
        /// <summary>在线终端的 hello（设备型号、屏幕等），离线为 null</summary>
        public HelloData Device => active?.Hello;
        public bool PhoneInBackground { get; private set; }
        /// <summary>最近一秒收到的 motion 条数</summary>
        public int MotionRate { get; private set; }
        /// <summary>最近收发的消息（不含高频的 motion、touch 移动和心跳），新的在前</summary>
        public IReadOnlyList<string> History => history;

        private readonly Dictionary<int, Session> sessions = new();
        private readonly List<string> history = new();
        private SocketServer server;
        private Session active;
        private bool persistentSession;
        private int refreshAfterFrame = -1;
        private float summaryAt;
        private (int count, long lastS, MotionData last) motionBurst;
        private (int count, long lastS, TouchData last) touchBurst;
        /// <summary>不逐条打日志的发送：摘要名 → 这一秒的条数、最后一条的序号和内容</summary>
        private readonly Dictionary<string, (int count, long s, JToken d)> quietSends = new();

        private sealed class Session
        {
            public int Id;
            public string Remote;
            public bool Ready;
            public long Seq;
            public float LastHeard;
            public HelloData Hello;
            public readonly HashSet<string> Warned = new();
        }

        // ---------------------------------------------------------------------
        // 发送：关卡代码只用这些方法，不直接拼 JSON
        // ---------------------------------------------------------------------

        /// <summary>整屏替换手机界面</summary>
        public static void Screen(ScreenData screen)
        {
            screen.Lang = IsEnglish ? "en" : "zh";
            Send(MsgType.Screen, screen);
        }

        /// <summary>
        /// 控件 id → 新值；值是普通数字、字符串或布尔时更新 value，是对象时当作属性补丁。调用方自己控制频率（最多 15Hz）。
        /// summary 不为空时不逐条打日志，每秒合并成一条摘要（用于高频的读数回显）
        /// </summary>
        public static void Set(IDictionary<string, object> values, string summary = null) => Send(MsgType.Set, values, summary);

        public static void Set(string id, object value) => Set(new Dictionary<string, object> { [id] = value });

        public static void Vibrate(string preset, int prio = 1) => Send(MsgType.Vibrate, new VibrateData { Preset = preset, Prio = prio });

        public static void Vibrate(VibrateData vibrate) => Send(MsgType.Vibrate, vibrate);

        public static void StopVibration() => Send(MsgType.Vibrate, new VibrateData { Stop = true });

        public static void Fx(string kind, int ms) => Send(MsgType.Fx, new FxData { Kind = kind, Ms = ms });

        /// <summary>改 motion / touch 频率，例如不需要姿态数据时把 motionHz 设为 0</summary>
        public static void Config(ConfigData config)
        {
            if (Instance == null) return;
            if (config.MotionHz is { } m) Instance.motionHz = m;
            if (config.TouchHz is { } t) Instance.touchHz = t;
            Send(MsgType.Config, config);
        }

        /// <summary>发给在线的终端；离线时丢弃（重连后由 Connected 重发完整状态）</summary>
        private static void Send(string t, object d, string summary = null)
        {
            var self = Instance;
            if (self == null || self.active == null) return;
            self.SendTo(self.active, t, d, summary);
        }

        // ---------------------------------------------------------------------
        // 生命周期
        // ---------------------------------------------------------------------

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                if (Instance.persistentSession) { enabled = false; Destroy(this); return; }
                Debug.LogWarning("[PC] 场景里有多个 Terminal，多余的已禁用");
                enabled = false;
                return;
            }
            Instance = this;
            // 玩家拿起手机时游戏窗口常常不在前台；不在后台运行的话心跳停掉，手机 6 秒后就判定断线
            Application.runInBackground = true;
            Code = PairingCode();
            var candidates = LanAddress.Find();
            Host = string.IsNullOrWhiteSpace(hostOverride) ? candidates.FirstOrDefault().Address : hostOverride.Trim();
            OtherAddresses = candidates.Where(c => c.Address != Host).ToList();

            server = new SocketServer(Protocol.Path, enableHandEndpoint ? Path.Combine(Application.streamingAssetsPath, "hand") : null);
            try
            {
                server.Start(port);
            }
            catch (SocketException e)
            {
                ServerError = e.SocketErrorCode == SocketError.AddressAlreadyInUse
                    ? string.Format(Local("端口 {0} 已被占用（是不是 mock-pc 还开着？）"), port)
                    : string.Format(Local("服务器启动失败：{0}"), e.Message);
                Debug.LogError($"[PC] {ServerError}");
                return;
            }
            Debug.Log($"[PC] WebSocket 服务已启动：ws://0.0.0.0:{port}{Protocol.Path}\n" +
                      $"{(Host == null ? "没有找到局域网 IPv4，真机无法连接" : ConnectUrl)}\n" +
                      $"IP {Host ?? "（无）"}  端口 {port}  配对码 {Code}" +
                      (OtherAddresses.Count > 0 ? $"\n其他网卡：{string.Join("，", OtherAddresses.Select(c => $"{c.Address}（{c.Name}）"))}" : ""));
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            SceneManager.sceneLoaded -= AfterSceneLoaded;
            server?.Dispose();
            server = null;
            Instance = null;
            Debug.Log("[PC] WebSocket 服务已停止");
        }

        private void Update()
        {
            if (server == null) return;
            if (refreshAfterFrame >= 0 && Time.frameCount >= refreshAfterFrame)
            {
                refreshAfterFrame = -1;
                if (active != null) Connected?.Invoke();
            }
            // 先处理已收到的消息，再判断超时：主线程卡顿时不会把排队中的连接误判为断线
            while (server.Events.TryDequeue(out var e)) Handle(e);

            var now = Time.realtimeSinceStartup;
            foreach (var session in sessions.Values)
            {
                if (now - session.LastHeard <= Protocol.TimeoutSeconds) continue;
                Warn(session, "timeout", $"#{session.Id} 6 秒没有收到任何消息，判定断线");
                session.LastHeard = float.MaxValue;
                server.Abort(session.Id);
            }
            if (now - summaryAt >= 1f) FlushSummary(now);
        }

        /// <summary>关卡切换时保留同一条手机连接和配对码；下一关 Start 后重发其界面。</summary>
        public void KeepForNextScene()
        {
            if (persistentSession) return;
            persistentSession = true;
            DontDestroyOnLoad(transform.root.gameObject);
            SceneManager.sceneLoaded += AfterSceneLoaded;
        }

        private void AfterSceneLoaded(Scene scene, LoadSceneMode mode) => refreshAfterFrame = Time.frameCount + 1;

        private string PairingCode()
        {
            var code = fixedCode.Trim().ToUpperInvariant();
            if (code.Length == 4 && code.All(char.IsLetterOrDigit)) return code;
            if (code.Length > 0) Debug.LogWarning($"[PC] 固定配对码必须是 4 位字母或数字：{fixedCode}，改用随机配对码");
            var random = new System.Random();
            return new string(Enumerable.Range(0, 4).Select(_ => CodeChars[random.Next(CodeChars.Length)]).ToArray());
        }

        // ---------------------------------------------------------------------
        // 接收
        // ---------------------------------------------------------------------

        private void Handle(SocketServer.Event e)
        {
            switch (e.Kind)
            {
                case SocketServer.EventKind.Opened:
                    sessions[e.Connection] = new Session { Id = e.Connection, Remote = e.Text, LastHeard = Time.realtimeSinceStartup };
                    Debug.Log($"[PC] #{e.Connection} 新连接：{e.Text}");
                    break;
                case SocketServer.EventKind.Text:
                    if (sessions.TryGetValue(e.Connection, out var session)) Receive(session, e.Text);
                    break;
                case SocketServer.EventKind.Binary:
                    if (sessions.TryGetValue(e.Connection, out var binary))
                    {
                        binary.LastHeard = Time.realtimeSinceStartup;
                        Warn(binary, "binary", "收到二进制帧，已忽略");
                    }
                    break;
                case SocketServer.EventKind.Closed:
                    Closed(e.Connection, e.Text);
                    break;
                case SocketServer.EventKind.ServerError:
                    ServerError = $"服务器停止监听：{e.Text}";
                    Debug.LogError($"[PC] {ServerError}");
                    break;
            }
        }

        private void Closed(int id, string reason)
        {
            if (!sessions.Remove(id, out var session)) return;
            Debug.Log($"[PC] #{id} 连接关闭（{reason}）");
            if (session != active) return;
            active = null;
            PhoneInBackground = false;
            Debug.Log("[PC] 终端断线，等待重连…");
            Disconnected?.Invoke(reason);
        }

        private void Receive(Session session, string text)
        {
            session.LastHeard = Time.realtimeSinceStartup;
            JObject msg;
            try
            {
                msg = JObject.Parse(text);
            }
            catch (JsonException)
            {
                Warn(session, null, $"无法解析的 JSON，已忽略：{Truncate(text)}");
                return;
            }
            if (msg["t"] is not JValue { Type: JTokenType.String } tToken)
            {
                Warn(session, null, $"缺少 t 字段，已忽略：{Truncate(text)}");
                return;
            }
            var t = (string)tToken;
            var s = msg["s"]?.Type == JTokenType.Integer ? (long)msg["s"] : -1;
            var d = msg["d"];

            var touchMove = t == MsgType.Touch && d is JObject td && td["p"]?.Type == JTokenType.Integer && (int)td["p"] == (int)TouchPhase.Move;
            if (t != MsgType.Motion && !touchMove) Log("←", t, s, d, t != MsgType.Ping);

            if (!MsgType.PhoneFields.TryGetValue(t, out var known))
            {
                Warn(session, $"type.{t}", $"未知消息类型 \"{t}\"，已忽略");
                return;
            }
            if (d != null && d is not JObject)
            {
                Warn(session, null, $"{t} 的 d 不是对象，已忽略");
                return;
            }
            var body = (JObject)d ?? new JObject();
            foreach (var field in msg.Properties().Select(p => p.Name).Where(n => n != "t" && n != "s" && n != "d")
                         .Concat(body.Properties().Select(p => p.Name).Where(n => !known.Contains(n)).Select(n => $"d.{n}")))
                Warn(session, $"{t}.{field}", $"{t} 带有未知字段 {field}，已忽略这些字段");

            if (t == MsgType.Hello)
            {
                if (session.Ready) Warn(session, null, "重复的 hello，已忽略");
                else Hello(session, body);
                return;
            }
            if (!session.Ready)
            {
                // 握手前的 motion 直接丢掉，不逐条警告
                if (t != MsgType.Motion) Warn(session, null, $"握手完成前收到 {t}，已忽略");
                return;
            }
            if (session != active) return;

            try
            {
                Dispatch(session, t, s, body);
            }
            catch (Exception ex) when (ex is JsonException || ex is InvalidCastException || ex is FormatException || ex is ArgumentException)
            {
                Warn(session, $"shape.{t}", $"{t} 的内容格式不对，已忽略：{Truncate(body.ToString(Formatting.None))}");
            }
        }

        private void Dispatch(Session session, string t, long s, JObject d)
        {
            switch (t)
            {
                case MsgType.Ping:
                    if (d["t"] is JValue { Type: JTokenType.Integer or JTokenType.Float } time) SendTo(session, MsgType.Pong, new JObject { ["t"] = time });
                    else Warn(session, null, "ping 缺少数字类型的 d.t，无法回 pong");
                    break;
                case MsgType.Motion:
                {
                    var g = Vec3(d["g"]);
                    var r = Vec3(d["r"]);
                    var motion = new MotionData { Gx = g[0], Gy = g[1], Gz = g[2], Alpha = r[0], Beta = r[1], Gamma = r[2] };
                    motionBurst = (motionBurst.count + 1, s, motion);
                    MotionReceived?.Invoke(motion);
                    break;
                }
                case MsgType.Touch:
                {
                    var touch = new TouchData { Id = (int)d["id"], Phase = (TouchPhase)(int)d["p"], X = (float)d["x"], Y = (float)d["y"] };
                    if (touch.Phase == TouchPhase.Move) touchBurst = (touchBurst.count + 1, s, touch);
                    TouchReceived?.Invoke(touch);
                    break;
                }
                case MsgType.Input:
                    if (d["w"]?.Type != JTokenType.String || d["v"] is not JValue v || (v.Type != JTokenType.Integer && v.Type != JTokenType.Float && v.Type != JTokenType.Boolean))
                    {
                        Warn(session, null, "input 需要 w（字符串）和 v（数字或布尔），已忽略");
                        break;
                    }
                    InputReceived?.Invoke(new InputData { Widget = (string)d["w"], Value = v });
                    break;
                case MsgType.Lifecycle:
                    var state = (string)d["state"];
                    if (state != "active" && state != "background")
                    {
                        Warn(session, null, $"lifecycle 的 state 只能是 active 或 background，收到 {state}，已忽略");
                        break;
                    }
                    PhoneInBackground = state == "background";
                    Debug.Log(PhoneInBackground ? "[PC] 终端切到后台" : "[PC] 终端回到前台");
                    LifecycleChanged?.Invoke(PhoneInBackground);
                    break;
            }
        }

        private void Hello(Session session, JObject d)
        {
            var hello = d.ToObject<HelloData>(Protocol.Serializer);
            if (hello.Proto != Protocol.Version)
            {
                Reject(session, ErrorCode.BadProto, string.Format(Local("协议版本不兼容：PC 为 {0}，终端为 {1}"), Protocol.Version, d["proto"]));
                return;
            }
            if (!string.Equals(hello.Code?.Trim(), Code, StringComparison.OrdinalIgnoreCase))
            {
                Reject(session, ErrorCode.BadCode, Local("配对码错误"));
                return;
            }
            if (active != null)
            {
                Debug.Log($"[PC] #{active.Id} 被 #{session.Id} 顶替");
                SendTo(active, MsgType.Error, new ErrorData { Code = ErrorCode.Replaced, Msg = Local("已被新的终端连接顶替") });
                server.Close(active.Id, WebSocketCloseStatus.NormalClosure, ErrorCode.Replaced);
                active.Ready = false;
            }
            session.Ready = true;
            session.Hello = hello;
            active = session;
            PhoneInBackground = false;
            Debug.Log($"[PC] #{session.Id} 握手成功：{hello.Device?.Model ?? "?"} / {hello.Device?.Os ?? "?"}，" +
                      $"amplitude={hello.Device?.Amplitude}，屏幕 {hello.Screen?.W}×{hello.Screen?.H}");
            SendTo(session, MsgType.Welcome, new WelcomeData { MotionHz = motionHz, TouchHz = touchHz });
            Connected?.Invoke();
        }

        private void Reject(Session session, string code, string reason)
        {
            Debug.LogWarning($"[NET] ⚠ #{session.Id} 握手失败（{code}）：{reason}");
            SendTo(session, MsgType.Error, new ErrorData { Code = code, Msg = reason });
            server.Close(session.Id, WebSocketCloseStatus.PolicyViolation, code);
        }

        private void SendTo(Session session, string t, object d, string summary = null)
        {
            var data = d == null ? null : JToken.FromObject(d, Protocol.Serializer);
            var msg = new JObject { ["t"] = t, ["s"] = ++session.Seq };
            if (data != null) msg["d"] = data;
            server.Send(session.Id, msg.ToString(Formatting.None));
            if (summary == null) Log("→", t, session.Seq, data, t != MsgType.Pong);
            else quietSends[summary] = (quietSends.TryGetValue(summary, out var q) ? q.count + 1 : 1, session.Seq, data);
        }

        private static float[] Vec3(JToken token)
        {
            if (token is not JArray { Count: 3 } array) throw new FormatException("需要 3 个数字");
            var v = array.Select(n => (float)n).ToArray();
            if (v.Any(x => float.IsNaN(x) || float.IsInfinity(x))) throw new FormatException("不是有限数字");
            return v;
        }

        // ---------------------------------------------------------------------
        // 日志：[NET] → t s / [NET] ← t s，motion 和 touch 的移动每秒一条摘要
        // ---------------------------------------------------------------------

        private void Log(string dir, string t, long s, JToken d, bool keep)
        {
            var line = $"[NET] {dir} {t} {s}{(d == null ? "" : " " + Truncate(d.ToString(Formatting.None)))}";
            Debug.Log(line);
            if (!keep) return;
            history.Insert(0, line.Substring("[NET] ".Length));
            if (history.Count > HistorySize) history.RemoveAt(history.Count - 1);
        }

        private void FlushSummary(float now)
        {
            summaryAt = now;
            MotionRate = motionBurst.count;
            if (motionBurst.count > 0)
            {
                var m = motionBurst.last;
                Debug.Log($"[NET] ← motion {motionBurst.lastS} ×{motionBurst.count}/s g=[{m.Gx:F2},{m.Gy:F2},{m.Gz:F2}] r=[{m.Alpha:F2},{m.Beta:F2},{m.Gamma:F2}]");
            }
            if (touchBurst.count > 0)
            {
                var p = touchBurst.last;
                Debug.Log($"[NET] ← touch 移动 {touchBurst.lastS} ×{touchBurst.count}/s 最近 #{p.Id} {p.X:F3},{p.Y:F3}");
            }
            foreach (var (summary, (count, s, d)) in quietSends)
                Debug.Log($"[NET] → {summary} {s} ×{count}/s 最近 {Truncate(d?.ToString(Formatting.None) ?? "")}");
            quietSends.Clear();
            motionBurst.count = 0;
            touchBurst.count = 0;
        }

        /// <summary>同一件事每条连接只警告一次（key 为 null 时每次都警告）</summary>
        private static void Warn(Session session, string key, string text)
        {
            if (key != null && !session.Warned.Add(key)) return;
            Debug.LogWarning($"[NET] ⚠ {text}");
        }

        private static string Truncate(string text) => text.Length > MaxDetail ? text.Substring(0, MaxDetail) + "…" : text;
    }
}
