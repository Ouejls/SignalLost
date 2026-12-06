using System;
using System.IO;
using System.Reflection;
using SignalLost.Core.UI;
using SignalLost.Prototypes.Level1Maintenance;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SignalLost.Prototypes.Level2Shaft.Editor
{
    /// <summary>Checks L2 bottom-center semi-transparent radar HUD, wing readouts, non-occlusion, pixel states and URP renders.</summary>
    public static class ShaftHudValidation
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [MenuItem("SignalLost/关卡 2/校验统一 HUD")]
        public static void Validate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play Mode before validating the HUD.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            ShaderUtil.allowAsyncCompilation = false;
            var output = Path.GetFullPath("Logs/L2Hud");
            Directory.CreateDirectory(output);

            EditorSceneManager.OpenScene(Level2ShaftBuilder.ScenePath);
            var terminal = Object.FindFirstObjectByType<Terminal>();
            try
            {
                var level = Object.FindFirstObjectByType<ShaftLevel>();
                var tilt = Object.FindFirstObjectByType<ShaftTilt>();
                var pendulum = Object.FindFirstObjectByType<CablePendulum>();
                var hud = Object.FindFirstObjectByType<ShaftHud>();
                var camera = Object.FindFirstObjectByType<Camera>();
                camera.aspect = 1920f / 1080f;
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;

                Invoke(pendulum, "Awake");
                Invoke(level, "Awake");
                Invoke(hud, "Awake");
                var lights = Object.FindFirstObjectByType<ShaftLights>();
                if (lights != null)
                {
                    Invoke(lights, "Awake");
                    lights.ResetLights();
                }

                var root = (RectTransform)level.transform.Find("ShaftHUD");
                var banner = root.GetComponentInChildren<MaintenanceTaskBanner>(true);
                var radar = root.GetComponentInChildren<RadarGraphic>(true);
                var demo = root.GetComponentInChildren<ShaftTiltDemo>(true);
                var phone3D = demo.GetComponentInChildren<ShaftPhone3DGraphic>(true);
                var leftWing = root.Find("LeftTelemetry").gameObject;
                var rightWing = root.Find("RightTelemetry").gameObject;
                var eventBanner = root.Find("EventBanner").gameObject;
                var calibrationPanel = root.Find("CalibrationPanel").gameObject;
                var interruptionBox = root.Find("InputInterrupted").gameObject;

                // Structural invariants
                Check(root.Find("ShaftInstrument") == null, "Central arc instrument must be removed in L2.");
                Check(phone3D != null, "ShaftTiltDemo must include 3D perspective ShaftPhone3DGraphic.");
                Check(!root.Find("Feedback").gameObject.activeSelf, "Old bottom Feedback box must stay disabled.");
                Check(!root.Find("CurrentObjective/Stage").gameObject.activeSelf && !root.Find("CurrentObjective/Objective").gameObject.activeSelf,
                    "Old two-line header must be replaced by MaintenanceTaskBanner.");
                Check(banner.LevelTitle == "第二关 · 竖井接线", "L2 banner must set its own level title.");
                var l1Check = new GameObject("L1BannerDefaults", typeof(RectTransform));
                try
                {
                    Check(l1Check.AddComponent<MaintenanceTaskBanner>().LevelTitle == "第一关 · 例行检修", "L1 default title must stay intact.");
                }
                finally { Object.DestroyImmediate(l1Check); }

                Check(!root.Find("StaffStatus").gameObject.activeSelf && !root.Find("Help").gameObject.activeSelf,
                    "Staff status and help bar must start hidden.");
                var leftValueText = leftWing.transform.Find("Value").GetComponent<Text>();
                var rightValueText = rightWing.transform.Find("Value").GetComponent<Text>();
                Check(leftValueText.font == MaintenanceArcIndicator.ReadoutFont && rightValueText.font == MaintenanceArcIndicator.ReadoutFont,
                    "Wing telemetry digits must use bundled B612 Mono.");

                void SetStep(ShaftLevel.Step step, string objectiveText)
                {
                    typeof(ShaftLevel).GetProperty("Current").SetValue(level, step);
                    hud.SetStep(step, objectiveText);
                    pendulum.ActiveTarget = step == ShaftLevel.Step.Swing ? level.Socket1 : step == ShaftLevel.Step.Circle ? level.Socket2 : null;
                    level.Socket1.SetState(step == ShaftLevel.Step.Swing ? ShaftSocket.State.Target : step > ShaftLevel.Step.Swing ? ShaftSocket.State.Locked : ShaftSocket.State.Idle);
                    level.Socket2.SetState(step == ShaftLevel.Step.Circle ? ShaftSocket.State.Target : step > ShaftLevel.Step.Circle ? ShaftSocket.State.Locked : ShaftSocket.State.Idle);
                    hud.SetHint(null);
                    hud.ShowOrbitHint(false);
                }

                void SetPlugAngle(float azimuthDeg, float latitudeDeg, Vector3 velocity)
                {
                    var radA = azimuthDeg * Mathf.Deg2Rad;
                    var radL = latitudeDeg * Mathf.Deg2Rad;
                    var horiz = new Vector3(Mathf.Sin(radA), 0f, Mathf.Cos(radA));
                    var pos = pendulum.AnchorPosition + pendulum.CableLength * (horiz * Mathf.Sin(radL) + Vector3.down * Mathf.Cos(radL));
                    typeof(CablePendulum).GetField("position", Private).SetValue(pendulum, pos);
                    typeof(CablePendulum).GetField("velocity", Private).SetValue(pendulum, velocity);
                }

                void Draw(string fileName, float bannerAdvance = 8f, int width = 1920, int height = 1080, Action<Texture2D> inspect = null)
                {
                    Invoke(hud, "LateUpdate");
                    var msg = (string)typeof(ShaftHud).GetField("objective", Private).GetValue(hud);
                    var key = (string)typeof(ShaftHud).GetField("taskKey", Private).GetValue(hud);
                    banner.Present(level.Current == ShaftLevel.Step.Waiting, key, msg, bannerAdvance);
                    banner.Present(level.Current == ShaftLevel.Step.Waiting, key, msg, bannerAdvance);
                    if (radar.gameObject.activeSelf)
                    {
                        Invoke(radar, "Update");
                        Invoke(hud, "LateUpdate");
                    }
                    Capture(camera, Path.Combine(output, fileName + ".png"), width, height, inspect);
                }

                // 01: Waiting (offline)
                SetStep(ShaftLevel.Step.Waiting, "等待手机终端接入");
                hud.SetCenter("打开手机终端，输入电脑地址和配对码");
                Draw("01-waiting-offline");
                Check(!radar.gameObject.activeSelf && !leftWing.activeSelf && !calibrationPanel.activeSelf,
                    "Waiting offline must hide radar, wings and calibration bar.");
                Check(interruptionBox.activeSelf, "Connection prompt must be visible while waiting offline.");
                Check(banner.DisplayedText == "GRV-02 / 等待终端接入", "Waiting banner must reflect offline terminal.");

                // 02: Calibrating 50%
                var sessionType = typeof(Terminal).GetNestedType("Session", Private);
                var fakeSession = Activator.CreateInstance(sessionType);
                typeof(Terminal).GetProperty("Instance").SetValue(null, terminal);
                typeof(Terminal).GetField("active", Private).SetValue(terminal, fakeSession);
                try
                {
                    typeof(ShaftTilt).GetField("calibrated", Private).SetValue(tilt, false);
                    typeof(ShaftTilt).GetField("collecting", Private).SetValue(tilt, true);
                    typeof(ShaftTilt).GetField("calibrationTime", Private).SetValue(tilt, 0.3f);
                    typeof(ShaftTilt).GetField("calibrationStart", Private).SetValue(tilt, Time.realtimeSinceStartup - 0.15f);
                    hud.SetCenter(null);
                    Draw("02-calibrating");
                    Check(banner.DisplayedText == "GRV-02 / 重力中立校准", "Online calibration must show calibration title.");
                    Check(calibrationPanel.activeSelf && !radar.gameObject.activeSelf && !interruptionBox.activeSelf,
                        "Calibration must show bottom CalibrationPanel instead of radar or interruption.");
                    var pct = calibrationPanel.transform.Find("Percent").GetComponent<Text>().text;
                    Check(pct.EndsWith("%") && int.Parse(pct.TrimEnd('%')) >= 40 && int.Parse(pct.TrimEnd('%')) <= 60,
                        $"Calibration percentage must reflect progress (~50%), got {pct}.");
                }
                finally
                {
                    typeof(Terminal).GetField("active", Private).SetValue(terminal, null);
                    typeof(Terminal).GetProperty("Instance").SetValue(null, null);
                }

                // 03: Discover + centered 3D phone pitch & roll demos + geometry & non-occlusion checks
                SetStep(ShaftLevel.Step.Discover, "倾斜手机 · 改变竖井重力方向");
                typeof(ShaftTilt).GetProperty("Deflection").SetValue(tilt, new Vector2(8f, 0f));
                hud.SetTutorial(ShaftTiltDemo.DemoMode.Discover, 0.35f, 1.8f);
                Draw("03-discover-demo");
                CheckPhone3DMesh(phone3D);
                CheckLayoutAndNonOcclusion(camera, pendulum, root, radar.rectTransform,
                    (RectTransform)leftWing.transform, (RectTransform)rightWing.transform,
                    demo.GetComponent<RectTransform>(), (RectTransform)eventBanner.transform, centeredDemo: true);
                Check(banner.DisplayedText == "倾斜手机 · 改变竖井重力方向", "Discover stage banner must show task text.");
                Check(demo.gameObject.activeSelf && radar.gameObject.activeSelf && leftWing.activeSelf && rightWing.activeSelf,
                    "Discover must show bottom-center radar, wings and centered 3D tilt demo.");
                Check(!eventBanner.activeSelf, "EventBanner must stay hidden when there is no toast or hint.");
                Check(leftValueText.text == "008" && rightValueText.text == "015" && rightValueText.color == ShaftHud.Good,
                    "Discover wing readouts must show 008 / green 015.");
                hud.SetTutorial(ShaftTiltDemo.DemoMode.Discover, 1.85f, 1.8f);
                Draw("03b-discover-roll");
                CheckPhone3DMesh(phone3D);

                // 04: Swing mid + 04b Swing 30s lower-right 3D demo
                hud.SetTutorial(ShaftTiltDemo.DemoMode.Hidden, -1f, 1.8f);
                SetStep(ShaftLevel.Step.Swing, "将插头送入正前方插座 1");
                typeof(ShaftTilt).GetProperty("Deflection").SetValue(tilt, new Vector2(0f, 20f));
                SetPlugAngle(0f, 30f, new Vector3(0f, 3f, 8f));
                Draw("04-swing-mid");
                Check(leftValueText.text == "030" && rightValueText.text == "060", "Swing wings must show 030 / 060.");
                hud.SetHint("跟着手机的节拍来回倾斜：每震一下换一次方向");
                hud.SetTutorial(ShaftTiltDemo.DemoMode.Swing, 0.45f, 1.8f);
                Draw("04b-swing-hint");
                CheckLayoutAndNonOcclusion(camera, pendulum, root, radar.rectTransform,
                    (RectTransform)leftWing.transform, (RectTransform)rightWing.transform,
                    demo.GetComponent<RectTransform>(), (RectTransform)eventBanner.transform, centeredDemo: false);
                hud.SetHint(null);
                hud.SetTutorial(ShaftTiltDemo.DemoMode.Hidden, -1f, 1.8f);

                // 05: Swing alarm flash (red outer radar rim + EventBanner)
                hud.NotifyAlert("插头撞上管道", ShaftHud.Bad, flashArcs: true);
                Draw("05-swing-alarm", inspect: pixels =>
                {
                    var rim = SampleMaxColor(pixels, 960, Mathf.RoundToInt(ShaftHud.RadarCenterY), 150f, 45f * Mathf.Deg2Rad, 4);
                    Check(rim.r > rim.g * 1.35f && rim.r > rim.b * 1.35f, $"Alert flash must turn radar outer rim red, got {rim}.");
                });
                Check(eventBanner.activeSelf && eventBanner.transform.Find("Message").GetComponent<Text>().text.Contains("管道"),
                    "Alert must show top EventBanner below task title.");

                // 06: Switch completion hold (green outer radar rim + green 060/060 wings) then clean retract
                typeof(ShaftHud).GetField("alertFlashUntil", Private).SetValue(hud, -1f);
                SetPlugAngle(0f, 60f, Vector3.zero);
                hud.NotifyCaptured(level.Socket1);
                SetStep(ShaftLevel.Step.Switch, "插座 1 已接通 · 切换第二线路");
                Draw("06-switch-complete", inspect: pixels =>
                {
                    var rim = SampleMaxColor(pixels, 960, Mathf.RoundToInt(ShaftHud.RadarCenterY), 150f, 45f * Mathf.Deg2Rad, 4);
                    Check(rim.g > rim.r * 1.35f && rim.g > rim.b * 1.15f, $"Capture completion must turn radar outer rim green, got {rim}.");
                });
                Check(leftValueText.text == "060" && rightValueText.text == "060" && leftValueText.color == ShaftHud.Good,
                    "Switch capture hold must keep green 060 / 060 readouts.");

                typeof(ShaftHud).GetField("completionUntil", Private).SetValue(hud, -1f);
                Invoke(hud, "LateUpdate");
                Check(!leftWing.activeSelf && !rightWing.activeSelf && !eventBanner.activeSelf && radar.gameObject.activeSelf,
                    "After 0.65s capture hold, Switch must hide wings/banner while keeping radar visible.");

                // 07: Circle in-band (green target latitude ring on radar)
                SetStep(ShaftLevel.Step.Circle, "将插头送入管道后方插座 2");
                SetPlugAngle(60f, 50f, new Vector3(-8f, 0f, 5f));
                Draw("07-circle-inband", inspect: pixels =>
                {
                    var ringR = pendulum.CableLength * Mathf.Sin(50f * Mathf.Deg2Rad) / pendulum.WallRadius * (ShaftHud.RadarDiameter * 0.5f - 8f);
                    var sample = SampleBestRingPixel(pixels, 960, Mathf.RoundToInt(ShaftHud.RadarCenterY), ringR, 225f * Mathf.Deg2Rad, c => c.g - c.r);
                    Check(sample.g > sample.r * 1.35f && sample.g > sample.b * 1.15f, $"In-band orbit must render radar target ring green, got {sample}.");
                });
                Check(leftValueText.text == "050" && leftValueText.color == ShaftHud.Good, "In-band orbit must turn left wing green.");

                // 08: Circle too wide (amber target latitude ring + amber left wing)
                SetPlugAngle(60f, 64f, new Vector3(-10f, 0f, 5f));
                Draw("08-circle-toowide", inspect: pixels =>
                {
                    var ringR = pendulum.CableLength * Mathf.Sin(50f * Mathf.Deg2Rad) / pendulum.WallRadius * (ShaftHud.RadarDiameter * 0.5f - 8f);
                    var sample = SampleBestRingPixel(pixels, 960, Mathf.RoundToInt(ShaftHud.RadarCenterY), ringR, 225f * Mathf.Deg2Rad, c => c.r + c.g - 2f * c.b);
                    Check(sample.r > sample.b * 1.4f && sample.g > sample.b * 1.15f, $"Too-wide orbit must render radar target ring amber, got {sample}.");
                });
                Check(leftValueText.text == "064" && leftValueText.color == ShaftHud.Warn, "Too-wide orbit must turn left wing amber.");

                // 09: Circle 30s hint (orbit arrows + lower-right circle demo + EventBanner)
                SetPlugAngle(60f, 44f, new Vector3(-6f, 0f, 4f));
                hud.ShowOrbitHint(true);
                hud.SetHint("让倾斜方向画圈，像晃红酒杯一样，方向见雷达上的箭头");
                hud.SetTutorial(ShaftTiltDemo.DemoMode.Circle, 1.0f, 1.8f);
                Draw("09-circle-hint");
                CheckPhone3DMesh(phone3D);
                CheckLayoutAndNonOcclusion(camera, pendulum, root, radar.rectTransform,
                    (RectTransform)leftWing.transform, (RectTransform)rightWing.transform,
                    demo.GetComponent<RectTransform>(), (RectTransform)eventBanner.transform, centeredDemo: false);
                Check(radar.OrbitHint && demo.gameObject.activeSelf && eventBanner.activeSelf,
                    "30s circle hint must show radar orbit arrows, circle demo and EventBanner.");

                // 10: PowerUp (retains 0.65s completion, then clears radar & wings for full light-up view)
                hud.ShowOrbitHint(false);
                hud.SetTutorial(ShaftTiltDemo.DemoMode.Hidden, -1f, 1.8f);
                hud.NotifyCaptured(level.Socket2);
                SetStep(ShaftLevel.Step.PowerUp, "插座 2 已接通 · 竖井供电恢复中");
                if (lights != null) typeof(ShaftLights).GetMethod("Apply", Private).Invoke(lights, new object[] { 10f });
                Draw("10-powerup");
                Check(leftValueText.text == "050" && radar.gameObject.activeSelf, "Early PowerUp must retain 0.65s completion hold.");
                typeof(ShaftHud).GetField("completionUntil", Private).SetValue(hud, -1f);
                Invoke(hud, "LateUpdate");
                Check(!radar.gameObject.activeSelf && !leftWing.activeSelf && !rightWing.activeSelf && !eventBanner.activeSelf,
                    "After 0.65s capture hold, PowerUp must clear radar and wings to reveal full shaft lighting.");

                // 11: Done (clean screen, only top banner)
                SetStep(ShaftLevel.Step.Done, "竖井供电已恢复 · 前往舱外维修");
                Draw("11-done");
                Check(!radar.gameObject.activeSelf && !leftWing.activeSelf && !rightWing.activeSelf &&
                      !eventBanner.activeSelf && !interruptionBox.activeSelf && !root.Find("Feedback").gameObject.activeSelf,
                    "Done state must hide radar, wings, event banner, interruption box and old feedback.");
                Check(banner.DisplayedText.Contains("竖井供电已恢复"), "Done state must display completion in top task banner.");

                // 12: Paused (center interruption box, clear of bottom radar)
                if (lights != null) lights.ResetLights();
                SetStep(ShaftLevel.Step.Swing, "将插头送入正前方插座 1");
                SetPlugAngle(0f, 35f, Vector3.zero);
                typeof(ShaftLevel).GetProperty("Paused").SetValue(level, true);
                hud.SetCenter("终端信号丢失\n等待重新接入…");
                Draw("12-paused");
                Check(interruptionBox.activeSelf && !eventBanner.activeSelf, "Paused state must show interruption box and suppress EventBanner.");

                // 13: 1280x720 check
                typeof(ShaftLevel).GetProperty("Paused").SetValue(level, false);
                hud.SetCenter(null);
                SetStep(ShaftLevel.Step.Circle, "将插头送入管道后方插座 2");
                SetPlugAngle(60f, 50f, new Vector3(-8f, 0f, 5f));
                hud.ShowOrbitHint(true);
                hud.SetTutorial(ShaftTiltDemo.DemoMode.Circle, 1.0f, 1.8f);
                camera.aspect = 1280f / 720f;
                Draw("13-circle-1280", width: 1280, height: 720);

                // Reset check
                level.ResetLevel();
                Invoke(hud, "LateUpdate");
                Check(!radar.gameObject.activeSelf && !leftWing.activeSelf && !eventBanner.activeSelf && !demo.gameObject.activeSelf,
                    "Reset must clear radar, wings, event banner and demo.");

                File.WriteAllText(Path.Combine(output, "validation.txt"),
                    "PASS: centered 3D perspective phone Discover intro above bottom radar; lower-right 3D phone Swing/Circle stuck hints; ShaftPhone3DGraphic valid 3D vertices; bottom-center 316px semi-transparent radar aligned to shaft axis below resting plug; compact B612 Mono telemetry wings; on-demand EventBanner; bottom CalibrationPanel; radar rim red/green & latitude ring green/amber pixel checks; non-overlapping 1920x1080 rects; 1920x1080 & 1280x720 URP captures.\n");
                Debug.Log("[L2 HUD] PASS: bottom-center semi-transparent radar, wings, demo and scene captures.");
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(output, "validation.txt"), ex.ToString());
                Debug.LogException(ex);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                else throw;
            }
            finally
            {
                typeof(Terminal).GetField("active", Private).SetValue(terminal, null);
                typeof(Terminal).GetProperty("Instance").SetValue(null, null);
            }
        }

        private static void CheckPhone3DMesh(ShaftPhone3DGraphic phone3D)
        {
            using var vh = new VertexHelper();
            typeof(ShaftPhone3DGraphic).GetMethod("OnPopulateMesh", Private, null, new[] { typeof(VertexHelper) }, null)
                .Invoke(phone3D, new object[] { vh });
            Check(vh.currentVertCount > 120, $"3D phone graphic must generate rich 3D mesh vertices, got {vh.currentVertCount}.");
        }

        private static void CheckLayoutAndNonOcclusion(Camera camera, CablePendulum pendulum, RectTransform root,
            RectTransform radarRect, RectTransform leftWing, RectTransform rightWing, RectTransform demoRect, RectTransform eventBanner, bool centeredDemo)
        {
            var previousTarget = camera.targetTexture;
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            try
            {
                camera.targetTexture = target;
                Canvas.ForceUpdateCanvases();

                var radarBounds = CanvasRect(root, radarRect);
                var leftBounds = CanvasRect(root, leftWing);
                var rightBounds = CanvasRect(root, rightWing);
                var demoBounds = CanvasRect(root, demoRect);
                var eventBounds = CanvasRect(root, eventBanner);

                Check(Mathf.Abs(radarBounds.center.x) < 1f, $"Bottom radar must be horizontally centered, got x={radarBounds.center.x}.");
                var plugBottomViewport = camera.WorldToViewportPoint(pendulum.RestPosition + Vector3.down * pendulum.PlugRadius);
                var plugBottomCanvasY = (plugBottomViewport.y - 0.5f) * 1080f;
                Check(radarBounds.yMax < plugBottomCanvasY,
                    $"Radar top {radarBounds.yMax} must stay below resting plug bottom {plugBottomCanvasY}.");

                Check(!radarBounds.Overlaps(leftBounds), $"Radar {radarBounds} overlaps LeftTelemetry {leftBounds}.");
                Check(!radarBounds.Overlaps(rightBounds), $"Radar {radarBounds} overlaps RightTelemetry {rightBounds}.");
                Check(!eventBounds.Overlaps(radarBounds), $"EventBanner {eventBounds} overlaps Radar {radarBounds}.");

                if (centeredDemo)
                {
                    Check(Mathf.Abs(demoBounds.center.x) < 1f, $"Discover demo must be horizontally centered, got x={demoBounds.center.x}.");
                    Check(demoBounds.yMin > radarBounds.yMax,
                        $"Centered Discover demo bottom {demoBounds.yMin} must stay above radar top {radarBounds.yMax}.");
                    Check(!demoBounds.Overlaps(eventBounds), $"Centered Discover demo {demoBounds} overlaps EventBanner {eventBounds}.");
                }
                else
                {
                    Check(demoBounds.xMin > rightBounds.xMax,
                        $"Lower-right demo left {demoBounds.xMin} must stay right of RightTelemetry {rightBounds.xMax}.");
                    Check(!rightBounds.Overlaps(demoBounds), $"RightTelemetry {rightBounds} overlaps TiltDemonstration {demoBounds}.");
                    Check(!radarBounds.Overlaps(demoBounds), $"Radar {radarBounds} overlaps TiltDemonstration {demoBounds}.");
                }
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private static Color SampleMaxColor(Texture2D image, int cx, int cy, float radius, float angleRad, int window)
        {
            var px = Mathf.RoundToInt(cx + Mathf.Cos(angleRad) * radius);
            var py = Mathf.RoundToInt(cy + Mathf.Sin(angleRad) * radius);
            var best = Color.black;
            var bestMag = -1f;
            for (var dy = -window; dy <= window; dy++)
            for (var dx = -window; dx <= window; dx++)
            {
                var c = image.GetPixel(px + dx, py + dy);
                var mag = c.maxColorComponent;
                if (mag > bestMag) { bestMag = mag; best = c; }
            }
            return best;
        }

        private static Color SampleBestRingPixel(Texture2D image, int cx, int cy, float targetR, float angleRad, Func<Color, float> score)
        {
            var best = Color.black;
            var bestScore = float.NegativeInfinity;
            for (var dr = -4f; dr <= 4f; dr += 0.5f)
            {
                var px = Mathf.RoundToInt(cx + Mathf.Cos(angleRad) * (targetR + dr));
                var py = Mathf.RoundToInt(cy + Mathf.Sin(angleRad) * (targetR + dr));
                var c = image.GetPixel(px, py);
                var s = score(c);
                if (s > bestScore) { bestScore = s; best = c; }
            }
            return best;
        }

        private static Rect CanvasRect(RectTransform root, RectTransform target)
        {
            var corners = new Vector3[4];
            target.GetWorldCorners(corners);
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var c in corners)
            {
                var p = (Vector2)root.InverseTransformPoint(c);
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static void Capture(Camera camera, string path, int width, int height, Action<Texture2D> inspect = null)
        {
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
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

        private static void Invoke(object target, string name) =>
            target.GetType().GetMethod(name, Private).Invoke(target, null);

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("[L2 HUD] " + message);
        }
    }
}
