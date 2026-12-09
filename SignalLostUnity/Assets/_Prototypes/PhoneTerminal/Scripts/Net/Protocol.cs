// Signal Lost 通信协议 v1：消息类型、字段和常量
//
// 唯一依据是 protocol/PROTOCOL.md，改协议时先改文档，再改这里和手机端的 protocol.ts。
// 关卡代码不直接拼 JSON，通过 Terminal.Screen / Set / Vibrate 等方法发送。

using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace SignalLost.Prototypes.PhoneTerminal
{
    public static class Protocol
    {
        public const int Version = 1;
        public const int DefaultPort = 8765;
        public const string Path = "/terminal";
        public const string HandPath = "/hand";
        /// <summary>二维码内容：signallost://connect?host=192.168.1.23&amp;port=8765&amp;code=K7QX</summary>
        public const string ConnectUrlPrefix = "signallost://connect";
        /// <summary>任一方 6 秒没收到任何消息即判定断线</summary>
        public const float TimeoutSeconds = 6f;

        /// <summary>字段名一律小写驼峰；set 的键是控件 id，原样保留</summary>
        public static readonly JsonSerializer Serializer = JsonSerializer.Create(new JsonSerializerSettings
        {
            ContractResolver = new DefaultContractResolver
            {
                NamingStrategy = new CamelCaseNamingStrategy { ProcessDictionaryKeys = false },
            },
            NullValueHandling = NullValueHandling.Ignore,
        });

        public static string ConnectUrl(string host, int port, string code) =>
            $"{ConnectUrlPrefix}?host={host}&port={port}&code={code}";
    }

    /// <summary>消息类型 t</summary>
    public static class MsgType
    {
        // 手机 → PC
        public const string Hello = "hello";
        public const string Motion = "motion";
        public const string Touch = "touch";
        public const string Input = "input";
        public const string Lifecycle = "lifecycle";
        public const string Ping = "ping";
        public const string Hand = "hand";

        // PC → 手机
        public const string Welcome = "welcome";
        public const string Error = "error";
        public const string Pong = "pong";
        public const string Screen = "screen";
        public const string Set = "set";
        public const string Vibrate = "vibrate";
        public const string Haptic = "haptic";
        public const string Fx = "fx";
        public const string Config = "config";

        /// <summary>手机发来的消息类型 → 已知的 d 字段（用来发现未知字段，只警告）</summary>
        public static readonly Dictionary<string, string[]> PhoneFields = new()
        {
            [Hello] = new[] { "proto", "code", "device", "screen", "lang" },
            [Motion] = new[] { "g", "r" },
            [Touch] = new[] { "id", "p", "x", "y" },
            [Input] = new[] { "w", "v" },
            [Lifecycle] = new[] { "state" },
            [Ping] = new[] { "t" },
        };
    }

    public static class ErrorCode
    {
        public const string BadCode = "badCode";
        public const string BadProto = "badProto";
        public const string NotLocal = "notLocal";
        /// <summary>被新连接顶替</summary>
        public const string Replaced = "replaced";
    }

    public static class Theme
    {
        public const string Normal = "normal";
        public const string Alert = "alert";
        public const string Dark = "dark";
    }

    // -------------------------------------------------------------------------
    // 手机 → PC
    // -------------------------------------------------------------------------

    public class HelloData
    {
        public int Proto;
        public string Code;
        public string Lang;
        public DeviceInfo Device;
        public ScreenSize Screen;

        public class DeviceInfo
        {
            public string Model;
            public string Os;
            /// <summary>马达是否支持调强度（Android Vibrator.hasAmplitudeControl()）</summary>
            public bool Amplitude;
        }

        public class ScreenSize
        {
            public int W;
            public int H;
        }
    }

    // /hand messages, as specified in protocol/PROTOCOL.md. Roll is clockwise radians.
    public sealed class HandHelloData
    {
        public int Proto;
        public string Client;
        public HandCameraData Camera;
    }
    public sealed class HandCameraData { public int W = 1280, H = 720; public float Fps = 30f; }
    public sealed class HandPointData
    {
        public float X, Y, Size, Pinch, Grip, Roll;
        public bool IsFinite => Finite(X) && Finite(Y) && Finite(Size) && Finite(Pinch) && Finite(Grip) && Finite(Roll);
        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
    public sealed class HandFrameData { public HandPointData[] Hands = System.Array.Empty<HandPointData>(); }
    public sealed class HandWelcomeData { public int Proto = Protocol.Version; public int HandHz = 30; public bool Mirror = true; }
    public sealed class HandConfigData { public int HandHz = 30; public bool Mirror = true; public bool Debug = true; }

    /// <summary>原样转发的 DeviceMotion 读数，换算和滤波在 PC 做（见 PhoneAttitude）</summary>
    public struct MotionData
    {
        /// <summary>g：含重力的加速度（m/s²），Android 设备坐标</summary>
        public float Gx, Gy, Gz;
        /// <summary>r：姿态角 α β γ（弧度）</summary>
        public float Alpha, Beta, Gamma;
    }

    public enum TouchPhase
    {
        Down = 0,
        Move = 1,
        Up = 2,
    }

    /// <summary>坐标是相对触摸区（全屏或 pad 控件）的 0–1，左上角为原点</summary>
    public struct TouchData
    {
        public int Id;
        public TouchPhase Phase;
        public float X, Y;
    }

    /// <summary>w 为控件 id；v：button 按下 1、松开 0，switch 为 true/false，slider、knob 为 0–1</summary>
    public struct InputData
    {
        public string Widget;
        public JToken Value;

        public bool IsPress => Value.Type == JTokenType.Integer && (int)Value == 1;
    }

    // -------------------------------------------------------------------------
    // PC → 手机
    // -------------------------------------------------------------------------

    public class WelcomeData
    {
        public int Proto = Protocol.Version;
        public int MotionHz;
        public int TouchHz;
    }

    public class ErrorData
    {
        public string Code;
        public string Msg;
    }

    public class PongData
    {
        public long T;
    }

    /// <summary>整屏替换。Touch 为 true 时整屏变成触摸区，不显示控件</summary>
    public class ScreenData
    {
        public string Id;
        public string Lang;
        public string Theme = PhoneTerminal.Theme.Normal;
        public List<Widget> Widgets = new();
        public bool? Touch;
    }

    /// <summary>仪表盘控件；只填用到的字段，空字段不发送。各类型的含义见 PROTOCOL.md「仪表盘控件规范」</summary>
    public class Widget
    {
        public string Id;
        public string Type;
        public string Label;
        public int? Span;
        public bool? Enabled;
        public object Value;
        public float? Min;
        public float? Max;
        public string Unit;
        public float? Warn;
        public float? Crit;
        public bool? Mono;
        public int? Lines;
        public int? Hold;
        public int? Steps;

        public static Widget Text(string id, string label, string value, int span = 1, bool mono = false) =>
            new() { Id = id, Type = "text", Label = label, Value = value, Span = Opt(span), Mono = mono ? true : null };

        public static Widget Button(string id, string label, int span = 1) =>
            new() { Id = id, Type = "button", Label = label, Span = Opt(span) };

        public static Widget Gauge(string id, string label, float min, float max, float value, string unit = null, int span = 1) =>
            new() { Id = id, Type = "gauge", Label = label, Min = min, Max = max, Value = value, Unit = unit, Span = Opt(span) };

        public static Widget Log(string id, string label, string value, int span = 1, int? lines = null) =>
            new() { Id = id, Type = "log", Label = label, Value = value, Span = Opt(span), Lines = lines };

        public static Widget Led(string id, string label, string value, int span = 1) =>
            new() { Id = id, Type = "led", Label = label, Value = value, Span = Opt(span) };

        /// <summary>span 默认 1，不发送</summary>
        private static int? Opt(int span) => span == 1 ? null : span;
    }

    public static class VibratePreset
    {
        public const string Tick = "tick";
        public const string Confirm = "confirm";
        public const string Warn = "warn";
        public const string Alarm = "alarm";
        public const string Impact = "impact";
    }

    /// <summary>三种写法任选其一：Preset、Wave（+ Repeat）、Stop</summary>
    public class VibrateData
    {
        public string Preset;
        /// <summary>若干段 [持续毫秒, 强度 0–1]，强度 0 即停顿</summary>
        public float[][] Wave;
        /// <summary>-1 播一次；≥ 0 表示播完后从第几段开始循环</summary>
        public int? Repeat;
        /// <summary>0 环境、1 普通（默认）、2 告警</summary>
        public int? Prio;
        public bool? Stop;
    }

    public class FxData
    {
        /// <summary>glitch、flash、blackout、shake</summary>
        public string Kind;
        /// <summary>0 表示持续到下一条 fx</summary>
        public int Ms;
    }

    /// <summary>只带要改的字段</summary>
    public class ConfigData
    {
        public int? MotionHz;
        public int? TouchHz;
    }
}
