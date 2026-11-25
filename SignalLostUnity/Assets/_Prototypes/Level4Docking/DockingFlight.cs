using UnityEngine;

namespace SignalLost.Prototypes.Level4Docking
{
    // The ring retains angular momentum. Steering tilts are rate commands.
    [System.Serializable]
    public sealed class DockingFlight
    {
        [Min(1f)] public float torque = 7f;
        [Min(0f)] public float drag = .015f;
        [Min(.1f)] public float axisTolerance = 2.5f;
        public enum Outcome { Flying, Acquired, Impact, Docked, Recovery }
        public float RingAngle { get; private set; }
        public float RingSpeed { get; private set; }
        public float ShipAngle { get; private set; }
        public float Distance { get; private set; }
        public float Hold { get; private set; }
        public float Recovery { get; private set; }
        public Vector2 RingAxis { get; private set; }
        public Vector2 ShipAxis { get; private set; }
        public bool Fault { get; private set; }
        public float ShipSpeed => Fault ? 35f : 20f;
        public float AngleError => Mathf.DeltaAngle(RingAngle, ShipAngle);
        public float AngleLimit => Mathf.Lerp(5f, 15f, Distance);
        public float RateLimit => Mathf.Lerp(2f, 6f, Distance);
        public bool Synchronous => Mathf.Abs(AngleError) <= AngleLimit && Mathf.Abs(ShipSpeed - RingSpeed) <= RateLimit;
        public void InterruptSync() => Hold = 0f;
        private Vector2 tiltSpeed;
        private float driftTime;

        public void Reset()
        {
            RingAngle = RingSpeed = Hold = Recovery = driftTime = 0f;
            ShipAngle = 35f;
            Distance = 1f;
            RingAxis = ShipAxis = tiltSpeed = Vector2.zero;
            Fault = false;
        }

        public void StartFault()
        {
            Fault = true;
            Hold = 0f;
            Distance = .78f;
        }

        public Outcome Advance(float dt, float wheel, Vector2 tilt)
        {
            RingSpeed = Mathf.Clamp(RingSpeed + (wheel * torque - drag * RingSpeed) * dt, -60f, 60f);
            RingAngle = Mathf.Repeat(RingAngle + RingSpeed * dt, 360f);
            ShipAngle = Mathf.Repeat(ShipAngle + ShipSpeed * dt, 360f);
            if (!Fault)
            {
                Distance = Mathf.Max(.78f, Distance - dt * .009f);
                Hold = Synchronous ? Hold + dt : 0f;
                if (Hold < 2f) return Outcome.Flying;
                StartFault();
                return Outcome.Acquired;
            }

            tiltSpeed = Vector2.Lerp(tiltSpeed, tilt * 11f, 1f - Mathf.Exp(-dt * 6f));
            RingAxis = Vector2.ClampMagnitude(RingAxis + tiltSpeed * dt, 15f);
            if (Recovery > 0f)
            {
                ShipAxis = Vector2.MoveTowards(ShipAxis, Vector2.zero, 5f * dt);
                Recovery = Mathf.Max(0f, Recovery - dt);
                if (Recovery == 0f) driftTime = 0f;
                return Outcome.Flying;
            }
            driftTime += dt;
            ShipAxis = new Vector2(7f * Mathf.Sin(driftTime * .16f), 5f * Mathf.Sin(driftTime * .25f));
            if ((ShipAxis - RingAxis).magnitude > 18f)
            {
                Recovery = 5f;
                return Outcome.Recovery;
            }
            Distance = Mathf.Max(0f, Distance - dt / 34f);
            if (Distance > 0f) return Outcome.Flying;
            if (Synchronous && (ShipAxis - RingAxis).magnitude <= axisTolerance) return Outcome.Docked;
            Distance = 1f / 3f;
            return Outcome.Impact;
        }
    }
}
