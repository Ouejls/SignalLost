using static SignalLost.Core.UI.ExhibitLanguage;
// 舱外维修：共用 L1 的任务栏与解析双弧，姿态球承担手机姿态示范。
// 所有读数来自真实对位、结构与锁扣状态；工作人员面板默认隐藏。

using SignalLost.Core.Arm;
using SignalLost.Prototypes.PhoneTerminal;
using SignalLost.Prototypes.Level1Maintenance;
using UnityEngine;
using SignalLost.Core.UI;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level4Eva
{
    [DefaultExecutionOrder(60)]
    public sealed class EvaHud : MonoBehaviour
    {
        private EvaLevel level;
        private CoreHud core;
        private Font font;
        private Canvas canvas;
        private RectTransform root, settings, connection, centerCard, attitude;
        private Text handLine, phoneLine, thrustLine, center, help, ballCaption, twistLabel, connectionText, linkLabel;
        private Image flash;
        private MaintenanceTaskBanner taskBanner;
        private EvaInstrument instrument;
        private EvaFlightIntroduction introduction;
        private EvaStructure indicatedStructure;
        private EvaInstrument.Reading completion;
        private float completionUntil, calibrationUntil;
        private bool wasCalibrating;
        private EvaLevel.Step previousStep;
        private float previousStepTime;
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
            font = CoreHud.Typeface;
            canvas = CoreHud.CreateCanvas(transform, "EvaHUD", level.viewCamera, 15, true);
            root = (RectTransform)canvas.transform;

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

            core = CoreHud.Build(root);
            root.Find("Feedback").gameObject.SetActive(false);
            taskBanner = core.Header.gameObject.AddComponent<MaintenanceTaskBanner>();
            taskBanner.LevelTitle = Local("第三关 · 舱外维修");
            taskBanner.CalibrationTitle = Local("EVA / 机械臂校准");
            taskBanner.Initialize();
            instrument = MakeGraphic<EvaInstrument>(root, "CentralInstrument", Vector2.one * .5f, Vector2.zero, new Vector2(640, 280));
            instrument.color = Color.white;
            instrument.transform.localScale = Vector3.one * MaintenanceArcIndicator.InstrumentScale;
            introduction = EvaFlightIntroduction.Create(root);
            var status = Panel(root, "Connections", new Vector2(1, 1), new Vector2(-24, -24), new Vector2(320, 132));
            handLine = Label(status, "Hand", "", 19, EvaPalette.Info, new Vector2(16, -12), new Vector2(290, 30));
            phoneLine = Label(status, "Phone", "", 19, EvaPalette.Muted, new Vector2(16, -50), new Vector2(290, 30));
            thrustLine = Label(status, "Thrusters", "", 19, EvaPalette.Muted, new Vector2(16, -88), new Vector2(290, 30));

            core.StaffOnly(status.gameObject);
            attitude = Panel(root, "Attitude", new Vector2(0, 0), new Vector2(325, 320), new Vector2(390, 420));
            attitude.pivot = new Vector2(.5f, .5f);
            attitude.GetComponent<Image>().enabled = false;
            linkLabel = Label(root, "LinkLabel", Local("地面链路"), 22, MaintenanceHud.Cyan, Vector2.zero, new Vector2(240, 36));
            Anchor(linkLabel.rectTransform, new Vector2(0, 1), new Vector2(62, -52));
            signal = MakeGraphic<EvaSignalBars>(root, "LinkSignal", new Vector2(0, 1), new Vector2(358, -69), new Vector2(82, 28));
            ball = MakeGraphic<EvaAttitudeBall>(attitude, "AttitudeBall", new Vector2(0.5f, 1), new Vector2(0, -48), new Vector2(340, 340));
            ball.color = EvaPalette.Info;
            ballCaption = Label(attitude, "Caption", "", 22, MaintenanceHud.Cyan, new Vector2(-15, -398), new Vector2(420, 80), TextAnchor.UpperCenter);

            centerCard = Panel(root, "Center", new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(720, 200));
            center = Label(centerCard, "Message", "", 30, EvaPalette.White, new Vector2(24, -20), new Vector2(672, 160), TextAnchor.MiddleCenter);
            help = Label(root, "Help", "", 17, EvaPalette.Muted, Vector2.zero, new Vector2(1100, 48), TextAnchor.LowerCenter);
            Anchor(help.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 24));

            core.StaffOnly(help.gameObject);
            var controls = Panel(root, "Controls", new Vector2(1, 0), new Vector2(-24, 24), new Vector2(300, 60));
            core.StaffOnly(controls.gameObject);
            Button(controls, "InputSettings", Local("输入设置"), new Vector2(10, -10), new Vector2(136, 40), () => { settingsOpen = !settingsOpen; connectionOpen = false; });
            Button(controls, "Connect", Local("连接终端"), new Vector2(154, -10), new Vector2(136, 40), () => { connectionOpen = !connectionOpen; settingsOpen = false; });
            settings = Panel(root, "Settings", new Vector2(1, 0), new Vector2(-24, 94), new Vector2(370, 354));
            Label(settings, "Heading", Local("机械臂控制方式"), 23, EvaPalette.Info, new Vector2(18, -14), new Vector2(334, 36));
            Button(settings, "Hand", Local("手势机械臂"), new Vector2(18, -60), new Vector2(334, 40), () => Choose(ArmInputRouter.InputSource.Hand));
            Button(settings, "Mouse", Local("键鼠（开发调试）"), new Vector2(18, -108), new Vector2(334, 40), () => Choose(ArmInputRouter.InputSource.KeyboardMouse));
            Button(settings, "CalibrateArm", Local("重新校准手势"), new Vector2(18, -156), new Vector2(160, 40), level.RecalibrateArm);
            Button(settings, "Console", Local("手势控制台"), new Vector2(192, -156), new Vector2(160, 40), () => HandTransport.Instance?.OpenConsole(false));
            var twist = Button(settings, "Twist", "", new Vector2(18, -204), new Vector2(334, 40), () => level.Input.TwistEnabled = !level.Input.TwistEnabled);
            twistLabel = twist.GetComponentInChildren<Text>();
            Button(settings, "CalibrateThrusters", Local("重新校准推进器（手机中立姿态）"), new Vector2(18, -252), new Vector2(334, 40), () => level.Recalibrate(Local("HUD 按钮")));
            Button(settings, "Touch", Local("手机触屏"), new Vector2(18, -300), new Vector2(334, 40), () => Choose(ArmInputRouter.InputSource.PhoneTouch));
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

            // Reset can return to Align directly in keyboard mode, so also watch the step clock.
            if (step < previousStep || (step == previousStep && level.StepTime < previousStepTime))
                ResetPresentation();
            previousStep = step;
            previousStepTime = level.StepTime;
            var input = level.Input;
            var calibrating = !level.Paused && step is >= EvaLevel.Step.ArmCalibrate and <= EvaLevel.Step.Antenna &&
                input.Source == ArmInputRouter.InputSource.Hand && !input.Ready;
            if (calibrating) calibrationUntil = 0;
            else if (wasCalibrating && input.Ready && input.Source == ArmInputRouter.InputSource.Hand)
                calibrationUntil = Time.unscaledTime + .45f;
            wasCalibrating = calibrating;
            taskBanner.Present(calibrating, TaskKey(), TaskTitle(), level.Paused ? 0 : Time.unscaledDeltaTime);
            var handName = input.Source == ArmInputRouter.InputSource.Hand ? Local("手势") : input.Source == ArmInputRouter.InputSource.KeyboardMouse ? Local("键鼠调试") : Local("手机触摸");
            handLine.text = Local("机械臂 · ") + handName + " · " + (!input.Ready ? Local("待校准") : input.WeakSignal ? Local("信号弱") : Local("已就绪"));
            handLine.color = input.WeakSignal ? EvaPalette.Warn : input.Ready ? EvaPalette.Info : EvaPalette.Muted;
            phoneLine.text = Terminal.IsOnline ? (Terminal.Instance.PhoneInBackground ? Local("手机终端 · 切到后台") : Local("手机终端 · 已接入")) : Local("手机终端 · 待接入");
            phoneLine.color = Terminal.IsOnline && !Terminal.Instance.PhoneInBackground ? EvaPalette.Good : EvaPalette.Muted;
            var source = thrusters.ActiveSource == EvaThrusters.Source.Keyboard ? Local("（键盘）") : "";
            thrustLine.text = thrusters.Ready ? Local("推进器 · 在线") + source
                : thrusters.Calibrating ? Local("推进器 · 校准中") : Local("推进器 · 离线");
            thrustLine.color = thrusters.Ready ? EvaPalette.Good : EvaPalette.Muted;
            signal.bars = level.SignalBars;
            signal.SetVerticesDirty();

            // 姿态球
            // 偏移点：工作位置（面板中心）相对机器人的位置，外圈是 1.2 米
            ball.robotRoll = robot.RollWrapped;
            ball.offsetView = robot.ToLocal(level.Held != null ? level.Held.GripPoint : Vector2.zero);
            ball.reach = level.Held != null ? Mathf.Min(level.workHalfSize.x, level.workHalfSize.y) : 1.2f;
            ball.phoneTilt = thrusters.PhoneTilt;
            ball.phoneSpin = thrusters.PhoneSpin;
            ball.phoneVisible = thrusters.Ready;
            ball.ghostVisible = level.GhostVisible;
            var demo = level.GhostDemo ? Mathf.SmoothStep(0f, 1f, Mathf.PingPong(Time.unscaledTime / 0.9f, 1f)) : 1f;
            ball.ghostTilt = level.GhostTilt * demo;
            ball.ghostSpin = level.GhostSpin * demo;
            ball.ghostColor = level.GhostMatched ? EvaPalette.Good : EvaPalette.Info;
            ball.phoneColor = thrusters.Ready ? EvaPalette.White : EvaPalette.Warn;
            ball.SetVerticesDirty();
            ballCaption.text = core.StaffVisible ? string.Format(Local("翻滚 {0:+0;-0;0}°   偏移 {1:0.00} m"), robot.RollWrapped, robot.Position.magnitude)
                : Local("倾斜 / 平移 · 转动 / 翻滚\n") + (level.GhostVisible ? Local("倾斜至青色虚像 · 回平悬停") : Local("白色实体 / 当前手机姿态"));
            ballCaption.color = MaintenanceHud.Cyan;
            linkLabel.text = step == EvaLevel.Step.Complete ? Local("地面链路 / 已恢复") : Local("地面链路");
            linkLabel.color = step == EvaLevel.Step.Complete ? MaintenanceHud.Good : MaintenanceHud.Cyan;

            // 尾焰：推进器在线时显示指令
            flames.Set(thrusters.Translate, thrusters.Roll);

            // 噪点：信号越弱越重，偶尔整屏闪一下
            var glitch = level.SignalBars <= 1 && Mathf.PerlinNoise(Time.unscaledTime * 1.7f, 3.3f) > 0.72f ? 0.3f : 0f;
            noise.color = new Color(1f, 1f, 1f, Mathf.Clamp01(level.Noise * 0.55f + glitch));
            noise.uvRect = new Rect(Random.value, Random.value, 1f, 1f);
            noise.enabled = noise.color.a > 0.005f;

            // 对位框：面板中心在画面里的位置靠近它就算进框
            var aligning = step == EvaLevel.Step.Align && !level.Paused;
            alignFrame.gameObject.SetActive(aligning);
            var pixelsPerMeter = 1080f / (2f * robot.Distance * Mathf.Tan(level.viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad));
            var size = level.EffectiveAlignRadius * pixelsPerMeter * 2f * 1.35f;
            alignFrame.rectTransform.sizeDelta = new Vector2(size, size);
            alignFrame.color = level.PanelCentered || step != EvaLevel.Step.Align ? EvaPalette.Good : EvaPalette.Info;

            // 机械爪准星
            reticle.gameObject.SetActive(level.ArmVisible && input.Ready && !level.Paused && !calibrating && step is >= EvaLevel.Step.Knobs and <= EvaLevel.Step.Antenna);
            if (reticle.gameObject.activeSelf)
            {
                var screen = level.viewCamera.WorldToScreenPoint(new Vector3(level.HandTarget.x, level.HandTarget.y, 0f));
                reticle.rectTransform.anchoredPosition = new Vector2(screen.x, screen.y) / Mathf.Max(0.001f, canvas.scaleFactor);
                reticle.color = level.Held != null ? MaintenanceHud.Good : level.Hovered != null ? MaintenanceHud.Cyan : EvaPalette.Muted;
            }

            UpdateCenter();
            var blocked = centerCard.gameObject.activeSelf;
            introduction.SetElapsed(!blocked && step == EvaLevel.Step.Align ? level.AlignIntroElapsed : -1);
            var teaching = introduction.gameObject.activeSelf;
            attitude.gameObject.SetActive(!blocked && !teaching && !calibrating && Time.unscaledTime >= calibrationUntil && step is >= EvaLevel.Step.Align and <= EvaLevel.Step.Antenna);
            instrument.gameObject.SetActive(!blocked && !teaching);
            if (!blocked && !teaching) UpdateInstrument(calibrating);
            if (blocked || teaching) { reticle.gameObject.SetActive(false); alignFrame.gameObject.SetActive(false); }
            help.text = input.Source == ArmInputRouter.InputSource.KeyboardMouse
                ? Local("鼠标定位 · 左键抓取 · 滚轮 / Q E 扭转 · WASD + Z X 代替手机推进 · C 校准推进器 · Shift+K 跳步 · F8 跳关 · F10 待机")
                : Local("Tab 切换输入 · C 校准推进器 · Shift+C 校准手势 · Shift+K 跳步 · F8 跳关 · F10 待机");
            twistLabel.text = input.TwistEnabled ? Local("手腕扭转：开启") : Local("抓取辅助：抓住即自动拧");
            if (!core.StaffVisible) settingsOpen = connectionOpen = false;
            settings.gameObject.SetActive(settingsOpen);
            connection.gameObject.SetActive(connectionOpen);
            if (connectionOpen) connectionText.text = ConnectionText();

            var flashColor = level.FlashColor;
            flash.color = new Color(flashColor.r, flashColor.g, flashColor.b, level.Flash);
            flash.enabled = level.Flash > 0.001f;
        }

        private void ResetPresentation()
        {
            completionUntil = calibrationUntil = 0;
            wasCalibrating = false;
            indicatedStructure = null;
            completion = default;
            settingsOpen = connectionOpen = false;
            instrument.ResetPresentation();
            taskBanner.ResetPresentation();
        }

        private string TaskKey() => level.Current == EvaLevel.Step.Antenna
            ? level.AntennaTwisting ? "AntennaTwist" : "AntennaSlide" : level.Current.ToString();

        private string TaskTitle() => level.Current switch
        {
            EvaLevel.Step.Waiting => level.thrusters.Calibrating ? Local("拿稳手机 · 校准推进器") : Local("接入手机终端 · 准备出舱"),
            EvaLevel.Step.Align => Local("倾斜手机对位 · 转动手机摆正面板"),
            EvaLevel.Step.ArmCalibrate => Local("举起右手 · 接入机械臂"),
            EvaLevel.Step.Knobs => level.Objective(),
            EvaLevel.Step.Cover => Local("抓住检修盖板 · 沿导轨向下拉"),
            EvaLevel.Step.Module => Local("抓住电源滑块 · 向左倾斜手机归位"),
            EvaLevel.Step.Baffle => Local("抓住释放挡板 · 沿弯轨推进并顶住"),
            EvaLevel.Step.Ring => Local("抓住锁定环 · 逆时针转手机展开天线"),
            EvaLevel.Step.Antenna => level.AntennaTwisting ? Local("抓住卡口 · 逆时针转手机锁定") : Local("抓住天线主轴 · 沿导轨向左推入"),
            EvaLevel.Step.Link => Local("备用天线转动校准 · 等待链路锁定"),
            _ => level.RestartPlaytest == null ? Local("备用天线已启用 · 地面链路恢复") : Local("试玩完成 · 按 Enter 从第一关重新开始"),
        };

        private void UpdateInstrument(bool calibrating)
        {
            var s = level.Held != null ? level.Held : level.Hovered;
            // Keep the result even when the simulation locks and releases in one frame.
            if (indicatedStructure != null && indicatedStructure.Done)
            {
                completion = StructureReading(indicatedStructure);
                completion.Held = false;
                completion.Aligned = true;
                completion.Fill = 1;
                completion.Left = completion.Right;
                completion.LeftColor = completion.RightColor = MaintenanceHud.Good;
                completion.Caption = indicatedStructure.DisplayName + Local(" · 已锁定");
                completionUntil = Time.unscaledTime + .65f;
                indicatedStructure = null;
            }
            if (s != null && !s.Done && level.Held == s) indicatedStructure = s;
            var value = Time.unscaledTime < completionUntil ? completion : CurrentReading(s);
            if (calibrating || Time.unscaledTime < calibrationUntil)
            {
                var progress = calibrating ? level.Input.CalibrationProgress : 1;
                value = Reading(progress * 100, progress * 100, Local("校准 / %"), Local("校准 / %"), progress >= 1 ? Local("校准完成") : Local("举起右手 · 保持不动"));
                value.Calibration = true;
                value.Fill = progress;
                value.LeftColor = value.RightColor = progress >= 1 ? MaintenanceHud.Good : MaintenanceHud.Cyan;
            }
            instrument.Present(value, level.Paused ? 0 : Time.unscaledDeltaTime);
        }

        private EvaInstrument.Reading CurrentReading(EvaStructure structure)
        {
            if (level.Current == EvaLevel.Step.Align)
            {
                var error = level.robot.ToLocal(Vector2.zero).magnitude;
                var roll = Mathf.Abs(level.robot.RollWrapped);
                var value = Reading(error * 100, roll, Local("位置误差 / cm"), Local("翻滚误差 / °"), "");
                value.DecimalLeft = value.DecimalRight = true;
                value.Channels = true;
                value.LeftColor = level.PanelCentered ? MaintenanceHud.Good : MaintenanceHud.Cyan;
                value.RightColor = roll <= level.EffectiveAlignRoll ? MaintenanceHud.Good : MaintenanceHud.Cyan;
                value.Aligned = level.PanelCentered && roll <= level.EffectiveAlignRoll;
                return value;
            }
            if (level.Current is < EvaLevel.Step.Knobs or > EvaLevel.Step.Antenna || !level.Input.Ready)
                return default;
            if (structure == null || structure.Done) return default;
            if (level.Held == structure) return StructureReading(structure);
            return new EvaInstrument.Reading { Focused = true, Caption = StructureCaption(structure, false) };
        }

        private EvaInstrument.Reading StructureReading(EvaStructure s)
        {
            var holding = level.Held == s;
            var locking = s.weight == EvaStructure.Weight.Elastic && (s.AtEnd || s.Done);
            var sliding = s.kind == EvaStructure.Kind.Slide;
            var units = locking ? "s" : sliding ? "cm" : "°";
            var value = Reading(locking ? level.ElasticHeld : s.Progress * (sliding ? 100 : 1),
                locking ? level.elasticHold : s.travel * (sliding ? 100 : 1),
                locking ? Local("锁扣保持 / s") : sliding ? Local("已移动 / cm") : Local("已旋转 / °"),
                Local("锁定目标 / ") + units, StructureCaption(s, holding));
            value.Held = holding;
            value.DecimalLeft = value.DecimalRight = locking || sliding;
            // End-zone entry is not a locked elastic latch. Use the actual hold timer.
            value.Fill = s.Done ? 1 : locking ? Mathf.Min(.999f, level.ElasticHeld / Mathf.Max(.001f, level.elasticHold))
                : Mathf.Min(.999f, s.Fraction);
            if (holding && s.IsHeavy && level.Carry < -.05f) value.LeftColor = MaintenanceHud.Bad;
            return value;
        }

        private string StructureCaption(EvaStructure s, bool holding)
        {
            if (level.Input.WeakSignal) return Local("机械臂信号弱 · 保持位置");
            if (holding && level.ArmStretched) return Local("机械臂已到伸展边界 · 调整推进方向");
            if (!holding) return s.DisplayName + " · " + (level.Input.Source == ArmInputRouter.InputSource.KeyboardMouse ? Local("按住左键抓取")
                : level.Input.Source == ArmInputRouter.InputSource.PhoneTouch ? Local("按住触摸区抓取") : Local("握拳抓取"));
            if (s.weight == EvaStructure.Weight.Elastic && s.AtEnd) return Local("顶住回弹 · 等待锁扣扣合");
            if (s.IsHeavy && level.Carry < -.05f) return Local("正在回退 · 沿工作方向增加推进");
            if (s.IsHeavy && level.HintLevel >= 1) return s.kind == EvaStructure.Kind.Rotate
                ? Local("手保持不动 · 逆时针转手机") : Local("手保持不动 · 沿导轨倾斜手机");
            if (s.kind == EvaStructure.Kind.Rotate) return s.clockwise ? Local("顺时针旋转") : Local("逆时针旋转");
            var direction = EvaRobot.RotCW(s.SlideDirection, -level.robot.Roll);
            return s.DisplayName + " · " + (Mathf.Abs(direction.x) > Mathf.Abs(direction.y)
                ? direction.x > 0 ? Local("向右推进 →") : Local("← 向左推进") : direction.y > 0 ? Local("向上推进 ↑") : Local("向下推进 ↓"));
        }

        private static EvaInstrument.Reading Reading(float left, float right, string leftLabel, string rightLabel, string caption)
        {
            return new EvaInstrument.Reading
            {
                Focused = true, Visible = true, Left = left, Right = right,
                LeftLabel = leftLabel, RightLabel = rightLabel, Caption = caption,
                LeftColor = MaintenanceHud.Cyan, RightColor = MaintenanceHud.Good,
            };
        }

        private void UpdateCenter()
        {
            var input = level.Input;
            var thrusters = level.thrusters;
            string message = null;
            if (level.Paused) message = Terminal.IsOnline ? Local("终端切到了后台\n回到 App 继续") : Local("终端信号丢失\n等待重新接入…");
            else if (level.Current == EvaLevel.Step.Waiting)
                message = Terminal.IsOnline && thrusters.Calibrating ? Local("保持手机不动\n正在记录推进器的中立姿态…")
                    : string.Format(Local("用 Signal Lost App 接入终端\n<size=22>{0}</size>"), ConnectionLine());
            else if (level.Current is >= EvaLevel.Step.ArmCalibrate and <= EvaLevel.Step.Antenna && !input.Ready && input.Source != ArmInputRouter.InputSource.Hand)
                message = Local("机械臂接入中");
            centerCard.gameObject.SetActive(message != null);
            if (message != null) center.text = message;
        }

        private string ConnectionLine()
        {
            var t = Terminal.Instance;
            return t == null ? Local("终端服务未启动") : string.Format(Local("IP {0}   端口 {1}   配对码 <b>{2}</b>"), t.Host ?? Local("（无局域网地址）"), t.Port, t.Code);
        }

        private string ConnectionText()
        {
            var t = Terminal.Instance;
            return t == null ? Local("终端服务正在启动") : string.Format(Local("<color=#73ebff>手机终端接入</color>\n同一网络中打开 Signal Lost App\n\nIP  {0}\n端口  {1}\n配对码  <b>{2}</b>"), t.Host ?? Local("未找到局域网地址"), t.Port, t.Code);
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
            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(.01f, .025f, .03f, .95f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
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
