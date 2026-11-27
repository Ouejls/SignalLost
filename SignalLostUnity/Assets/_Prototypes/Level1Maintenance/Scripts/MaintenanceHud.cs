using SignalLost.Core.Arm;
using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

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
        private Font font;
        private RectTransform root, inspection, settings, connection, centerCard, pointer;
        private UnityEngine.UI.Text objective, stage, source, phone, hint, toast, inspectTitle, inspectValues, inspectNote, center, grip, help, twistLabel;
        private UnityEngine.UI.Image flash, progress;
        private UnityEngine.UI.Text[] milestones;
        private bool settingsOpen, connectionOpen;
        private RectTransform actionGuide, socketArrow;
        private UnityEngine.UI.Text actionCaption, socketCaption;
        private MaintenanceActionGraphic actionGraphic, socketGraphic;

        private void Awake()
        {
            level = GetComponent<MaintenanceLevel>();
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "SimHei", "Arial" }, 32);
            var go = new GameObject("MaintenanceHUD", typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler), typeof(UnityEngine.UI.GraphicRaycaster));
            go.transform.SetParent(transform, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceCamera;
            go.GetComponent<Canvas>().worldCamera = level.viewCamera;
            go.GetComponent<Canvas>().planeDistance = 0.4f;
            go.GetComponent<Canvas>().sortingOrder = 15;
            var scaler = go.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1;
            root = (RectTransform)go.transform;
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }

            var identity = Panel(root, "Station", new Vector2(0, 1), new Vector2(24, -24), new Vector2(300, 108));
            Text(identity, "Station", "SL-1  /  MAINTENANCE", 19, Cyan, new Vector2(16, -12), new Vector2(270, 30));
            Text(identity, "Location", "01  ·  例行检修", 28, White, new Vector2(16, -44), new Vector2(270, 40));
            var top = Panel(root, "Objective", new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(1040, 128));
            stage = Text(top, "Stage", "配电面板 PWR-01", 20, Cyan, new Vector2(22, -12), new Vector2(996, 28), TextAnchor.UpperCenter);
            objective = Text(top, "Objective", "", 28, White, new Vector2(22, -47), new Vector2(996, 66), TextAnchor.UpperCenter);
            var status = Panel(root, "Connections", new Vector2(1, 1), new Vector2(-24, -24), new Vector2(300, 108));
            source = Text(status, "Input", "", 20, Cyan, new Vector2(16, -12), new Vector2(268, 32));
            phone = Text(status, "Phone", "", 19, Muted, new Vector2(16, -48), new Vector2(268, 30));

            var steps = Panel(root, "Sequence", new Vector2(0.5f, 1), new Vector2(0, -160), new Vector2(800, 42));
            milestones = new UnityEngine.UI.Text[5];
            var names = new[] { "01 校准", "02 拆卸", "03 诊断", "04 换件", "05 上电" };
            for (var i = 0; i < 5; i++) milestones[i] = Text(steps, "Step" + i, names[i], 18, Muted, new Vector2(12 + i * 157, -9), new Vector2(150, 26), TextAnchor.UpperCenter);

            inspection = Panel(root, "Inspection", Vector2.zero, new Vector2(24, 110), new Vector2(350, 242));
            inspectTitle = Text(inspection, "Title", "检修读数", 23, Cyan, new Vector2(20, -16), new Vector2(310, 36));
            inspectValues = Text(inspection, "Values", "", 34, White, new Vector2(20, -65), new Vector2(310, 95));
            inspectNote = Text(inspection, "Note", "", 19, Muted, new Vector2(20, -166), new Vector2(310, 58));
            var track = Panel(inspection, "ProgressTrack", new Vector2(0, 0), new Vector2(20, 20), new Vector2(310, 5));
            track.GetComponent<UnityEngine.UI.Image>().color = new Color(0.15f, 0.26f, 0.29f);
            progress = Panel(track, "Progress", Vector2.zero, Vector2.zero, new Vector2(310, 5)).GetComponent<UnityEngine.UI.Image>();
            progress.color = Cyan;

            centerCard = Panel(root, "Center", new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(660, 180));
            center = Text(centerCard, "Message", "", 31, White, new Vector2(24, -24), new Vector2(612, 130), TextAnchor.MiddleCenter);
            hint = Text(root, "Hint", "", 27, Orange, Vector2.zero, new Vector2(1050, 95), TextAnchor.LowerCenter);
            Anchor(hint.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 96));
            toast = Text(root, "Toast", "", 26, Cyan, Vector2.zero, new Vector2(1000, 70), TextAnchor.MiddleCenter);
            Anchor(toast.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 200));
            grip = Text(root, "Grip", "", 19, Cyan, Vector2.zero, new Vector2(340, 50), TextAnchor.LowerRight);
            Anchor(grip.rectTransform, new Vector2(1, 0), new Vector2(-24, 122));
            help = Text(root, "Help", "", 18, Muted, Vector2.zero, new Vector2(1060, 48), TextAnchor.LowerCenter);
            Anchor(help.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 24));

            var controls = Panel(root, "Controls", new Vector2(1, 0), new Vector2(-24, 24), new Vector2(300, 60));
            Button(controls, "InputSettings", "输入设置", new Vector2(10, -10), new Vector2(136, 40), () => { settingsOpen = !settingsOpen; connectionOpen = false; });
            Button(controls, "Connect", "连接终端", new Vector2(154, -10), new Vector2(136, 40), () => { connectionOpen = !connectionOpen; settingsOpen = false; });
            settings = Panel(root, "Settings", new Vector2(1, 0), new Vector2(-24, 94), new Vector2(370, 342));
            Text(settings, "Heading", "控制方式", 23, Cyan, new Vector2(18, -14), new Vector2(334, 36));
            Button(settings, "Hand", "手势机械臂", new Vector2(18, -60), new Vector2(334, 40), () => Choose(ArmInputRouter.InputSource.Hand));
            Button(settings, "Phone", "手机触摸（降级）", new Vector2(18, -108), new Vector2(334, 40), () => Choose(ArmInputRouter.InputSource.PhoneTouch));
            Button(settings, "Mouse", "键鼠（开发调试）", new Vector2(18, -156), new Vector2(334, 40), () => Choose(ArmInputRouter.InputSource.KeyboardMouse));
            Button(settings, "Calibrate", "重新校准", new Vector2(18, -204), new Vector2(160, 40), level.Recalibrate);
            Button(settings, "Console", "手势控制台", new Vector2(192, -204), new Vector2(160, 40), () => HandTransport.Instance?.OpenConsole(false));
            var twistButton = Button(settings, "Twist", "", new Vector2(18, -252), new Vector2(334, 40), () => level.Input.TwistEnabled = !level.Input.TwistEnabled);
            twistLabel = twistButton.GetComponentInChildren<UnityEngine.UI.Text>();
            Text(settings, "Hint", "切换方式需要手动选择", 16, Muted, new Vector2(18, -306), new Vector2(334, 24));
            connection = Panel(root, "ConnectionInstructions", new Vector2(1, 0), new Vector2(-24, 94), new Vector2(390, 238));
            actionGuide = Panel(root, "ActionGuide", new Vector2(1, 0), new Vector2(-24, 190), new Vector2(300, 210));
            Text(actionGuide, "GuideTitle", "动作示意", 19, Cyan, new Vector2(16, -12), new Vector2(268, 30), TextAnchor.UpperCenter);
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
            objective.text = level.Objective();
            stage.text = level.Current == MaintenanceLevel.Stage.Complete ? "PWR-01 · 供电稳定" : "例行维护 / 配电面板 PWR-01";
            var step = level.Current switch { MaintenanceLevel.Stage.Calibrate => 0, MaintenanceLevel.Stage.Unbolt or MaintenanceLevel.Stage.OpenPanel => 1, MaintenanceLevel.Stage.Diagnose => 2, MaintenanceLevel.Stage.Replace => 3, _ => 4 };
            for (var i = 0; i < milestones.Length; i++) milestones[i].color = i < step ? Good : i == step ? Cyan : Muted;
            var inputName = level.Input.Source switch { ArmInputRouter.InputSource.Hand => "手势", ArmInputRouter.InputSource.PhoneTouch => "手机触摸", _ => "键鼠调试" };
            source.text = inputName + " · " + (!level.Input.Ready ? "待校准" : level.Input.WeakSignal ? "信号弱" : "已就绪");
            source.color = level.Input.WeakSignal ? Orange : Cyan;
            phone.text = Terminal.IsOnline ? "手机终端 · 已接入" : "手机终端 · 待接入";
            phone.color = Terminal.IsOnline ? Good : Muted;
            centerCard.gameObject.SetActive(level.Paused || !level.Input.Ready || level.Current == MaintenanceLevel.Stage.Complete);
            center.text = level.Paused ? "终端信号暂停\n回到 App 或重新接入后继续" : level.Current == MaintenanceLevel.Stage.Complete ? "供电恢复\n例行检修完成" : level.Input.Source == ArmInputRouter.InputSource.Hand
                ? $"将右手举到摄像头前\n保持不动 · {level.CalibrationProgress * 100:0}%\n<size=20>在手势控制台启动摄像头</size>" : "请在 Signal Lost App 中接入终端";
            hint.text = level.HintLevel > 0 || (level.Current == MaintenanceLevel.Stage.Unbolt && level.BoltsRemoved == 0) ? level.Hint() : "";
            if (level.HintLevel >= 3) hint.text += "\n<size=19>工作人员可按 K 跳过当前步骤</size>";
            toast.text = level.Toast ?? "";
            toast.color = level.ToastColor;
            grip.text = level.Input.WeakSignal ? "机械臂信号弱 · 保持位置" : level.Held != null ? "抓取 · " + level.Held.displayName : level.Hovered != null ? "握拳抓取 · " + level.Hovered.displayName : "张开手掌 · 定位机械爪";
            help.text = level.Input.Source == ArmInputRouter.InputSource.KeyboardMouse ? "左键抓取 · 滚轮 / Q E 扭转 · 松手回位后可继续拧 · R 重置 · C 校准 · F1 网络调试" : "R 重置整关 · C 重新校准 · F1 网络调试";
            twistLabel.text = level.Input.TwistEnabled ? "手腕扭转：开启" : "抓取辅助：自动旋出 / 对齐";
            settings.gameObject.SetActive(settingsOpen);
            if (connectionOpen != connection.gameObject.activeSelf)
            {
                connection.gameObject.SetActive(connectionOpen);
                if (connectionOpen) BuildConnection();
            }
            var part = level.Held != null ? level.Held : level.Hovered;
            Inspect(part);
            var guide = level.HintLevel >= 2 && !settingsOpen && !connectionOpen && (level.Current == MaintenanceLevel.Stage.Unbolt || level.Current == MaintenanceLevel.Stage.Replace);
            actionGuide.gameObject.SetActive(guide);
            if (guide)
            {
                if (level.Current == MaintenanceLevel.Stage.Unbolt)
                {
                    var phase = Mathf.FloorToInt(Time.unscaledTime / 1.2f) % 3;
                    actionGraphic.open = phase == 1;
                    actionGraphic.clockwise = phase == 1;
                    actionCaption.text = phase == 0 ? "① 握拳 · 逆时针拧松" : phase == 1 ? "② 张开 · 手腕回位" : "③ 再握拳 · 继续拧";
                }
                else
                {
                    actionGraphic.open = false;
                    actionGraphic.clockwise = level.Held == null || level.Held.Roll > 0;
                    actionCaption.text = level.Held == null ? "取备件，对照插槽虚影" : Mathf.Abs(level.AngleError) <= level.insertionTolerance + .001f ? "已经对齐 · 靠近空槽" : (actionGraphic.clockwise ? "顺时针旋转 " : "逆时针旋转 ") + Mathf.Abs(level.AngleError).ToString("0") + "°";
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
                    ? "✓ 已对齐 · 推入空槽"
                    : $"{(cw ? "↻ 顺时针" : "↺ 逆时针")} {Mathf.Abs(level.AngleError):0}°";
            }
            var screen = level.viewCamera.WorldToScreenPoint(level.gripper.position);
            var scale = root.GetComponent<Canvas>().scaleFactor;
            pointer.anchoredPosition = new Vector2(screen.x, screen.y) / Mathf.Max(0.001f, scale);
            pointer.GetComponent<MaintenanceReticle>().color = level.Held != null ? Orange : level.Hovered != null ? Cyan : Muted;
            pointer.gameObject.SetActive(level.Input.Ready && !level.Paused);
            flash.color = new Color(Bad.r, Bad.g, Bad.b, level.Flash);
        }
        private void Inspect(MaintenancePart part)
        {
            inspectTitle.text = part == null ? "检修诊断" : part.displayName;
            var fill = 0f;
            if (part == null)
            {
                inspectValues.text = level.Current == MaintenanceLevel.Stage.Unbolt ? $"{level.BoltsRemoved} / 3" : "A  →  B  →  C";
                inspectNote.text = level.Current == MaintenanceLevel.Stage.Unbolt ? "三颗螺栓均退出后，面板解锁" : "靠近模块查看输入与输出";
                fill = level.Current == MaintenanceLevel.Stage.Unbolt ? level.BoltsRemoved / 3f : 0;
            }
            else if (part.kind == MaintenancePart.PartKind.Bolt)
            {
                inspectValues.text = $"{part.BoltAngle:0}° / {level.boltRequiredAngle:0}°";
                inspectNote.text = "逆时针拧松 · 松手保留角度";
                fill = part.BoltAngle / level.boltRequiredAngle;
            }
            else if (level.Held != null || (part.kind == MaintenancePart.PartKind.Replacement && !part.Installed))
            {
                var error = Mathf.Abs(Mathf.DeltaAngle(part.Roll, 0));
                inspectValues.text = $"角度差  {error:0}°";
                inspectNote.text = error <= level.insertionTolerance + 0.001f ? "已对齐 · 靠近原位或空槽自动吸入" : $"{(part.Roll > 0 ? "顺时针" : "逆时针")}旋转 · 容差 ±{level.insertionTolerance:0}°";
                fill = 1f - Mathf.Clamp01(error / 90f);
            }
            else
            {
                var readings = level.Readings(part);
                inspectValues.text = $"输入  {readings.input:0} V\n输出  {readings.output:0} V";
                var faultHint = level.Current == MaintenanceLevel.Stage.Diagnose && level.HintLevel >= 2 && part.Installed && part.index == 1;
                inspectNote.text = faultHint
                    ? "有输入、无输出 → 故障模块！握拳拔出"
                    : part.Installed ? "对照串联链路，判断故障来源" : "模块已拆下 · 可放回原插槽";
                fill = readings.output / 24f;
            }
            progress.rectTransform.sizeDelta = new Vector2(310 * Mathf.Clamp01(fill), 5);
            progress.color = fill >= 0.99f ? Good : Cyan;
            var diagnosePulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6.5f);
            inspectValues.color = level.Current == MaintenanceLevel.Stage.Diagnose && level.HintLevel >= 2
                ? Color.Lerp(Cyan, Orange, 0.35f * diagnosePulse)
                : White;
        }
        private void BuildConnection()
        {
            // Reuse one text element; opening the panel never rebuilds its hierarchy.
            var text = connection.GetComponentInChildren<UnityEngine.UI.Text>();
            if (text == null) text = Text(connection, "Instructions", "", 21, White, new Vector2(20, -18), new Vector2(350, 200));
            var terminal = Terminal.Instance;
            text.text = terminal == null ? "终端服务正在启动" : $"<color=#73ebff>手机终端接入</color>\n同一网络中打开 Signal Lost App\n\nIP  {terminal.Host ?? "未找到局域网地址"}\n端口  {terminal.Port}\n配对码  <b>{terminal.Code}</b>";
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
