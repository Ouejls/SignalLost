using System;
using System.IO;
using System.Reflection;
using SignalLost.Core.Arm;
using SignalLost.Prototypes.Level1Maintenance;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SignalLost.Prototypes.Level4Eva.Editor
{
    /// <summary>Checks the scene's real HUD mappings and exports camera renders without a server.</summary>
    public static class EvaHudValidation
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [MenuItem("SignalLost/关卡3（舱外维修）/校验统一 HUD")]
        public static void Validate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play Mode before validating the HUD.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var output = Path.GetFullPath("Logs/EvaHud");
            Directory.CreateDirectory(output);
            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                EditorSceneManager.OpenScene(Level4EvaBuilder.ScenePath);
                var level = Object.FindFirstObjectByType<EvaLevel>();
                Call(level, "Awake");
                level.Input.SelectSource(ArmInputRouter.InputSource.KeyboardMouse);
                foreach (var s in level.All) s.ResetStructure();
                level.robot.SetPose(Vector2.zero, 0);
                level.viewCamera.aspect = 1920f / 1080f;
                var hud = level.GetComponent<EvaHud>();
                Call(hud, "Awake");
                var root = level.transform.Find("EvaHUD");
                var instrument = root.GetComponentInChildren<EvaInstrument>();
                var banner = root.GetComponentInChildren<MaintenanceTaskBanner>();

                void Stage(EvaLevel.Step step)
                {
                    Set(level, "Current", step);
                    Set(level, "StepTime", 0f);
                    Set(level, "Held", null);
                    Set(level, "Hovered", null);
                    Set(level, "Paused", false);
                    Set(hud, "completionUntil", 0f);
                    Set(hud, "indicatedStructure", null);
                    Call(hud, "LateUpdate");
                }
                void Draw(string name, int width = 1920, int height = 1080)
                {
                    Call(hud, "LateUpdate");
                    instrument.Present(instrument.RequestedReading, 2);
                    var key = (string)Call(hud, "TaskKey");
                    var title = (string)Call(hud, "TaskTitle");
                    banner.Present(false, key, title, 8);
                    banner.Present(false, key, title, 8);
                    Capture(level.viewCamera, Path.Combine(output, name + ".png"), width, height);
                }

                Check(root.Find("Inspection") == null && !root.Find("Feedback").gameObject.activeSelf, "Legacy feedback cards must be absent or inactive.");
                Check(!root.Find("CurrentObjective/Stage").gameObject.activeSelf, "Two-line task header must be replaced.");
                Check(!root.Find("Controls").gameObject.activeSelf && !root.Find("Connections").gameObject.activeSelf, "Staff controls must start hidden.");
                Check(instrument.transform.Find("LeftValue").GetComponent<Text>().font == MaintenanceArcIndicator.ReadoutFont, "Use the packaged B612 Mono digits.");
                var neutralPose = EvaPhoneGraphic.PhysicalPose(Vector2.zero, 0);
                Check(Quaternion.Angle(neutralPose, Quaternion.identity) < .001f, "Neutral phone input must have no physical pitch, yaw or roll offset.");
                var topLeft = EvaPhoneGraphic.Project(new Vector3(-1, .49f, .055f), Vector2.zero, 100, Vector2.zero, 0);
                var topRight = EvaPhoneGraphic.Project(new Vector3(1, .49f, .055f), Vector2.zero, 100, Vector2.zero, 0);
                var bottomLeft = EvaPhoneGraphic.Project(new Vector3(-1, -.49f, .055f), Vector2.zero, 100, Vector2.zero, 0);
                var bottomRight = EvaPhoneGraphic.Project(new Vector3(1, -.49f, .055f), Vector2.zero, 100, Vector2.zero, 0);
                Check(Mathf.Abs(topLeft.y - topRight.y) < .001f && Mathf.Abs(bottomLeft.y - bottomRight.y) < .001f &&
                    Mathf.Abs(topLeft.x - bottomLeft.x) < .001f && Mathf.Abs(topRight.x - bottomRight.x) < .001f &&
                    Mathf.Abs(topLeft.y + bottomLeft.y) < .001f,
                    "All four neutral handset edges must form an upright rectangle with no fixed perspective tilt.");
                Check((EvaPhoneGraphic.PhysicalPose(new Vector2(0, 20), 0) * Vector3.up).z < 0 &&
                    (EvaPhoneGraphic.PhysicalPose(new Vector2(0, -20), 0) * Vector3.up).z > 0,
                    "Positive forward input must lower the far edge, and backward input must raise it.");
                Check((EvaPhoneGraphic.PhysicalPose(new Vector2(20, 0), 0) * Vector3.right).z < 0,
                    "Positive right input must lower the right edge.");
                using (var solid = new VertexHelper())
                using (var ghost = new VertexHelper())
                {
                    EvaPhoneGraphic.Draw(solid, Vector2.zero, 100, Vector2.zero, 0, Color.white, false);
                    EvaPhoneGraphic.Draw(ghost, Vector2.zero, 100, Vector2.zero, 0, new Color(.45f, .92f, 1, .3f), true);
                    Check(solid.currentVertCount == ghost.currentVertCount && ghost.currentVertCount > 40,
                        "Ghost must include the same body, screen, thickness and details as the solid handset.");
                    var vertex = new UIVertex();
                    ghost.PopulateUIVertex(ref vertex, 20);
                    Check(vertex.color.a > 0 && vertex.color.a < 100, "The target screen must be filled translucently, not left as an outline.");
                }

                Stage(EvaLevel.Step.Align);
                level.robot.SetPose(new Vector2(.3f, .1f), 40);
                var introduction = root.GetComponentInChildren<EvaFlightIntroduction>(true);
                Check(introduction.gameObject.activeSelf && !instrument.gameObject.activeSelf, "Alignment must start with the phone demonstration.");
                Set(level, "StepTime", .6f);
                Draw("00a-intro-forward");
                Check(introduction.Phase == 0 && introduction.DemonstratedTilt.y > 20 && introduction.DemonstratedSpin == 0, "Forward demonstration must pitch around the fixed centre.");
                Set(level, "StepTime", 1.8f);
                Draw("00a2-intro-backward");
                Check(introduction.DemonstratedTilt.y < -20, "Forward and backward demonstration must show opposite physical tilts.");
                Set(level, "StepTime", 3f);
                Draw("00b-intro-sideways");
                Check(introduction.Phase == 1 && introduction.DemonstratedTilt.x > 20 && introduction.DemonstratedSpin == 0, "Sideways demonstration must tilt rather than spin.");
                Capture(level.viewCamera, Path.Combine(output, "00b-intro-sideways.png"), 1920, 1080, pixels =>
                {
                    var bright = 0;
                    for (var y = 470; y < 700; y += 2)
                        for (var x = 730; x < 1190; x += 2)
                        {
                            var pixel = pixels.GetPixel(x, y);
                            if (pixel.r > .7f && pixel.g > .7f && pixel.b > .7f) bright++;
                        }
                    Check(bright > 150, "The introduction must actually render the bright 3D handset above its dark background.");
                });
                Set(level, "Paused", true);
                Call(hud, "LateUpdate");
                Check(!introduction.gameObject.activeSelf, "Interrupted input must hide the introduction.");
                Set(level, "Paused", false);
                Call(hud, "LateUpdate");
                Check(introduction.gameObject.activeSelf && introduction.Phase == 1, "Resume must continue the demonstration at the current stage time.");
                Set(level, "StepTime", 5.4f);
                Draw("00c-intro-roll");
                Check(introduction.Phase == 2 && introduction.DemonstratedSpin > 20 && introduction.DemonstratedTilt == Vector2.zero, "Only the roll demonstration should rotate about the screen normal.");
                Check(EvaPhoneGraphic.Project(Vector3.zero, Vector2.zero, 100, new Vector2(20, 25), 15) == Vector2.zero, "Tilting the handset must not translate its centre.");
                Set(level, "StepTime", EvaFlightIntroduction.Duration);
                Set(level.thrusters, "ActiveSource", EvaThrusters.Source.Keyboard);
                Set(level, "GhostVisible", true);
                Set(level, "GhostTilt", new Vector2(15, 15));
                Set(level.thrusters, "PhoneTilt", new Vector2(-12, 8));
                Draw("01-align");
                Check(instrument.DisplayedReading.Channels && instrument.DisplayedReading.LeftColor == MaintenanceHud.Cyan, "Alignment channels must show actual error.");
                Check(instrument.DisplayedReading.Caption == "" && !introduction.gameObject.activeSelf, "After the introduction, alignment must have no tolerance caption.");
                var attitude = (RectTransform)root.Find("Attitude");
                Check(attitude.anchoredPosition.x > 300 && ((RectTransform)attitude.Find("AttitudeBall")).rect.width >= 340, "Phone attitude UI must be larger and closer to the centre.");
                Set(level, "GhostVisible", false);
                level.robot.SetPose(Vector2.zero, 0);
                Set(level.thrusters, "PhoneTilt", Vector2.zero);
                Draw("01a-phone-neutral");
                Set(level.thrusters, "PhoneTilt", new Vector2(0, 20));
                Draw("01b-phone-forward");
                Set(level.thrusters, "PhoneTilt", new Vector2(0, -20));
                Draw("01c-phone-backward");
                Set(level.thrusters, "PhoneTilt", Vector2.zero);
                Set(level, "GhostVisible", true);
                Set(level, "GhostTilt", new Vector2(0, 20));
                Set(level, "GhostSpin", -20f);
                Draw("01d-phone-ghost");
                Set(level, "GhostVisible", false);
                Set(level, "GhostSpin", 0f);
                Set(level, "Assistance", 1f);
                level.robot.SetPose(new Vector2(level.EffectiveAlignRadius, 0), level.EffectiveAlignRoll);
                Draw("02-assisted-alignment");
                Check(instrument.DisplayedReading.LeftColor == MaintenanceHud.Good && instrument.DisplayedReading.RightColor == MaintenanceHud.Good, "Both alignment channels must use the actual assisted tolerance.");
                level.robot.SetPose(Vector2.zero, 0);

                Stage(EvaLevel.Step.Knobs);
                Draw("03-unfocused");
                Check(instrument.FocusReveal == 0 && instrument.ReadoutReveal == 0, "No target must leave the center clear.");
                var knob = level.knobs[0];
                knob.Advance(knob.travel * .5f);
                Set(level, "Hovered", knob);
                Draw("04-knob-focused");
                Check(!instrument.DisplayedReading.Held && instrument.FocusReveal == 1 && instrument.ReadoutReveal == 0, "Hover must show only the inner focus arc.");
                Set(level, "Held", knob);
                Draw("05-knob-grabbed");
                Check(instrument.InnerColor == MaintenanceHud.Good && instrument.ReadoutReveal == 1 && Mathf.Abs(instrument.DisplayedReading.Fill - .5f) < .001f, "Actual grip must reveal the outer arc and real progress.");
                Set(level, "Held", null);
                Draw("05a-released-hover");
                Check(instrument.ReadoutReveal == 0 && instrument.FocusReveal == 1, "Manual release must retract the outer arc even while hovering.");
                Set(level, "Held", knob);
                Draw("05b-regrabbed");
                instrument.Present(default, .12f);
                Check(instrument.FocusReveal == 1 && instrument.ReadoutReveal > 0, "Outer arc must retract first.");
                instrument.Present(default, .2f);
                Check(instrument.ReadoutReveal == 0 && instrument.FocusReveal > 0, "Inner arc must close after the readings.");
                knob.Complete();
                Set(level, "Held", null);
                Set(level, "Hovered", null);
                Draw("06-auto-release");
                Check(instrument.DisplayedReading.Fill == 1 && !instrument.DisplayedReading.Held, "Automatic release must retain completed readings without claiming grip.");
                Set(hud, "completionUntil", -1f);
                Draw("07-completion-retracted");
                Check(instrument.FocusReveal == 0, "Completion must retract after its hold.");

                Stage(EvaLevel.Step.Module);
                level.module.Advance(level.module.travel * .4f);
                Set(level, "Held", level.module);
                Set(level, "Carry", -.3f);
                Draw("08-heavy-retreat");
                Check(instrument.DisplayedReading.LeftColor == MaintenanceHud.Bad && instrument.DisplayedReading.Caption.Contains("回退"), "Retreat must remain distinct from positive progress.");
                Check(Mathf.Abs(instrument.DisplayedReading.Left - level.module.Progress * 100) < .001f, "Slide readings must convert metres to centimetres.");

                Stage(EvaLevel.Step.Baffle);
                level.baffle.Advance(level.baffle.travel);
                Set(level, "Held", level.baffle);
                Set(level, "Carry", .6f);
                Set(level, "ElasticHeld", level.elasticHold * .5f);
                Draw("09-elastic-hold");
                Check(instrument.DisplayedReading.LeftLabel == "锁扣保持 / s" && Mathf.Abs(instrument.DisplayedReading.Fill - .5f) < .001f, "End-zone entry must show the actual latch timer, not completed travel.");
                level.baffle.ResetStructure();
                Set(level, "ElasticHeld", 0f);
                Draw("10-elastic-return");
                Check(instrument.DisplayedReading.Fill == 0 && instrument.DisplayedReading.LeftLabel == "已移动 / cm", "Spring return must restore travel readings without stale hold progress.");

                Stage(EvaLevel.Step.Ring);
                level.ring.Advance(180);
                Set(level, "Held", level.ring);
                Draw("11-ring");
                Check(instrument.DisplayedReading.Right == level.ring.travel && Mathf.Abs(instrument.DisplayedReading.Left - 180) < .001f, "Ring readings must use the real rotation target.");
                Draw("12-ring-1280", 1280, 720);

                Stage(EvaLevel.Step.Antenna);
                var slideKey = (string)Call(hud, "TaskKey");
                level.shaftSlide.Complete();
                Check(slideKey != (string)Call(hud, "TaskKey"), "Slide-to-twist transition must trigger a new task even within the same step.");

                Stage(EvaLevel.Step.ArmCalibrate);
                level.Input.SelectSource(ArmInputRouter.InputSource.Hand);
                Call(hud, "LateUpdate");
                instrument.Present(instrument.RequestedReading, 2);
                banner.Present(true, "ArmCalibrate", "", 2);
                Check(instrument.DisplayedReading.Calibration && instrument.DisplayedReading.Left == 0, "Hand calibration must share the double-ring instrument.");
                Capture(level.viewCamera, Path.Combine(output, "13-calibration.png"), 1920, 1080);

                level.Input.SelectSource(ArmInputRouter.InputSource.KeyboardMouse);
                Stage(EvaLevel.Step.Module);
                Set(level, "Paused", true);
                Call(hud, "LateUpdate");
                Check(root.Find("Center").gameObject.activeSelf && !instrument.gameObject.activeSelf, "Connection interruption must hide gameplay readings.");
                Stage(EvaLevel.Step.Complete);
                Draw("14-restored");
                Check(!root.Find("Center").gameObject.activeSelf && !root.Find("Attitude").gameObject.activeSelf, "Success must use the task banner without a center card.");
                Stage(EvaLevel.Step.Waiting);
                Check(instrument.ReadoutReveal == 0 && (float)typeof(EvaHud).GetField("completionUntil", Private).GetValue(hud) == 0, "Restart must clear completion and presentation state.");
                Stage(EvaLevel.Step.Align);
                Check(introduction.gameObject.activeSelf, "Restart must replay the introduction from the beginning.");

                File.WriteAllText(Path.Combine(output, "validation.json"), "{\"result\":\"PASS\",\"checks\":[\"three-part flight introduction\",\"fixed 3D handset pivot\",\"introduction pause resume restart\",\"larger centred attitude UI\",\"no alignment tolerance caption\",\"actual assisted alignment\",\"grip-only outer arc\",\"manual release with retained focus\",\"ordered retraction\",\"auto-release retention\",\"heavy retreat\",\"elastic latch and return\",\"rotation target\",\"antenna substep\",\"calibration\",\"pause completion reset\",\"1920 and 1280 renders\"]}");
                Debug.Log("[EVA HUD] PASS: " + output);
            }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(output, "validation.json"), Newtonsoft.Json.JsonConvert.SerializeObject(new { result = "FAIL", error = error.ToString() }));
                throw;
            }
            finally
            {
                if (Array.Exists(setup, s => s.isLoaded && s.isActive))
                    EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
        }

        private static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Private).Invoke(target, args);
        private static void Set(object target, string name, object value)
        {
            var property = target.GetType().GetProperty(name);
            if (property != null) property.SetValue(target, value);
            else target.GetType().GetField(name, Private).SetValue(target, value);
        }
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("[EVA HUD] " + message);
        }
        private static void Capture(Camera camera, string path, int width, int height, Action<Texture2D> inspect = null)
        {
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                Canvas.ForceUpdateCanvases();
                camera.Render(); camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
                inspect?.Invoke(image);
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
            }
        }
    }
}
