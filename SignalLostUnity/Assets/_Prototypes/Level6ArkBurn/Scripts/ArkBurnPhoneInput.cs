// 终局关「方舟转向与点火」的手机传感器解析（仅用 motion.g，不用 α，零偏航漂移）。
//
// 依据 SignalLostApp 固定横屏（顶端朝左）与 PhoneAttitude / ShaftTilt 的坐标约定：
//   设备 +x = 横屏顶端（朝上/远离玩家）；设备 -y = 横屏右侧；设备 +z = 屏幕法线朝向玩家。
//   静止时 g 指向地面：
//     - 手机竖立面向玩家：g ≈ (-9.8, 0, 0) → UprightPitchDeg ≈ +90°
//     - 手机平放屏幕朝上：g ≈ (0, 0, -9.8) → UprightPitchDeg ≈ 0°
//     - 手机继续往前压平：UprightPitchDeg < 0°
//   左右滚转 RightRollDeg：右侧压低为正、左侧压低为负。
// 键盘调试：阶段 3 下 W/↑ 前推油门、S/↓ 立起啮合、A/D 左右配平。

using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    [DefaultExecutionOrder(-40)]
    public sealed class ArkBurnPhoneInput : MonoBehaviour
    {
        [Header("滤波与调试")]
        [Tooltip("g 低通滤波时间常数（秒）")]
        [SerializeField, Range(0f, 0.4f)] private float gSmoothing = 0.07f;
        [Tooltip("键盘调试时推杆前推/后拉速度（度/秒）")]
        [SerializeField] private float keyboardPitchSpeed = 52f;
        [Tooltip("键盘调试时左右配平最大倾角（度）")]
        [SerializeField] private float keyboardMaxRoll = 22f;

        /// <summary>绝对竖立俯仰角（度）：约 90° 为竖立面向玩家，0° 为水平朝上，负数表示继续向前压</summary>
        public float UprightPitchDeg { get; private set; } = 32f;
        /// <summary>左右倾斜角（度）：右倾为正、左倾为负</summary>
        public float RightRollDeg { get; private set; }
        /// <summary>是否收到了有效的真机或键盘输入</summary>
        public bool HasSignal => UsingKeyboard || PhoneFresh;
        public bool SlewReady => UsingKeyboard || (PhoneFresh && tilt != null && tilt.PhoneCalibrated);
        public event System.Action Interrupted;
        public bool UsingKeyboard { get; private set; }
        public ShaftTilt Tilt => tilt;

        private ShaftTilt tilt;
        private SignalLost.Core.Arm.ArmInputRouter arm;
        private const float StaleAfter = .75f;
        private bool PhoneFresh => Terminal.IsOnline && !Terminal.Instance.PhoneInBackground &&
                                   Time.realtimeSinceStartup - phoneHeardAt < StaleAfter;
        private Vector3 filteredG;
        private Vector3 latestGravity;
        private bool hasFiltered;
        private float lastMotionAt;
        private float phoneHeardAt = float.NegativeInfinity;
        private float phoneUprightDeg = 32f;
        private float phoneRollDeg;

        // 键盘模拟第三拍推杆俯仰与配平
        private float keyboardPitchDeg = 32f;
        private float keyboardRollDeg;
        private float keyboardActiveUntil = float.NegativeInfinity;

        private void Awake()
        {
            tilt = GetComponent<ShaftTilt>();
            arm = GetComponent<SignalLost.Core.Arm.ArmInputRouter>();
        }

        private void OnEnable()
        {
            Terminal.MotionReceived += OnMotion;
            Terminal.Disconnected += Disconnected;
            Terminal.LifecycleChanged += Lifecycle;
        }
        private void OnDisable()
        {
            Terminal.MotionReceived -= OnMotion;
            Terminal.Disconnected -= Disconnected;
            Terminal.LifecycleChanged -= Lifecycle;
        }
        private void Disconnected(string reason) => Invalidate();
        private void Lifecycle(bool background) { if (background) Invalidate(); }
        private void Invalidate()
        {
            hasFiltered = false;
            phoneHeardAt = float.NegativeInfinity;
            CalibrateSlew();
            if (!UsingKeyboard) Interrupted?.Invoke();
        }

        /// <summary>重置键盘调试推杆角度（例如切入阶段 3 时，默认从微平状态开始以便测试“竖起啮合”）</summary>
        public void ResetKeyboardThrottle(float startPitchDeg = 32f)
        {
            keyboardPitchDeg = startPitchDeg;
            keyboardRollDeg = 0f;
        }

        /// <summary>阶段 2 校准中立倾斜姿态</summary>
        public void CalibrateSlew()
        {
            if (tilt != null) tilt.Calibrate();
        }

        public bool TrySetHorizontalReference()
        {
            if (!PhoneFresh || !hasFiltered || tilt == null) return false;
            tilt.SetHorizontalReference(latestGravity);
            return true;
        }

        /// <summary>阶段 2 的归一化二维倾斜输入（x 右、y 前，范围 -1..1）</summary>
        public Vector2 GetSlewTiltNormalized()
        {
            if (tilt == null || tilt.MaxDeflection <= 0.01f) return Vector2.zero;
            var command = Vector2.ClampMagnitude(tilt.Deflection / tilt.MaxDeflection, 1f);
            // Apply the original noise floor before shaping so tiny intentional corrections still work.
            if (command.sqrMagnitude <= .004f) return Vector2.zero;
            if (tilt.ActiveSource != ShaftTilt.Source.Phone) return command;
            // Ease in around the calibrated grip. Full deflection still gives full counter-thrust.
            return command * Mathf.Lerp(.25f, 1f, command.magnitude);
        }

        private void OnMotion(MotionData m)
        {
            var g = new Vector3(m.Gx, m.Gy, m.Gz);
            if (!Terminal.IsOnline || Terminal.Instance.PhoneInBackground || !(g.sqrMagnitude >= 1f && g.sqrMagnitude < 900f)) return;

            var now = Time.realtimeSinceStartup;
            if (hasFiltered && now - phoneHeardAt >= StaleAfter) Invalidate();
            phoneHeardAt = now;
            latestGravity = g;
            var dt = hasFiltered ? Mathf.Clamp(now - lastMotionAt, 0f, 0.5f) : 0f;
            lastMotionAt = now;

            filteredG = hasFiltered && gSmoothing > 0f
                ? Vector3.Lerp(filteredG, g, 1f - Mathf.Exp(-dt / gSmoothing))
                : g;
            hasFiltered = true;

            var down = filteredG.normalized;
            // 在 (x, z) 平面内算手机上缘相对水平面的仰角：竖立(-x) = +90°，平放(-z) = 0°
            phoneUprightDeg = Mathf.Atan2(-down.x, -down.z) * Mathf.Rad2Deg;
            // 横屏右侧是设备 -y，右倾时重力偏向 -y，因此 -down.y > 0
            phoneRollDeg = Mathf.Asin(Mathf.Clamp(-down.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            var k = Keyboard.current;
            var pitchDelta = 0f;
            var rollTarget = 0f;
            var anyKey = false;

            if (k != null)
            {
                // W / Up = 向前压平推油门（竖立角减小）；S / Down = 立起手机（竖立角增大）
                if (k.wKey.isPressed || k.upArrowKey.isPressed) { pitchDelta -= 1f; anyKey = true; }
                if (k.sKey.isPressed || k.downArrowKey.isPressed) { pitchDelta += 1f; anyKey = true; }
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) { rollTarget += keyboardMaxRoll; anyKey = true; }
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) { rollTarget -= keyboardMaxRoll; anyKey = true; }
            }

            if (anyKey) keyboardActiveUntil = Time.unscaledTime + 2.5f;

            keyboardPitchDeg = Mathf.Clamp(keyboardPitchDeg + pitchDelta * keyboardPitchSpeed * dt, -20f, 88f);
            keyboardRollDeg = Mathf.Lerp(keyboardRollDeg, rollTarget, 1f - Mathf.Exp(-dt * 10f));

            if (hasFiltered && !PhoneFresh) Invalidate();
            UsingKeyboard = arm != null && arm.Source == SignalLost.Core.Arm.ArmInputRouter.InputSource.KeyboardMouse ||
                            Time.unscaledTime < keyboardActiveUntil;

            if (UsingKeyboard)
            {
                UprightPitchDeg = keyboardPitchDeg;
                RightRollDeg = keyboardRollDeg;
            }
            else
            {
                UprightPitchDeg = phoneUprightDeg;
                RightRollDeg = phoneRollDeg;
            }
        }
    }
}
