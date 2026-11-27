// 终局关「方舟转向与点火」的大屏居中化 HUD（强化巨物重量与难度反馈）：
//   - 阶段 1：3 根剪力销断裂计数 + 实时扭矩蓄力条
//   - 阶段 2：真真空角速度读数（提示提前反打刹停）+ 实时船体结构应力条（满 100% 触发过载泄压警示）
//   - 阶段 3：液压推杆实际进度 vs 手机指令位置、60% 物理限位锁提示、MAX-Q 抗偏矩绿区与偏出警告

using SignalLost.Core.Arm;
using SignalLost.Prototypes.Level4Eva;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    public sealed class ArkBurnHud : MonoBehaviour
    {
        private static readonly string[] FontNames = { "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "SimHei", "Arial" };
        private static readonly string[] StepLabels = { "01 飞轮蓄速抛离", "02 万吨惯性转向", "03 破锁推满点火" };

        private ArkBurnLevel level;
        private Font font;
        private RectTransform root;

        // 顶部居中主目标
        private RectTransform topBar;
        private Text sectorText, objectiveText;
        private Text[] stepTexts;

        // 阶段 1：准星 + 剪力销/扭矩卡
        private RectTransform reticleRect;
        private Image reticleRing;
        private RectTransform crankCard;
        private Text crankTitleText;
        private Image crankTorqueFill;

        // 阶段 2：真空惯性转向 HUD + 实时结构应力槽
        private RectTransform slewRoot;
        private Image slewBracket;
        private Text slewLockText;
        private Text slewVelText;
        private RectTransform slewArrowPivot;
        private Image slewArrowHead;
        private Image stressFillLeft, stressFillRight;
        private Text stressCaption;

        // 阶段 3：推杆动效 + 液压滞后推力表 + MAX-Q 配平框
        private RectTransform throttleHudRoot;
        private RectTransform guideCard;
        private ArkBurnPhoneGuideGraphic phoneGuide;
        private Text phoneGuideCaption;
        private Text thrustBigText;
        private Text thrustSubText;
        private Image thrustBarFill;
        private RectTransform commandMarker;
        private RectTransform trimBox;
        private Image trimBoxBorder;
        private Text trimLabelText;
        private RectTransform trimDot;

        // 中央反馈
        private RectTransform hintPill, toastPill, centerCard;
        private Text hintText, toastText, centerText;

        // 工作人员面板
        private RectTransform settingsPanel, connectionPanel;
        private Text settingsStatusText, connectionText, helpLine;
        private bool settingsOpen, connectionOpen, helpVisible = true;

        // 全屏与结局层
        private RawImage noiseOverlay;
        private Texture2D noiseTexture;
        private Image flashOverlay;
        private Image blackOverlay;
        private Text endingTitleText;
        private Text endingSubText;

        private void Awake()
        {
            level = GetComponent<ArkBurnLevel>();
            font = Font.CreateDynamicFontFromOSFont(FontNames, 36);

            var canvasGo = new GameObject("ArkBurnHUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            root = (RectTransform)canvasGo.transform;

            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var ev = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                ev.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }

            BuildNoiseLayer();
            BuildTopBar();
            BuildStage1Widgets();
            BuildStage2SlewHud();
            BuildStage3ThrottleHud();
            BuildCenterFeedback();
            BuildControls();
            BuildEndingLayer();
        }

        private void OnDestroy()
        {
            if (noiseTexture != null) Destroy(noiseTexture);
        }

        private void BuildNoiseLayer()
        {
            const int w = 320, h = 180;
            noiseTexture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            var rng = new System.Random(2026);
            var px = new Color32[w * h];
            for (var i = 0; i < px.Length; i++)
            {
                var scan = (i / w) % 3 == 0;
                if (rng.NextDouble() < 0.16)
                {
                    var v = (byte)rng.Next(130, 255);
                    px[i] = new Color32(v, v, v, (byte)rng.Next(80, 210));
                }
                else
                {
                    px[i] = scan ? new Color32(0, 6, 10, 75) : new Color32(0, 0, 0, 0);
                }
            }
            noiseTexture.SetPixels32(px);
            noiseTexture.Apply();
            noiseOverlay = Stretch<RawImage>("SignalNoise");
            noiseOverlay.texture = noiseTexture;
            noiseOverlay.color = new Color(1f, 1f, 1f, 0f);
            noiseOverlay.raycastTarget = false;
        }

        private void BuildTopBar()
        {
            topBar = Panel(root, "TopObjective", new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(1220f, 122f));
            sectorText = Label(topBar, "Sector", "SL-1  /  FINAL BURN  ·  方舟转向与点火", 20, EvaPalette.Info, new Vector2(0f, -12f), new Vector2(1160f, 28f));
            objectiveText = Label(topBar, "Objective", "", 31, EvaPalette.White, new Vector2(0f, -44f), new Vector2(1160f, 44f));

            var strip = Panel(root, "Steps", new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(740f, 38f));
            stepTexts = new Text[StepLabels.Length];
            for (var i = 0; i < StepLabels.Length; i++)
            {
                var x = (i - 1) * 238f;
                stepTexts[i] = Label(strip, "Step" + i, StepLabels[i], 20, EvaPalette.Muted, new Vector2(x, -6f), new Vector2(226f, 28f));
            }
        }

        private void BuildStage1Widgets()
        {
            var rGo = new GameObject("HandReticle", typeof(RectTransform), typeof(Image));
            reticleRect = (RectTransform)rGo.transform;
            reticleRect.SetParent(root, false);
            reticleRect.anchorMin = reticleRect.anchorMax = Vector2.zero;
            reticleRect.sizeDelta = new Vector2(46f, 46f);
            reticleRing = rGo.GetComponent<Image>();
            reticleRing.color = EvaPalette.Info;
            reticleRing.raycastTarget = false;

            crankCard = Panel(root, "CrankCard", new Vector2(0.5f, 0.5f), new Vector2(-340f, -185f), new Vector2(310f, 94f));
            crankTitleText = Label(crankCard, "Text", "剪力销 0 / 3", 25, EvaPalette.Info, new Vector2(0f, -12f), new Vector2(280f, 34f));
            var barBg = Panel(crankCard, "TorqueBg", new Vector2(0.5f, 0f), new Vector2(0f, 16f), new Vector2(266f, 18f));
            barBg.GetComponent<Image>().color = new Color(0.12f, 0.18f, 0.21f, 0.95f);
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            var fRect = (RectTransform)fillGo.transform;
            fRect.SetParent(barBg, false);
            fRect.anchorMin = Vector2.zero;
            fRect.anchorMax = new Vector2(0f, 1f);
            fRect.pivot = new Vector2(0f, 0.5f);
            fRect.offsetMin = fRect.offsetMax = Vector2.zero;
            crankTorqueFill = fillGo.GetComponent<Image>();
            crankTorqueFill.color = EvaPalette.Warn;
            crankTorqueFill.raycastTarget = false;
            crankCard.gameObject.SetActive(false);
        }

        private void BuildStage2SlewHud()
        {
            slewRoot = new GameObject("SlewHUD", typeof(RectTransform)).GetComponent<RectTransform>();
            slewRoot.SetParent(root, false);
            slewRoot.anchorMin = Vector2.zero;
            slewRoot.anchorMax = Vector2.one;
            slewRoot.offsetMin = slewRoot.offsetMax = Vector2.zero;

            var bracketGo = new GameObject("CenterBracket", typeof(RectTransform), typeof(Image));
            var bRect = (RectTransform)bracketGo.transform;
            bRect.SetParent(slewRoot, false);
            bRect.anchorMin = bRect.anchorMax = new Vector2(0.5f, 0.5f);
            bRect.sizeDelta = new Vector2(180f, 180f);
            slewBracket = bracketGo.GetComponent<Image>();
            slewBracket.color = new Color(EvaPalette.Info.r, EvaPalette.Info.g, EvaPalette.Info.b, 0.2f);
            slewBracket.raycastTarget = false;

            slewLockText = Label(slewRoot, "SlewLock", "", 29, EvaPalette.White, new Vector2(0f, -135f), new Vector2(680f, 44f), anchorCenter: true);
            slewVelText = Label(slewRoot, "SlewVel", "", 22, EvaPalette.Info, new Vector2(0f, -176f), new Vector2(680f, 34f), anchorCenter: true);

            slewArrowPivot = new GameObject("EscapeArrowPivot", typeof(RectTransform)).GetComponent<RectTransform>();
            slewArrowPivot.SetParent(slewRoot, false);
            slewArrowPivot.anchorMin = slewArrowPivot.anchorMax = new Vector2(0.5f, 0.5f);
            slewArrowPivot.sizeDelta = Vector2.zero;

            var arrowGo = new GameObject("ArrowHead", typeof(RectTransform), typeof(Image));
            var aRect = (RectTransform)arrowGo.transform;
            aRect.SetParent(slewArrowPivot, false);
            aRect.anchoredPosition = new Vector2(0f, 148f);
            aRect.sizeDelta = new Vector2(24f, 52f);
            slewArrowHead = arrowGo.GetComponent<Image>();
            slewArrowHead.color = EvaPalette.Info;
            slewArrowHead.raycastTarget = false;

            // 中央偏两侧的结构应力槽（可视化蓄满过程，满 100% 泄压弹歪）
            stressFillLeft = MakeStressMeter(slewRoot, "StressLeft", new Vector2(0.5f, 0.5f), new Vector2(-430f, 0f));
            stressFillRight = MakeStressMeter(slewRoot, "StressRight", new Vector2(0.5f, 0.5f), new Vector2(430f, 0f));
            stressCaption = Label(slewRoot, "StressCaption", "船体结构应力 0%", 20, EvaPalette.Warn, new Vector2(0f, 165f), new Vector2(420f, 32f), anchorCenter: true);
            slewRoot.gameObject.SetActive(false);
        }

        private Image MakeStressMeter(Transform parent, string name, Vector2 anchor, Vector2 pos)
        {
            var bg = Panel(parent, name, anchor, pos, new Vector2(20f, 300f));
            bg.pivot = new Vector2(0.5f, 0.5f);
            bg.GetComponent<Image>().color = new Color(0.08f, 0.13f, 0.16f, 0.85f);
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            var fr = (RectTransform)fillGo.transform;
            fr.SetParent(bg, false);
            fr.anchorMin = Vector2.zero;
            fr.anchorMax = new Vector2(1f, 0f);
            fr.pivot = new Vector2(0.5f, 0f);
            fr.offsetMin = fr.offsetMax = Vector2.zero;
            var img = fillGo.GetComponent<Image>();
            img.color = EvaPalette.Warn;
            img.raycastTarget = false;
            return img;
        }

        private void BuildStage3ThrottleHud()
        {
            throttleHudRoot = new GameObject("ThrottleHUD", typeof(RectTransform)).GetComponent<RectTransform>();
            throttleHudRoot.SetParent(root, false);
            throttleHudRoot.anchorMin = Vector2.zero;
            throttleHudRoot.anchorMax = Vector2.one;
            throttleHudRoot.offsetMin = throttleHudRoot.offsetMax = Vector2.zero;

            guideCard = Panel(throttleHudRoot, "PhoneGuideCard", new Vector2(0.5f, 0.5f), new Vector2(375f, -35f), new Vector2(325f, 255f));
            var gGo = new GameObject("PhoneGraphic", typeof(RectTransform), typeof(CanvasRenderer), typeof(ArkBurnPhoneGuideGraphic));
            var gRect = (RectTransform)gGo.transform;
            gRect.SetParent(guideCard, false);
            gRect.anchorMin = gRect.anchorMax = new Vector2(0.5f, 0.5f);
            gRect.anchoredPosition = new Vector2(0f, 24f);
            gRect.sizeDelta = new Vector2(190f, 150f);
            phoneGuide = gGo.GetComponent<ArkBurnPhoneGuideGraphic>();
            phoneGuide.raycastTarget = false;
            phoneGuideCaption = Label(guideCard, "Caption", "立起手机 · 啮合推杆", 23, EvaPalette.Info, new Vector2(0f, -198f), new Vector2(304f, 44f));

            var thrustCard = Panel(throttleHudRoot, "ThrustCard", new Vector2(0.5f, 0.5f), new Vector2(-375f, -35f), new Vector2(310f, 210f));
            Label(thrustCard, "Label", "MAIN DRIVE HYDRAULIC", 18, EvaPalette.Muted, new Vector2(0f, -14f), new Vector2(280f, 26f));
            thrustBigText = Label(thrustCard, "Pct", "0%", 62, EvaPalette.White, new Vector2(0f, -44f), new Vector2(280f, 72f));
            thrustSubText = Label(thrustCard, "Sub", "指令目标 0%", 20, EvaPalette.Info, new Vector2(0f, -122f), new Vector2(280f, 28f));

            var barBg = Panel(thrustCard, "BarBg", new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(262f, 22f));
            barBg.GetComponent<Image>().color = new Color(0.12f, 0.18f, 0.21f, 0.95f);
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            var fRect = (RectTransform)fillGo.transform;
            fRect.SetParent(barBg, false);
            fRect.anchorMin = Vector2.zero;
            fRect.anchorMax = new Vector2(0f, 1f);
            fRect.pivot = new Vector2(0f, 0.5f);
            fRect.offsetMin = fRect.offsetMax = Vector2.zero;
            thrustBarFill = fillGo.GetComponent<Image>();
            thrustBarFill.color = EvaPalette.Info;
            thrustBarFill.raycastTarget = false;

            // 60% 限位刻度线
            var stopMark = new GameObject("RedlineMark", typeof(RectTransform), typeof(Image));
            var sRect = (RectTransform)stopMark.transform;
            sRect.SetParent(barBg, false);
            sRect.anchorMin = new Vector2(0.6f, 0f);
            sRect.anchorMax = new Vector2(0.6f, 1f);
            sRect.sizeDelta = new Vector2(4f, 8f);
            stopMark.GetComponent<Image>().color = EvaPalette.Bad;
            stopMark.GetComponent<Image>().raycastTarget = false;

            // 青色手机指令游标（实时显示玩家手机目标 vs 沉重铁杆追赶的滞后差！）
            var cmdGo = new GameObject("CommandMarker", typeof(RectTransform), typeof(Image));
            commandMarker = (RectTransform)cmdGo.transform;
            commandMarker.SetParent(barBg, false);
            commandMarker.anchorMin = new Vector2(0f, 0.5f);
            commandMarker.anchorMax = new Vector2(0f, 0.5f);
            commandMarker.sizeDelta = new Vector2(8f, 34f);
            cmdGo.GetComponent<Image>().color = EvaPalette.Info;
            cmdGo.GetComponent<Image>().raycastTarget = false;

            // 60%→100% MAX-Q 抗偏矩配平框
            trimBox = Panel(throttleHudRoot, "TrimBox", new Vector2(0.5f, 0.5f), new Vector2(0f, 165f), new Vector2(440f, 62f));
            trimBoxBorder = trimBox.GetComponent<Image>();
            trimBoxBorder.color = new Color(0.08f, 0.30f, 0.20f, 0.78f);
            trimLabelText = Label(trimBox, "TrimLabel", "MAX-Q 抗偏矩配平（偏出将掉推力！）", 19, EvaPalette.White, new Vector2(0f, 38f), new Vector2(420f, 28f));
            var dotGo = new GameObject("TrimDot", typeof(RectTransform), typeof(Image));
            trimDot = (RectTransform)dotGo.transform;
            trimDot.SetParent(trimBox, false);
            trimDot.anchorMin = trimDot.anchorMax = new Vector2(0.5f, 0.5f);
            trimDot.sizeDelta = new Vector2(30f, 30f);
            dotGo.GetComponent<Image>().color = EvaPalette.Good;
            dotGo.GetComponent<Image>().raycastTarget = false;
            trimBox.gameObject.SetActive(false);

            throttleHudRoot.gameObject.SetActive(false);
        }

        private void BuildCenterFeedback()
        {
            centerCard = Panel(root, "CenterCard", new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(780f, 180f));
            centerText = Label(centerCard, "Msg", "", 30, EvaPalette.White, new Vector2(0f, -20f), new Vector2(730f, 140f));
            centerText.alignment = TextAnchor.MiddleCenter;
            centerCard.gameObject.SetActive(false);

            toastPill = Panel(root, "ToastPill", new Vector2(0.5f, 0f), new Vector2(0f, 178f), new Vector2(1020f, 58f));
            toastText = Label(toastPill, "Toast", "", 27, EvaPalette.Info, new Vector2(0f, -12f), new Vector2(980f, 38f));
            toastPill.gameObject.SetActive(false);

            hintPill = Panel(root, "HintPill", new Vector2(0.5f, 0f), new Vector2(0f, 108f), new Vector2(1060f, 58f));
            hintText = Label(hintPill, "Hint", "", 26, EvaPalette.Warn, new Vector2(0f, -12f), new Vector2(1020f, 38f));
            hintPill.gameObject.SetActive(false);

            helpLine = Label(root, "Help", "R 重置 · C 校准手机 · Shift+C 校准手势 · Shift+K 跳步 · Tab 切手势/键鼠/触屏 · W/S 推杆 A/D 配平 · H 隐藏", 17, EvaPalette.Muted, new Vector2(0f, -504f), new Vector2(1500f, 32f), anchorCenter: true);
        }

        private void BuildControls()
        {
            var bar = Panel(root, "Controls", new Vector2(1f, 0f), new Vector2(-20f, 18f), new Vector2(280f, 54f));
            bar.pivot = new Vector2(1f, 0f);
            Button(bar, "InputBtn", "输入设置", new Vector2(-146f, 0f), new Vector2(126f, 38f), () => { settingsOpen = !settingsOpen; connectionOpen = false; SyncPopups(); });
            Button(bar, "ConnBtn", "连接终端", new Vector2(-10f, 0f), new Vector2(126f, 38f), () => { connectionOpen = !connectionOpen; settingsOpen = false; SyncPopups(); });

            settingsPanel = Panel(root, "SettingsPanel", new Vector2(1f, 0f), new Vector2(-20f, 80f), new Vector2(340f, 300f));
            settingsPanel.pivot = new Vector2(1f, 0f);
            settingsStatusText = Label(settingsPanel, "Status", "", 19, EvaPalette.Info, new Vector2(0f, -14f), new Vector2(310f, 54f));
            Button(settingsPanel, "HandSrc", "手势机械臂", new Vector2(-18f, -76f), new Vector2(304f, 38f), () => level.SelectArmSource(ArmInputRouter.InputSource.Hand));
            Button(settingsPanel, "MouseSrc", "键鼠（调试）", new Vector2(-18f, -122f), new Vector2(304f, 38f), () => level.SelectArmSource(ArmInputRouter.InputSource.KeyboardMouse));
            Button(settingsPanel, "CalHand", "重新校准手势", new Vector2(-18f, -168f), new Vector2(304f, 38f), level.RecalibrateArm);
            Button(settingsPanel, "CalPhone", "重新校准手机倾斜", new Vector2(-18f, -214f), new Vector2(304f, 38f), level.RecalibratePhone);
            Button(settingsPanel, "ConsoleBtn", "打开手势控制台", new Vector2(-18f, -258f), new Vector2(304f, 34f), () => HandTransport.Instance?.OpenConsole(false));

            connectionPanel = Panel(root, "ConnectionPanel", new Vector2(1f, 0f), new Vector2(-20f, 80f), new Vector2(380f, 200f));
            connectionPanel.pivot = new Vector2(1f, 0f);
            connectionText = Label(connectionPanel, "ConnText", "", 20, EvaPalette.White, new Vector2(0f, -16f), new Vector2(348f, 168f));
            connectionText.alignment = TextAnchor.UpperLeft;
            SyncPopups();
        }

        private void BuildEndingLayer()
        {
            flashOverlay = Stretch<Image>("IgnitionFlash");
            flashOverlay.color = new Color(1f, 0.98f, 0.94f, 0f);
            flashOverlay.raycastTarget = false;

            blackOverlay = Stretch<Image>("EndingBlack");
            blackOverlay.color = new Color(0f, 0f, 0f, 0f);
            blackOverlay.raycastTarget = false;

            endingTitleText = Label(root, "EndingTitle", "", 92, EvaPalette.White, new Vector2(0f, 22f), new Vector2(1400f, 140f), anchorCenter: true);
            endingTitleText.fontStyle = FontStyle.Bold;
            endingTitleText.gameObject.SetActive(false);

            endingSubText = Label(root, "EndingSub", "", 24, EvaPalette.Muted, new Vector2(0f, -92f), new Vector2(900f, 44f), anchorCenter: true);
            endingSubText.gameObject.SetActive(false);
        }

        public void ToggleHelp()
        {
            helpVisible = !helpVisible;
            if (helpLine != null) helpLine.gameObject.SetActive(helpVisible);
        }

        public void SetGameplayVisible(bool visible)
        {
            if (topBar != null) topBar.gameObject.SetActive(visible);
            if (stepTexts != null && stepTexts.Length > 0) stepTexts[0].transform.parent.gameObject.SetActive(visible);
            if (!visible)
            {
                if (reticleRect != null) reticleRect.gameObject.SetActive(false);
                if (crankCard != null) crankCard.gameObject.SetActive(false);
                if (slewRoot != null) slewRoot.gameObject.SetActive(false);
                if (throttleHudRoot != null) throttleHudRoot.gameObject.SetActive(false);
                if (hintPill != null) hintPill.gameObject.SetActive(false);
                if (toastPill != null) toastPill.gameObject.SetActive(false);
                if (centerCard != null) centerCard.gameObject.SetActive(false);
            }
        }

        public void SetHeader(string objective, int activeStepIndex)
        {
            if (objectiveText != null) objectiveText.text = objective;
            for (var i = 0; i < stepTexts.Length; i++)
            {
                stepTexts[i].color = i < activeStepIndex ? EvaPalette.Good
                    : (i == activeStepIndex ? EvaPalette.Info : EvaPalette.Muted);
            }
        }

        public void SetCenterMessage(string message)
        {
            var show = !string.IsNullOrEmpty(message);
            centerCard.gameObject.SetActive(show);
            if (show) centerText.text = message;
        }

        public void SetHint(string message)
        {
            var show = !string.IsNullOrEmpty(message);
            hintPill.gameObject.SetActive(show);
            if (show) hintText.text = message;
        }

        public void SetToast(string message, Color color)
        {
            var show = !string.IsNullOrEmpty(message);
            toastPill.gameObject.SetActive(show);
            if (show)
            {
                toastText.text = message;
                toastText.color = color;
            }
        }

        public void SetReticle(bool visible, Vector2 viewportPos, bool hovering, bool grabbing)
        {
            reticleRect.gameObject.SetActive(visible);
            if (!visible) return;
            reticleRect.anchoredPosition = new Vector2(viewportPos.x * 1920f, viewportPos.y * 1080f);
            reticleRing.color = grabbing ? EvaPalette.Grip : (hovering ? EvaPalette.Good : EvaPalette.Info);
            var size = grabbing ? 30f : (hovering ? 54f : 42f);
            reticleRect.sizeDelta = new Vector2(size, size);
        }

        public void SetFlywheelHud(bool visible, float heavySpeed01, float smallInput01)
        {
            crankCard.gameObject.SetActive(visible);
            if (!visible) return;
            var pct = Mathf.RoundToInt(Mathf.Clamp01(heavySpeed01) * 100f);
            crankTitleText.text = heavySpeed01 >= 0.78f
                ? $"重型飞轮转速 {pct}% · 即将达到临界脱离！"
                : (smallInput01 > 0.35f ? $"重型飞轮转速 {pct}% · 加速中" : $"重型飞轮转速 {pct}% · 加快摇动小手轮");
            crankTitleText.color = heavySpeed01 >= 0.78f ? EvaPalette.Good : (smallInput01 > 0.35f ? EvaPalette.Info : EvaPalette.Warn);
            crankTorqueFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(heavySpeed01), 1f);
            crankTorqueFill.color = heavySpeed01 >= 0.78f ? EvaPalette.Good : EvaPalette.Info;
        }

        public void SetSlewHud(bool visible, Vector2 dirToEscape, float angleErrorDeg, float angularSpeed, float lockProgress01, float stressLoad01, bool blowoutCooldown)
        {
            slewRoot.gameObject.SetActive(visible);
            if (!visible) return;

            var aligned = lockProgress01 > 0.01f;
            slewBracket.color = blowoutCooldown
                ? new Color(EvaPalette.Bad.r, EvaPalette.Bad.g, EvaPalette.Bad.b, 0.35f)
                : (aligned
                    ? new Color(EvaPalette.Good.r, EvaPalette.Good.g, EvaPalette.Good.b, 0.38f)
                    : new Color(EvaPalette.Info.r, EvaPalette.Info.g, EvaPalette.Info.b, 0.18f));

            var showArrow = angleErrorDeg > 8f && dirToEscape.sqrMagnitude > 1e-4f;
            slewArrowPivot.gameObject.SetActive(showArrow);
            if (showArrow)
            {
                var ang = Mathf.Atan2(dirToEscape.y, dirToEscape.x) * Mathf.Rad2Deg - 90f;
                slewArrowPivot.localRotation = Quaternion.Euler(0f, 0f, ang);
                slewArrowHead.color = stressLoad01 > 0.5f ? EvaPalette.Bad : EvaPalette.Info;
            }

            if (blowoutCooldown)
            {
                slewLockText.text = "⚠ 结构应力过载泄压！推进器冷却离线 · 保持惯性滑行";
                slewLockText.color = EvaPalette.Bad;
            }
            else if (aligned)
            {
                slewLockText.text = $"航向惯性刹停锁相  {Mathf.RoundToInt(lockProgress01 * 100f)}%";
                slewLockText.color = EvaPalette.Good;
            }
            else
            {
                slewLockText.text = $"距深空逃逸窗口  {angleErrorDeg:F0}°";
                slewLockText.color = EvaPalette.White;
            }

            slewVelText.text = angularSpeed > 5.5f
                ? $"当前角速度 {angularSpeed:F1}°/s · 接近目标请提前反打刹停"
                : $"当前角速度 {angularSpeed:F1}°/s（平稳）";
            slewVelText.color = angularSpeed > 15f ? EvaPalette.Warn : EvaPalette.Info;

            var s01 = Mathf.Clamp01(stressLoad01);
            stressFillLeft.rectTransform.anchorMax = new Vector2(1f, s01);
            stressFillRight.rectTransform.anchorMax = new Vector2(1f, s01);
            var sCol = s01 > 0.72f ? EvaPalette.Bad : (s01 > 0.35f ? EvaPalette.Warn : EvaPalette.Info);
            stressFillLeft.color = stressFillRight.color = sCol;
            stressCaption.gameObject.SetActive(s01 > 0.08f || blowoutCooldown);
            stressCaption.text = blowoutCooldown ? "⚠ 应急泄压中" : $"船体结构应力  {Mathf.RoundToInt(s01 * 100f)}%";
            stressCaption.color = sCol;
        }

        public void SetThrottleHud(bool visible, bool showGuideCard, bool engaged, bool waitingPin, float actualThrust01, float command01, float phonePitchDeg, bool emphasizeStandUp, bool showTrim, float trimOffsetNorm, float trimLimitNorm)
        {
            throttleHudRoot.gameObject.SetActive(visible);
            if (!visible) return;

            guideCard.gameObject.SetActive(showGuideCard);
            if (showGuideCard)
            {
                phoneGuide.mode = engaged ? ArkBurnPhoneGuideGraphic.Mode.PushForward : ArkBurnPhoneGuideGraphic.Mode.StandUpright;
                phoneGuide.emphasis = emphasizeStandUp ? 1.25f : 1f;
                phoneGuide.SetVerticesDirty();

                if (waitingPin)
                {
                    phoneGuideCaption.text = "推杆已锁在 60% · 右手拔出红色限位销！";
                    phoneGuideCaption.color = EvaPalette.Bad;
                }
                else
                {
                    phoneGuideCaption.text = engaged ? "向前压平手机 · 推满液压油门" : $"立起手机 · 啮合推杆（{phonePitchDeg:F0}°）";
                    phoneGuideCaption.color = engaged ? (actualThrust01 >= 0.6f ? EvaPalette.Bad : EvaPalette.Warn) : EvaPalette.Info;
                }
            }

            var pct = Mathf.RoundToInt(Mathf.Clamp01(actualThrust01) * 100f);
            var cmdPct = Mathf.RoundToInt(Mathf.Clamp01(command01) * 100f);
            thrustBigText.text = $"{pct}%";
            thrustBigText.color = actualThrust01 >= 0.6f ? EvaPalette.Bad : (engaged ? EvaPalette.White : EvaPalette.Muted);
            thrustSubText.text = waitingPin
                ? "⚠ 已撞 60% 机械限位锁"
                : (engaged ? $"手机指令 {cmdPct}%  ·  液压追随中" : "等待竖起啮合");
            thrustSubText.color = waitingPin ? EvaPalette.Bad : EvaPalette.Info;

            thrustBarFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(actualThrust01), 1f);
            thrustBarFill.color = actualThrust01 >= 0.6f ? EvaPalette.Bad : (engaged ? EvaPalette.Warn : EvaPalette.Info);

            commandMarker.gameObject.SetActive(engaged);
            if (engaged)
            {
                var cx = Mathf.Clamp01(command01);
                commandMarker.anchorMin = commandMarker.anchorMax = new Vector2(cx, 0.5f);
            }

            trimBox.gameObject.SetActive(showTrim);
            if (showTrim)
            {
                var inside = Mathf.Abs(trimOffsetNorm) <= trimLimitNorm;
                trimBoxBorder.color = inside
                    ? new Color(0.08f, 0.36f, 0.22f, 0.85f)
                    : new Color(0.55f, 0.12f, 0.10f, 0.9f);
                trimLabelText.text = inside ? "MAX-Q 配平稳定 · 推力爬升中！" : "⚠ 航向偏歪 · 推力回落！反向倾斜掰回绿区";
                trimLabelText.color = inside ? EvaPalette.Good : EvaPalette.Bad;
                var clamped = Mathf.Clamp(trimOffsetNorm / Mathf.Max(0.2f, trimLimitNorm), -1.35f, 1.35f);
                trimDot.anchoredPosition = new Vector2(clamped * 165f, 0f);
                trimDot.GetComponent<Image>().color = inside ? EvaPalette.Good : EvaPalette.Bad;
            }
        }

        public void SetScreenFx(float noiseAlpha, float flashAlpha, float blackAlpha)
        {
            if (noiseOverlay != null)
            {
                noiseOverlay.color = new Color(1f, 1f, 1f, Mathf.Clamp01(noiseAlpha));
                noiseOverlay.uvRect = new Rect(Random.value, Random.value, 1f, 1f);
            }
            if (flashOverlay != null)
                flashOverlay.color = new Color(1f, 0.98f, 0.94f, Mathf.Clamp01(flashAlpha));
            if (blackOverlay != null)
                blackOverlay.color = new Color(0f, 0f, 0f, Mathf.Clamp01(blackAlpha));
        }

        public void SetEndingTitle(bool visible, string mainTitle, string subtitle, Color titleColor)
        {
            endingTitleText.gameObject.SetActive(visible);
            endingSubText.gameObject.SetActive(visible && !string.IsNullOrEmpty(subtitle));
            if (!visible) return;
            endingTitleText.text = mainTitle;
            endingTitleText.color = titleColor;
            endingSubText.text = subtitle ?? "";
        }

        public void UpdateStatusPanels(ArmInputRouter arm, ArkBurnPhoneInput phone)
        {
            if (settingsOpen && settingsStatusText != null)
            {
                var src = arm != null ? arm.Source.ToString() : "-";
                var pState = phone != null && phone.UsingKeyboard ? "键盘调试模式" : Terminal.IsOnline ? "手机已连接" : "等待手机接入";
                settingsStatusText.text = $"机械臂：{src}\n终端：{pState}";
            }
            if (connectionOpen && connectionText != null)
            {
                var t = Terminal.Instance;
                connectionText.text = t == null
                    ? "未找到 Terminal 组件"
                    : $"状态：{(Terminal.IsOnline ? "在线" : "等待扫码")}\n地址：{t.Host ?? "无"}:{t.Port}\n配对码：{t.Code}\n按 F1 打开二维码叠加层";
            }
        }

        private void SyncPopups()
        {
            if (settingsPanel != null) settingsPanel.gameObject.SetActive(settingsOpen);
            if (connectionPanel != null) connectionPanel.gameObject.SetActive(connectionOpen);
        }

        private RectTransform Panel(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor;
            r.pivot = anchor;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = EvaPalette.Panel;
            img.raycastTarget = false;
            return r;
        }

        private Text Label(Transform parent, string name, string text, int size, Color color, Vector2 pos, Vector2 boxSize, bool anchorCenter = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchorCenter ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, 1f);
            r.pivot = anchorCenter ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, 1f);
            r.anchoredPosition = pos;
            r.sizeDelta = boxSize;
            var t = go.GetComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.text = text;
            t.alignment = TextAnchor.UpperCenter;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        private void Button(Transform parent, string name, string caption, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = new Vector2(1f, 1f);
            r.pivot = new Vector2(1f, 1f);
            r.anchoredPosition = pos + new Vector2(0f, -8f);
            r.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = new Color(0.11f, 0.22f, 0.26f, 0.95f);
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);
            var lbl = Label(r, "Label", caption, 19, EvaPalette.White, Vector2.zero, size, anchorCenter: true);
            lbl.alignment = TextAnchor.MiddleCenter;
        }

        private T Stretch<T>(string name) where T : Graphic
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(T));
            var r = (RectTransform)go.transform;
            r.SetParent(root, false);
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            return go.GetComponent<T>();
        }
    }

    public sealed class ArkBurnPhoneGuideGraphic : MaskableGraphic
    {
        public enum Mode { StandUpright, PushForward }
        public Mode mode = Mode.StandUpright;
        public float emphasis = 1f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var t = Mathf.Repeat(Time.unscaledTime * 0.9f, 1f);
            var smooth = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.72f));
            var scale = emphasis;

            var deg = mode == Mode.StandUpright
                ? Mathf.Lerp(15f, 75f, smooth)
                : Mathf.Lerp(72f, 8f, smooth);

            var pivot = new Vector2(-18f, -34f);
            var len = 76f * scale;
            var thick = 14f * scale;
            var rad = deg * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            var perp = new Vector2(-dir.y, dir.x);

            AddQuad(vh, new Vector2(-72f, -44f), new Vector2(72f, -44f), 3f, new Color(0.5f, 0.65f, 0.7f, 0.55f));

            var targetDeg = mode == Mode.StandUpright ? 75f : 8f;
            var tRad = targetDeg * Mathf.Deg2Rad;
            var tDir = new Vector2(Mathf.Cos(tRad), Mathf.Sin(tRad));
            var ghostCol = mode == Mode.StandUpright
                ? new Color(EvaPalette.Info.r, EvaPalette.Info.g, EvaPalette.Info.b, 0.25f)
                : new Color(EvaPalette.Warn.r, EvaPalette.Warn.g, EvaPalette.Warn.b, 0.28f);
            AddQuad(vh, pivot, pivot + tDir * len, thick, ghostCol);

            var bodyCol = mode == Mode.StandUpright ? EvaPalette.Info : EvaPalette.Warn;
            AddQuad(vh, pivot, pivot + dir * len, thick, bodyCol);
            AddQuad(vh, pivot + perp * (thick * 0.5f), pivot + dir * len + perp * (thick * 0.5f), 3.5f, EvaPalette.White);

            var arcR = len + 18f;
            var a0 = (mode == Mode.StandUpright ? 20f : 68f) * Mathf.Deg2Rad;
            var a1 = (mode == Mode.StandUpright ? 72f : 12f) * Mathf.Deg2Rad;
            const int steps = 8;
            for (var i = 0; i < steps; i++)
            {
                var p0 = pivot + new Vector2(Mathf.Cos(Mathf.Lerp(a0, a1, (float)i / steps)), Mathf.Sin(Mathf.Lerp(a0, a1, (float)i / steps))) * arcR;
                var p1 = pivot + new Vector2(Mathf.Cos(Mathf.Lerp(a0, a1, (float)(i + 1) / steps)), Mathf.Sin(Mathf.Lerp(a0, a1, (float)(i + 1) / steps))) * arcR;
                AddQuad(vh, p0, p1, 3.5f, new Color(bodyCol.r, bodyCol.g, bodyCol.b, 0.85f));
            }
        }

        private static void AddQuad(VertexHelper vh, Vector2 a, Vector2 b, float width, Color col)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-5f) return;
            var n = new Vector2(-d.y, d.x).normalized * (width * 0.5f);
            var idx = vh.currentVertCount;
            vh.AddVert(a - n, col, Vector2.zero);
            vh.AddVert(a + n, col, Vector2.zero);
            vh.AddVert(b + n, col, Vector2.zero);
            vh.AddVert(b - n, col, Vector2.zero);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }
    }
}
