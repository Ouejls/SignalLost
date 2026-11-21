using UnityEngine;

namespace SignalLost.Prototypes.Level4Docking
{
    [System.Serializable]
    public sealed class DockingLatch
    {
        public enum Target { None, Valve, Lever, Wheel }
        public static readonly Vector2 ValvePosition = new(-2.65f, .45f);
        public static readonly Vector2 WheelPosition = new(0f, -.15f);
        public Vector2 LeverPosition => new(2.55f, .8f - Pull);
        public Vector2 Cursor { get; private set; }
        public Target Held { get; private set; }
        public float Valve { get; private set; }
        public float Pull { get; private set; }
        public float Twist { get; private set; }
        public float Wheel { get; private set; }
        public bool ValveClosed => Valve >= 90f;
        public bool Locked => Twist >= 90f;
        public bool Open => Wheel >= 180f;
        private float previousRoll, previousY;
        private bool wasGripping;
        public void Release() { Held = Target.None; wasGripping = true; }
        public void Reset() { Valve = Pull = Twist = Wheel = 0f; Release(); }
        public void SkipLock() { Pull = 1.6f; Twist = 90f; Release(); }

        public void Advance(Vector2 hand, bool grip, float roll, bool tracking, float leakAge)
        {
            if (!tracking) { Release(); return; }
            Cursor = hand;
            if (!Locked && Held != Target.Lever && hand.x > 1.35f && hand.x < 3.4f && Mathf.Abs(hand.y) < 1.55f)
                Cursor += Vector2.right * Mathf.Lerp(.45f, 1.0f, Mathf.Clamp01(leakAge / 30f)) * (ValveClosed ? 1f / 3f : 1f);
            if (!grip) Held = Target.None;
            if (grip && !wasGripping)
            {
                if (Locked && !Open && Vector2.Distance(Cursor, WheelPosition) < 1f) Held = Target.Wheel;
                else if (!Locked && Vector2.Distance(Cursor, LeverPosition) < .48f) Held = Target.Lever;
                else if (!Locked && !ValveClosed && Vector2.Distance(Cursor, ValvePosition) < .58f) Held = Target.Valve;
                previousRoll = roll;
                previousY = hand.y;
            }
            wasGripping = grip;
            float turn = Mathf.Max(0f, Mathf.DeltaAngle(previousRoll, roll));
            switch (Held)
            {
                case Target.Valve:
                    Valve = Mathf.Min(90f, Valve + turn);
                    if (ValveClosed) Release();
                    break;
                case Target.Lever:
                    if (Pull < 1.6f) Pull = Mathf.Clamp(Pull + previousY - hand.y, 0f, 1.6f);
                    else Twist = Mathf.Min(90f, Twist + turn);
                    Cursor = LeverPosition;
                    if (Locked) Release();
                    break;
                case Target.Wheel:
                    Wheel = Mathf.Min(180f, Wheel + turn);
                    if (Open) Release();
                    break;
            }
            previousY = hand.y;
            previousRoll = roll;
        }
    }
}
