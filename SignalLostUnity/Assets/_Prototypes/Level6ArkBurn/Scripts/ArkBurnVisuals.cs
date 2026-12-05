// 终局关「方舟转向与点火」的 3D 视觉与巨物沉重感驱动：
//   - 阶段 1：带弹簧张力的重型飞轮、3 组窗外巨型桁架剪力卡扣逐个崩断、整块遮满半扇窗的庞大桁架缓缓脱离
//   - 阶段 2：窗外固定站体前部壳体参照 + 外部宇宙与地球大惯量慢旋
//   - 阶段 3：青色“指令游标”秒跟手机，巨大红色钢铁推杆带液压滞后慢半拍追随；60% 物理限位销实体撞停 + 右手拔销；
//            60%→100% 最大结构载荷 偏心推力直接将窗外星海与视野扯歪，玩家肉眼看见整艘船在偏航角力
//   - 结局：0.5s 死寂 → 白光过曝 → 外部拉远空间站与异变地球

using SignalLost.Prototypes.Level4Eva;
using UnityEngine;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    public sealed class ArkBurnVisuals : MonoBehaviour
    {
        [Header("主相机与机械臂")]
        public Camera mainCamera;
        public Transform cameraRig;
        public Transform jettisonCameraPose;
        public Transform consoleCameraPose;
        public Transform gripper;
        public Transform leftJaw;
        public Transform rightJaw;
        public Transform armBeam;
        public Transform shoulder;
        public ParticleSystem sparks;
        public ArkBurnArtPresentation artPresentation;

        [Header("阶段 1：小手轮带动重型飞轮与巨型可抛离桁架")]
        public Transform smallWheelPivot;
        public Transform crankHandle;
        public Transform heavyFlywheelPivot;
        public Renderer[] smallWheelHighlightRenderers;
        public Renderer[] heavyFlywheelRenderers;
        public Transform crankGhostRoot;
        public Transform crankGhostArrow;
        public Renderer[] crankGhostRenderers;
        public Transform jettisonTruss;

        [Header("阶段 2：外部宇宙与地球")]
        public Transform spaceWorld;
        public Transform earthTransform;
        public Renderer earthScarRenderer;
        public Renderer earthSurfaceRenderer;
        public Transform escapeBeacon;

        [Header("阶段 3：总闸、液压推杆、指令游标与 60% 过载限位销")]
        public Transform safetyLatchHandle;
        public Renderer[] safetyLatchRenderers;
        public Transform safetyHoodPivot;
        public Transform throttlePivot;
        public Renderer[] throttleHandleRenderers;
        public Transform throttleCommandPivot;
        public Renderer[] throttleCommandRenderers;
        public Transform throttleGhostPivot;
        public Renderer[] throttleGhostRenderers;
        public Transform detentSlotRoot;
        public Renderer[] detentSlotRenderers;
        public Transform redlinePinHandle;
        public Renderer[] redlinePinRenderers;
        public Renderer[] arcSegmentRenderers;

        [Header("照明")]
        public Light cabinKeyLight;
        public Light alertLight;

        [Header("结局外部拉远场景")]
        public GameObject endingRoot;
        public Camera endingCamera;
        public Transform endingStation;
        public Transform endingPlume;
        public Transform endingEarth;

        private Vector3 cameraBaseLocalPos;
        private Quaternion cameraBaseLocalRot;
        public const float HandWheelScale = 1.45f;
        public static readonly Vector3 FlightViewOffset = new(0f, .22f, 2.25f);
        public Vector3 flightViewOffset = FlightViewOffset;
        private Vector3 spaceBasePosition, currentFlightOffset;
        private bool flightView;
        private Vector3 beaconLocalPosition, beaconLocalScale;
        private Quaternion beaconLocalRotation;
        private bool trimTarget;
        private float trimTargetOffset;
        public const float TrimTargetTravel = .38f;
        private Vector3 trussStartLocalPos;
        private Quaternion trussStartLocalRot;
        private Vector3 safetyLatchStartPos;
        private Vector3 redlinePinStartPos;
        private Vector3 endingStationStartPos;
        private Vector3 endingCameraStartPos;

        private float shakeAmp;
        private float shakeFreq = 26f;
        private float targetCameraPitchOffset;
        private float currentCameraPitchOffset;
        private float targetCameraRollOffset;
        private float currentCameraRollOffset;

        private bool trussDetached;
        private float trussFlightTime;
        private Vector3 trussVel;
        private Vector3 trussSpin;
        private float hoodAngle;
        private float sparkCooldown;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock mpb;

        private void Awake()
        {
            mpb = new MaterialPropertyBlock();
            if (smallWheelPivot != null) smallWheelPivot.localScale = Vector3.one * HandWheelScale;
            if (crankGhostRoot != null) crankGhostRoot.localScale = Vector3.one * HandWheelScale;
            if (spaceWorld != null) spaceBasePosition = spaceWorld.position;
            if (escapeBeacon != null)
            {
                beaconLocalPosition = escapeBeacon.localPosition;
                beaconLocalScale = escapeBeacon.localScale;
                beaconLocalRotation = escapeBeacon.localRotation;
            }
            if (cameraRig != null)
            {
                cameraBaseLocalPos = cameraRig.localPosition;
                cameraBaseLocalRot = cameraRig.localRotation;
            }
            if (jettisonTruss != null)
            {
                trussStartLocalPos = jettisonTruss.localPosition;
                trussStartLocalRot = jettisonTruss.localRotation;
            }
            if (safetyLatchHandle != null) safetyLatchStartPos = safetyLatchHandle.localPosition;
            if (redlinePinHandle != null) redlinePinStartPos = redlinePinHandle.localPosition;
            if (endingStation != null) endingStationStartPos = endingStation.localPosition;
            if (endingCamera != null) endingCameraStartPos = endingCamera.transform.localPosition;
        }

        public void ResetVisuals()
        {
            artPresentation?.ResetPresentation();
            shakeAmp = 0f;
            SetFlightView(false, true);
            SetTrimTarget(false, 0);
            targetCameraPitchOffset = 0f;
            currentCameraPitchOffset = 0f;
            targetCameraRollOffset = 0f;
            currentCameraRollOffset = 0f;
            hoodAngle = 0f;
            trussDetached = false;
            trussFlightTime = 0f;

            if (cameraRig != null)
            {
                cameraRig.localPosition = cameraBaseLocalPos;
                cameraRig.localRotation = cameraBaseLocalRot;
            }
            if (jettisonTruss != null)
            {
                jettisonTruss.gameObject.SetActive(true);
                jettisonTruss.localPosition = trussStartLocalPos;
                jettisonTruss.localRotation = trussStartLocalRot;
            }

            if (safetyLatchHandle != null) safetyLatchHandle.localPosition = safetyLatchStartPos;
            if (redlinePinHandle != null) redlinePinHandle.localPosition = redlinePinStartPos;
            if (safetyHoodPivot != null) safetyHoodPivot.localRotation = Quaternion.identity;
            if (smallWheelPivot != null) smallWheelPivot.localRotation = Quaternion.identity;
            if (heavyFlywheelPivot != null) heavyFlywheelPivot.localRotation = Quaternion.identity;
            if (throttlePivot != null) throttlePivot.localRotation = Quaternion.Euler(22f, 0f, 0f);
            if (throttleCommandPivot != null) throttleCommandPivot.gameObject.SetActive(false);

            SetCrankGhostAlpha(0f);
            SetThrottleGuides(false, false, false, 0f);
            SetRedlinePin(0f, false, false, false, false);
            SetArcProgress(0f, false);
            SetEndingActive(false);
            SetCabinAlert(0f, 0f);
            SetEarthScarIntensity(0.25f);
            if (mainCamera != null) mainCamera.enabled = true;
        }

        public void TriggerMechanicalShake(float amplitude, float frequency = 24f)
        {
            shakeAmp = Mathf.Max(shakeAmp, amplitude);
            shakeFreq = frequency;
        }

        public void SetJettisonShot(bool active)
        {
            artPresentation?.SetShot(active);
            var pose = active ? jettisonCameraPose : consoleCameraPose;
            if (pose == null || cameraRig == null) return;
            flightView = false;
            currentFlightOffset = Vector3.zero;
            if (spaceWorld != null) spaceWorld.position = spaceBasePosition;
            cameraBaseLocalPos = pose.position;
            cameraBaseLocalRot = pose.rotation;
            currentCameraPitchOffset = targetCameraPitchOffset = 0f;
            currentCameraRollOffset = targetCameraRollOffset = 0f;
            shakeAmp = 0f;
            cameraRig.SetPositionAndRotation(cameraBaseLocalPos, cameraBaseLocalRot);
        }

        /// <summary>Only phone flight stages advance toward the window. Hand interactions keep their original pose.</summary>
        public void SetFlightView(bool active, bool immediate = false)
        {
            flightView = active;
            if (!immediate) return;
            currentFlightOffset = active ? flightViewOffset : Vector3.zero;
            if (cameraRig != null) cameraRig.localPosition = cameraBaseLocalPos + currentFlightOffset;
            if (spaceWorld != null) spaceWorld.position = spaceBasePosition + currentFlightOffset;
        }

        /// <summary>The trim target stays on the instrument's horizontal axis; positive ship drift puts the target to the left.</summary>
        public void SetTrimTarget(bool active, float offset)
        {
            trimTarget = active;
            trimTargetOffset = offset;
            if (escapeBeacon == null) return;
            if (!active)
            {
                escapeBeacon.localPosition = beaconLocalPosition;
                escapeBeacon.localRotation = beaconLocalRotation;
                escapeBeacon.localScale = beaconLocalScale;
            }
            else UpdateTrimTarget();
        }

        private void UpdateTrimTarget()
        {
            if (!trimTarget || escapeBeacon == null || mainCamera == null) return;
            var x = Mathf.Clamp(.5f - trimTargetOffset * TrimTargetTravel, .06f, .94f);
            // This is a projected flight cue. Keep it in front of the near-field
            // lever now that the camera remains behind the window-side console.
            // Its angular size and viewport mapping stay unchanged.
            var cueDistance = artPresentation != null ? .35f : 2f;
            escapeBeacon.position = mainCamera.ViewportToWorldPoint(new Vector3(x, .5f, cueDistance));
            escapeBeacon.localScale = beaconLocalScale * (cueDistance / 95f);
            escapeBeacon.rotation = mainCamera.transform.rotation;
        }

        public void SetCameraAnglesOffset(float pitchDeg, float rollDeg = 0f)
        {
            targetCameraPitchOffset = pitchDeg;
            targetCameraRollOffset = rollDeg;
        }

        public void UpdateCameraRig(float dt, float continuousShake = 0f)
        {
            if (cameraRig == null) return;
            currentFlightOffset = Vector3.Lerp(currentFlightOffset, flightView ? flightViewOffset : Vector3.zero,
                1f - Mathf.Exp(-Mathf.Max(0, dt) * 4.5f));
            currentCameraPitchOffset = Mathf.Lerp(currentCameraPitchOffset, targetCameraPitchOffset, 1f - Mathf.Exp(-dt * 4.5f));
            currentCameraRollOffset = Mathf.Lerp(currentCameraRollOffset, targetCameraRollOffset, 1f - Mathf.Exp(-dt * 5.0f));
            shakeAmp = Mathf.MoveTowards(shakeAmp, 0f, dt * 1.35f);
            var amp = Mathf.Max(shakeAmp, continuousShake);
            var t = Time.unscaledTime * shakeFreq;
            var offset = amp > 1e-4f
                ? new Vector3(Mathf.Sin(t * 1.13f), Mathf.Cos(t * 1.47f), Mathf.Sin(t * 0.71f) * 0.35f) * amp
                : Vector3.zero;
            cameraRig.localPosition = cameraBaseLocalPos + currentFlightOffset + offset;
            // Translate the distant environment with the viewing origin so the
            // same heading stays aligned while the camera advances to the window.
            if (spaceWorld != null) spaceWorld.position = spaceBasePosition + currentFlightOffset;
            cameraRig.localRotation = cameraBaseLocalRot * Quaternion.Euler(currentCameraPitchOffset, 0f, currentCameraRollOffset + amp * Mathf.Sin(t * 0.9f) * 20f);
            UpdateTrimTarget();
        }

        /// <summary>小手轮紧跟玩家手速旋转，后方巨型重型飞轮缓慢加速并随转速渐亮、喷溅火花</summary>
        public void SetFlywheelTransmission(float smallAngleDeg, float heavyAngleDeg, float heavySpeed01, bool activeTarget, bool hovering, bool grabbing)
        {
            if (smallWheelPivot != null)
                smallWheelPivot.localRotation = Quaternion.Euler(0f, 0f, -smallAngleDeg);
            if (heavyFlywheelPivot != null)
                heavyFlywheelPivot.localRotation = Quaternion.Euler(0f, 0f, -heavyAngleDeg);

            var smallColor = ComputeHighlight(activeTarget, hovering, grabbing, EvaPalette.Prompt);
            ApplyHighlight(smallWheelHighlightRenderers, smallColor, activeTarget || hovering || grabbing ? 1.45f : 0f);

            var heavyCol = Color.Lerp(new Color(0.38f, 0.42f, 0.45f), heavySpeed01 > 0.78f ? EvaPalette.Warn : EvaPalette.Info, heavySpeed01);
            ApplyHighlight(heavyFlywheelRenderers, heavyCol, heavySpeed01 * 1.9f);

            sparkCooldown -= Time.deltaTime;
            if (heavySpeed01 > 0.35f && sparkCooldown <= 0f && sparks != null && heavyFlywheelPivot != null)
            {
                sparks.transform.position = heavyFlywheelPivot.position + new Vector3(0.18f, -0.18f, -0.04f);
                sparks.Emit(Mathf.RoundToInt(Mathf.Lerp(2f, 10f, heavySpeed01)));
                sparkCooldown = Mathf.Lerp(0.18f, 0.045f, heavySpeed01);
            }
        }

        public void SetCrankGhostAlpha(float alpha01)
        {
            if (crankGhostRoot == null) return;
            var visible = alpha01 > 0.02f;
            crankGhostRoot.gameObject.SetActive(visible);
            if (!visible) return;

            if (crankGhostArrow != null)
                crankGhostArrow.localRotation = Quaternion.Euler(0f, 0f, -Time.unscaledTime * 145f);

            var c = new Color(EvaPalette.Info.r, EvaPalette.Info.g, EvaPalette.Info.b, alpha01 * 0.72f);
            ApplyTranslucent(crankGhostRenderers, c, alpha01 * 1.4f);
        }

        public void DetachTruss()
        {
            if (trussDetached || jettisonTruss == null) return;
            trussDetached = true;
            artPresentation?.SetReleased(true);
            trussFlightTime = 0f;
            // 极缓慢、沉重的脱离与角速度，体现数百吨外挂结构的庞大惯性
            trussVel = artPresentation != null ? new Vector3(0f, -.10f, 2f) : new Vector3(-1.35f, -0.25f, 1.85f);
            trussSpin = artPresentation != null ? new Vector3(.08f, -.12f, .10f) : new Vector3(4.2f, -6.5f, 5.1f);
            TriggerMechanicalShake(0.085f, 18f);
            if (sparks != null)
            {
                sparks.transform.position = jettisonTruss.position;
                sparks.Emit(36);
            }
        }

        public void UpdateTruss(float dt)
        {
            if (!trussDetached || jettisonTruss == null) return;
            trussFlightTime += dt;
            jettisonTruss.localPosition += trussVel * dt;
            jettisonTruss.localRotation *= Quaternion.Euler(trussSpin * dt);
            if (trussFlightTime > 18f) jettisonTruss.gameObject.SetActive(false);
        }

        /// <summary>整站转向与 最大结构载荷 偏心推力扯歪窗外星海</summary>
        public void SetStationAttitude(float yawDeg, float pitchDeg, float recoilRollDeg = 0f)
        {
            if (spaceWorld != null)
                // The beacon is built with Euler(-pitch, yaw, 0). Rotate the
                // outside world by the inverse station attitude: negating Euler
                // components does not invert the rotation order, and suppresses
                // vertical steering near a 90-degree yaw.
                spaceWorld.localRotation = Quaternion.Inverse(Quaternion.Euler(-pitchDeg, yawDeg, recoilRollDeg));
        }

        public void SetEarthScarIntensity(float level01)
        {
            if (earthSurfaceRenderer != null)
            {
                earthSurfaceRenderer.GetPropertyBlock(mpb);
                mpb.SetFloat("_Damage",level01); earthSurfaceRenderer.SetPropertyBlock(mpb);
            }
            if (earthScarRenderer == null) return;
            var col = Color.Lerp(new Color(0.55f, 0.14f, 0.04f), new Color(1.0f, 0.34f, 0.08f), Mathf.Clamp01(level01));
            ApplyHighlight(new[] { earthScarRenderer }, col, Mathf.Lerp(0.6f, 3.0f, level01));
        }

        public void SetSafetyLatch(float pull01, bool activeTarget, bool hovering, bool grabbing, bool openHood)
        {
            if (safetyLatchHandle != null)
                safetyLatchHandle.localPosition = safetyLatchStartPos + new Vector3(0f, -pull01 * 0.34f, 0f);

            var targetHood = openHood ? -114f : 0f;
            hoodAngle = Mathf.MoveTowards(hoodAngle, targetHood, Time.deltaTime * 260f);
            if (safetyHoodPivot != null)
                safetyHoodPivot.localRotation = Quaternion.Euler(hoodAngle, 0f, 0f);

            var c = ComputeHighlight(activeTarget, hovering, grabbing, EvaPalette.Warn);
            if(artPresentation!=null)artPresentation.controlHighlight.Present(safetyLatchRenderers,activeTarget,hovering,grabbing);
            else ApplyHighlight(safetyLatchRenderers, c, activeTarget || hovering || grabbing ? 1.3f : 0f);
        }

        public void SetRedlinePin(float pull01, bool visible, bool activeTarget, bool hovering, bool grabbing)
        {
            if (redlinePinHandle == null) return;
            redlinePinHandle.gameObject.SetActive(visible);
            if (!visible) return;

            // 向右拔出限位销
            redlinePinHandle.localPosition = redlinePinStartPos + new Vector3(pull01 * 0.28f, 0f, 0f);
            if(artPresentation!=null)artPresentation.controlHighlight.Present(redlinePinRenderers,activeTarget,hovering,grabbing);
            else ApplyHighlight(redlinePinRenderers,ComputeHighlight(activeTarget,hovering,grabbing,EvaPalette.Bad),1.9f);
        }

        /// <summary>物理重型红推杆（带液压滞后）+ 青色指令游标（秒跟手机，制造通感重量！）</summary>
        public void SetThrottleLever(float heavyLeverNorm, float commandNorm, bool showCommand, bool active, bool engaged, bool redline)
        {
            if (throttlePivot != null)
            {
                var pitch = Mathf.Lerp(-32f, 44f, Mathf.Clamp01(heavyLeverNorm));
                throttlePivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }

            if (throttleCommandPivot != null)
            {
                throttleCommandPivot.gameObject.SetActive(showCommand);
                if (showCommand)
                {
                    var cmdPitch = Mathf.Lerp(-32f, 44f, Mathf.Clamp01(commandNorm));
                    throttleCommandPivot.localRotation = Quaternion.Euler(cmdPitch, 0f, 0f);
                    var lag = Mathf.Abs(commandNorm - heavyLeverNorm);
                    var c = lag > 0.12f ? EvaPalette.Warn : EvaPalette.Info;
                    ApplyTranslucent(throttleCommandRenderers, new Color(c.r, c.g, c.b, 0.78f), 1.6f);
                }
            }

            if (active)
            {
                var c = redline ? EvaPalette.Bad : (engaged ? EvaPalette.Warn : EvaPalette.Info);
                var pulse = engaged ? 1.25f + 0.45f * Mathf.Sin(Time.unscaledTime * (redline ? 13f : 5.5f)) : 1.0f;
                if(artPresentation!=null)artPresentation.controlHighlight.Present(throttleHandleRenderers,true,false,false);
                else ApplyHighlight(throttleHandleRenderers, c, pulse);
            }
            else
            {
                if(artPresentation!=null)artPresentation.controlHighlight.Present(throttleHandleRenderers,false,false,false);
                else ApplyHighlight(throttleHandleRenderers, new Color(0.45f, 0.16f, 0.12f), 0f);
            }
        }

        public void SetThrottleGuides(bool showDetent, bool detentReady, bool showPushGhost, float ghostCycleTime)
        {
            if (detentSlotRoot != null)
            {
                detentSlotRoot.gameObject.SetActive(showDetent);
                if (showDetent)
                {
                    var pulse = 0.55f + 0.35f * Mathf.Sin(Time.unscaledTime * 6.5f);
                    var col = detentReady ? EvaPalette.Good : EvaPalette.Info;
                    ApplyTranslucent(detentSlotRenderers, new Color(col.r, col.g, col.b, pulse), detentReady ? 2.1f : 1.35f);
                }
            }

            if (throttleGhostPivot != null)
            {
                throttleGhostPivot.gameObject.SetActive(showPushGhost);
                if (showPushGhost)
                {
                    var cycle = Mathf.Repeat(ghostCycleTime, 2.2f);
                    var sweep = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(cycle / 1.55f));
                    var alpha = cycle < 1.75f ? Mathf.Clamp01(cycle / 0.25f) : Mathf.Clamp01((2.2f - cycle) / 0.45f);
                    throttleGhostPivot.localRotation = Quaternion.Euler(Mathf.Lerp(-32f, 44f, sweep), 0f, 0f);
                    var col = sweep > 0.6f ? EvaPalette.Warn : EvaPalette.Info;
                    ApplyTranslucent(throttleGhostRenderers, new Color(col.r, col.g, col.b, alpha * 0.45f), alpha * 1.25f);
                }
            }
        }

        public void SetArcProgress(float thrust01, bool active)
        {
            if (arcSegmentRenderers == null || arcSegmentRenderers.Length == 0) return;
            var n = arcSegmentRenderers.Length;
            for (var i = 0; i < n; i++)
            {
                var r = arcSegmentRenderers[i];
                if (r == null) continue;
                var segFrac = (i + 0.5f) / n;
                var lit = active && thrust01 >= (float)i / n - 0.02f;
                var isRedline = segFrac >= 0.6f;
                var baseCol = isRedline ? EvaPalette.Bad : EvaPalette.Info;
                var col = lit ? baseCol : new Color(0.14f, 0.20f, 0.23f);
                ApplyHighlight(new[] { r }, col, lit ? (isRedline ? 2.2f : 1.45f) : 0f);
            }
        }

        public void SetCabinAlert(float amber01, float red01)
        {
            if (cabinKeyLight != null)
            {
                var normal = new Color(0.92f, 0.96f, 1.0f);
                var amber = new Color(1.0f, 0.64f, 0.30f);
                var red = new Color(1.0f, 0.24f, 0.16f);
                var c = Color.Lerp(normal, amber, Mathf.Clamp01(amber01));
                c = Color.Lerp(c, red, Mathf.Clamp01(red01));
                cabinKeyLight.color = c;
                cabinKeyLight.intensity = Mathf.Lerp(1.65f, 1.1f, Mathf.Max(amber01, red01) * 0.6f);
            }
            if (alertLight != null)
            {
                var level = Mathf.Clamp01(Mathf.Max(amber01 * 0.55f, red01));
                var blink = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * Mathf.Lerp(4f, 12f, red01));
                alertLight.color = Color.Lerp(EvaPalette.Warn, EvaPalette.Bad, red01);
                alertLight.intensity = level * blink * 5.2f;
            }
        }

        public void UpdateGripper(bool visible, Vector3 worldPos, bool grabbing)
        {
            if (gripper == null) return;
            gripper.gameObject.SetActive(visible);
            if (armBeam != null) armBeam.gameObject.SetActive(visible);
            if (!visible) return;

            gripper.position = Vector3.Lerp(gripper.position, worldPos, 1f - Mathf.Exp(-Time.deltaTime * 20f));
            gripper.rotation = Quaternion.identity;

            var jawGap = grabbing ? 0.022f : 0.068f;
            if (leftJaw != null) leftJaw.localPosition = new Vector3(-jawGap, 0f, 0.04f);
            if (rightJaw != null) rightJaw.localPosition = new Vector3(jawGap, 0f, 0.04f);

            if (armBeam != null && shoulder != null)
            {
                var a = shoulder.position;
                var b = gripper.position + new Vector3(0f, 0f, -0.14f);
                var delta = b - a;
                armBeam.position = (a + b) * 0.5f;
                if (delta.sqrMagnitude > 1e-5f) armBeam.up = delta.normalized;
                armBeam.localScale = new Vector3(0.045f, delta.magnitude * 0.5f, 0.045f);
            }
            artPresentation?.RefreshArmPose();
        }

        public void SetEndingActive(bool active)
        {
            if (endingRoot != null) endingRoot.SetActive(active);
            if (endingCamera != null) endingCamera.enabled = active;
            if (mainCamera != null) mainCamera.enabled = !active;
            if (active)
            {
                if (endingStation != null) endingStation.localPosition = endingStationStartPos;
                if (endingCamera != null) endingCamera.transform.localPosition = endingCameraStartPos;
                if (artPresentation != null) UpdateEndingShot(0);
            }
        }

        public void UpdateEndingShot(float t)
        {
            if(artPresentation!=null)
            {
                endingStation.localPosition=ArkBurnEndingShot.StationPosition(t);
                endingStation.localRotation=Quaternion.identity;
                endingCamera.transform.localPosition=ArkBurnEndingShot.Observer;
                var focus=endingStation.position+endingRoot.transform.TransformVector(ArkBurnEndingShot.FocusOffset(t));
                endingCamera.transform.LookAt(focus,endingRoot.transform.up);
                if(endingPlume!=null)endingPlume.localScale=Vector3.one*(1f+.035f*Mathf.Sin(t*38));
                return;
            }
            if (endingStation != null)
            {
                var accel = t * t * 0.85f + t * 1.15f;
                endingStation.localPosition = endingStationStartPos + new Vector3(0f, 0.12f * t, accel);
                endingStation.localRotation = Quaternion.Euler(0f, 0f, t * 4.5f);
            }
            if (endingPlume != null)
            {
                var flicker = 1f + 0.14f * Mathf.Sin(Time.unscaledTime * 38f);
                endingPlume.localScale = artPresentation != null ? Vector3.one*flicker : new Vector3(0.55f * flicker, 3.6f * flicker, 0.55f * flicker);
            }
            if (endingCamera != null)
            {
                endingCamera.transform.localPosition = endingCameraStartPos + new Vector3(t * 0.45f, t * 0.18f, -t * 0.9f);
                if (endingStation != null)
                    // Keep the original camera track. Its old Earth-biased aim
                    // excludes the smaller detailed silhouette, so centre that
                    // silhouette while retaining the whitebox timing and motion.
                    endingCamera.transform.LookAt(artPresentation != null ? endingStation.position :
                        Vector3.Lerp(endingStation.position, endingEarth != null ? endingEarth.position : Vector3.zero, 0.28f));
            }
        }

        private static Color ComputeHighlight(bool activeTarget, bool hovering, bool grabbing, Color promptColor)
        {
            if (grabbing) return EvaPalette.Grip;
            if (hovering) return EvaPalette.Info;
            if (activeTarget)
            {
                var pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5.2f);
                return Color.Lerp(new Color(0.25f, 0.35f, 0.38f), promptColor, pulse);
            }
            return new Color(0.55f, 0.58f, 0.60f);
        }

        private void ApplyHighlight(Renderer[] renderers, Color color, float emissionIntensity)
        {
            if (renderers == null) return;
            for (var i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                var materials = r.sharedMaterials;
                for (var slot = 0; slot < materials.Length; slot++)
                {
                    r.GetPropertyBlock(mpb, slot);
                    var original = materials[slot].HasProperty(BaseColorId) ? materials[slot].GetColor(BaseColorId) : Color.white;
                    var tint = emissionIntensity > .01f ? Color.Lerp(original,color,.30f) : original;
                    mpb.SetColor(BaseColorId, tint);
                    mpb.SetColor(ColorId, tint);
                    mpb.SetColor(EmissionColorId, color * emissionIntensity * .65f);
                    r.SetPropertyBlock(mpb, slot);
                }
            }
        }

        private void ApplyTranslucent(Renderer[] renderers, Color color, float emissionIntensity)
        {
            if (renderers == null) return;
            for (var i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetColor(BaseColorId, color);
                mpb.SetColor(ColorId, color);
                mpb.SetColor(EmissionColorId, new Color(color.r, color.g, color.b, 1f) * emissionIntensity);
                r.SetPropertyBlock(mpb);
            }
        }
    }
}
