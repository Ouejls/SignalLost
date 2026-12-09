using static SignalLost.Core.UI.ExhibitLanguage;
// 关卡 3「舱外维修：手动启用备用天线」的流程（依据 docs/关卡设计.md 第 3 节）。
//
//   等待接入：手机连上并取得中立姿态（或按 WASD 用键盘调试）
//   1 出舱与对位：平移和翻滚一开始就都能用；面板进了画面中央的对位框、文字转正（差 < 5°）就完成，不吸附
//   机械臂接入：举起右手保持不动（手势校准；键鼠调试时直接通过）
//   2 快拆旋钮（轻·旋转）→ 3 检修盖板（轻·滑动）→ 4 卡歪的模块（重·滑动）→ 5 弹性挡板（弹性·弯导轨，推进方向要跟着转）
//   → 6 锁定环（重·旋转，转一整圈）→ 7 天线主轴卡口（轻·滑入 + 重·旋转）→ 8 恢复链接
//   阶段 2–7 当前待操作的未完成结构（本体、抓取把手与状态灯）会周期性青色闪烁高亮，对准转为青色常亮，抓住把手转为橙色常亮。
//
// 交互原则：不自动对准、不锁方向。推进器全程推动机器人（倾斜 → 平移速度，绕屏幕转动 → 翻滚角速度，上限较低），
//   抓着结构时也一样；手机回到中立就自动阻尼停住。
// 补偿模型（3.3）：抓着的结构只能沿自己的导轨（或绕转轴）动。手不动时手相对身子不动，结构被身子带着走它能走的那部分：
//   滑动取机器人位移沿导轨的分量，旋转跟着机器人的翻滚转；其余方向的移动让机械臂伸缩、弯过去。手自己的动作也不锁
//   方向：轻结构沿它能动的方向跟着手走，跟不上的部分（重 / 弹性结构是全部）把机器人反推开——手平移 Δ，机器人反向位移
//   Δ·k；手腕转 θ，机器人绕抓取点反向转 θ·k。手的动作先攒在机械臂余量里（handSlack / twistSlack），超出的部分才平滑地
//   推机器人，手停住时余量慢慢回中：手抖不会让画面晃，故意推还推得动。抓着旋转类结构时平移余量更大（拧的时候手会顺带
//   平移），转手腕时平移余量还按手腕转速放大（手心会跟着手腕甩）；手势跟踪丢失时和刚跟上的一小段时间里手的动作不推机器人
//   （跟上那一下的跳变不该推机器人），但轻结构照样沿导轨跟着手走（丢失期间手确实在动）；识别一下跳得太远（多半是握拳张开
//   那一下）时手的动作全部不算。快拆旋钮是棘轮：只能往工作方向拧，往回转打滑。结构到位那一帧直接锁上松手，多拧、多拉的
//   部分不推机器人。
//   弹性结构被压着时，回弹力经机械臂一直把机器人往回顶：沿导轨的推进要超过 springForce 才往前走，松手整段弹回。
// 可达范围（3.5）：机械臂够得到的范围就是手能指到的范围（活动框 workHalfSize），手能指到的结构都能抓。抓着东西时没有脱手：
//   机器人飞远了，机械臂伸到头（抓取点到了活动框边上）就把它拽住。抓着结构时翻滚绕机械爪转，不绕自己的中心。
//   翻滚不设上限；没有自动回正、也没有归零闸门；手势要先张开再握拳才算重新抓取（边沿触发）。
// 键盘：R 重置整关，C 重新校准手机中立姿态（Shift+C 重新校准手势），K 跳过（Shift+K 不等 60 秒），
//   WASD / 方向键 + Z X 代替手机，F1 网络调试。

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using SignalLost.Core.Arm;
using SignalLost.Core.Narrative;
using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SignalLost.Prototypes.Level4Eva
{
    [DefaultExecutionOrder(-30)]
    public sealed class EvaLevel : MonoBehaviour
    {
        public enum Step { Waiting, Align, ArmCalibrate, Knobs, Cover, Module, Baffle, Ring, Antenna, Link, Complete }

        private const string CalibrateWidget = "calib";
        // 手腕转速的平滑时间（秒）：手势的手腕角跟摄像头一样约 30 Hz 一跳一跳地更新，Unity 的一帧里多半没变，要平滑后再用
        private const float TwistSpeedSmoothing = 0.15f;

        [Header("场景引用")]
        public EvaRobot robot;
        public EvaThrusters thrusters;
        public Camera viewCamera;
        public EvaArtPresentation antennaPresentation;
        public EvaStructure[] knobs;
        public EvaStructure cover, module, baffle, ring, shaftSlide, shaftTwist;
        public Transform gripper, leftJaw, rightJaw, armBeam, shoulder;
        [Tooltip("弹性挡板的锁扣和终点区，30 秒提示时高亮")]
        public Renderer[] baffleHintRenderers;
        public ParticleSystem sparks;

        [Header("1 出舱与对位（4.4、4.5）")]
        [Tooltip("开局时面板中心在画面里的位置（米，x 右、y 上）")]
        public Vector2 startView = new(1.6f, 0.9f);
        [Tooltip("开局时机器人的顺时针翻滚（度）：-90 时面板在画面里横过来")]
        public float startRoll = -90f;
        [Tooltip("面板中心离画面中心多近（米）算进了对位框")]
        public float alignRadius = 0.12f;
        [Tooltip("翻滚差多少度以内吸附对正")]
        public float alignRoll = 5f;

        [Header("机械臂")]
        [Tooltip("手在活动框里的 0–1 位置映射到机器人画面平面上的范围（米，半宽、半高）")]
        public Vector2 workHalfSize = new(1.3f, 0.85f);
        [Tooltip("关掉手腕扭转（抓取辅助）时，抓住旋转结构自动拧的速度（度/秒）")]
        public float twistAssistRate = 50f;
        [Tooltip("机械臂余量：抓着结构时手的平移先攒在这个范围里（米），超出的部分才推机器人；手抖不会让画面晃")]
        public float handSlack = 0.025f;
        [Tooltip("机械臂余量：抓着旋转类结构（旋钮、锁定环、卡口）时的平移余量（米）：拧的时候手会顺带平移，放大余量把它吸收掉")]
        public float rotateHandSlack = 0.15f;
        [Tooltip("机械臂余量：手腕扭转（度）")]
        public float twistSlack = 5f;
        [Tooltip("超出余量的部分推机器人时的平滑时间常数（秒）")]
        public float slackSmoothing = 0.1f;
        [Tooltip("余量回中的时间常数（秒）：手停住后慢慢回中，免得停在余量边上时抖动一直往一边推")]
        public float slackRecenter = 2f;
        [Tooltip("转手腕时手心位置会跟着甩，不算推：手腕转速（平滑后）从 twistSpeedLow 到 twistSpeedHigh，平移余量从 0 加到这么多（米）。" +
                 "转慢下来余量往回缩，但不缩到手甩出去的位置以内（甩出去的那部分不补推）")]
        public float twistHandSlack = 0.4f;
        [Tooltip("手腕转速（度/秒）低于它不放大平移余量（手腕本身的抖动）")]
        public float twistSpeedLow = 30f;
        [Tooltip("手腕转速（度/秒）到它时平移余量加满 twistHandSlack")]
        public float twistSpeedHigh = 130f;
        [Tooltip("手势跟踪丢失后重新跟上的这段时间（秒）里不算手的动作：手势滤波追上新位置时那一下跳变不该推机器人")]
        public float trackingSettle = 0.25f;
        [Tooltip("手势识别跳变：抓着时手心速度超过它（米/秒，按手的活动框换算）就当识别跳了一下（多半是握拳张开那一下），" +
                 "和跟踪丢失一样处理。真机上手势约 10 Hz 更新，快速拉动时手心每帧最快约 5（握拳张开那次跳变约 13）")]
        public float jumpSpeed = 8f;
        [Tooltip("手势识别跳变：手腕角一次跳这么多度以上也算（手势约 10 Hz 更新，快速拧手腕一次能跳将近 40°）")]
        public float jumpTwist = 60f;

        [Header("补偿模型（4.3、4.8）")]
        [Tooltip("弹性结构的回弹力（推进满量程的比例）：沿导轨的推进要超过它，结构才往前走")]
        [Range(0.05f, 1f)] public float springForce = 0.5f;
        [Tooltip("反作用系数 k：手自己去推重结构时，机器人被反推的比例")]
        public float reaction = 1f;
        [Tooltip("弹性挡板在终点区保持多久（秒）锁扣扣上")]
        public float elasticHold = 2f;

        [Header("分级提示（秒，从当前步骤开始计时）")]
        public float hintTextAt = 15f;
        public float hintActionAt = 30f;
        public float hintSkipAt = 60f;

        public Step Current { get; private set; }
        public Action RestartPlaytest { get; set; }
        public event Action Completed;
        public float StepTime { get; private set; }
        /// <summary>0 无提示，1 文字，2 动作示意，3 可跳过</summary>
        public int HintLevel { get; private set; }
        public bool Paused { get; private set; }
        /// <summary>对位：面板中心在画面中央的对位框里</summary>
        public bool PanelCentered => robot.ToLocal(Vector2.zero).magnitude <= EffectiveAlignRadius;
        public float EffectiveAlignRadius => alignRadius * Mathf.Lerp(1f, 1.65f, Assistance);
        public float EffectiveAlignRoll => alignRoll * Mathf.Lerp(1f, 1.75f, Assistance);
        public bool Exhibition { get; set; }
        public float Assistance { get; private set; }
        private bool wasCentered;
        private int misses;
        private float lastMissAt;
        private float grabStartFraction;

        private void ResetAssistance()
        {
            misses = 0;
            wasCentered = false;
            lastMissAt = -1f;
            Assistance = 0f;
        }

        private void NoteMiss()
        {
            if (StepTime - lastMissAt < .65f) return;
            lastMissAt = StepTime;
            misses++;
        }
        /// <summary>步骤 7：天线主轴已经滑进卡口，正在拧</summary>
        public bool AntennaTwisting => Current == Step.Antenna && shaftSlide != null && shaftSlide.Done;
        public ArmInputRouter Input { get; private set; }
        public EvaStructure Hovered { get; private set; }
        public EvaStructure Held { get; private set; }
        /// <summary>抓着重 / 弹性结构时，推进器带着结构朝工作方向走的量（−1..1，负数是被弹回 / 往回带）</summary>
        public float Carry { get; private set; }
        /// <summary>手自己去推重结构、把机器人推开的程度（0–1，用于摩擦声和提示）</summary>
        public float Strain { get; private set; }
        public float ElasticHeld { get; private set; }
        /// <summary>机械臂伸出的长度（米）：抓着结构时是机器人中轴到抓取点的距离（面板平面），否则为 0</summary>
        public float ArmReach => Held != null ? Vector2.Distance(Held.GripPoint, robot.Position) : 0f;
        /// <summary>机械臂伸到头了：抓取点在手的活动框边上，机器人被它拽住</summary>
        public bool ArmStretched { get; private set; }
        public int SignalBars { get; private set; } = 1;
        public float Noise { get; private set; } = 0.55f;
        public string Toast { get; private set; }
        public Color ToastColor { get; private set; }
        public float Flash { get; private set; }
        public Color FlashColor { get; private set; } = EvaPalette.Bad;
        public int HapticEvents { get; private set; }
        /// <summary>机械臂瞄准的点（面板平面）</summary>
        public Vector2 HandTarget { get; private set; }
        /// <summary>机械臂是否在画面里（维修阶段且已接入）</summary>
        public bool ArmVisible { get; private set; }
        /// <summary>手机虚像：「把手机摆成这样」（倾斜度数 x 右、y 前；转角度数，顺时针为正）</summary>
        public bool GhostVisible { get; private set; }
        public bool GhostDemo { get; private set; }
        public Vector2 GhostTilt { get; private set; }
        public float GhostSpin { get; private set; }
        public bool GhostMatched => GhostVisible && (thrusters.PhoneTilt - GhostTilt).magnitude < 6f && Mathf.Abs(thrusters.PhoneSpin - GhostSpin) < 6f;
        /// <summary>推进器尾焰：当前推进指令（机器人画面坐标）和翻滚指令</summary>
        public Vector2 FlameTranslate => thrusters.Translate;
        public float FlameRoll => thrusters.Roll;
        public IEnumerable<EvaStructure> All => (knobs ?? Array.Empty<EvaStructure>()).Concat(new[] { cover, module, baffle, ring, shaftSlide, shaftTwist }).Where(s => s != null);

        /// <summary>自动测试：设置一个文件路径后，每 0.1 秒把 VerificationState 写进去（默认关闭）</summary>
        public static string StateFile;

        private ShaftSounds sounds;
        private EvaSounds evaSounds;
        private MaterialPropertyBlock block;
        private bool lastGrip, phoneEverOnline, calibratedOnce, resync = true, reactionMuted;
        private Vector2 handLocal, lastHandLocal, slackMove;
        private float lastRoll, gripAngle, fingers, slackTwist, slackRadius, twistSpeed, ratchetSlip;
        private float toastUntil, stateWrittenAt, statusCheckAt, lastStrainToast = -10f, settleUntil, glitchUntil;
        private string sentStatus, sentLed;
        private bool l3StartAnnounced;
        public float AlignIntroElapsed { get; private set; } = -1f;
        private float alignIntroWait;

        // ---------------------------------------------------------------------
        // 生命周期
        // ---------------------------------------------------------------------

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            Input = GetComponent<ArmInputRouter>();
            sounds = GetComponent<ShaftSounds>();
            evaSounds = GetComponent<EvaSounds>();
            Input.MousePositionMapper = ScreenToWork;
            Application.runInBackground = true;
            Application.targetFrameRate = 60;
        }

        private void OnEnable()
        {
            Terminal.Connected += OnConnected;
            Terminal.InputReceived += OnPhoneInput;
            thrusters.CalibratedNeutral += OnThrustersCalibrated;
            if (Input != null) Input.SourceChanged += OnSourceChanged;
        }

        private void OnDisable()
        {
            Terminal.Connected -= OnConnected;
            Terminal.InputReceived -= OnPhoneInput;
            thrusters.CalibratedNeutral -= OnThrustersCalibrated;
            if (Input != null) Input.SourceChanged -= OnSourceChanged;
            Time.timeScale = 1f;
            Terminal.StopVibration();
        }

        private void Start() => ResetLevel();

        /// <summary>重置整关（开发版快捷键 R）</summary>
        public void ResetLevel()
        {
            NarrativeDirector.StopAll();
            l3StartAnnounced = false;
            AlignIntroElapsed = -1f;
            alignIntroWait = 0f;
            Held = Hovered = null;
            lastGrip = false;
            resync = true;
            Paused = false;
            Time.timeScale = 1f;
            Toast = null;
            Flash = 0f;
            HapticEvents = 0;
            Strain = 0f;
            Noise = .55f;
            SignalBars = 1;
            calibratedOnce = false;
            foreach (var s in All) s.ResetStructure();
            antennaPresentation?.RefreshFeedback();
            thrusters.Calibrate();
            Terminal.StopVibration();
            if (sparks != null) sparks.Clear();
            Enter(Step.Waiting);
            Debug.Log("[L3] 关卡重置");
        }

        private void Update()
        {
            HandleKeys();
            UpdatePause();
            Flash = Mathf.MoveTowards(Flash, 0f, Time.unscaledDeltaTime * 2.5f);
            if (Time.unscaledTime > toastUntil) Toast = null;
            if (Paused)
            {
                resync = true;
                evaSounds.SetLoops(0f, 0f);
                WriteState();
                return;
            }
            var dt = Time.deltaTime;
            StepTime += dt;
            if (Current == Step.Align || Current is >= Step.Knobs and <= Step.Antenna)
            {
                var target = Mathf.Max(Mathf.InverseLerp(20f, 30f, StepTime), Mathf.InverseLerp(2f, 5f, misses));
                Assistance = Mathf.MoveTowards(Assistance, target, dt * .5f);
            }
            UpdateHints();

            switch (Current)
            {
                case Step.Waiting:
                    if (thrusters.Ready) Enter(Step.Align);
                    break;
                case Step.Align:
                    UpdateAlign(dt);
                    break;
                case Step.ArmCalibrate:
                    if (Input.Ready) Enter(Step.Knobs);
                    break;
                case Step.Link:
                    if (StepTime >= 3.2f && (antennaPresentation==null || antennaPresentation.LinkReady) && Noise<=.015f) Enter(Step.Complete);
                    break;
            }
            // 自由飞行：对位起全程推进器推动机器人，不锁任何方向；抓着结构时在 Drive 里飞（顺带拖着结构走）
            if (Current >= Step.ArmCalibrate && Held == null) robot.Fly(thrusters.Translate, thrusters.Roll, dt, assistance: Assistance);
            if (Current is >= Step.Knobs and <= Step.Antenna) UpdateArm(dt);
            else
            {
                Held = Hovered = null;
                Strain = 0f;
                resync = true;
                lastGrip = Input.Grabbing;
            }
            ArmVisible = Current is >= Step.Knobs and <= Step.Complete || (Current == Step.ArmCalibrate && Input.Ready);
            UpdateGhost();
            UpdateSignal(dt);
            UpdateHighlights();
            UpdateGripper();
            var flame = thrusters.Ready ? Mathf.Max(thrusters.Translate.magnitude, Mathf.Abs(thrusters.Roll)) : 0f;
            evaSounds.SetLoops(flame, Strain);
            SendStatusIfChanged();
            WriteState();
        }

        // ---------------------------------------------------------------------
        // 1 出舱与对位
        // ---------------------------------------------------------------------

        private Vector2 StartPosition() => -EvaRobot.RotCW(startView, startRoll);

        private void UpdateAlign(float dt)
        {
            // 平移和翻滚一开始就都能用；面板进了对位框、文字转正就完成，不吸附、不锁定
            if (!NarrativeDirector.IsPlayingId("GND_L3_START") || StepTime >= 5.2f)
            {
                if (alignIntroWait < 1.8f) alignIntroWait += dt;
                else AlignIntroElapsed = (AlignIntroElapsed < 0f ? 0f : AlignIntroElapsed) + dt;
            }
            robot.Fly(thrusters.Translate, thrusters.Roll, dt, assistance: Assistance);
            var centered = PanelCentered;
            if (wasCentered && !centered) NoteMiss();
            wasCentered = centered;
            if (!centered || Mathf.Abs(robot.RollWrapped) > EffectiveAlignRoll) return;
            Haptic(VibratePreset.Tick);
            sounds.Clack(0.6f);
            evaSounds.Lock();
            Say(Local("对位完成 · 手机放平，机器人就悬停在原地"), EvaPalette.Good);
            Debug.Log($"[L3] 对位完成（偏 {robot.ToLocal(Vector2.zero).magnitude:0.00} m，翻滚 {robot.RollWrapped:0.0}°）");
            Enter(Step.ArmCalibrate);
        }

        // ---------------------------------------------------------------------
        // 机械臂与补偿模型
        // ---------------------------------------------------------------------

        private void UpdateArm(float dt)
        {
            handLocal = new Vector2(Mathf.Lerp(-workHalfSize.x, workHalfSize.x, Input.Position.x), Mathf.Lerp(workHalfSize.y, -workHalfSize.y, Input.Position.y));
            HandTarget = robot.ToWorld(handLocal);
            var grip = Input.Grabbing && Input.Ready;
            // 手势跟踪丢失时、以及重新跟上后的一小段时间里：手的动作不推机器人（跟上那一下的跳变不该推机器人），但轻结构照样
            // 沿导轨跟着手走（丢失期间手确实在动，比如快速拉盖板）——在 Drive 里处理
            if (!Input.Tracking) settleUntil = Time.unscaledTime + trackingSettle;
            reactionMuted = Time.unscaledTime < settleUntil;
            // 手势识别跳变：抓着时手心位置或手腕角一下跳出去很远（多半是握拳张开那一下——「抓着」还要防抖 0.1 秒才松开）：
            // 这一下和之后一小段时间里手的动作全部不算（每帧重新对齐，动作量为 0）。刚跟上时手追上新位置的那一下不算跳变
            if (!resync && !reactionMuted && Held != null && dt > 0f && Input.Source == ArmInputRouter.InputSource.Hand)
            {
                var speed = (handLocal - lastHandLocal).magnitude / dt;
                var turn = Mathf.Abs(Mathf.DeltaAngle(lastRoll, Input.RollDegrees));
                if (speed > jumpSpeed || turn > jumpTwist)
                {
                    if (Time.unscaledTime >= glitchUntil) Debug.Log($"[L3] 手势跳变（手 {speed:0.0} m/s，手腕 {turn:0}°）：这一下不算手的动作");
                    glitchUntil = Time.unscaledTime + trackingSettle;
                }
            }
            if (Time.unscaledTime < glitchUntil) resync = true;
            if (resync)
            {
                resync = false;
                lastHandLocal = handLocal;
                lastRoll = Input.RollDegrees;
            }
            Strain = Mathf.MoveTowards(Strain, 0f, dt * 3f);
            if (Held == null)
            {
                Hovered = Input.Ready ? FindStructure(HandTarget) : null;
                if (grip && Hovered != null && (!lastGrip || Input.Source == ArmInputRouter.InputSource.PhoneTouch)) Grab(Hovered);
                else if (grip && !lastGrip && Input.Tracking && Hovered == null) NoteMiss();
            }
            else if (!grip)
            {
                if (Input.Tracking && Held.Fraction <= grabStartFraction + .01f) NoteMiss();
                Release();
            }
            else Drive(dt);
            lastGrip = grip;
            lastHandLocal = handLocal;
            lastRoll = Input.RollDegrees;
        }

        private IEnumerable<EvaStructure> ActiveTargets()
        {
            switch (Current)
            {
                case Step.Knobs:
                    foreach (var k in knobs) if (k != null && !k.Done) yield return k;
                    break;
                case Step.Cover: if (cover != null && !cover.Done) yield return cover; break;
                case Step.Module: if (module != null && !module.Done) yield return module; break;
                case Step.Baffle: if (baffle != null && !baffle.Done) yield return baffle; break;
                case Step.Ring: if (ring != null && !ring.Done) yield return ring; break;
                case Step.Antenna:
                    if (shaftSlide != null && !shaftSlide.Done) yield return shaftSlide;
                    else if (shaftTwist != null && !shaftTwist.Done) yield return shaftTwist;
                    break;
            }
        }

        private IEnumerable<EvaStructure> Grabbable()
        {
            foreach (var s in ActiveTargets())
                if (!s.Springing) yield return s;
        }

        private EvaStructure FindStructure(Vector2 point)
        {
            EvaStructure best = null;
            var bestDistance = float.PositiveInfinity;
            foreach (var s in Grabbable())
            {
                var d = Vector2.Distance(point, s.GripPoint);
                if (d > s.pickRadius * Mathf.Lerp(1f, 1.35f, Assistance) || d >= bestDistance) continue;
                best = s;
                bestDistance = d;
            }
            return best;
        }

        private void Grab(EvaStructure s)
        {
            Held = s;
            grabStartFraction = s.Fraction;
            Hovered = null;
            lastHandLocal = handLocal;
            lastRoll = Input.RollDegrees;
            ElasticHeld = 0f;
            Strain = 0f;
            slackMove = Vector2.zero;
            slackTwist = 0f;
            slackRadius = BaseSlack(s);
            twistSpeed = 0f;
            ratchetSlip = 0f;
            gripAngle = robot.Roll + Input.RollDegrees - s.AngleCW;
            Haptic(VibratePreset.Tick);
            sounds.Clack(0.3f);
            Debug.Log($"[L3] 抓住 {s.displayName}（{s.weight}）");
        }

        /// <summary>抓住结构时每帧（3.3）：推进器照常推动机器人，不锁任何方向；结构被身子带着、沿导轨或绕转轴走它能走的部分。
        /// 手自己的动作也不锁方向：轻结构沿它能动的方向跟着手走，跟不上的部分（重 / 弹性结构是全部）把机器人反推开</summary>
        private void Drive(float dt)
        {
            var s = Held;
            // 手相对身子的动作：面板平面里的位移（米）和手腕转角（度，顺时针为正）
            var move = EvaRobot.RotCW(handLocal - lastHandLocal, robot.Roll);
            var twist = Input.TwistEnabled ? Mathf.DeltaAngle(lastRoll, Input.RollDegrees) : 0f;
            // 手腕转速（平滑后，用来放大平移余量）：按手原本的扭转算，不管结构跟没跟上
            if (dt > 0f) twistSpeed = Mathf.Lerp(twistSpeed, Mathf.Abs(twist) / dt, 1f - Mathf.Exp(-dt / TwistSpeedSmoothing));

            // 1 推进器：机器人照常飞。弹性结构被压着时，回弹力经机械臂一直把机器人往回顶（刚离开起点时从 0 渐变上来）
            var tangentLocal = EvaRobot.RotCW(s.SlideDirection, -robot.Roll);
            var command = thrusters.Translate;
            if (s.weight == EvaStructure.Weight.Elastic) command -= tangentLocal * (springForce * Mathf.Clamp01(s.Progress / 0.05f));
            var rollBefore = robot.Roll;
            // 抓着结构时翻滚绕机械爪转，不绕自己的中心
            var moved = robot.Fly(command, thrusters.Roll, dt, s.GripPoint, Assistance);
            // 2 结构被身子带着走它能走的部分：滑动取平移推进沿导轨的分量（绕机械爪转不会推动它），旋转跟着翻滚转；
            //   其余方向让机械臂伸缩、弯过去
            if (s.kind == EvaStructure.Kind.Slide) s.Advance(Vector2.Dot(moved, s.SlideDirection));
            else s.Advance((robot.Roll - rollBefore) * s.WorkSign);
            Carry = s.kind == EvaStructure.Kind.Slide
                ? Mathf.Clamp(Vector2.Dot(command, tangentLocal), -1f, 1f)
                : Mathf.Clamp(thrusters.Roll * s.WorkSign, -1f, 1f);

            // 3 手自己的动作，不锁任何方向：轻结构沿它能动的方向跟着手走，跟不上的部分（重 / 弹性结构是全部）把机器人反推开
            if (!s.IsHeavy)
            {
                if (s.kind == EvaStructure.Kind.Slide) move -= s.SlideDirection * s.Advance(Vector2.Dot(move, s.SlideDirection));
                else
                {
                    var work = twist * s.WorkSign;
                    if (s.ratchet && work < 0f)
                    {
                        // 棘轮往回转只打滑：结构不动，手腕往回转也不反推机器人；每打滑 15° 咔嗒一声
                        ratchetSlip -= work;
                        if (ratchetSlip >= 15f)
                        {
                            ratchetSlip -= 15f;
                            sounds.Clack(0.12f);
                        }
                        twist = 0f;
                    }
                    else twist -= s.Advance(work) * s.WorkSign;
                    // 关掉手腕扭转时，轻的旋转结构抓住即自动拧（不是手的动作，没有反作用）
                    if (!Input.TwistEnabled) s.Advance(twistAssistRate * dt);
                }
            }
            // 结构到位：直接锁上、自动松手；这一帧手多出来的动作（拧过头、拉过头）不再反推机器人
            if (s.weight != EvaStructure.Weight.Elastic && s.Progress >= s.travel - Mathf.Max(s.endZone, s.travel * .045f * Assistance))
            {
                Finish(s);
                return;
            }
            // 跟踪丢失后的稳定期：轻结构照样跟着手走（上面已经走过），跟不上的部分不推机器人
            if (reactionMuted)
            {
                move = Vector2.zero;
                twist = 0f;
            }
            HandReaction(s, move, twist, dt);
            HoldWithinReach(s);

            if (s.weight == EvaStructure.Weight.Elastic)
            {
                ElasticHeld = s.AtEnd ? ElasticHeld + dt : 0f;
                if (ElasticHeld >= elasticHold) Finish(s);
            }
        }

        /// <summary>手的动作里结构跟不上的部分：结构不动，机器人被反推——手平移 Δ，机器人反向位移 Δ·k；手腕转 θ，
        /// 机器人绕抓取点反向转 θ·k（k = 1 时机械爪一直贴着手的落点）。推挤重结构时有摩擦声和提示</summary>
        private void HandReaction(EvaStructure s, Vector2 move, float twist, float dt)
        {
            if (dt <= 0f) return;
            // 手的动作先攒进机械臂余量（机器人画面坐标），余量慢慢回中
            var recenter = Mathf.Exp(-dt / Mathf.Max(0.01f, slackRecenter));
            slackMove = slackMove * recenter + EvaRobot.RotCW(move, -robot.Roll);
            slackTwist = slackTwist * recenter + twist;
            // 转手腕时手心位置会跟着甩，不算推：平移余量按（平滑后的）手腕转速放大。转慢下来余量往回缩，但不缩到手现在甩出去的
            // 位置以内（甩出去的那部分不补推）；手往回走，余量跟着缩，之后照常推
            var target = BaseSlack(s) + twistHandSlack * Mathf.InverseLerp(twistSpeedLow, twistSpeedHigh, twistSpeed);
            slackRadius = Mathf.Max(target, Mathf.Min(slackRadius, slackMove.magnitude));
            var radius = slackRadius;
            var length = slackMove.magnitude;
            var pushMove = length > radius ? slackMove * (1f - radius / length) : Vector2.zero;
            var pushTwist = Mathf.Sign(slackTwist) * Mathf.Max(0f, Mathf.Abs(slackTwist) - twistSlack);
            // 超出余量的部分平滑地推机器人
            var blend = 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, slackSmoothing));
            pushMove *= blend;
            pushTwist *= blend;
            slackMove -= pushMove;
            slackTwist -= pushTwist;
            var gain = reaction * Mathf.Lerp(1f, .45f, Assistance);
            if (pushMove.sqrMagnitude > 1e-12f) robot.Displace(-EvaRobot.RotCW(pushMove, robot.Roll) * gain);
            if (Mathf.Abs(pushTwist) > 1e-6f) robot.RotateAbout(s.GripPoint, -pushTwist * gain);
            if (!s.IsHeavy) return;
            // 推挤的力度：真正推出去的部分越快越大
            var push = pushMove.magnitude / dt / 0.2f + Mathf.Abs(pushTwist) / dt / 45f;
            Strain = Mathf.Max(Strain, Mathf.Clamp01(push));
            StrainToast(s);
        }

        /// <summary>机械臂平移余量的基础值：旋转类结构拧的时候手会顺带平移，余量大一些</summary>
        private float BaseSlack(EvaStructure s) => s.kind == EvaStructure.Kind.Rotate ? rotateHandSlack : handSlack;

        private void StrainToast(EvaStructure s)
        {
            if (Strain < 0.35f || Time.unscaledTime - lastStrainToast < 5f) return;
            lastStrainToast = Time.unscaledTime;
            NoteMiss();
            var what = s == module ? Local("模块纹丝不动 · 被推开的是机器人自己")
                : s == baffle ? Local("手推不动挡板 · 被推开的是机器人自己")
                : s == ring ? Local("锁定环拧不动 · 机器人反而被拧歪了")
                : s == shaftTwist ? Local("卡口拧不动 · 机器人反而被拧歪了")
                : Local("结构没动 · 机器人被推开了");
            Say(what, EvaPalette.Warn);
        }

        /// <summary>机械臂伸到头（3.5）：抓取点要跑出手的活动框时，把机器人拽回来，抓取点停在框边上；不脱手</summary>
        private void HoldWithinReach(EvaStructure s)
        {
            var local = robot.ToLocal(s.GripPoint);
            var inside = new Vector2(Mathf.Clamp(local.x, -workHalfSize.x, workHalfSize.x), Mathf.Clamp(local.y, -workHalfSize.y, workHalfSize.y));
            ArmStretched = (inside - local).sqrMagnitude > 1e-10f || Mathf.Abs(inside.x) >= workHalfSize.x - 0.01f || Mathf.Abs(inside.y) >= workHalfSize.y - 0.01f;
            if (inside != local) robot.HoldBack(s.GripPoint - EvaRobot.RotCW(inside, robot.Roll));
        }

        /// <summary>玩家自己张开手</summary>
        private void Release()
        {
            var s = LetGo();
            Debug.Log($"[L3] 松开 {s.displayName}（进度 {s.Progress:0.###}/{s.travel}）");
            if (s.weight == EvaStructure.Weight.Elastic && !s.Done)
            {
                s.SpringBack(0.35f);
                evaSounds.Boing();
                Say(Local("一松手，挡板就弹回去了"), EvaPalette.Warn);
            }
        }

        /// <summary>放开当前抓着的结构（张手、脱手、到位都走这里）</summary>
        private EvaStructure LetGo()
        {
            var s = Held;
            Held = null;
            Carry = 0f;
            ArmStretched = false;
            return s;
        }

        /// <summary>结构到位：锁定、自动松手、推进下一步</summary>
        private void Finish(EvaStructure s)
        {
            s.Complete();
            LetGo();
            Input.RequireRelease();
            sounds.Clack(0.8f);
            evaSounds.Lock();
            Burst(s.GripPoint, 10);
            Debug.Log($"[L3] {s.displayName} 到位");
            switch (Current)
            {
                case Step.Knobs:
                    var left = knobs.Count(k => !k.Done);
                    if (left > 0)
                    {
                        Haptic(VibratePreset.Tick);
                        Say(string.Format(Local("{0} 已拧开 · 还剩 {1} 颗"), s.DisplayName, left), EvaPalette.Info);
                    }
                    else
                    {
                        Haptic(VibratePreset.Confirm);
                        Say(Local("快拆旋钮都拧开了 · 盖板解锁"), EvaPalette.Good);
                        Enter(Step.Cover);
                    }
                    break;
                case Step.Cover:
                    Haptic(VibratePreset.Confirm);
                    Say(Local("盖板已拉开 · 露出被撞歪的模块"), EvaPalette.Good);
                    Enter(Step.Module);
                    break;
                case Step.Module:
                    Haptic(VibratePreset.Confirm);
                    Say(Local("备用区域电源接通 · 工作灯正在启动"), EvaPalette.Good);
                    Enter(Step.Baffle);
                    break;
                case Step.Baffle:
                    Haptic(VibratePreset.Confirm);
                    Say(Local("收纳舱释放锁定 · 备用天线伸出"), EvaPalette.Good);
                    Enter(Step.Ring);
                    break;
                case Step.Ring:
                    Haptic(VibratePreset.Confirm);
                    Say(Local("备用反射面已展开 · 固定天线卡口"), EvaPalette.Good);
                    Enter(Step.Antenna);
                    break;
                case Step.Antenna when s == shaftSlide:
                    Haptic(VibratePreset.Tick);
                    Say(Local("天线主轴已进卡口 · 逆时针拧转锁死"), EvaPalette.Info);
                    StepTime = 0f;
                    ResetAssistance();
                    HintLevel = 0;
                    SendStatus();
                    break;
                case Step.Antenna:
                    Haptic(VibratePreset.Confirm);
                    Say(Local("卡口锁死 · 天线主轴固定"), EvaPalette.Good);
                    Enter(Step.Link);
                    break;
            }
        }

        // ---------------------------------------------------------------------
        // 步骤、提示、跳过
        // ---------------------------------------------------------------------

        private void Enter(Step step)
        {
            if (step == Step.ArmCalibrate)
            {
                if (!Input.HasCarriedHandCalibration) Input.Recalibrate();
                else if (Input.Ready) step = Step.Knobs;
                Input.RequireRelease();
                lastGrip = false;
                resync = true;
            }
            var from = Current;
            Current = step;
            StepTime = 0f;
            ResetAssistance();
            HintLevel = 0;
            Hovered = null;
            switch (step)
            {
                case Step.Waiting:
                    robot.SetPose(StartPosition(), startRoll);
                    break;
                case Step.Align:
                    AlignIntroElapsed = -1f;
                    alignIntroWait = 0f;
                    if (!l3StartAnnounced)
                    {
                        l3StartAnnounced = true;
                        NarrativeDirector.Play("GND_L3_START");
                    }
                    break;
                case Step.Link:
                    Haptic(VibratePreset.Confirm);
                    Flash = 0.25f;
                    FlashColor = EvaPalette.Info;
                    Say(Local("备用天线正在转动校准 · 等待链路锁定"), EvaPalette.Info);
                    break;
                case Step.Complete:
                    sounds.Hum();
                    evaSounds.Chime();
                    NarrativeDirector.Play("SYS_L3_DONE", interrupt: true);
                    if (RestartPlaytest == null && Completed == null)
                        Say(Application.CanStreamedLevelBeLoaded("Level4Docking") ? Local("舱外维修完成 · Enter 前往对接舱") : Local("舱外维修完成 · 按 R 重新开始"), EvaPalette.Good);
                    break;
            }
            SignalBars = step switch
            {
                <= Step.Knobs => 1,
                <= Step.Module => 2,
                <= Step.Ring => 3,
                Step.Antenna => 4,
                _ => 5,
            };
            Debug.Log($"[L3] 步骤 {from} → {step}");
            if ((from >= Step.Complete) != (step >= Step.Complete)) SendScreen();
            else SendStatus();
            if (step == Step.Complete && from != step) Completed?.Invoke();
        }

        private void UpdateHints()
        {
            var level = StepTime >= hintSkipAt ? 3 : StepTime >= hintActionAt ? 2 : StepTime >= hintTextAt ? 1 : 0;
            if (Current is Step.Waiting or Step.ArmCalibrate or Step.Link or Step.Complete) level = 0;
            if (level == HintLevel) return;
            HintLevel = level;
            if (level > 0) Debug.Log($"[L3] {Current} 第 {level} 级提示（{StepTime:0} 秒）");
        }

        /// <summary>跳过当前步骤（工作人员快捷键 K）</summary>
        public void SkipStep()
        {
            if (Held != null) Release();
            Debug.Log($"[L3] 工作人员跳过 {Current}");
            robot.SetPose(Current is Step.Waiting ? robot.Position : Vector2.zero, Current is Step.Waiting ? robot.Roll : 0f);
            switch (Current)
            {
                case Step.Waiting:
                    Enter(Step.Align);
                    break;
                case Step.Align:
                    Enter(Step.ArmCalibrate);
                    break;
                case Step.ArmCalibrate:
                    if (!Input.Ready) SelectArmSource(ArmInputRouter.InputSource.KeyboardMouse);
                    Enter(Step.Knobs);
                    break;
                case Step.Knobs:
                    foreach (var k in knobs) k.Complete();
                    Enter(Step.Cover);
                    break;
                case Step.Cover:
                    cover.Complete();
                    Enter(Step.Module);
                    break;
                case Step.Module:
                    module.Complete();
                    Enter(Step.Baffle);
                    break;
                case Step.Baffle:
                    baffle.Complete();
                    Enter(Step.Ring);
                    break;
                case Step.Ring:
                    ring.Complete();
                    Enter(Step.Antenna);
                    break;
                case Step.Antenna:
                    shaftSlide.Complete();
                    shaftTwist.Complete();
                    Enter(Step.Link);
                    break;
                case Step.Link:
                    Enter(Step.Complete);
                    break;
            }
        }

        public string StageTitle() => Current switch
        {
            Step.Waiting => Local("舱外维修 · 等待终端接入"),
            Step.Align => Local("1 · 出舱与对位"),
            Step.ArmCalibrate => Local("机械臂接入"),
            Step.Knobs => Local("2 · 快拆旋钮"),
            Step.Cover => Local("3 · 检修盖板"),
            Step.Module => Local("4 · 卡歪的模块"),
            Step.Baffle => Local("5 · 弹性挡板"),
            Step.Ring => Local("6 · 展开备用天线"),
            Step.Antenna => Local("7 · 天线主轴卡口"),
            Step.Link => Local("8 · 转动校准与链路锁定"),
            _ => Local("备用天线 · 链路恢复"),
        };

        public string Objective() => Current switch
        {
            Step.Waiting => Local("打开手机终端，接入后拿稳手机"),
            Step.Align => Local("把面板移进画面中央的对位框，并把面板文字转正"),
            Step.ArmCalibrate => Input.Source == ArmInputRouter.InputSource.Hand ? Local("举起右手，保持不动 1 秒") : Local("机械臂接入中"),
            Step.Knobs => string.Format(Local("拧开盖板上的两颗快拆旋钮 · {0}/{1}"), knobs.Count(k => k.Done), knobs.Length),
            Step.Cover => Local("抓住把手，把检修盖板沿导轨拉到底"),
            Step.Module => Local("把电源滑块推回卡槽，为备用天线区域上电"),
            Step.Baffle => Local("沿弯导轨推住释放挡板，锁定后天线将从舱内伸出"),
            Step.Ring => Local("逆时针转锁定环一整圈，逐步展开备用天线"),
            Step.Antenna => AntennaTwisting ? Local("逆时针拧转卡口 60°，锁死天线主轴") : Local("把天线主轴沿导轨往左推进卡口"),
            Step.Link => Local("备用天线转动校准 · 信号锁定后恢复清晰画面"),
            _ => Local("与地面的链路已恢复"),
        };

        public string Hint()
        {
            if (HintLevel == 0) return "";
            var action = HintLevel >= 2;
            var text = Current switch
            {
                Step.Align => action ? Local("照着姿态球里的手机虚像摆手机：往哪边倾就往哪边飞，像转方向盘一样转就会翻滚") : Local("倾斜手机平移、绕屏幕转动手机翻滚：把面板移进对位框，再把文字转正"),
                Step.Knobs when Input.Source == ArmInputRouter.InputSource.PhoneTouch => Local("在触摸区按住旋钮，逆时针转手机；松手回位后继续"),
                Step.Knobs when Input.Source == ArmInputRouter.InputSource.KeyboardMouse => Local("用鼠标对准旋钮，按住左键，用滚轮或 Q 拧松"),
                Step.Knobs => action ? Local("握拳逆时针拧 → 张开回位 → 再握拳拧；松手会保留已拧的角度") : Local("张开手对准旋钮，握拳抓住，逆时针拧 90°"),
                Step.Cover => action ? Local("盖板导轨上的箭头就是滑动方向：握住把手往下拉") : Local("对准盖板下沿的把手，握拳往下拉"),
                Step.Module => action ? Local("握住模块、手别动，把手机往左倾：推进器带着机器人和模块一起走") : Local("推不动时，看看被推开的是谁"),
                Step.Baffle => action ? Local("握住挡板、手别动，用推进器带着它沿弯导轨走：先前倾，过弯时慢慢转成左倾，到头后一直顶住（锁扣和终点已高亮）") : Local("挡板会把机器人往回弹：一路都要用推进器顶着，推到头还要保持"),
                Step.Ring => action ? Local("握住锁定环、手别动，逆时针转手机：机器人带着锁定环一起翻滚，转满一圈") : Local("手腕拧不动它，反而把机器人拧歪了"),
                Step.Antenna when !AntennaTwisting => Local("抓住天线主轴的轴套，沿导轨往左推进卡口"),
                Step.Antenna => action ? Local("握住卡口、手别动，逆时针转手机：机器人带着卡口一起转") : Local("手腕拧不动卡口，反而把机器人拧歪了"),
                _ => "",
            };
            return text;
        }

        // ---------------------------------------------------------------------
        // 手机虚像、信号、高亮、机械爪
        // ---------------------------------------------------------------------

        private void UpdateGhost()
        {
            GhostVisible = false;
            GhostDemo = false;
            GhostTilt = Vector2.zero;
            GhostSpin = 0f;
            if (Paused) return;
            if (Current == Step.Align)
            {
                // 虚像同时示范平移和翻滚：朝面板倾，朝文字摆正的方向转（已经到位的那一项不示范）
                GhostVisible = true;
                GhostDemo = HintLevel >= 2;
                if (!PanelCentered) GhostTilt = robot.ToLocal(Vector2.zero).normalized * 15f;
                if (Mathf.Abs(robot.RollWrapped) > EffectiveAlignRoll) GhostSpin = 20f * Mathf.Sign(Mathf.DeltaAngle(robot.Roll, 0f));
                return;
            }
            if (HintLevel < 2) return;
            switch (Current)
            {
                case Step.Module:
                    GhostVisible = GhostDemo = true;
                    GhostTilt = EvaRobot.RotCW(module.SlideDirection, -robot.Roll) * 15f;
                    break;
                case Step.Baffle:
                    GhostVisible = GhostDemo = true;
                    // 弯导轨：虚像朝挡板当前的前进方向倾，随进度从前倾转到左倾
                    GhostTilt = EvaRobot.RotCW(baffle.SlideDirection, -robot.Roll) * 15f;
                    break;
                case Step.Ring:
                    GhostVisible = GhostDemo = true;
                    GhostSpin = 20f * ring.WorkSign;
                    break;
                case Step.Antenna when AntennaTwisting:
                    GhostVisible = GhostDemo = true;
                    GhostSpin = 20f * shaftTwist.WorkSign;
                    break;
            }
        }

        private void UpdateSignal(float dt)
        {
            var ready=antennaPresentation!=null?antennaPresentation.LinkReady:Current>=Step.Link;
            SignalBars=ready?5:1;
            var target=ready ? 0f : module.Done ? .4f : .55f;
            Noise = Mathf.MoveTowards(Noise, target, dt * (Current == Step.Link ? 0.25f : 0.5f));
        }

        private void UpdateHighlights()
        {
            var pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 6f);
            // 阶段 2–7 待操作结构的闪烁高亮曲线（0.08..1.0，约 1 秒一闪，与悬停常亮区分开）
            var wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6.5f);
            var flash = 0.08f + 0.92f * wave * wave;
            // 天线主轴的滑动和拧转共用一个把手与套筒：先全部归零，再依次叠加待操作闪烁、对准常亮、抓住常亮
            foreach (var s in All)
            {
                s.Highlight(Color.black);
                s.SetLampFlash(0f);
            }
            if (Current is >= Step.Knobs and <= Step.Antenna)
            {
                foreach (var s in ActiveTargets())
                {
                    if (s == Held || s == Hovered) continue;
                    s.Highlight(EvaPalette.Prompt * (2.1f * flash), EvaPalette.Prompt, 0.72f * flash);
                    s.SetLampFlash(flash);
                }
            }
            if (Hovered != null) Hovered.Highlight(EvaPalette.Hover * 1.6f, EvaPalette.Hover, 0.35f);
            if (Held != null) Held.Highlight(EvaPalette.Grip * 1.6f);
            if (baffleHintRenderers == null) return;
            var hint = Current == Step.Baffle && HintLevel >= 2;
            foreach (var r in baffleHintRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor("_EmissionColor", hint ? EvaPalette.Good * (1.5f * pulse) : Color.black);
                r.SetPropertyBlock(block);
            }
        }

        private void UpdateGripper()
        {
            if (gripper == null) return;
            var visible = ArmVisible && !Paused;
            if (gripper.gameObject.activeSelf != visible) gripper.gameObject.SetActive(visible);
            if (armBeam != null && armBeam.gameObject.activeSelf != visible) armBeam.gameObject.SetActive(visible);
            if (!visible) return;
            Vector3 point;
            float angle;
            if (Held != null)
            {
                var g = Held.GripPoint;
                point = new Vector3(g.x, g.y, Held.frontZ);
                angle = Held.kind == EvaStructure.Kind.Rotate ? Held.AngleCW + gripAngle : gripAngle;
            }
            else
            {
                var target = Current is >= Step.Knobs and <= Step.Antenna ? HandTarget : robot.ToWorld(new Vector2(0.55f, -0.45f));
                point = new Vector3(target.x, target.y, Hovered != null ? Hovered.frontZ : -0.45f);
                angle = robot.Roll + Input.RollDegrees;
            }
            var blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime / 0.045f);
            gripper.position = Vector3.Lerp(gripper.position, point, blend);
            gripper.rotation = Quaternion.Euler(0f, 0f, -angle);
            fingers = Mathf.MoveTowards(fingers, Held != null || Input.Grabbing ? 0f : 1f, Time.unscaledDeltaTime * 10f);
            var gap = Mathf.Lerp(0.05f, 0.11f, fingers);
            if (leftJaw != null) leftJaw.localPosition = new Vector3(-gap, 0f, 0.06f);
            if (rightJaw != null) rightJaw.localPosition = new Vector3(gap, 0f, 0.06f);
            if (armBeam == null || shoulder == null) return;
            var from = shoulder.position;
            var to = gripper.position - gripper.forward * 0.12f;
            var span = to - from;
            armBeam.position = (from + to) * 0.5f;
            armBeam.rotation = Quaternion.FromToRotation(Vector3.up, span.normalized);
            armBeam.localScale = new Vector3(0.045f, span.magnitude * 0.5f, 0.045f);
        }

        private void Burst(Vector2 at, int count)
        {
            if (sparks == null) return;
            sparks.transform.position = new Vector3(at.x, at.y, -0.15f);
            sparks.Emit(count);
        }

        // ---------------------------------------------------------------------
        // 手机、暂停、按键
        // ---------------------------------------------------------------------

        private void UpdatePause()
        {
            var phoneLost = phoneEverOnline && (!Terminal.IsOnline || Terminal.Instance.PhoneInBackground);
            var active = Current is not (Step.Waiting or Step.Complete);
            var pause = phoneLost && active && thrusters.ActiveSource != EvaThrusters.Source.Keyboard;
            if (pause == Paused) return;
            Paused = pause;
            Time.timeScale = pause ? 0f : 1f;
            Debug.Log(pause ? "[L3] 终端离线 / 后台，暂停" : "[L3] 终端恢复，继续");
        }

        private void HandleKeys()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (Current == Step.Complete && RestartPlaytest != null && k.enterKey.wasPressedThisFrame)
            {
                RestartPlaytest();
                return;
            }
            if (k.tabKey.wasPressedThisFrame) SelectArmSource(Input.Source switch
            {
                ArmInputRouter.InputSource.Hand => ArmInputRouter.InputSource.KeyboardMouse,
                ArmInputRouter.InputSource.KeyboardMouse => ArmInputRouter.InputSource.PhoneTouch,
                _ => ArmInputRouter.InputSource.Hand
            });
            if (k.rKey.wasPressedThisFrame) ResetLevel();
            if (Current == Step.Complete && k.enterKey.wasPressedThisFrame &&
                Application.CanStreamedLevelBeLoaded("Level4Docking"))
            {
                Terminal.Instance?.KeepForNextScene();
                UnityEngine.SceneManagement.SceneManager.LoadScene("Level4Docking");
            }
            if (k.cKey.wasPressedThisFrame)
            {
                if (k.shiftKey.isPressed) RecalibrateArm();
                else Recalibrate(Local("键盘 C"));
            }
            if (k.kKey.wasPressedThisFrame && (HintLevel >= 3 || k.shiftKey.isPressed)) SkipStep();
        }

        public void Recalibrate(string source)
        {
            Debug.Log($"[L3] 重新校准推进器中立姿态（{source}）");
            thrusters.Calibrate();
        }

        public void RecalibrateArm()
        {
            if (Held != null) Release();
            Input.Recalibrate();
            resync = true;
            Say(Local("机械臂重新校准：举起右手保持不动"), EvaPalette.Info);
        }

        public void SelectArmSource(ArmInputRouter.InputSource source) => Input.SelectSource(source);

        private void OnSourceChanged()
        {
            if (Held != null) Release();
            lastGrip = false;
            resync = true;
            thrusters.KeyboardTakeover = Input.Source == ArmInputRouter.InputSource.KeyboardMouse;
            SendScreen();
        }

        private void OnConnected()
        {
            phoneEverOnline = true;
            thrusters.Calibrate();
            SendScreen();
        }

        private void OnThrustersCalibrated()
        {
            if (calibratedOnce) Say(Local("推进器已重新校准：现在的握持姿势就是「不推进」"), EvaPalette.Info);
            calibratedOnce = true;
        }

        private void OnPhoneInput(InputData input)
        {
            if (input.Widget == CalibrateWidget && input.IsPress) Recalibrate(Local("手机按钮"));
        }

        private void SendScreen()
        {
            sentStatus = PhoneStatus();
            sentLed = ThrustLed();
            var widgets = new List<Widget>
            {
                Widget.Text("status", Local("状态"), sentStatus, span: 3),
                Widget.Button(CalibrateWidget, Local("重新校准")),
                Widget.Led("thrust", Local("姿态推进器"), sentLed, span: 4),
            };
            var touch = Input.Source == ArmInputRouter.InputSource.PhoneTouch;
            if (touch) widgets.Add(new Widget { Id = "arm-pad", Type = "pad", Label = Local("按住抓取 · 滑动定位"), Span = 4 });
            Terminal.Screen(new ScreenData
            {
                Id = "eva",
                Theme = Current >= Step.Complete ? Theme.Normal : Theme.Alert,
                Widgets = widgets,
            });
        }

        private void SendStatus()
        {
            sentStatus = PhoneStatus();
            sentLed = ThrustLed();
            Terminal.Set(new Dictionary<string, object> { ["status"] = sentStatus, ["thrust"] = sentLed });
        }

        private void SendStatusIfChanged()
        {
            if (!Terminal.IsOnline || Time.unscaledTime < statusCheckAt) return;
            statusCheckAt = Time.unscaledTime + 0.2f;
            if (PhoneStatus() != sentStatus || ThrustLed() != sentLed) SendStatus();
        }

        private string PhoneStatus()
        {
            if (Current == Step.Waiting) return Local("保持手机不动");
            if (Current >= Step.Complete) return Local("备用天线链路已恢复");
            if (Current == Step.Link) return Local("备用天线转动校准中");
            return Current switch
            {
                Step.Align => Local("倾斜平移 · 转动翻滚"),
                Step.ArmCalibrate => Local("举起右手校准机械臂"),
                _ => Local("推进器在线"),
            };
        }

        private string ThrustLed() => thrusters.Ready ? "ok" : "off";

        private void Haptic(string preset)
        {
            HapticEvents++;
            Terminal.Vibrate(preset);
        }

        public void Say(string message, Color color)
        {
            Toast = message;
            ToastColor = color;
            toastUntil = Time.unscaledTime + 3.2f;
        }

        private Vector2 ScreenToWork(Vector2 screen)
        {
            var ray = viewCamera.ScreenPointToRay(screen);
            if (!new Plane(Vector3.forward, Vector3.zero).Raycast(ray, out var d)) return Input.Position;
            var local = robot.ToLocal(ray.GetPoint(d));
            return new Vector2(Mathf.InverseLerp(-workHalfSize.x, workHalfSize.x, local.x), Mathf.InverseLerp(workHalfSize.y, -workHalfSize.y, local.y));
        }

        /// <summary>面板平面上的点 → 手在活动框里的 0–1 位置（自动测试瞄准用）</summary>
        public Vector2 HandFor(Vector2 world)
        {
            var local = robot.ToLocal(world);
            return new Vector2(Mathf.InverseLerp(-workHalfSize.x, workHalfSize.x, local.x), Mathf.InverseLerp(workHalfSize.y, -workHalfSize.y, local.y));
        }

        // ---------------------------------------------------------------------
        // 自动测试
        // ---------------------------------------------------------------------

        private void WriteState()
        {
            if (string.IsNullOrEmpty(StateFile) || Time.unscaledTime - stateWrittenAt < 0.1f) return;
            stateWrittenAt = Time.unscaledTime;
            try
            {
                var temp = StateFile + ".tmp";
                File.WriteAllText(temp, JsonConvert.SerializeObject(VerificationState()));
                if (File.Exists(StateFile)) File.Replace(temp, StateFile, null);
                else File.Move(temp, StateFile);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public object VerificationState()
        {
            var view = robot.ToLocal(Vector2.zero);
            return new
            {
                time = Time.unscaledTime,
                step = Current.ToString(),
                stepTime = StepTime,
                hint = HintLevel,
                paused = Paused,
                panelCentered = PanelCentered,
                antennaTwisting = AntennaTwisting,
                robot = new { x = robot.Position.x, y = robot.Position.y, roll = robot.RollWrapped, vx = robot.Velocity.x, vy = robot.Velocity.y, rate = robot.RollRate },
                armReach = ArmReach,
                armStretched = ArmStretched,
                slack = new { radius = slackRadius, length = slackMove.magnitude, twistSpeed, settling = Time.unscaledTime < settleUntil, glitch = Time.unscaledTime < glitchUntil },
                gripLocal = Held == null ? null : new[] { robot.ToLocal(Held.GripPoint).x, robot.ToLocal(Held.GripPoint).y },
                view = new[] { view.x, view.y },
                thrusters = new
                {
                    source = thrusters.ActiveSource.ToString(), ready = thrusters.Ready,
                    calibrated = thrusters.PhoneCalibrated, tx = thrusters.Translate.x, ty = thrusters.Translate.y, roll = thrusters.Roll,
                    tiltX = thrusters.PhoneTilt.x, tiltY = thrusters.PhoneTilt.y, spin = thrusters.PhoneSpin,
                },
                arm = new
                {
                    source = Input.Source.ToString(), ready = Input.Ready, grabbing = Input.Grabbing, tracking = Input.Tracking,
                    x = Input.Position.x, y = Input.Position.y, roll = Input.RollDegrees,
                },
                held = Held == null ? null : Held.name,
                hovered = Hovered == null ? null : Hovered.name,
                prompted = (Current is >= Step.Knobs and <= Step.Antenna
                    ? ActiveTargets().Where(s => s != Held && s != Hovered).Select(s => s.name)
                    : Array.Empty<string>()).ToArray(),
                carry = Carry,
                strain = Strain,
                elasticHeld = ElasticHeld,
                structures = All.Select(s =>
                {
                    var target = HandFor(s.GripPoint);
                    var dir = s.SlideDirection;
                    return new { id = s.name, name = s.displayName, weight = s.weight.ToString(), progress = s.Progress, travel = s.travel, done = s.Done, springing = s.Springing, target = new[] { target.x, target.y }, dir = new[] { dir.x, dir.y } };
                }).ToArray(),
                ghost = GhostVisible,
                signal = SignalBars,
                haptics = HapticEvents,
                phone = Terminal.IsOnline,
                code = Terminal.Instance == null ? null : Terminal.Instance.Code,
            };
        }
    }
}
