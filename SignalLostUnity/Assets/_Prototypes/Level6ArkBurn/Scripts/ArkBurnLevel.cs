using static SignalLost.Core.UI.ExhibitLanguage;
// 终局关「方舟转向与点火（SLEW & BURN）」重型物理升级版主控制器：
//   1. Jettison：同向摇小手轮加速重飞轮，达到临界转速后延迟 0.25 秒抛离桁架。
//   2. Slew：倾斜手机施加力矩，反打刹停。应力蓄满后推进器冷却 1.8 秒，船体靠惯性滑行。
//   3. SafetyLatch → ThrottleDetent → ThrottlePreheat（0%→60%）→ RedlineOverride（60% 机械撞停 + 右手拔红色限位销）
//      → ThrottleMaxQ（60%→100% 约 8–10 秒狂暴抗偏矩角力，80% 处喷口偏心方向突变，窗外星海肉眼扯歪，偏出绿区推力掉回 60%）。
//   4. 结局直切：0.5s 极致静音 → 白光过曝 + 2.5s 重震动 → 外部拉远空间站 → SIGNAL LOST → SECOND LIFE。
//   * 所有阶段后台保留超时隐性动态辅助，保证展会现场陌生人也能在挣扎后爽快通关。

using System.Collections.Generic;
using System.Text;
using SignalLost.Core.Arm;
using SignalLost.Prototypes.Level4Eva;
using SignalLost.Prototypes.PhoneTerminal;
using SignalLost.Core.Audio;
using SignalLost.Core.Narrative;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    [DefaultExecutionOrder(-20)]
    public sealed class ArkBurnLevel : MonoBehaviour
    {
        public enum Stage
        {
            Jettison,
            JettisonDeparture,
            Slew,
            SafetyLatch,
            ThrottleDetent,
            ThrottlePreheat,
            RedlineOverride,
            ThrottleMaxQ,
            SilenceBeat,
            IgnitionFlash,
            EndingExterior,
            EndingTitle,
        }

        [Header("核心组件")]
        public ArkBurnVisuals visuals;
        public ArkBurnPhoneInput phoneInput;
        public ArkBurnSounds sounds;
        public ArkBurnHud hud;
        public ArmInputRouter arm;

        [Header("阶段 1：小手轮带动重型飞轮达到临界转速")]
        [Tooltip("重型飞轮脱离桁架所需的临界角速度（度/秒）")]
        public float heavyCriticalSpeed = 220f;
        [Tooltip("小手轮向重型飞轮的传动耦合加速度（越小飞轮越沉重，加速越慢）")]
        public float flywheelCoupling = 0.30f;
        [Tooltip("重型飞轮的轴承摩擦阻力（度/秒²）：小手轮停转或太慢时飞轮会回落减速")]
        public float flywheelDrag = 14f;
        public float crankGrabRadius = 0.44f;
        [Tooltip("快速画圈时暂时丢手/误判松拳的宽限时间，仅影响 L6 飞轮")]
        public float crankTrackingGrace = .45f;
        public float crankGripGrace = .20f;

        [Header("阶段 2：真真空大惯量二阶力矩转向 + 结构应力泄压")]
        public Vector2 escapeTargetAngles = new(118f, 8f);
        [Tooltip("推进器满倾角加速度（度/秒²），压低以体现万吨空间站惯量")]
        public float slewTorqueAccel = 8.0f;
        [Tooltip("触发结构应力蓄积的角速度阈值（度/秒）")]
        public float stressSpeedThreshold = 15.0f;
        [Tooltip("结构应力充满速度（1/秒）与冷却速度（1/秒）")]
        public float stressBuildRate = 0.50f;
        public float stressCoolRate = 0.34f;
        [Tooltip("结构过载泄压时推进器冷却离线时长（秒，期间保持惯性滑行）")]
        public float stressBlowoutDuration = 1.8f;
        [Tooltip("航向锁相容差（度）、刹停速度上限（度/秒）与保持时长")]
        public float slewLockToleranceDeg = 8.5f;
        public float slewLockMaxSpeed = 4.2f;
        public float slewLockHoldSec = 1.8f;

        [Header("阶段 3：重型液压推杆 + 60% 撞停拔销 + 最大结构载荷 抗偏矩")]
        public float detentMinPitchDeg = 54f;
        public float throttleSweepDeg = 46f;
        [Tooltip("预热段（0→60%）液压铁杆最大追随速度（比例/秒），制造巨物沉重滞后")]
        public float preheatHydraulicRate = 0.28f;
        [Tooltip("最大结构载荷 段（60→100%）在绿区内的液压爬升速度（约 8–10 秒冲顶）")]
        public float maxQClimbRate = 0.052f;
        [Tooltip("偏出配平绿区时推力回落速度（绝不跌破 60%）")]
        public float maxQBleedRate = 0.062f;
        [Tooltip("偏心推力强度（足够把船扯歪，需玩家反向明显倾手机掰回来）")]
        public float asymmetricTorque = 0.78f;
        public float trimZoneHalfWidth = 0.46f;

        public Stage CurrentStage { get; private set; }
        public System.Action ReturnToLobby { get; set; }
        private bool throttlePickup, leftDetent, finalTitleShown, completionPageShown, leavingCompletion;
        private const string CalibrateWidget = "calibrate-slew";
        private const string ReturnWidget = "finish-run";
        private const float CompletionPageAt = 6f;
        private float resumeLeverAt = -1f;

        private const string OriginTitle = "SIGNAL LOST";
        private const string FinalTitle = "SECOND LIFE";
        private const string GlyphPool = "0123456789ABCDEF/#%*";

        private float stageAge;
        private float toastUntil;
        private string toastText;
        private Color toastColor = EvaPalette.Info;

        // 阶段 1：小手轮带动重型飞轮蓄速
        private bool crankHeld;
        private readonly ArkBurnCrankInput crankInput = new();
        private float smallWheelAngle;
        private float smallWheelSignedSpeed;    // 有符号转速，防来回小幅乱晃作弊
        private float heavyFlywheelAngle;
        private float heavyFlywheelSpeed;       // 重型飞轮当前转速（度/秒，向临界转速爬升）
        private float crankTickAccum;
        private bool waitingJettisonDelay;
        private float jettisonDelayTimer;

        // 阶段 2：二阶真空惯性 + 应力槽
        private Vector2 stationAngles;
        private Vector2 stationAngularVel;
        private float slewLockTimer;
        private float stressLoad01;
        private float blowoutCooldownTimer;
        private float lastStressVibAt = -10f;

        // 阶段 3：总闸、液压推杆、60% 拔销与 最大结构载荷 抗偏矩
        private bool latchHeld;
        private float latchPull01;
        private float latchPrevWorldY;

        private bool pinHeld;
        private float redlinePinPull01;
        private float redlinePinPrevWorldX;

        private float engagedPitchRefDeg = 64f;
        private float commandLever01;
        private float heavyLever01;
        private float trimPos;
        private float trimVel;
        private float trimOffCenterTime;
        private float recoilSign = 1f;
        private bool recoilFlipped;
        private float lastBurnVibAt = -10f;
        private float phoneSetAt;
        private float restoreSlewStatusAt;
        private int lastSentThrustPct = -1;

        private float endingTimer;
        private bool prevGrab;
        private bool l4StartAnnounced, slewVoicePlayed, finalVoicePlayed, ignitionAnnouncePending, igniteVoiceStarted;
        private float ignitionAnnounceTimer, igniteReadyDelay, slewDemoWait, slewDemoElapsed = -1f;

        private void Awake()
        {
            if (visuals == null) visuals = GetComponent<ArkBurnVisuals>();
            if (phoneInput == null) phoneInput = GetComponent<ArkBurnPhoneInput>();
            if (sounds == null) sounds = GetComponent<ArkBurnSounds>();
            if (hud == null) hud = GetComponent<ArkBurnHud>();
            if (arm == null) arm = GetComponent<ArmInputRouter>();
        }

        private void OnEnable()
        {
            Terminal.Connected += PushPhoneScreen;
            Terminal.InputReceived += OnPhoneButton;
            if (phoneInput != null) phoneInput.Interrupted += PhoneInterrupted;
        }
        private void OnDisable()
        {
            Terminal.Connected -= PushPhoneScreen;
            Terminal.InputReceived -= OnPhoneButton;
            if (phoneInput != null) phoneInput.Interrupted -= PhoneInterrupted;
            Terminal.StopVibration();
        }
        private void PhoneInterrupted()
        {
            slewLockTimer = 0f;
            throttlePickup = CurrentStage is Stage.ThrottlePreheat or Stage.RedlineOverride or Stage.ThrottleMaxQ;
        }
        private void Start() => Restart();

        public void SelectArmSource(ArmInputRouter.InputSource src)
        {
            if (arm == null) return;
            arm.SelectSource(src);
            crankInput.Reset();
            string source = src == ArmInputRouter.InputSource.Hand ? Local("摄像头手势") :
                src == ArmInputRouter.InputSource.PhoneTouch ? Local("手机触屏") : Local("键鼠调试");
            ShowToast(Local("机械臂已切换至") + source, EvaPalette.Info);
            arm.RequireRelease();
            PushPhoneScreen();
        }

        public void RecalibrateArm()
        {
            arm?.Recalibrate();
            crankInput.Reset();
            ShowToast(Local("机械臂手势已重新校准"), EvaPalette.Info);
        }

        public void RecalibratePhone()
        {
            if (CurrentStage == Stage.Slew)
            {
                bool captured = phoneInput != null && phoneInput.TrySetHorizontalReference();
                var message = captured ? Local("已将当前握姿设为水平") : Local("等待手机姿态，请稍后再点");
                hud?.ShowCalibrationResult(message);
                if (Terminal.IsOnline)
                {
                    Terminal.Set("status", message);
                    restoreSlewStatusAt = Time.unscaledTime + 1.5f;
                }
                return;
            }
            phoneInput?.CalibrateSlew();
            ShowToast(Local("手机倾斜中立姿态已重新校准"), EvaPalette.Info);
        }

        private void OnPhoneButton(InputData input)
        {
            if (!input.IsPress) return;
            if (input.Widget == CalibrateWidget && CurrentStage == Stage.Slew) RecalibratePhone();
            else if (input.Widget == ReturnWidget && CurrentStage == Stage.EndingTitle && completionPageShown) FinishRun();
        }

        public void FinishRun()
        {
            if (CurrentStage != Stage.EndingTitle || !completionPageShown || leavingCompletion) return;
            leavingCompletion = true;
            if (ReturnToLobby != null) ReturnToLobby();
            else Restart();
        }

        public void Restart()
        {
            NarrativeDirector.StopAll();
            l4StartAnnounced = false;
            slewVoicePlayed = false;
            finalVoicePlayed = false;
            ignitionAnnouncePending = false;
            igniteVoiceStarted = false;
            ignitionAnnounceTimer = 0f;
            igniteReadyDelay = 0f;
            slewDemoWait = 0f;
            slewDemoElapsed = -1f;
            crankHeld = false;
            crankInput.Reset();
            smallWheelAngle = 0f;
            smallWheelSignedSpeed = 0f;
            heavyFlywheelAngle = 0f;
            heavyFlywheelSpeed = 0f;
            crankTickAccum = 0f;
            waitingJettisonDelay = false;
            jettisonDelayTimer = 0f;

            stationAngles = Vector2.zero;
            stationAngularVel = Vector2.zero;
            slewLockTimer = 0f;
            stressLoad01 = 0f;
            blowoutCooldownTimer = 0f;

            latchHeld = false;
            latchPull01 = 0f;
            pinHeld = false;
            redlinePinPull01 = 0f;

            commandLever01 = 0f;
            heavyLever01 = 0f;
            trimPos = 0f;
            trimVel = 0f;
            trimOffCenterTime = 0f;
            recoilSign = 1f;
            recoilFlipped = false;
            lastSentThrustPct = -1;
            endingTimer = 0f;
            prevGrab = false;
            throttlePickup = leftDetent = finalTitleShown = completionPageShown = leavingCompletion = false;

            visuals?.ResetVisuals();
            sounds?.RestoreAudio();
            hud?.SetGameplayVisible(true);
            hud?.SetEndingTitle(false, "", "", EvaPalette.White);
            hud?.SetScreenFx(0f, 0f, 0f);
            hud?.SetShotFade(0f);
            hud?.SetCenterMessage(null);
            hud?.SetHint(null);
            phoneInput?.CalibrateSlew();
            phoneInput?.ResetKeyboardThrottle(28f);

            EnterStage(Stage.Jettison);
        }

        private void EnterStage(Stage next)
        {
            CurrentStage = next;
            restoreSlewStatusAt = 0f;
            stageAge = 0f;
            if (next != Stage.ThrottleMaxQ) throttlePickup = false;
            resumeLeverAt = -1f;
            crankHeld = false;
            latchHeld = false;
            pinHeld = false;
            hud?.SetHint(null);
            hud?.SetCenterMessage(null);
            hud?.SetReticle(false, Vector2.zero, false, false);

            switch (next)
            {
                case Stage.Jettison:
                    visuals?.SetJettisonShot(true);
                    hud?.SetHeader(Local("阶段 1｜握住画面中央小手轮，持续同向画圈，抛离受损舱段"), 0);
                    visuals?.SetCameraAnglesOffset(0f, 0f);
                    visuals?.SetCabinAlert(0.28f, 0f);
                    visuals?.SetEarthScarIntensity(0.3f);
                    if (!l4StartAnnounced)
                    {
                        l4StartAnnounced = true;
                        NarrativeDirector.Play("GND_L4_START");
                    }
                    break;

                case Stage.JettisonDeparture:
                    hud?.SetHeader(Local("舱段已脱离｜确认巨型结构离站，前往主推进操作台"), 0);
                    hud?.SetFlywheelHud(false, 0f, 0f);
                    visuals?.UpdateGripper(false, Vector3.zero, false);
                    NarrativeDirector.Play("SYS_L4_TRUSS");
                    break;

                case Stage.Slew:
                    visuals?.SetJettisonShot(false);
                    phoneInput?.CalibrateSlew();
                    hud?.SetHeader(Local("阶段 2｜真空大惯量转向：轻推加速、提前反打刹停，亲手把地球转到身后"), 1);
                    visuals?.SetCameraAnglesOffset(-3f, 0f);
                    visuals?.SetCabinAlert(0.55f, 0f);
                    visuals?.SetEarthScarIntensity(0.55f);
                    slewVoicePlayed = false;
                    slewDemoWait = 0f;
                    slewDemoElapsed = -1f;
                    break;

                case Stage.SafetyLatch:
                    arm?.RequireRelease();
                    hud?.SetHeader(Local("阶段 3｜右手抓住中右侧主点火安全总闸，向下拉到底"), 2);
                    visuals?.SetCameraAnglesOffset(9f, 0f);
                    visuals?.SetCabinAlert(0.75f, 0.25f);
                    visuals?.SetEarthScarIntensity(0.72f);
                    NarrativeDirector.Play("SYS_L4_VECTOR");
                    break;

                case Stage.ThrottleDetent:
                    phoneInput?.ResetKeyboardThrottle(28f);
                    heavyLever01 = 0.45f;
                    hud?.SetHeader(Local("阶段 3｜立起手机啮合红色液压推杆（推杆带重型滞后）"), 2);
                    visuals?.SetCameraAnglesOffset(13f, 0f);
                    visuals?.SetCabinAlert(0.85f, 0.42f);
                    NarrativeDirector.Play("SYS_L4_BREAKER");
                    break;

                case Stage.ThrottlePreheat:
                    leftDetent = false;
                    heavyLever01 = 0f;
                    commandLever01 = 0f;
                    hud?.SetHeader(Local("阶段 3｜向前压平手机，将沉重的液压推杆推至 60% 机械限位锁"), 2);
                    visuals?.SetCameraAnglesOffset(12f, 0f);
                    visuals?.SetCabinAlert(0.95f, 0.58f);
                    break;

                case Stage.RedlineOverride:
                    arm?.RequireRelease();
                    heavyLever01 = 0.60f;
                    redlinePinPull01 = 0f;
                    hud?.SetHeader(Local("阶段 3｜推杆撞停在 60% 安全锁！右手抓住红色限位销向右拔出"), 2);
                    visuals?.SetCameraAnglesOffset(12f, 0f);
                    visuals?.SetCabinAlert(1.0f, 0.8f);
                    NarrativeDirector.Play("SYS_L4_LIMIT");
                    break;

                case Stage.ThrottleMaxQ:
                    heavyLever01 = 0.60f;
                    trimPos = 0f;
                    trimVel = 0f;
                    trimOffCenterTime = 0f;
                    recoilSign = 1f;
                    recoilFlipped = false;
                    hud?.SetHeader(Local("阶段 3｜最大结构载荷 全功率过载！压满油门并用左右倾角对抗狂暴偏心推力"), 2);
                    visuals?.SetCameraAnglesOffset(9f, 0f);
                    visuals?.SetCabinAlert(1.0f, 0.92f);
                    break;

                case Stage.SilenceBeat:
                    NarrativeDirector.StopAll();
                    hud?.SetGameplayVisible(false);
                    sounds?.EnterDeadSilence();
                    Terminal.StopVibration();
                    visuals?.SetThrottleGuides(false, false, false, 0f);
                    visuals?.SetRedlinePin(1f, false, false, false, false);
                    visuals?.SetArcProgress(1f, true);
                    visuals?.SetThrottleLever(1f, 1f, false, true, true, true);
                    visuals?.SetCameraAnglesOffset(6f, 0f);
                    visuals?.SetStationAttitude(stationAngles.x, stationAngles.y, 0f);
                    break;

                case Stage.IgnitionFlash:
                    visuals?.TriggerMechanicalShake(0.18f, 32f);
                    SendIgnitionShockwave();
                    Terminal.Fx("flash", 900);
                    break;

                case Stage.EndingExterior:
                    NarrativeDirector.StopAll();
                    endingTimer = 0f;
                    visuals?.SetEndingActive(true);
                    break;

                case Stage.EndingTitle:
                    NarrativeDirector.StopAll();
                    StationAudio.EndTexture(StationCue.Lost, .28f);
                    endingTimer = 0f;
                    Terminal.Fx("blackout", 0);
                    break;
            }

            visuals?.SetFlightView(next is Stage.Slew or Stage.ThrottleMaxQ or Stage.SilenceBeat or Stage.IgnitionFlash);
            visuals?.SetTrimTarget(next == Stage.ThrottleMaxQ, trimPos);
            PushPhoneScreen();
        }

        private void Update()
        {
            var dt = Mathf.Min(Time.deltaTime, 0.05f);
            stageAge += dt;

            HandleHotkeys();
            if (restoreSlewStatusAt > 0f && Time.unscaledTime >= restoreSlewStatusAt)
            {
                restoreSlewStatusAt = 0f;
                if (Terminal.IsOnline) Terminal.Set("status", Local("轻推加速 · 提前反打刹停"));
            }
            visuals?.UpdateTruss(dt);
            hud?.UpdateStatusPanels(arm, phoneInput);

            if (Time.unscaledTime > toastUntil)
                hud?.SetToast(null, EvaPalette.Info);

            switch (CurrentStage)
            {
                case Stage.Jettison: UpdateJettison(dt); break;
                case Stage.JettisonDeparture: UpdateJettisonDeparture(dt); break;
                case Stage.Slew: UpdateSlew(dt); break;
                case Stage.SafetyLatch: UpdateSafetyLatch(dt); break;
                case Stage.ThrottleDetent: UpdateThrottleDetent(dt); break;
                case Stage.ThrottlePreheat: UpdateThrottlePreheat(dt); break;
                case Stage.RedlineOverride: UpdateRedlineOverride(dt); break;
                case Stage.ThrottleMaxQ: UpdateThrottleMaxQ(dt); break;
                case Stage.SilenceBeat: UpdateSilenceBeat(); break;
                case Stage.IgnitionFlash: UpdateIgnitionFlash(); break;
                case Stage.EndingExterior: UpdateEndingExterior(dt); break;
                case Stage.EndingTitle: UpdateEndingTitle(dt); break;
            }

            hud?.SetFlightDemo(CurrentStage, CurrentStage == Stage.Slew ? slewDemoElapsed : stageAge);
            hud?.SetShotFade(CurrentStage == Stage.JettisonDeparture
                ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.8f, 3.8f, stageAge))
                : CurrentStage == Stage.Slew ? 1f - Mathf.Clamp01(stageAge / .75f) : 0f);
            prevGrab = arm != null && arm.Ready && arm.Tracking && arm.Grabbing;
        }

        private void HandleHotkeys()
        {
            var k = Keyboard.current;
            if (k == null) return;
            var shift = k.leftShiftKey.isPressed || k.rightShiftKey.isPressed;

            if (CurrentStage == Stage.EndingTitle && completionPageShown && k.enterKey.wasPressedThisFrame)
            { FinishRun(); return; }
            if (k.rKey.wasPressedThisFrame) { Restart(); return; }
            if (k.tabKey.wasPressedThisFrame && arm != null)
            {
                SelectArmSource(arm.Source switch
                {
                    ArmInputRouter.InputSource.Hand => ArmInputRouter.InputSource.KeyboardMouse,
                    ArmInputRouter.InputSource.KeyboardMouse => ArmInputRouter.InputSource.PhoneTouch,
                    _ => ArmInputRouter.InputSource.Hand
                });
            }
            if (k.cKey.wasPressedThisFrame)
            {
                if (shift) RecalibrateArm();
                else RecalibratePhone();
            }
            if (k.kKey.wasPressedThisFrame && (shift || stageAge >= 60f))
                SkipCurrentStage();
        }

        public void SkipToEnding()
        {
            if (CurrentStage < Stage.SilenceBeat)
            {
                NarrativeDirector.StopAll();
                ignitionAnnouncePending = false;
                visuals?.DetachTruss();
                stationAngles = escapeTargetAngles;
                heavyLever01 = commandLever01 = 1f;
                EnterStage(Stage.SilenceBeat);
            }
        }

        private void SkipCurrentStage()
        {
            switch (CurrentStage)
            {
                case Stage.Jettison:
                    visuals?.DetachTruss();
                    sounds?.JettisonBoom();
                    EnterStage(Stage.JettisonDeparture);
                    break;
                case Stage.JettisonDeparture:
                    EnterStage(Stage.Slew);
                    break;
                case Stage.Slew:
                    stationAngles = escapeTargetAngles;
                    stationAngularVel = Vector2.zero;
                    visuals?.SetStationAttitude(stationAngles.x, stationAngles.y, 0f);
                    EnterStage(Stage.SafetyLatch);
                    break;
                case Stage.SafetyLatch:
                    latchPull01 = 1f;
                    EnterStage(Stage.ThrottleDetent);
                    break;
                case Stage.ThrottleDetent:
                    engagedPitchRefDeg = 64f;
                    EnterStage(Stage.ThrottlePreheat);
                    break;
                case Stage.ThrottlePreheat:
                    heavyLever01 = 0.60f;
                    EnterStage(Stage.RedlineOverride);
                    break;
                case Stage.RedlineOverride:
                    redlinePinPull01 = 1f;
                    EnterStage(Stage.ThrottleMaxQ);
                    break;
                case Stage.ThrottleMaxQ:
                    heavyLever01 = 1f;
                    EnterStage(Stage.SilenceBeat);
                    break;
            }
        }

        // ---------------------------------------------------------------------
        // 阶段 1：小手轮带动巨型重型飞轮缓慢加速至临界转速，触发离心脱钩抛离桁架
        // ---------------------------------------------------------------------

        private void UpdateJettison(float dt)
        {
            hud?.SetSlewHud(false, Vector2.zero, 0f, 0f, 0f, 0f, false);
            hud?.SetThrottleHud(false, false, false, false, 0f, 0f, 0f, false, false, 0f, 1f);
            hud?.SetScreenFx(0.06f, 0f, 0f);

            if (waitingJettisonDelay)
            {
                jettisonDelayTimer += dt;
                heavyFlywheelAngle += heavyFlywheelSpeed * dt;
                visuals?.SetFlywheelTransmission(smallWheelAngle, heavyFlywheelAngle, 1f, false, false, false);
                visuals?.UpdateCameraRig(dt, 0.032f);
                sounds?.SetLoops(0.55f, 0f, 0.45f, 0f);
                if (jettisonDelayTimer >= 0.25f)
                {
                    waitingJettisonDelay = false;
                    visuals?.DetachTruss();
                    sounds?.JettisonBoom();
                    Terminal.Vibrate(VibratePreset.Impact, prio: 2);
                    ShowToast(Local("临界转速达成，外挂巨型桁架已脱离！"), EvaPalette.Good);
                    EnterStage(Stage.JettisonDeparture);
                }
                return;
            }

            var handWorld = HandOnConsolePlane(out var vp, out var handReady, out var grab, out var pressed);
            var wheelCenter = visuals != null && visuals.smallWheelPivot != null ? visuals.smallWheelPivot.position : new Vector3(-0.72f, 1.18f, -0.74f);
            var dist = Vector2.Distance(new Vector2(handWorld.x, handWorld.y), new Vector2(wheelCenter.x, wheelCenter.y));
            var hovering = handReady && dist <= crankGrabRadius;

            crankInput.TrackingGrace = arm != null && arm.Source == ArmInputRouter.InputSource.Hand ? crankTrackingGrace : 0f;
            crankInput.GripGrace = arm != null && arm.Source == ArmInputRouter.InputSource.Hand ? crankGripGrace : 0f;
            var offset = new Vector2(handWorld.x - wheelCenter.x, handWorld.y - wheelCenter.y);
            var wheelDelta = crankInput.Step(handReady, grab, hovering, offset, Time.unscaledTime, Time.unscaledDeltaTime);
            crankHeld = crankInput.Held;
            if (crankInput.Acquired) Terminal.Vibrate(VibratePreset.Tick);
            smallWheelAngle += wheelDelta;
            var instSmallSpeed = wheelDelta / Mathf.Max(.008f, Time.unscaledDeltaTime);
            hud?.SetCenterMessage(handReady || crankHeld ? null : arm != null && arm.Ready
                ? Local("将右手移回摄像头中央，握住手轮继续 · 飞轮惯性已保留")
                : Local("将右手举到摄像头前，保持 1 秒校准机械臂"));

            // 平滑有符号手轮速度（松手后快速衰减）
            smallWheelSignedSpeed = Mathf.Lerp(smallWheelSignedSpeed, instSmallSpeed, 1f - Mathf.Exp(-dt * (crankHeld ? 7.5f : 4.5f)));
            var smallMag = Mathf.Abs(smallWheelSignedSpeed);

            // 后台隐性保底：超过 28 秒卡关后缓慢降低重型飞轮摩擦阻力、提升传动耦合
            var assist01 = Mathf.Clamp01((stageAge - 28f) / 18f);
            var effCoupling = Mathf.Lerp(flywheelCoupling, flywheelCoupling * 1.9f, assist01);
            var effDrag = Mathf.Lerp(flywheelDrag, 3.5f, assist01);

            // 小手轮带动巨型重型飞轮缓慢加速；摇得不够快或松手时，飞轮因轴承阻尼缓缓回落减速
            var driveTarget = crankInput.Driving ? smallMag * 0.92f : 0f;
            if (driveTarget > heavyFlywheelSpeed)
            {
                heavyFlywheelSpeed += (driveTarget - heavyFlywheelSpeed) * effCoupling * dt;
            }
            heavyFlywheelSpeed = Mathf.Max(0f, heavyFlywheelSpeed - effDrag * dt);

            var heavyStep = heavyFlywheelSpeed * dt;
            heavyFlywheelAngle += heavyStep;
            crankTickAccum += Mathf.Abs(instSmallSpeed * dt) + heavyStep * 0.45f;

            var heavySpeed01 = Mathf.Clamp01(heavyFlywheelSpeed / Mathf.Max(40f, heavyCriticalSpeed));
            var smallInput01 = Mathf.Clamp01(smallMag / 260f);

            if (crankTickAccum >= 48f)
            {
                crankTickAccum -= 48f;
                if (crankHeld && smallInput01 > .05f) sounds?.CrankTick(heavySpeed01);
                Terminal.Vibrate(VibratePreset.Tick, prio: 0);
            }

            visuals?.UpdateCameraRig(dt, heavySpeed01 * heavySpeed01 * 0.022f);
            sounds?.SetFlywheel(heavySpeed01, crankHeld ? smallInput01 : 0f);
            visuals?.SetFlywheelTransmission(smallWheelAngle, heavyFlywheelAngle, heavySpeed01, true, hovering, crankHeld);
            visuals?.SetSafetyLatch(0f, false, false, false, false);
            visuals?.SetThrottleLever(0.55f, 0.55f, false, false, false, false);
            visuals?.UpdateGripper(handReady || crankHeld, crankHeld && visuals.crankHandle != null ? visuals.crankHandle.position : handWorld, crankHeld);

            if (stageAge >= 14f)
                hud?.SetHint(Local("在画面中央握拳，持续同向画圈；短暂丢手会自动续接，松手后握住手轮可继续蓄速"));
            var ghostAlpha = stageAge >= 22f ? Mathf.Clamp01((stageAge - 22f) / 3f) : 0f;
            visuals?.SetCrankGhostAlpha(ghostAlpha);

            hud?.SetReticle(handReady, vp, hovering, crankHeld, Local("小手轮"));
            hud?.SetFlywheelHud(true, heavySpeed01, smallInput01);

            if (heavySpeed01 >= 1f)
            {
                visuals?.SetCrankGhostAlpha(0f);
                sounds?.LatchClunk();
                hud?.SetFlywheelHud(false, 1f, 0f);
                hud?.SetReticle(false, vp, false, false);
                visuals?.UpdateGripper(false, Vector3.zero, false);
                waitingJettisonDelay = true;
                jettisonDelayTimer = 0f;
                ShowToast(Local("重型飞轮突破临界转速！离心脱钩触发中…"), EvaPalette.Warn);
            }
        }

        private void UpdateJettisonDeparture(float dt)
        {
            heavyFlywheelSpeed = Mathf.Max(0f, heavyFlywheelSpeed - 22f * dt);
            heavyFlywheelAngle += heavyFlywheelSpeed * dt;
            visuals?.SetFlywheelTransmission(smallWheelAngle, heavyFlywheelAngle, heavyFlywheelSpeed / heavyCriticalSpeed, false, false, false);
            visuals?.UpdateCameraRig(dt);
            sounds?.SetLoops(0f, 0f, .3f * (1f - Mathf.Clamp01(stageAge / 4f)), 0f);
            hud?.SetScreenFx(.06f, 0f, 0f);
            if (stageAge >= 4f) EnterStage(Stage.Slew);
        }

        // ---------------------------------------------------------------------
        // 阶段 2：真真空大惯量二阶力矩转向 + 结构应力泄压（冷却期间完全保持真空惯性！）
        // ---------------------------------------------------------------------

        private void UpdateSlew(float dt)
        {
            if (!slewVoicePlayed && stageAge >= 0.45f)
            {
                slewVoicePlayed = true;
                NarrativeDirector.Play("SYS_L4_SLEW");
            }
            if (slewVoicePlayed && (!NarrativeDirector.IsPlayingId("SYS_L4_SLEW") || stageAge >= 7.0f))
            {
                if (slewDemoWait < 1.0f) slewDemoWait += dt;
                else slewDemoElapsed = (slewDemoElapsed < 0f ? 0f : slewDemoElapsed) + dt;
            }
            hud?.SetReticle(false, Vector2.zero, false, false);
            hud?.SetFlywheelHud(false, 0f, 0f);
            hud?.SetThrottleHud(false, false, false, false, 0f, 0f, 0f, false, false, 0f, 1f);
            visuals?.UpdateGripper(false, Vector3.zero, false);
            // 巨型飞轮在阶段 2 继续靠余惯性缓缓空转停下，增加物理连贯性
            heavyFlywheelSpeed = Mathf.Max(0f, heavyFlywheelSpeed - 22f * dt);
            heavyFlywheelAngle += heavyFlywheelSpeed * dt;
            visuals?.SetFlywheelTransmission(smallWheelAngle, heavyFlywheelAngle, heavyFlywheelSpeed / heavyCriticalSpeed, false, false, false);
            visuals?.SetSafetyLatch(0f, false, false, false, false);
            visuals?.SetThrottleLever(0.55f, 0.55f, false, false, false, false);

            bool live = phoneInput != null && phoneInput.SlewReady;
            var tiltNorm = live ? phoneInput.GetSlewTiltNormalized() : Vector2.zero;

            // 超时辅助只放宽锁相窗口，不施加无来源的阻尼力矩。
            var assist01 = Mathf.Clamp01((stageAge - 40f) / 24f);
            var effTolerance = Mathf.Lerp(slewLockToleranceDeg, 14f, assist01);
            var effMaxSpeed = Mathf.Lerp(slewLockMaxSpeed, 8.0f, assist01);

            if (blowoutCooldownTimer > 0f)
            {
                // 过载泄压期间：推进器彻底离线无法操作，同时严格保持当前真空角动量惯性滑行！
                blowoutCooldownTimer = Mathf.Max(0f, blowoutCooldownTimer - dt);
                stressLoad01 = Mathf.MoveTowards(stressLoad01, 0f, dt / Mathf.Max(0.4f, stressBlowoutDuration));
            }
            else
            {
                if (tiltNorm.sqrMagnitude > 0.004f)
                    stationAngularVel += tiltNorm * slewTorqueAccel * dt;

                stationAngularVel = Vector2.ClampMagnitude(stationAngularVel, 28f);
            }

            stationAngles += stationAngularVel * dt;
            stationAngles.x = Mathf.Repeat(stationAngles.x + 180f, 360f) - 180f;
            stationAngles.y = Mathf.Repeat(stationAngles.y + 180f, 360f) - 180f;

            var speed = stationAngularVel.magnitude;

            if (blowoutCooldownTimer <= 0f)
            {
                if (speed > stressSpeedThreshold)
                {
                    var over01 = Mathf.Clamp01((speed - stressSpeedThreshold) / 9f);
                    stressLoad01 = Mathf.Clamp01(stressLoad01 + (0.26f + over01 * stressBuildRate) * dt);
                }
                else
                {
                    stressLoad01 = Mathf.Max(0f, stressLoad01 - stressCoolRate * dt);
                }

                if (stressLoad01 >= 1f)
                {
                    blowoutCooldownTimer = stressBlowoutDuration;
                    sounds?.StressOverloadBlow();
                    visuals?.TriggerMechanicalShake(0.11f, 20f);
                    Terminal.Vibrate(VibratePreset.Impact, prio: 2);
                    // 推进器离线只停止施力，不改变空间站已拥有的角速度。
                    ShowToast(Local("⚠ 结构过载泄压！推进器强制冷却，空间站保持惯性滑行！"), EvaPalette.Bad);
                    if (!NarrativeDirector.IsPlayingId("SYS_L4_SLEW"))
                        NarrativeDirector.Play("SYS_L4_OVERLOAD", interrupt: false, cooldown: 4.0f);
                }
            }

            if (stressLoad01 > 0.3f && blowoutCooldownTimer <= 0f && Time.unscaledTime - lastStressVibAt > 0.38f)
            {
                lastStressVibAt = Time.unscaledTime;
                var amp = Mathf.Lerp(0.35f, 0.9f, stressLoad01);
                Terminal.Vibrate(new VibrateData
                {
                    Wave = new[] { new[] { 70f, amp }, new[] { 45f, 0f }, new[] { 60f, amp * 0.75f } },
                    Repeat = -1,
                    Prio = 1,
                });
            }

            visuals?.SetStationAttitude(stationAngles.x, stationAngles.y, Mathf.Clamp(-stationAngularVel.x * 0.16f, -4.5f, 4.5f));

            var errYaw = Mathf.DeltaAngle(stationAngles.x, escapeTargetAngles.x);
            var errPitch = Mathf.DeltaAngle(stationAngles.y, escapeTargetAngles.y);
            var errVec = new Vector2(errYaw, errPitch);
            var errDeg = errVec.magnitude;

            var inWindow = live && blowoutCooldownTimer <= 0f && errDeg <= effTolerance && speed <= effMaxSpeed;
            if (inWindow)
            {
                // 只观察玩家保持窗口，不在计时中代替玩家刹车。
                slewLockTimer += dt;
            }
            else
            {
                slewLockTimer = 0f;
            }

            var lock01 = Mathf.Clamp01(slewLockTimer / Mathf.Max(0.4f, slewLockHoldSec));
            sounds?.SetSlewWindow(lock01);
            var resonance01 = Mathf.Clamp01(1f - errDeg / 24f) * Mathf.Clamp01(1f - speed / 10f);

            visuals?.UpdateCameraRig(dt, stressLoad01 * 0.026f + (blowoutCooldownTimer > 0f ? 0.03f : 0f));
            sounds?.SetLoops(stressLoad01, resonance01, 0f, 0f);
            float thrust = blowoutCooldownTimer > 0f ? 0f : Mathf.Clamp01(tiltNorm.magnitude);
            StationAudio.Drive(StationCue.Thruster, thrust * .43f, .83f + thrust * .39f, tiltNorm.x * .50f);
            StationAudio.Drive(StationCue.Flywheel, Mathf.Clamp01(speed / 35f) * .23f, .72f + Mathf.Clamp01(speed / 42f) * .37f);
            hud?.SetSlewHud(true, errVec.normalized, errDeg, speed, lock01, stressLoad01, blowoutCooldownTimer > 0f, effTolerance, effMaxSpeed);
            hud?.SetScreenFx(0.09f + stressLoad01 * 0.12f, 0f, 0f);

            if (stageAge >= 14f)
                hud?.SetHint(Local("纯真空超大惯量！轻倾加速后不要超过应力红线，距目标还剩约 30° 时就提前向反方向反打刹停"));
            hud?.SetCenterMessage(live ? null : Local("等待终端运动数据 · 握稳手机，恢复转向控制"));

            if (lock01 >= 1f)
            {
                stationAngularVel = Vector2.zero;
                sounds?.LockChime();
                Terminal.Vibrate(VibratePreset.Confirm, prio: 2);
                ShowToast(Local("深空航向惯性刹停锁相！准备解除主点火总闸"), EvaPalette.Good);
                EnterStage(Stage.SafetyLatch);
            }
        }

        // ---------------------------------------------------------------------
        // 阶段 3a：右手下拉控制台中央主点火安全总闸
        // ---------------------------------------------------------------------

        private void UpdateSafetyLatch(float dt)
        {
            visuals?.UpdateCameraRig(dt);
            sounds?.SetLoops(0f, 0.2f, 0.1f, 0f);
            hud?.SetSlewHud(false, Vector2.zero, 0f, 0f, 0f, 0f, false);
            hud?.SetThrottleHud(false, false, false, false, 0f, 0f, 0f, false, false, 0f, 1f);
            hud?.SetScreenFx(0.11f, 0f, 0f);

            var handWorld = HandOnConsolePlane(out var vp, out var handReady, out var grab, out var pressed);
            var latchPos = visuals != null && visuals.safetyLatchHandle != null ? visuals.safetyLatchHandle.position : new Vector3(0.56f, 1.35f, -0.74f);
            var dist = Vector2.Distance(new Vector2(handWorld.x, handWorld.y), new Vector2(latchPos.x, latchPos.y));
            var hovering = handReady && dist <= 0.35f;

            if (!latchHeld && pressed && hovering)
            {
                latchHeld = true;
                latchPrevWorldY = handWorld.y;
                Terminal.Vibrate(VibratePreset.Tick);
            }
            if (!grab || !handReady) latchHeld = false;

            if (latchHeld)
            {
                var dy = latchPrevWorldY - handWorld.y;
                latchPrevWorldY = handWorld.y;
                if (dy > 0f) latchPull01 = Mathf.Clamp01(latchPull01 + dy / 0.34f);
            }

            visuals?.SetSafetyLatch(latchPull01, true, hovering, latchHeld, false);
            visuals?.SetThrottleLever(0.55f, 0.55f, false, false, false, false);
            visuals?.SetRedlinePin(0f, false, false, false, false);
            visuals?.UpdateGripper(handReady, latchHeld ? visuals.safetyLatchHandle.position : handWorld, latchHeld);
            hud?.SetReticle(handReady, vp, hovering, latchHeld, Local("安全总闸"));

            if (stageAge >= 12f)
                hud?.SetHint(Local("握拳抓住中右侧闪烁的安全总闸，直接向下拉到底"));

            if (latchPull01 >= 0.98f)
            {
                visuals?.SetSafetyLatch(1f, false, false, false, true);
                visuals?.TriggerMechanicalShake(0.045f, 22f);
                sounds?.LatchClunk();
                Terminal.Vibrate(VibratePreset.Confirm, prio: 2);
                ShowToast(Local("护罩已弹开！请立起手机啮合红色液压推杆"), EvaPalette.Warn);
                EnterStage(Stage.ThrottleDetent);
            }
        }

        // ---------------------------------------------------------------------
        // 阶段 3b：竖起手机啮合推杆（青色指令游标秒跟手机，铁杆沉重跟随）
        // ---------------------------------------------------------------------

        private void UpdateThrottleDetent(float dt)
        {
            visuals?.UpdateCameraRig(dt);
            sounds?.SetLoops(0f, 0.2f, 0.16f, 0f);
            hud?.SetReticle(false, Vector2.zero, false, false);
            visuals?.UpdateGripper(false, Vector3.zero, false);
            visuals?.SetSafetyLatch(1f, false, false, false, true);
            visuals?.SetRedlinePin(0f, true, false, false, false);

            var pitch = phoneInput != null ? phoneInput.UprightPitchDeg : 28f;
            hud?.SetCenterMessage(phoneInput != null && phoneInput.HasSignal ? null : Local("等待手机终端接入"));
            commandLever01 = Mathf.Clamp01((72f - pitch) / 56f);
            heavyLever01 = Mathf.MoveTowards(heavyLever01, commandLever01, dt * 0.55f);

            var ready = phoneInput != null && phoneInput.HasSignal && pitch >= detentMinPitchDeg && pitch <= 78f;
            visuals?.SetThrottleLever(heavyLever01, commandLever01, true, true, false, false);
            visuals?.SetThrottleGuides(true, ready, false, 0f);
            visuals?.SetArcProgress(0f, true);

            hud?.SetThrottleHud(true, true, false, false, 0f, commandLever01, pitch, stageAge >= 8f, false, 0f, trimZoneHalfWidth);
            hud?.SetScreenFx(0.12f, 0f, 0f);

            if (stageAge >= 8f)
                hud?.SetHint(phoneInput.UsingKeyboard ? Local("按住 S，把推杆拉回啮合位") : Local("将手机竖立朝向自己，把推杆拉回啮合位"));

            if (ready)
            {
                engagedPitchRefDeg = Mathf.Clamp(pitch, detentMinPitchDeg, 78f);
                sounds?.EngageClick();
                visuals?.TriggerMechanicalShake(0.032f, 28f);
                Terminal.Vibrate(VibratePreset.Tick, prio: 2);
                ShowToast(Local("咔哒！液压推杆已啮合 —— 向前压平手机推至 60% 限位锁"), EvaPalette.Good);
                EnterStage(Stage.ThrottlePreheat);
            }
        }

        // ---------------------------------------------------------------------
        // 阶段 3c：0% → 60% 重型液压预热推进，哐当撞停在 60% 机械安全限位销！
        // ---------------------------------------------------------------------

        private void UpdateThrottlePreheat(float dt)
        {
            if (!ThrottleAvailable()) return;
            visuals?.SetSafetyLatch(1f, false, false, false, true);
            visuals?.SetRedlinePin(0f, true, false, false, false);
            visuals?.UpdateGripper(false, Vector3.zero, false);

            var pitch = phoneInput != null ? phoneInput.UprightPitchDeg : 30f;
            commandLever01 = LeverCommand(pitch);
            var cappedTarget = Mathf.Min(commandLever01, 0.60f);

            // 实体红色铁杆以沉重液压速度追向指令游标，制造强烈通感重量！
            var prev = heavyLever01;
            heavyLever01 = Mathf.MoveTowards(heavyLever01, cappedTarget, dt * preheatHydraulicRate);
            var hydStrain = Mathf.Clamp01(Mathf.Abs(cappedTarget - heavyLever01) * 3.5f + Mathf.Abs(heavyLever01 - prev) / Mathf.Max(0.001f, dt * preheatHydraulicRate) * 0.6f);

            visuals?.UpdateCameraRig(dt, heavyLever01 * 0.015f + hydStrain * 0.012f);
            visuals?.SetThrottleLever(heavyLever01, commandLever01, true, true, true, false);
            visuals?.SetThrottleGuides(false, false, heavyLever01 < 0.48f, stageAge);
            visuals?.SetArcProgress(heavyLever01, true);
            visuals?.SetCabinAlert(0.95f, heavyLever01);

            sounds?.SetLoops(0f, 0f, Mathf.Lerp(0.18f, 0.58f, heavyLever01 / 0.6f), hydStrain);

            // 液压推动时的低沉脉动震动
            if (hydStrain > 0.25f && Time.unscaledTime - lastBurnVibAt > 0.34f)
            {
                lastBurnVibAt = Time.unscaledTime;
                Terminal.Vibrate(new VibrateData
                {
                    Wave = new[] { new[] { 120f, 0.32f + heavyLever01 * 0.35f } },
                    Repeat = -1,
                    Prio = 1,
                });
            }

            SyncPhoneThrust(heavyLever01);
            hud?.SetThrottleHud(true, true, true, false, heavyLever01, commandLever01, pitch, false, false, 0f, trimZoneHalfWidth);
            hud?.SetScreenFx(0.13f + heavyLever01 * 0.1f, 0f, 0f);

            if (stageAge >= 9f && heavyLever01 < 0.35f)
                hud?.SetHint(phoneInput.UsingKeyboard ? Local("按住 W，把推杆推到 60%") : Local("继续向前压平手机，把推杆推到 60%"));

            if (heavyLever01 >= 0.598f && commandLever01 >= 0.58f)
            {
                heavyLever01 = 0.60f;
                sounds?.HardStopClunk();
                visuals?.TriggerMechanicalShake(0.095f, 20f);
                Terminal.Vibrate(VibratePreset.Impact, prio: 2);
                ShowToast(Local("哐当！推杆被 60% 物理安全限位销死死卡住 —— 请用右手拔销解锁！"), EvaPalette.Bad);
                EnterStage(Stage.RedlineOverride);
            }
        }

        // ---------------------------------------------------------------------
        // 阶段 3d：推杆自动卡驻在 60%（左手可放松），右手抓住红色限位销向右拔出解锁！
        // ---------------------------------------------------------------------

        private void UpdateRedlineOverride(float dt)
        {
            visuals?.UpdateCameraRig(dt, 0.016f);
            sounds?.SetLoops(0f, 0f, 0.62f, 0f);
            sounds?.RedlineWarning(0.8f);
            visuals?.SetSafetyLatch(1f, false, false, false, true);
            visuals?.SetThrottleGuides(false, false, false, 0f);
            visuals?.SetArcProgress(0.60f, true);
            visuals?.SetThrottleLever(0.60f, 0.60f, false, true, true, true);

            var handWorld = HandOnConsolePlane(out var vp, out var handReady, out var grab, out var pressed);
            var pinPos = visuals != null && visuals.redlinePinHandle != null ? visuals.redlinePinHandle.position : new Vector3(0.32f, 1.32f, -0.74f);
            var dist = Vector2.Distance(new Vector2(handWorld.x, handWorld.y), new Vector2(pinPos.x, pinPos.y));
            var hovering = handReady && dist <= 0.34f;

            if (!pinHeld && pressed && hovering)
            {
                pinHeld = true;
                redlinePinPrevWorldX = handWorld.x;
                Terminal.Vibrate(VibratePreset.Tick);
            }
            if (!grab || !handReady) pinHeld = false;

            if (pinHeld)
            {
                var dx = handWorld.x - redlinePinPrevWorldX;
                redlinePinPrevWorldX = handWorld.x;
                if (dx > 0f) redlinePinPull01 = Mathf.Clamp01(redlinePinPull01 + dx / 0.24f);
            }

            visuals?.SetRedlinePin(redlinePinPull01, true, true, hovering, pinHeld);
            visuals?.UpdateGripper(handReady, pinHeld ? visuals.redlinePinHandle.position : handWorld, pinHeld);

            hud?.SetReticle(handReady, vp, hovering, pinHeld, Local("红色限位销"));
            hud?.SetThrottleHud(true, true, true, true, 0.60f, 0.60f, phoneInput != null ? phoneInput.UprightPitchDeg : 20f, false, false, 0f, trimZoneHalfWidth);
            hud?.SetScreenFx(0.18f, 0f, 0f);

            if (stageAge >= 8f)
                hud?.SetHint(Local("左手无需绷紧！右手握拳抓住推杆右侧闪烁的红色限位销，向右一口气拔出"));

            if (redlinePinPull01 >= 0.96f)
            {
                visuals?.SetRedlinePin(1f, false, false, false, false);
                visuals?.TriggerMechanicalShake(0.06f, 26f);
                sounds?.PinSnapBoom();
                Terminal.Vibrate(VibratePreset.Confirm, prio: 2);
                ShowToast(Local("过载限位销已拔除！压满油门，迎战 最大结构载荷 偏心推力！"), EvaPalette.Bad);
                EnterStage(Stage.ThrottleMaxQ);
            }
        }

        // ---------------------------------------------------------------------
        // 阶段 3e：60% → 100% 约 8–10 秒 最大结构载荷 抗偏矩高潮角力（窗外星海肉眼扯歪，偏出回落至 60%）
        // ---------------------------------------------------------------------

        private void UpdateThrottleMaxQ(float dt)
        {
            if (ignitionAnnouncePending)
            {
                ignitionAnnounceTimer += dt;
                visuals?.UpdateCameraRig(dt, 0.068f);
                visuals?.SetThrottleLever(1f, 1f, true, true, true, true);
                visuals?.SetArcProgress(1f, true);
                visuals?.SetCabinAlert(1f, 1f);
                visuals?.SetEarthScarIntensity(1f);
                sounds?.SetLoops(0.15f, 0f, 1f, 0.85f);
                SyncPhoneThrust(1f);
                hud?.SetThrottleHud(true, false, true, false, 1f, 1f, phoneInput != null ? phoneInput.UprightPitchDeg : 10f, false, true, 0f, trimZoneHalfWidth);
                hud?.SetScreenFx(0.42f, 0f, 0f);
                hud?.SetHint(null);
                if (!igniteVoiceStarted)
                {
                    bool waitingPre = (NarrativeDirector.IsPlayingOrQueued("GND_L4_FINAL") || NarrativeDirector.IsPlayingId("SYS_L4_GIMBAL")) && ignitionAnnounceTimer < 6.5f;
                    if (!waitingPre)
                    {
                        igniteReadyDelay += dt;
                        if (igniteReadyDelay >= 0.45f)
                        {
                            igniteVoiceStarted = true;
                            ignitionAnnounceTimer = 0f;
                            NarrativeDirector.Play("SYS_L4_IGNITE", interrupt: true);
                        }
                    }
                }
                else if (!NarrativeDirector.IsPlayingId("SYS_L4_IGNITE") || ignitionAnnounceTimer >= 2.5f)
                {
                    ignitionAnnouncePending = false;
                    EnterStage(Stage.SilenceBeat);
                }
                return;
            }
            if (!ThrottleAvailable()) return;
            hud?.SetReticle(false, Vector2.zero, false, false);
            visuals?.UpdateGripper(false, Vector3.zero, false);
            visuals?.SetSafetyLatch(1f, false, false, false, true);
            visuals?.SetRedlinePin(1f, false, false, false, false);
            visuals?.SetThrottleGuides(false, false, false, 0f);

            var pitch = phoneInput != null ? phoneInput.UprightPitchDeg : 10f;
            var rollDeg = phoneInput != null ? phoneInput.RightRollDeg : 0f;

            commandLever01 = LeverCommand(pitch);

            // 推力冲到 80% 时，受损喷口突然爆响并反向翻转偏心推力，把玩家拉入终极角力高潮！
            if (!recoilFlipped && heavyLever01 >= 0.80f)
            {
                recoilFlipped = true;
                recoilSign = -1f;
                sounds?.RecoilShiftBang(recoilSign);
                visuals?.TriggerMechanicalShake(0.13f, 24f);
                Terminal.Vibrate(VibratePreset.Impact, prio: 2);
                ShowToast(Local("⚠ 右舷喷口过载失压！偏心推力反向突变 —— 立刻向右掰回航向！"), EvaPalette.Bad);
                NarrativeDirector.Play("SYS_L4_GIMBAL");
            }

            if (!finalVoicePlayed && heavyLever01 >= 0.85f)
            {
                finalVoicePlayed = true;
                NarrativeDirector.Queue("GND_L4_FINAL");
            }

            // 后台隐性保底：挣扎超过 18 秒后逐步减轻偏矩并放大绿区
            var assist01 = Mathf.Clamp01((trimOffCenterTime - 10f) / 14f);
            var effTorque = Mathf.Lerp(asymmetricTorque, asymmetricTorque * 0.38f, assist01);
            var effTrimLimit = Mathf.Lerp(trimZoneHalfWidth, 0.86f, assist01);

            // 有惯性的偏矩动力学：偏心推力把船狠狠往 recoilSign 一侧扯，玩家必须反向明显倾手机对抗！
            var gust = 0.82f + 0.28f * Mathf.Sin(stageAge * 2.1f);
            var playerCounter = Mathf.Clamp(rollDeg / 18f, -1.25f, 1.25f);
            var netForce = recoilSign * effTorque * gust + playerCounter * 1.15f;
            trimVel = Mathf.Lerp(trimVel, netForce * 1.4f, 1f - Mathf.Exp(-dt * 4.5f));
            trimPos = Mathf.Clamp(trimPos + trimVel * dt - trimPos * dt * 1.6f, -1.35f, 1.35f);

            var inTrim = Mathf.Abs(trimPos) <= effTrimLimit;
            if (!inTrim) trimOffCenterTime += dt;

            // 真正的有张力进度：必须压满油门（> 0.80）且稳在绿区内，推力才沉重攀升；偏出绿区则缓缓掉回 60%！
            var pushingHard = commandLever01 >= 0.78f;
            var hydStrain = 0f;
            if (inTrim && pushingHard)
            {
                heavyLever01 = Mathf.MoveTowards(heavyLever01, 1f, dt * maxQClimbRate);
                hydStrain = 0.85f;
            }
            else if (!inTrim)
            {
                heavyLever01 = Mathf.MoveTowards(heavyLever01, 0.60f, dt * maxQBleedRate);
                hydStrain = 0.45f;
            }
            else
            {
                // 玩家没把手机压满，推力缓缓停滞或小幅回退
                heavyLever01 = Mathf.MoveTowards(heavyLever01, Mathf.Max(0.60f, commandLever01), dt * 0.04f);
            }

            // 视觉直击巨物角力：整个窗外星海与相机随偏矩肉眼歪斜！
            var visualTwistDeg = trimPos * 14f;
            visuals?.SetStationAttitude(stationAngles.x + trimPos * 22f, stationAngles.y, visualTwistDeg);
            visuals?.SetTrimTarget(true, trimPos);
            visuals?.SetCameraAnglesOffset(9f, -trimPos * 4.5f);

            var burn01 = Mathf.InverseLerp(0.60f, 1.0f, heavyLever01);
            var shake = Mathf.Lerp(0.022f, 0.068f, burn01) + (inTrim ? 0f : 0.032f);
            visuals?.UpdateCameraRig(dt, shake);
            visuals?.SetThrottleLever(heavyLever01, commandLever01, true, true, true, true);
            visuals?.SetArcProgress(heavyLever01, true);
            visuals?.SetCabinAlert(1f, Mathf.Lerp(0.75f, 1f, burn01));
            visuals?.SetEarthScarIntensity(Mathf.Lerp(0.78f, 1.0f, burn01));

            sounds?.SetLoops(inTrim ? 0.15f : 0.75f, 0f, Mathf.Lerp(0.65f, 1.0f, burn01), hydStrain);
            sounds?.SetTrim(trimPos, effTrimLimit, burn01);

            if (Time.unscaledTime - lastBurnVibAt > 0.30f)
            {
                lastBurnVibAt = Time.unscaledTime;
                var amp = Mathf.Lerp(0.55f, 1.0f, burn01);
                Terminal.Vibrate(new VibrateData
                {
                    Wave = new[] { new[] { 220f, amp }, new[] { 40f, inTrim ? amp * 0.6f : 0f } },
                    Repeat = -1,
                    Prio = 1,
                });
            }

            SyncPhoneThrust(heavyLever01);
            hud?.SetThrottleHud(true, false, true, false, heavyLever01, commandLever01, pitch, false, true, trimPos, effTrimLimit);
            hud?.SetScreenFx(0.18f + burn01 * 0.24f + (inTrim ? 0f : 0.1f), 0f, 0f);

            if (!pushingHard)
                hud?.SetHint(phoneInput.UsingKeyboard ? Local("按住 W，保持满推力") : Local("把手机向前压到底，保持满推力"));
            else if (!inTrim)
                hud?.SetHint(trimPos > 0f ? Local("船体向右偏歪！保持压平油门，同时用力向左倾斜手机掰回来！") : Local("船体向左偏歪！保持压平油门，同时用力向右倾斜手机掰回来！"));
            else
                hud?.SetHint(null);

            if (heavyLever01 >= 0.996f)
            {
                ignitionAnnouncePending = true;
                ignitionAnnounceTimer = 0f;
                igniteVoiceStarted = false;
                igniteReadyDelay = 0f;
                heavyLever01 = 1f;
                commandLever01 = 1f;
            }
        }

        // ---------------------------------------------------------------------
        // 结局衔接：0.5 秒极致静音 → 白光过曝 → 外部拉远镜头 → SIGNAL LOST → SECOND LIFE
        // ---------------------------------------------------------------------

        private void UpdateSilenceBeat()
        {
            visuals?.UpdateCameraRig(Time.deltaTime, 0f);
            hud?.SetScreenFx(0.05f, 0f, 0f);
            if (StationAudio.IgnitionDue(stageAge)) EnterStage(Stage.IgnitionFlash);
        }

        private void UpdateIgnitionFlash()
        {
            visuals?.UpdateCameraRig(Time.deltaTime, 0.11f);
            var flash = Mathf.Clamp01(stageAge / 0.18f);
            hud?.SetScreenFx(0.1f, flash, 0f);
            if (stageAge >= 0.72f) EnterStage(Stage.EndingExterior);
        }

        private void UpdateEndingExterior(float dt)
        {
            endingTimer += dt;
            visuals?.UpdateEndingShot(endingTimer);
            if (visuals != null && visuals.endingCamera != null && visuals.endingStation != null)
                sounds?.SetExteriorShot(visuals.endingCamera.transform, visuals.endingStation, dt);

            var refinedShot=visuals!=null&&visuals.artPresentation!=null;
            var flashFade = Mathf.Clamp01(1f - endingTimer / (refinedShot ? .65f : 1.15f));
            var noiseStart=refinedShot?6.6f:3.4f;
            var blackStart=refinedShot?7.6f:4.6f;
            var noise = endingTimer < noiseStart ? 0.08f : Mathf.Lerp(0.08f, 0.95f, (endingTimer - noiseStart) / 1.9f);
            var black = endingTimer < blackStart ? 0f : Mathf.Clamp01((endingTimer - blackStart) / 0.9f);
            hud?.SetScreenFx(noise, flashFade, black);

            if (endingTimer >= (refinedShot?ArkBurnEndingShot.Duration:5.6f)) EnterStage(Stage.EndingTitle);
        }

        private void UpdateEndingTitle(float dt)
        {
            endingTimer += dt;
            hud?.SetScreenFx(0.06f, 0f, 1f);

            if (endingTimer < 2.2f)
            {
                hud?.SetEndingTitle(true, OriginTitle, "", EvaPalette.White);
            }
            else if (endingTimer < 4.3f)
            {
                var p = (endingTimer - 2.2f) / 2.1f;
                var sb = new StringBuilder(OriginTitle.Length);
                var frameSeed = Mathf.FloorToInt(endingTimer * 24f);
                for (var i = 0; i < OriginTitle.Length; i++)
                {
                    if (i == 0 || i == 6 || i == 7)
                    {
                        sb.Append(FinalTitle[i]);
                    }
                    else
                    {
                        var lockAt = 0.2f + (i / (float)OriginTitle.Length) * 0.72f;
                        if (p >= lockAt) sb.Append(FinalTitle[i]);
                        else sb.Append(GlyphPool[(frameSeed * 7 + i * 13) % GlyphPool.Length]);
                    }
                }
                var col = Color.Lerp(EvaPalette.White, EvaPalette.Info, p);
                hud?.SetEndingTitle(true, sb.ToString(), "", col);
            }
            else
            {
                if (!finalTitleShown)
                {
                    finalTitleShown = true;
                    StationAudio.EndTexture(StationCue.Reply, .40f);
                    Terminal.Set("status", FinalTitle);
                }
                if (endingTimer < CompletionPageAt)
                    hud?.SetEndingTitle(true, FinalTitle, "", EvaPalette.Info);
                else if (!completionPageShown)
                {
                    completionPageShown = true;
                    hud?.ShowCompletion();
                    PushPhoneScreen();
                }
            }
        }

        // ---------------------------------------------------------------------
        // 工具方法
        // ---------------------------------------------------------------------

        private Vector3 HandOnConsolePlane(out Vector2 viewport, out bool ready, out bool grabbing, out bool pressed)
        {
            ready = arm != null && arm.Ready && arm.Tracking;
            grabbing = ready && arm.Grabbing;
            // Touch has no hover: the filtered cursor reaches the target a few frames after finger-down.
            pressed = grabbing && (!prevGrab || arm.Source == ArmInputRouter.InputSource.PhoneTouch);
            var pos = arm != null ? arm.Position : new Vector2(0.5f, 0.5f);
            viewport = new Vector2(Mathf.Clamp01(pos.x), 1f - Mathf.Clamp01(pos.y));
            if (visuals == null || visuals.mainCamera == null) return new Vector3(0f, 1.15f, -0.74f);
            var cam = visuals.mainCamera;
            var planeZ = -0.74f;
            var ray = cam.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            var t = Mathf.Abs(ray.direction.z) > 1e-4f ? (planeZ - ray.origin.z) / ray.direction.z : 1.4f;
            return ray.origin + ray.direction * Mathf.Clamp(t, 0.4f, 3.2f);
        }

        private float LeverCommand(float pitch)
        {
            // Allow the handset to settle in the rear detent before measuring its forward stroke.
            if (!leftDetent)
            {
                engagedPitchRefDeg = Mathf.Max(engagedPitchRefDeg, Mathf.Min(pitch, 78f));
                leftDetent = pitch < engagedPitchRefDeg - 3f;
            }
            return Mathf.Clamp01((engagedPitchRefDeg - pitch) / Mathf.Max(20f, throttleSweepDeg));
        }

        private bool ThrottleAvailable()
        {
            bool live = phoneInput != null && phoneInput.HasSignal;
            if (!live) throttlePickup = true;
            if (!throttlePickup)
            {
                if (resumeLeverAt < 0f) return true;
                if (LeverCommand(phoneInput.UprightPitchDeg) < resumeLeverAt) return false;
                resumeLeverAt = -1f;
                hud?.SetCenterMessage(null);
                PushPhoneScreen();
                return true;
            }
            sounds?.SetLoops(0f, 0f, 0f, 0f);
            string hint = live ? Local("重新立起手机接管推杆 · 当前推力已保留") : Local("等待手机恢复 · 当前推力已保留");
            hud?.SetCenterMessage(hint);
            if (!live || phoneInput.UprightPitchDeg < detentMinPitchDeg || phoneInput.UprightPitchDeg > 78f) return false;
            engagedPitchRefDeg = phoneInput.UprightPitchDeg;
            leftDetent = false;
            throttlePickup = false;
            resumeLeverAt = CurrentStage == Stage.ThrottleMaxQ ? .78f : heavyLever01;
            hud?.SetCenterMessage(Local("向前压回当前档位，继续加推"));
            sounds?.EngageClick();
            PushPhoneScreen();
            return false;
        }

        private void SyncPhoneThrust(float value01)
        {
            var pct = Mathf.RoundToInt(Mathf.Clamp01(value01) * 100f);
            if (Time.unscaledTime >= phoneSetAt && pct != lastSentThrustPct && Terminal.IsOnline)
            {
                phoneSetAt = Time.unscaledTime + 0.12f;
                lastSentThrustPct = pct;
                Terminal.Set("thrust", pct);
            }
        }

        private void PushPhoneScreen()
        {
            if (!Terminal.IsOnline) return;
            switch (CurrentStage)
            {
                case Stage.Jettison:
                case Stage.JettisonDeparture:
                    Terminal.Screen(new ScreenData
                    {
                        Id = "ark_jettison",
                        Touch = arm != null && arm.Source == ArmInputRouter.InputSource.PhoneTouch,
                        Theme = Theme.Alert,
                        Widgets = new List<Widget>
                        {
                            Widget.Text("status", Local("紧急起航 · 阶段 1/3"), Local("快速摇小手轮带动重型飞轮"), span: 3),
                            Widget.Led("led", Local("抛离锁"), "warn"),
                        },
                    });
                    break;
                case Stage.Slew:
                    Terminal.Screen(new ScreenData
                    {
                        Id = "ark_slew",
                        Theme = Theme.Alert,
                        Widgets = new List<Widget>
                        {
                            Widget.Text("status", Local("整站真空转向 · 阶段 2/3"), Local("轻推加速 · 提前反打刹停"), span: 3),
                            Widget.Led("led", Local("应力"), "blink"),
                            Widget.Button(CalibrateWidget, Local("校准手机"), span: 4),
                        },
                    });
                    break;
                case Stage.SafetyLatch:
                    Terminal.Screen(new ScreenData
                    {
                        Id = "ark_latch",
                        Touch = arm != null && arm.Source == ArmInputRouter.InputSource.PhoneTouch,
                        Theme = Theme.Alert,
                        Widgets = new List<Widget>
                        {
                            Widget.Text("status", Local("主引擎解锁 · 阶段 3/3"), Local("右手下拉主点火安全总闸"), span: 3),
                            Widget.Led("led", Local("保险"), "crit"),
                        },
                    });
                    break;
                case Stage.ThrottleDetent:
                    Terminal.Screen(new ScreenData
                    {
                        Id = "ark_detent",
                        Theme = Theme.Alert,
                        Widgets = new List<Widget>
                        {
                            Widget.Gauge("thrust", Local("主引擎液压"), 0f, 100f, 0f, "%", span: 2),
                            Widget.Text("status", Local("推力杆接管"), Local("立起手机啮合推杆"), span: 2),
                        },
                    });
                    break;
                case Stage.ThrottlePreheat:
                    Terminal.Screen(new ScreenData
                    {
                        Id = "ark_preheat",
                        Theme = Theme.Alert,
                        Widgets = new List<Widget>
                        {
                            Widget.Gauge("thrust", Local("主引擎液压"), 0f, 100f, Mathf.RoundToInt(heavyLever01 * 100f), "%", span: 2),
                            Widget.Text("status", Local("已啮合"), throttlePickup ? Local("立起手机恢复推力控制") :
                                resumeLeverAt >= 0 ? Local("向前压回当前档位") : Local("向前压平推至 60% 限位"), span: 2),
                        },
                    });
                    break;
                case Stage.RedlineOverride:
                    Terminal.Screen(new ScreenData
                    {
                        Id = "ark_pin",
                        Touch = arm != null && arm.Source == ArmInputRouter.InputSource.PhoneTouch,
                        Theme = Theme.Alert,
                        Widgets = new List<Widget>
                        {
                            Widget.Gauge("thrust", Local("锁定在 60%"), 0f, 100f, 60f, "%", span: 2),
                            Widget.Text("status", Local("机械限位"), Local("右手拔出红色限位销！"), span: 2),
                        },
                    });
                    break;
                case Stage.ThrottleMaxQ:
                    Terminal.Screen(new ScreenData
                    {
                        Id = "ark_maxq",
                        Theme = Theme.Alert,
                        Widgets = new List<Widget>
                        {
                            Widget.Gauge("thrust", Local("最大结构载荷 推力"), 0f, 100f, Mathf.RoundToInt(heavyLever01 * 100f), "%", span: 2),
                            Widget.Text("status", Local("过载角力"), throttlePickup ? Local("立起手机恢复推力控制") :
                                resumeLeverAt >= 0 ? Local("向前压回当前档位") : Local("压满油门 + 左右掰回航向"), span: 2),
                        },
                    });
                    break;
                case Stage.SilenceBeat:
                case Stage.IgnitionFlash:
                case Stage.EndingExterior:
                    Terminal.Screen(new ScreenData
                    {
                        Id = "ark_ignition", Theme = Theme.Alert,
                        Widgets = { Widget.Gauge("thrust", Local("主引擎推力"), 0f, 100f, 100f, "%", 4) }
                    });
                    break;
                case Stage.EndingTitle:
                    if (completionPageShown)
                    {
                        Terminal.Screen(new ScreenData
                        {
                            Id = "ark_complete", Theme = Theme.Normal,
                            Widgets = {
                                Widget.Text("status", "SECOND LIFE", Local("恭喜通关！"), 4),
                                Widget.Button(ReturnWidget, ReturnToLobby != null ? Local("返回大厅") : Local("再玩一次"), 4)
                            }
                        });
                        break;
                    }
                    Terminal.Screen(new ScreenData
                    {
                        Id = "ark_lost",
                        Theme = Theme.Dark,
                        Widgets = new List<Widget>
                        {
                            Widget.Text("status", "SL-1", finalTitleShown ? FinalTitle : OriginTitle, span: 4, mono: true),
                        },
                    });
                    break;
            }
        }

        private static void SendIgnitionShockwave()
        {
            Terminal.Vibrate(new VibrateData
            {
                Wave = new[]
                {
                    new[] { 180f, 0.55f },
                    new[] { 420f, 1.0f },
                    new[] { 650f, 0.95f },
                    new[] { 550f, 0.7f },
                    new[] { 450f, 0.4f },
                    new[] { 250f, 0.18f },
                },
                Repeat = -1,
                Prio = 2,
            });
        }

        private void ShowToast(string text, Color color)
        {
            toastText = text;
            toastColor = color;
            toastUntil = Time.unscaledTime + 3.4f;
            hud?.SetToast(toastText, toastColor);
        }
    }
}
