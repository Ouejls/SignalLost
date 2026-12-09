using static SignalLost.Core.UI.ExhibitLanguage;
using SignalLost.Core.Arm;
using SignalLost.Core.UI;
using SignalLost.Prototypes.Level1Maintenance;
using SignalLost.Prototypes.Level4Eva;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    /// <summary>One task, one instrument: the terminal's flight modes share L1's HUD language.</summary>
    public sealed class ArkBurnHud : MonoBehaviour
    {
        private ArkBurnLevel level;
        private CoreHud core;
        private Font font;
        private RectTransform root, instrumentRoot, settingsPanel, connectionPanel, guideRoot, trimLane;
        private Text settingsStatusText, connectionText, helpLine, trimText, interruptionText;
        private Image trimDot;
        private const float TrimWidth = 760f;
        private const float TrimHeight = 44f;
        private RectTransform trimZone, direction;
        private ArkBurnPhoneGuideGraphic phoneGuide;
        private MaintenanceTaskBanner taskBanner;
        private ArkBurnInstrument instrument;
        private ArkBurnFlightDemo flightDemo;
        private ArkBurnSteeringMap steeringMap;
        private RectTransform slewCalibrate;
        private Text slewCalibrateLabel;
        private float calibrationMessageUntil;
        private ExhibitionPage completionPage;
        private bool settingsOpen, connectionOpen, gameplayVisible = true;
        private bool focused, held, flywheelVisible, slewVisible, throttleVisible, showTrim, showGuide, calibratingBefore;
        private string targetName, taskKey, objective, interruption;
        private float flywheelSpeed, command, thrust, pitch, angleError, angularSpeed, lockProgress, stress, trim, trimLimit;
        private float tolerance, maxLockSpeed, completionUntil, calibrationUntil;
        private bool cooldown, engaged, waitingPin;
        private Vector2 escapeDirection;
        private Vector2 angularVelocity;
        private ArkBurnInstrument.Reading completion;
        private RawImage noiseOverlay;
        private Texture2D noiseTexture;
        private Image flashOverlay, blackOverlay;
        private Text endingTitleText, endingSubText;
        private float shotFade, fxBlack;

        private void Awake()
        {
            level = GetComponent<ArkBurnLevel>();
            font = CoreHud.Typeface;
            root = (RectTransform)CoreHud.CreateCanvas(transform, "ArkBurnHUD", null, 20, true).transform;
            BuildNoiseLayer();
            core = CoreHud.Build(root);
            root.Find("Feedback").gameObject.SetActive(false);
            taskBanner = core.Header.gameObject.AddComponent<MaintenanceTaskBanner>();
            taskBanner.LevelTitle = Local("第四关 · 方舟点火");
            taskBanner.CalibrationTitle = Local("ARK-04 / 机械臂校准");
            taskBanner.Initialize();
            BuildInstrument();
            BuildControls();
            flightDemo = ArkBurnFlightDemo.Create(root);
            steeringMap = ArkBurnSteeringMap.Create(root);
            slewCalibrate = CoreHud.Plate(root, "CalibrateSlew", new Vector2(.81f, .121f), new Vector2(.975f, .18f));
            var surface = slewCalibrate.GetComponent<Image>();
            surface.color = new Color(.07f, .21f, .24f, .96f);
            surface.raycastTarget = true;
            var calibrate = slewCalibrate.gameObject.AddComponent<Button>();
            calibrate.targetGraphic = surface;
            calibrate.onClick.AddListener(level.RecalibratePhone);
            slewCalibrateLabel = CoreHud.Label(slewCalibrate, "Label", 23, CoreHud.Cyan, Vector2.zero, Vector2.one);
            slewCalibrate.gameObject.SetActive(false);
            BuildEndingLayer();
        }

        private void OnDestroy()
        {
            if (noiseTexture != null) Destroy(noiseTexture);
        }

        private void BuildNoiseLayer()
        {
            const int w = 320, h = 180;
            noiseTexture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            var rng = new System.Random(2026);
            var px = new Color32[w * h];
            for (var i = 0; i < px.Length; i++)
            {
                var scan = (i / w) % 3 == 0;
                if (rng.NextDouble() < 0.16)
                {
                    var v = (byte)rng.Next(130, 255);
                    px[i] = new Color32(v, v, v, (byte)rng.Next(80, 210));
                }
                else
                {
                    px[i] = scan ? new Color32(0, 6, 10, 75) : new Color32(0, 0, 0, 0);
                }
            }
            noiseTexture.SetPixels32(px);
            noiseTexture.Apply();
            noiseOverlay = Stretch<RawImage>("SignalNoise");
            noiseOverlay.texture = noiseTexture;
            noiseOverlay.color = new Color(1f, 1f, 1f, 0f);
            noiseOverlay.raycastTarget = false;
        }

        private void BuildInstrument()
        {
            instrumentRoot = Node(root, "FlightInstrument", Vector2.zero, new Vector2(640, 280));
            instrumentRoot.localScale = Vector3.one * MaintenanceArcIndicator.InstrumentScale;
            instrument = instrumentRoot.gameObject.AddComponent<ArkBurnInstrument>();
            instrument.raycastTarget = false;
            trimLane = Panel(root, "TrimLane", new Vector2(.5f, .5f), new Vector2(0, 238), new Vector2(TrimWidth, TrimHeight));
            trimLane.GetComponent<Image>().color = new Color(.055f, .065f, .075f, .72f);
            trimZone = Panel(trimLane, "AllowedTrim", new Vector2(.5f, .5f), Vector2.zero, new Vector2(230, TrimHeight));
            trimZone.GetComponent<Image>().color = new Color(.4f, 1, .55f, .32f);
            trimDot = Panel(trimLane, "ActualTrim", new Vector2(.5f, .5f), Vector2.zero, new Vector2(10, 64)).GetComponent<Image>();
            trimText = InstrumentLabel(root, "TrimLabel", new Vector2(0, 291), new Vector2(800, 38));
            direction = Node(root, "EscapeDirection", Vector2.zero, new Vector2(48, 52));
            var arrow = direction.gameObject.AddComponent<ArkBurnDirectionGraphic>();
            arrow.raycastTarget = false;
            arrow.color = MaintenanceHud.Cyan;
            guideRoot = Node(root, "PhonePickupGuide", new Vector2(0, -320), new Vector2(190, 115));
            guideRoot.gameObject.AddComponent<CanvasRenderer>();
            phoneGuide = guideRoot.gameObject.AddComponent<ArkBurnPhoneGuideGraphic>();
            phoneGuide.color = MaintenanceHud.Cyan;
            phoneGuide.raycastTarget = false;
            interruptionText = InstrumentLabel(root, "InputInterrupted", new Vector2(0, -355), new Vector2(1000, 76));
            var backing = interruptionText.gameObject.AddComponent<Shadow>();
            backing.effectColor = new Color(.02f, .03f, .04f, .95f);
            backing.effectDistance = new Vector2(2, -2);
            helpLine = Label(root, "Help", Local("R 重置 · C 校准手机 · Shift+C 校准手势 · Shift+K 跳步 · Tab 切输入 · W/S 推杆 A/D 配平 · F8 跳关 · F10 待机"), 17, EvaPalette.Muted, new Vector2(0, -504), new Vector2(1500, 32), true);
        }

        private Text InstrumentLabel(Transform parent, string name, Vector2 at, Vector2 size)
        {
            var text = Label(parent, name, "", 25, MaintenanceHud.Cyan, at, size, true);
            text.alignment = TextAnchor.MiddleCenter;
            return text;
        }

        private static RectTransform Node(Transform parent, string name, Vector2 at, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = at;
            rect.sizeDelta = size;
            return rect;
        }

        private void BuildControls()
        {
            core.StaffOnly(helpLine.gameObject);
            var bar = Panel(root, "Controls", new Vector2(1f, 0f), new Vector2(-20f, 18f), new Vector2(280f, 54f));
            bar.pivot = new Vector2(1f, 0f);
            core.StaffOnly(bar.gameObject);
            Button(bar, "InputBtn", Local("输入设置"), new Vector2(-146f, 0f), new Vector2(126f, 38f), () => { settingsOpen = !settingsOpen; connectionOpen = false; SyncPopups(); });
            Button(bar, "ConnBtn", Local("连接终端"), new Vector2(-10f, 0f), new Vector2(126f, 38f), () => { connectionOpen = !connectionOpen; settingsOpen = false; SyncPopups(); });

            settingsPanel = Panel(root, "SettingsPanel", new Vector2(1f, 0f), new Vector2(-20f, 80f), new Vector2(340f, 300f));
            settingsPanel.pivot = new Vector2(1f, 0f);
            settingsStatusText = Label(settingsPanel, "Status", "", 19, EvaPalette.Info, new Vector2(0f, -14f), new Vector2(310f, 54f));
            Button(settingsPanel, "HandSrc", Local("手势机械臂"), new Vector2(-18f, -76f), new Vector2(304f, 38f), () => level.SelectArmSource(ArmInputRouter.InputSource.Hand));
            Button(settingsPanel, "MouseSrc", Local("键鼠（调试）"), new Vector2(-18f, -122f), new Vector2(304f, 38f), () => level.SelectArmSource(ArmInputRouter.InputSource.KeyboardMouse));
            Button(settingsPanel, "CalHand", Local("重新校准手势"), new Vector2(-18f, -168f), new Vector2(304f, 38f), level.RecalibrateArm);
            Button(settingsPanel, "CalPhone", Local("重新校准手机倾斜"), new Vector2(-18f, -214f), new Vector2(304f, 38f), level.RecalibratePhone);
            Button(settingsPanel, "ConsoleBtn", Local("打开手势控制台"), new Vector2(-18f, -258f), new Vector2(304f, 34f), () => HandTransport.Instance?.OpenConsole(false));

            connectionPanel = Panel(root, "ConnectionPanel", new Vector2(1f, 0f), new Vector2(-20f, 80f), new Vector2(380f, 200f));
            connectionPanel.pivot = new Vector2(1f, 0f);
            connectionText = Label(connectionPanel, "ConnText", "", 20, EvaPalette.White, new Vector2(0f, -16f), new Vector2(348f, 168f));
            connectionText.alignment = TextAnchor.UpperLeft;
            SyncPopups();
        }

        private void BuildEndingLayer()
        {
            flashOverlay = Stretch<Image>("IgnitionFlash");
            flashOverlay.color = new Color(1f, 0.98f, 0.94f, 0f);
            flashOverlay.raycastTarget = false;

            blackOverlay = Stretch<Image>("EndingBlack");
            blackOverlay.color = new Color(0f, 0f, 0f, 0f);
            blackOverlay.raycastTarget = false;

            endingTitleText = Label(root, "EndingTitle", "", 92, EvaPalette.White, new Vector2(0f, 22f), new Vector2(1400f, 140f), anchorCenter: true);
            endingTitleText.fontStyle = FontStyle.Bold;
            endingTitleText.gameObject.SetActive(false);

            endingSubText = Label(root, "EndingSub", "", 24, EvaPalette.Muted, new Vector2(0f, -92f), new Vector2(900f, 44f), anchorCenter: true);
            endingSubText.gameObject.SetActive(false);
        }

        public void SetGameplayVisible(bool visible)
        {
            gameplayVisible = visible;
            steeringMap.gameObject.SetActive(false);
            slewCalibrate.gameObject.SetActive(false);
            if (completionPage != null) completionPage.gameObject.SetActive(false);
            core.Header.gameObject.SetActive(visible);
            instrumentRoot.gameObject.SetActive(visible);
            if (visible)
            {
                taskBanner.ResetPresentation();
                focused = held = flywheelVisible = slewVisible = throttleVisible = false;
                completionUntil = calibrationUntil = 0;
                calibratingBefore = false;
                completion = default;
            }
            else
            {
                interruption = null;
                flightDemo.gameObject.SetActive(false);
                completionUntil = 0;
                if (level.CurrentStage == ArkBurnLevel.Stage.SilenceBeat)
                {
                    // The simulation has already locked the lever. Show its final
                    // result during the existing silence, without delaying ignition.
                    HoldCompletion(Reading(100, 100, 1, Local("液压推力 / %"), Local("手机指令 / %"), Local("推杆已锁定 · 主引擎点火")));
                    completionUntil = Time.unscaledTime + .45f;
                    instrumentRoot.gameObject.SetActive(true);
                    instrument.Present(completion, 1);
                }
            }
            SyncAuxiliaryVisibility(false, false, false);
            interruptionText.gameObject.SetActive(false);
        }

        public void SetHeader(string message, int activeStepIndex)
        {
            // Stage identity, not a changing percentage or count, triggers a banner transition.
            taskKey = level.CurrentStage.ToString();
            objective = level.CurrentStage switch
            {
                ArkBurnLevel.Stage.Jettison => Local("同向摇动手轮 · 抛离受损舱段"),
                ArkBurnLevel.Stage.JettisonDeparture => Local("舱段已脱离 · 前往推进操作台"),
                ArkBurnLevel.Stage.Slew => Local("倾斜手机转向，对准目标航向"),
                ArkBurnLevel.Stage.SafetyLatch => Local("下拉主点火安全总闸"),
                ArkBurnLevel.Stage.ThrottleDetent => Local("立起手机 · 啮合液压推杆"),
                ArkBurnLevel.Stage.ThrottlePreheat => Local("向前压平手机 · 推至 60% 限位"),
                ArkBurnLevel.Stage.RedlineOverride => Local("向右拔出红色限位销"),
                ArkBurnLevel.Stage.ThrottleMaxQ => Local("压满油门 · 左右倾斜配平"),
                _ => message,
            };
        }

        // Only interrupted input gets a separate message. Routine instructions belong
        // to the task and the instrument; transient success is held in the same arcs.
        public void SetCenterMessage(string message) => interruption = message;
        public void SetHint(string message) { }
        public void SetToast(string message, Color color) { }

        public void SetReticle(bool visible, Vector2 viewportPos, bool hovering, bool grabbing, string name = null)
        {
            focused = grabbing || (visible && hovering);
            held = grabbing;
            targetName = name;
        }

        public void SetFlywheelHud(bool visible, float heavySpeed01, float smallInput01)
        {
            flywheelVisible = visible;
            flywheelSpeed = Mathf.Clamp01(heavySpeed01);
            if (!visible && heavySpeed01 >= 1)
                HoldCompletion(Reading(100, 100, 1, Local("飞轮转速 / %"), Local("临界转速 / %"), Local("临界转速已达成 · 舱段脱离"), true));
        }

        public void SetSlewHud(bool visible, Vector2 dirToEscape, float angleErrorDeg, float speed,
            float lockProgress01, float stressLoad01, bool blowoutCooldown, float lockTolerance = 8.5f,
            float lockMaxSpeed = 4.2f, Vector2 angularVelocityDegPerSec = default)
        {
            slewVisible = visible;
            if (!visible) return;
            escapeDirection = dirToEscape;
            angularVelocity = angularVelocityDegPerSec;
            angleError = angleErrorDeg;
            angularSpeed = speed;
            lockProgress = lockProgress01;
            stress = Mathf.Clamp01(stressLoad01);
            cooldown = blowoutCooldown;
            tolerance = lockTolerance;
            maxLockSpeed = lockMaxSpeed;
            if (lockProgress01 >= 1)
            {
                var done = SlewReading();
                done.Caption = Local("航向已锁定");
                HoldCompletion(done);
            }
        }

        public void SetThrottleHud(bool visible, bool showGuideCard, bool isEngaged, bool pin,
            float actualThrust01, float command01, float phonePitchDeg, bool emphasizeStandUp,
            bool trimVisible, float trimOffsetNorm, float trimLimitNorm)
        {
            throttleVisible = visible;
            if (!visible) return;
            showGuide = showGuideCard && !pin && !trimVisible;
            engaged = isEngaged;
            waitingPin = pin;
            thrust = Mathf.Clamp01(actualThrust01);
            command = Mathf.Clamp01(command01);
            pitch = phonePitchDeg;
            showTrim = trimVisible;
            trim = trimOffsetNorm;
            trimLimit = trimLimitNorm;
            phoneGuide.mode = engaged ? ArkBurnPhoneGuideGraphic.Mode.PushForward : ArkBurnPhoneGuideGraphic.Mode.StandUpright;
            phoneGuide.emphasis = emphasizeStandUp ? 1.15f : 1;
        }

        private void HoldCompletion(ArkBurnInstrument.Reading value)
        {
            completion = value;
            completionUntil = Time.unscaledTime + .65f;
        }

        private ArkBurnInstrument.Reading Reading(float left, float right, float fill, string leftLabel,
            string rightLabel, string caption, bool reference = false)
        {
            return new ArkBurnInstrument.Reading
            {
                Focused = true, Held = held, Visible = true, Left = left, Right = right,
                Fill = fill, LeftLabel = leftLabel, RightLabel = rightLabel, Caption = caption,
                Thrust = level.CurrentStage is ArkBurnLevel.Stage.SafetyLatch or ArkBurnLevel.Stage.ThrottlePreheat
                    or ArkBurnLevel.Stage.RedlineOverride or ArkBurnLevel.Stage.ThrottleMaxQ or ArkBurnLevel.Stage.SilenceBeat,
                HalfSeparation = level.CurrentStage is ArkBurnLevel.Stage.Jettison or ArkBurnLevel.Stage.JettisonDeparture
                    ? ArkBurnInstrument.FlywheelHalfSeparation : 0,
                LeftColor = fill >= 1 ? MaintenanceHud.Good : MaintenanceHud.Cyan,
                RightColor = reference || fill >= 1 ? MaintenanceHud.Good : MaintenanceHud.Cyan,
            };
        }

        private ArkBurnInstrument.Reading SlewReading()
        {
            var value = Reading(angleError, angularSpeed, lockProgress, Local("航向误差 / °"), Local("角速度 / °/s"),
                cooldown ? Local("推进器冷却 · 惯性滑行") : lockProgress > 0 ? string.Format(Local("保持稳定 · 锁相 {0:000}%"), lockProgress * 100)
                : "");
            value.ShowLoad = true;
            value.Load = stress;
            value.Cooling = cooldown;
            value.DecimalLeft = value.DecimalRight = true;
            value.LeftColor = angleError <= tolerance ? MaintenanceHud.Good : MaintenanceHud.Cyan;
            value.RightColor = angularSpeed <= maxLockSpeed ? MaintenanceHud.Good : MaintenanceHud.Cyan;
            return value;
        }

        private ArkBurnInstrument.Reading CurrentReading()
        {
            if (Time.unscaledTime < completionUntil) return completion;
            if (slewVisible) return SlewReading();
            if (level.CurrentStage == ArkBurnLevel.Stage.SafetyLatch)
            {
                var latch = Reading(0, 0, 0, Local("液压推力 / %"), Local("手机指令 / %"), Local("安全总闸 · 向下拉 ↓"));
                latch.Focused = focused;
                latch.IndependentFocus = true;
                return latch;
            }
            if (throttleVisible)
            {
                if (waitingPin)
                {
                    var pin = Reading(thrust * 100, command * 100, thrust, Local("液压推力 / %"), Local("手机指令 / %"), Local("红色限位销 · 向右拔 →"));
                    pin.Focused = focused;
                    pin.IndependentFocus = true;
                    return pin;
                }
                if (!engaged)
                {
                    var pickup = Reading(pitch, level.detentMinPitchDeg, 0, Local("手机仰角 / °"), Local("啮合起点 / °"), Local("立起手机 · 进入啮合位"), true);
                    return pickup;
                }
                var value = Reading(thrust * 100, command * 100, thrust,
                    Local("液压推力 / %"), Local("手机指令 / %"), showTrim ? Local("压满油门 · 保持配平") : Local("向前压平 · 液压推杆追随中"));
                // The command is a measurement, not the green target/limit reference.
                value.RightColor = MaintenanceHud.Cyan;
                if (showTrim)
                {
                    value.Trim = true;
                    value.TrimAligned = Mathf.Abs(trim) <= trimLimit;
                    value.Fill = thrust >= .996f ? 1 : Mathf.Min(value.Fill, .999f);
                    value.LeftColor = thrust >= .996f ? MaintenanceHud.Good : MaintenanceHud.Cyan;
                }
                return value;
            }
            if (flywheelVisible && (focused || held))
                return Reading(flywheelSpeed * 100, 100, flywheelSpeed, Local("飞轮转速 / %"), Local("临界转速 / %"), Local("小手轮 · 持续同向画圈"), true);
            return new ArkBurnInstrument.Reading
            {
                Focused = focused, Held = held,
                Caption = targetName == Local("安全总闸") ? Local("安全总闸 · 向下拉 ↓") : Local("红色限位销 · 向右拔 →"),
            };
        }

        private void SyncAuxiliaryVisibility(bool trimming, bool guide, bool arrow)
        {
            trimLane.gameObject.SetActive(trimming);
            trimText.gameObject.SetActive(trimming);
            guideRoot.gameObject.SetActive(guide);
            direction.gameObject.SetActive(arrow);
        }

        public void SetScreenFx(float noiseAlpha, float flashAlpha, float blackAlpha)
        {
            if (noiseOverlay != null)
            {
                noiseOverlay.color = new Color(1f, 1f, 1f, Mathf.Clamp01(noiseAlpha));
                noiseOverlay.uvRect = new Rect(Random.value, Random.value, 1f, 1f);
            }
            if (flashOverlay != null)
                flashOverlay.color = new Color(1f, 0.98f, 0.94f, Mathf.Clamp01(flashAlpha));
            fxBlack = Mathf.Clamp01(blackAlpha);
            SetShotFade(shotFade);
        }

        public void SetFlightDemo(ArkBurnLevel.Stage stage, float elapsed)
        {
            if (gameplayVisible) flightDemo?.SetElapsed(stage, elapsed);
            else flightDemo?.gameObject.SetActive(false);
        }

        public void SetShotFade(float alpha)
        {
            shotFade = Mathf.Clamp01(alpha);
            if (blackOverlay != null) blackOverlay.color = new Color(0f, 0f, 0f, Mathf.Max(fxBlack, shotFade));
        }

        public void SetEndingTitle(bool visible, string mainTitle, string subtitle, Color titleColor)
        {
            endingTitleText.gameObject.SetActive(visible);
            endingSubText.gameObject.SetActive(visible && !string.IsNullOrEmpty(subtitle));
            if (!visible) return;
            endingTitleText.text = mainTitle;
            endingTitleText.color = titleColor;
            endingSubText.text = subtitle ?? "";
        }

        public void ShowCompletion()
        {
            SetEndingTitle(false, "", "", EvaPalette.White);
            if (completionPage == null) completionPage = ExhibitionPage.Completion(root, level.FinishRun, level.ReturnToLobby != null);
            completionPage.RefreshLanguage();
            completionPage.gameObject.SetActive(true);
        }

        public void ShowCalibrationResult(string message)
        {
            slewCalibrateLabel.text = message;
            calibrationMessageUntil = Time.unscaledTime + 1.5f;
        }

        private void LateUpdate()
        {
            var showCalibrate = gameplayVisible && level.CurrentStage == ArkBurnLevel.Stage.Slew;
            if (slewCalibrate.gameObject.activeSelf != showCalibrate) slewCalibrate.gameObject.SetActive(showCalibrate);
            if (showCalibrate && Time.unscaledTime >= calibrationMessageUntil) slewCalibrateLabel.text = Local("校准手机");
            if (!core.StaffVisible && (settingsOpen || connectionOpen))
            {
                settingsOpen = connectionOpen = false;
                SyncPopups();
            }
            if (!gameplayVisible)
            {
                instrumentRoot.gameObject.SetActive(level.CurrentStage == ArkBurnLevel.Stage.SilenceBeat && Time.unscaledTime < completionUntil);
                return;
            }
            var handStage = level.CurrentStage is ArkBurnLevel.Stage.Jettison or ArkBurnLevel.Stage.SafetyLatch or ArkBurnLevel.Stage.RedlineOverride;
            var calibrating = handStage && level.arm != null && level.arm.Source == ArmInputRouter.InputSource.Hand && !level.arm.Ready;
            if (calibrating) calibrationUntil = 0;
            else if (calibratingBefore && level.arm != null && level.arm.Source == ArmInputRouter.InputSource.Hand && level.arm.Ready)
                calibrationUntil = Time.unscaledTime + .45f;
            calibratingBefore = calibrating;
            taskBanner.Present(calibrating, taskKey, objective ?? Local("准备方舟点火"), Time.unscaledDeltaTime);
            var calibrationVisible = calibrating || Time.unscaledTime < calibrationUntil;
            var value = CurrentReading();
            if (calibrationVisible)
            {
                var progress = calibrating ? level.arm.CalibrationProgress : 1;
                value = Reading(progress * 100, progress * 100, progress, Local("校准 / %"), Local("校准 / %"),
                    progress >= 1 ? Local("校准完成") : Local("举起右手 · 保持不动"));
                value.Calibration = true;
                value.HalfSeparation = 0;
            }
            instrument.Present(value, Time.unscaledDeltaTime);
            var liveSlew = slewVisible && !calibrationVisible && Time.unscaledTime >= completionUntil;
            var showMap = liveSlew && level.CurrentStage == ArkBurnLevel.Stage.Slew;
            if (steeringMap.gameObject.activeSelf != showMap) steeringMap.gameObject.SetActive(showMap);
            if (showMap) steeringMap.Present(angularVelocity, escapeDirection * angleError, tolerance);
            var trimming = throttleVisible && showTrim && !calibrationVisible;
            var arrow = liveSlew && angleError > tolerance && escapeDirection.sqrMagnitude > .0001f;
            SyncAuxiliaryVisibility(trimming, throttleVisible && showGuide && !calibrationVisible && string.IsNullOrEmpty(interruption), arrow);
            if (arrow)
            {
                direction.anchoredPosition = escapeDirection.normalized * 170;
                direction.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(escapeDirection.y, escapeDirection.x) * Mathf.Rad2Deg - 90);
            }
            if (trimming)
            {
                // Fixed scale: the visible green zone is exactly the simulation's effective tolerance.
                const float extent = 1.5f;
                trimZone.sizeDelta = new Vector2(TrimWidth * Mathf.Clamp01(trimLimit / extent), TrimHeight);
                trimDot.rectTransform.anchoredPosition = new Vector2(Mathf.Clamp(trim / extent, -1, 1) * TrimWidth * .5f, 0);
                var inside = Mathf.Abs(trim) <= trimLimit;
                trimDot.color = trimText.color = inside ? MaintenanceHud.Good : MaintenanceHud.Bad;
                trimText.text = inside ? Local("配平稳定 · 保持满推力") : trim > 0 ? Local("← 向左倾斜配平 · 推力回落") : Local("向右倾斜配平 → · 推力回落");
            }
            if (guideRoot.gameObject.activeSelf) phoneGuide.SetVerticesDirty();
            interruptionText.gameObject.SetActive(!calibrationVisible && !string.IsNullOrEmpty(interruption));
            interruptionText.text = interruption ?? "";
        }

        public void UpdateStatusPanels(ArmInputRouter arm, ArkBurnPhoneInput phone)
        {
            if (core != null && !core.StaffVisible && (settingsOpen || connectionOpen))
            {
                settingsOpen = connectionOpen = false;
                SyncPopups();
                return;
            }
            if (settingsOpen && settingsStatusText != null)
            {
                var src = arm != null ? arm.Source.ToString() : "-";
                var pState = phone != null && phone.UsingKeyboard ? Local("键盘调试模式") : Terminal.IsOnline ? Local("手机已连接") : Local("等待手机接入");
                settingsStatusText.text = string.Format(Local("机械臂：{0}\n终端：{1}"), src, pState);
            }
            if (connectionOpen && connectionText != null)
            {
                var t = Terminal.Instance;
                connectionText.text = t == null
                    ? Local("未找到 Terminal 组件")
                    : string.Format(Local("状态：{0}\n地址：{1}:{2}\n配对码：{3}\n按 F1 打开二维码叠加层"), (Terminal.IsOnline ? Local("在线") : Local("等待扫码")), t.Host ?? Local("无"), t.Port, t.Code);
            }
        }

        private void SyncPopups()
        {
            if (settingsPanel != null) settingsPanel.gameObject.SetActive(settingsOpen);
            if (connectionPanel != null) connectionPanel.gameObject.SetActive(connectionOpen);
        }

        private RectTransform Panel(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor;
            r.pivot = anchor;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = EvaPalette.Panel;
            img.raycastTarget = false;
            return r;
        }

        private Text Label(Transform parent, string name, string text, int size, Color color, Vector2 pos, Vector2 boxSize, bool anchorCenter = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchorCenter ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, 1f);
            r.pivot = anchorCenter ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, 1f);
            r.anchoredPosition = pos;
            r.sizeDelta = boxSize;
            var t = go.GetComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.text = text;
            t.alignment = TextAnchor.UpperCenter;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        private void Button(Transform parent, string name, string caption, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = new Vector2(1f, 1f);
            r.pivot = new Vector2(1f, 1f);
            r.anchoredPosition = pos + new Vector2(0f, -8f);
            r.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = new Color(0.11f, 0.22f, 0.26f, 0.95f);
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);
            var lbl = Label(r, "Label", caption, 19, EvaPalette.White, Vector2.zero, size, anchorCenter: true);
            lbl.alignment = TextAnchor.MiddleCenter;
        }

        private T Stretch<T>(string name) where T : Graphic
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(T));
            var r = (RectTransform)go.transform;
            r.SetParent(root, false);
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            return go.GetComponent<T>();
        }
    }

    public sealed class ArkBurnPhoneGuideGraphic : MaskableGraphic
    {
        public enum Mode { StandUpright, PushForward }
        public Mode mode = Mode.StandUpright;
        public float emphasis = 1f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var t = Mathf.Repeat(Time.unscaledTime * 0.9f, 1f);
            var smooth = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.72f));
            var scale = emphasis;

            var deg = mode == Mode.StandUpright
                ? Mathf.Lerp(15f, 75f, smooth)
                : Mathf.Lerp(72f, 8f, smooth);

            var pivot = new Vector2(-18f, -34f);
            var len = 76f * scale;
            var thick = 14f * scale;
            var rad = deg * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            var perp = new Vector2(-dir.y, dir.x);

            AddQuad(vh, new Vector2(-72f, -44f), new Vector2(72f, -44f), 3f, new Color(0.5f, 0.65f, 0.7f, 0.55f));

            var targetDeg = mode == Mode.StandUpright ? 75f : 8f;
            var tRad = targetDeg * Mathf.Deg2Rad;
            var tDir = new Vector2(Mathf.Cos(tRad), Mathf.Sin(tRad));
            var ghostCol = mode == Mode.StandUpright
                ? new Color(EvaPalette.Info.r, EvaPalette.Info.g, EvaPalette.Info.b, 0.25f)
                : new Color(EvaPalette.Warn.r, EvaPalette.Warn.g, EvaPalette.Warn.b, 0.28f);
            AddQuad(vh, pivot, pivot + tDir * len, thick, ghostCol);

            var bodyCol = mode == Mode.StandUpright ? EvaPalette.Info : EvaPalette.Warn;
            AddQuad(vh, pivot, pivot + dir * len, thick, bodyCol);
            AddQuad(vh, pivot + perp * (thick * 0.5f), pivot + dir * len + perp * (thick * 0.5f), 3.5f, EvaPalette.White);

            var arcR = len + 18f;
            var a0 = (mode == Mode.StandUpright ? 20f : 68f) * Mathf.Deg2Rad;
            var a1 = (mode == Mode.StandUpright ? 72f : 12f) * Mathf.Deg2Rad;
            const int steps = 8;
            for (var i = 0; i < steps; i++)
            {
                var p0 = pivot + new Vector2(Mathf.Cos(Mathf.Lerp(a0, a1, (float)i / steps)), Mathf.Sin(Mathf.Lerp(a0, a1, (float)i / steps))) * arcR;
                var p1 = pivot + new Vector2(Mathf.Cos(Mathf.Lerp(a0, a1, (float)(i + 1) / steps)), Mathf.Sin(Mathf.Lerp(a0, a1, (float)(i + 1) / steps))) * arcR;
                AddQuad(vh, p0, p1, 3.5f, new Color(bodyCol.r, bodyCol.g, bodyCol.b, 0.85f));
            }
        }

        private static void AddQuad(VertexHelper vh, Vector2 a, Vector2 b, float width, Color col)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-5f) return;
            var n = new Vector2(-d.y, d.x).normalized * (width * 0.5f);
            var idx = vh.currentVertCount;
            vh.AddVert(a - n, col, Vector2.zero);
            vh.AddVert(a + n, col, Vector2.zero);
            vh.AddVert(b + n, col, Vector2.zero);
            vh.AddVert(b - n, col, Vector2.zero);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }
    }
}
