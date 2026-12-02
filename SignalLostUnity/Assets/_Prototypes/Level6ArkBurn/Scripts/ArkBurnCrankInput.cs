using UnityEngine;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    /// <summary>L6 only: preserve the grip across brief losses without inventing wheel travel.</summary>
    public sealed class ArkBurnCrankInput
    {
        public bool Held { get; private set; }
        public bool Acquired { get; private set; }
        public bool Driving { get; private set; }
        public float TrackingGrace = .45f;
        public float GripGrace = .20f;
        private float lastTrackedAt, lastGripAt, previousAngle, settleUntil;
        private bool seeded;

        public void Reset()
        {
            Held = Acquired = Driving = seeded = false;
            lastTrackedAt = lastGripAt = float.NegativeInfinity;
            settleUntil = 0f;
        }

        public float Step(bool ready, bool grabbing, bool hovering, Vector2 offset, float now, float dt)
        {
            Acquired = Driving = false;
            if (ready) lastTrackedAt = now;
            if (ready && grabbing) lastGripAt = now;
            if (Held && (now - lastTrackedAt > TrackingGrace || (ready && !grabbing && now - lastGripAt > GripGrace)))
                Held = seeded = false;

            // A held fist may enter the capture zone; no extra open/close cycle is necessary.
            if (!Held && ready && grabbing && hovering) Held = Acquired = true;
            if (!Held) return 0f;
            if (!ready || !grabbing || offset.magnitude < .06f)
            {
                seeded = false;
                settleUntil = now + .10f;
                return 0f;
            }

            var angle = Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg;
            var delta = -Mathf.DeltaAngle(previousAngle, angle);
            previousAngle = angle;
            if (!seeded || now < settleUntil || dt <= 0f)
            {
                seeded = true;
                return 0f;
            }
            // Reject reacquisition/landmark jumps rather than clamping them into useful rotation.
            if (Mathf.Abs(delta) > Mathf.Min(80f, Mathf.Max(25f, 900f * dt)))
            {
                settleUntil = now + .10f;
                return 0f;
            }
            Driving = true;
            return delta;
        }
    }
}
