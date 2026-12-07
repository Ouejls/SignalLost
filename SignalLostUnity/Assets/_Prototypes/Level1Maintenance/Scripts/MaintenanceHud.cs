using static SignalLost.Core.UI.ExhibitLanguage;
using SignalLost.Core.Arm;
using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using SignalLost.Core.UI;

namespace SignalLost.Prototypes.Level1Maintenance
{
    // Uses the existing shaft HUD's CJK font stack, 1920x1080 anchors and status colors.
    public sealed class MaintenanceHud : MonoBehaviour
    {
        public static readonly Color Cyan = ShaftHud.Info;
        public static readonly Color Good = ShaftHud.Good;
        public static readonly Color Orange = ShaftHud.Warn;
        public static readonly Color Bad = ShaftHud.Bad;
        public static readonly Color Muted = new(0.61f, 0.73f, 0.77f);
        public static readonly Color Hover = new(0.16f, 0.62f, 0.7f);
        public static readonly Color Grip = new(0.95f, 0.55f, 0.18f);
        private static readonly Color White = new(0.94f, 0.94f, 0.91f);
        private static readonly Color PanelColor = new(0.02f, 0.08f, 0.10f, 0.88f);
        private MaintenanceLevel level;
        private CoreHud core;
        private Font font;
        private RectTransform root, settings, connection, centerCard, pointer;
        private UnityEngine.UI.Text source, phone, center, help, twistLabel;
        private UnityEngine.UI.Image flash;
        private MaintenanceTaskBanner taskBanner;
        private MaintenanceArcIndicator indicator;
        private UnityEngine.UI.Text leftReadoutLabel, rightReadoutLabel, readoutTarget;
        private CanvasGroup readoutLabels;
        private MaintenancePart indicatedBolt;
        private float boltCompleteUntil;
        private bool calibrationPending;
        private float calibrationCompleteUntil;
        private bool settingsOpen, connectionOpen;
        private RectTransform actionGuide, socketArrow;
        private UnityEngine.UI.Text actionCaption, socketCaption;
        private MaintenanceActionGraphic actionGraphic, socketGraphic;

        private void Awake()
        {
            level = GetComponent<MaintenanceLevel>();
            font = CoreHud.Typeface;
            root = (RectTransform)CoreHud.CreateCanvas(transform, "MaintenanceHUD", level.viewCamera, 15, true).transform;
            core = CoreHud.Build(root);
            root.Find("Feedback").gameObject.SetActive(false);
            taskBanner = core.Header.gameObject.AddComponent<MaintenanceTaskBanner>();
            taskBanner.Initialize();
            var status = Panel(root, "Connections", new Vector2(1, 1), new Vector2(-24, -24), new Vector2(300, 108));
            source = Text(status, "Input", "", 20, Cyan, new Vector2(16, -12), new Vector2(268, 32));
            phone = Text(status, "Phone", "", 19, Muted, new Vector2(16, -48), new Vector2(268, 30));

            core.StaffOnly(status.gameObject);

            centerCard = Panel(root, "Center", new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(660, 180));
            center = Text(centerCard, "Message", "", 31, White, new Vector2(24, -24), new Vector2(612, 130), TextAnchor.MiddleCenter);
            BuildIndicator();
            help = Text(root, "Help", "", 18, Muted, Vector2.zero, new Vector2(1060, 48), TextAnchor.LowerCenter);
            Anchor(help.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 24));

            core.StaffOnly(help.gameObject);
            var controls = Panel(root, "Controls", new Vector2(1, 0), new Vector2(-24, 24), new Vector2(300, 60));
            core.StaffOnly(controls.gameObject);
            Button(controls, "InputSettings", Local("输入设置"), new Vector2(10, -10), new Vector2(136, 40), () => { settingsOpen = !settingsOpen; connectionOpen = false; });
            Button(controls, "Connect", Local("连接终端"), new Vector2(154, -10), new Vector2(136, 40), () => { connectionOpen = !connectionOpen; settingsOpen = false; });
            settings = Panel(root, "Settings", new Vector2(1, 0), new Vector2(-24, 94), new Vector2(370, 342));
            Text(settings, "Heading", Local("控制方式"), 23, Cyan, new Vector2(18, -14), new Vector2(334, 36));
            Button(settings, "Hand", Local("手势机械臂"), new Vector2(18, -60), new Vector2(334, 40), () => Choose(ArmInputRouter.InputSource.Hand));
            Button(settings, "Phone", Local("手机触摸（降级）"), new Vector2(18, -108), new Vector2(334, 40), () => Choose(ArmInputRouter.InputSource.PhoneTouch));
            Button(settings, "Mouse", Local("键鼠（开发调试）"), new Vector2(18, -156), new Vector2(334, 40), () => Choose(ArmInputRouter.InputSource.KeyboardMouse));
            Button(settings, "Calibrate", Local("重新校准"), new Vector2(18, -204), new Vector2(160, 40), level.Recalibrate);
            Button(settings, "Console", Local("手势控制台"), new Vector2(192, -204), new Vector2(160, 40), () => HandTransport.Instance?.OpenConsole(false));
            var twistButton = Button(settings, "Twist", "", new Vector2(18, -252), new Vector2(334, 40), () => level.Input.TwistEnabled = !level.Input.TwistEnabled);
            twistLabel = twistButton.GetComponentInChildren<UnityEngine.UI.Text>();
            Text(settings, "Hint", Local("切换方式需要手动选择"), 16, Muted, new Vector2(18, -306), new Vector2(334, 24));
            connection = Panel(root, "ConnectionInstructions", new Vector2(1, 0), new Vector2(-24, 94), new Vector2(390, 238));
            actionGuide = Panel(root, "ActionGuide", new Vector2(1, 0), new Vector2(-24, 190), new Vector2(300, 210));
            Text(actionGuide, "GuideTitle", Local("动作示意"), 19, Cyan, new Vector2(16, -12), new Vector2(268, 30), TextAnchor.UpperCenter);
            actionGraphic = GuideGraphic(actionGuide, "GestureDiagram", new Vector2(0.5f, 0.5f), new Vector2(0, 8), new Vector2(120, 120));
            actionCaption = Text(actionGuide, "GuideCaption", "", 20, Orange, new Vector2(16, -162), new Vector2(268, 40), TextAnchor.MiddleCenter);
            var socketNode = new GameObject("SocketRotationGuide", typeof(RectTransform));
            socketArrow = socketNode.GetComponent<RectTransform>();
            socketArrow.SetParent(root, false);
            Anchor(socketArrow, new Vector2(0.5f, 0.5f), Vector2.zero);
            socketArrow.sizeDelta = new Vector2(220, 220);
            socketGraphic = GuideGraphic(socketArrow, "SocketRotationArrow", new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(174, 174));
            socketGraphic.showJaws = false;
            socketGraphic.thickness = 6.5f;
            socketGraphic.spinMotion = true;
            var socketBadge = Panel(socketArrow, "SocketCaptionBg", new Vector2(0.5f, 0), new Vector2(0, -16), new Vector2(226, 40));
            socketBadge.GetComponent<UnityEngine.UI.Image>().color = new Color(0.02f, 0.08f, 0.10f, 0.92f);
            socketCaption = Text(socketBadge, "SocketCaption", "", 21, Cyan, new Vector2(8, -5), new Vector2(210, 30), TextAnchor.MiddleCenter);
            actionGuide.gameObject.SetActive(false);
            socketArrow.gameObject.SetActive(false);

            var pointerObject = new GameObject("Reticle", typeof(RectTransform), typeof(CanvasRenderer), typeof(MaintenanceReticle));
            pointer = pointerObject.GetComponent<RectTransform>();
            pointer.SetParent(root, false);
            pointer.anchorMin = pointer.anchorMax = Vector2.zero;
            pointer.sizeDelta = new Vector2(34, 34);
            pointerObject.GetComponent<MaintenanceReticle>().raycastTarget = false;
            flash = Panel(root, "FaultFlash", Vector2.zero, Vector2.zero, Vector2.zero).GetComponent<UnityEngine.UI.Image>();
            flash.rectTransform.anchorMax = Vector2.one;
            flash.rectTransform.offsetMin = flash.rectTransform.offsetMax = Vector2.zero;
            flash.color = new Color(1, 0.42f, 0.36f, 0);
            flash.raycastTarget = false;
            settings.gameObject.SetActive(false);
            connection.gameObject.SetActive(false);
        }
        private void Choose(ArmInputRouter.InputSource source)
        {
            level.Input.SelectSource(source);
            settingsOpen = false;
        }
        private void Update()
        {
            if (level.Input == null) return;
            var handCalibration = !level.Input.Ready && level.Input.Source == ArmInputRouter.InputSource.Hand;
            taskBanner.Present(handCalibration, level.Current.ToString(), level.Objective(), level.Paused ? 0 : Time.unscaledDeltaTime);
            var inputName = level.Input.Source switch { ArmInputRouter.InputSource.Hand => Local("手势"), ArmInputRouter.InputSource.PhoneTouch => Local("手机触摸"), _ => Local("键鼠调试") };
            source.text = inputName + " · " + (!level.Input.Ready ? Local("待校准") : level.Input.WeakSignal ? Local("信号弱") : Local("已就绪"));
            source.color = level.Input.WeakSignal ? Orange : Cyan;
            phone.text = Terminal.IsOnline ? Local("手机终端 · 已接入") : Local("手机终端 · 待接入");
            phone.color = Terminal.IsOnline ? Good : Muted;
            centerCard.gameObject.SetActive(level.Current != MaintenanceLevel.Stage.Complete &&
                (level.Paused || (!level.Input.Ready && !handCalibration)));
            center.text = level.Paused ? Local("终端信号暂停\n回到 App 或重新接入后继续") : Local("请在 Signal Lost App 中接入终端");
            help.text = level.Input.Source == ArmInputRouter.InputSource.KeyboardMouse ? Local("左键抓取 · 滚轮 / Q E 扭转 · 松手回位后可继续拧 · C 校准 · Shift+K 跳步 · F8 跳关 · F10 待机") : Local("Tab 切换输入 · C 校准 · Shift+K 跳步 · F8 跳关 · F10 待机");
            twistLabel.text = level.Input.TwistEnabled ? Local("手腕扭转：开启") : Local("抓取辅助：自动旋出 / 对齐");
            if (!core.StaffVisible) settingsOpen = connectionOpen = false;
            settings.gameObject.SetActive(settingsOpen);
            if (connectionOpen != connection.gameObject.activeSelf)
            {
                connection.gameObject.SetActive(connectionOpen);
                if (connectionOpen) BuildConnection();
            }
            var part = level.Held != null ? level.Held : level.Hovered;
            UpdateIndicator(part);
            var guide = level.Input.Ready && indicator.Mode != MaintenanceArcIndicator.ReadoutMode.Calibration && level.HintLevel >= 2 && !settingsOpen && !connectionOpen && (level.Current == MaintenanceLevel.Stage.Unbolt || level.Current == MaintenanceLevel.Stage.Replace);
            actionGuide.gameObject.SetActive(guide);
            if (guide)
            {
                if (level.Current == MaintenanceLevel.Stage.Unbolt)
                {
                    var phase = Mathf.FloorToInt(Time.unscaledTime / 1.2f) % 3;
                    actionGraphic.open = phase == 1;
                    actionGraphic.clockwise = phase == 1;
                    actionCaption.text = phase == 0 ? Local("① 握拳 · 逆时针拧松") : phase == 1 ? Local("② 张开 · 手腕回位") : Local("③ 再握拳 · 继续拧");
                }
                else
                {
                    actionGraphic.open = false;
                    actionGraphic.clockwise = level.Held == null || level.Held.Roll > 0;
                    actionCaption.text = level.Held == null ? Local("取备件，对照插槽虚影") : Mathf.Abs(level.AngleError) <= level.insertionTolerance + .001f ? Local("已经对齐 · 靠近空槽") : (actionGraphic.clockwise ? Local("顺时针旋转 ") : Local("逆时针旋转 ")) + Mathf.Abs(level.AngleError).ToString("0") + "°";
                }
                actionGraphic.SetVerticesDirty();
            }
            var targetSlot = level.TargetSlotForHeld;
            var showSocketArrow = targetSlot != null && !level.Paused && level.Input.Ready &&
                (level.HoldingReplacement || !level.HoldingAligned);
            socketArrow.gameObject.SetActive(showSocketArrow);
            if (showSocketArrow)
            {
                var worldAnchor = targetSlot.position + level.station.TransformDirection(new Vector3(0, 0, -0.23f));
                var screenAt = level.viewCamera.WorldToScreenPoint(worldAnchor);
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screenAt, level.viewCamera, out var localAt))
                    socketArrow.anchoredPosition = localAt;
                var aligned = level.HoldingAligned;
                var urgent = !aligned && (level.RecentlyRejected || level.HintLevel >= 2);
                var cw = level.Held.Roll > 0;
                var pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 6.5f);
                var baseColor = aligned ? Good : urgent ? Orange : Cyan;
                socketGraphic.clockwise = cw;
                socketGraphic.alignedRing = aligned;
                socketGraphic.color = aligned ? Good : Color.Lerp(baseColor, White, 0.28f * pulse);
                socketGraphic.SetVerticesDirty();
                socketCaption.color = baseColor;
                socketCaption.text = aligned
                    ? Local("✓ 已对齐 · 推入空槽")
                    : cw ? Local("↻ 顺时针对齐") : Local("↺ 逆时针对齐");
            }
            var screen = level.viewCamera.WorldToScreenPoint(level.gripper.position);
            var scale = root.GetComponent<Canvas>().scaleFactor;
            pointer.anchoredPosition = new Vector2(screen.x, screen.y) / Mathf.Max(0.001f, scale);
            pointer.GetComponent<MaintenanceReticle>().color = level.Held != null ? Good : level.Hovered != null ? Cyan : Muted;
            pointer.gameObject.SetActive(level.Input.Ready && !centerCard.gameObject.activeSelf && level.Current != MaintenanceLevel.Stage.Complete && indicator.Mode != MaintenanceArcIndicator.ReadoutMode.Calibration);
            flash.color = new Color(Bad.r, Bad.g, Bad.b, level.Flash);
        }
        private void LateUpdate()
        {
            if (core == null || core.StaffVisible || (!settingsOpen && !connectionOpen)) return;
            settingsOpen = connectionOpen = false;
            settings.gameObject.SetActive(false);
            connection.gameObject.SetActive(false);
        }
        private void BuildIndicator()
        {
            var go = new GameObject("CentralArcIndicator", typeof(RectTransform), typeof(CanvasRenderer), typeof(MaintenanceArcIndicator));
            indicator = go.GetComponent<MaintenanceArcIndicator>();
            var rect = indicator.rectTransform;
            rect.SetParent(root, false);
            Anchor(rect, new Vector2(0.5f, 0.5f), Vector2.zero);
            rect.sizeDelta = new Vector2(640, 280);
            rect.localScale = Vector3.one * MaintenanceArcIndicator.InstrumentScale;
            indicator.raycastTarget = false;
            var labels = new GameObject("ReadoutLabels", typeof(RectTransform), typeof(CanvasGroup));
            var labelsRect = labels.GetComponent<RectTransform>();
            labelsRect.SetParent(rect, false);
            labelsRect.anchorMin = Vector2.zero; labelsRect.anchorMax = Vector2.one;
            labelsRect.offsetMin = labelsRect.offsetMax = Vector2.zero;
            readoutLabels = labels.GetComponent<CanvasGroup>();
            readoutLabels.blocksRaycasts = readoutLabels.interactable = false;
            leftReadoutLabel = InstrumentLabel(labelsRect, "LeftLabel", new Vector2(-205, 48), new Vector2(160, 26));
            rightReadoutLabel = InstrumentLabel(labelsRect, "RightLabel", new Vector2(205, 48), new Vector2(160, 26));
            readoutTarget = InstrumentLabel(labelsRect, "Target", new Vector2(0, -118), new Vector2(480, 28));
            readoutLabels.alpha = 0;
        }
        private UnityEngine.UI.Text InstrumentLabel(RectTransform parent, string name, Vector2 at, Vector2 size)
        {
            var label = Text(parent, name, "", 36, Cyan, Vector2.zero, size * 2, TextAnchor.MiddleCenter);
            Anchor(label.rectTransform, new Vector2(0.5f, 0.5f), at);
            // Rasterize at the final pixel size while the instrument parent is
            // doubled, rather than magnifying a smaller font atlas.
            label.rectTransform.localScale = Vector3.one * 0.5f;
            return label;
        }
        private void UpdateIndicator(MaintenancePart part)
        {
            var visible = !centerCard.gameObject.activeSelf && level.Current != MaintenanceLevel.Stage.Complete;
            indicator.gameObject.SetActive(visible);
            if (!visible)
            {
                indicatedBolt = null;
                boltCompleteUntil = 0;
                calibrationPending = false;
                calibrationCompleteUntil = 0;
                return;
            }
            var calibrating = !level.Input.Ready && level.Input.Source == ArmInputRouter.InputSource.Hand;
            if (calibrating)
            {
                calibrationPending = true;
                calibrationCompleteUntil = 0;
            }
            else if (calibrationPending)
            {
                calibrationPending = false;
                if (level.Input.Source == ArmInputRouter.InputSource.Hand && level.Input.Ready)
                    calibrationCompleteUntil = Time.unscaledTime + 0.45f;
            }
            var mode = MaintenanceArcIndicator.ReadoutMode.None;
            var left = 0f; var right = 0f;
            if (level.Held != null && level.Held.kind == MaintenancePart.PartKind.Bolt)
            {
                indicatedBolt = level.Held;
                boltCompleteUntil = 0;
            }
            // The level releases a finished bolt before the HUD updates. Keep the
            // full green arc briefly so the player can actually see completion.
            if (indicatedBolt != null && indicatedBolt.ReleasedBolt && boltCompleteUntil == 0)
                boltCompleteUntil = Time.unscaledTime + 0.65f;
            var showBolt = indicatedBolt != null &&
                (level.Held == indicatedBolt || (level.Current == MaintenanceLevel.Stage.Unbolt && level.Hovered == indicatedBolt) ||
                 (indicatedBolt.ReleasedBolt && Time.unscaledTime < boltCompleteUntil));
            if (calibrating || Time.unscaledTime < calibrationCompleteUntil)
            {
                mode = MaintenanceArcIndicator.ReadoutMode.Calibration;
                left = right = calibrating ? level.CalibrationProgress * 100f : 100f;
                leftReadoutLabel.text = rightReadoutLabel.text = Local("校准 / %");
                readoutTarget.text = left >= 100 ? Local("校准完成") : left > 0 ? Local("保持不动 · 校准中") : Local("举起右手 · 在手势控制台启动摄像头");
            }
            else if (showBolt)
            {
                mode = MaintenanceArcIndicator.ReadoutMode.Bolt;
                left = indicatedBolt.BoltAngle; right = level.boltRequiredAngle;
                leftReadoutLabel.text = Local("已旋转 / DEG");
                rightReadoutLabel.text = Local("解锁 / DEG");
                readoutTarget.text = indicatedBolt.DisplayName;
            }
            else if (part != null && part.kind != MaintenancePart.PartKind.Bolt &&
                     (level.Held != null || !part.Installed))
            {
                mode = MaintenanceArcIndicator.ReadoutMode.Alignment;
                left = Mathf.Abs(Mathf.DeltaAngle(part.Roll, 0));
                right = level.insertionTolerance;
                leftReadoutLabel.text = Local("角度差 / DEG");
                rightReadoutLabel.text = Local("容差 ± / DEG");
                readoutTarget.text = left <= right + 0.001f ? part.DisplayName + Local(" · 已对齐，靠近插槽") :
                    part.DisplayName + (part.Roll > 0 ? Local(" · ↻ 顺时针对齐") : Local(" · ↺ 逆时针对齐"));
            }
            else if (part != null && part.kind != MaintenancePart.PartKind.Bolt && part.Installed && level.Held == null)
            {
                mode = MaintenanceArcIndicator.ReadoutMode.Voltage;
                (left, right) = level.Readings(part);
                leftReadoutLabel.text = Local("输入 / V");
                rightReadoutLabel.text = Local("输出 / V");
                readoutTarget.text = part.DisplayName;
            }
            else if (indicatedBolt != null) indicatedBolt = null;
            indicator.Present(part != null, level.Held != null, mode, left, right, Time.unscaledDeltaTime);
            readoutLabels.alpha = indicator.ReadoutAlpha;
            var spread = Mathf.Lerp(150, 205, indicator.ReadoutAlpha);
            leftReadoutLabel.rectTransform.anchoredPosition = new Vector2(-spread, 48);
            rightReadoutLabel.rectTransform.anchoredPosition = new Vector2(spread, 48);
        }
        private void BuildConnection()
        {
            // Reuse one text element; opening the panel never rebuilds its hierarchy.
            var text = connection.GetComponentInChildren<UnityEngine.UI.Text>();
            if (text == null) text = Text(connection, "Instructions", "", 21, White, new Vector2(20, -18), new Vector2(350, 200));
            var terminal = Terminal.Instance;
            text.text = terminal == null ? Local("终端服务正在启动") : string.Format(Local("<color=#73ebff>手机终端接入</color>\n同一网络中打开 Signal Lost App\n\nIP  {0}\n端口  {1}\n配对码  <b>{2}</b>"), terminal.Host ?? Local("未找到局域网地址"), terminal.Port, terminal.Code);
        }
        private RectTransform Panel(RectTransform parent, string name, Vector2 anchor, Vector2 at, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            Anchor(rect, anchor, at);
            rect.sizeDelta = size;
            go.GetComponent<UnityEngine.UI.Image>().color = PanelColor;
            go.GetComponent<UnityEngine.UI.Image>().raycastTarget = false;
            return rect;
        }
        private UnityEngine.UI.Text Text(RectTransform parent, string name, string value, int size, Color color, Vector2 at, Vector2 box, TextAnchor alignment = TextAnchor.UpperLeft)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Text));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            Anchor(rect, new Vector2(0, 1), at);
            rect.sizeDelta = box;
            var text = go.GetComponent<UnityEngine.UI.Text>();
            text.font = font; text.fontSize = size; text.color = color; text.alignment = alignment; text.text = value;
            text.supportRichText = true; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }
        private UnityEngine.UI.Button Button(RectTransform parent, string name, string label, Vector2 at, Vector2 size, UnityEngine.Events.UnityAction action)
        {
            var rect = Panel(parent, name, new Vector2(0, 1), at, size);
            var image = rect.GetComponent<UnityEngine.UI.Image>();
            image.color = new Color(0.12f, 0.24f, 0.28f, 0.98f); image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = image;
            var colors = button.colors; colors.highlightedColor = new Color(0.7f, 0.95f, 1f); colors.pressedColor = new Color(0.45f, 0.8f, 0.85f); button.colors = colors;
            button.onClick.AddListener(action);
            Text(rect, "Label", label, 19, White, new Vector2(8, -7), size - new Vector2(16, 8), TextAnchor.UpperCenter);
            return button;
        }
        private static void Anchor(RectTransform rect, Vector2 anchor, Vector2 at)
        { rect.anchorMin = rect.anchorMax = anchor; rect.pivot = anchor; rect.anchoredPosition = at; }
        private MaintenanceActionGraphic GuideGraphic(RectTransform parent, string name, Vector2 anchor, Vector2 at, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(MaintenanceActionGraphic));
            var graphic = go.GetComponent<MaintenanceActionGraphic>(); graphic.rectTransform.SetParent(parent, false);
            graphic.rectTransform.anchorMin = graphic.rectTransform.anchorMax = anchor;
            graphic.rectTransform.pivot = new Vector2(.5f, .5f); graphic.rectTransform.anchoredPosition = at; graphic.rectTransform.sizeDelta = size;
            graphic.color = Cyan; graphic.raycastTarget = false; return graphic;
        }
    }

    public sealed class MaintenanceReticle : UnityEngine.UI.MaskableGraphic
    {
        protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper helper)
        {
            helper.Clear();
            for (var i = 0; i < 4; i++)
            {
                var a = i * Mathf.PI * 0.5f;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var t = new Vector2(-d.y, d.x) * 1.2f;
                var p0 = d * 8; var p1 = d * 16;
                var start = helper.currentVertCount;
                helper.AddVert(p0 - t, color, Vector2.zero); helper.AddVert(p0 + t, color, Vector2.zero);
                helper.AddVert(p1 + t, color, Vector2.zero); helper.AddVert(p1 - t, color, Vector2.zero);
                helper.AddTriangle(start, start + 1, start + 2); helper.AddTriangle(start, start + 2, start + 3);
            }
        }
    }

    public sealed class MaintenanceActionGraphic : UnityEngine.UI.MaskableGraphic
    {
        public bool open, clockwise, showJaws = true, spinMotion, alignedRing;
        public float thickness = 4f;
        protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper helper)
        {
            helper.Clear();
            var radius = Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) * .38f;
            var half = Mathf.Max(1.5f, thickness * 0.5f);
            if (alignedRing)
            {
                const int ringSegs = 36;
                for (var i = 0; i < ringSegs; i++)
                {
                    var a = Mathf.PI * 2f * i / ringSegs;
                    var b = Mathf.PI * 2f * (i + 1) / ringSegs;
                    Quad(helper, Point(a, radius - half), Point(a, radius + half), Point(b, radius + half), Point(b, radius - half));
                }
                return;
            }
            var direction = clockwise ? -1f : 1f;
            if (spinMotion)
            {
                var phase = Mathf.PI * .5f + direction * (Time.unscaledTime * 1.45f);
                var sweep = 115f * Mathf.Deg2Rad;
                DrawArcArrow(helper, radius, half, phase, sweep, direction, 18);
                DrawArcArrow(helper, radius, half, phase + Mathf.PI, sweep, direction, 18);
            }
            else
            {
                var sweep = (200f + 45f * Mathf.Sin(Time.unscaledTime * 2)) * Mathf.Deg2Rad;
                DrawArcArrow(helper, radius, half, Mathf.PI * .55f, sweep, direction, 28);
            }
            if (!showJaws) return;
            var gap = open ? 17f : 8f;
            Rect(helper,-19,-15,38,12);
            Rect(helper,-gap-5,-3,8,24);
            Rect(helper,gap-3,-3,8,24);
        }
        private void DrawArcArrow(UnityEngine.UI.VertexHelper helper, float radius, float half, float start, float sweep, float direction, int segments)
        {
            for (var i = 0; i < segments; i++)
            {
                var a = start + direction * sweep * i / segments;
                var b = start + direction * sweep * (i + 1) / segments;
                Quad(helper, Point(a, radius - half), Point(a, radius + half), Point(b, radius + half), Point(b, radius - half));
            }
            var end = start + direction * sweep;
            var tip = Point(end, radius);
            var tangent = new Vector2(-Mathf.Sin(end), Mathf.Cos(end)) * direction;
            var radial = Point(end, 1);
            var headFront = Mathf.Max(9f, thickness * 2.5f);
            var headBack = Mathf.Max(7f, thickness * 1.6f);
            var headWing = Mathf.Max(8f, thickness * 2.1f);
            var index = helper.currentVertCount;
            helper.AddVert(tip + tangent * headFront, color, Vector2.zero);
            helper.AddVert(tip - tangent * headBack + radial * headWing, color, Vector2.zero);
            helper.AddVert(tip - tangent * headBack - radial * headWing, color, Vector2.zero);
            helper.AddTriangle(index, index + 1, index + 2);
        }
        private Vector2 Point(float angle,float radius)=>new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;
        private void Rect(UnityEngine.UI.VertexHelper h,float x,float y,float w,float height)=>Quad(h,new Vector2(x,y),new Vector2(x,y+height),new Vector2(x+w,y+height),new Vector2(x+w,y));
        private void Quad(UnityEngine.UI.VertexHelper h,Vector2 a,Vector2 b,Vector2 c,Vector2 d)
        {
            var index=h.currentVertCount; h.AddVert(a,color,Vector2.zero);h.AddVert(b,color,Vector2.zero);h.AddVert(c,color,Vector2.zero);h.AddVert(d,color,Vector2.zero);
            h.AddTriangle(index,index+1,index+2);h.AddTriangle(index,index+2,index+3);
        }
    }
}
