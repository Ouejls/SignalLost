using System;
using System.IO;
using System.Reflection;
using SignalLost.Core.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SignalLost.Prototypes.Level1Maintenance.Editor
{
    /// <summary>Run with -executeMethod SignalLost.Prototypes.Level1Maintenance.Editor.MaintenanceHudValidation.Validate.</summary>
    public static class MaintenanceHudValidation
    {
        private static Camera probeCamera;
        private static Canvas probeCanvas;

        public static void Validate()
        {
            var output = Path.GetFullPath("Logs/L1Hud");
            Directory.CreateDirectory(output);
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var indicator = MakeIndicator(null, Vector2.zero);
                indicator.Present(true, false, MaintenanceArcIndicator.ReadoutMode.None, 0, 0, 1);
                Require(indicator.GripColor == MaintenanceHud.Cyan && indicator.ReadoutAlpha == 0, "Idle brackets must be cyan, without readout.");
                indicator.Present(true, true, MaintenanceArcIndicator.ReadoutMode.Bolt, 0, 270, 0);
                Require(indicator.GripColor == MaintenanceHud.Good && indicator.ReadoutAlpha == 0, "Grab must turn green before the outer ring expands.");
                indicator.Present(true, true, MaintenanceArcIndicator.ReadoutMode.Bolt, 0, 270, 0.12f);
                Require(indicator.ReadoutAlpha > 0 && indicator.ReadoutAlpha < 1, "Expansion must animate.");
                indicator.Present(true, true, MaintenanceArcIndicator.ReadoutMode.Bolt, 0, 270, 1);
                Require(ColoredArea(indicator, MaintenanceHud.Good, -1) < 0.01f && ColoredArea(indicator, MaintenanceHud.Good, 1) < 0.01f, "Zero rotation must leave both outer arcs cyan.");
                indicator.Present(true, true, MaintenanceArcIndicator.ReadoutMode.Bolt, 270, 270, 1);
                var full = ColoredArea(indicator, MaintenanceHud.Good, 1);
                var fullLeft = ColoredArea(indicator, MaintenanceHud.Good, -1);
                using (var probe = new ImageScope(Probe(indicator)))
                    File.WriteAllBytes(Path.Combine(output, "probe-full.png"), probe.Image.EncodeToPNG());
                Require(full > 1000 && Mathf.Abs(full - fullLeft) < full * 0.005f, $"Full green arcs must be symmetric: right {full}, left {fullLeft}.");
                foreach (var fill in new[] { 0.1f, 0.5f, 0.9f })
                {
                    indicator.Present(true, true, MaintenanceArcIndicator.ReadoutMode.Bolt, 270 * fill, 270, 1);
                    var area = ColoredArea(indicator, MaintenanceHud.Good, 1);
                    Require(area > 0 && area < full, "Partial progress must contain cyan and green.");
                    Require(Mathf.Abs(area - ColoredArea(indicator, MaintenanceHud.Good, -1)) < full * 0.005f, "Partial fill must be symmetric within pixel sampling tolerance.");
                    RequireGreenBelowWaterline(indicator, Mathf.Lerp(-104 * MaintenanceArcIndicator.CapRatio, 104 * MaintenanceArcIndicator.CapRatio, fill));
                    if (fill == 0.5f) Require(Mathf.Abs(area / full - 0.5f) < 0.01f, "Half progress must split both arcs at screen height zero.");
                }
                indicator.Present(true, false, MaintenanceArcIndicator.ReadoutMode.Bolt, 135, 270, 1);
                Require(indicator.GripColor == MaintenanceHud.Cyan && indicator.BoltFill == 0.5f, "Release must preserve the supplied bolt progress.");
                foreach (var readings in new[] { new Vector2(24, 24), new Vector2(24, 0), Vector2.zero, new Vector2(0, 24) })
                {
                    indicator.Present(true, false, MaintenanceArcIndicator.ReadoutMode.Voltage, readings.x, readings.y, 1);
                    var left = readings.x > 0 ? MaintenanceHud.Good : MaintenanceHud.Bad;
                    var right = readings.y > 0 ? MaintenanceHud.Good : MaintenanceHud.Bad;
                    Require(indicator.LeftVoltageColor == left && indicator.RightVoltageColor == right, "Voltage colors must be independent.");
                    Require(ColoredArea(indicator, left, -1) > 1000 && ColoredArea(indicator, right, 1) > 1000, "Voltage colors must reach the rendered arcs.");
                }
                indicator.Present(true, false, MaintenanceArcIndicator.ReadoutMode.None, 0, 0, 0.12f);
                Require(indicator.ReadoutAlpha > 0 && indicator.ReadoutAlpha < 1, "Readout must retract.");
                indicator.Present(true, false, MaintenanceArcIndicator.ReadoutMode.None, 0, 0, 1);
                Require(indicator.ReadoutAlpha == 0, "Readout must fully disappear.");
                indicator.gameObject.SetActive(false); indicator.gameObject.SetActive(true);
                Require(indicator.Mode == MaintenanceArcIndicator.ReadoutMode.None && indicator.ReadoutAlpha == 0, "Hidden HUD must clear its reveal state.");
                ValidateStyle(indicator);
                ValidateFocusAndCalibration(indicator, output);
                ValidateAlignment(indicator);
                Object.DestroyImmediate(indicator.gameObject);
                ValidateTaskBanner();
                Capture(output);
                ValidateSceneHud(output);
                ValidateHandProjection();
                File.WriteAllText(Path.Combine(output, "validation.txt"), "PASS: large cyan one-line task banner; calibration title; fade/180-degree turn/split/scan; delayed level-title reversal; queued stage transitions; live task counts; angle difference and tolerance in shared arcs; aligned green completion; removed inspection card; focus reveal/retraction; calibration percentages; green bolt target; B612 Mono; rendered fill and voltage colors; scene wiring and animation capture.\n");
                Debug.Log("[L1 HUD] PASS: doubled B612 instrument, analytic arcs, rendered states and scene wiring.");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(output, "validation.txt"), ex.ToString());
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        private static MaintenanceArcIndicator MakeIndicator(Transform parent, Vector2 position)
        {
            var go = new GameObject("ArcIndicator", typeof(RectTransform), typeof(CanvasRenderer), typeof(MaintenanceArcIndicator));
            var indicator = go.GetComponent<MaintenanceArcIndicator>();
            indicator.rectTransform.SetParent(parent, false);
            indicator.rectTransform.sizeDelta = new Vector2(640, 280);
            indicator.rectTransform.localScale = Vector3.one * MaintenanceArcIndicator.InstrumentScale;
            indicator.rectTransform.anchoredPosition = position;
            indicator.raycastTarget = false;
            return indicator;
        }

        private static Texture2D Probe(MaintenanceArcIndicator indicator)
        {
            if (probeCamera == null)
            {
                probeCamera = new GameObject("ProbeCamera", typeof(Camera)).GetComponent<Camera>();
                probeCamera.clearFlags = CameraClearFlags.SolidColor;
                probeCamera.backgroundColor = Color.black;
                probeCanvas = new GameObject("ProbeCanvas", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
                probeCanvas.renderMode = RenderMode.ScreenSpaceCamera;
                probeCanvas.worldCamera = probeCamera; probeCanvas.planeDistance = 2;
            }
            indicator.transform.SetParent(probeCanvas.transform, false);
            indicator.rectTransform.anchoredPosition = Vector2.zero;
            var target = new RenderTexture(1280, 560, 24);
            probeCamera.targetTexture = target;
            Canvas.ForceUpdateCanvases();
            probeCamera.Render(); probeCamera.Render();
            Require(!ShaderUtil.ShaderHasError(indicator.material.shader), "Arc shader must compile before checking rendered pixels.");
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(1280, 560, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 560), 0, 0); image.Apply();
            RenderTexture.active = previous;
            probeCamera.targetTexture = null;
            target.Release(); Object.DestroyImmediate(target);
            return image;
        }

        private static float ColoredArea(MaintenanceArcIndicator indicator, Color color, int side)
        {
            var image = Probe(indicator);
            try
            {
                var pixels = image.GetPixels32();
                var result = 0f;
                for (var y = 60; y < 500; y++)
                for (var x = 420; x < 860; x++)
                {
                    var point = new Vector2(x + 0.5f - 640, y + 0.5f - 280) / 2;
                    if (Mathf.Sign(point.x) != side || point.magnitude < 100 || point.magnitude > 108) continue;
                    if (Matches(pixels[y * 1280 + x], color)) result += 0.25f;
                }
                return result;
            }
            finally { Object.DestroyImmediate(image); }
        }

        private static void RequireGreenBelowWaterline(MaintenanceArcIndicator indicator, float waterline)
        {
            var image = Probe(indicator);
            try
            {
                var pixels = image.GetPixels32();
                for (var y = 60; y < 500; y++)
                for (var x = 420; x < 860; x++)
                {
                    var point = new Vector2(x + 0.5f - 640, y + 0.5f - 280) / 2;
                    if (point.magnitude > 100 && point.magnitude < 108 && Matches(pixels[y * 1280 + x], MaintenanceHud.Good))
                        Require(point.y <= waterline + 0.75f, "Green fill extends above its horizontal waterline.");
                }
            }
            finally { Object.DestroyImmediate(image); }
        }

        private static bool Matches(Color32 pixel, Color color) => color == MaintenanceHud.Good
            ? pixel.g > 60 && pixel.g > pixel.b * 1.12f && pixel.g > pixel.r * 1.12f
            : color == MaintenanceHud.Bad ? pixel.r > 60 && pixel.r > pixel.g * 1.12f : pixel.b > 60 && pixel.b > pixel.r * 1.12f;

        private static void ValidateStyle(MaintenanceArcIndicator indicator)
        {
            Require(MaintenanceArcIndicator.ReadoutFont != null && MaintenanceArcIndicator.ReadoutFont.fontNames[0].Contains("B612"), "Bundled B612 Mono is required.");
            Require(!ShaderUtil.ShaderHasError(indicator.material.shader), "Arc shader must compile.");
            Require(indicator.rectTransform.localScale == Vector3.one * 2, "Instrument must be twice its original size.");
            indicator.Present(true, false, MaintenanceArcIndicator.ReadoutMode.Voltage, 24, 24, 1);
            var number = indicator.transform.Find("LeftValue").GetComponent<Text>();
            Require(number.font == MaintenanceArcIndicator.ReadoutFont && number.text == "024" && number.fontSize == 128, "Readings must use full-resolution B612 Mono.");
            using var scope = new ImageScope(Probe(indicator));
            var image = scope.Image;
            File.WriteAllBytes(Path.GetFullPath("Logs/L1Hud/probe-style.png"), image.EncodeToPNG());
            // Sample across an arc's cap: both its inside and outside edge must
            // stop on the same horizontal line, with no distant halo above it.
            var cap = MaintenanceArcIndicator.OuterRadius * MaintenanceArcIndicator.CapRatio;
            foreach (var localX in new[] { 63f, 69f })
            {
                var below = Sample(image, localX, cap - 1);
                var above = Sample(image, localX, cap + 10);
                Require(below.g > 0.7f && above.maxColorComponent < 0.12f, $"Arc ends must have horizontal cuts: x={localX}, below={below}, above={above}.");
            }
            var core = Sample(image, 104, 0);
            var edge = Sample(image, 109, 0);
            var outside = Sample(image, 112, 0);
            Require(core.g > 0.8f && edge.g > 0.02f && edge.g < 0.8f && outside.maxColorComponent < 0.01f,
                $"Arc needs only a pixel-sized soft edge: core={core}, edge={edge}, outside={outside}.");
            foreach (var radius in new[] { MaintenanceArcIndicator.GripRadius, MaintenanceArcIndicator.OuterRadius })
                for (var x = -35; x <= 35; x += 5)
                    foreach (var y in new[] { radius * MaintenanceArcIndicator.CapRatio, -radius * MaintenanceArcIndicator.CapRatio })
                        Require(Sample(image, x, y).maxColorComponent < 0.01f, "No connecting lines or glow may bridge the left and right arc caps.");
            Require(Sample(image, 107, 0).g > 0.8f, "Outer stroke must be thicker than the old six-unit arc.");
        }

        private static Color Sample(Texture2D image, float x, float y) => image.GetPixel(Mathf.RoundToInt(640 + x * 2), Mathf.RoundToInt(280 + y * 2));
        private static void ValidateFocusAndCalibration(MaintenanceArcIndicator indicator, string output)
        {
            indicator.gameObject.SetActive(false); indicator.gameObject.SetActive(true);
            indicator.Present(false, false, MaintenanceArcIndicator.ReadoutMode.None, 0, 0, 1);
            Require(indicator.FocusReveal == 0 && indicator.ReadoutAlpha == 0, "Unfocused instrument must be completely folded.");
            indicator.Present(true, false, MaintenanceArcIndicator.ReadoutMode.None, 0, 0, MaintenanceArcIndicator.FocusDuration * 0.5f);
            Require(indicator.FocusReveal > 0 && indicator.FocusReveal < 1 && indicator.ReadoutAlpha == 0, "Focusing must expand the inner arc without a readout.");
            using (var image = new ImageScope(Probe(indicator)))
            {
                Require(Sample(image.Image, 66, 0).b > 0.3f && Sample(image.Image, 53, 40).maxColorComponent < 0.01f,
                    "Inner arc must unfold up/down from the horizontal midline.");
                File.WriteAllBytes(Path.Combine(output, "focus-half.png"), image.Image.EncodeToPNG());
            }
            indicator.Present(true, true, MaintenanceArcIndicator.ReadoutMode.Bolt, 135, 270, 1);
            Require(indicator.FocusReveal == 1 && indicator.ReadoutAlpha == 1, "Focused bolt must fully open both rings.");
            Require(indicator.transform.Find("RightValue").GetComponent<Text>().color == MaintenanceHud.Good, "Bolt target degrees must be green.");
            indicator.Present(false, false, MaintenanceArcIndicator.ReadoutMode.None, 0, 0, MaintenanceArcIndicator.RevealDuration * 0.5f);
            Require(indicator.FocusReveal == 1 && indicator.ReadoutAlpha > 0 && indicator.ReadoutAlpha < 1, "Outer ring must retract while inner remains open.");
            indicator.Present(false, false, MaintenanceArcIndicator.ReadoutMode.None, 0, 0, MaintenanceArcIndicator.RevealDuration * 0.5f);
            Require(indicator.FocusReveal > 0.999f && indicator.ReadoutAlpha == 0, "Inner must wait for outer to close.");
            indicator.Present(false, false, MaintenanceArcIndicator.ReadoutMode.None, 0, 0, MaintenanceArcIndicator.FocusDuration * 0.5f);
            Require(indicator.FocusReveal > 0 && indicator.FocusReveal < 1, "Inner must then fold back to the midline.");
            indicator.Present(true, false, MaintenanceArcIndicator.ReadoutMode.None, 0, 0, 1);
            Require(indicator.FocusReveal == 1 && indicator.ReadoutAlpha == 0, "Reacquisition must reopen the inner arc cleanly.");
            indicator.Present(false, false, MaintenanceArcIndicator.ReadoutMode.None, 0, 0, 1);
            using (var image = new ImageScope(Probe(indicator)))
                Require(Sample(image.Image, 66, 0).maxColorComponent < 0.01f, "Folded inner arc must leave no residual midline.");
            indicator.Present(false, false, MaintenanceArcIndicator.ReadoutMode.Calibration, 50, 50, 0.1f);
            Require(indicator.FocusReveal > 0 && indicator.ReadoutAlpha > 0, "Calibration must reveal both rings together.");
            foreach (var percent in new[] { 0, 50, 100 })
            {
                indicator.Present(false, false, MaintenanceArcIndicator.ReadoutMode.Calibration, percent, percent, 1);
                var left = indicator.transform.Find("LeftValue").GetComponent<Text>();
                var right = indicator.transform.Find("RightValue").GetComponent<Text>();
                Require(left.text == right.text && left.text == percent.ToString("000"), "Both calibration numbers must show the same progress.");
                using var image = new ImageScope(Probe(indicator));
                foreach (var at in new[] { new Vector2(61, -25), new Vector2(100, -28) })
                {
                    var bottom = Sample(image.Image, at.x, at.y);
                    var top = Sample(image.Image, at.x, -at.y);
                    Require(Matches((Color32)bottom, percent == 0 ? MaintenanceHud.Cyan : MaintenanceHud.Good), "Both calibration rings must fill green from below.");
                    Require(Matches((Color32)top, percent == 100 ? MaintenanceHud.Good : MaintenanceHud.Cyan), "Both calibration rings must complete together.");
                }
                if (percent == 50) File.WriteAllBytes(Path.Combine(output, "calibration-half.png"), image.Image.EncodeToPNG());
            }
        }
        private sealed class ImageScope : IDisposable
        {
            public Texture2D Image { get; }
            public ImageScope(Texture2D image) => Image = image;
            public void Dispose() => Object.DestroyImmediate(Image);
        }

        private static void ValidateAlignment(MaintenanceArcIndicator indicator)
        {
            var previous = 0f;
            foreach (var error in new[] { 180f, 90f, 30f, 10f, 0f })
            {
                indicator.Present(true, true, MaintenanceArcIndicator.ReadoutMode.Alignment, error, 10, 1);
                Require(indicator.AlignmentFill >= previous, "Alignment green fill must rise as angle error shrinks.");
                previous = indicator.AlignmentFill;
                var left = indicator.transform.Find("LeftValue").GetComponent<Text>();
                var right = indicator.transform.Find("RightValue").GetComponent<Text>();
                Require(left.text == error.ToString("000") && right.text == "010" && right.color == MaintenanceHud.Good,
                    "Alignment digits must show angle error and green tolerance.");
                Require(left.color == (error <= 10 ? MaintenanceHud.Good : MaintenanceHud.Cyan), "Aligned error must turn green at the gameplay tolerance.");
                if (error <= 10) Require(indicator.AlignmentFill == 1 && ColoredArea(indicator, MaintenanceHud.Good, 1) > 1000,
                    "Within tolerance, the rendered outer arcs must be fully green.");
            }
        }

        private static void ValidateTaskBanner()
        {
            var banner = new GameObject("TaskBanner", typeof(RectTransform), typeof(MaintenanceTaskBanner)).GetComponent<MaintenanceTaskBanner>();
            banner.transform.SetParent(probeCanvas.transform, false);
            banner.Present(true, "Calibrate", "unused", 1);
            Require(banner.DisplayedText == "PWR-01 / 机械臂校准" && banner.ScanReveal == 1,
                "Calibration must show only the former small title as the large task line.");
            var label = banner.transform.Find("TaskScanMask/TaskText").GetComponent<Text>();
            Require(label.color == MaintenanceHud.Cyan && label.fontSize == 52, "Banner must use larger cyan type.");
            Require(label.fontStyle == FontStyle.Bold, "Task title must be bold for readability.");
            var backdrop = banner.transform.Find("TaskBackdrop").GetComponent<Image>();
            Require(backdrop.color.a > 0.6f && backdrop.color.a < 0.9f && backdrop.color.r < 0.1f,
                "Title needs a translucent dark gray backing between its rails.");
            Require(Mathf.Abs(backdrop.rectTransform.rect.width - (banner.BarHalfSpread * 2 - 6)) < 0.01f,
                "Backdrop must fit inside the two cyan rails.");
            banner.Present(false, "Unbolt", "拆下 3 颗螺栓", MaintenanceTaskBanner.AppearDuration);
            Require(banner.Phase == MaintenanceTaskBanner.Motion.Rotate && banner.ScanReveal == 0 && banner.BarHalfSpread == 3,
                "Intro must start with one central rectangle and no visible title.");
            Require(backdrop.color.a == 0 && backdrop.rectTransform.rect.width == 0, "Backing must close with the title before rotation.");
            banner.Present(false, "Unbolt", "拆下 3 颗螺栓", MaintenanceTaskBanner.RotateDuration * 0.5f);
            Require(Mathf.Abs(Mathf.DeltaAngle(90, banner.transform.Find("TaskFrame").localEulerAngles.z)) < 0.01f,
                "Central rectangle must rotate through 90 degrees halfway through its turn.");
            banner.Present(false, "Unbolt", "拆下 3 颗螺栓", MaintenanceTaskBanner.RotateDuration * 0.5f);
            banner.Present(false, "Unbolt", "拆下 3 颗螺栓", MaintenanceTaskBanner.ScanDuration * 0.5f);
            Require(banner.ScanReveal > 0 && banner.ScanReveal < 1 && banner.BarHalfSpread > 3,
                "Split rails must reveal the title with a moving scan mask.");
            banner.Present(false, "Unbolt", "拆下 3 颗螺栓", MaintenanceTaskBanner.ScanDuration * 0.5f);
            Require(banner.Phase == MaintenanceTaskBanner.Motion.Hold && banner.DisplayedText == "第一关 · 例行检修", "First task reveal must introduce the level name.");
            banner.Present(false, "Unbolt", "拆下 3 颗螺栓", MaintenanceTaskBanner.TitleHold + MaintenanceTaskBanner.ScanDuration * 0.5f);
            Require(banner.Phase == MaintenanceTaskBanner.Motion.Collapse && banner.ScanReveal > 0 && banner.ScanReveal < 1,
                "Level title must close by reversing the scan after its hold.");
            banner.Present(false, "Diagnose", "检查输入与输出", 2);
            Require(banner.Phase == MaintenanceTaskBanner.Motion.Hold && banner.DisplayedText == "检查输入与输出",
                "A new stage queued during the transition must become the next fully revealed title.");
            banner.Present(false, "Diagnose", "检查输入与输出 · 1/3", 0);
            Require(banner.Phase == MaintenanceTaskBanner.Motion.Hold && banner.DisplayedText.EndsWith("1/3"), "Live counters must update without replaying the stage transition.");
            banner.Present(true, "Calibrate", "unused", 0);
            banner.Present(false, "Replace", "换入备件", 2);
            Require(banner.DisplayedText == "第一关 · 例行检修", "Recalibration must reset the level introduction.");
            Object.DestroyImmediate(banner.gameObject);
        }

        private static void Capture(string output)
        {
            var camera = new GameObject("PreviewCamera", typeof(Camera)).GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.025f, 0.055f, 0.07f);
            var target = new RenderTexture(2560, 1800, 24);
            camera.targetTexture = target;
            var canvas = new GameObject("Preview", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera; canvas.planeDistance = 2;
            var titles = new[] { "01  /  READY", "02  /  GRIPPED", "03  /  TURNING", "04  /  UNLOCKED", "05  /  INPUT + OUTPUT", "06  /  INPUT ONLY" };
            for (var i = 0; i < 6; i++)
            {
                var at = new Vector2(i % 2 == 0 ? -640 : 640, 600 - i / 2 * 600);
                var indicator = MakeIndicator(canvas.transform, at);
                var mode = i == 0 ? MaintenanceArcIndicator.ReadoutMode.None : i < 4 ? MaintenanceArcIndicator.ReadoutMode.Bolt : MaintenanceArcIndicator.ReadoutMode.Voltage;
                indicator.Present(true, i == 1 || i == 2, mode, i == 2 ? 135 : i == 3 ? 270 : i >= 4 ? 24 : 0, i < 4 ? 270 : i == 4 ? 24 : 0, 1);
                Label(canvas.transform, titles[i], at + new Vector2(0, 250), 32, MaintenanceHud.Cyan, 1000);
                if (i == 0) continue;
                Label(canvas.transform, i < 4 ? "TURN / DEG" : "INPUT / V", at + new Vector2(-410, 96), 34, MaintenanceHud.Cyan, 320);
                Label(canvas.transform, i < 4 ? "UNLOCK / DEG" : "OUTPUT / V", at + new Vector2(410, 96), 34, MaintenanceHud.Cyan, 320);
            }
            Canvas.ForceUpdateCanvases();
            camera.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(2560, 1800, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 2560, 1800), 0, 0); image.Apply();
            File.WriteAllBytes(Path.Combine(output, "arc-states.png"), image.EncodeToPNG());
            RenderTexture.active = previous;
            camera.targetTexture = null;
            target.Release();
            Object.DestroyImmediate(image); Object.DestroyImmediate(target);
        }

        private static void Label(Transform parent, string value, Vector2 at, int size, Color color, float width)
        {
            var text = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(parent, false);
            text.rectTransform.sizeDelta = new Vector2(width, 40); text.rectTransform.anchoredPosition = at;
            text.font = CoreHud.Typeface; text.fontSize = size; text.text = value; text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
        }

        public static void ValidateHandProjection()
        {
            EditorSceneManager.OpenScene(MaintenanceBuilder.ScenePath);
            var level = Object.FindFirstObjectByType<MaintenanceLevel>();
            Invoke(level, "Awake");
            level.Input.SelectSource(SignalLost.Core.Arm.ArmInputRouter.InputSource.Hand);
            var camera = level.viewCamera;
            var privateMethod = BindingFlags.Instance | BindingFlags.NonPublic;
            var updateClaw = typeof(MaintenanceLevel).GetMethod("UpdateGripper", privateMethod);
            var findPart = typeof(MaintenanceLevel).GetMethod("FindPart", privateMethod);
            foreach (var aspect in new[] { 4f / 3f, 16f / 10f, 16f / 9f })
            {
                camera.aspect = aspect;
                foreach (var hand in new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up, new Vector2(.5f, .5f), new Vector2(.25f, .9f) })
                {
                    Set(level.Input, "Position", hand);
                    var target = level.WorkPosition(hand, -.64f);
                    updateClaw.Invoke(level, new object[] { target });
                    var screen = camera.WorldToViewportPoint(level.gripper.position);
                    Require(screen.z > 0f && Vector2.Distance(new Vector2(screen.x, 1f - screen.y), hand) < .0005f,
                        "Free claw misses camera palm " + hand + " at display aspect " + aspect);
                }
                void CheckPick(MaintenancePart part)
                {
                    var screen = camera.WorldToViewportPoint(part.transform.position);
                    var hand = new Vector2(screen.x, 1f - screen.y);
                    Set(level.Input, "Position", hand);
                    var picked = findPart.Invoke(level, new object[] { level.WorkPosition(hand, -.64f) });
                    Require(ReferenceEquals(picked, part), "Palm over " + part.name + " must pick it at its own depth");
                }
                Set(level, "Current", MaintenanceLevel.Stage.Unbolt);
                foreach (var bolt in level.bolts) CheckPick(bolt);
                Set(level, "Current", MaintenanceLevel.Stage.Replace);
                foreach (var part in level.modules) CheckPick(part);
            }
            foreach (var source in new[] { SignalLost.Core.Arm.ArmInputRouter.InputSource.KeyboardMouse, SignalLost.Core.Arm.ArmInputRouter.InputSource.PhoneTouch })
            {
                level.Input.SelectSource(source);
                var corner = level.WorkPosition(Vector2.one, -.64f);
                Require(Mathf.Approximately(corner.x, level.workMax.x) && Mathf.Approximately(corner.y, level.workMin.y),
                    "Existing workbench coordinates changed for " + source);
            }
            Debug.Log("[L1] Hand projection passed at 4:3, 16:10 and 16:9, including all three bolts and four modules.");
        }

        private static void ValidateSceneHud(string output)
        {
            // Exercise the real HUD and serialized level references without
            // entering Play Mode, starting a server, or saving scene changes.
            EditorSceneManager.OpenScene(MaintenanceBuilder.ScenePath);
            var level = Object.FindFirstObjectByType<MaintenanceLevel>();
            Invoke(level, "Awake");
            level.Input.SelectSource(SignalLost.Core.Arm.ArmInputRouter.InputSource.KeyboardMouse);
            foreach (var bolt in level.bolts) bolt.ResetPart();
            foreach (var part in level.modules) part.ResetPart();
            var hud = level.GetComponent<MaintenanceHud>();
            Invoke(hud, "Awake");
            var root = level.transform.Find("MaintenanceHUD");
            var indicator = root.GetComponentInChildren<MaintenanceArcIndicator>();
            var header = root.Find("CurrentObjective").GetComponent<RectTransform>();
            Require(!header.GetComponent<Image>().enabled && header.anchorMax.y < 0.92f, "Task header must be lowered and transparent.");
            Require(!header.Find("Stage").gameObject.activeSelf && !header.Find("Objective").gameObject.activeSelf, "Both old header lines must be replaced by one large task line.");
            var banner = header.GetComponent<MaintenanceTaskBanner>();
            Require(indicator.rectTransform.localScale == Vector3.one * 2, "Scene instrument must be doubled.");
            var label = indicator.transform.Find("ReadoutLabels/LeftLabel").GetComponent<Text>();
            Require(label.fontSize == 36 && label.rectTransform.localScale == Vector3.one * 0.5f, "Labels must use doubled, crisp font rendering.");
            foreach (var instrumentLabel in indicator.transform.Find("ReadoutLabels").GetComponentsInChildren<Text>(true))
                Require(instrumentLabel.color == MaintenanceHud.Cyan, "All instrument labels must be readable cyan.");
            Require(root.Find("Grip") == null, "Old floating grip text must be removed.");
            Require(root.Find("Inspection") == null, "Angle-difference card must no longer be created.");
            level.Input.SelectSource(SignalLost.Core.Arm.ArmInputRouter.InputSource.Hand);
            Set(level, "Current", MaintenanceLevel.Stage.Calibrate);
            var hands = new[] { new SignalLost.Prototypes.PhoneTerminal.HandPointData { X = 0.5f, Y = 0.5f, Size = 0.1f } };
            level.Input.HandFilter.Step(hands, 16f / 9f, 10, 0);
            level.Input.HandFilter.Step(hands, 16f / 9f, 10.5f, 0.5f);
            Invoke(hud, "Update");
            Require(banner.DisplayedText == "PWR-01 / 机械臂校准", "Scene calibration banner must show former small title text.");
            Require(indicator.Mode == MaintenanceArcIndicator.ReadoutMode.Calibration && indicator.CalibrationFill == 0.5f, "HUD must forward actual hand calibration progress.");
            indicator.Present(false, false, indicator.Mode, 50, 50, 1);
            Invoke(hud, "Update");
            Require(!root.Find("Center").gameObject.activeSelf && !root.Find("Reticle").gameObject.activeSelf, "Calibration must replace the center card and hide the hand pointer.");
            Require(indicator.transform.Find("LeftValue").GetComponent<Text>().text == "050" && indicator.transform.Find("RightValue").GetComponent<Text>().text == "050", "HUD must show equal calibration percentages.");
            SaveCamera(level.viewCamera, Path.Combine(output, "scene-calibration.png"));
            level.Input.HandFilter.Step(hands, 16f / 9f, 11.01f, 0.51f);
            Set(level, "Current", MaintenanceLevel.Stage.Unbolt);
            Invoke(hud, "Update");
            Require(indicator.Mode == MaintenanceArcIndicator.ReadoutMode.Calibration && indicator.CalibrationFill == 1, "Ready transition must visibly retain 100% calibration.");
            typeof(MaintenanceHud).GetField("calibrationCompleteUntil", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(hud, -1f);
            Invoke(hud, "Update");
            Require(indicator.Mode == MaintenanceArcIndicator.ReadoutMode.None, "Calibration completion must return to focus-based HUD.");
            level.Input.SelectSource(SignalLost.Core.Arm.ArmInputRouter.InputSource.KeyboardMouse);
            indicator.Present(false, false, MaintenanceArcIndicator.ReadoutMode.None, 0, 0, 1);
            Set(level, "Current", MaintenanceLevel.Stage.Unbolt);
            var boltPart = level.bolts[0];
            boltPart.Pick(); boltPart.TurnBolt(135);
            Set(level, "Held", boltPart);
            Invoke(hud, "Update");
            indicator.Present(true, true, indicator.Mode, boltPart.BoltAngle, level.boltRequiredAngle, 1);
            Invoke(hud, "Update");
            Require(indicator.Mode == MaintenanceArcIndicator.ReadoutMode.Bolt && indicator.BoltFill == 0.5f, "HUD must forward actual bolt progress.");
            Require(root.Find("Inspection") == null && indicator.rectTransform.anchoredPosition == Vector2.zero, "Bolt readings must use the centered arc without the old card.");
            banner.Present(false, level.Current.ToString(), level.Objective(), 6);
            SaveCamera(level.viewCamera, Path.Combine(output, "scene-bolt.png"));
            Require(!root.Find("Feedback").gameObject.activeSelf, "Bottom hint box must stay hidden during gameplay.");
            boltPart.TurnBolt(level.boltRequiredAngle);
            Set(level, "Held", null);
            Invoke(hud, "Update");
            Require(indicator.Mode == MaintenanceArcIndicator.ReadoutMode.Bolt && indicator.BoltFill == 1, "Auto-release must still show full completion.");
            typeof(MaintenanceHud).GetField("indicatedBolt", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(hud, null);
            Set(level, "Current", MaintenanceLevel.Stage.Diagnose);
            level.coverHinge.localRotation = Quaternion.Euler(0, 105, 0);
            Set(level, "Hovered", level.modules[1]);
            Invoke(hud, "Update");
            var readings = level.Readings(level.modules[1]);
            indicator.Present(true, false, indicator.Mode, readings.input, readings.output, 1);
            Require(indicator.Mode == MaintenanceArcIndicator.ReadoutMode.Voltage && indicator.LeftVoltageColor == MaintenanceHud.Good && indicator.RightVoltageColor == MaintenanceHud.Bad,
                "Faulty module must drive left-green/right-red diagnostics.");
            Require(root.Find("Inspection") == null, "Diagnostic voltage card must be absent.");
            banner.Present(false, level.Current.ToString(), level.Objective(), 3);
            SaveCamera(level.viewCamera, Path.Combine(output, "scene-diagnose.png"));
            var module = level.modules[3];
            module.Pick();
            Set(module, "Roll", 65f);
            Set(level, "Hovered", null);
            Set(level, "Held", module);
            Set(level, "Current", MaintenanceLevel.Stage.Replace);
            Invoke(hud, "Update");
            Require(indicator.Mode == MaintenanceArcIndicator.ReadoutMode.Alignment && !indicator.Aligned, "Held replacement must use the shared angle instrument.");
            indicator.Present(true, true, indicator.Mode, 65, level.insertionTolerance, 1);
            Invoke(hud, "Update");
            banner.Present(false, level.Current.ToString(), level.Objective(), 3);
            SaveCamera(level.viewCamera, Path.Combine(output, "scene-alignment.png"));
            Set(module, "Roll", 5f);
            Invoke(hud, "Update");
            Require(indicator.Aligned && indicator.AlignmentFill == 1, "Actual insertion tolerance must drive full green alignment arcs.");
            SaveCamera(level.viewCamera, Path.Combine(output, "scene-aligned.png"));
            Set(level, "Held", null);
            Set(level, "Hovered", null);
            Invoke(hud, "Update");
            Require(indicator.Mode == MaintenanceArcIndicator.ReadoutMode.None, "Leaving the target must retract readings.");
            indicator.Present(false, false, MaintenanceArcIndicator.ReadoutMode.None, 0, 0, 1);
            Require(indicator.FocusReveal == 0 && indicator.ReadoutAlpha == 0, "No target must leave the central instrument folded.");
            CaptureTaskAnimation(level, banner, output);
            Set(level, "Current", MaintenanceLevel.Stage.Complete);
            Invoke(hud, "Update");
            banner.Present(false, level.Current.ToString(), level.Objective(), 3);
            Require(!root.Find("Center").gameObject.activeSelf && !root.Find("Feedback").gameObject.activeSelf,
                "Completion must not display a central text card or bottom hint box.");
            SaveCamera(level.viewCamera, Path.Combine(output, "scene-complete.png"));
        }

        private static void CaptureTaskAnimation(MaintenanceLevel level, MaintenanceTaskBanner banner, string output)
        {
            var folder = Path.Combine(output, "TaskAnimation");
            Directory.CreateDirectory(folder);
            level.transform.Find("MaintenanceHUD").GetComponentInChildren<MaintenanceArcIndicator>().gameObject.SetActive(false);
            banner.Present(true, "Calibrate", "", 0);
            for (var frame = 0; frame < 90; frame++)
            {
                var calibrating = frame < 10;
                var key = frame < 64 ? "Unbolt" : "Diagnose";
                var task = frame < 64 ? "逆时针拧开面板上的 3 颗螺栓 · 0/3" : "逐个检查模块的输入与输出，找出故障来源";
                banner.Present(calibrating, key, task, 0.1f);
                SaveCamera(level.viewCamera, Path.Combine(folder, $"frame-{frame:000}.png"), 960, 540);
            }
        }

        private static void SaveCamera(Camera camera, string path, int width = 1920, int height = 1080)
        {
            var previousTarget = camera.targetTexture;
            var target = new RenderTexture(width, height, 24);
            camera.targetTexture = target;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            camera.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            RenderTexture.active = previous;
            camera.targetTexture = previousTarget;
            target.Release();
            Object.DestroyImmediate(image); Object.DestroyImmediate(target);
        }

        private static void Invoke(object target, string name) => target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
        private static void Set(object target, string name, object value) => target.GetType().GetProperty(name).SetValue(target, value);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
