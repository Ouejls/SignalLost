using System;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;

namespace SignalLost.Core.Arm
{
    // Pure state machine: timestamps are supplied by the caller, so calibration/loss are testable.
    public sealed class HandInputFilter
    {
        public bool Calibrated { get; private set; }
        public bool Tracking { get; private set; }
        public bool Grabbing { get; private set; }
        public Vector2 Position { get; private set; } = new(0.5f, 0.5f);
        public float RollDegrees { get; private set; }
        public float CalibrationProgress { get; private set; }
        public float LostFor { get; private set; }
        public Vector2 Center { get; private set; }
        public Vector2 FrameSize { get; private set; }
        public float EnterThreshold = 0.7f, ExitThreshold = 0.5f, Debounce = 0.1f, LostRelease = 1f, Smoothing = 0.065f;
        private Vector2 candidate, lastHand;
        private float stableSince = -1, lostSince = -1, pendingSince, lastRoll, unwrappedRoll, sizeSum;
        private int calibrationSamples;
        private bool rollSeeded, pendingGrip, wasTracking;

        public void Reset()
        {
            Calibrated = false;
            ResetTracking();
        }

        // A new scene needs a fresh grip and wrist sample, even when the same visitor is still playing.
        public void ResetTracking()
        {
            Tracking = Grabbing = wasTracking = rollSeeded = false;
            stableSince = lostSince = -1;
            CalibrationProgress = Calibrated ? 1f : 0f;
            LostFor = 0f;
            RollDegrees = unwrappedRoll = 0;
            pendingGrip = false;
            pendingSince = 0;
            if (!Calibrated) Position = new Vector2(0.5f, 0.5f);
        }
        public void Step(HandPointData[] hands, float cameraAspect, float now, float dt)
        {
            hands ??= Array.Empty<HandPointData>();
            HandPointData chosen = null;
            var best = float.PositiveInfinity;
            var reference = Calibrated && wasTracking ? lastHand : Calibrated ? Center : new Vector2(0.5f, 0.5f);
            foreach (var hand in hands)
            {
                if (hand == null || !hand.IsFinite || hand.Size <= 0) continue;
                var p = new Vector2(hand.X, hand.Y);
                if (Calibrated && (Mathf.Abs(p.x - Center.x) > FrameSize.x * 0.75f || Mathf.Abs(p.y - Center.y) > FrameSize.y * 0.75f)) continue;
                var distance = (p - reference).sqrMagnitude;
                if (distance < best) { best = distance; chosen = hand; }
            }
            Tracking = chosen != null;
            if (!Tracking)
            {
                if (lostSince < 0) lostSince = now;
                LostFor = now - lostSince;
                if (LostFor >= LostRelease) Grabbing = pendingGrip = false;
                if (!Calibrated) { stableSince = -1; CalibrationProgress = 0; }
                wasTracking = false;
                return;
            }
            LostFor = 0;
            lostSince = -1;
            var point = new Vector2(chosen.X, chosen.Y);
            if (!Calibrated)
            {
                if (stableSince < 0 || Vector2.Distance(candidate, point) >= 0.02f)
                { stableSince = now; candidate = point; sizeSum = 0; calibrationSamples = 0; }
                sizeSum += chosen.Size;
                calibrationSamples++;
                CalibrationProgress = Mathf.Clamp01(now - stableSince);
                if (CalibrationProgress < 1f) return;
                Center = point;
                var size = Mathf.Clamp(sizeSum / Mathf.Max(1, calibrationSamples), 0.02f, 0.5f);
                FrameSize = new Vector2(5f * size / Mathf.Max(0.1f, cameraAspect), 4f * size);
                lastHand = point;
                Calibrated = true;
                rollSeeded = false;
                pendingSince = now;
            }
            var mapped = new Vector2(Mathf.Clamp01((point.x - Center.x) / FrameSize.x + 0.5f), Mathf.Clamp01((point.y - Center.y) / FrameSize.y + 0.5f));
            Position = Vector2.Lerp(Position, mapped, 1f - Mathf.Exp(-Mathf.Max(0, dt) / Mathf.Max(0.001f, Smoothing)));
            var degrees = chosen.Roll * Mathf.Rad2Deg;
            if (!rollSeeded) { lastRoll = degrees; unwrappedRoll = degrees; rollSeeded = true; }
            else
            {
                // Reacquisition must not rotate a held part to a new wrist angle in one jump.
                if (wasTracking) unwrappedRoll += Mathf.DeltaAngle(lastRoll, degrees);
                lastRoll = degrees;
            }
            RollDegrees = unwrappedRoll;
            var strength = Mathf.Max(chosen.Pinch, chosen.Grip);
            var desired = Grabbing ? strength >= ExitThreshold : strength > EnterThreshold;
            if (desired != pendingGrip) { pendingGrip = desired; pendingSince = now; }
            if (desired != Grabbing && now - pendingSince >= Debounce) Grabbing = desired;
            lastHand = point;
            wasTracking = true;
        }
    }
}
