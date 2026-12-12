using static SignalLost.Core.UI.ExhibitLanguage;
using System;
using System.Collections.Generic;
using System.Linq;
using SignalLost.Core.Arm;
using SignalLost.Core.Narrative;
using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.PhoneTerminal;
using SignalLost.Core.Audio;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace SignalLost.Prototypes.Level1Maintenance
{
    [DefaultExecutionOrder(-30)]
    public sealed class MaintenanceLevel : MonoBehaviour
    {
        public enum Stage { Calibrate, Unbolt, OpenPanel, Diagnose, Replace, PowerUp, Complete }
        public const float WorkLightIdleIntensity = 1.5f;
        public const float WorkLightPoweredIntensity = 3.5f;
        public Transform station, coverHinge, gripper, leftFinger, rightFinger, socketGhost;
        public Camera viewCamera;
        public MaintenancePart[] bolts, modules;
        public Transform[] slots;
        public Light[] workLights;
        public ParticleSystem sparks;
        [Header("规格：docs/关卡设计.md 1.7")]
        public float boltRequiredAngle = 270f;
        public float insertionTolerance = 10f;
        public float insertionRadius = 0.17f;
        public float twistMultiplier = 1f;
        public float hintTextAt = 15f, hintActionAt = 30f, hintSkipAt = 60f;
        public Vector2 workMin = new(-1.85f, 0.82f), workMax = new(1.85f, 2.96f);
        [Header("流程")]
        public bool autoAdvance = true;
        public string nextScene = "Assets/_Prototypes/Level2Shaft/Level2Shaft.unity";
        public Stage Current { get; private set; }
        public float StepTime { get; private set; }
        public bool Paused { get; private set; }
        public int HintLevel => Current is Stage.Unbolt or Stage.Diagnose or Stage.Replace ? StepTime >= hintSkipAt ? 3 : StepTime >= hintActionAt ? 2 : StepTime >= hintTextAt ? 1 : 0 : 0;
        public ArmInputRouter Input { get; private set; }
        public MaintenancePart Hovered { get; private set; }
        public MaintenancePart Held { get; private set; }
        public int BoltsRemoved => bolts.Count(b => b.ReleasedBolt);
        public bool WrongModuleOut => !modules[0].Installed || !modules[2].Installed;
        public bool Repaired => modules[0].Installed && modules[2].Installed && modules[3].Installed;
        public float AngleError => Held == null || Held.kind == MaintenancePart.PartKind.Bolt ? 0 : Mathf.DeltaAngle(Held.Roll, 0);
        public bool HoldingReplacement => Held != null && Held.kind == MaintenancePart.PartKind.Replacement;
        public bool HoldingAligned => Held != null && Held.kind != MaintenancePart.PartKind.Bolt && Mathf.Abs(AngleError) <= insertionTolerance + 0.001f;
        public bool RecentlyRejected => Time.unscaledTime - lastReject < 0.55f;
        public Transform TargetSlotForHeld
        {
            get
            {
                if (Held == null || slots == null) return null;
                if (Held.kind == MaintenancePart.PartKind.Replacement) return slots.Length > 1 ? slots[1] : null;
                if (Held.kind == MaintenancePart.PartKind.Module && Held.index != 1 && Held.index >= 0 && Held.index < slots.Length)
                    return slots[Held.index];
                return null;
            }
        }
        public string Toast { get; private set; }
        public Color ToastColor { get; private set; }
        public float Flash { get; private set; }
        public float CalibrationProgress => Input.CalibrationProgress;
        public int HapticEvents { get; private set; }
        private ShaftSounds sounds;
        private float toastUntil, lastReject = -10f, lastRatchet, lastRoll, phoneEchoAt, fingers;
        private MaintenancePart scanTarget;
        private float scanSince;
        private bool scanPlayed;
        private bool lastGrip, phoneEverOnline, loading, dockArmed, diagnosedHoverSeen, calAnnounced, l1StartAnnounced;
        private MaterialPropertyBlock lampBlock;
        private Renderer[] socketGhostRenderers;

        private void Awake()
        {
            lampBlock = new MaterialPropertyBlock();
            Input = GetComponent<ArmInputRouter>();
            sounds = GetComponent<ShaftSounds>();
            Input.MousePositionMapper = ScreenToWork;
            socketGhostRenderers = socketGhost != null ? socketGhost.GetComponentsInChildren<Renderer>(true) : Array.Empty<Renderer>();
            Application.runInBackground = true;
            Application.targetFrameRate = 60;
        }
        private void OnEnable()
        {
            Terminal.Connected += OnPhoneConnected;
            Terminal.InputReceived += OnPhoneInput;
            Input.SourceChanged += OnSourceChanged;
        }
        private void OnDisable()
        {
            Terminal.Connected -= OnPhoneConnected;
            Terminal.InputReceived -= OnPhoneInput;
            if (Input != null) Input.SourceChanged -= OnSourceChanged;
            Time.timeScale = 1;
            Terminal.StopVibration();
        }
        private void Start() => ResetLevel();
        public void ResetLevel()
        {
            if (StepTime > 0f) StationAudio.RestartRoom();
            NarrativeDirector.StopAll();
            calAnnounced = false;
            l1StartAnnounced = false;
            scanTarget = null;
            scanPlayed = false;
            Held = Hovered = null;
            lastGrip = false;
            Paused = false;
            loading = false;
            diagnosedHoverSeen = false;
            lastReject = -10f;
            Toast = null;
            Flash = 0;
            HapticEvents = 0;
            Terminal.StopVibration();
            if (sparks != null) sparks.Clear();
            foreach (var light in workLights) if (light != null) light.intensity = WorkLightIdleIntensity;
            Time.timeScale = 1;
            foreach (var part in bolts.Concat(modules)) part.ResetPart();
            coverHinge.localRotation = Quaternion.identity;
            if (socketGhost != null) socketGhost.gameObject.SetActive(false);
            Input.Recalibrate();
            Enter(Stage.Calibrate);
            Debug.Log("[L1] 关卡重置");
        }
        private void Update()
        {
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.tabKey.wasPressedThisFrame) Input.SelectSource(Input.Source switch
                {
                    ArmInputRouter.InputSource.Hand => ArmInputRouter.InputSource.KeyboardMouse,
                    ArmInputRouter.InputSource.KeyboardMouse => ArmInputRouter.InputSource.PhoneTouch,
                    _ => ArmInputRouter.InputSource.Hand
                });
                if (k.rKey.wasPressedThisFrame) ResetLevel();
                if (k.cKey.wasPressedThisFrame) Recalibrate();
                if (k.kKey.wasPressedThisFrame && (HintLevel >= 3 || k.shiftKey.isPressed)) SkipStep();
            }
            var pause = phoneEverOnline && (!Terminal.IsOnline || Terminal.Instance.PhoneInBackground) && Input.Source != ArmInputRouter.InputSource.KeyboardMouse && Current != Stage.Complete;
            if (Paused != pause) { Paused = pause; Time.timeScale = pause ? 0 : 1; Debug.Log(pause ? "[L1] 终端离线/后台，暂停" : "[L1] 终端恢复，继续"); }
            Flash = Mathf.MoveTowards(Flash, 0, Time.unscaledDeltaTime * 2.8f);
            if (Time.unscaledTime > toastUntil) Toast = null;
            if (Paused) return;
            StepTime += Time.deltaTime;

            if (Current == Stage.Calibrate && Input.Ready) Enter(Stage.Unbolt);
            if (Current == Stage.OpenPanel)
            {
                var t = Mathf.Clamp01(StepTime / 1.15f);
                coverHinge.localRotation = Quaternion.Euler(0, (1 - Mathf.Pow(1 - t, 3)) * 105f, 0);
                if (t >= 1) Enter(Stage.Diagnose);
            }
            if (Current == Stage.PowerUp)
            {
                for (var i = 0; i < 3; i++) if (StepTime >= i * 0.45f) (i == 1 ? modules[3] : modules[i]).SetLamp(MaintenanceHud.Good);
                int lit = Mathf.Min(3, 1 + Mathf.FloorToInt(StepTime / .45f));
                if (lit > poweredLamps)
                {
                    poweredLamps = lit;
                    StationAudio.Play(StationCue.BusRelay, .42f, (lit - 2) * .40f, .87f + lit * .075f);
                }
                foreach (var light in workLights) light.intensity = Mathf.Lerp(WorkLightIdleIntensity, WorkLightPoweredIntensity, Mathf.Clamp01(StepTime / 1.6f));
                if (StepTime >= 2.2f) Enter(Stage.Complete);
            }
            if (Current == Stage.Complete && autoAdvance && !NarrativeDirector.IsPlayingId("SYS_L1_DONE") && StepTime >= 4.6f) ContinueToShaft();
            if (!Input.Ready)
            {
                Hovered = null;
                scanTarget = null;
                UpdateHighlights();
                UpdateGhost();
                return;
            }

            var p = WorkPosition(Input.Position, -0.64f);
            Hovered = Held == null ? FindPart(p) : null;
            UpdateProbeSound();
            if (Current == Stage.Diagnose && StepTime >= 0.4f && Hovered != null && Hovered.kind == MaintenancePart.PartKind.Module)
                diagnosedHoverSeen = true;
            var grip = Input.Grabbing;
            if (grip && !lastGrip && Held == null && Hovered == null)
                StationAudio.Play(StationCue.EmptyJaw, .27f, cooldown: .16f);
            if (grip && (!lastGrip || Input.Source == ArmInputRouter.InputSource.PhoneTouch) && Held == null && Hovered != null) Grab(Hovered);
            if (!grip && lastGrip && Held != null) Drop();
            if (Held != null)
            {
                var delta = Mathf.DeltaAngle(lastRoll, Input.RollDegrees) * twistMultiplier;
                if (Held.kind == MaintenancePart.PartKind.Bolt)
                {
                    var before = Mathf.FloorToInt(Held.BoltAngle / 15f);
                    Held.TurnBolt(Input.TwistEnabled ? -delta : 90f * Time.deltaTime);
                    if (Mathf.FloorToInt(Held.BoltAngle / 15f) > before && Time.unscaledTime - lastRatchet > 0.035f)
                    { sounds.Hit(StationCue.Tooth, .25f, cooldown: .035f); lastRatchet = Time.unscaledTime; }
                    if (Held.ReleasedBolt)
                    {
                        var released = Held;
                        Held = null;
                        released.Release(true);
                        Input.RequireRelease();
                        sounds.Hit(StationCue.BoltFree, .58f);
                        Say(string.Format(Local("螺栓 {0} 已退出 · {1}/3"), released.index + 1, BoltsRemoved), MaintenanceHud.Cyan);
                        if (BoltsRemoved == 3) Enter(Stage.OpenPanel);
                    }
                }
                else MovePart(p, -delta);
            }
            lastRoll = Input.RollDegrees;
            lastGrip = grip;
            UpdateHighlights();
            UpdateGripper(p);
            UpdateGhost();
            foreach (var part in bolts.Concat(modules))
            {
                if (part.Held || part.Installed) continue;
                var local = part.transform.localPosition;
                if (local.y < 0.55f || Mathf.Abs(local.x) > 2f || local.z < -1.7f || local.z > 0.8f) part.RecoverToBench();
            }
            if (Terminal.IsOnline && Time.unscaledTime - phoneEchoAt > 0.5f)
            { phoneEchoAt = Time.unscaledTime; Terminal.Set("status", Objective()); }
        }
        private bool CameraHand => Input != null && Input.Source == ArmInputRouter.InputSource.Hand;
        public Vector3 WorkPosition(Vector2 normalized, float z) => WorkPosition(normalized, z, false);
        private Vector3 WorkPosition(Vector2 normalized, float z, bool keepClawVisible)
        {
            if (CameraHand)
            {
                var ray = viewCamera.ViewportPointToRay(new Vector3(normalized.x, 1f - normalized.y, 0));
                var plane = new Plane(station.forward, station.TransformPoint(new Vector3(0, 0, z)));
                if (plane.Raycast(ray, out var distance))
                {
                    // The bench lip can hide the claw near the bottom of the view.
                    if (keepClawVisible && Physics.Raycast(ray, out var hit, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        distance = Mathf.Max(0.05f, hit.distance - 0.25f);
                    return station.InverseTransformPoint(ray.GetPoint(distance));
                }
            }
            return new Vector3(Mathf.Lerp(workMin.x, workMax.x, normalized.x), Mathf.Lerp(workMax.y, workMin.y, normalized.y), z);
        }
        public Vector2 Normalize(Vector3 local)
        {
            if (CameraHand)
            {
                var viewport = viewCamera.WorldToViewportPoint(station.TransformPoint(local));
                return new Vector2(viewport.x, 1f - viewport.y);
            }
            return new Vector2(Mathf.InverseLerp(workMin.x, workMax.x, local.x), Mathf.InverseLerp(workMax.y, workMin.y, local.y));
        }
        private Vector2 ScreenToWork(Vector2 screen)
        {
            var ray = viewCamera.ScreenPointToRay(screen);
            var plane = new Plane(station.forward, station.TransformPoint(new Vector3(0, 0, -0.64f)));
            return plane.Raycast(ray, out var d) ? Normalize(station.InverseTransformPoint(ray.GetPoint(d))) : Input.Position;
        }
        private MaintenancePart FindPart(Vector3 p)
        {
            if (Current is not (Stage.Unbolt or Stage.Diagnose or Stage.Replace)) return null;
            MaintenancePart best = null;
            var distance = float.PositiveInfinity;
            foreach (var part in Current == Stage.Unbolt ? bolts : modules)
            {
                if (part.ReleasedBolt || (part.kind == MaintenancePart.PartKind.Replacement && Current != Stage.Replace)) continue;
                var at = part.transform.localPosition;
                var pointer = CameraHand ? WorkPosition(Input.Position, at.z) : p;
                var delta = pointer - at;
                if (Mathf.Abs(delta.x) > part.pickHalfSize.x || Mathf.Abs(delta.y) > part.pickHalfSize.y) continue;
                var score = new Vector2(delta.x, delta.y).sqrMagnitude;
                if (score < distance) { best = part; distance = score; }
            }
            return best;
        }
        private void Grab(MaintenancePart part)
        {
            var wasInstalled = part.Installed;
            dockArmed = !wasInstalled;
            Held = part;
            part.Pick();
            lastRoll = Input.RollDegrees;
            sounds.Hit(part.kind != MaintenancePart.PartKind.Bolt && wasInstalled ? StationCue.Extract : StationCue.Grip, .44f);
            if (part.kind != MaintenancePart.PartKind.Module || !wasInstalled) return;
            if (part.index == 1)
            {
                Enter(Stage.Replace);
                Say(Local("故障模块 B 已取出 · 从右侧备件架取新模块"), MaintenanceHud.Cyan);
            }
            else
            {
                Flash = 0.45f;
                Burst(part.transform.position);
                Haptic(VibratePreset.Warn);
                sounds.Hit(StationCue.Arc, .77f);
                Say(string.Format(Local("模块 {0} 原本正常 · 放回原位即可恢复"), part.DisplayName), MaintenanceHud.Bad);
                if (Current < Stage.PowerUp && !NarrativeDirector.IsPlayingId("GND_L1_START"))
                    NarrativeDirector.Play("SYS_L1_FAULT", interrupt: false, cooldown: 3.0f);
            }
        }
        private void Drop()
        {
            var dropped = Held;
            Held = null;
            dropped.Release();
            sounds.Hit(StationCue.Release, .22f);
            if (dropped.kind != MaintenancePart.PartKind.Bolt) Say(Local("模块落在工作台上，可以重新抓取"), MaintenanceHud.Muted);
        }
        private void MovePart(Vector3 p, float delta)
        {
            var part = Held;
            var slotIndex = part.kind == MaintenancePart.PartKind.Replacement ? 1 : part.index;
            var slot = slots[slotIndex];
            var slotLocal = station.InverseTransformPoint(slot.position);
            var atSlotDepth = CameraHand ? WorkPosition(Input.Position, slotLocal.z) : p;
            var proximity = Vector2.Distance(new Vector2(atSlotDepth.x, atSlotDepth.y), new Vector2(slotLocal.x, slotLocal.y));
            if (proximity > 0.32f) dockArmed = true;
            var angle = Mathf.DeltaAngle(0, part.Roll + delta);
            if (!Input.TwistEnabled) angle = Mathf.MoveTowardsAngle(part.Roll, 0, 80f * Time.deltaTime);
            var aligned = Mathf.Abs(angle) <= insertionTolerance + 0.001f;
            var occupied = modules.Any(m => m != part && m.Installed && (m.kind == MaintenancePart.PartKind.Replacement ? 1 : m.index) == slotIndex);
            if (dockArmed && !occupied && proximity < 0.32f)
            {
                p.z = aligned ? Mathf.Lerp(-0.64f, slotLocal.z, 1 - proximity / 0.32f) : -0.60f;
                if (!aligned && proximity < insertionRadius && Time.unscaledTime - lastReject > 0.7f)
                {
                    lastReject = Time.unscaledTime;
                    sounds.Hit(StationCue.Reject, .55f, cooldown: .35f);
                    Say(string.Format(Local("接口未对齐 · {0}旋转 {1:0}°"), (angle > 0 ? Local("顺时针") : Local("逆时针")), Mathf.Abs(angle)), MaintenanceHud.Orange);
                }
                if (!aligned) p.z -= 0.12f * Mathf.Sin(Mathf.Clamp01((Time.unscaledTime - lastReject) / 0.25f) * Mathf.PI);
            }
            if (CameraHand) p = WorkPosition(Input.Position, p.z);
            part.MoveHeld(p, angle);
            if (dockArmed && !occupied && aligned && proximity <= insertionRadius && Mathf.Abs(part.transform.localPosition.z - slotLocal.z) < 0.18f)
            {
                part.Place(slot);
                Held = null;
                Input.RequireRelease();
                StationAudio.Play(StationCue.Seat, .71f, priority: 2);
                Haptic(VibratePreset.Confirm);
                if (part.kind == MaintenancePart.PartKind.Replacement)
                { Say(Local("新模块已锁定"), MaintenanceHud.Good); }
                else if (part.index == 1)
                { Enter(Stage.Diagnose); Say(Local("故障模块仍需更换"), MaintenanceHud.Orange); }
                else Say(string.Format(Local("模块 {0} 已复位"), part.DisplayName), MaintenanceHud.Good);
                if (Repaired) Enter(Stage.PowerUp);
            }
        }
        private void UpdateGripper(Vector3 point)
        {
            if (Held != null) point = Held.transform.localPosition + Vector3.back * 0.29f;
            else if (Hovered != null) point.z = Hovered.transform.localPosition.z - 0.28f;
            point.z -= 0.06f;
            // The camera hand has already been smoothed. Keep the open claw and the hit test on the same screen ray.
            gripper.localPosition = CameraHand && Held == null
                ? WorkPosition(Input.Position, point.z, true)
                : Vector3.Lerp(gripper.localPosition, point, 1 - Mathf.Exp(-Time.unscaledDeltaTime / 0.045f));
            var angle = Held != null ? Held.kind == MaintenancePart.PartKind.Bolt ? Held.BoltAngle : Held.Roll : -Input.RollDegrees;
            gripper.localRotation = Quaternion.Euler(0, 0, angle);
            fingers = Mathf.MoveTowards(fingers, Held != null || Input.Grabbing ? 0 : 1, Time.unscaledDeltaTime * 10);
            var gap = Mathf.Lerp(0.07f, 0.14f, fingers);
            leftFinger.localPosition = new Vector3(-gap, 0, 0.1f);
            rightFinger.localPosition = new Vector3(gap, 0, 0.1f);
        }
        private static float PromptFlash()
        {
            // 与 L3 一致的待操作闪烁曲线（0.08..1.0，约 1 秒一闪，与悬停常亮区分开）
            var wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6.5f);
            return 0.08f + 0.92f * wave * wave;
        }

        private IEnumerable<MaintenancePart> ActiveTargets()
        {
            switch (Current)
            {
                case Stage.Unbolt:
                    foreach (var b in bolts)
                        if (b != null && !b.ReleasedBolt) yield return b;
                    break;
                case Stage.Diagnose:
                    if (modules[0] != null && !modules[0].Installed) yield return modules[0];
                    if (modules[2] != null && !modules[2].Installed) yield return modules[2];
                    if (HintLevel >= 2 && modules[1] != null && modules[1].Installed) yield return modules[1];
                    break;
                case Stage.Replace:
                    if (modules[3] != null && !modules[3].Installed) yield return modules[3];
                    if (modules[0] != null && !modules[0].Installed) yield return modules[0];
                    if (modules[2] != null && !modules[2].Installed) yield return modules[2];
                    break;
            }
        }

        private void UpdateHighlights()
        {
            var flash = PromptFlash();
            var allowLampControl = Current < Stage.PowerUp;
            foreach (var part in bolts.Concat(modules))
            {
                if (part == null) continue;
                part.Highlight(Color.black);
                if (allowLampControl) part.SetLampFlash(0f);
            }
            // 诊断开场尚未悬停任何模块时：A/B/C 同步轻闪示意可检视，不剧透故障点；一旦悬停即停止，超时（HintLevel >= 2）再突出故障模块 B
            if (Current == Stage.Diagnose && !diagnosedHoverSeen && HintLevel < 2)
            {
                for (var i = 0; i < 3; i++)
                {
                    var m = modules[i];
                    if (m == null || !m.Installed || m == Held || m == Hovered) continue;
                    m.Highlight(MaintenanceHud.Cyan * (0.5f * flash), MaintenanceHud.Cyan, 0.20f * flash);
                    if (allowLampControl) m.SetLampFlash(0.55f * flash, MaintenanceHud.Cyan);
                }
            }
            foreach (var part in ActiveTargets())
            {
                if (part == Held || part == Hovered) continue;
                part.Highlight(MaintenanceHud.Cyan * (0.85f * flash), MaintenanceHud.Cyan, 0.32f * flash);
                if (allowLampControl) part.SetLampFlash(flash, MaintenanceHud.Cyan);
            }
            if (Hovered != null)
            {
                Hovered.Highlight(MaintenanceHud.Hover * 0.85f, MaintenanceHud.Hover, 0.22f);
                if (allowLampControl) Hovered.SetLamp(MaintenanceHud.Cyan, 1.0f);
            }
            if (Held != null)
            {
                Held.Highlight(MaintenanceHud.Grip * 0.95f);
                if (allowLampControl)
                    Held.SetLamp(HoldingAligned ? MaintenanceHud.Good : MaintenanceHud.Orange, 1.1f);
            }
        }

        private void UpdateGhost()
        {
            if (socketGhost == null) return;
            var active = Current == Stage.Replace && !modules[1].Installed && !modules[3].Installed;
            socketGhost.gameObject.SetActive(active);
            if (!active) return;
            if (socketGhostRenderers == null || socketGhostRenderers.Length == 0)
                socketGhostRenderers = socketGhost.GetComponentsInChildren<Renderer>(true);
            var flash = PromptFlash();
            var aligned = HoldingReplacement && HoldingAligned;
            var rejected = HoldingReplacement && RecentlyRejected && !aligned;
            var color = aligned ? MaintenanceHud.Good : rejected ? MaintenanceHud.Orange : MaintenanceHud.Cyan;
            var intensity = aligned ? 1.1f : rejected ? 1.15f : HoldingReplacement ? Mathf.Lerp(0.35f, 1.1f, flash) : Mathf.Lerp(0.25f, 0.9f, flash);
            foreach (var renderer in socketGhostRenderers)
            {
                if (renderer == null) continue;
                renderer.GetPropertyBlock(lampBlock);
                lampBlock.SetColor("_BaseColor", color);
                lampBlock.SetColor("_EmissionColor", color * intensity);
                renderer.SetPropertyBlock(lampBlock);
            }
        }
        private void Enter(Stage stage)
        {
            Current = stage;
            StepTime = 0;
            if (stage == Stage.Calibrate && !Input.Ready && !calAnnounced)
            {
                calAnnounced = true;
                if (!NarrativeDirector.LinkAnnounced)
                {
                    NarrativeDirector.MarkLinkAnnounced();
                    NarrativeDirector.Play("SYS_00_LINK");
                    NarrativeDirector.Queue("SYS_00_CAL");
                }
                else NarrativeDirector.Play("SYS_00_CAL");
            }
            if (stage == Stage.Unbolt && !l1StartAnnounced)
            {
                l1StartAnnounced = true;
                NarrativeDirector.Play("GND_L1_START", interrupt: true);
            }
            if (stage == Stage.Diagnose) diagnosedHoverSeen = false;
            if (stage == Stage.Unbolt) StationAudio.Play(StationCue.Calibrate, .39f);
            if (stage == Stage.OpenPanel) StationAudio.Play(StationCue.Hinge, .63f, -.10f);
            if (stage == Stage.PowerUp) { poweredLamps = 0; sounds.Hum(); Haptic(VibratePreset.Confirm); Flash = 0.18f; }
            if (stage == Stage.Complete)
            {
                Say(Local("配电系统已恢复 · 例行检修完成"), MaintenanceHud.Good);
                Flash = 0.12f;
                NarrativeDirector.Play("SYS_L1_DONE", interrupt: true);
            }
            Debug.Log("[L1] 步骤 → " + stage);
            SendScreen();
        }
        public void Recalibrate() { if (Held != null) Drop(); Input.Recalibrate(); StationAudio.Play(StationCue.Cut, .25f, cooldown: .65f); Say(Local("请保持手掌不动，重新校准"), MaintenanceHud.Cyan); }
        private void OnSourceChanged() { StationAudio.Play(StationCue.Grip, .24f, cooldown: .25f); if (Held != null) Drop(); lastGrip = false; SendScreen(); }
        private void OnPhoneConnected() { phoneEverOnline = true; SendScreen(); }
        private void OnPhoneInput(InputData input) { if (input.Widget == "calib" && input.IsPress) Recalibrate(); }
        private void SendScreen()
        {
            var widgets = new List<Widget> { Widget.Text("title", Local("SL-1 · 例行检修"), Local("配电面板 PWR-01"), span: 4), Widget.Text("status", Local("当前状态"), Objective(), span: 3), Widget.Button("calib", Local("重新校准")) };
            if (Input != null && Input.Source == ArmInputRouter.InputSource.PhoneTouch)
                widgets.Add(new Widget { Id = "arm-pad", Type = "pad", Label = Local("按住抓取 · 移动手指定位 · 转动手机拧动"), Span = 4 });
            Terminal.Screen(new ScreenData { Id = "maintenance", Theme = Theme.Normal, Widgets = widgets });
        }
        private void Haptic(string preset) { HapticEvents++; Terminal.Vibrate(preset); }
        public void PlayImpact(float strength, bool bolt = false)
        {
            if (sounds != null) sounds.Hit(bolt ? StationCue.DropBolt : StationCue.DropModule, strength * .75f);
        }

        private int poweredLamps;

        private void UpdateProbeSound()
        {
            var target = Current == Stage.Diagnose && Hovered != null && Hovered.Installed ? Hovered : null;
            if (target != scanTarget)
            {
                scanTarget = target;
                scanSince = Time.unscaledTime;
                scanPlayed = false;
            }
            if (target == null || scanPlayed || Time.unscaledTime - scanSince < .33f) return;
            scanPlayed = true;
            var volts = Readings(target);
            var cue = volts.output > 0 ? StationCue.ReadBoth : volts.input > 0 ? StationCue.ReadInput : StationCue.ReadEmpty;
            StationAudio.Play(cue, .28f, priority: 0, cooldown: .35f);
        }
        private void Burst(Vector3 position) { if (sparks == null) return; sparks.transform.position = position; sparks.Emit(18); }
        public void Say(string message, Color color) { Toast = message; ToastColor = color; toastUntil = Time.unscaledTime + 3f; }
        public string Objective() => Current switch
        {
            Stage.Calibrate => Input != null && Input.Source == ArmInputRouter.InputSource.PhoneTouch ? Local("接入手机终端") : Local("举起右手，保持不动 1 秒"),
            Stage.Unbolt => string.Format(Local("逆时针拧开面板上的 3 颗螺栓 · {0}/3"), BoltsRemoved),
            Stage.OpenPanel => Local("检修面板已解锁"),
            Stage.Diagnose => Local("逐个检查模块的输入与输出，找出故障来源"),
            Stage.Replace => WrongModuleOut ? modules[3].Installed ? Local("新模块已就位，请将正常模块复位") : Local("请将正常模块复位，并换入新的 B 模块") : Local("从右侧取备件，旋转对齐后插入空槽"),
            Stage.PowerUp => Local("检查供电链路，恢复舱段照明"),
            _ => Local("配电系统恢复 · 准备前往竖井"),
        };
        public string Hint() => Current switch
        {
            Stage.Unbolt when Input.Source == ArmInputRouter.InputSource.PhoneTouch => Local("按住触摸区对准青色螺栓，逆时针转手机；松手回位可继续拧"),
            Stage.Unbolt when Input.Source == ArmInputRouter.InputSource.KeyboardMouse => Local("对准青色螺栓，按住左键，用滚轮或 Q 拧松"),
            Stage.Unbolt => HintLevel >= 2 ? Local("握拳逆时针拧 → 张开回位 → 再握拳拧；松手会保留已拧角度") : Local("抓住青色闪烁的螺栓，逆时针转动手腕"),
            Stage.Diagnose => HintLevel >= 2 ? Local("比较输入和输出：左绿右红的闪烁模块 B 才是故障点") : Local("将机械爪移到模块前，中央仪表左侧为输入、右侧为输出；绿为有电压，红为无电压"),
            Stage.Replace => HintLevel >= 2 ? Local("按空槽上的旋转箭头扭转手腕，使模块与青色轮廓对齐后推入") : Local("抓起右侧闪烁的备件，对照空槽方向箭头旋转对齐后推入"),
            _ => "",
        };
        public (float input, float output) Readings(MaintenancePart part)
        {
            if (part == null || part.kind == MaintenancePart.PartKind.Bolt || !part.Installed) return (0, 0);
            var a = modules[0].Installed;
            var b = modules[3].Installed;
            var index = part.kind == MaintenancePart.PartKind.Replacement ? 1 : part.index;
            var input = index == 0 ? 24 : index == 1 ? a ? 24 : 0 : a && b ? 24 : 0;
            var output = index == 0 ? a ? 24 : 0 : index == 1 ? a && b ? 24 : 0 : a && b && modules[2].Installed ? 24 : 0;
            return (input, output);
        }
        public void SkipStep()
        {
            if (Current == Stage.Calibrate)
            {
                if (!Input.Ready) Input.SelectSource(ArmInputRouter.InputSource.KeyboardMouse);
                Enter(Stage.Unbolt);
                return;
            }
            if (Held != null) Drop();
            if (Current == Stage.Unbolt)
            {
                var bolt = bolts.FirstOrDefault(b => !b.ReleasedBolt);
                if (bolt != null) { bolt.TurnBolt(boltRequiredAngle); bolt.Release(true); }
                if (BoltsRemoved == 3) Enter(Stage.OpenPanel);
            }
            else if (Current == Stage.OpenPanel) { coverHinge.localRotation = Quaternion.Euler(0, 105, 0); Enter(Stage.Diagnose); }
            else if (Current == Stage.Diagnose) { modules[1].Pick(); modules[1].Release(); Enter(Stage.Replace); }
            else if (Current == Stage.Replace) { modules[0].Place(slots[0]); modules[2].Place(slots[2]); modules[3].Place(slots[1]); Enter(Stage.PowerUp); }
            else if (Current == Stage.PowerUp) Enter(Stage.Complete);
            Debug.Log("[L1] 工作人员跳过 → " + Current);
        }
        public event System.Action Completed;

        public void ContinueToShaft()
        {
            if (loading || Current != Stage.Complete) return;
            if (!Application.CanStreamedLevelBeLoaded(nextScene)) { Say(Local("第二关尚未加入构建列表"), MaintenanceHud.Orange); autoAdvance = false; return; }
            loading = true;
            if (Completed != null)
            {
                Completed.Invoke();
                return;
            }
            Terminal.Instance?.KeepForNextScene();
            Time.timeScale = 1;
            SceneManager.LoadScene(nextScene);
        }
        public object VerificationState() => new
        {
            stage = Current.ToString(), calibrated = Input.Ready, input = Input.Source.ToString(), grabbing = Input.Grabbing,
            tracking = Input.Tracking, paused = Paused, hintLevel = HintLevel,
            hovered = Hovered == null ? null : Hovered.displayName,
            held = Held == null ? null : Held.displayName,
            prompted = ActiveTargets().Where(p => p != Held && p != Hovered).Select(p => p.displayName).ToArray(),
            angleError = AngleError, aligned = HoldingAligned,
            handPosition = new[] { Input.Position.x, Input.Position.y },
            handRoll = Input.RollDegrees, cameraCode = Terminal.Instance?.Code,
            bolts = bolts.Select(b => new { id = b.index, angle = b.BoltAngle, removed = b.ReleasedBolt, target = new[] { Normalize(b.homePosition).x, Normalize(b.homePosition).y } }).ToArray(),
            parts = modules.Select(m => new { id = m.index, name = m.displayName, replacement = m.kind == MaintenancePart.PartKind.Replacement, installed = m.Installed, roll = m.Roll, inputVoltage = Readings(m).input, outputVoltage = Readings(m).output, slotDistance = Vector3.Distance(m.transform.position, slots[m.kind == MaintenancePart.PartKind.Replacement ? 1 : m.index].position), slotAngle = Quaternion.Angle(m.transform.rotation, slots[m.kind == MaintenancePart.PartKind.Replacement ? 1 : m.index].rotation), target = new[] { Normalize(m.transform.localPosition).x, Normalize(m.transform.localPosition).y } }).ToArray(),
            slots = slots.Select(s => { var p = Normalize(station.InverseTransformPoint(s.position)); return new[] { p.x, p.y }; }).ToArray(), repaired = Repaired, haptics = HapticEvents,
        };
    }
}
