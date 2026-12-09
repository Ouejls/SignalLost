using System;
using System.IO;
using System.Reflection;
using SignalLost.Core.Arm;
using SignalLost.Core.UI;
using SignalLost.Core.Narrative;
using SignalLost.Prototypes.Level1Maintenance;
using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SignalLost.Prototypes.Level6ArkBurn.Editor
{
    /// <summary>Checks real scene HUD wiring and renders each instrument mode without starting a server.</summary>
    public static class ArkBurnHudValidation
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [MenuItem("SignalLost/终局关（方舟转向与点火）/校验统一 HUD")]
        public static void Validate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play Mode before validating the HUD.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var output = Path.GetFullPath("Logs/ArkBurnHud");
            Directory.CreateDirectory(output);
            try
            {
                EditorSceneManager.OpenScene(Level6ArkBurnBuilder.ScenePath);
                var level = Object.FindFirstObjectByType<ArkBurnLevel>();
                Invoke(level, "Awake");
                Invoke(level.visuals, "Awake");
                // The pixel assertions below target the 1920x1080 captures, not
                // the headless editor's current Game View aspect ratio.
                level.visuals.mainCamera.aspect=1920f/1080f;
                level.arm.SelectSource(ArmInputRouter.InputSource.KeyboardMouse);
                var hud = level.hud;
                Invoke(hud, "Awake");
                ValidateSteering(level);
                var root = level.transform.Find("ArkBurnHUD");
                var instrument = root.GetComponentInChildren<ArkBurnInstrument>();
                var banner = root.GetComponentInChildren<MaintenanceTaskBanner>();
                var camera = level.visuals.mainCamera;
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = .2f;
                void Stage(ArkBurnLevel.Stage stage)
                {
                    typeof(ArkBurnLevel).GetProperty("CurrentStage").SetValue(level, stage);
                    level.visuals.SetJettisonShot(stage is ArkBurnLevel.Stage.Jettison or ArkBurnLevel.Stage.JettisonDeparture);
                    level.visuals.SetFlightView(stage is ArkBurnLevel.Stage.Slew or ArkBurnLevel.Stage.ThrottleMaxQ);
                    level.visuals.SetTrimTarget(stage == ArkBurnLevel.Stage.ThrottleMaxQ, 0);
                    level.visuals.SetCameraAnglesOffset(stage switch
                    {
                        ArkBurnLevel.Stage.Slew => -3,
                        ArkBurnLevel.Stage.SafetyLatch or ArkBurnLevel.Stage.ThrottleMaxQ => 9,
                        ArkBurnLevel.Stage.ThrottleDetent => 13,
                        ArkBurnLevel.Stage.ThrottlePreheat or ArkBurnLevel.Stage.RedlineOverride => 12,
                        _ => 0,
                    });
                    level.visuals.UpdateCameraRig(4);
                    hud.SetHeader("", 0);
                    hud.SetReticle(false, Vector2.zero, false, false);
                    hud.SetFlywheelHud(false, 0, 0);
                    hud.SetSlewHud(false, Vector2.zero, 0, 0, 0, 0, false);
                    hud.SetThrottleHud(false, false, false, false, 0, 0, 0, false, false, 0, 1);
                    hud.SetCenterMessage(null);
                    typeof(ArkBurnHud).GetField("completionUntil", Private).SetValue(hud, -1f);
                }
                void Draw(string name)
                {
                    if (level.CurrentStage == ArkBurnLevel.Stage.ThrottleMaxQ)
                        level.visuals.SetTrimTarget(true, (float)typeof(ArkBurnHud).GetField("trim", Private).GetValue(hud));
                    Invoke(hud, "LateUpdate");
                    var requested = (ArkBurnInstrument.Reading)typeof(ArkBurnHud).GetMethod("CurrentReading", Private).Invoke(hud, null);
                    instrument.Present(requested, 2);
                    var message = (string)typeof(ArkBurnHud).GetField("objective", Private).GetValue(hud);
                    banner.Present(false, level.CurrentStage.ToString(), message, 8);
                    // Finish any queued previous-stage collapse before checking
                    // the still capture; play-mode timing is tested separately.
                    banner.Present(false, level.CurrentStage.ToString(), message, 8);
                    Capture(camera, Path.Combine(output, name + ".png"), 1920, 1080);
                }
                Check(root.Find("CenterCard") == null && !root.Find("Feedback").gameObject.activeSelf, "Old feedback panels must be absent or inactive.");
                Check(!root.Find("CurrentObjective/Stage").gameObject.activeSelf, "The two-line header must be replaced.");
                Check(!root.Find("Controls").gameObject.activeSelf, "Staff controls start hidden.");
                Check(instrument.transform.Find("LeftValue").GetComponent<Text>().font == MaintenanceArcIndicator.ReadoutFont, "Digits must use packaged B612 Mono.");
                Check(new GameObject("L1BannerDefaults", typeof(RectTransform)).AddComponent<MaintenanceTaskBanner>().LevelTitle == "第一关 · 例行检修", "L1's default title must remain intact.");

                Stage(ArkBurnLevel.Stage.Jettison);
                hud.SetFlywheelHud(true, .5f, .5f);
                Draw("01-unfocused");
                Check(instrument.ReadoutReveal == 0 && instrument.FocusReveal == 0, "No target means a clean center.");
                hud.SetReticle(true, Vector2.one * .5f, true, true, "小手轮");
                Draw("02-flywheel");
                Check(instrument.DisplayedReading.Fill == .5f && instrument.DisplayedReading.Held, "Flywheel progress and grip must use actual state.");
                Check(level.visuals.smallWheelPivot.localScale == Vector3.one * ArkBurnVisuals.HandWheelScale, "The physical handwheel must be enlarged without moving its pivot.");
                Check(instrument.DisplayedReading.HalfSeparation == ArkBurnInstrument.FlywheelHalfSeparation &&
                    instrument.transform.Find("LeftValue").GetComponent<RectTransform>().anchoredPosition.x < -270,
                    "Flywheel arcs and their readings must move outward together.");
                var wheelEdge = camera.WorldToViewportPoint(level.visuals.smallWheelPivot.TransformPoint(Vector3.right * .23f));
                Check((wheelEdge.x - .5f) * 1920 < (66 - 3.5f + ArkBurnInstrument.FlywheelHalfSeparation) * 2,
                    "The larger handwheel must stay inside the widened inner arcs.");
                hud.SetReticle(false, Vector2.zero, false, true, "小手轮");
                Invoke(hud, "LateUpdate");
                Check(instrument.DisplayedReading.Held, "Actual retained crank grip must survive the tracking grace period.");
                instrument.Present(default, .12f);
                Check(instrument.ReadoutReveal > 0 && instrument.FocusReveal == 1, "Outer arc retracts before grip.");
                instrument.Present(default, .2f);
                Check(instrument.ReadoutReveal == 0 && instrument.FocusReveal > 0, "Inner arc closes after readings.");
                hud.SetFlywheelHud(false, 1, 0);
                hud.SetReticle(false, Vector2.zero, false, false);
                Draw("03-flywheel-complete");
                Check(instrument.DisplayedReading.Fill == 1, "Automatic release must retain green completion.");

                Stage(ArkBurnLevel.Stage.Slew);
                hud.SetSlewHud(true, new Vector2(1, .1f).normalized, 30, 12.3f, 0, .55f, false, 12, 6, Vector2.left * 12.3f);
                hud.SetFlightDemo(ArkBurnLevel.Stage.Slew, 7);
                Draw("04-slew");
                Check(instrument.DisplayedReading.HalfSeparation == 0, "Only flywheel mode widens the arcs.");
                Check(instrument.DisplayedReading.Right == 12.3f && instrument.DisplayedReading.Caption == "", "Slew keeps precise readings without printing thresholds.");
                Check(banner.DisplayedText == "倾斜手机转向，对准目标航向", "Slew title must include the target heading instruction.");
                Check(root.Find("StructuralLoad") == null && root.Find("StructuralLoadLabel") == null, "Structural load must use the inner arcs, not a separate bar.");
                var load = instrument.materialForRendering.GetVector("_InnerLoad");
                Check(load.x == 1 && Mathf.Abs(load.y - .55f) < .001f, "The inner arcs must receive actual load.");
                var directions = root.Find("SteeringDirections").GetComponent<ArkBurnDirectionGraphic>();
                Check(root.Find("SteeringMap") == null && root.Find("EscapeDirection") == null &&
                    directions.rectTransform.anchoredPosition == Vector2.zero && !directions.raycastTarget,
                    "Only the two centered, non-interactive steering symbols belong on the HUD.");
                Check(MarkerBounds(directions, CoreHud.Cyan) is Bounds left && left.min.x < -30 && Mathf.Abs(left.max.x) < .01f &&
                    MarkerBounds(directions, CoreHud.Amber) is Bounds right && right.center.x > 160 && right.center.y > 10,
                    "Opposite bearings must show a leftward motion arrow and an independent target to the right.");
                SignalLost.Core.UI.ExhibitLanguage.Select(true);
                hud.SetHeader("", 0);
                hud.SetFlightDemo(ArkBurnLevel.Stage.Slew, 7);
                hud.SetSlewHud(true, new Vector2(-1, -.25f).normalized, 30, 12.3f, 0, .55f, false, 12, 6, new Vector2(1, 1).normalized * 12.3f);
                Draw("04b-slew-en");
                Check(banner.DisplayedText == "Tilt the phone to align the Ark with its target heading." &&
                    MarkerBounds(directions, CoreHud.Cyan) is Bounds upRight && upRight.max.x > 20 && upRight.max.y > 20 &&
                    MarkerBounds(directions, CoreHud.Amber) is Bounds downLeft && downLeft.center.x < -160 && downLeft.center.y < -35,
                    "English uses the same screen axes for velocity and target as Chinese.");
                Capture(camera, Path.Combine(output, "04c-slew-en-720.png"), 1280, 720);
                SignalLost.Core.UI.ExhibitLanguage.Select(false);
                hud.SetHeader("", 0);
                hud.SetFlightDemo(ArkBurnLevel.Stage.Slew, 7);
                hud.SetSlewHud(true, Vector2.right, 11, 5, .5f, .3f, false, 12, 6, Vector2.down * 5);
                Draw("05-locking");
                Check(instrument.DisplayedReading.Fill == .5f && !MarkerBounds(directions, CoreHud.Amber).HasValue &&
                    MarkerBounds(directions, CoreHud.Cyan) is Bounds down && down.min.y < -20,
                    "Entering the assisted lock window clears the target cue while real motion remains visible.");
                hud.SetSlewHud(true, Vector2.right, 5, 7, 0, 1, true, 12, 6);
                Draw("06-overload");
                Check(instrument.DisplayedReading.Cooling && instrument.DisplayedReading.Caption.Contains("冷却"), "Overload must remain explicit.");
                Check(instrument.materialForRendering.GetVector("_Alarm").x == 1, "Cooling must alarm both arcs.");
                Color innerPeak = default, outerPeak = default;
                Capture(camera, Path.Combine(output, "06a-cooling-bright.png"), 1920, 1080, pixels =>
                {
                    innerPeak = pixels.GetPixel(960 + 132, 540);
                    outerPeak = pixels.GetPixel(960 + 208, 540);
                    Check(innerPeak.r > innerPeak.g * 1.5f && outerPeak.r > outerPeak.g * 1.5f, "Both rendered rings must flash red, independently of load/lock fill.");
                }, () => instrument.canvasRenderer.GetMaterial().SetVector("_Alarm", new Vector4(1, ArkBurnInstrument.AlarmBrightness(0), 0, 0)));
                Capture(camera, Path.Combine(output, "06b-cooling-dim.png"), 1920, 1080, pixels =>
                {
                    var innerDim = pixels.GetPixel(960 + 132, 540);
                    var outerDim = pixels.GetPixel(960 + 208, 540);
                    Check(innerDim.r < innerPeak.r * .75f && outerDim.r < outerPeak.r * .75f,
                        $"Both rings must visibly pulse together during cooling: inner {innerPeak} -> {innerDim}, outer {outerPeak} -> {outerDim}.");
                }, () => instrument.canvasRenderer.GetMaterial().SetVector("_Alarm", new Vector4(1, ArkBurnInstrument.AlarmBrightness(.2f), 0, 0)));
                hud.SetSlewHud(true, Vector2.right, 1, 0, 1, .1f, false, 12, 6);
                Draw("06b-locked");
                Check(!MarkerBounds(directions, CoreHud.Cyan).HasValue, "A stationary Ark must not indicate motion.");
                Check(instrument.DisplayedReading.Fill == 1, "Completed lock must retain a full instrument.");

                Stage(ArkBurnLevel.Stage.SafetyLatch);
                hud.SetFlightDemo(ArkBurnLevel.Stage.SafetyLatch, 0);
                hud.SetReticle(true, Vector2.zero, true, false, "安全总闸");
                Draw("07-latch");
                Check(instrument.ReadoutReveal == 1 && instrument.FocusReveal == 1 && instrument.DisplayedReading.Fill == 0 && instrument.DisplayedReading.Caption.Contains("向下"), "Ignition starts with persistent zero thrust and independent latch focus.");
                Stage(ArkBurnLevel.Stage.ThrottleDetent);
                hud.SetThrottleHud(true, true, false, false, 0, 0, 40, false, false, 0, .46f);
                Draw("08-pickup");
                Stage(ArkBurnLevel.Stage.ThrottlePreheat);
                hud.SetThrottleHud(true, true, true, false, .3f, .55f, 30, false, false, 0, .46f);
                Draw("09-hydraulic");
                Check(Mathf.Abs(instrument.DisplayedReading.Left - 30) < .001f && Mathf.Abs(instrument.DisplayedReading.Right - 55) < .001f && Mathf.Abs(instrument.DisplayedReading.Fill - .3f) < .001f, "The outer ring must remain actual 0-100% thrust, including preheat.");
                Stage(ArkBurnLevel.Stage.RedlineOverride);
                hud.SetReticle(true, Vector2.zero, true, true, "红色限位销");
                hud.SetThrottleHud(true, true, true, true, .6f, .6f, 20, false, false, 0, .46f);
                Draw("10-pin");
                Check(instrument.DisplayedReading.Thrust && instrument.materialForRendering.GetVector("_Thrust").x == 1,
                    "The persistent pin outer ring must use the thrust palette.");
                Capture(camera, Path.Combine(output, "10a-thrust-orange.png"), 1920, 1080, pixels =>
                {
                    var tint = pixels.GetPixel(1168, 540);
                    Check(tint.r > tint.g && tint.g > tint.b * 1.5f, "The filled 60% thrust arc must render orange.");
                });
                Check(instrument.ReadoutReveal == 1 && instrument.FocusReveal == 1 && Mathf.Abs(instrument.DisplayedReading.Fill - .6f) < .001f && instrument.DisplayedReading.Caption.Contains("向右"), "Pin focus must retain the actual 60% outer thrust reading.");
                hud.SetReticle(false, Vector2.zero, false, false);
                var pinUnfocused = (ArkBurnInstrument.Reading)typeof(ArkBurnHud).GetMethod("CurrentReading", Private).Invoke(hud, null);
                instrument.Present(pinUnfocused, .1f);
                Check(instrument.ReadoutReveal == 1 && instrument.FocusReveal > 0 && instrument.FocusReveal < 1, "Losing pin focus must retract only the inner ring.");
                Draw("10b-pin-unfocused");
                Check(instrument.ReadoutReveal == 1 && instrument.FocusReveal == 0 && Mathf.Abs(instrument.DisplayedReading.Fill - .6f) < .001f, "The outer thrust ring must remain fully open without pin focus.");
                hud.SetReticle(true, Vector2.zero, true, false, "红色限位销");
                Draw("10c-pin-refocused");
                Check(instrument.ReadoutReveal == 1 && instrument.FocusReveal == 1 && !instrument.DisplayedReading.Held, "Refocusing must reopen cyan inner arcs without resetting thrust.");
                Stage(ArkBurnLevel.Stage.ThrottleMaxQ);
                hud.SetFlightDemo(ArkBurnLevel.Stage.ThrottleMaxQ, 2);
                hud.SetThrottleHud(true, false, true, false, .8f, 1, 10, false, true, .3f, .46f);
                Draw("11-trim-stable");
                Check(root.Find("TrimLabel").GetComponent<Text>().color == MaintenanceHud.Good, "Trim uses actual tolerance.");
                Check(instrument.InnerColor == MaintenanceHud.Good && instrument.materialForRendering.GetColor("_GripColor") == MaintenanceHud.Good,
                    "Actual in-tolerance trim must turn the inner ring green.");
                var target = camera.WorldToViewportPoint(level.visuals.escapeBeacon.position);
                Check(Mathf.Abs(target.y - .5f) < .0001f && target.x < .4f, "Trim target must stay on the UI midline with amplified leftward drift.");
                hud.SetThrottleHud(true, false, true, false, .8f, 1, 10, false, true, 0, .46f);
                Draw("11a-trim-centered");
                Check(Vector2.Distance((Vector2)camera.WorldToViewportPoint(level.visuals.escapeBeacon.position), Vector2.one * .5f) < .0001f,
                    "Zero trim must center the target on the instrument.");
                Capture(camera, Path.Combine(output, "11b-target-visible.png"), 1920, 1080, pixels =>
                {
                    Check(pixels.GetPixel(960, 540).g > pixels.GetPixel(900, 540).g + .12f,
                        "The centered target cross must remain visible in front of Earth.");
                });
                var trimLane = (RectTransform)root.Find("TrimLane");
                Check(trimLane.sizeDelta.x >= 700 && trimLane.sizeDelta.y >= 44 && trimLane.anchoredPosition.y - trimLane.sizeDelta.y * .5f > 208 * MaintenanceArcIndicator.CapRatio,
                    "The longer, thicker trim bar must clear the upper arc caps.");
                hud.SetThrottleHud(true, false, true, false, .8f, 1, 10, false, true, -.7f, .46f);
                Draw("12-trim-drift");
                Check(root.Find("TrimLabel").GetComponent<Text>().text.Contains("向右"), "Negative drift must tell the player to counter right.");
                Check(instrument.InnerColor == MaintenanceHud.Bad && instrument.materialForRendering.GetColor("_GripColor") == MaintenanceHud.Bad,
                    "Out-of-tolerance trim must immediately turn the inner ring red.");
                target = camera.WorldToViewportPoint(level.visuals.escapeBeacon.position);
                Check(Mathf.Abs(target.y - .5f) < .0001f && target.x > .75f, "Opposite trim drift must move the target farther right without moving it vertically.");
                Capture(camera, Path.Combine(output, "12a-trim-red-inner.png"), 1920, 1080, pixels =>
                {
                    var tint = pixels.GetPixel(1092, 540);
                    Check(tint.r > tint.g * 1.5f, "The out-of-trim inner ring must render red.");
                });
                foreach (var offset in new[] { -.46f, .46f, -.461f, .461f })
                {
                    hud.SetThrottleHud(true, false, true, false, .8f, 1, 10, false, true, offset, .46f);
                    var boundary = (ArkBurnInstrument.Reading)typeof(ArkBurnHud).GetMethod("CurrentReading", Private).Invoke(hud, null);
                    Check(boundary.TrimAligned == (Mathf.Abs(offset) <= .46f), "Inner color must use the same inclusive trim tolerance as thrust simulation.");
                }
                Capture(camera, Path.Combine(output, "13-trim-1280.png"), 1280, 720);
                hud.SetCenterMessage("等待手机恢复 · 当前推力已保留");
                Draw("14-interrupted");
                Check(root.Find("InputInterrupted").gameObject.activeSelf, "Interrupted input must be readable.");
                Stage(ArkBurnLevel.Stage.SilenceBeat);
                hud.SetGameplayVisible(false);
                Check(!directions.gameObject.activeSelf, "Steering symbols must leave the screen with their flight stage.");
                Check(instrument.gameObject.activeSelf && instrument.DisplayedReading.Fill == 1, "The existing silence must show the final full thrust feedback.");
                Capture(camera, Path.Combine(output, "14a-full-thrust-red.png"), 1920, 1080, pixels =>
                {
                    var tint = pixels.GetPixel(1168, 540);
                    Check(tint.r > tint.g * 1.5f, "Full actual thrust must render a red outer arc.");
                });
                typeof(ArkBurnHud).GetField("completionUntil", Private).SetValue(hud, -1f);
                Invoke(hud, "LateUpdate");
                Check(!instrument.gameObject.activeSelf, "Final completion must clear before the flash.");
                typeof(ArkBurnLevel).GetProperty("CurrentStage").SetValue(level, ArkBurnLevel.Stage.EndingExterior);
                hud.SetGameplayVisible(false);
                Check(!instrument.gameObject.activeSelf && !root.Find("FlightDemonstration").gameObject.activeSelf, "Ending hides gameplay and tutorial.");
                hud.SetGameplayVisible(true);
                Stage(ArkBurnLevel.Stage.Jettison);
                Draw("15-restart");
                Check(instrument.ReadoutReveal == 0 && !root.Find("InputInterrupted").gameObject.activeSelf, "Restart clears instruments and interruptions.");
                level.arm.SelectSource(ArmInputRouter.InputSource.Hand);
                var points = new[] { new SignalLost.Prototypes.PhoneTerminal.HandPointData { X = .5f, Y = .5f, Size = .1f } };
                level.arm.HandFilter.Step(points, 16f / 9f, 10, 0);
                level.arm.HandFilter.Step(points, 16f / 9f, 10.5f, .5f);
                Invoke(hud, "LateUpdate");
                var calibration = instrument.DisplayedReading;
                Check(calibration.Calibration && Mathf.Abs(calibration.Left - 50) < .001f && calibration.Right == calibration.Left, "Calibration must display actual equal percentages.");
                instrument.Present(calibration, 2);
                Capture(camera, Path.Combine(output, "16-calibration.png"), 1920, 1080);
                Check(banner.DisplayedText == "ARK-04 / 机械臂校准", "Fourth level must use its own calibration title.");
                File.WriteAllText(Path.Combine(output, "validation.txt"), "PASS: phone forward/back gravity mapping; inverse yaw/pitch at 0/90/118 degrees; angular velocity conserved in coast, timeout, cooling, locking, pitch travel and overload; inner arc structural load; both arcs red pulse pixel checks; simplified slew title; wider upper trim bar; focus/retraction, B612, flywheel completion, latch, hydraulic lag, pin, interruption, ending and restart; 1920x1080 and 1280x720 captures.");
                Debug.Log("[Ark HUD] PASS: unified instrument and scene captures.");
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(output, "validation.txt"), ex.ToString());
                Debug.LogException(ex);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                else throw;
            }
        }

        private static Bounds? MarkerBounds(ArkBurnDirectionGraphic directions, Color32 tint)
        {
            using var mesh = new VertexHelper();
            typeof(ArkBurnDirectionGraphic).GetMethod("OnPopulateMesh", Private, null, new[] { typeof(VertexHelper) }, null)
                .Invoke(directions, new object[] { mesh });
            var vertex = UIVertex.simpleVert;
            var bounds = new Bounds();
            bool found = false;
            for (int i = 0; i < mesh.currentVertCount; i++)
            {
                mesh.PopulateUIVertex(ref vertex, i);
                if (!vertex.color.Equals(tint)) continue;
                if (found) bounds.Encapsulate(vertex.position);
                else bounds = new Bounds(vertex.position, Vector3.zero);
                found = true;
            }
            return found ? bounds : (Bounds?)null;
        }

        private static void ValidateSteering(ArkBurnLevel level)
        {
            var tilt = level.GetComponent<ShaftTilt>();
            Invoke(level.phoneInput, "Awake");
            var smoothing = typeof(ShaftTilt).GetField("gSmoothing", Private);
            var originalSmoothing = smoothing.GetValue(tilt);
            var originalKeyboard = level.phoneInput.UsingKeyboard;
            var fixture = new GameObject("SteeringPhysicsValidation").AddComponent<ArkBurnLevel>();
            // Queue the stage cues on the fixture so this Edit Mode check never starts a persistent audio director.
            var director = fixture.gameObject.AddComponent<NarrativeDirector>();
            var activeDirector = typeof(NarrativeDirector).GetField("active", BindingFlags.NonPublic | BindingFlags.Static);
            var previousDirector = activeDirector.GetValue(null);
            try
            {
                Invoke(director, "LoadDialogueTable");
                var lines = (System.Collections.IDictionary)typeof(NarrativeDirector).GetField("entries", Private).GetValue(director);
                typeof(NarrativeDirector).GetField("current", Private).SetValue(director, lines["SYS_L4_SLEW"]);
                activeDirector.SetValue(null, director);
                smoothing.SetValue(tilt, 0f);
                var source = typeof(ShaftTilt).GetProperty("ActiveSource");
                var deflection = typeof(ShaftTilt).GetProperty("Deflection");
                var previousSource = tilt.ActiveSource;
                var previousDeflection = tilt.Deflection;
                try
                {
                    source.SetValue(tilt, ShaftTilt.Source.Phone);
                    Vector2 Command(Vector2 degrees)
                    {
                        deflection.SetValue(tilt, tilt.MapTilt(degrees));
                        return level.phoneInput.GetSlewTiltNormalized();
                    }
                    var small = Command(Vector2.right * 10);
                    var diagonal = new Vector2(-1, 1).normalized;
                    Check(Command(Vector2.right * 4) == Vector2.zero && small.x > .11f && small.x < .12f,
                        "At 10 degrees the phone must request about 11.5% thrust; idle grip noise must be silent.");
                    Check(Vector2.Distance(Command(diagonal * 10), diagonal * small.x) < .0001f &&
                          Vector2.Distance(Command(Vector2.left * 10), -small) < .0001f,
                        "Fine corrections must be symmetric along every axis.");
                    Check(Vector2.Distance(Command(diagonal * 30), diagonal) < .0001f, "Full reverse thrust must remain available.");
                    source.SetValue(tilt, ShaftTilt.Source.Keyboard);
                    Check(Mathf.Abs(Command(Vector2.right * 10).x - 7f / 27f) < .0001f, "Keyboard input keeps its original linear response.");
                }
                finally
                {
                    source.SetValue(tilt, previousSource);
                    deflection.SetValue(tilt, previousDeflection);
                }
                // Exercise the existing sensor mapping for several natural handset poses.
                foreach (var neutralPitch in new[] { 0f, 32f, 65f })
                {
                    Vector3 Gravity(float pitch) => new Vector3(-Mathf.Sin(pitch * Mathf.Deg2Rad), 0, -Mathf.Cos(pitch * Mathf.Deg2Rad)) * 9.81f;
                    typeof(ShaftTilt).GetMethod("SetNeutral", Private).Invoke(tilt, new object[] { Gravity(neutralPitch).normalized });
                    foreach (var forward in new[] { -1f, 1f })
                    {
                        var g = Gravity(neutralPitch - forward * 15);
                        typeof(ShaftTilt).GetMethod("OnMotion", Private).Invoke(tilt, new object[] { new MotionData { Gx = g.x, Gy = g.y, Gz = g.z } });
                        var mapped = (Vector2)typeof(ShaftTilt).GetField("phoneDeflection", Private).GetValue(tilt);
                        typeof(ShaftTilt).GetProperty("Deflection").SetValue(tilt, mapped);
                        var command = level.phoneInput.GetSlewTiltNormalized();
                        Check(command.y * forward > .1f && Mathf.Abs(command.x) < .001f, "Forward/back phone gravity must reach the pitch input with independent sign.");
                    }
                }
                // A manual zero works immediately even when the phone is pitched and rolled.
                var grip = new Vector3(-3, 2, -8).normalized * 9.81f;
                tilt.SetHorizontalReference(grip);
                Check(tilt.PhoneCalibrated && tilt.PhoneTilt == Vector2.zero, "The current grip must immediately become horizontal.");
                void Sample(Vector3 g) => typeof(ShaftTilt).GetMethod("OnMotion", Private).Invoke(tilt,
                    new object[] { new MotionData { Gx = g.x, Gy = g.y, Gz = g.z } });
                Sample(grip);
                Check(tilt.PhoneTilt.sqrMagnitude < .001f, "Holding the new reference must command zero thrust.");
                Sample(grip + Vector3.down * 3f);
                Check(tilt.PhoneTilt.x > 2f, "Right tilt after re-zeroing must still produce rightward thrust.");
                Sample(grip + Vector3.up * 3f);
                Check(tilt.PhoneTilt.x < -2f, "The opposite tilt must supply the counter-thrust.");
                // The same target must move vertically at all headings, including 90 degrees.
                foreach (var yaw in new[] { 0f, 90f, 118f })
                {
                    var target = Quaternion.Euler(-8, yaw, 0) * Vector3.forward;
                    level.visuals.SetStationAttitude(yaw, 8);
                    Check(Vector3.Distance(level.visuals.spaceWorld.localRotation * target, Vector3.forward) < .0001f, "The actual window target must align with the same yaw/pitch used by the lock test.");
                    level.visuals.SetStationAttitude(yaw, 18);
                    var up = level.visuals.spaceWorld.localRotation * target;
                    level.visuals.SetStationAttitude(yaw, -2);
                    var down = level.visuals.spaceWorld.localRotation * target;
                    Check(Mathf.Abs(up.y - down.y) > .3f && Mathf.Abs(up.x) < .0001f && Mathf.Abs(down.x) < .0001f, "Pitch must remain vertical and responsive after yawing, including 90 degrees.");
                }
                typeof(ArkBurnPhoneInput).GetProperty("UsingKeyboard").SetValue(level.phoneInput, true);
                fixture.phoneInput = level.phoneInput;
                var angles = typeof(ArkBurnLevel).GetField("stationAngles", Private);
                var velocity = typeof(ArkBurnLevel).GetField("stationAngularVel", Private);
                var age = typeof(ArkBurnLevel).GetField("stageAge", Private);
                var cooling = typeof(ArkBurnLevel).GetField("blowoutCooldownTimer", Private);
                var load = typeof(ArkBurnLevel).GetField("stressLoad01", Private);
                var tick = typeof(ArkBurnLevel).GetMethod("UpdateSlew", Private);
                foreach (var scenario in new[] { "coast", "timeout", "cooling", "locking", "pitch-boundary", "overload" })
                {
                    typeof(ShaftTilt).GetProperty("Deflection").SetValue(tilt, Vector2.zero);
                    var initial = scenario == "overload" ? new Vector2(20, 0) : scenario == "pitch-boundary" ? new Vector2(0, 5) : new Vector2(2, 1);
                    angles.SetValue(fixture, scenario == "locking" ? fixture.escapeTargetAngles : new Vector2(0, scenario == "pitch-boundary" ? 45.7f : 0));
                    velocity.SetValue(fixture, initial);
                    age.SetValue(fixture, scenario == "timeout" ? 90f : 0f);
                    cooling.SetValue(fixture, scenario == "cooling" ? 1.8f : 0f);
                    load.SetValue(fixture, scenario == "overload" ? .999f : 0f);
                    for (var i = 0; i < 30; i++) tick.Invoke(fixture, new object[] { .02f });
                    Check(Vector2.Distance((Vector2)velocity.GetValue(fixture), initial) < .0001f, "Neutral input must conserve both angular velocities: " + scenario);
                }
                // Active pitch input must accelerate and then continue coasting on release.
                angles.SetValue(fixture, Vector2.zero);
                velocity.SetValue(fixture, Vector2.zero);
                cooling.SetValue(fixture, 0f);
                load.SetValue(fixture, 0f);
                typeof(ShaftTilt).GetProperty("Deflection").SetValue(tilt, Vector2.up * tilt.MaxDeflection * .5f);
                tick.Invoke(fixture, new object[] { .1f });
                var driven = (Vector2)velocity.GetValue(fixture);
                Check(driven.y > .3f && Mathf.Abs(driven.x) < .001f && ((Vector2)angles.GetValue(fixture)).y > 0, "Pitch input must drive the actual simulation.");
                typeof(ShaftTilt).GetProperty("Deflection").SetValue(tilt, Vector2.zero);
                tick.Invoke(fixture, new object[] { .1f });
                Check(Vector2.Distance((Vector2)velocity.GetValue(fixture), driven) < .0001f, "Releasing pitch input must coast without drag.");
                // Exercise actual stage entry, not just the preview's composition helper.
                fixture.visuals = level.visuals;
                fixture.phoneInput = null;
                var enter = typeof(ArkBurnLevel).GetMethod("EnterStage", Private);
                foreach (var stage in new[] { ArkBurnLevel.Stage.Slew, ArkBurnLevel.Stage.SafetyLatch,
                    ArkBurnLevel.Stage.ThrottleDetent, ArkBurnLevel.Stage.ThrottlePreheat,
                    ArkBurnLevel.Stage.RedlineOverride, ArkBurnLevel.Stage.ThrottleMaxQ })
                {
                    var before = level.visuals.cameraRig.position;
                    enter.Invoke(fixture, new object[] { stage });
                    if (stage == ArkBurnLevel.Stage.SafetyLatch)
                    {
                        Check(Vector3.Distance(level.visuals.cameraRig.position, before) < .001f, "Returning indoors must start at the current space camera pose, without snapping.");
                        level.visuals.UpdateCameraRig(.1f);
                        var remaining = level.visuals.cameraRig.position - level.visuals.consoleCameraPose.position;
                        Check(remaining.z > .01f && remaining.z < level.visuals.flightViewOffset.z - .01f,
                            "The return camera must pass through an intermediate pullback pose.");
                    }
                    level.visuals.UpdateCameraRig(4);
                    var flight = stage is ArkBurnLevel.Stage.Slew or ArkBurnLevel.Stage.ThrottleMaxQ;
                    var expected = level.visuals.consoleCameraPose.position + (flight ? level.visuals.flightViewOffset : Vector3.zero);
                    Check(Vector3.Distance(level.visuals.cameraRig.position, expected) < .001f,
                        "Only flight stages may advance the camera; controls keep their original pose: " + stage);
                    var origin = level.visuals.mainCamera.transform.position - level.visuals.spaceWorld.position;
                    Check(origin.magnitude < .001f, "The flight view must preserve the distant environment's viewing origin.");
                }
                level.visuals.ResetVisuals();
                level.visuals.SetJettisonShot(true);
                Check(Vector3.Distance(level.visuals.cameraRig.position, level.visuals.jettisonCameraPose.position) < .001f, "Restart must return to the original wheel shot.");
                Debug.Log("[Ark HUD] PASS: phone pitch mapping; inverse attitude at 0/90/118 degrees; no passive damping during coast, timeout, cooling, lock, pitch travel or overload.");
            }
            finally
            {
                activeDirector.SetValue(null, previousDirector);
                smoothing.SetValue(tilt, originalSmoothing);
                typeof(ShaftTilt).GetProperty("Deflection").SetValue(tilt, Vector2.zero);
                typeof(ArkBurnPhoneInput).GetProperty("UsingKeyboard").SetValue(level.phoneInput, originalKeyboard);
                level.visuals.SetStationAttitude(0, 0);
                Object.DestroyImmediate(fixture.gameObject);
            }
        }

        private static void Capture(Camera camera, string path, int width, int height, Action<Texture2D> inspect = null, Action prepare = null)
        {
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                Canvas.ForceUpdateCanvases();
                prepare?.Invoke();
                camera.Render(); camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
                inspect?.Invoke(image);
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
            }
        }

        private static void Invoke(object target, string name) => target.GetType().GetMethod(name, Private).Invoke(target, null);
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("[Ark HUD] " + message);
        }
    }
}
