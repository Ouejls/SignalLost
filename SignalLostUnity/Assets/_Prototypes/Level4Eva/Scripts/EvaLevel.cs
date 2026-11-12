// 关卡 4「舱外维修：主通信阵列」的流程（依据 docs/关卡设计.md 0、4.1–4.10）。
//
//   等待接入：手机连上并取得中立姿态（或按 WASD 用键盘调试）
//   1 出舱与对位：先只开放平移，把面板移进画面中央的对位框（进框吸附）；再开放翻滚，把面板文字转正（差 < 5° 吸附）
//   机械臂接入：举起右手保持不动（手势校准；键鼠调试时直接通过）
//   2 快拆旋钮（轻·旋转）→ 3 检修盖板（轻·滑动）→ 4 卡歪的模块（重·滑动）→ 5 弹性挡板（弹性·持续补偿）
//   （弹性挡板的导轨拐 90° 弯，支撑方向要跟着转）→ 6 锁定环（重·旋转）→ 7 天线主轴卡口（轻·滑入 + 偏心的重·旋转，翻滚和平移一起补偿）→ 8 恢复链接
//
// 补偿模型（4.3）：重的东西靠推进器搬。抓住重 / 弹性结构后，推进器推动机器人，手相对身子不动，结构就跟着身子
//   沿导轨（或绕转轴）走，其他方向被结构挡住；转轴偏离重心时机器人要绕着转轴转，翻滚和平移推进都要有，取慢的那个。
//   手自己去推 / 拧重结构推不动，动的是机器人：手每帧的动作量 Δ（滑动：手的位移投影到导轨；旋转：手腕转角）让机器人
//   反向位移 Δ·k（旋转是绕转轴反向转），机器人被推远，机械臂伸得更长。弹性结构一直往回弹：沿导轨的推进要超过
//   springForce 才往前走，不够就连人带结构往回退，松手整段弹回。轻结构照旧跟着手走，抓着时机器人被它固定住。
// 自由飞行（4.2、4.5）：对位之后，不抓东西时推进器照常推动机器人：倾斜 → 平移速度，绕屏幕转动 → 翻滚角速度
//   （上限较低）；手机回到中立就自动阻尼停住。抓着结构时按补偿模型走。
// 可达范围（4.5）：机械臂从机器人中轴最多够到 reachLimit 远（面板平面里量到抓取点）。够不着的结构抓不到，要先飞近；
//   抓着的结构跑到够不着（手自己推重结构，把机器人推远了）就脱手。翻滚不设上限。脱手后不自动回正、也没有归零闸门：
//   机器人留在被推开的位置，玩家自己飞回来；手势要先张开再握拳才算重新抓取（边沿触发）。
// 键盘：R 重置整关，C 重新校准手机中立姿态（Shift+C 重新校准手势），K 跳过（Shift+K 不等 60 秒），
//   WASD / 方向键 + Z X 代替手机，F1 网络调试。

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using SignalLost.Core.Arm;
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

        [Header("场景引用")]
        public EvaRobot robot;
        public EvaThrusters thrusters;
        public Camera viewCamera;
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

        [Header("补偿模型（4.3、4.8）")]
        [Tooltip("弹性结构的回弹力（推进满量程的比例）：沿导轨的推进要超过它，结构才往前走")]
        [Range(0.05f, 1f)] public float springForce = 0.5f;
        [Tooltip("反作用系数 k：手自己去推重结构时，机器人被反推的比例")]
        public float reaction = 1f;
        [Tooltip("弹性挡板在终点区保持多久（秒）锁扣扣上")]
        public float elasticHold = 2f;
        [Tooltip("机械臂可达半径（米）：面板平面里从机器人中轴量到抓取点。这之外的结构抓不到，抓着的结构跑到这之外就脱手")]
        public float reachLimit = 1.2f;

        [Header("分级提示（秒，从当前步骤开始计时）")]
        public float hintTextAt = 15f;
        public float hintActionAt = 30f;
        public float hintSkipAt = 60f;

        public Step Current { get; private set; }
        public float StepTime { get; private set; }
        /// <summary>0 无提示，1 文字，2 动作示意，3 可跳过</summary>
        public int HintLevel { get; private set; }
        public bool Paused { get; private set; }
        /// <summary>对位：平移已经吸附，正在调翻滚</summary>
        public bool AlignTranslated { get; private set; }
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
        /// <summary>结构的抓取点在不在机械臂够得着的范围里（相对机器人现在的位置）</summary>
        public bool InReach(EvaStructure s) => s != null && Vector2.Distance(s.GripPoint, robot.Position) <= reachLimit;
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
        private bool lastGrip, phoneEverOnline, calibratedOnce, alignDone, resync = true;
        private Vector2 handLocal, lastHandLocal;
        private float lastRoll, gripAngle, fingers;
        private float toastUntil, stateWrittenAt, statusCheckAt, lastStrainToast = -10f, lastReachToast = -10f;
        private string sentStatus, sentLed;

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
            robot.Arrived += OnRobotArrived;
            if (Input != null) Input.SourceChanged += OnSourceChanged;
        }

        private void OnDisable()
        {
            Terminal.Connected -= OnConnected;
            Terminal.InputReceived -= OnPhoneInput;
            thrusters.CalibratedNeutral -= OnThrustersCalibrated;
            robot.Arrived -= OnRobotArrived;
            if (Input != null) Input.SourceChanged -= OnSourceChanged;
            Time.timeScale = 1f;
            Terminal.StopVibration();
        }

        private void Start() => ResetLevel();

        /// <summary>重置整关（开发版快捷键 R）</summary>
        public void ResetLevel()
        {
            Held = Hovered = null;
            lastGrip = false;
            resync = true;
            Paused = false;
            Time.timeScale = 1f;
            Toast = null;
            Flash = 0f;
            HapticEvents = 0;
            Strain = 0f;
            AlignTranslated = false;
            alignDone = false;
            calibratedOnce = false;
            foreach (var s in All) s.ResetStructure();
            thrusters.Calibrate();
            Terminal.StopVibration();
            if (sparks != null) sparks.Clear();
            Enter(Step.Waiting);
            Debug.Log("[L4] 关卡重置");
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
                    if (StepTime >= 3.2f) Enter(Step.Complete);
                    break;
            }
            // 自由飞行：对位之后不抓东西时推进器推动机器人；抓住结构时被结构撑住，推进器只提供支撑（Drive）
            if (Current is >= Step.ArmCalibrate and <= Step.Antenna && Held == null) robot.Fly(thrusters.Translate, thrusters.Roll, true, true, dt);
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
            if (robot.Moving || alignDone) return;
            if (!AlignTranslated)
            {
                robot.Fly(thrusters.Translate, 0f, true, false, dt);
                if (robot.ToLocal(Vector2.zero).magnitude > alignRadius) return;
                AlignTranslated = true;
                robot.MoveTo(Vector2.zero, robot.Roll, 0.45f);
                StepTime = 0f;
                HintLevel = 0;
                Haptic(VibratePreset.Tick);
                sounds.Clack(0.5f);
                evaSounds.Lock();
                Say("面板已进入对位框 · 位置锁定。转动手机翻滚，把面板文字摆正", EvaPalette.Good);
                Debug.Log("[L4] 对位：平移吸附");
                SendStatus();
            }
            else
            {
                robot.Fly(Vector2.zero, thrusters.Roll, false, true, dt);
                if (Mathf.Abs(robot.RollWrapped) > alignRoll) return;
                alignDone = true;
                robot.MoveTo(Vector2.zero, 0f, 0.35f);
                Haptic(VibratePreset.Tick);
                sounds.Clack(0.6f);
                evaSounds.Lock();
                Say("对位完成 · 之后手机放平，机器人就悬停在原地", EvaPalette.Good);
                Debug.Log("[L4] 对位：翻滚吸附");
            }
        }

        private void OnRobotArrived()
        {
            if (Current == Step.Align && alignDone) Enter(Step.ArmCalibrate);
        }

        // ---------------------------------------------------------------------
        // 机械臂与补偿模型
        // ---------------------------------------------------------------------

        private void UpdateArm(float dt)
        {
            handLocal = new Vector2(Mathf.Lerp(-workHalfSize.x, workHalfSize.x, Input.Position.x), Mathf.Lerp(workHalfSize.y, -workHalfSize.y, Input.Position.y));
            HandTarget = robot.ToWorld(handLocal);
            var grip = Input.Grabbing && Input.Ready;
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
                if (grip && !lastGrip && Hovered != null)
                {
                    if (InReach(Hovered)) Grab(Hovered);
                    else if (Time.unscaledTime - lastReachToast > 2.5f)
                    {
                        lastReachToast = Time.unscaledTime;
                        Say("够不着 · 先用推进器飞近一点", EvaPalette.Warn);
                    }
                }
            }
            else if (!grip) Release();
            else Drive(dt);
            lastGrip = grip;
            lastHandLocal = handLocal;
            lastRoll = Input.RollDegrees;
        }

        private IEnumerable<EvaStructure> Grabbable()
        {
            switch (Current)
            {
                case Step.Knobs:
                    foreach (var k in knobs) if (!k.Done) yield return k;
                    break;
                case Step.Cover: if (!cover.Done) yield return cover; break;
                case Step.Module: if (!module.Done) yield return module; break;
                case Step.Baffle: if (!baffle.Done && !baffle.Springing) yield return baffle; break;
                case Step.Ring: if (!ring.Done) yield return ring; break;
                case Step.Antenna:
                    if (!shaftSlide.Done) yield return shaftSlide;
                    else if (!shaftTwist.Done) yield return shaftTwist;
                    break;
            }
        }

        private EvaStructure FindStructure(Vector2 point)
        {
            EvaStructure best = null;
            var bestDistance = float.PositiveInfinity;
            foreach (var s in Grabbable())
            {
                var d = Vector2.Distance(point, s.GripPoint);
                if (d > s.pickRadius || d >= bestDistance) continue;
                best = s;
                bestDistance = d;
            }
            return best;
        }

        private void Grab(EvaStructure s)
        {
            Held = s;
            Hovered = null;
            lastHandLocal = handLocal;
            lastRoll = Input.RollDegrees;
            ElasticHeld = 0f;
            Strain = 0f;
            // 抓住以后机器人和结构连在一起：停下自由飞行
            robot.Halt();
            gripAngle = robot.Roll + Input.RollDegrees - s.AngleCW;
            Haptic(VibratePreset.Tick);
            sounds.Clack(0.3f);
            Debug.Log($"[L4] 抓住 {s.displayName}（{s.weight}）");
        }

        /// <summary>抓住结构时每帧（4.3）：轻结构跟着手走；重 / 弹性结构由推进器带着机器人和结构一起走，手自己推只会把机器人推开</summary>
        private void Drive(float dt)
        {
            var s = Held;
            // 手相对身子的动作量 Δ：滑动是手的位移投影到导轨（米），旋转是手腕转角（度，顺时针为正）。
            // 关掉手腕扭转时，轻的旋转结构抓住即自动拧；重结构靠推进器，不自动拧
            var delta = s.kind == EvaStructure.Kind.Slide
                ? Vector2.Dot(EvaRobot.RotCW(handLocal - lastHandLocal, robot.Roll), s.SlideDirection)
                : Input.TwistEnabled ? Mathf.DeltaAngle(lastRoll, Input.RollDegrees) : s.IsHeavy ? 0f : twistAssistRate * dt * s.WorkSign;
            if (!s.IsHeavy)
            {
                // 进度：滑动是米，旋转是朝工作方向转过的度数
                s.Advance(s.kind == EvaStructure.Kind.Rotate ? delta * s.WorkSign : delta);
                Carry = 0f;
            }
            else
            {
                CarryWithThrusters(s, dt);
                PushedByHand(s, delta, dt);
            }
            if (CheckLimits()) return;

            if (s.weight == EvaStructure.Weight.Elastic)
            {
                ElasticHeld = s.AtEnd ? ElasticHeld + dt : 0f;
                if (ElasticHeld >= elasticHold) Finish(s);
            }
            else if (s.Progress >= s.travel - s.endZone) Finish(s);
        }

        /// <summary>重 / 弹性结构：推进器推动机器人，手相对身子不动，结构跟着身子沿导轨（或绕转轴）走；别的方向被结构挡住</summary>
        private void CarryWithThrusters(EvaStructure s, float dt)
        {
            if (dt <= 0f) return;
            if (s.kind == EvaStructure.Kind.Slide)
            {
                var tangent = s.SlideDirection;
                var local = EvaRobot.RotCW(tangent, -robot.Roll);
                var command = thrusters.Translate;
                // 弹性结构一直往回弹：相当于沿导轨反方向多了一份推进
                if (s.weight == EvaStructure.Weight.Elastic) command -= local * springForce;
                robot.Steer(command, 0f, dt);
                // 手相对身子不动：机器人跟着抓取点走（弯导轨上把手会跟着滑块转，不能只按滑块中心的位移算）
                var before = s.GripPoint;
                s.Advance(Vector2.Dot(robot.Velocity, local) * dt);
                var shift = s.GripPoint - before;
                robot.Displace(shift);
                robot.SetVelocity(EvaRobot.RotCW(shift / dt, -robot.Roll), 0f);
                Carry = Mathf.Clamp(Vector2.Dot(command, local), -1f, 1f);
                return;
            }
            robot.Steer(thrusters.Translate, thrusters.Roll, dt);
            // 绕转轴顺时针转的角速度（度/秒）：转轴在重心上时只靠翻滚推进
            var rate = robot.RollRate;
            var arm = robot.Position - s.Pivot;
            if (s.lateral && arm.magnitude > 0.05f)
            {
                // 转轴偏离重心：机器人要绕着转轴转，翻滚和沿圆周的平移都要有，取两者里慢的那个（4.4 步骤 7）
                var orbit = Vector2.Dot(EvaRobot.RotCW(robot.Velocity, robot.Roll), EvaRobot.RotCW(arm, 90f).normalized) / arm.magnitude * Mathf.Rad2Deg;
                rate = Mathf.Sign(rate) == Mathf.Sign(orbit) ? Mathf.Sign(rate) * Mathf.Min(Mathf.Abs(rate), Mathf.Abs(orbit)) : 0f;
            }
            var turned = s.Advance(rate * s.WorkSign * dt) * s.WorkSign;
            robot.RotateAbout(s.Pivot, turned);
            var actual = turned / dt;
            var orbitVelocity = EvaRobot.RotCW(robot.Position - s.Pivot, 90f) * (actual * Mathf.Deg2Rad);
            robot.SetVelocity(EvaRobot.RotCW(orbitVelocity, -robot.Roll), actual);
            Carry = Mathf.Clamp(rate * s.WorkSign / Mathf.Max(1f, robot.maxRollRate), -1f, 1f);
        }

        /// <summary>手自己去推 / 拧重结构：推不动，机器人反向位移 Δ·k（旋转是绕转轴反向转），机械臂随之伸长</summary>
        private void PushedByHand(EvaStructure s, float delta, float dt)
        {
            if (Mathf.Abs(delta) < 1e-6f) return;
            if (s.kind == EvaStructure.Kind.Slide) robot.Displace(-s.SlideDirection * delta * reaction);
            else robot.RotateAbout(s.Pivot, -delta * reaction);
            var pushed = s.kind == EvaStructure.Kind.Slide ? Mathf.Abs(delta) / 0.2f : Mathf.Abs(delta) / 45f;
            Strain = Mathf.Max(Strain, Mathf.Clamp01(pushed / Mathf.Max(dt, 1e-4f)));
            StrainToast(s);
        }

        private void StrainToast(EvaStructure s)
        {
            if (Strain < 0.35f || Time.unscaledTime - lastStrainToast < 5f) return;
            lastStrainToast = Time.unscaledTime;
            var what = s == module ? "模块纹丝不动 · 被推开的是机器人自己"
                : s == baffle ? "手推不动挡板 · 被推开的是机器人自己"
                : s == ring ? "锁定环拧不动 · 机器人反而被拧歪了"
                : s == shaftTwist ? "卡口拧不动 · 机器人被拧歪，还往一边漂"
                : "结构没动 · 机器人被推开了";
            Say(what, EvaPalette.Warn);
        }

        /// <summary>抓住结构时的上限（4.5）：抓取点跑到机械臂够不着的地方（相对机器人现在的位置）就脱手，返回 true；翻滚不设上限</summary>
        private bool CheckLimits()
        {
            if (InReach(Held)) return false;
            ForcedRelease("被推出了机械臂够得着的范围 · 机械臂脱手 · 倾斜手机飞回来");
            return true;
        }

        /// <summary>玩家自己张开手</summary>
        private void Release()
        {
            var s = LetGo();
            Debug.Log($"[L4] 松开 {s.displayName}（进度 {s.Progress:0.###}/{s.travel}）");
            if (s.weight == EvaStructure.Weight.Elastic && !s.Done)
            {
                s.SpringBack(0.35f);
                evaSounds.Boing();
                Say("一松手，挡板就弹回去了", EvaPalette.Warn);
            }
        }

        /// <summary>超过上限：脱手、晃动；不回正，机器人留在被推开的位置</summary>
        private void ForcedRelease(string reason)
        {
            var reach = ArmReach;
            var s = LetGo();
            Input.RequireRelease();
            if (s.weight == EvaStructure.Weight.Elastic && !s.Done)
            {
                s.SpringBack(0.35f);
                evaSounds.Boing();
            }
            Burst(s.GripPoint, 24);
            robot.Kick(1f);
            Haptic(VibratePreset.Impact);
            sounds.Clank(0.9f);
            Flash = 0.4f;
            FlashColor = EvaPalette.Bad;
            Say(reason, EvaPalette.Bad);
            Debug.Log($"[L4] 脱手：{reason}（机械臂伸出 {reach:0.00} m，翻滚 {robot.RollWrapped:0.0}°）");
        }

        /// <summary>放开当前抓着的结构（张手、脱手、到位都走这里）</summary>
        private EvaStructure LetGo()
        {
            var s = Held;
            Held = null;
            Carry = 0f;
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
            Debug.Log($"[L4] {s.displayName} 到位");
            switch (Current)
            {
                case Step.Knobs:
                    var left = knobs.Count(k => !k.Done);
                    if (left > 0)
                    {
                        Haptic(VibratePreset.Tick);
                        Say($"{s.displayName} 已拧开 · 还剩 {left} 颗", EvaPalette.Info);
                    }
                    else
                    {
                        Haptic(VibratePreset.Confirm);
                        Say("快拆旋钮都拧开了 · 盖板解锁", EvaPalette.Good);
                        Enter(Step.Cover);
                    }
                    break;
                case Step.Cover:
                    Haptic(VibratePreset.Confirm);
                    Say("盖板已拉开 · 露出被撞歪的模块", EvaPalette.Good);
                    Enter(Step.Module);
                    break;
                case Step.Module:
                    Haptic(VibratePreset.Confirm);
                    Say("模块已推回卡槽", EvaPalette.Good);
                    Enter(Step.Baffle);
                    break;
                case Step.Baffle:
                    Haptic(VibratePreset.Confirm);
                    Say("锁扣扣上 · 挡板固定", EvaPalette.Good);
                    Enter(Step.Ring);
                    break;
                case Step.Ring:
                    Haptic(VibratePreset.Confirm);
                    Say("锁定环转满一圈 · 锁死", EvaPalette.Good);
                    Enter(Step.Antenna);
                    break;
                case Step.Antenna when s == shaftSlide:
                    Haptic(VibratePreset.Tick);
                    Say("天线主轴已进卡口 · 逆时针拧转锁死", EvaPalette.Info);
                    StepTime = 0f;
                    HintLevel = 0;
                    SendStatus();
                    break;
                case Step.Antenna:
                    Haptic(VibratePreset.Confirm);
                    Say("卡口锁死 · 天线主轴固定", EvaPalette.Good);
                    Enter(Step.Link);
                    break;
            }
        }

        // ---------------------------------------------------------------------
        // 步骤、提示、跳过
        // ---------------------------------------------------------------------

        private void Enter(Step step)
        {
            var from = Current;
            Current = step;
            StepTime = 0f;
            HintLevel = 0;
            Hovered = null;
            switch (step)
            {
                case Step.Waiting:
                    AlignTranslated = false;
                    alignDone = false;
                    robot.SetPose(StartPosition(), startRoll);
                    break;
                case Step.ArmCalibrate:
                    // 在这里才校准手势：之前玩家的右手可能不在摄像头前，提前校准的活动框会偏
                    Input.Recalibrate();
                    lastGrip = false;
                    resync = true;
                    break;
                case Step.Link:
                    sounds.Hum();
                    evaSounds.Chime();
                    Haptic(VibratePreset.Confirm);
                    Flash = 0.25f;
                    FlashColor = EvaPalette.Info;
                    Say("主通信阵列恢复 · 与地面的链路接通", EvaPalette.Good);
                    break;
                case Step.Complete:
                    Say("舱外维修完成 · 按 R 重新开始", EvaPalette.Good);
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
            Debug.Log($"[L4] 步骤 {from} → {step}");
            if ((from >= Step.Link) != (step >= Step.Link)) SendScreen();
            else SendStatus();
        }

        private void UpdateHints()
        {
            var level = StepTime >= hintSkipAt ? 3 : StepTime >= hintActionAt ? 2 : StepTime >= hintTextAt ? 1 : 0;
            if (Current is Step.Waiting or Step.ArmCalibrate or Step.Link or Step.Complete) level = 0;
            if (level == HintLevel) return;
            HintLevel = level;
            if (level > 0) Debug.Log($"[L4] {Current} 第 {level} 级提示（{StepTime:0} 秒）");
        }

        /// <summary>跳过当前步骤（工作人员快捷键 K）</summary>
        public void SkipStep()
        {
            if (Held != null) Release();
            Debug.Log($"[L4] 工作人员跳过 {Current}");
            robot.SetPose(Current is Step.Waiting ? robot.Position : Vector2.zero, Current is Step.Waiting ? robot.Roll : 0f);
            switch (Current)
            {
                case Step.Waiting:
                    Enter(Step.Align);
                    break;
                case Step.Align:
                    AlignTranslated = true;
                    alignDone = true;
                    Enter(Step.ArmCalibrate);
                    break;
                case Step.ArmCalibrate:
                    Say("请先完成手势校准，或在「输入设置」里选键鼠调试", EvaPalette.Warn);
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
            Step.Waiting => "舱外维修 · 等待终端接入",
            Step.Align => "1 · 出舱与对位",
            Step.ArmCalibrate => "机械臂接入",
            Step.Knobs => "2 · 快拆旋钮",
            Step.Cover => "3 · 检修盖板",
            Step.Module => "4 · 卡歪的模块",
            Step.Baffle => "5 · 弹性挡板",
            Step.Ring => "6 · 锁定环",
            Step.Antenna => "7 · 天线主轴卡口",
            Step.Link => "8 · 恢复链接",
            _ => "主通信阵列 · 链路恢复",
        };

        public string Objective() => Current switch
        {
            Step.Waiting => "用 Signal Lost App 接入终端（或按 WASD 用键盘调试）",
            Step.Align => AlignTranslated ? "绕屏幕转动手机让机器人翻滚，把面板文字摆正" : "倾斜手机推进，把面板移进画面中央的对位框",
            Step.ArmCalibrate => Input.Source == ArmInputRouter.InputSource.Hand ? "举起右手，保持不动 1 秒" : "机械臂接入中",
            Step.Knobs => $"拧开盖板上的两颗快拆旋钮 · {knobs.Count(k => k.Done)}/{knobs.Length}",
            Step.Cover => "抓住把手，把检修盖板沿导轨拉到底",
            Step.Module => "把被撞歪的模块推回左侧卡槽",
            Step.Baffle => "沿弯导轨把弹性挡板推到头，保持到锁扣扣上",
            Step.Ring => "握住锁定环，带着它逆时针转一整圈（360°）",
            Step.Antenna => AntennaTwisting ? "逆时针拧转卡口 60°，锁死天线主轴" : "把天线主轴沿导轨往左推进卡口",
            Step.Link => "主通信阵列展开 · 信号恢复中",
            _ => "与地面的链路已恢复",
        };

        public string Hint()
        {
            if (HintLevel == 0) return "";
            var action = HintLevel >= 2;
            var text = Current switch
            {
                Step.Align when !AlignTranslated => action ? "照着左下角的手机虚像倾斜手机：往哪边倾，机器人就往哪边飞" : "前后、左右倾斜手机，推进器带着机器人平移",
                Step.Align => action ? "照着手机虚像转：像转方向盘一样，绕屏幕转动手机" : "绕屏幕法线转动手机，机器人跟着翻滚",
                Step.Knobs => action ? "握拳逆时针拧 → 张开回位 → 再握拳拧；松手会保留已拧的角度" : "张开手对准旋钮，握拳抓住，逆时针拧 90°",
                Step.Cover => action ? "盖板导轨上的箭头就是滑动方向：握住把手往下拉" : "对准盖板下沿的把手，握拳往下拉",
                Step.Module => action ? "握住模块、手别动，把手机往左倾：推进器带着机器人和模块一起走" : "推不动时，看看被推开的是谁",
                Step.Baffle => action ? "握住挡板、手别动，用推进器带着它沿弯导轨走：先前倾，过弯时慢慢转成左倾，到头后一直顶住（锁扣和终点已高亮）" : "挡板会把机器人往回弹：一路都要用推进器顶着，推到头还要保持",
                Step.Ring => action ? "握住锁定环、手别动，逆时针转手机：机器人带着锁定环一起翻滚，转满一圈" : "手腕拧不动它，反而把机器人拧歪了",
                Step.Antenna when !AntennaTwisting => "抓住天线主轴的轴套，沿导轨往左推进卡口",
                Step.Antenna => action ? "卡口在重心下方：握住后逆时针转手机，同时往左倾，机器人才能绕着卡口转（看手机虚像的示范）" : "手腕拧不动卡口：机器人会被拧歪，还会往一边漂",
                _ => "",
            };
            if (HintLevel >= 3) text += "\n<size=19>工作人员可按 K 跳过当前步骤</size>";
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
            if (Current == Step.Align && !robot.Moving && !alignDone)
            {
                GhostVisible = true;
                GhostDemo = HintLevel >= 2;
                if (!AlignTranslated)
                {
                    var view = robot.ToLocal(Vector2.zero);
                    GhostTilt = view.sqrMagnitude > 1e-6f ? view.normalized * 15f : Vector2.zero;
                }
                else GhostSpin = 20f * Mathf.Sign(Mathf.DeltaAngle(robot.Roll, 0f));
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
                    // 依次示范两种补偿：跟着拧的方向转 → 朝平移补偿的方向倾
                    GhostVisible = GhostDemo = true;
                    var lateral = LateralCompensation(shaftTwist);
                    if (Mathf.FloorToInt(StepTime / 2f) % 2 == 0) GhostSpin = 20f * shaftTwist.WorkSign;
                    else GhostTilt = EvaRobot.RotCW(lateral, -robot.Roll) * 15f;
                    break;
            }
        }

        /// <summary>朝工作方向拧这个旋转结构时，平移补偿应该朝哪边（面板平面单位向量）</summary>
        public Vector2 LateralCompensation(EvaStructure s)
        {
            // 反作用让机器人绕转轴往工作方向的反方向转
            var moved = s.Pivot + EvaRobot.RotCW(robot.Position - s.Pivot, -reaction * s.WorkSign) - robot.Position;
            return moved.sqrMagnitude > 1e-12f ? -moved.normalized : Vector2.zero;
        }

        private void UpdateSignal(float dt)
        {
            var target = SignalBars switch { 1 => 0.55f, 2 => 0.4f, 3 => 0.26f, 4 => 0.14f, _ => 0f };
            Noise = Mathf.MoveTowards(Noise, target, dt * (Current == Step.Link ? 0.25f : 0.5f));
        }

        private void UpdateHighlights()
        {
            var pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 6f);
            // 天线主轴的滑动和拧转共用一个把手：先全部熄灭，再点亮对准 / 抓住的那个
            foreach (var s in All) if (s != Held && s != Hovered) s.Highlight(Color.black);
            if (Hovered != null) Hovered.Highlight(EvaPalette.Hover * 1.6f);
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
            Debug.Log(pause ? "[L4] 终端离线 / 后台，暂停" : "[L4] 终端恢复，继续");
        }

        private void HandleKeys()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (k.rKey.wasPressedThisFrame) ResetLevel();
            if (k.cKey.wasPressedThisFrame)
            {
                if (k.shiftKey.isPressed) RecalibrateArm();
                else Recalibrate("键盘 C");
            }
            if (k.kKey.wasPressedThisFrame && (HintLevel >= 3 || k.shiftKey.isPressed)) SkipStep();
        }

        public void Recalibrate(string source)
        {
            Debug.Log($"[L4] 重新校准推进器中立姿态（{source}）");
            thrusters.Calibrate();
        }

        public void RecalibrateArm()
        {
            if (Held != null) Release();
            Input.Recalibrate();
            resync = true;
            Say("机械臂重新校准：举起右手保持不动", EvaPalette.Info);
        }

        public void SelectArmSource(ArmInputRouter.InputSource source) => Input.SelectSource(source);

        private void OnSourceChanged()
        {
            if (Held != null) Release();
            lastGrip = false;
            resync = true;
        }

        private void OnConnected()
        {
            phoneEverOnline = true;
            thrusters.Calibrate();
            SendScreen();
        }

        private void OnThrustersCalibrated()
        {
            if (calibratedOnce) Say("推进器已重新校准：现在的握持姿势就是「不推进」", EvaPalette.Info);
            calibratedOnce = true;
        }

        private void OnPhoneInput(InputData input)
        {
            if (input.Widget == CalibrateWidget && input.IsPress) Recalibrate("手机按钮");
        }

        private void SendScreen()
        {
            sentStatus = PhoneStatus();
            sentLed = ThrustLed();
            Terminal.Screen(new ScreenData
            {
                Id = "eva",
                Theme = Current >= Step.Link ? Theme.Normal : Theme.Alert,
                Widgets = new List<Widget>
                {
                    Widget.Text("status", "状态", sentStatus, span: 3),
                    Widget.Button(CalibrateWidget, "重新校准"),
                    Widget.Led("thrust", "姿态推进器", sentLed, span: 4),
                },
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
            if (Current == Step.Waiting) return "保持手机不动";
            if (Current >= Step.Link) return "链路已恢复";
            return Current switch
            {
                Step.Align => AlignTranslated ? "转动手机：翻滚" : "倾斜手机：平移",
                Step.ArmCalibrate => "举起右手校准机械臂",
                _ => "推进器在线",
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
                alignTranslated = AlignTranslated,
                antennaTwisting = AntennaTwisting,
                robot = new { x = robot.Position.x, y = robot.Position.y, roll = robot.RollWrapped, moving = robot.Moving, vx = robot.Velocity.x, vy = robot.Velocity.y, rate = robot.RollRate },
                armReach = ArmReach,
                reachLimit,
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
                carry = Carry,
                strain = Strain,
                elasticHeld = ElasticHeld,
                structures = All.Select(s =>
                {
                    var target = HandFor(s.GripPoint);
                    var dir = s.SlideDirection;
                    return new { id = s.name, name = s.displayName, weight = s.weight.ToString(), progress = s.Progress, travel = s.travel, done = s.Done, springing = s.Springing, target = new[] { target.x, target.y }, dir = new[] { dir.x, dir.y } };
                }).ToArray(),
                lateral = new[] { LateralCompensation(shaftTwist).x, LateralCompensation(shaftTwist).y },
                ghost = GhostVisible,
                signal = SignalBars,
                haptics = HapticEvents,
                phone = Terminal.IsOnline,
                code = Terminal.Instance == null ? null : Terminal.Instance.Code,
            };
        }
    }
}
