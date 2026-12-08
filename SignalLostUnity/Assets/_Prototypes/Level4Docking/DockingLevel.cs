using System.Collections.Generic;
using SignalLost.Core.Arm;
using SignalLost.Prototypes.Departure;
using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.Level4Eva;
using SignalLost.Prototypes.PhoneTerminal;
using SignalLost.Core.Audio;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SignalLost.Prototypes.Level4Docking
{
    public sealed class DockingLevel : MonoBehaviour
    {
        public enum Phase { Sync, Approach, Latch, Hatch, Cargo, Complete }
        public Phase Stage { get; private set; }
        public DockingFlight flight = new();
        public DockingLatch latch = new();
        public Camera mainView, portView;
        public GameObject exterior, interior, pointer, plume;
        public Transform ring, ship, shipIndex, lever, valve, hatch, wheel;
        public Renderer thirdLight;
        public Material warning, sealedLight;
        public ParticleSystem air, frost, sparks;
        public DockingHud hud;
        public ArmInputRouter arm;
        public DockingControls controls;
        private ShaftSounds metal;
        private float age, flash, noticeTime, signalFlash;
        private string notice;
        private bool continueRequested;
        private static readonly string[] Titles = { "追踪与同步", "推进器故障", "应急锁扣", "开启舱门", "冷冻货舱", "对接完成" };
        private static readonly string[] Prompts = {
            "跟住橙色标记，保持转速与角度同步 2 秒。回正后环仍会转。", "跟住标记，同时让小窗里的补给舱回到准星。",
            "右侧锁扣漏气。抓住拉杆下拉到底，再顺时针拧 90°。", "抓住中央手轮顺时针拧开。张手回腕，再握住继续拧。",
            "将机械爪悬停在货柜上查看标签。", "地面指挥：「……别问，先把它们安置好。」" };
        private static readonly string[] Hints = {
            "先加速追上标记，再反打减小转速差。", "以准星为中心，用俯仰和左右偏航跟住舱体。", "先拧左侧应急阀，气流会减弱。拉杆松手后保持进度。",
            "每次重新握住都从当前腕角开始计数。", "", "" };

        private void Start()
        {
            metal = GetComponent<ShaftSounds>();
            hud.Initialize(portView);
            Restart();
        }
        private void OnEnable()
        {
            Terminal.Connected += PhoneScreen;
            Terminal.InputReceived += PhoneInput;
        }
        private void OnDisable()
        {
            Terminal.Connected -= PhoneScreen;
            Terminal.InputReceived -= PhoneInput;
        }
        private void PhoneInput(InputData input)
        {
            if (Stage == Phase.Complete && input.Widget == "continue" && input.IsPress)
                continueRequested = true;
        }
        private void PhoneScreen()
        {
            var widgets = new List<Widget> { Widget.Text("status", "对接任务", Titles[(int)Stage], span: 4) };
            if (Stage <= Phase.Approach) widgets.Add(Widget.Button("calibrate", "姿态回正", span: 4));
            if (Stage == Phase.Complete && Application.CanStreamedLevelBeLoaded("Level5Reactor"))
                widgets.Add(Widget.Button("continue", "进入反应堆厅", span: 4));
            Terminal.Screen(new ScreenData { Id = "docking", Theme = Theme.Normal, Widgets = widgets });
        }
        private void Restart()
        {
            StationAudio.RestartRoom();
            flight.Reset();
            latch.Reset();
            arm.Recalibrate();
            controls.ResetNeutral();
            Enter(Phase.Sync);
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            flash = signalFlash = 0;
        }
        private void Enter(Phase next)
        {
            Stage = next;
            continueRequested = false;
            age = noticeTime = 0f;
            bool outside = next <= Phase.Approach;
            exterior.SetActive(outside);
            interior.SetActive(!outside);
            portView.gameObject.SetActive(outside);
            hud.SetPortVisible(outside);
            mainView.orthographic = !outside;
            mainView.orthographicSize = 4.8f;
            if (next == Phase.Latch) { arm.RequireRelease(); latch.Release(); }
            if (next == Phase.Cargo) { frost.Play(); StationAudio.Play(StationCue.Hinge, .73f); }
            else if (next == Phase.Sync) frost.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (next == Phase.Latch) air.Play(); else air.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (Terminal.IsOnline) PhoneScreen();
        }
        private void Message(string value, string preset)
        {
            notice = value;
            noticeTime = 2.2f;
            Terminal.Vibrate(preset);
        }
        private void Update()
        {
            var keys = Keyboard.current;
            if (Stage == Phase.Complete && (continueRequested || keys?.enterKey.wasPressedThisFrame == true) &&
                Application.CanStreamedLevelBeLoaded("Level5Reactor"))
            {
                continueRequested = false;
                DepartureSession.Load("Level5Reactor");
                return;
            }
            if (keys != null && keys.rKey.wasPressedThisFrame) Restart();
            controls.Read();
            arm.SelectSource(controls.KeyboardMode ? ArmInputRouter.InputSource.KeyboardMouse : ArmInputRouter.InputSource.Hand);
            float dt = Mathf.Min(Time.deltaTime, .08f);
            age += dt;
            noticeTime -= dt;
            flash = Mathf.Max(0f, flash - dt);
            signalFlash = Mathf.Max(0f, signalFlash - dt);
            if (age >= 60 && keys != null && keys.f8Key.wasPressedThisFrame && Stage < Phase.Complete)
            {
                if (Stage == Phase.Sync) flight.StartFault();
                if (Stage == Phase.Latch) latch.SkipLock();
                Enter(Stage + 1);
            }
            if (Stage <= Phase.Approach) Fly(dt);
            else Operate(dt);
            Draw();
        }
        private void Fly(float dt)
        {
            float oldError = flight.AngleError;
            if (!controls.Ready) flight.InterruptSync();
            var outcome = controls.Ready ? flight.Advance(dt, controls.Wheel, controls.Tilt) : DockingFlight.Outcome.Flying;
            switch (outcome)
            {
                case DockingFlight.Outcome.Acquired:
                    Enter(Phase.Approach);
                    Message("姿控推进器误喷 · 补给舱脱轴", "warn");
                    StationAudio.Play(StationCue.Overload, .73f, .36f, priority: 2);
                    break;
                case DockingFlight.Outcome.Recovery:
                    StationAudio.Play(StationCue.GravityCatch, .55f, -.34f, .84f, cooldown: .65f);
                    Message("超出捕获范围 · 备用推进器正在回正", "warn");
                    break;
                case DockingFlight.Outcome.Impact:
                    flash = .55f;
                    sparks.Play();
                    metal.Clank(1f);
                    Message("接触偏差过大 · 已弹开，重新追踪", "impact");
                    break;
                case DockingFlight.Outcome.Docked:
                    Enter(Phase.Latch);
                    flash = .35f;
                    StationAudio.Play(StationCue.Dock, .88f, priority: 2);
                    Message("硬对接完成 · 放下手机，举起右手", "impact");
                    break;
            }
            if (Mathf.Sign(oldError) != Mathf.Sign(flight.AngleError) && Mathf.Abs(oldError) < 30f)
            { signalFlash = .25f; metal.Clack(.4f); }
            ring.localRotation = Quaternion.Euler(-flight.RingAxis.y, flight.RingAxis.x, -flight.RingAngle);
            shipIndex.localRotation = Quaternion.Euler(0, 0, -flight.ShipAngle);
            float z = 2f + 24f * flight.Distance;
            ship.localPosition = new Vector3(Mathf.Tan(flight.ShipAxis.x * Mathf.Deg2Rad) * (z+8f),
                Mathf.Tan(flight.ShipAxis.y * Mathf.Deg2Rad) * (z+8f), z);
            ship.localRotation = shipIndex.localRotation;
            portView.transform.rotation = Quaternion.Euler(-flight.RingAxis.y, flight.RingAxis.x, 0f);
            plume.SetActive(flight.Fault);
            StationAudio.Drive(StationCue.Thruster, flight.Fault ? .18f : 0f, .91f, .36f);
            float rate = Mathf.InverseLerp(0f, 50f, Mathf.Abs(flight.RingSpeed));
            StationAudio.Drive(StationCue.Flywheel, .16f + .21f * rate, .72f + .52f * rate, -.35f);
            StationAudio.Drive(StationCue.Resonance, .19f, .78f + Mathf.Abs(flight.ShipSpeed) * .010f, .25f);
        }
        private void Operate(float dt)
        {
            Vector3 p = mainView.ViewportToWorldPoint(new Vector3(arm.Position.x, 1f - arm.Position.y, 8f));
            bool closed = latch.ValveClosed;
            float oldTravel = latch.Pull;
            float oldAngle = Stage == Phase.Hatch ? latch.Wheel : latch.Twist;
            if (Stage == Phase.Latch || Stage == Phase.Hatch)
                latch.Advance(p, arm.Grabbing, arm.RollDegrees, arm.Tracking && arm.Ready, age);
            float angle = Stage == Phase.Hatch ? latch.Wheel : latch.Twist;
            if (Mathf.FloorToInt(angle / 18f) > Mathf.FloorToInt(oldAngle / 18f))
                StationAudio.Play(StationCue.EvaClick, .37f, .16f, cooldown: .075f);
            if (Stage == Phase.Latch && dt > 0f)
                StationAudio.Drive(StationCue.Rail, .34f * Mathf.Clamp01(Mathf.Abs(latch.Pull - oldTravel) / dt), .86f);
            pointer.SetActive(arm.Tracking && arm.Ready && Stage != Phase.Complete);
            Vector2 cursor = Stage >= Phase.Cargo ? (Vector2)p : latch.Cursor;
            pointer.transform.position = new Vector3(cursor.x, cursor.y, -1.3f);
            lever.localPosition = new Vector3(latch.LeverPosition.x, latch.LeverPosition.y, -.64f);
            lever.localRotation = Quaternion.Euler(0, 0, -latch.Twist);
            valve.localRotation = Quaternion.Euler(0, 0, -latch.Valve);
            wheel.localRotation = Quaternion.Euler(0, 0, -latch.Wheel);
            float leak = Stage == Phase.Latch ? Mathf.Lerp(.55f, 1, Mathf.Clamp01(age / 30f)) * (latch.ValveClosed ? .33f : 1f) : 0f;
            var emission = air.emission;
            emission.rateOverTime = 75f * leak;
            StationAudio.Drive(StationCue.Leak, leak * .61f, .90f + .18f * leak, -.52f);
            if (Stage >= Phase.Cargo) StationAudio.Drive(StationCue.Cooler, .23f, .94f, .27f, true);
            thirdLight.sharedMaterial = Stage >= Phase.Hatch ? sealedLight : warning;
            thirdLight.enabled = Stage >= Phase.Hatch || Mathf.Repeat(age, .65f) < .42f;
            if (Stage == Phase.Latch && !closed && latch.ValveClosed)
            { StationAudio.Play(StationCue.HissOff, .49f, -.40f); Message("应急阀已关闭 · 漏气减弱", "tick"); }
            if (Stage == Phase.Latch && latch.Locked)
            { Enter(Phase.Hatch); StationAudio.Play(StationCue.LargeLatch, .70f, priority: 2); Message("三处锁扣已锁死", "confirm"); }
            if (Stage == Phase.Hatch && latch.Open) Enter(Phase.Cargo);
            hatch.localPosition = Vector3.right * (Stage >= Phase.Cargo ? Mathf.SmoothStep(0f, 4.3f, Stage == Phase.Complete ? 1f : age / 1.4f) : 0f);
            if (Stage == Phase.Cargo && age >= 8f)
            {
                StationAudio.Play(StationCue.Transfer, .52f, priority: 2);
                Enter(Phase.Complete);
            }
        }
        private void Draw()
        {
            bool outside = Stage <= Phase.Approach;
            string data;
            if (outside)
                data = $"距离  {flight.Distance * 24f:F1} m     环  {flight.RingSpeed:F1}°/s     舱  {flight.ShipSpeed:F0}°/s\n角差  {flight.AngleError:+0.0;-0.0;0}° / ±{flight.AngleLimit:F1}°     速差容差  ±{flight.RateLimit:F1}°/s";
            else if (Stage == Phase.Latch)
                data = $"锁扣  2 / 3     应急阀  {latch.Valve:F0}° / 90°     拉杆  {latch.Pull / 1.6f:P0}     锁死  {latch.Twist:F0}° / 90°";
            else if (Stage == Phase.Hatch) data = $"锁扣  3 / 3     舱门手轮  {latch.Wheel:F0}° / 180°";
            else data = CargoLabel();
            string prompt = noticeTime > 0 ? notice : Prompts[(int)Stage];
            if (Stage == Phase.Complete && Application.CanStreamedLevelBeLoaded("Level5Reactor"))
                prompt = "手机点「进入反应堆厅」，或在电脑按 Enter。";
            if (outside && !controls.Ready)
                prompt = Terminal.IsOnline ? "手机竖握，屏幕朝自己，静止半秒校准。" : "按 F1 查看手机配对码，或按 Tab 使用键鼠。";
            if (!outside && Stage <= Phase.Hatch && !arm.Ready && noticeTime <= 0f)
                prompt = "放下手机，右手张开面对摄像头，保持不动以校准。键鼠试玩按 Tab。";
            string help = controls.KeyboardMode ? (outside ? "A / D 加扭矩　方向键追踪" : "鼠标定位　按住左键抓取　E 顺时针拧") :
                (outside ? "手机竖握　左右转动加扭矩　C 回正" : "右手移动　握拳抓取　顺时针拧腕");
            if (age >= 15 && Stage <= Phase.Hatch && (outside ? controls.Ready : arm.Ready))
                prompt += "\n" + Hints[(int)Stage];
            if (Stage == Phase.Latch && latch.Pull >= 1.6f && noticeTime <= 0 && arm.Ready)
                prompt = "拉杆已到底。握住右侧拉杆，顺时针拧到 90°。";
            if (age >= 60 && Stage < Phase.Complete) help += "　F8 跳步";
            hud.Display(Titles[(int)Stage], prompt, data, help, flash, flight.Synchronous || signalFlash > 0f,
                flight, outside, Stage == Phase.Approach && age >= 30);
        }
        private string CargoLabel()
        {
            var p = pointer.transform.position;
            if (!pointer.activeSelf || Mathf.Abs(p.y) > .95f) return "冷冻货柜　 /　 低温储存";
            int slot = Mathf.RoundToInt(p.x / 1.12f);
            if (Mathf.Abs(slot) > 1 || Mathf.Abs(p.x - slot * 1.12f) > .48f) return "冷冻货柜　 /　 低温储存";
            return slot == -1 ? "样本 01　种子库" : slot == 0 ? "样本 02　胚胎样本" : "样本 03　文明数据";
        }
    }
}
