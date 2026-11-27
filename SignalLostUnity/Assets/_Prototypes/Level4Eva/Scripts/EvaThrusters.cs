// 关卡 3 的推进器输入：手机 motion → 平移指令 + 翻滚指令（依据 docs/关卡设计.md 0「输入」、3.2、3.5、3.8）。
//
// 平移：和关卡 2 的 ShaftTilt 同一套换算。g 低通滤波，校准时的方向记为中立的「下」u；App 固定横屏、顶端朝左，
//   手机右侧是设备 -y：右轴 r = 设备 -y 去掉 u 分量，前轴 f = r × u。当前「下」在 (r, f) 上的分量是倾斜方向，
//   与 u 的夹角是倾斜角。右倾 → 向右推进，前倾 → 向上推进（画面平面内，以机器人画面为参照）。
// 翻滚：motion.r 换成姿态四元数（PhoneAttitude），取相对中立姿态、绕手机自己屏幕法线的转角（swing-twist 分解）。
//   手机平放时它就是 α 的变化量；手机带着倾斜时也只取绕法线的那部分；四元数没有 0/2π 跳变。顺时针（看着屏幕）为正。
// 两个量都扣死区后按满量程角度线性放大到 0–1，就是推进器指令（速度控制，见 EvaRobot）。
// 没有归零闸门：有输入源并取得中立姿态就在线；手机回到中立就是零指令，机器人自动阻尼停住。
// 键盘调试：WASD / 方向键 = 平移，Z / X = 逆时针 / 顺时针翻滚；按下时优先于手机，松开 1.5 秒后回到手机。

using System;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SignalLost.Prototypes.Level4Eva
{
    public sealed class EvaThrusters : MonoBehaviour
    {
        public enum Source { None, Phone, Keyboard }

        [Header("平移（4.8）")]
        [Tooltip("倾斜死区（度），同关卡 2")]
        [SerializeField, Range(0f, 10f)] private float tiltDeadZone = 3f;
        [Tooltip("手机倾斜多少度时平移推进到满量程")]
        [SerializeField, Range(5f, 60f)] private float fullTilt = 25f;

        [Header("翻滚（4.8）")]
        [Tooltip("绕屏幕法线转动的死区（度）")]
        [SerializeField, Range(0f, 20f)] private float spinDeadZone = 5f;
        [Tooltip("绕屏幕法线转多少度时翻滚推进到满量程")]
        [SerializeField, Range(10f, 90f)] private float fullSpin = 30f;

        [Header("手机")]
        [Tooltip("g 低通滤波的时间常数（秒），去掉晃动带来的加速度")]
        [SerializeField, Range(0f, 0.5f)] private float gSmoothing = 0.08f;
        [Tooltip("转角低通滤波的时间常数（秒）")]
        [SerializeField, Range(0f, 0.5f)] private float spinSmoothing = 0.05f;
        [Tooltip("中立姿态取这段时间内读数的平均（秒）")]
        [SerializeField, Range(0f, 1f)] private float calibrationTime = 0.3f;

        [Header("键盘调试")]
        [SerializeField, Range(0.01f, 1f)] private float keyboardSmoothing = 0.12f;

        public bool KeyboardTakeover { get; set; }
        public Source ActiveSource { get; private set; }
        /// <summary>平移指令（机器人画面坐标：x 右、y 上），长度不超过 1；离线时为 0</summary>
        public Vector2 Translate { get; private set; }
        /// <summary>翻滚指令，顺时针为正，−1..1；离线时为 0</summary>
        public float Roll { get; private set; }
        /// <summary>手机相对中立姿态的倾斜（度，x 右倾、y 前倾，未扣死区）</summary>
        public Vector2 PhoneTilt { get; private set; }
        /// <summary>手机相对中立姿态绕屏幕法线的转角（度，顺时针为正，未扣死区）</summary>
        public float PhoneSpin { get; private set; }
        public bool PhoneCalibrated => calibrated;
        public bool Calibrating => !calibrated && collecting;
        /// <summary>推进器在线：有可用的输入源（手机已取得中立姿态，或正在用键盘）</summary>
        public bool Ready => ActiveSource == Source.Keyboard || (ActiveSource == Source.Phone && calibrated);
        public float FullTilt => fullTilt;
        public float FullSpin => fullSpin;

        /// <summary>取得新的中立姿态</summary>
        public event Action CalibratedNeutral;

        // 手机
        private Vector3 filtered;
        private bool hasFiltered;
        private float lastMotionAt;
        private float phoneHeardAt = float.NegativeInfinity;
        private bool calibrated, collecting;
        private Vector3 calibrationSum;
        private float calibrationStart;
        private Vector3 neutralDown, neutralRight, neutralForward;
        private Quaternion neutralAttitude = Quaternion.identity;
        private float spinFiltered;
        private Vector2 phoneTranslate;
        private float phoneRoll;
        // 键盘
        private Vector2 keyboard;
        private float keyboardRoll;
        private float keyboardHeldAt = float.NegativeInfinity;

        private void OnEnable() => Terminal.MotionReceived += OnMotion;

        private void OnDisable() => Terminal.MotionReceived -= OnMotion;

        /// <summary>下一段 motion 重新取中立姿态（关卡开始、重连、玩家按「重新校准」时调用）</summary>
        public void Calibrate()
        {
            calibrated = false;
            collecting = false;
            phoneTranslate = Vector2.zero;
            phoneRoll = 0f;
            PhoneTilt = Vector2.zero;
            PhoneSpin = 0f;
            spinFiltered = 0f;
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            var k = Keyboard.current;
            var keyTarget = Vector2.zero;
            var keyRoll = 0f;
            if (k != null)
            {
                if (k.wKey.isPressed || k.upArrowKey.isPressed) keyTarget.y += 1f;
                if (k.sKey.isPressed || k.downArrowKey.isPressed) keyTarget.y -= 1f;
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) keyTarget.x += 1f;
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) keyTarget.x -= 1f;
                if (k.xKey.isPressed) keyRoll += 1f;
                if (k.zKey.isPressed) keyRoll -= 1f;
            }
            keyTarget = Vector2.ClampMagnitude(keyTarget, 1f);
            if (keyTarget.sqrMagnitude > 0f || keyRoll != 0f) keyboardHeldAt = Time.unscaledTime;
            var blend = 1f - Mathf.Exp(-dt / keyboardSmoothing);
            keyboard = Vector2.Lerp(keyboard, keyTarget, blend);
            keyboardRoll = Mathf.Lerp(keyboardRoll, keyRoll, blend);
            var keyboardActive = Time.unscaledTime - keyboardHeldAt < 1.5f || keyboard.magnitude > 0.05f || Mathf.Abs(keyboardRoll) > 0.05f;

            if (keyboardActive || (KeyboardTakeover && (!Terminal.IsOnline || Terminal.Instance.PhoneInBackground)))
            {
                ActiveSource = Source.Keyboard;
                Translate = keyboard.magnitude < 0.02f ? Vector2.zero : keyboard;
                Roll = Mathf.Abs(keyboardRoll) < 0.02f ? 0f : keyboardRoll;
                // 让 HUD 上的「手机」也跟着键盘动，换算成等效的倾斜角
                PhoneTilt = keyboard * fullTilt;
                PhoneSpin = keyboardRoll * fullSpin;
            }
            else if (Terminal.IsOnline && Time.realtimeSinceStartup - phoneHeardAt < 1f)
            {
                ActiveSource = Source.Phone;
                Translate = calibrated ? phoneTranslate : Vector2.zero;
                Roll = calibrated ? phoneRoll : 0f;
            }
            else
            {
                ActiveSource = Source.None;
                Translate = Vector2.zero;
                Roll = 0f;
            }
        }

        private void OnMotion(MotionData m)
        {
            var g = new Vector3(m.Gx, m.Gy, m.Gz);
            // 失重或读数异常（模拟器刚启动时可能全 0）
            if (g.sqrMagnitude < 1f) return;
            var now = Time.realtimeSinceStartup;
            phoneHeardAt = now;
            var dt = hasFiltered ? Mathf.Clamp(now - lastMotionAt, 0f, 0.5f) : 0f;
            lastMotionAt = now;
            filtered = hasFiltered && gSmoothing > 0f ? Vector3.Lerp(filtered, g, 1f - Mathf.Exp(-dt / gSmoothing)) : g;
            hasFiltered = true;
            var attitude = PhoneAttitude.Attitude(m);

            if (!calibrated)
            {
                if (!collecting)
                {
                    collecting = true;
                    calibrationSum = Vector3.zero;
                    calibrationStart = now;
                }
                calibrationSum += g.normalized;
                if (now - calibrationStart < calibrationTime) return;
                SetNeutral(calibrationSum.normalized, attitude);
            }

            var down = filtered.normalized;
            var tilt = new Vector2(Vector3.Dot(down, neutralRight), Vector3.Dot(down, neutralForward));
            var angle = Mathf.Acos(Mathf.Clamp(Vector3.Dot(down, neutralDown), -1f, 1f)) * Mathf.Rad2Deg;
            PhoneTilt = tilt.sqrMagnitude > 1e-8f ? tilt.normalized * angle : Vector2.zero;
            phoneTranslate = MapTilt(PhoneTilt);

            // 相对中立姿态的旋转，取绕手机自身 z 轴（屏幕法线）的 twist。手机模型的 z 指向背面，
            // 看着屏幕时绕 +z 的正转是逆时针，所以顺时针 = −2·atan2(z, w)（同 ArmInputRouter）
            var delta = Quaternion.Inverse(neutralAttitude) * attitude;
            var spin = Mathf.DeltaAngle(0f, -2f * Mathf.Atan2(delta.z, delta.w) * Mathf.Rad2Deg);
            spinFiltered = spinSmoothing > 0f
                ? spinFiltered + Mathf.DeltaAngle(spinFiltered, spin) * (1f - Mathf.Exp(-dt / spinSmoothing))
                : spin;
            spinFiltered = Mathf.DeltaAngle(0f, spinFiltered);
            PhoneSpin = spinFiltered;
            phoneRoll = MapSpin(PhoneSpin);
        }

        /// <summary>倾斜角（度）→ 平移指令：扣死区，按满量程倾角线性放大，长度不超过 1</summary>
        public Vector2 MapTilt(Vector2 tilt)
        {
            var angle = tilt.magnitude;
            if (angle <= tiltDeadZone) return Vector2.zero;
            return tilt / angle * Mathf.Clamp01((angle - tiltDeadZone) / Mathf.Max(0.1f, fullTilt - tiltDeadZone));
        }

        /// <summary>转角（度，顺时针为正）→ 翻滚指令 −1..1</summary>
        public float MapSpin(float spin)
        {
            var a = Mathf.Abs(spin);
            if (a <= spinDeadZone) return 0f;
            return Mathf.Sign(spin) * Mathf.Clamp01((a - spinDeadZone) / Mathf.Max(0.1f, fullSpin - spinDeadZone));
        }

        private void SetNeutral(Vector3 down, Quaternion attitude)
        {
            neutralDown = down;
            neutralAttitude = attitude;
            var right = new Vector3(0f, -1f, 0f);
            right -= Vector3.Dot(right, down) * down;
            if (right.sqrMagnitude < 1e-4f)
            {
                right = new Vector3(1f, 0f, 0f);
                right -= Vector3.Dot(right, down) * down;
            }
            neutralRight = right.normalized;
            neutralForward = Vector3.Cross(neutralRight, neutralDown).normalized;
            calibrated = true;
            collecting = false;
            spinFiltered = 0f;
            Debug.Log($"[L3] 推进器校准中立姿态：g 方向 ({down.x:F2}, {down.y:F2}, {down.z:F2})");
            CalibratedNeutral?.Invoke();
        }
    }
}
