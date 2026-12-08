using static SignalLost.Core.UI.ExhibitLanguage;
// 关卡 2 的主画面 HUD：保留顶部单行扫描任务栏（MaintenanceTaskBanner），取消多余的中央弧形指示器，
// 将半透明全息俯视雷达与紧凑 B612 Mono 读数翼置于屏幕底部居中挑台区（零遮挡主画面且位于中央视线正下方）。
// 工作人员调试状态与快捷键栏默认按 H 键隐藏。

using System.Collections.Generic;
using System.Globalization;
using SignalLost.Core.UI;
using SignalLost.Prototypes.Level1Maintenance;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level2Shaft
{
    public sealed class ShaftHud : MonoBehaviour
    {
        public static readonly Color Info = new(0.45f, 0.92f, 1f);
        public static readonly Color Good = new(0.4f, 1f, 0.55f);
        public static readonly Color Warn = new(1f, 0.75f, 0.3f);
        public static readonly Color Bad = new(1f, 0.42f, 0.36f);

        public const float RadarDiameter = 316f;
        public const float RadarCenterY = 178f;
        private static readonly Color PanelColor = new(0.055f, 0.065f, 0.075f, 0.84f);

        [SerializeField] private CablePendulum pendulum;
        [Tooltip("机器人镜头，雷达上标出它的位置")]
        [SerializeField] private Transform viewer;
        [Tooltip("旧版雷达直径字段（保留序列化兼容，实际使用 RadarDiameter）")]
        [SerializeField] private float radarSize = 440f;

        private ShaftLevel level;
        private ShaftTilt tilt;
        private CoreHud core;
        private Font font;
        private MaintenanceTaskBanner taskBanner;
        private ShaftTiltDemo tutorial;
        private RadarGraphic radar;

        private GameObject leftWing, rightWing, radarCaptionObject;
        private Image leftWingBar, rightWingBar;
        private Text leftWingLabel, leftWingValue, rightWingLabel, rightWingValue;

        private RectTransform eventBannerRect;
        private Image eventBannerAccent;
        private Text eventBannerText;

        private GameObject calibrationPanel;
        private Image calibAccent, calibFill;
        private Text calibPrompt, calibPercent;

        private RectTransform interruptionBox;
        private Image interruptionAccent;
        private Text interruptionText, statusText, connectionText, helpText;
        private readonly Dictionary<ShaftSocket, Text> socketLabels = new();

        private ShaftLevel.Step currentStep;
        private string taskKey, objective, hint, toast, interruption;
        private Color toastColor;
        private float toastUntil, alertFlashUntil, completionUntil, calibrationUntil;
        private bool calibratingBefore;
        private float completionLeft, completionRight;
        private string completionMessage;

        private void Awake()
        {
            level = GetComponent<ShaftLevel>();
            tilt = GetComponent<ShaftTilt>();
            font = CoreHud.Typeface;
            var camera = viewer != null ? viewer.GetComponent<Camera>() : Camera.main;
            var root = (RectTransform)CoreHud.CreateCanvas(transform, "ShaftHUD", camera, 10, false).transform;

            core = CoreHud.Build(root);
            root.Find("Feedback").gameObject.SetActive(false);

            taskBanner = core.Header.gameObject.AddComponent<MaintenanceTaskBanner>();
            taskBanner.LevelTitle = Local("第二关 · 竖井接线");
            taskBanner.CalibrationTitle = Local("GRV-02 / 重力中立校准");
            taskBanner.Initialize();

            BuildRadar(root);
            BuildTelemetryWings(root);
            BuildEventBanner(root);
            BuildCalibrationPanel(root);
            tutorial = ShaftTiltDemo.Create(root);
            BuildInterruption(root);
            BuildStaffPanels(root);
        }

        private void BuildRadar(RectTransform root)
        {
            var radarObject = new GameObject("Radar", typeof(RectTransform), typeof(CanvasRenderer), typeof(RadarGraphic));
            var radarRect = radarObject.GetComponent<RectTransform>();
            radarRect.SetParent(root, false);
            radarRect.anchorMin = radarRect.anchorMax = new Vector2(0.5f, 0f);
            radarRect.pivot = new Vector2(0.5f, 0.5f);
            radarRect.sizeDelta = Vector2.one * RadarDiameter;
            radarRect.anchoredPosition = new Vector2(0f, RadarCenterY);

            radar = radarObject.GetComponent<RadarGraphic>();
            radar.raycastTarget = false;
            radar.Setup(pendulum, viewer, level);

            var caption = Label(root, "RadarCaption", 15, TextAnchor.MiddleCenter, new Color(Info.r, Info.g, Info.b, 0.85f), Vector2.zero, new Vector2(180f, 24f));
            caption.fontStyle = FontStyle.Bold;
            caption.rectTransform.anchorMin = caption.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            caption.rectTransform.pivot = new Vector2(0.5f, 1f);
            caption.rectTransform.anchoredPosition = new Vector2(-232f, 118f);
            AddShadow(caption, 1.2f);
            caption.text = Local("俯视雷达 · ↑ 前方");
            radarCaptionObject = caption.gameObject;

            if (pendulum == null) return;
            foreach (var socket in pendulum.Sockets)
            {
                if (socket == null) continue;
                var label = Label(radarRect, socket.name, 15, TextAnchor.MiddleLeft, Color.white, Vector2.zero, new Vector2(110f, 22f));
                label.fontStyle = FontStyle.Bold;
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                label.rectTransform.pivot = new Vector2(0f, 0.5f);
                AddShadow(label, 1.2f);
                label.text = socket.DisplayName;
                socketLabels[socket] = label;
            }
        }

        private void BuildTelemetryWings(RectTransform root)
        {
            (leftWing, leftWingBar, leftWingLabel, leftWingValue) = CreateWing(root, "LeftTelemetry", -232f, leftEdge: true);
            (rightWing, rightWingBar, rightWingLabel, rightWingValue) = CreateWing(root, "RightTelemetry", 232f, leftEdge: false);
        }

        private (GameObject box, Image bar, Text label, Text value) CreateWing(RectTransform root, string name, float offsetX, bool leftEdge)
        {
            var box = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = box.GetComponent<RectTransform>();
            rect.SetParent(root, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(offsetX, RadarCenterY);
            rect.sizeDelta = new Vector2(136f, 96f);
            var bg = box.GetComponent<Image>();
            bg.color = new Color(0.055f, 0.065f, 0.075f, 0.50f);
            bg.raycastTarget = false;

            var barGo = new GameObject("AccentBar", typeof(RectTransform), typeof(Image));
            var barRect = barGo.GetComponent<RectTransform>();
            barRect.SetParent(rect, false);
            barRect.anchorMin = new Vector2(leftEdge ? 0f : 1f, 0f);
            barRect.anchorMax = new Vector2(leftEdge ? 0f : 1f, 1f);
            barRect.pivot = new Vector2(leftEdge ? 0f : 1f, 0.5f);
            barRect.anchoredPosition = Vector2.zero;
            barRect.sizeDelta = new Vector2(3f, 0f);
            var bar = barGo.GetComponent<Image>();
            bar.color = Info;
            bar.raycastTarget = false;

            var label = Label(rect, "Label", 16, TextAnchor.MiddleCenter, Info, Vector2.zero, new Vector2(124f, 24f));
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            label.rectTransform.anchoredPosition = new Vector2(0f, 26f);
            AddShadow(label, 1.2f);

            var valueGo = new GameObject("Value", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            var valueRect = valueGo.GetComponent<RectTransform>();
            valueRect.SetParent(rect, false);
            valueRect.anchorMin = valueRect.anchorMax = valueRect.pivot = new Vector2(0.5f, 0.5f);
            valueRect.anchoredPosition = new Vector2(0f, -13f);
            valueRect.sizeDelta = new Vector2(124f, 56f);
            var value = valueGo.GetComponent<Text>();
            value.font = MaintenanceArcIndicator.ReadoutFont != null ? MaintenanceArcIndicator.ReadoutFont : font;
            value.fontSize = 46;
            value.alignment = TextAnchor.MiddleCenter;
            value.color = Info;
            value.supportRichText = false;
            value.raycastTarget = false;
            AddShadow(value, 1.5f);

            box.SetActive(false);
            return (box, bar, label, value);
        }

        private void BuildEventBanner(RectTransform root)
        {
            var go = new GameObject("EventBanner", typeof(RectTransform), typeof(Image));
            eventBannerRect = go.GetComponent<RectTransform>();
            eventBannerRect.SetParent(root, false);
            eventBannerRect.anchorMin = eventBannerRect.anchorMax = new Vector2(0.5f, 0.755f);
            eventBannerRect.pivot = new Vector2(0.5f, 0.5f);
            eventBannerRect.anchoredPosition = Vector2.zero;
            eventBannerRect.sizeDelta = new Vector2(560f, 44f);
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.055f, 0.065f, 0.075f, 0.72f);
            bg.raycastTarget = false;

            var accentGo = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            var accentRect = accentGo.GetComponent<RectTransform>();
            accentRect.SetParent(eventBannerRect, false);
            accentRect.anchorMin = new Vector2(0f, 0f);
            accentRect.anchorMax = new Vector2(0f, 1f);
            accentRect.pivot = new Vector2(0f, 0.5f);
            accentRect.anchoredPosition = Vector2.zero;
            accentRect.sizeDelta = new Vector2(3f, 0f);
            eventBannerAccent = accentGo.GetComponent<Image>();
            eventBannerAccent.color = Warn;
            eventBannerAccent.raycastTarget = false;

            eventBannerText = Label(eventBannerRect, "Message", 22, TextAnchor.MiddleCenter, Warn, Vector2.zero, new Vector2(880f, 40f));
            eventBannerText.fontStyle = FontStyle.Bold;
            eventBannerText.rectTransform.anchorMin = eventBannerText.rectTransform.anchorMax = eventBannerText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            eventBannerText.rectTransform.anchoredPosition = new Vector2(0f, 2f);
            eventBannerText.horizontalOverflow = HorizontalWrapMode.Overflow;
            AddShadow(eventBannerText, 1.2f);
            go.SetActive(false);
        }

        private void BuildCalibrationPanel(RectTransform root)
        {
            calibrationPanel = new GameObject("CalibrationPanel", typeof(RectTransform), typeof(Image));
            var rect = calibrationPanel.GetComponent<RectTransform>();
            rect.SetParent(root, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, RadarCenterY);
            rect.sizeDelta = new Vector2(520f, 118f);
            var bg = calibrationPanel.GetComponent<Image>();
            bg.color = new Color(0.055f, 0.065f, 0.075f, 0.78f);
            bg.raycastTarget = false;

            var accentGo = new GameObject("TopAccent", typeof(RectTransform), typeof(Image));
            var accentRect = accentGo.GetComponent<RectTransform>();
            accentRect.SetParent(rect, false);
            accentRect.anchorMin = new Vector2(0f, 1f);
            accentRect.anchorMax = new Vector2(1f, 1f);
            accentRect.offsetMin = new Vector2(0f, -2f);
            accentRect.offsetMax = Vector2.zero;
            calibAccent = accentGo.GetComponent<Image>();
            calibAccent.color = Info;
            calibAccent.raycastTarget = false;

            calibPrompt = Label(rect, "Prompt", 22, TextAnchor.MiddleLeft, Info, Vector2.zero, new Vector2(360f, 34f));
            calibPrompt.fontStyle = FontStyle.Bold;
            calibPrompt.rectTransform.anchorMin = calibPrompt.rectTransform.anchorMax = new Vector2(0f, 1f);
            calibPrompt.rectTransform.pivot = new Vector2(0f, 1f);
            calibPrompt.rectTransform.anchoredPosition = new Vector2(28f, -24f);

            var pctGo = new GameObject("Percent", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            var pctRect = pctGo.GetComponent<RectTransform>();
            pctRect.SetParent(rect, false);
            pctRect.anchorMin = pctRect.anchorMax = new Vector2(1f, 1f);
            pctRect.pivot = new Vector2(1f, 1f);
            pctRect.anchoredPosition = new Vector2(-28f, -20f);
            pctRect.sizeDelta = new Vector2(110f, 40f);
            calibPercent = pctGo.GetComponent<Text>();
            calibPercent.font = MaintenanceArcIndicator.ReadoutFont != null ? MaintenanceArcIndicator.ReadoutFont : font;
            calibPercent.fontSize = 30;
            calibPercent.alignment = TextAnchor.MiddleRight;
            calibPercent.color = Info;
            calibPercent.raycastTarget = false;

            var trackGo = new GameObject("Track", typeof(RectTransform), typeof(Image));
            var trackRect = trackGo.GetComponent<RectTransform>();
            trackRect.SetParent(rect, false);
            trackRect.anchorMin = trackRect.anchorMax = new Vector2(0.5f, 0f);
            trackRect.pivot = new Vector2(0.5f, 0.5f);
            trackRect.anchoredPosition = new Vector2(0f, 30f);
            trackRect.sizeDelta = new Vector2(464f, 10f);
            var trackImg = trackGo.GetComponent<Image>();
            trackImg.color = new Color(0.12f, 0.19f, 0.22f, 0.9f);
            trackImg.raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            var fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.SetParent(trackRect, false);
            fillRect.anchorMin = new Vector2(0f, 0f);
            fillRect.anchorMax = new Vector2(0f, 1f);
            fillRect.pivot = new Vector2(0f, 0.5f);
            fillRect.anchoredPosition = Vector2.zero;
            fillRect.sizeDelta = new Vector2(0f, 0f);
            calibFill = fillGo.GetComponent<Image>();
            calibFill.color = Info;
            calibFill.raycastTarget = false;

            calibrationPanel.SetActive(false);
        }

        private void BuildInterruption(RectTransform root)
        {
            var go = new GameObject("InputInterrupted", typeof(RectTransform), typeof(Image));
            interruptionBox = go.GetComponent<RectTransform>();
            interruptionBox.SetParent(root, false);
            interruptionBox.anchorMin = interruptionBox.anchorMax = interruptionBox.pivot = new Vector2(0.5f, 0f);
            interruptionBox.anchoredPosition = new Vector2(0f, RadarCenterY);
            interruptionBox.sizeDelta = new Vector2(680f, 92f);
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.055f, 0.065f, 0.075f, 0.78f);
            bg.raycastTarget = false;

            var accentGo = new GameObject("TopAccent", typeof(RectTransform), typeof(Image));
            var accentRect = accentGo.GetComponent<RectTransform>();
            accentRect.SetParent(interruptionBox, false);
            accentRect.anchorMin = new Vector2(0f, 1f);
            accentRect.anchorMax = new Vector2(1f, 1f);
            accentRect.offsetMin = new Vector2(0f, -2f);
            accentRect.offsetMax = Vector2.zero;
            interruptionAccent = accentGo.GetComponent<Image>();
            interruptionAccent.color = Info;
            interruptionAccent.raycastTarget = false;

            interruptionText = Label(interruptionBox, "Message", 25, TextAnchor.MiddleCenter, new Color(0.88f, 0.96f, 1f), Vector2.zero, new Vector2(640f, 80f));
            interruptionText.rectTransform.anchorMin = interruptionText.rectTransform.anchorMax = interruptionText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            interruptionText.rectTransform.anchoredPosition = Vector2.zero;
            AddShadow(interruptionText, 1.5f);
            go.SetActive(false);
        }

        private void BuildStaffPanels(RectTransform root)
        {
            var staffPanel = new GameObject("StaffStatus", typeof(RectTransform), typeof(Image));
            var staffRect = staffPanel.GetComponent<RectTransform>();
            staffRect.SetParent(root, false);
            Anchor(staffRect, new Vector2(1f, 1f), new Vector2(-24f, -24f));
            staffRect.sizeDelta = new Vector2(580f, 148f);
            var bg = staffPanel.GetComponent<Image>();
            bg.color = PanelColor;
            bg.raycastTarget = false;

            statusText = Label(staffRect, "Status", 18, TextAnchor.UpperRight, new Color(0.75f, 0.9f, 0.95f), new Vector2(-16f, -12f), new Vector2(548f, 68f));
            Anchor(statusText.rectTransform, new Vector2(1f, 1f), new Vector2(-16f, -12f));

            connectionText = Label(staffRect, "Connection", 17, TextAnchor.LowerRight, new Color(0.61f, 0.73f, 0.77f), new Vector2(-16f, 12f), new Vector2(548f, 56f));
            Anchor(connectionText.rectTransform, new Vector2(1f, 0f), new Vector2(-16f, 12f));

            helpText = Label(root, "Help", 17, TextAnchor.LowerCenter, new Color(0.61f, 0.73f, 0.77f, 0.85f), Vector2.zero, new Vector2(1320f, 36f));
            Anchor(helpText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 8f));
            helpText.text = Local("H 调试信息 · Tab 切换输入 · 方向键倾斜 · C 校准 · R 重置 · Shift+K 跳步 · F8 跳关 · F10 待机");

            core.StaffOnly(staffPanel);
            core.StaffOnly(helpText.gameObject);
        }

        public void ResetPresentation()
        {
            hint = toast = interruption = null;
            toastUntil = alertFlashUntil = completionUntil = calibrationUntil = 0f;
            calibratingBefore = false;
            completionLeft = completionRight = 0f;
            completionMessage = null;
            if (taskBanner != null) taskBanner.ResetPresentation();
            if (tutorial != null) tutorial.SetDemo(ShaftTiltDemo.DemoMode.Hidden, -1f);
            if (radar != null)
            {
                radar.OrbitHint = false;
                radar.SetRimFeedback(Color.clear, 0f);
            }
        }

        public void SetStep(ShaftLevel.Step step, string objectiveText)
        {
            currentStep = step;
            taskKey = step.ToString();
            objective = objectiveText;
            toast = null;
            toastUntil = 0f;
        }

        public void SetHint(string text) => hint = text;

        public void SetCenter(string text) => interruption = text;

        public void SetTutorial(ShaftTiltDemo.DemoMode mode, float elapsed, float period = 1.8f)
        {
            if (tutorial != null) tutorial.SetDemo(mode, elapsed, period);
        }

        public void SetStatus(string text)
        {
            if (statusText != null) statusText.text = text;
        }

        public void ShowOrbitHint(bool on)
        {
            if (radar != null) radar.OrbitHint = on;
        }

        public void Toast(string text, Color color) => NotifyAlert(text, color, flashArcs: false);

        public void NotifyAlert(string text, Color color, bool flashArcs)
        {
            toast = text;
            toastColor = color;
            toastUntil = Time.unscaledTime + 2.4f;
            if (flashArcs) alertFlashUntil = Time.unscaledTime + 0.35f;
        }

        public void NotifyCaptured(ShaftSocket socket)
        {
            if (socket == null) return;
            var targetLat = level != null ? level.TargetLatitude(socket) : 0f;
            completionLeft = targetLat;
            completionRight = targetLat;
            completionMessage = string.Format(Local("{0} 已接通"), socket.DisplayName);
            completionUntil = Time.unscaledTime + 0.65f;
            toast = null;
            toastUntil = 0f;
            alertFlashUntil = 0f;
        }

        private void LateUpdate()
        {
            var step = level != null ? level.Current : currentStep;
            var paused = level != null && level.Paused;
            var phoneCalibrating = step == ShaftLevel.Step.Waiting && Terminal.IsOnline && (tilt == null || !tilt.PhoneCalibrated);
            if (phoneCalibrating) calibrationUntil = 0f;
            else if (calibratingBefore && tilt != null && tilt.PhoneCalibrated) calibrationUntil = Time.unscaledTime + 0.45f;
            calibratingBefore = phoneCalibrating;

            var bannerCalibrating = step == ShaftLevel.Step.Waiting;
            if (bannerCalibrating)
                taskBanner.CalibrationTitle = Terminal.IsOnline ? Local("GRV-02 / 重力中立校准") : Local("GRV-02 / 等待终端接入");
            taskBanner.Present(bannerCalibrating, taskKey ?? step.ToString(), objective ?? Local("竖井接线"), paused ? 0f : Time.unscaledDeltaTime);

            var calibrationVisible = phoneCalibrating || Time.unscaledTime < calibrationUntil;
            UpdateCalibration(phoneCalibrating, calibrationVisible);

            var holdingCompletion = Time.unscaledTime < completionUntil;
            var showRadar = !calibrationVisible && (step is ShaftLevel.Step.Discover or ShaftLevel.Step.Swing or ShaftLevel.Step.Switch or ShaftLevel.Step.Circle ||
                                                    (step == ShaftLevel.Step.PowerUp && holdingCompletion));
            if (radar != null)
            {
                if (radar.gameObject.activeSelf != showRadar) radar.gameObject.SetActive(showRadar);
                if (radarCaptionObject != null && radarCaptionObject.activeSelf != showRadar)
                    radarCaptionObject.SetActive(showRadar);
                if (showRadar)
                {
                    UpdateSocketLabels();
                    UpdateRadarRimFeedback(holdingCompletion);
                }
            }

            UpdateWings(step, showRadar, holdingCompletion);
            UpdateEventBanner(step, paused, calibrationVisible, holdingCompletion);
            UpdateInterruption(step, paused, calibrationVisible);

            if (core != null && core.StaffVisible && connectionText != null)
            {
                var t = Terminal.Instance;
                connectionText.text = t == null
                    ? Local("终端服务未启动")
                    : string.Format(Local("终端：{0} · IP {1}:{2} · 配对码 {3}"), (Terminal.IsOnline ? Local("在线") : Local("待接入")), t.Host ?? Local("无"), t.Port, t.Code);
            }
        }

        private void UpdateCalibration(bool phoneCalibrating, bool calibrationVisible)
        {
            if (calibrationPanel == null) return;
            if (calibrationPanel.activeSelf != calibrationVisible)
                calibrationPanel.SetActive(calibrationVisible);
            if (!calibrationVisible) return;

            var p = phoneCalibrating && tilt != null ? tilt.CalibrationProgress : 1f;
            var done = p >= 1f;
            var col = done ? Good : Info;
            calibAccent.color = col;
            calibPrompt.color = col;
            calibPrompt.text = done ? Local("重力中立姿态已锁定") : Local("保持手机不动 · 记录重力中立姿态");
            calibPercent.color = col;
            calibPercent.text = $"{Mathf.Clamp(Mathf.RoundToInt(p * 100f), 0, 100):000}%";
            calibFill.color = Color.Lerp(Info, Good, p);
            calibFill.rectTransform.sizeDelta = new Vector2(464f * Mathf.Clamp01(p), 0f);
        }

        private void UpdateRadarRimFeedback(bool holdingCompletion)
        {
            if (Time.unscaledTime < alertFlashUntil)
            {
                var pulse = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Cos(Time.unscaledTime * 6f * Mathf.PI * 2f));
                radar.SetRimFeedback(Bad, pulse);
            }
            else if (holdingCompletion)
            {
                radar.SetRimFeedback(Good, 1f);
            }
            else
            {
                radar.SetRimFeedback(Color.clear, 0f);
            }
        }

        private void UpdateWings(ShaftLevel.Step step, bool showRadar, bool holdingCompletion)
        {
            var showWings = showRadar && (step is ShaftLevel.Step.Discover or ShaftLevel.Step.Swing or ShaftLevel.Step.Circle || holdingCompletion);
            if (leftWing.activeSelf != showWings) leftWing.SetActive(showWings);
            if (rightWing.activeSelf != showWings) rightWing.SetActive(showWings);
            if (!showWings) return;

            if (holdingCompletion)
            {
                SetWing(leftWingBar, leftWingLabel, leftWingValue, Local("当前摆角 / DEG"), completionLeft, Good);
                SetWing(rightWingBar, rightWingLabel, rightWingValue, Local("目标摆角 / DEG"), completionRight, Good);
                return;
            }

            switch (step)
            {
                case ShaftLevel.Step.Discover:
                {
                    var deflection = tilt != null ? tilt.Deflection.magnitude : 0f;
                    var target = level != null ? level.DiscoverDeflection : 15f;
                    var reached = (level != null && level.Discovered) || deflection >= target;
                    SetWing(leftWingBar, leftWingLabel, leftWingValue, Local("重力偏转 / DEG"), deflection, reached ? Good : Info);
                    SetWing(rightWingBar, rightWingLabel, rightWingValue, Local("触发倾角 / DEG"), target, Good);
                    break;
                }
                case ShaftLevel.Step.Swing:
                {
                    var s1 = level != null ? level.Socket1 : null;
                    var angle = pendulum != null ? pendulum.SwingAngle : 0f;
                    var target = level != null && s1 != null ? level.TargetLatitude(s1) : 60f;
                    var band = level != null && s1 != null ? level.TargetLatitudeBand(s1) : 4.3f;
                    var speed = pendulum != null ? pendulum.Velocity.magnitude : 0f;
                    var speedOk = s1 == null || speed <= s1.SpeedLimit;
                    var inBand = Mathf.Abs(angle - target) <= band;
                    var tooFastAtTarget = angle >= target - band && !speedOk;
                    var col = inBand && speedOk ? Good : tooFastAtTarget ? Warn : Info;
                    SetWing(leftWingBar, leftWingLabel, leftWingValue, Local("当前摆角 / DEG"), angle, col);
                    SetWing(rightWingBar, rightWingLabel, rightWingValue, Local("目标摆角 / DEG"), target, Good);
                    break;
                }
                case ShaftLevel.Step.Circle:
                {
                    var s2 = level != null ? level.Socket2 : null;
                    var angle = pendulum != null ? pendulum.SwingAngle : 0f;
                    var target = level != null && s2 != null ? level.TargetLatitude(s2) : 50f;
                    var band = level != null && s2 != null ? level.TargetLatitudeBand(s2) : 6.9f;
                    var wideMargin = level != null ? level.OrbitWideMargin : 9f;
                    var inBand = Mathf.Abs(angle - target) <= band;
                    var tooWide = angle > target + wideMargin;
                    var col = inBand ? Good : tooWide ? Warn : Info;
                    SetWing(leftWingBar, leftWingLabel, leftWingValue, Local("当前摆角 / DEG"), angle, col);
                    SetWing(rightWingBar, rightWingLabel, rightWingValue, Local("目标摆角 / DEG"), target, Good);
                    break;
                }
            }
        }

        private static void SetWing(Image bar, Text label, Text valueText, string title, float num, Color accentColor)
        {
            bar.color = accentColor;
            label.text = title;
            valueText.color = accentColor;
            valueText.text = Mathf.Clamp(Mathf.RoundToInt(num), 0, 999).ToString("000", CultureInfo.InvariantCulture);
        }

        private void UpdateEventBanner(ShaftLevel.Step step, bool paused, bool calibrationVisible, bool holdingCompletion)
        {
            if (eventBannerRect == null) return;
            string message = null;
            var color = Warn;

            if (!calibrationVisible && !paused && step is >= ShaftLevel.Step.Discover and <= ShaftLevel.Step.PowerUp)
            {
                if (holdingCompletion && !string.IsNullOrEmpty(completionMessage))
                {
                    message = completionMessage;
                    color = Good;
                }
                else if (Time.unscaledTime < toastUntil && !string.IsNullOrEmpty(toast))
                {
                    message = toast;
                    color = toastColor;
                }
                else if (!string.IsNullOrEmpty(hint))
                {
                    message = hint;
                    color = Warn;
                }
            }

            var visible = !string.IsNullOrEmpty(message);
            if (eventBannerRect.gameObject.activeSelf != visible)
                eventBannerRect.gameObject.SetActive(visible);
            if (!visible) return;

            eventBannerText.text = message;
            eventBannerText.color = color;
            eventBannerAccent.color = color;
            var width = Mathf.Clamp(eventBannerText.preferredWidth + 44f, 260f, 920f);
            eventBannerRect.sizeDelta = new Vector2(width, 44f);
        }

        private void UpdateInterruption(ShaftLevel.Step step, bool paused, bool calibrationVisible)
        {
            if (interruptionBox == null) return;
            var show = !calibrationVisible && !string.IsNullOrEmpty(interruption);
            if (interruptionBox.gameObject.activeSelf != show)
                interruptionBox.gameObject.SetActive(show);
            if (!show) return;

            if (paused)
            {
                interruptionBox.anchorMin = interruptionBox.anchorMax = new Vector2(0.5f, 0.5f);
                interruptionBox.anchoredPosition = new Vector2(0f, 20f);
                interruptionBox.sizeDelta = new Vector2(680f, 108f);
                interruptionAccent.color = Warn;
            }
            else
            {
                interruptionBox.anchorMin = interruptionBox.anchorMax = new Vector2(0.5f, 0f);
                interruptionBox.anchoredPosition = new Vector2(0f, RadarCenterY);
                interruptionBox.sizeDelta = new Vector2(680f, 92f);
                interruptionAccent.color = Info;
            }
            interruptionText.text = interruption;
        }

        private void UpdateSocketLabels()
        {
            foreach (var (socket, label) in socketLabels)
            {
                var p = radar.ToLocal(socket.CaptureCenter);
                // 插座 1 在顶部 12 点朝前箭头的正下方，标签稍微右下偏移避免压住箭头与插座点
                var offset = Mathf.Abs(p.x) < 18f && p.y > 0f ? new Vector2(14f, -10f) : new Vector2(12f, 2f);
                label.rectTransform.anchoredPosition = p + offset;
                label.color = socket.Current switch
                {
                    ShaftSocket.State.Target => Warn,
                    ShaftSocket.State.Locked => Good,
                    _ => new Color(0.6f, 0.7f, 0.75f),
                };
            }
        }

        private Text Label(RectTransform parent, string name, int size, TextAnchor alignment, Color color, Vector2 position, Vector2 box)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = box;
            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = color;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static void AddShadow(Text text, float distance)
        {
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.055f, 0.065f, 0.075f, 0.92f);
            shadow.effectDistance = new Vector2(distance, -distance);
        }

        private static void Anchor(RectTransform rect, Vector2 anchor, Vector2 position)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
        }
    }
}
