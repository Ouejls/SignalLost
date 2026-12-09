// 关卡 2 的倾斜输入：手机 motion.g → 前后、左右两个倾斜角 → 重力偏转（依据 docs/关卡设计.md 0「输入」、2.2）。
//
// 换算：
//   g 是设备坐标里含重力的加速度，静止时指向地面（见 PhoneAttitude）。先低通滤波去掉晃动，
//   再把校准时的方向记为中立的「下」u。App 固定横屏、顶端朝左，所以手机右侧是设备 -y：
//   右轴 r = 设备 -y 去掉 u 方向的分量，前轴 f = r × u（远离玩家、指向画面深处）。
//   当前的「下」在 (r, f) 上的分量给出倾斜方向，与 u 的夹角给出倾斜角。
//   绕竖直轴转手机不改变 g，所以自然不映射。
// 倾斜角减去死区后按「满偏倾角」线性放大，限制在 maxDeflection 的锥形内，得到重力偏转（度）。
// 键盘 WASD / 方向键可以代替手机调试；Autopilot 给自动测试脚本用。

using System;
using UnityEngine;
using UnityEngine.InputSystem;
using SignalLost.Prototypes.PhoneTerminal;

namespace SignalLost.Prototypes.Level2Shaft
{
    public sealed class ShaftTilt : MonoBehaviour
    {
        public enum Source
        {
            None,
            Phone,
            Keyboard,
            Autopilot,
        }

        [Header("映射")]
        [Tooltip("重力最大偏转角（度）")]
        [SerializeField, Range(5f, 60f)] private float maxDeflection = 30f;
        [Tooltip("倾斜死区（度），防止手抖让电缆不停晃")]
        [SerializeField, Range(0f, 10f)] private float deadZone = 3f;
        [Tooltip("手机倾斜多少度时重力达到最大偏转（30 约等于 1:1）")]
        [SerializeField, Range(5f, 60f)] private float fullTilt = 30f;

        [Header("手机")]
        [Tooltip("g 低通滤波的时间常数（秒），去掉晃动带来的加速度")]
        [SerializeField, Range(0f, 0.5f)] private float gSmoothing = 0.08f;
        [Tooltip("中立姿态取这段时间内读数的平均（秒）")]
        [SerializeField, Range(0f, 1f)] private float calibrationTime = 0.3f;

        [Header("键盘调试")]
        [Tooltip("键盘倾斜的跟随时间常数（秒）")]
        [SerializeField, Range(0.01f, 1f)] private float keyboardSmoothing = 0.12f;

        /// <summary>重力偏转（度）：x 向右、y 向前（以主画面镜头为参照），长度不超过 MaxDeflection</summary>
        public Vector2 Deflection { get; private set; }
        /// <summary>手机相对中立姿态的倾斜（度，未扣死区），用于 HUD 显示</summary>
        public Vector2 PhoneTilt { get; private set; }
        public Source ActiveSource { get; private set; }
        public bool KeyboardTakeover { get; set; }
        public float MaxDeflection => maxDeflection;
        /// <summary>手机已取得中立姿态</summary>
        public bool PhoneCalibrated => calibrated;
        public bool Calibrating => !calibrated && collecting;
        public float CalibrationProgress => calibrated ? 1f : collecting
            ? Mathf.Clamp01((Time.realtimeSinceStartup - calibrationStart) / Mathf.Max(0.01f, calibrationTime))
            : 0f;

        /// <summary>取得新的中立姿态时触发</summary>
        public event Action Calibrated;

        private Vector3 filtered;
        private bool hasFiltered;
        private float lastMotionAt;
        private bool calibrated;
        private bool collecting;
        private Vector3 calibrationSum;
        private float calibrationStart;
        private Vector3 neutralDown;
        private Vector3 neutralRight;
        private Vector3 neutralForward;
        private Vector2 phoneDeflection;
        private float phoneHeardAt = float.NegativeInfinity;

        private Vector2 keyboard;
        private float keyboardHeldAt = float.NegativeInfinity;
        private Func<float, Vector2> autopilot;
        private float autopilotStart;

        private void OnEnable() => Terminal.MotionReceived += OnMotion;

        private void OnDisable() => Terminal.MotionReceived -= OnMotion;

        /// <summary>下一段 motion 重新取中立姿态（关卡开始、重连、玩家按「重新校准」时调用）</summary>
        public void Calibrate()
        {
            calibrated = false;
            collecting = false;
            phoneDeflection = Vector2.zero;
            PhoneTilt = Vector2.zero;
        }

        /// <summary>Use a fresh phone gravity sample as zero for both steering axes.</summary>
        public void SetHorizontalReference(Vector3 gravity)
        {
            filtered = gravity;
            hasFiltered = true;
            PhoneTilt = phoneDeflection = Vector2.zero;
            if (ActiveSource == Source.Phone) Deflection = Vector2.zero;
            SetNeutral(gravity.normalized);
        }

        /// <summary>自动测试：f(秒) → 重力偏转（度，x 右 y 前）；传 null 取消</summary>
        public void SetAutopilot(Func<float, Vector2> f)
        {
            autopilot = f;
            autopilotStart = Time.time;
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;

            var target = KeyboardTarget();
            if (target.sqrMagnitude > 0f) keyboardHeldAt = Time.unscaledTime;
            keyboard = Vector2.Lerp(keyboard, target * maxDeflection, 1f - Mathf.Exp(-dt / keyboardSmoothing));
            var keyboardActive = Time.unscaledTime - keyboardHeldAt < 1.5f || keyboard.magnitude > 0.5f;

            if (autopilot != null)
            {
                ActiveSource = Source.Autopilot;
                Deflection = Vector2.ClampMagnitude(autopilot(Time.time - autopilotStart), maxDeflection);
            }
            else if (KeyboardTakeover || keyboardActive)
            {
                // 键盘按下时优先（调试用），松开后回到手机
                ActiveSource = Source.Keyboard;
                Deflection = Vector2.ClampMagnitude(keyboard, maxDeflection);
            }
            else if (Terminal.IsOnline && Time.realtimeSinceStartup - phoneHeardAt < 1f)
            {
                ActiveSource = Source.Phone;
                Deflection = phoneDeflection;
            }
            else
            {
                ActiveSource = Source.None;
                Deflection = Vector2.zero;
            }
        }

        private static Vector2 KeyboardTarget()
        {
            var k = Keyboard.current;
            if (k == null) return Vector2.zero;
            var v = Vector2.zero;
            if (k.wKey.isPressed || k.upArrowKey.isPressed) v.y += 1f;
            if (k.sKey.isPressed || k.downArrowKey.isPressed) v.y -= 1f;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) v.x += 1f;
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) v.x -= 1f;
            return Vector2.ClampMagnitude(v, 1f);
        }

        private void OnMotion(MotionData m)
        {
            var g = new Vector3(m.Gx, m.Gy, m.Gz);
            // 失重或读数异常（emulator 刚启动时可能全 0）
            if (g.sqrMagnitude < 1f) return;
            var now = Time.realtimeSinceStartup;
            phoneHeardAt = now;
            var dt = hasFiltered ? Mathf.Clamp(now - lastMotionAt, 0f, 0.5f) : 0f;
            lastMotionAt = now;
            filtered = hasFiltered && gSmoothing > 0f ? Vector3.Lerp(filtered, g, 1f - Mathf.Exp(-dt / gSmoothing)) : g;
            hasFiltered = true;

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
                SetNeutral(calibrationSum.normalized);
            }

            var down = filtered.normalized;
            var tilt = new Vector2(Vector3.Dot(down, neutralRight), Vector3.Dot(down, neutralForward));
            var angle = Mathf.Acos(Mathf.Clamp(Vector3.Dot(down, neutralDown), -1f, 1f)) * Mathf.Rad2Deg;
            PhoneTilt = tilt.sqrMagnitude > 1e-8f ? tilt.normalized * angle : Vector2.zero;
            phoneDeflection = MapTilt(PhoneTilt);
        }

        /// <summary>倾斜角（度）→ 重力偏转（度）：扣死区，按满偏倾角线性放大，限制在锥形内</summary>
        public Vector2 MapTilt(Vector2 tilt)
        {
            var angle = tilt.magnitude;
            if (angle <= deadZone) return Vector2.zero;
            var deflection = Mathf.Min(maxDeflection, (angle - deadZone) / Mathf.Max(0.1f, fullTilt - deadZone) * maxDeflection);
            return tilt / angle * deflection;
        }

        private void SetNeutral(Vector3 down)
        {
            neutralDown = down;
            // 横屏、顶端朝左：手机右侧是设备 -y。屏幕竖直或平放时它都是水平的；万一和「下」平行就退回设备 +x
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
            Debug.Log($"[L2] 校准中立姿态：g 方向 ({down.x:F2}, {down.y:F2}, {down.z:F2})");
            Calibrated?.Invoke();
        }
    }
}
