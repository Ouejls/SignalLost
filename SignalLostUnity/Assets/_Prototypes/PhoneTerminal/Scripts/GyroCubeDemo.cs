// 陀螺仪立方体：立方体跟随手机姿态旋转，用来联调 Unity ↔ 手机的通信和坐标换算。
//
// 手机连上后下发一屏读数和「校准朝向」按钮；手机的 motion 换算成 Unity 里的朝向（PhoneAttitude），平滑后赋给立方体。
// 立方体的深色面是手机屏幕，橙色条是手机顶端（竖屏时的上方、前置摄像头那头）。
// 校准：每次连上后的第一条 motion 自动校准一次；之后按手机上的「校准朝向」或键盘空格重新校准。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SignalLost.Prototypes.PhoneTerminal
{
    public sealed class GyroCubeDemo : MonoBehaviour
    {
        private const string CalibrateWidget = "calib";

        [Tooltip("跟随的平滑程度，越大越跟手、越小越平滑")]
        [SerializeField, Range(1f, 60f)] private float responsiveness = 20f;
        [Tooltip("回传读数到手机的频率（协议要求 set 最多 15Hz）")]
        [SerializeField, Range(1f, 15f)] private float echoHz = 10f;

        private Quaternion yaw = Quaternion.identity;
        private Quaternion attitude = Quaternion.identity;
        private Quaternion target = Quaternion.identity;
        private bool calibrated;
        private bool hasMotion;
        private MotionData last;
        /// <summary>g 换到 Unity 世界坐标：静止时应接近 (0, -9.8, 0)，用来核对换算是否正确</summary>
        private Vector3 worldGravity;
        private float echoAt;
        private int calibrations;
        private GUIStyle style;

        private void OnEnable()
        {
            Terminal.Connected += OnConnected;
            Terminal.Disconnected += OnDisconnected;
            Terminal.MotionReceived += OnMotion;
            Terminal.InputReceived += OnInput;
        }

        private void OnDisable()
        {
            Terminal.Connected -= OnConnected;
            Terminal.Disconnected -= OnDisconnected;
            Terminal.MotionReceived -= OnMotion;
            Terminal.InputReceived -= OnInput;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame) Calibrate("键盘空格");

            transform.rotation = Quaternion.Slerp(transform.rotation, target, 1f - Mathf.Exp(-responsiveness * Time.deltaTime));

            if (hasMotion && Terminal.IsOnline && Time.unscaledTime - echoAt >= 1f / echoHz)
            {
                echoAt = Time.unscaledTime;
                Terminal.Set(Readouts(), "set 读数");
            }
        }

        private void OnConnected()
        {
            // 每次连上后的第一条 motion 重新自动校准（玩家可能换了位置）
            calibrated = false;
            hasMotion = false;
            Terminal.Screen(PhoneScreen());
        }

        private void OnDisconnected(string reason)
        {
            hasMotion = false;
        }

        private void OnMotion(MotionData m)
        {
            last = m;
            hasMotion = true;
            attitude = PhoneAttitude.Attitude(m);
            if (!calibrated) Calibrate("自动");
            target = yaw * attitude;
            worldGravity = target * PhoneAttitude.Gravity(m);
        }

        private void OnInput(InputData input)
        {
            if (input.Widget == CalibrateWidget && input.IsPress) Calibrate("手机按钮");
        }

        private void Calibrate(string source)
        {
            if (!hasMotion) return;
            yaw = PhoneAttitude.YawCalibration(attitude);
            target = yaw * attitude;
            calibrated = true;
            calibrations += 1;
            Debug.Log($"[PC] 校准朝向（{source}）：水平旋转 {yaw.eulerAngles.y:F1}°");
            Terminal.Set("log", $"第 {calibrations} 次校准朝向（{source}）");
        }

        private ScreenData PhoneScreen() => new()
        {
            Id = "gyro",
            Theme = Theme.Normal,
            Widgets = new List<Widget>
            {
                Widget.Text("title", "陀螺仪立方体", "面向显示器横屏拿手机，按「校准朝向」", span: 3),
                Widget.Button(CalibrateWidget, "校准朝向"),
                Widget.Gauge("beta", "俯仰 β", -90, 90, 0, "°"),
                Widget.Gauge("gamma", "横滚 γ", -180, 180, 0, "°"),
                Widget.Text("alpha", "方位 α", "—", mono: true),
                Widget.Text("gravity", "重力 · Unity 世界", "—", mono: true),
                Widget.Log("log", "日志", "已连接 Unity", span: 4, lines: 4),
            },
        };

        private Dictionary<string, object> Readouts() => new()
        {
            ["beta"] = Round(last.Beta * Mathf.Rad2Deg),
            ["gamma"] = Round(last.Gamma * Mathf.Rad2Deg),
            ["alpha"] = $"{last.Alpha * Mathf.Rad2Deg:+0.0;-0.0}°",
            ["gravity"] = $"{worldGravity.x:0.0} {worldGravity.y:0.0} {worldGravity.z:0.0}",
        };

        private static float Round(float degrees) => Mathf.Round(degrees * 10f) / 10f;

        private void OnGUI()
        {
            style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight, richText = true };
            style.fontSize = Mathf.RoundToInt(Mathf.Max(14f, Screen.height / 50f));
            var text = hasMotion
                ? $"α {last.Alpha * Mathf.Rad2Deg,7:+0.0;-0.0}°   β {last.Beta * Mathf.Rad2Deg,7:+0.0;-0.0}°   γ {last.Gamma * Mathf.Rad2Deg,7:+0.0;-0.0}°\n" +
                  $"重力（Unity 世界）{worldGravity.x:0.0}, {worldGravity.y:0.0}, {worldGravity.z:0.0}   应接近 0, -9.8, 0\n" +
                  "空格 / 手机「校准朝向」：重新校准"
                : "等待 motion…";
            GUI.Label(new Rect(0, 12, Screen.width - 16, Screen.height), $"<color=#1d2b2a>{text}</color>", style);
        }
    }
}
