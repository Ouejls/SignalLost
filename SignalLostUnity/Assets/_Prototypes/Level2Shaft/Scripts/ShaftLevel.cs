using static SignalLost.Core.UI.ExhibitLanguage;
// 关卡 2「小规模撞击：竖井接线」的流程（依据 docs/关卡设计.md 0、2.3–2.6）。
//
//   等待接入：手机连上并取得中立姿态（或按 WASD 用键盘调试）后开始
//   1 发现重力：倾斜到 discoverDeflection 以上，再过 discoverDelay 秒进入下一步
//   2 直线摆荡：插座 1（正前方墙上）捕获插头
//     换线路：插头停留 ejectDelay 秒后弹出、回到中央（白模复用同一根电缆）
//   3 转圈：插座 2（被管道挡住，开口朝切线方向）捕获插头
//   4 恢复供电：竖井灯光逐层亮起，然后关卡完成
// 没有失败：插头撞上管道、插座、墙壁只会弹开，继续摆动。
// 提示按步骤计时：15 秒文字提示；30 秒动作提示（直线摆荡：手机按电缆固有周期循环震动；转圈：雷达圆周箭头）；
// 60 秒后工作人员可以按 K 跳过当前步骤。终端断线或切到后台时暂停，重连后重新校准、重发界面。
// 键盘：R 重置整关，C 重新校准，K 跳过（Shift+K 不等 60 秒），WASD / 方向键代替手机倾斜。

using System.Collections.Generic;
using SignalLost.Core.Audio;
using SignalLost.Core.Narrative;
using UnityEngine;
using UnityEngine.InputSystem;
using SignalLost.Prototypes.PhoneTerminal;

namespace SignalLost.Prototypes.Level2Shaft
{
    public sealed class ShaftLevel : MonoBehaviour
    {
        public event System.Action Completed;
        public enum Step
        {
            Waiting,
            Discover,
            Swing,
            Switch,
            Circle,
            PowerUp,
            Done,
        }

        public bool KeyboardTakeover { get => tilt.KeyboardTakeover; set => tilt.KeyboardTakeover = value; }
        public event System.Action<bool> TakeoverChanged;
        [SerializeField] private Material trajectoryMaterial;
        private ShaftTrajectory trajectory;
        private int impacts;
        private float lastImpact;
        private float lastSocketContact = -10f;
        private const float TrajectoryDelay = 22f;

        private const string CalibrateWidget = "calib";

        [Header("场景引用")]
        [SerializeField] private CablePendulum pendulum;
        [SerializeField] private ShaftTilt tilt;
        [SerializeField] private ShaftSocket socket1;
        [SerializeField] private ShaftSocket socket2;
        [SerializeField] private ShaftHud hud;
        [SerializeField] private ShaftLights lights;
        [SerializeField] private ShaftGravityCables gravityCables;
        [SerializeField] private ShaftSounds sounds;
        [SerializeField] private Sparks sparks;

        [Header("步骤")]
        [Tooltip("发现重力：重力偏转达到多少度算「倾斜过了」")]
        [SerializeField, Range(1f, 30f)] private float discoverDeflection = 15f;
        [Tooltip("发现重力：倾斜过之后再等几秒进入直线摆荡")]
        [SerializeField, Min(0f)] private float discoverDelay = 2.5f;
        [Tooltip("插座 1 接通后插头停留几秒再弹出")]
        [SerializeField, Min(0f)] private float ejectDelay = 2f;
        [Tooltip("插头回到中央用几秒")]
        [SerializeField, Min(0.1f)] private float returnDuration = 2f;

        [Header("分级提示（秒，从当前步骤开始计时）")]
        [SerializeField] private float hintTextAt = 15f;
        [SerializeField] private float hintActionAt = 30f;
        [SerializeField] private float hintSkipAt = 60f;

        [Header("手机反馈")]
        [Tooltip("摆到最高点的 tick 最短间隔（秒）")]
        [SerializeField, Min(0f)] private float tickInterval = 0.45f;
        [Tooltip("撞击法向速度超过它（米/秒）才发 warn")]
        [SerializeField, Min(0f)] private float warnSpeed = 12f;
        [SerializeField, Min(0f)] private float warnInterval = 0.8f;
        [Tooltip("转圈：插头最近的最大摆角比插座 2 的纬度大这么多度、持续 orbitWideTime 秒，就提示「绕得太大了」")]
        [SerializeField, Min(0f)] private float orbitWideMargin = 9f;
        [SerializeField, Min(0f)] private float orbitWideTime = 3f;

        public Step Current { get; private set; }
        public float StepTime { get; private set; }
        /// <summary>0 无提示，1 文字，2 动作，3 可跳过</summary>
        public int HintLevel { get; private set; }
        public bool Paused { get; private set; }
        public float DiscoverDeflection => discoverDeflection;
        public bool Discovered => discoveredAt >= 0f;
        public float OrbitWideMargin => orbitWideMargin;
        public ShaftSocket Socket1 => socket1;
        public ShaftSocket Socket2 => socket2;
        public float TargetLatitude(ShaftSocket socket) => socket != null && pendulum != null
            ? Vector3.Angle(socket.CaptureCenter - pendulum.AnchorPosition, Vector3.down)
            : 0f;
        public float TargetLatitudeBand(ShaftSocket socket) => socket != null && pendulum != null
            ? Mathf.Asin(Mathf.Clamp01(socket.CaptureRadius / Mathf.Max(0.01f, pendulum.CableLength))) * Mathf.Rad2Deg
            : 0f;

        private bool phoneEverOnline;
        private float discoveredAt = -1f;
        private bool metronome;
        private float metronomeResendAt = -1f;
        private float lastTick = -10f;
        private float lastWarn = -10f;
        private float lastRejectToast = -10f;
        private bool calibratedOnce;
        private float recentMaxAngle;
        private float orbitWideFor;
        private bool l2StartAnnounced;
        private float discoverDemoWait;
        private float discoverDemoElapsed = -1f;

        private void OnEnable()
        {
            Terminal.Connected += OnConnected;
            Terminal.Disconnected += OnDisconnected;
            Terminal.InputReceived += OnInput;
            pendulum.Captured += OnCaptured;
            pendulum.Bounced += OnBounced;
            pendulum.Rejected += OnRejected;
            pendulum.SwingPeak += OnSwingPeak;
            tilt.Calibrated += OnCalibrated;
        }

        private void OnDisable()
        {
            Terminal.Connected -= OnConnected;
            Terminal.Disconnected -= OnDisconnected;
            Terminal.InputReceived -= OnInput;
            pendulum.Captured -= OnCaptured;
            pendulum.Bounced -= OnBounced;
            pendulum.Rejected -= OnRejected;
            pendulum.SwingPeak -= OnSwingPeak;
            tilt.Calibrated -= OnCalibrated;
            Time.timeScale = 1f;
        }

        private void Awake()
        {
            var guide = new GameObject("ShaftTrajectory");
            guide.transform.SetParent(transform, false);
            trajectory = guide.AddComponent<ShaftTrajectory>();
            trajectory.SetMaterial(trajectoryMaterial);
        }

        private void Start() => ResetLevel();

        /// <summary>重置整关（开发版快捷键 R）</summary>
        public void ResetLevel()
        {
            if (StepTime > 0f) StationAudio.RestartRoom();
            NarrativeDirector.StopAll();
            l2StartAnnounced = false;
            lastSocketContact = -10f;
            StopMetronome();
            pendulum.ResetToRest();
            socket1.SetState(ShaftSocket.State.Idle);
            socket2.SetState(ShaftSocket.State.Idle);
            if (lights != null) lights.ResetLights();
            if (gravityCables != null) gravityCables.ResetCables();
            tilt.Calibrate();
            calibratedOnce = false;
            Paused = false;
            Time.timeScale = 1f;
            hud.SetCenter(null);
            hud.ResetPresentation();
            Enter(Step.Waiting);
            Debug.Log("[L2] 关卡重置");
        }

        /// <summary>跳过当前步骤（工作人员快捷键 K）</summary>
        public void SkipStep()
        {
            Debug.Log($"[L2] 跳过步骤 {Current}");
            switch (Current)
            {
                case Step.Waiting:
                case Step.Discover:
                    Enter(Step.Swing);
                    break;
                case Step.Swing:
                    pendulum.ForceCapture(socket1);
                    break;
                case Step.Switch:
                    pendulum.Eject(0.3f);
                    Enter(Step.Circle);
                    break;
                case Step.Circle:
                    pendulum.ForceCapture(socket2);
                    break;
                case Step.PowerUp:
                    Enter(Step.Done);
                    break;
            }
        }

        private void Update()
        {
            HandleKeys();
            UpdatePause();

            var demoMode = ShaftTiltDemo.DemoMode.Hidden;
            if (!Paused && !KeyboardTakeover)
            {
                if (Current == Step.Discover) demoMode = ShaftTiltDemo.DemoMode.Discover;
                else if (Current == Step.Swing && HintLevel >= 2) demoMode = ShaftTiltDemo.DemoMode.Swing;
                else if (Current == Step.Circle && HintLevel >= 2) demoMode = ShaftTiltDemo.DemoMode.Circle;
            }
            if (!Paused && Current == Step.Discover && (!NarrativeDirector.IsPlayingId("GND_L2_START") || StepTime >= 5.2f))
            {
                if (discoverDemoWait < 1.2f) discoverDemoWait += Time.deltaTime;
                else discoverDemoElapsed = (discoverDemoElapsed < 0f ? 0f : discoverDemoElapsed) + Time.deltaTime;
            }
            hud.SetTutorial(demoMode, demoMode == ShaftTiltDemo.DemoMode.Discover ? discoverDemoElapsed : StepTime, pendulum.TargetPeriod);
            var practice = Current is Step.Swing or Step.Circle;
            trajectory.Show(!Paused && practice && (impacts >= 3 || StepTime >= TrajectoryDelay), Time.deltaTime);
            if (Paused) return;
            if (pendulum.Current == CablePendulum.Mode.Free && (Current is Step.Discover or Step.Swing or Step.Circle))
            {
                float speed = Mathf.InverseLerp(.6f, 19f, pendulum.Velocity.magnitude);
                StationAudio.Drive(StationCue.CableAir, .56f * speed * speed, .72f + .67f * speed, CablePan(pendulum.Position));
            }
            StepTime += Time.deltaTime;
            UpdateHints();

            switch (Current)
            {
                case Step.Waiting:
                    var ready = tilt.ActiveSource is ShaftTilt.Source.Keyboard or ShaftTilt.Source.Autopilot
                                || (tilt.ActiveSource == ShaftTilt.Source.Phone && tilt.PhoneCalibrated);
                    if (ready) Enter(Step.Discover);
                    break;
                case Step.Discover:
                    if (discoveredAt < 0f && tilt.Deflection.magnitude >= discoverDeflection)
                    {
                        discoveredAt = StepTime;
                        StationAudio.Play(StationCue.GravityCatch, .47f, CablePan(pendulum.Position));
                    }
                    if (discoveredAt >= 0f && discoverDemoElapsed >= ShaftTiltDemo.Duration && StepTime - discoveredAt >= discoverDelay) Enter(Step.Swing);
                    break;
                case Step.Switch:
                    if (pendulum.Current == CablePendulum.Mode.Locked && StepTime >= ejectDelay)
                    {
                        pendulum.Eject(returnDuration);
                        if (sounds != null) sounds.Hit(StationCue.Reroute, .67f, CablePan(pendulum.Position));
                    }
                    if (pendulum.Current == CablePendulum.Mode.Free && StepTime >= ejectDelay) Enter(Step.Circle);
                    break;
                case Step.Circle:
                    WatchOrbit();
                    break;
                case Step.PowerUp:
                    if (lights == null || lights.Finished)
                    {
                        Terminal.Vibrate(VibratePreset.Confirm);
                        Enter(Step.Done);
                    }
                    break;
            }

            if (metronome && metronomeResendAt >= 0f && Time.unscaledTime >= metronomeResendAt) SendMetronome();
            hud.SetStatus(StatusLine());
        }

        /// <summary>
        /// 转圈时最常见的问题是倾斜太大：圆锥摆的纬度对倾斜幅度很敏感，插头会一路绕到贴着舱壁转、从插座上方掠过。
        /// 最近的最大摆角持续比插座 2 的纬度大出一截时提示一次。
        /// </summary>
        private void WatchOrbit()
        {
            var dt = Time.deltaTime;
            recentMaxAngle = Mathf.Max(pendulum.SwingAngle, recentMaxAngle - 15f * dt);
            var target = Vector3.Angle(socket2.CaptureCenter - pendulum.AnchorPosition, Vector3.down);
            orbitWideFor = pendulum.Current == CablePendulum.Mode.Free && recentMaxAngle > target + orbitWideMargin ? orbitWideFor + dt : 0f;
            if (orbitWideFor < orbitWideTime) return;
            orbitWideFor = -orbitWideTime;
            hud.Toast(Local("绕得太大了：倾斜小一点，让插头的圈和雷达上插座 2 的圈对上"), ShaftHud.Warn);
        }

        private void HandleKeys()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (k.tabKey.wasPressedThisFrame)
            {
                KeyboardTakeover = !KeyboardTakeover;
                TakeoverChanged?.Invoke(KeyboardTakeover);
                hud.Toast(KeyboardTakeover ? Local("键盘已接管 · 方向键倾斜") : Local("手机倾斜已接管"), ShaftHud.Info);
            }
            if (k.rKey.wasPressedThisFrame) ResetLevel();
            if (k.cKey.wasPressedThisFrame) Recalibrate(Local("键盘 C"));
            if (k.kKey.wasPressedThisFrame && (HintLevel >= 3 || k.shiftKey.isPressed)) SkipStep();
        }

        /// <summary>终端断线或切到后台时暂停（只在玩家用手机玩、步骤进行中时；键盘调试不暂停）</summary>
        private void UpdatePause()
        {
            var phoneLost = phoneEverOnline && (!Terminal.IsOnline || Terminal.Instance.PhoneInBackground);
            var active = Current is Step.Discover or Step.Swing or Step.Switch or Step.Circle;
            var debugInput = tilt.ActiveSource is ShaftTilt.Source.Keyboard or ShaftTilt.Source.Autopilot;
            var pause = phoneLost && active && !debugInput;
            if (pause == Paused) return;
            Paused = pause;
            if (Terminal.IsOnline) StationAudio.Play(pause ? StationCue.Cut : StationCue.Calibrate, .30f, cooldown: .45f);
            Time.timeScale = pause ? 0f : 1f;
            hud.SetCenter(pause
                ? (Terminal.IsOnline ? Local("终端切到了后台\n回到 App 继续") : Local("终端信号丢失\n等待重新接入…"))
                : null);
            Debug.Log(pause ? "[L2] 终端离线，暂停" : "[L2] 终端恢复，继续");
        }

        // ---------------------------------------------------------------------
        // 步骤
        // ---------------------------------------------------------------------

        private void Enter(Step step)
        {
            var from = Current;
            Current = step;
            StepTime = 0f;
            HintLevel = 0;
            impacts = 0;
            lastImpact = -1f;
            trajectory.ResetPath(step, pendulum, step == Step.Swing ? socket1 : step == Step.Circle ? socket2 : null);
            hud.SetTutorial(ShaftTiltDemo.DemoMode.Hidden, -1f, pendulum.TargetPeriod);
            hud.SetHint(null);
            hud.ShowOrbitHint(false);
            if (step != Step.Swing) StopMetronome();

            switch (step)
            {
                case Step.Waiting:
                    pendulum.ActiveTarget = null;
                    hud.SetStep(step, Local("等待手机终端接入"));
                    hud.SetCenter(Terminal.IsOnline ? Local("保持手机不动，正在校准…") : Local("打开手机终端，输入电脑地址和配对码"));
                    break;
                case Step.Discover:
                    discoveredAt = -1f;
                    discoverDemoWait = 0f;
                    discoverDemoElapsed = -1f;
                    pendulum.ActiveTarget = null;
                    hud.SetCenter(null);
                    hud.SetStep(step, KeyboardTakeover ? Local("方向键倾斜 · 改变竖井重力方向") : Local("倾斜手机 · 改变竖井重力方向"));
                    if (!l2StartAnnounced)
                    {
                        l2StartAnnounced = true;
                        NarrativeDirector.Play("GND_L2_START");
                    }
                    break;
                case Step.Swing:
                    pendulum.ActiveTarget = socket1;
                    socket1.SetState(ShaftSocket.State.Target);
                    hud.SetCenter(null);
                    hud.SetStep(step, Local("将插头送入正前方插座 1"));
                    break;
                case Step.Switch:
                    pendulum.ActiveTarget = null;
                    hud.SetStep(step, Local("插座 1 已接通 · 切换第二线路"));
                    NarrativeDirector.Play("SYS_L2_LINE1");
                    break;
                case Step.Circle:
                    pendulum.ActiveTarget = socket2;
                    socket2.SetState(ShaftSocket.State.Target);
                    hud.SetStep(step, Local("将插头送入管道后方插座 2"));
                    break;
                case Step.PowerUp:
                    pendulum.ActiveTarget = null;
                    hud.SetStep(step, Local("插座 2 已接通 · 竖井供电恢复中"));
                    if (lights != null) lights.PowerUp();
                    if (sounds != null) sounds.Hum();
                    break;
                case Step.Done:
                    hud.SetStep(step, Completed == null ? Local("竖井供电已恢复 · 按 R 重新开始") : Local("竖井供电已恢复 · 前往舱外维修"));
                    hud.SetCenter(null);
                    NarrativeDirector.Play("SYS_L2_DONE", interrupt: true);
                    break;
            }
            Debug.Log($"[L2] 步骤 {from} → {step}");
            // 主题跟着供电状态变：恢复供电前是告警红
            if ((from < Step.PowerUp) != (step < Step.PowerUp)) SendScreen();
            else SendStatus();
            if (step == Step.Done) Completed?.Invoke();
        }

        private void UpdateHints()
        {
            var level = StepTime >= hintSkipAt ? 3 : StepTime >= hintActionAt ? 2 : StepTime >= hintTextAt ? 1 : 0;
            if (Current is Step.Waiting or Step.Switch or Step.PowerUp or Step.Done) level = 0;
            if (level == HintLevel) return;
            HintLevel = level;
            if (level == 0) return;
            switch (Current)
            {
                case Step.Discover:
                    hud.SetHint(level >= 2
                        ? Local("前后、左右倾斜手机：竖井的人造重力跟着偏转（雷达底色亮的一侧就是重力方向）")
                        : Local("前后、左右倾斜手机试试"));
                    break;
                case Step.Swing:
                    hud.SetHint(level >= 2
                        ? Local("跟着手机的节拍来回倾斜：每震一下换一次方向")
                        : Local("倾斜一次够不到。朝插座方向来回倾斜，像荡秋千一样把摆幅荡大"));
                    if (level == 2) StartMetronome();
                    break;
                case Step.Circle:
                    hud.SetHint(level >= 2
                        ? Local("让倾斜方向画圈，像晃红酒杯一样，方向见雷达上的箭头")
                        : Local("直线摆会撞上管道。让电缆绕着竖井转圈"));
                    if (level == 2) hud.ShowOrbitHint(true);
                    break;
            }
            Debug.Log($"[L2] {Current} 第 {level} 级提示（{StepTime:F0} 秒）");
        }

        // ---------------------------------------------------------------------
        // 物理事件
        // ---------------------------------------------------------------------

        private void OnCaptured(ShaftSocket socket)
        {
            StationAudio.Play(StationCue.Seat, socket == socket1 ? .69f : .78f, CablePan(socket.CaptureCenter), socket == socket1 ? 1.04f : .90f, 2);
            StopMetronome();
            Terminal.Vibrate(VibratePreset.Confirm);
            socket.SetState(ShaftSocket.State.Locked);
            hud.NotifyCaptured(socket);
            if (socket == socket1 && Current == Step.Swing) Enter(Step.Switch);
            else if (socket == socket2 && Current == Step.Circle) Enter(Step.PowerUp);
        }

        private void OnBounced(CablePendulum.Hit hit)
        {
            if (hit.Obstacle is ShaftPipe && hit.Speed >= 2f) CountImpact();
            var strength = Mathf.InverseLerp(4f, 40f, hit.Speed);
            if (sparks != null) sparks.Burst(hit.Point, hit.Normal, strength);
            // A rejected plug can hit its housing in this same physics step.
            if (sounds != null && (!(hit.Obstacle is ShaftSocket) || Time.unscaledTime - lastSocketContact > .12f))
                sounds.Hit(hit.Obstacle is ShaftPipe ? StationCue.Pipe : StationCue.Wall, strength, CablePan(hit.Point), .09f);
            if (hit.Speed < warnSpeed || Time.unscaledTime - lastWarn < warnInterval) return;
            lastWarn = Time.unscaledTime;
            Terminal.Vibrate(VibratePreset.Warn);
            if (metronome) metronomeResendAt = Time.unscaledTime + 1.2f;
            var what = hit.Obstacle switch
            {
                ShaftPipe => Local("插头撞上管道"),
                ShaftSocket s => string.Format(Local("插头撞上{0}，被弹开"), s.DisplayName),
                _ => Local("插头撞上舱壁"),
            };
            hud.NotifyAlert(what, ShaftHud.Bad, flashArcs: true);
            Debug.Log($"[L2] {what}（法向速度 {hit.Speed:F0} m/s，摆角 {pendulum.SwingAngle:F0}°）");
        }

        private void CountImpact()
        {
            if (Paused || Current is not (Step.Swing or Step.Circle) || StepTime - lastImpact < .75f) return;
            impacts++;
            lastImpact = StepTime;
        }

        private void OnRejected(ShaftSocket socket, ShaftSocket.Verdict verdict)
        {
            if (socket == pendulum.ActiveTarget) CountImpact();
            lastSocketContact = Time.unscaledTime;
            if (sounds != null)
                sounds.Hit(verdict == ShaftSocket.Verdict.TooFast ? StationCue.Knockback : StationCue.Reject,
                    .76f, CablePan(socket.CaptureCenter), .18f);
            if (Time.unscaledTime - lastRejectToast < 1.5f) return;
            lastRejectToast = Time.unscaledTime;
            hud.NotifyAlert(verdict == ShaftSocket.Verdict.TooFast
                ? Local("太快了：摆幅刚好够到时最容易接上")
                : Local("角度不对：要顺着插座开口的方向扫进去"), ShaftHud.Warn, flashArcs: true);
        }

        private float CablePan(Vector3 point)
        {
            float offset = Vector3.Dot(point - pendulum.AnchorPosition, pendulum.ViewRight);
            return Mathf.Clamp(offset / Mathf.Max(1f, pendulum.WallRadius), -.75f, .75f);
        }

        private void OnSwingPeak(float rise)
        {
            if (sounds != null) sounds.Creak(Mathf.InverseLerp(1f, 12f, rise));
            if (metronome || Current is not (Step.Discover or Step.Swing or Step.Circle)) return;
            if (Time.unscaledTime - lastTick < tickInterval) return;
            lastTick = Time.unscaledTime;
            Terminal.Vibrate(VibratePreset.Tick);
        }

        // ---------------------------------------------------------------------
        // 手机
        // ---------------------------------------------------------------------

        private void OnConnected()
        {
            phoneEverOnline = true;
            tilt.Calibrate();
            SendScreen();
            if (metronome) SendMetronome();
            if (Current == Step.Waiting) hud.SetCenter(Local("保持手机不动，正在校准…"));
        }

        private void OnDisconnected(string reason) => metronomeResendAt = -1f;

        private void OnInput(InputData input)
        {
            if (input.Widget == CalibrateWidget && input.IsPress) Recalibrate(Local("手机按钮"));
        }

        private void OnCalibrated()
        {
            if (calibratedOnce)
            {
                hud.Toast(Local("已重新校准：现在的姿势就是「不倾斜」"), ShaftHud.Info);
                StationAudio.Play(StationCue.Calibrate, .41f, cooldown: .65f);
            }
            calibratedOnce = true;
        }

        private void Recalibrate(string source)
        {
            Debug.Log($"[L2] 重新校准（{source}）");
            tilt.Calibrate();
        }

        private void SendScreen()
        {
            Terminal.Screen(new ScreenData
            {
                Id = "shaft",
                Theme = Current < Step.PowerUp ? Theme.Alert : Theme.Normal,
                Widgets = new List<Widget>
                {
                    Widget.Text("status", Local("状态"), PhoneStatus(), span: 3),
                    Widget.Button(CalibrateWidget, Local("重新校准")),
                    Widget.Led("s1", Local("插座 1"), Socket1Led()),
                    Widget.Led("s2", Local("插座 2"), Socket2Led()),
                    Widget.Led("power", Local("竖井供电"), PowerLed(), span: 2),
                },
            });
        }

        private void SendStatus() => Terminal.Set(new Dictionary<string, object>
        {
            ["status"] = PhoneStatus(),
            ["s1"] = Socket1Led(),
            ["s2"] = Socket2Led(),
            ["power"] = PowerLed(),
        });

        private string PhoneStatus() => Current switch
        {
            Step.Waiting => Local("保持手机不动"),
            Step.Switch => Local("插座 1 已接通"),
            Step.PowerUp => Local("插座 2 已接通"),
            Step.Done => Local("供电恢复"),
            _ => Local("调整重力"),
        };

        private string Socket1Led() => Current switch
        {
            Step.Swing => "blink",
            > Step.Swing => "ok",
            _ => "off",
        };

        private string Socket2Led() => Current switch
        {
            Step.Circle => "blink",
            > Step.Circle => "ok",
            _ => "off",
        };

        private string PowerLed() => Current == Step.Done ? "ok" : Current == Step.PowerUp ? "warn" : "crit";

        /// <summary>节拍器：按电缆固有周期循环震动，每半个周期一下（强弱交替 = 一来一回）</summary>
        private void StartMetronome()
        {
            metronome = true;
            SendMetronome();
            Debug.Log($"[L2] 节拍器震动开始（周期 {pendulum.TargetPeriod:F2} 秒）");
        }

        private void SendMetronome()
        {
            metronomeResendAt = -1f;
            var half = pendulum.TargetPeriod * 500f;
            Terminal.Vibrate(new VibrateData
            {
                Wave = new[] { new[] { 60f, 0.9f }, new[] { half - 60f, 0f }, new[] { 60f, 0.45f }, new[] { half - 60f, 0f } },
                Repeat = 0,
                Prio = 0,
            });
        }

        private void StopMetronome()
        {
            if (!metronome) return;
            metronome = false;
            metronomeResendAt = -1f;
            Terminal.StopVibration();
        }

        private string StatusLine()
        {
            var source = tilt.ActiveSource switch
            {
                ShaftTilt.Source.Phone => tilt.Calibrating ? Local("手机（校准中）") : Local("手机"),
                ShaftTilt.Source.Keyboard => Local("键盘"),
                ShaftTilt.Source.Autopilot => Local("自动测试"),
                _ => Terminal.IsOnline ? Local("手机（等待读数）") : Local("无"),
            };
            var d = tilt.Deflection;
            return string.Format(Local("输入 {0}   重力偏转 {1,4:0}°（右 {2,4:0}° 前 {3,4:0}°）\n"), source, d.magnitude, d.x, d.y) +
                   string.Format(Local("摆角 {0,4:0}°   速度 {1,5:0.0} m/s   步骤 {2,4:0} 秒"), pendulum.SwingAngle, pendulum.Velocity.magnitude, StepTime);
        }
    }
}
