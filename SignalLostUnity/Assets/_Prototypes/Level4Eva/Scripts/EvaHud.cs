// 关卡 4 的 HUD（docs/关卡设计.md 4.6）：沿用关卡 1、2 的 CJK 字体栈、1920×1080 布局尺度和状态色。
// 摄像机画布（ScreenSpaceCamera），截图时 HUD 一起进画面；摄像机随机器人翻滚，HUD 始终摆正。
//   左上：站点 + 地面链路信号条    上中：步骤与目标、8 个步骤    右上：手势 / 手机 / 推进器状态
//   左下：姿态球（翻滚、偏移、手机实际姿态与虚像）和结构读数    中央：对位框、机械爪准星、提示卡
//   画面边缘：推进器尾焰；全屏：信号噪点（随信号恢复散去）和撞击闪光    右下：输入设置、连接终端

using SignalLost.Core.Arm;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level4Eva
{
    [DefaultExecutionOrder(60)]
    public sealed class EvaHud : MonoBehaviour
    {
        private static readonly string[] StepNames = { "01 对位", "02 旋钮", "03 盖板", "04 模块", "05 挡板", "06 锁环", "07 天线", "08 链路" };

        private EvaLevel level;
        private Font font;
        private Canvas canvas;
        private RectTransform root, settings, connection, centerCard, inspection;
        private Text stage, objective, handLine, phoneLine, thrustLine, center, hint, toast, grip, help, inspectTitle, inspectValue, inspectNote, ballCaption, twistLabel, connectionText;
        private Text[] milestones;
        private Image flash, supportFill;
        private RectTransform hintBack, toastBack;
        private RawImage noise;
        private Texture2D noiseTexture;
        private EvaAttitudeBall ball;
        private EvaFlames flames;
        private EvaSignalBars signal;
        private EvaFrameGraphic alignFrame, reticle;
        private bool settingsOpen, connectionOpen;

        private void Awake()
        {
            level = GetComponent<EvaLevel>();
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "SimHei", "Arial" }, 32);
            var go = new GameObject("EvaHUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = level.viewCamera;
            canvas.planeDistance = 0.3f;
            canvas.sortingOrder = 15;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1;
            root = (RectTransform)go.transform;
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }

            // 全屏层：噪点、尾焰（在面板之下）
            // 稀疏的亮点 + 隔行的暗扫描线：监控画面的雪花，不能盖住场景
            const int noiseW = 480, noiseH = 270;
            noiseTexture = new Texture2D(noiseW, noiseH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            var random = new System.Random(7);
            var pixels = new Color32[noiseW * noiseH];
            for (var i = 0; i < pixels.Length; i++)
            {
                var scan = (i / noiseW) % 3 == 0;
                if (random.NextDouble() < 0.14)
                {
                    var v = (byte)random.Next(120, 256);
                    pixels[i] = new Color32(v, v, (byte)Mathf.Min(255, v + 12), (byte)random.Next(70, 200));
                }
                else pixels[i] = scan ? new Color32(0, 8, 10, 70) : new Color32(0, 0, 0, 0);
            }
            noiseTexture.SetPixels32(pixels);
            noiseTexture.Apply();
            noise = Stretch<RawImage>("SignalNoise");
            noise.texture = noiseTexture;
            flames = Stretch<EvaFlames>("ThrusterFlames");
            flames.color = new Color(1f, 0.55f, 0.18f, 0.9f);

            alignFrame = MakeGraphic<EvaFrameGraphic>(root, "AlignFrame", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150, 150));
            alignFrame.shape = EvaFrameGraphic.Shape.Brackets;
            reticle = MakeGraphic<EvaFrameGraphic>(root, "Reticle", Vector2.zero, Vector2.zero, new Vector2(36, 36));
            reticle.shape = EvaFrameGraphic.Shape.Reticle;
            reticle.thickness = 2.4f;

            var identity = Panel(root, "Station", new Vector2(0, 1), new Vector2(24, -24), new Vector2(300, 108));
            Label(identity, "Station", "SL-1  /  EVA", 19, EvaPalette.Info, new Vector2(16, -12), new Vector2(270, 30));
            Label(identity, "Location", "04  ·  舱外维修", 28, EvaPalette.White, new Vector2(16, -44), new Vector2(270, 40));
            var link = Panel(root, "Link", new Vector2(0, 1), new Vector2(24, -142), new Vector2(300, 64));
            Label(link, "Title", "地面链路", 19, EvaPalette.Muted, new Vector2(16, -10), new Vector2(150, 26));
            Label(link, "Sub", "SL-1 ⇄ 地面站", 15, EvaPalette.Muted, new Vector2(16, -36), new Vector2(150, 22));
            signal = MakeGraphic<EvaSignalBars>(link, "Bars", new Vector2(1, 0.5f), new Vector2(-16, 0), new Vector2(120, 40));

            var top = Panel(root, "Objective", new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(1040, 128));
            stage = Label(top, "Stage", "", 20, EvaPalette.Info, new Vector2(22, -12), new Vector2(996, 28), TextAnchor.UpperCenter);
            objective = Label(top, "Objective", "", 28, EvaPalette.White, new Vector2(22, -47), new Vector2(996, 66), TextAnchor.UpperCenter);
            var steps = Panel(root, "Sequence", new Vector2(0.5f, 1), new Vector2(0, -160), new Vector2(1000, 42));
            milestones = new Text[StepNames.Length];
            for (var i = 0; i < StepNames.Length; i++)
                milestones[i] = Label(steps, "Step" + i, StepNames[i], 18, EvaPalette.Muted, new Vector2(8 + i * 123, -9), new Vector2(120, 26), TextAnchor.UpperCenter);

            var status = Panel(root, "Connections", new Vector2(1, 1), new Vector2(-24, -24), new Vector2(320, 132));
            handLine = Label(status, "Hand", "", 19, EvaPalette.Info, new Vector2(16, -12), new Vector2(290, 30));
            phoneLine = Label(status, "Phone", "", 19, EvaPalette.Muted, new Vector2(16, -50), new Vector2(290, 30));
            thrustLine = Label(status, "Thrusters", "", 19, EvaPalette.Muted, new Vector2(16, -88), new Vector2(290, 30));

            var attitude = Panel(root, "Attitude", Vector2.zero, new Vector2(24, 24), new Vector2(300, 338));
            Label(attitude, "Title", "姿态 · 推进器", 19, EvaPalette.Info, new Vector2(16, -10), new Vector2(268, 28));
            ball = MakeGraphic<EvaAttitudeBall>(attitude, "AttitudeBall", new Vector2(0.5f, 1), new Vector2(0, -44), new Vector2(250, 250));
            ball.color = EvaPalette.Info;
            ballCaption = Label(attitude, "Caption", "", 17, EvaPalette.Muted, new Vector2(16, -300), new Vector2(268, 30), TextAnchor.UpperCenter);

            inspection = Panel(root, "Inspection", Vector2.zero, new Vector2(24, 376), new Vector2(300, 150));
            inspectTitle = Label(inspection, "Title", "", 21, EvaPalette.Info, new Vector2(16, -12), new Vector2(268, 30));
            inspectValue = Label(inspection, "Value", "", 30, EvaPalette.White, new Vector2(16, -46), new Vector2(268, 40));
            inspectNote = Label(inspection, "Note", "", 17, EvaPalette.Muted, new Vector2(16, -92), new Vector2(268, 28));
            var track = Panel(inspection, "SupportTrack", Vector2.zero, new Vector2(16, 16), new Vector2(268, 8));
            track.GetComponent<Image>().color = new Color(0.15f, 0.26f, 0.29f);
            supportFill = Panel(track, "Fill", Vector2.zero, Vector2.zero, new Vector2(268, 8)).GetComponent<Image>();

            centerCard = Panel(root, "Center", new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(720, 200));
            center = Label(centerCard, "Message", "", 30, EvaPalette.White, new Vector2(24, -20), new Vector2(672, 160), TextAnchor.MiddleCenter);
            // 提示和短讯压在白色面板上看不清：各垫一块随文字长短伸缩的深色底
            hintBack = Panel(root, "HintBack", new Vector2(0.5f, 0), new Vector2(0, 90), new Vector2(1100, 60));
            hint = Label(hintBack, "Hint", "", 26, EvaPalette.Warn, Vector2.zero, new Vector2(1060, 60), TextAnchor.MiddleCenter);
            Anchor(hint.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero);
            toastBack = Panel(root, "ToastBack", new Vector2(0.5f, 0), new Vector2(0, 200), new Vector2(1060, 56));
            toast = Label(toastBack, "Toast", "", 26, EvaPalette.Info, Vector2.zero, new Vector2(1020, 56), TextAnchor.MiddleCenter);
            Anchor(toast.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero);
            grip = Label(root, "Grip", "", 19, EvaPalette.Info, Vector2.zero, new Vector2(380, 50), TextAnchor.LowerRight);
            Anchor(grip.rectTransform, new Vector2(1, 0), new Vector2(-24, 96));
            help = Label(root, "Help", "", 17, EvaPalette.Muted, Vector2.zero, new Vector2(1100, 48), TextAnchor.LowerCenter);
            Anchor(help.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 24));

            var controls = Panel(root, "Controls", new Vector2(1, 0), new Vector2(-24, 24), new Vector2(300, 60));
            Button(controls, "InputSettings", "输入设置", new Vector2(10, -10), new Vector2(136, 40), () => { settingsOpen = !settingsOpen; connectionOpen = false; });
            Button(controls, "Connect", "连接终端", new Vector2(154, -10), new Vector2(136, 40), () => { connectionOpen = !connectionOpen; settingsOpen = false; });
            settings = Panel(root, "Settings", new Vector2(1, 0), new Vector2(-24, 94), new Vector2(370, 316));
            Label(settings, "Heading", "机械臂控制方式", 23, EvaPalette.Info, new Vector2(18, -14), new Vector2(334, 36));
            Button(settings, "Hand", "手势机械臂", new Vector2(18, -60), new Vector2(334, 40), () => Choose(ArmInputRouter.InputSource.Hand));
            Button(settings, "Mouse", "键鼠（开发调试）", new Vector2(18, -108), new Vector2(334, 40), () => Choose(ArmInputRouter.InputSource.KeyboardMouse));
            Button(settings, "CalibrateArm", "重新校准手势", new Vector2(18, -156), new Vector2(160, 40), level.RecalibrateArm);
            Button(settings, "Console", "手势控制台", new Vector2(192, -156), new Vector2(160, 40), () => HandTransport.Instance?.OpenConsole(false));
            var twist = Button(settings, "Twist", "", new Vector2(18, -204), new Vector2(334, 40), () => level.Input.TwistEnabled = !level.Input.TwistEnabled);
            twistLabel = twist.GetComponentInChildren<Text>();
            Button(settings, "CalibrateThrusters", "重新校准推进器（手机中立姿态）", new Vector2(18, -252), new Vector2(334, 40), () => level.Recalibrate("HUD 按钮"));
            connection = Panel(root, "ConnectionInstructions", new Vector2(1, 0), new Vector2(-24, 94), new Vector2(390, 238));
            connectionText = Label(connection, "Instructions", "", 21, EvaPalette.White, new Vector2(20, -18), new Vector2(350, 200));

            flash = Stretch<Image>("ImpactFlash");
            flash.color = Color.clear;
            settings.gameObject.SetActive(false);
            connection.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (noiseTexture != null) Destroy(noiseTexture);
        }

        private void Choose(ArmInputRouter.InputSource source)
        {
            level.SelectArmSource(source);
            settingsOpen = false;
        }

        private void LateUpdate()
        {
            if (level.Input == null) return;
            var thrusters = level.thrusters;
            var robot = level.robot;
            var step = level.Current;

            stage.text = level.StageTitle();
            objective.text = level.Objective();
            var index = step switch
            {
                <= EvaLevel.Step.ArmCalibrate => 0,
                EvaLevel.Step.Knobs => 1,
                EvaLevel.Step.Cover => 2,
                EvaLevel.Step.Module => 3,
                EvaLevel.Step.Baffle => 4,
                EvaLevel.Step.Ring => 5,
                EvaLevel.Step.Antenna => 6,
                EvaLevel.Step.Link => 7,
                _ => 8,
            };
            for (var i = 0; i < milestones.Length; i++) milestones[i].color = i < index ? EvaPalette.Good : i == index ? EvaPalette.Info : EvaPalette.Muted;

            var input = level.Input;
            var handName = input.Source == ArmInputRouter.InputSource.Hand ? "手势" : input.Source == ArmInputRouter.InputSource.KeyboardMouse ? "键鼠调试" : "手机触摸";
            handLine.text = "机械臂 · " + handName + " · " + (!input.Ready ? "待校准" : input.WeakSignal ? "信号弱" : "已就绪");
            handLine.color = input.WeakSignal ? EvaPalette.Warn : input.Ready ? EvaPalette.Info : EvaPalette.Muted;
            phoneLine.text = Terminal.IsOnline ? (Terminal.Instance.PhoneInBackground ? "手机终端 · 切到后台" : "手机终端 · 已接入") : "手机终端 · 待接入";
            phoneLine.color = Terminal.IsOnline && !Terminal.Instance.PhoneInBackground ? EvaPalette.Good : EvaPalette.Muted;
            var source = thrusters.ActiveSource == EvaThrusters.Source.Keyboard ? "（键盘）" : "";
            thrustLine.text = thrusters.Ready ? "推进器 · 在线" + source
                : thrusters.Calibrating ? "推进器 · 校准中" : "推进器 · 离线";
            thrustLine.color = thrusters.Ready ? EvaPalette.Good : EvaPalette.Muted;
            signal.bars = level.SignalBars;
            signal.SetVerticesDirty();

            // 姿态球
            // 偏移点：抓着结构时是抓取点相对机器人的位置（碰到外圈就脱手），否则是工作位置
            ball.robotRoll = robot.RollWrapped;
            ball.offsetView = robot.ToLocal(level.Held != null ? level.Held.GripPoint : Vector2.zero);
            ball.reach = level.reachLimit;
            ball.limitsActive = level.Held != null;
            ball.phoneTilt = thrusters.PhoneTilt;
            ball.phoneSpin = thrusters.PhoneSpin;
            ball.phoneVisible = thrusters.Ready;
            ball.tiltScale = thrusters.FullTilt;
            ball.ghostVisible = level.GhostVisible;
            var demo = level.GhostDemo ? Mathf.SmoothStep(0f, 1f, Mathf.PingPong(Time.unscaledTime / 0.9f, 1f)) : 1f;
            ball.ghostTilt = level.GhostTilt * demo;
            ball.ghostSpin = level.GhostSpin * demo;
            ball.ghostColor = level.GhostMatched ? EvaPalette.Good : EvaPalette.Info;
            ball.phoneColor = thrusters.Ready ? EvaPalette.White : EvaPalette.Warn;
            ball.SetVerticesDirty();
            ballCaption.text = ball.limitsActive
                ? $"翻滚 {robot.RollWrapped:+0;-0;0}°   机械臂 {level.ArmReach:0.00} / {level.reachLimit:0.00} m"
                : $"翻滚 {robot.RollWrapped:+0;-0;0}°   离工作位置 {robot.Position.magnitude:0.00} m";
            ballCaption.color = EvaPalette.Muted;

            // 尾焰：推进器在线时显示指令
            flames.Set(thrusters.Translate, thrusters.Roll);

            // 噪点：信号越弱越重，偶尔整屏闪一下
            var glitch = level.SignalBars <= 1 && Mathf.PerlinNoise(Time.unscaledTime * 1.7f, 3.3f) > 0.72f ? 0.3f : 0f;
            noise.color = new Color(1f, 1f, 1f, Mathf.Clamp01(level.Noise * 0.55f + glitch));
            noise.uvRect = new Rect(Random.value, Random.value, 1f, 1f);
            noise.enabled = noise.color.a > 0.005f;

            // 对位框：面板中心在画面里的位置靠近它就算进框
            var aligning = step == EvaLevel.Step.Align && !level.Paused;
            alignFrame.gameObject.SetActive(aligning || (step == EvaLevel.Step.ArmCalibrate && level.StepTime < 1.2f));
            var pixelsPerMeter = 1080f / (2f * robot.Distance * Mathf.Tan(level.viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad));
            var size = level.alignRadius * pixelsPerMeter * 2f * 1.35f;
            alignFrame.rectTransform.sizeDelta = new Vector2(size, size);
            alignFrame.color = level.AlignTranslated || step != EvaLevel.Step.Align ? EvaPalette.Good : EvaPalette.Info;

            // 机械爪准星
            reticle.gameObject.SetActive(level.ArmVisible && input.Ready && !level.Paused && step is >= EvaLevel.Step.Knobs and <= EvaLevel.Step.Antenna);
            if (reticle.gameObject.activeSelf)
            {
                var screen = level.viewCamera.WorldToScreenPoint(new Vector3(level.HandTarget.x, level.HandTarget.y, 0f));
                reticle.rectTransform.anchoredPosition = new Vector2(screen.x, screen.y) / Mathf.Max(0.001f, canvas.scaleFactor);
                reticle.color = level.Held != null ? EvaPalette.Warn : level.Hovered != null ? EvaPalette.Info : EvaPalette.Muted;
            }

            UpdateInspection();
            UpdateCenter();

            hint.text = level.Hint();
            toast.text = level.Toast ?? "";
            toast.color = level.ToastColor;
            Fit(hintBack, hint, 1100f);
            Fit(toastBack, toast, 1060f);
            grip.text = GripText();
            grip.color = level.Held != null || input.WeakSignal ? EvaPalette.Warn : EvaPalette.Info;
            help.text = input.Source == ArmInputRouter.InputSource.KeyboardMouse
                ? "鼠标定位 · 左键抓取 · 滚轮 / Q E 扭转 · WASD + Z X 代替手机推进 · R 重置 · C 校准推进器 · F1 网络调试"
                : "R 重置整关 · C 校准推进器 · Shift+C 校准手势 · WASD + Z X 键盘推进 · F1 网络调试";
            twistLabel.text = input.TwistEnabled ? "手腕扭转：开启" : "抓取辅助：抓住即自动拧";
            settings.gameObject.SetActive(settingsOpen);
            connection.gameObject.SetActive(connectionOpen);
            if (connectionOpen) connectionText.text = ConnectionText();

            var flashColor = level.FlashColor;
            flash.color = new Color(flashColor.r, flashColor.g, flashColor.b, level.Flash);
            flash.enabled = level.Flash > 0.001f;
        }

        private void UpdateInspection()
        {
            var s = level.Held != null ? level.Held : level.Hovered;
            var step = level.Current;
            inspection.gameObject.SetActive(step is >= EvaLevel.Step.Knobs and <= EvaLevel.Step.Antenna);
            if (!inspection.gameObject.activeSelf) return;
            var fill = 0f;
            var fillColor = EvaPalette.Info;
            if (s == null)
            {
                inspectTitle.text = "结构检查";
                inspectValue.text = step switch
                {
                    EvaLevel.Step.Knobs => "快拆旋钮 ×2",
                    EvaLevel.Step.Cover => "检修盖板",
                    EvaLevel.Step.Module => "主控模块",
                    EvaLevel.Step.Baffle => "弹性挡板",
                    EvaLevel.Step.Ring => "锁定环",
                    _ => "天线主轴卡口",
                };
                inspectNote.text = "张开手对准结构，握拳抓取";
            }
            else
            {
                var weight = s.weight switch { EvaStructure.Weight.Light => "轻", EvaStructure.Weight.Heavy => "重", _ => "弹性" };
                var kind = s.kind == EvaStructure.Kind.Slide ? "滑动" : "旋转";
                inspectTitle.text = $"{s.displayName} · {weight}·{kind}";
                inspectValue.text = s.kind == EvaStructure.Kind.Slide
                    ? $"{s.Progress * 100f:0} / {s.travel * 100f:0} cm"
                    : $"{s.Progress:0}° / {s.travel:0}°";
                if (level.Held == s && s.IsHeavy)
                {
                    fill = level.Carry;
                    fillColor = level.Carry > 0.05f ? EvaPalette.Good : level.Carry < -0.05f ? EvaPalette.Bad : EvaPalette.Warn;
                    inspectNote.text = s.weight == EvaStructure.Weight.Elastic && s.AtEnd
                        ? $"顶住回弹 · 锁扣 {level.ElasticHeld:0.0} / {level.elasticHold:0.0} 秒"
                        : level.Carry < -0.05f ? "推进不够 · 被弹回去了" : $"推进器带着走 {Mathf.Max(0f, level.Carry) * 100f:0}%";
                }
                else
                {
                    fill = s.Fraction;
                    inspectNote.text = level.Held == s ? "跟着手走" : s.IsHeavy ? "看起来很沉 · 抓住后用推进器带着走" : "握拳抓取";
                }
            }
            supportFill.rectTransform.sizeDelta = new Vector2(268f * Mathf.Clamp01(fill), 8f);
            supportFill.color = fillColor;
        }

        private void UpdateCenter()
        {
            var input = level.Input;
            var thrusters = level.thrusters;
            string message = null;
            if (level.Paused) message = Terminal.IsOnline ? "终端切到了后台\n回到 App 继续" : "终端信号丢失\n等待重新接入…";
            else if (level.Current == EvaLevel.Step.Waiting)
                message = Terminal.IsOnline && thrusters.Calibrating ? "保持手机不动\n正在记录推进器的中立姿态…"
                    : $"用 Signal Lost App 接入终端\n<size=22>{ConnectionLine()}</size>\n<size=20>或按 WASD 用键盘调试</size>";
            else if (level.Current is >= EvaLevel.Step.ArmCalibrate and <= EvaLevel.Step.Antenna && !input.Ready)
                message = input.Source == ArmInputRouter.InputSource.Hand
                    ? $"机械臂接入\n把右手举到摄像头前，保持不动 · {input.CalibrationProgress * 100f:0}%\n<size=20>左手拿稳手机 · 在手势控制台启动摄像头</size>"
                    : "机械臂接入中";
            else if (level.Current == EvaLevel.Step.Complete) message = "主通信阵列恢复\n舱外维修完成";
            centerCard.gameObject.SetActive(message != null);
            if (message != null) center.text = message;
        }

        /// <summary>深色底跟着文字：没字时隐藏，宽度按单行长度、高度按行数</summary>
        private static void Fit(RectTransform back, Text text, float maxWidth)
        {
            var show = !string.IsNullOrEmpty(text.text);
            if (back.gameObject.activeSelf != show) back.gameObject.SetActive(show);
            if (!show) return;
            var width = Mathf.Min(maxWidth, text.preferredWidth + 48f);
            text.rectTransform.sizeDelta = new Vector2(width - 40f, text.rectTransform.sizeDelta.y);
            var height = text.preferredHeight + 18f;
            text.rectTransform.sizeDelta = new Vector2(width - 40f, height);
            back.sizeDelta = new Vector2(width, height);
        }

        private string GripText()
        {
            var input = level.Input;
            if (level.Current < EvaLevel.Step.Knobs || level.Current > EvaLevel.Step.Antenna) return "";
            if (input.WeakSignal) return "机械臂信号弱 · 保持位置";
            if (level.Held != null) return "抓住 · " + level.Held.displayName;
            if (level.Hovered != null) return level.InReach(level.Hovered) ? "握拳抓取 · " + level.Hovered.displayName : "够不着 · 先用推进器飞近一点";
            return "张开手掌 · 定位机械爪";
        }

        private string ConnectionLine()
        {
            var t = Terminal.Instance;
            return t == null ? "终端服务未启动" : $"IP {t.Host ?? "（无局域网地址）"}   端口 {t.Port}   配对码 <b>{t.Code}</b>";
        }

        private string ConnectionText()
        {
            var t = Terminal.Instance;
            return t == null ? "终端服务正在启动" : $"<color=#73ebff>手机终端接入</color>\n同一网络中打开 Signal Lost App\n\nIP  {t.Host ?? "未找到局域网地址"}\n端口  {t.Port}\n配对码  <b>{t.Code}</b>";
        }

        // ---------------------------------------------------------------------
        // 搭建 UI 的小工具（同关卡 1）
        // ---------------------------------------------------------------------

        private T Stretch<T>(string name) where T : Graphic
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(T));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(root, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var graphic = go.GetComponent<T>();
            graphic.raycastTarget = false;
            return graphic;
        }

        private static T MakeGraphic<T>(RectTransform parent, string name, Vector2 anchor, Vector2 at, Vector2 size) where T : Graphic
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(T));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            if (anchor == new Vector2(0.5f, 1f)) rect.pivot = new Vector2(0.5f, 1f);
            if (anchor == new Vector2(1f, 0.5f)) rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = at;
            rect.sizeDelta = size;
            var graphic = go.GetComponent<T>();
            graphic.raycastTarget = false;
            graphic.color = EvaPalette.Info;
            return graphic;
        }

        private RectTransform Panel(RectTransform parent, string name, Vector2 anchor, Vector2 at, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            Anchor(rect, anchor, at);
            rect.sizeDelta = size;
            var image = go.GetComponent<Image>();
            image.color = EvaPalette.Panel;
            image.raycastTarget = false;
            return rect;
        }

        private Text Label(RectTransform parent, string name, string value, int size, Color color, Vector2 at, Vector2 box, TextAnchor alignment = TextAnchor.UpperLeft)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            Anchor(rect, new Vector2(0, 1), at);
            rect.sizeDelta = box;
            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.text = value;
            text.supportRichText = true;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private UnityEngine.UI.Button Button(RectTransform parent, string name, string label, Vector2 at, Vector2 size, UnityEngine.Events.UnityAction action)
        {
            var rect = Panel(parent, name, new Vector2(0, 1), at, size);
            var image = rect.GetComponent<Image>();
            image.color = new Color(0.12f, 0.24f, 0.28f, 0.98f);
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(0.7f, 0.95f, 1f);
            colors.pressedColor = new Color(0.45f, 0.8f, 0.85f);
            button.colors = colors;
            button.onClick.AddListener(action);
            Label(rect, "Label", label, 18, EvaPalette.White, new Vector2(8, -8), size - new Vector2(16, 8), TextAnchor.UpperCenter);
            return button;
        }

        private static void Anchor(RectTransform rect, Vector2 anchor, Vector2 at)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = at;
        }
    }
}
