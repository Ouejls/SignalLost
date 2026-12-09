using System;
using System.Collections.Generic;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;

namespace SignalLost.Core.Arm.Editor
{
    public static class HandInputContractChecks
    {
        public static string[] Run()
        {
            var results = new List<string>();
            var f = new HandInputFilter();
            var hand = new HandPointData { X = 0.5f, Y = 0.5f, Size = 0.2f };
            void Tick(float t, params HandPointData[] hands) => f.Step(hands, 16f / 9f, t, 1f / 60f);
            void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); results.Add(message); }
            for (var i = 0; i < 60; i++) Tick(i / 60f, hand);
            Check(!f.Calibrated, "Does not calibrate before one stable second");
            Tick(1.01f, hand);
            Check(f.Calibrated && Mathf.Abs(f.FrameSize.x - 0.5625f) < 0.001f && Mathf.Abs(f.FrameSize.y - 0.8f) < 0.001f, "Activity frame obeys 5*s0 by 4*s0 with camera aspect");
            hand.Grip = 0.8f; Tick(1.02f, hand); Tick(1.08f, hand);
            Check(!f.Grabbing, "Short grip pulse rejected by 0.1 second debounce");
            Tick(1.13f, hand);
            Check(f.Grabbing, "Stable grip above 0.7 grabs");
            hand.Grip = 0.6f; Tick(1.3f, hand);
            Check(f.Grabbing, "Hysteresis retains grab in 0.5 to 0.7 band");
            hand.Roll = 179f * Mathf.Deg2Rad; Tick(1.4f, hand); var before = f.RollDegrees;
            hand.Roll = -179f * Mathf.Deg2Rad; Tick(1.5f, hand);
            Check(Mathf.Abs(f.RollDegrees - before - 2f) < 0.01f, "Wrist angle crosses pi without a 358 degree jump");
            var spectator = new HandPointData { X = 0.98f, Y = 0.05f, Size = 0.06f, Grip = 1 };
            Tick(1.6f, spectator, hand);
            Check(f.Tracking && Vector2.Distance(f.Position, new Vector2(0.5f, 0.5f)) < 0.01f, "Out-of-frame spectator ignored regardless of array order");
            var position = f.Position;
            Tick(2f); Tick(2.9f);
            Check(f.Grabbing && f.Position == position, "Tracking loss freezes position and holds grab for less than one second");
            Tick(3.01f);
            Check(!f.Grabbing && f.Calibrated, "One second loss releases without recalibration");
            hand.Grip = 0; Tick(3.1f, hand);
            Check(f.Tracking && f.Calibrated, "Reacquisition uses the original calibrated frame");
            var calibratedCenter = f.Center;
            var calibratedSize = f.FrameSize;
            f.ResetTracking();
            Check(f.Calibrated && f.CalibrationProgress == 1f && f.Center == calibratedCenter && f.FrameSize == calibratedSize,
                "An exhibition scene change preserves the completed calibration");
            Check(!f.Tracking && !f.Grabbing && f.RollDegrees == 0, "New scenes must acquire fresh tracking, grip and wrist samples");
            f.Reset();
            Check(!f.Calibrated && !f.Grabbing, "Explicit recalibration resets the input state");
            return results.ToArray();
        }
    }
}
