using UnityEngine;
using UnityEngine.InputSystem;
using SignalLost.Prototypes.Departure;
using SignalLost.Prototypes.PhoneTerminal;

namespace SignalLost.Prototypes.Level4Docking
{
    public sealed class DockingControls : MonoBehaviour
    {
        public bool KeyboardMode => DepartureSession.KeyboardMode;
        public bool Ready => KeyboardMode || (Terminal.IsOnline && !Terminal.Instance.PhoneInBackground &&
            calibrated && Time.unscaledTime - lastSample < .6f);
        public float Wheel { get; private set; }
        public Vector2 Tilt { get; private set; }
        private bool calibrated;
        private float lastSample = -10f;
        private Vector3 gravity, neutral, phone;
        private float stillSince = -1f;
        private Vector3 referenceDown;
        private float referenceYaw;

        private void OnEnable()
        {
            Terminal.MotionReceived += Sample;
            Terminal.Connected += ResetNeutral;
            Terminal.LifecycleChanged += Background;
            Terminal.InputReceived += Button;
        }
        private void OnDisable()
        {
            Terminal.MotionReceived -= Sample;
            Terminal.Connected -= ResetNeutral;
            Terminal.LifecycleChanged -= Background;
            Terminal.InputReceived -= Button;
        }
        public void ResetNeutral()
        {
            calibrated = false;
            stillSince = -1f;
            phone = Vector3.zero;
        }
        private void Background(bool background) => ResetNeutral();
        private void Button(InputData d) { if (d.Widget == "calibrate" && d.IsPress) ResetNeutral(); }
        private static float Map(float angle, float dead, float full) =>
            Mathf.Sign(angle) * Mathf.InverseLerp(dead, full, Mathf.Abs(angle));

        private void Sample(MotionData m)
        {
            var g = new Vector3(m.Gx, m.Gy, m.Gz);
            if (g.sqrMagnitude < 1f) return;
            var now = Time.unscaledTime;
            if (now - lastSample >= .6f) ResetNeutral();
            float blend = 1f - Mathf.Exp(-Mathf.Max(.001f, now - lastSample) / .09f);
            gravity = calibrated ? Vector3.Lerp(gravity, g.normalized, blend) : g.normalized;
            lastSample = now;
            if (new Vector2(gravity.x, gravity.y).magnitude < .25f) { ResetNeutral(); return; }
            // In the portrait device frame gravity turns counterclockwise when the phone turns clockwise.
            var angles = new Vector3(Mathf.Atan2(gravity.x, -gravity.y) * Mathf.Rad2Deg,
                Mathf.Asin(Mathf.Clamp(gravity.normalized.z, -1f, 1f)) * Mathf.Rad2Deg, m.Alpha * Mathf.Rad2Deg);
            if (!calibrated)
            {
                // Ignore the motion of lifting the device off the table.
                if (Mathf.Abs(gravity.z) > .55f) { stillSince = -1f; return; }
                if (stillSince < 0f || Vector3.Angle(referenceDown, gravity) > 4f ||
                    Mathf.Abs(Mathf.DeltaAngle(referenceYaw, angles.z)) > 5f)
                {
                    referenceDown = gravity;
                    referenceYaw = angles.z;
                    stillSince = now;
                }
                if (now - stillSince < .35f) return;
                neutral = angles;
                calibrated = true;
            }
            phone = new Vector3(Map(Mathf.DeltaAngle(neutral.x, angles.x), 5, 60),
                Map(Mathf.DeltaAngle(neutral.y, angles.y), 3, 30),
                Map(Mathf.DeltaAngle(neutral.z, angles.z), 5, 35));
        }

        public void Read()
        {
            var k = Keyboard.current;
            if (k != null && k.tabKey.wasPressedThisFrame) DepartureSession.KeyboardMode = !KeyboardMode;
            if (k != null && k.cKey.wasPressedThisFrame) ResetNeutral();
            if (k != null && !Terminal.IsOnline && (k.aKey.isPressed || k.dKey.isPressed)) DepartureSession.KeyboardMode = true;
            Wheel = 0f;
            Tilt = Vector2.zero;
            if (!Ready) return;
            if (KeyboardMode && k != null)
            {
                Wheel = (k.dKey.isPressed ? 1f : 0f) - (k.aKey.isPressed ? 1f : 0f);
                Tilt = new Vector2((k.rightArrowKey.isPressed ? 1 : 0) - (k.leftArrowKey.isPressed ? 1 : 0),
                    (k.upArrowKey.isPressed ? 1 : 0) - (k.downArrowKey.isPressed ? 1 : 0));
            }
            else { Wheel = phone.x; Tilt = new Vector2(phone.z, phone.y); }
        }
    }
}
