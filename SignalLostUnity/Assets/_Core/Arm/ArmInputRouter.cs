using System;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using PhoneTouchPhase = SignalLost.Prototypes.PhoneTerminal.TouchPhase;

namespace SignalLost.Core.Arm
{
    [DefaultExecutionOrder(-50)]
    public sealed class ArmInputRouter : MonoBehaviour
    {
        public enum InputSource { Hand, PhoneTouch, KeyboardMouse }
        [SerializeField] private InputSource source = InputSource.Hand;
        [SerializeField] private bool twistEnabled = true;
        [SerializeField] private float keyboardTurnSpeed = 100f;
        public InputSource Source => source;
        public bool TwistEnabled { get => twistEnabled; set => twistEnabled = value; }
        public Vector2 Position { get; private set; } = new(0.5f, 0.5f);
        public bool Grabbing { get; private set; }
        public float RollDegrees { get; private set; }
        public float CalibrationProgress => source == InputSource.Hand ? hand.CalibrationProgress : 1f;
        public bool Ready => source switch { InputSource.Hand => hand.Calibrated, InputSource.PhoneTouch => Terminal.IsOnline, _ => true };
        public bool Tracking => source switch { InputSource.Hand => hand.Tracking, InputSource.PhoneTouch => Terminal.IsOnline && !Terminal.Instance.PhoneInBackground, _ => true };
        public bool WeakSignal => source == InputSource.Hand && Ready && !hand.Tracking;
        public event Action SourceChanged;
        public Func<Vector2, Vector2> MousePositionMapper;
        public HandInputFilter HandFilter => hand;
        private HandInputFilter hand = new();
        private bool usingExhibitionHand, calibratedOnEntry;
        public bool HasCarriedHandCalibration => calibratedOnEntry && hand.Calibrated;
        private Vector2 phonePosition = new(0.5f, 0.5f);
        private int touchId = -1;
        private bool phoneGrab, phoneRollSeeded, forceRelease;
        private float phoneRoll, mouseRoll;
        private Quaternion previousPhoneAttitude;

        private void OnEnable()
        {
            Terminal.TouchReceived += OnTouch;
            Terminal.MotionReceived += OnMotion;
            Terminal.Disconnected += OnDisconnected;
            Terminal.LifecycleChanged += OnLifecycle;
            Terminal.Connected += OnPhoneConnected;
        }
        private void OnDisable()
        {
            Terminal.TouchReceived -= OnTouch;
            Terminal.MotionReceived -= OnMotion;
            Terminal.Disconnected -= OnDisconnected;
            Terminal.LifecycleChanged -= OnLifecycle;
            Terminal.Connected -= OnPhoneConnected;
        }
        public void UseExhibitionHand(HandInputFilter runHand)
        {
            hand = runHand;
            usingExhibitionHand = true;
            calibratedOnEntry = hand.Calibrated;
            hand.ResetTracking();
            forceRelease = true;
        }

        public void SelectSource(InputSource value)
        {
            if (source == value) return;
            source = value;
            Grabbing = phoneGrab = false;
            touchId = -1;
            forceRelease = true;
            if (value == InputSource.Hand)
            {
                if (usingExhibitionHand) hand.ResetTracking();
                else hand.Reset();
            }
            SourceChanged?.Invoke();
        }
        public void Recalibrate()
        {
            hand.Reset();
            Grabbing = phoneGrab = false;
            touchId = -1;
            phoneRollSeeded = false;
            mouseRoll = RollDegrees = 0;
            forceRelease = true;
        }
        public void RequireRelease() => forceRelease = true;
        private void OnPhoneConnected() { phoneRollSeeded = false; phoneGrab = false; touchId = -1; }
        private void OnDisconnected(string reason) { phoneGrab = false; touchId = -1; }
        private void OnLifecycle(bool background) { if (background) { phoneGrab = false; touchId = -1; } }
        private void OnTouch(TouchData touch)
        {
            if (source != InputSource.PhoneTouch) return;
            if (touch.Phase == PhoneTouchPhase.Down && touchId < 0) touchId = touch.Id;
            if (touch.Id != touchId) return;
            phonePosition = new Vector2(Mathf.Clamp01(touch.X), Mathf.Clamp01(touch.Y));
            phoneGrab = touch.Phase != PhoneTouchPhase.Up;
            if (!phoneGrab) touchId = -1;
        }
        private void OnMotion(MotionData motion)
        {
            // The shared phone coordinate conversion is the same one used by the gyro prototype.
            var attitude = PhoneAttitude.Attitude(motion);
            if (!phoneRollSeeded) { phoneRollSeeded = true; phoneRoll = 0; }
            else
            {
                var delta = Quaternion.Inverse(previousPhoneAttitude) * attitude;
                // Swing/twist decomposition about the phone's own screen normal works at any holding angle.
                var clockwise = -2f * Mathf.Atan2(delta.z, delta.w) * Mathf.Rad2Deg;
                phoneRoll += Mathf.DeltaAngle(0, clockwise);
            }
            previousPhoneAttitude = attitude;
        }
        private void Update()
        {
            bool grip;
            float roll;
            switch (source)
            {
                case InputSource.Hand:
                    var transport = HandTransport.Instance;
                    var aspect = transport == null ? 16f / 9f : (float)transport.Camera.W / Mathf.Max(1, transport.Camera.H);
                    hand.Step(transport != null && transport.Fresh ? transport.Hands : Array.Empty<HandPointData>(), aspect, Time.unscaledTime, Time.unscaledDeltaTime);
                    Position = hand.Position;
                    grip = hand.Grabbing;
                    roll = hand.RollDegrees;
                    break;
                case InputSource.PhoneTouch:
                    Position = Vector2.Lerp(Position, phonePosition, 1f - Mathf.Exp(-Time.unscaledDeltaTime / 0.04f));
                    grip = phoneGrab && Terminal.IsOnline && !Terminal.Instance.PhoneInBackground;
                    roll = phoneRoll;
                    break;
                default:
                    var mouse = Mouse.current;
                    var keyboard = Keyboard.current;
                    var overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                    if (mouse != null)
                    {
                        var p = mouse.position.ReadValue();
                        Position = MousePositionMapper != null ? MousePositionMapper(p) : new Vector2(Mathf.Clamp01(p.x / Mathf.Max(1, Screen.width)), 1f - Mathf.Clamp01(p.y / Mathf.Max(1, Screen.height)));
                        if (!overUi) mouseRoll -= mouse.scroll.ReadValue().y / 120f * 15f;
                    }
                    if (keyboard != null && !overUi)
                        mouseRoll += ((keyboard.eKey.isPressed ? 1 : 0) - (keyboard.qKey.isPressed ? 1 : 0)) * keyboardTurnSpeed * Time.unscaledDeltaTime;
                    grip = mouse != null && mouse.leftButton.isPressed && !overUi;
                    roll = mouseRoll;
                    break;
            }
            if (forceRelease) { if (!grip) forceRelease = false; grip = false; }
            Grabbing = grip;
            RollDegrees = twistEnabled ? roll : 0f;
        }
    }
}
