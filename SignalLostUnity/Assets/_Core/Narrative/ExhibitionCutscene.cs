using System;
using System.Collections.Generic;
using SignalLost.Core.Audio;
using SignalLost.Core.UI;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static SignalLost.Core.UI.ExhibitLanguage;

namespace SignalLost.Core.Narrative
{
    public enum CutsceneId
    {
        CorridorImpact,
        AirlockDepressurize,
        RedAlertDeparture,
    }

    /// <summary>
    /// Runs the three 4-6s surveillance-feed cutscenes between exhibition levels by reusing Corridor.unity.
    /// Standalone Corridor.unity playback remains untouched when no cutscene is pending.
    /// </summary>
    public sealed class ExhibitionCutscene : MonoBehaviour
    {
        public const string CorridorScenePath = "Assets/_Prototypes/Corridor/Corridor.unity";

        private static readonly Color Cyan = CoreHud.Cyan;
        private static readonly Color SafetyOrange = new(.906f, .490f, .208f, 1f);
        private static readonly Color RedAlert = new(1f, .18f, .14f, 1f);

        private static ExhibitionCutscene active;
        private static bool hasPending;
        private static CutsceneId pendingId;
        private static Action pendingCallback;

        public static bool IsActive => hasPending || active != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            active = null;
            hasPending = false;
            pendingCallback = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterHook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        public static void Start(CutsceneId id, Action onComplete)
        {
            pendingId = id;
            pendingCallback = onComplete;
            hasPending = true;
            Terminal.Instance?.KeepForNextScene();
            Time.timeScale = 1f;
            SceneManager.LoadScene(CorridorScenePath);
        }

        public static void Cancel()
        {
            hasPending = false;
            pendingCallback = null;
            if (active != null)
            {
                Destroy(active.gameObject);
                active = null;
            }
        }

        public static void SkipCurrent()
        {
            if (active != null)
            {
                active.FinishImmediately();
                return;
            }
            if (hasPending)
            {
                var cb = pendingCallback;
                hasPending = false;
                pendingCallback = null;
                cb?.Invoke();
            }
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            if (!hasPending || scene.path != CorridorScenePath) return;

            var id = pendingId;
            var cb = pendingCallback;
            hasPending = false;
            pendingCallback = null;

            var host = new GameObject("Exhibition Cutscene");
            active = host.AddComponent<ExhibitionCutscene>();
            active.Begin(id, cb);
        }

        private sealed class LightBaseline
        {
            public Light Light;
            public Color Color;
            public float Intensity;
        }

        private CutsceneId id;
        private Action onComplete;
        private Camera mainCam;
        private readonly List<LightBaseline> ceilingLights = new();
        private readonly List<LightBaseline> coveLights = new();
        private Light beaconLight;
        private ColorAdjustments colorAdjustments;

        private Texture2D noiseTexture;
        private RawImage noiseOverlay;
        private Image flashOverlay;
        private Text stampText;
        private Text telemetryText;

        private float elapsed;
        private float cutOutAt = -1f;
        private float stepTimer;
        private float alertTimer;
        private float impactShake;
        private bool stepRight;
        private bool finishing;

        private bool cue1Played;
        private bool cue2Played;
        private float cue2ReadyAt = -1f;
        private bool impactTriggered;
        private bool hissPlayed;

        private void Begin(CutsceneId cutsceneId, Action completeCallback)
        {
            id = cutsceneId;
            onComplete = completeCallback;

            mainCam = Camera.main;
            if (mainCam != null)
            {
                foreach (var mb in mainCam.GetComponents<MonoBehaviour>())
                {
                    if (mb != null && mb.GetType().Name == "CorridorWalker")
                        mb.enabled = false;
                }
            }

            GatherCorridorRig();
            BuildMonitorOverlay();
            PushTerminalTransitScreen();
            ConfigureInitialState();
        }

        private void OnDestroy()
        {
            if (noiseTexture != null) Destroy(noiseTexture);
            if (active == this) active = null;
        }

        private void GatherCorridorRig()
        {
            var lightsRoot = GameObject.Find("Corridor_Lights");
            if (lightsRoot != null)
            {
                foreach (var l in lightsRoot.GetComponentsInChildren<Light>(true))
                {
                    var baseline = new LightBaseline { Light = l, Color = l.color, Intensity = l.intensity };
                    if (l.name.StartsWith("Light_", StringComparison.Ordinal)) ceilingLights.Add(baseline);
                    else if (l.name.StartsWith("Cove_", StringComparison.Ordinal)) coveLights.Add(baseline);
                }
            }

            var volGo = GameObject.Find("Corridor_Volume");
            if (volGo != null)
            {
                var volume = volGo.GetComponent<Volume>();
                if (volume != null && volume.profile != null)
                    volume.profile.TryGet(out colorAdjustments);
            }
        }

        private void BuildMonitorOverlay()
        {
            var canvasGo = new GameObject("CutsceneMonitorCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 45;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            var root = (RectTransform)canvasGo.transform;

            const int w = 320, h = 180;
            noiseTexture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            var rng = new System.Random(4219);
            var px = new Color32[w * h];
            for (int i = 0; i < px.Length; i++)
            {
                bool scan = (i / w) % 3 == 0;
                if (rng.NextDouble() < 0.20)
                {
                    byte v = (byte)rng.Next(130, 255);
                    px[i] = new Color32(v, v, v, (byte)rng.Next(90, 220));
                }
                else
                {
                    px[i] = scan ? new Color32(0, 8, 12, 85) : new Color32(0, 0, 0, 0);
                }
            }
            noiseTexture.SetPixels32(px);
            noiseTexture.Apply();

            noiseOverlay = CoreHud.Region(root, "StaticNoise", Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            noiseOverlay.texture = noiseTexture;
            noiseOverlay.color = new Color(1f, 1f, 1f, 0.9f);
            noiseOverlay.raycastTarget = false;

            flashOverlay = CoreHud.Region(root, "TransitionFlash", Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
            flashOverlay.color = new Color(0f, 0f, 0f, 0f);
            flashOverlay.raycastTarget = false;

            var stampPlate = CoreHud.Plate(root, "FeedStamp", new Vector2(0.025f, 0.885f), new Vector2(0.36f, 0.962f));
            stampText = CoreHud.Label(stampPlate, "StampText", 20, Cyan, new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.92f));
            stampText.alignment = TextAnchor.MiddleLeft;
            stampText.fontStyle = FontStyle.Bold;

            var telePlate = CoreHud.Plate(root, "TelemetryReadout", new Vector2(0.66f, 0.885f), new Vector2(0.975f, 0.962f));
            telemetryText = CoreHud.Label(telePlate, "TeleText", 20, Cyan, new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.92f));
            telemetryText.alignment = TextAnchor.MiddleRight;
            telemetryText.fontStyle = FontStyle.Bold;
        }

        private void ConfigureInitialState()
        {
            if (id == CutsceneId.CorridorImpact)
            {
                if (mainCam != null) mainCam.fieldOfView = 48f;
                stampText.text = "REC ●  CAM // SL-1-CORRIDOR";
                telemetryText.text = "RA-MNT → RA-PWR";
                StationAudio.Play(StationCue.Cut, 0.42f);
            }
            else if (id == CutsceneId.AirlockDepressurize)
            {
                if (mainCam != null) mainCam.fieldOfView = 40f;
                stampText.text = "REC ●  CAM // SL-1-AIRLOCK";
                stampText.color = SafetyOrange;
                telemetryText.color = SafetyOrange;
                telemetryText.text = "RA-PWR → FX-COM  |  101.3 kPa";

                foreach (var lb in ceilingLights) lb.Light.intensity = lb.Intensity * 0.18f;
                foreach (var lb in coveLights) lb.Light.color = SafetyOrange;

                var beaconGo = new GameObject("AirlockBeacon");
                beaconGo.transform.SetParent(transform, false);
                beaconGo.transform.position = new Vector3(0f, 2.95f, -17.5f);
                beaconGo.transform.rotation = Quaternion.Euler(22f, 0f, 0f);
                beaconLight = beaconGo.AddComponent<Light>();
                beaconLight.type = LightType.Spot;
                beaconLight.color = SafetyOrange;
                beaconLight.intensity = 28f;
                beaconLight.range = 16f;
                beaconLight.spotAngle = 72f;
                beaconLight.innerSpotAngle = 22f;
                beaconLight.shadows = LightShadows.None;

                StationAudio.Play(StationCue.Cut, 0.44f);
            }
            else
            {
                if (mainCam != null) mainCam.fieldOfView = 54f;
                stampText.text = "REC ●  CAM // SL-1-SPINE";
                telemetryText.text = "FX-COM → FX-CMD  |  UPLINK LOCKED";
                StationAudio.Play(StationCue.Reply, 0.46f);
            }
        }

        private void PushTerminalTransitScreen()
        {
            if (!Terminal.IsOnline) return;
            var body = id switch
            {
                CutsceneId.CorridorImpact => Local("前往四号扇区竖井"),
                CutsceneId.AirlockDepressurize => Local("气闸泄压 · 准备出舱"),
                _ => Local("离轨序列授权 · 前往主推进控制室"),
            };
            Terminal.Screen(new ScreenData
            {
                Id = "cutscene_transit",
                Theme = id == CutsceneId.CorridorImpact ? Theme.Normal : Theme.Alert,
                Touch = false,
                Widgets = new List<Widget>
                {
                    Widget.Text("status", "SL-1", body, span: 4),
                }
            });
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            elapsed += dt;

            if (noiseOverlay != null)
                noiseOverlay.uvRect = new Rect((elapsed * 3.7f) % 1f, (elapsed * 5.3f) % 1f, 1f, 1f);

            switch (id)
            {
                case CutsceneId.CorridorImpact: UpdateCorridorImpact(dt); break;
                case CutsceneId.AirlockDepressurize: UpdateAirlockDepressurize(dt); break;
                case CutsceneId.RedAlertDeparture: UpdateRedAlertDeparture(dt); break;
            }
        }

        private void UpdateCorridorImpact(float dt)
        {
            const float ImpactTime = 1.35f;
            float progress = Mathf.Clamp01(elapsed / 5.4f);

            if (!impactTriggered && elapsed >= ImpactTime)
            {
                impactTriggered = true;
                impactShake = 1f;
                StationAudio.Play(StationCue.Jettison, 0.85f, -0.10f, 1f, priority: 2);
                StationAudio.Play(StationCue.Wall, 0.72f, 0.14f, 0.92f, priority: 2);
                Terminal.Vibrate(VibratePreset.Impact, prio: 2);
                stampText.color = SafetyOrange;
                telemetryText.color = SafetyOrange;
                telemetryText.text = "RA-MNT → RA-PWR  |  IMPACT";
                if (Terminal.IsOnline)
                {
                    Terminal.Screen(new ScreenData
                    {
                        Id = "cutscene_transit",
                        Theme = Theme.Alert,
                        Touch = false,
                        Widgets = { Widget.Text("status", "SL-1", Local("检测到撞击 · 前往竖井"), 4) }
                    });
                }
            }

            if (elapsed < ImpactTime)
            {
                stepTimer += dt;
                if (stepTimer >= 0.52f)
                {
                    stepTimer = 0f;
                    stepRight = !stepRight;
                    StationAudio.Play(StationCue.GrateStep, 0.36f, stepRight ? 0.15f : -0.15f, stepRight ? 0.98f : 1.03f);
                }
            }

            impactShake = Mathf.Max(0f, impactShake - dt * 1.45f);
            if (mainCam != null)
            {
                Vector3 pos = Vector3.Lerp(new Vector3(0f, 1.55f, -1.2f), new Vector3(0f, 1.55f, -9.6f), progress);
                float shakeX = Mathf.Sin(elapsed * 44f) * 0.09f * impactShake;
                float roll = Mathf.Sin(elapsed * 37f) * 3.8f * impactShake;
                mainCam.transform.SetPositionAndRotation(pos + new Vector3(shakeX, 0f, 0f), Quaternion.Euler(0f, 180f, roll));
            }

            // Lighting: clean white before impact -> brief blackout flicker -> Safety Orange emergency lighting
            if (impactTriggered)
            {
                float since = elapsed - ImpactTime;
                float flicker = since < 0.32f ? (Mathf.Sin(since * 70f) > 0f ? 0.25f : 0.85f) : 0.55f + 0.12f * Mathf.Sin(since * 3.2f);
                foreach (var lb in ceilingLights)
                {
                    lb.Light.color = Color.Lerp(lb.Color, SafetyOrange, Mathf.Clamp01(since / 0.25f));
                    lb.Light.intensity = lb.Intensity * flicker;
                }
                foreach (var lb in coveLights)
                {
                    lb.Light.color = SafetyOrange;
                    lb.Light.intensity = lb.Intensity * 1.8f;
                }
                if (colorAdjustments != null)
                    colorAdjustments.colorFilter.value = Color.Lerp(Color.white, new Color(1f, 0.82f, 0.70f), Mathf.Clamp01(since / 0.35f));
            }

            // Voice sequence: SYS_CA_IMPACT -> GND_CA_BRIEF
            if (!cue1Played && elapsed >= 1.50f)
            {
                cue1Played = true;
                NarrativeDirector.Play("SYS_CA_IMPACT");
            }
            if (cue1Played && !cue2Played && !NarrativeDirector.IsPlayingId("SYS_CA_IMPACT"))
            {
                if (cue2ReadyAt < 0f) cue2ReadyAt = elapsed + 0.15f;
                if (elapsed >= cue2ReadyAt)
                {
                    cue2Played = true;
                    NarrativeDirector.Play("GND_CA_BRIEF");
                }
            }

            bool voiceDone = cue2Played && !NarrativeDirector.IsPlaying;
            bool shouldFinish = (voiceDone && elapsed >= 5.0f) || elapsed >= 13.5f;
            UpdateOverlayAndFinish(shouldFinish, cutOutColor: new Color(0.03f, 0.04f, 0.05f), cutDuration: 0.35f, staticIntensity: impactTriggered ? 0.22f : 0.10f);
        }

        private void UpdateAirlockDepressurize(float dt)
        {
            float progress = Mathf.Clamp01(elapsed / 5.4f);
            if (mainCam != null)
            {
                Vector3 pos = Vector3.Lerp(new Vector3(-0.35f, 1.50f, -13.2f), new Vector3(0f, 1.50f, -16.8f), progress);
                Vector3 target = new Vector3(0f, 1.45f, -20.0f);
                mainCam.transform.position = pos;
                mainCam.transform.rotation = Quaternion.LookRotation((target - pos).normalized, Vector3.up);
            }

            if (beaconLight != null)
                beaconLight.transform.Rotate(Vector3.up, 220f * dt, Space.World);

            float kpa = Mathf.Lerp(101.3f, 0f, Mathf.Clamp01(elapsed / 2.1f));
            telemetryText.text = $"RA-PWR → FX-COM  |  {kpa:0.0} kPa";

            if (!hissPlayed && elapsed >= 0.20f)
            {
                hissPlayed = true;
                StationAudio.Play(StationCue.HissOff, 0.66f, 0f, 0.94f, priority: 2);
            }
            float leakLevel = Mathf.Clamp01(1f - elapsed / 2.2f) * 0.42f;
            if (leakLevel > 0.01f && !finishing)
                StationAudio.Drive(StationCue.Leak, leakLevel, 0.9f + 0.2f * leakLevel);

            if (!cue1Played && elapsed >= 0.85f)
            {
                cue1Played = true;
                NarrativeDirector.Play("SYS_CB_AIRLOCK");
            }
            if (cue1Played && !cue2Played && !NarrativeDirector.IsPlayingId("SYS_CB_AIRLOCK"))
            {
                if (cue2ReadyAt < 0f) cue2ReadyAt = elapsed + 0.18f;
                if (elapsed >= cue2ReadyAt)
                {
                    cue2Played = true;
                    NarrativeDirector.Play("GND_CB_BRIEF");
                }
            }

            bool voiceDone = cue2Played && !NarrativeDirector.IsPlaying;
            bool shouldFinish = (voiceDone && elapsed >= 5.0f) || elapsed >= 13.5f;
            UpdateOverlayAndFinish(shouldFinish, cutOutColor: Color.white, cutDuration: 0.40f, staticIntensity: 0.25f);
        }

        private void UpdateRedAlertDeparture(float dt)
        {
            float progress = Mathf.Clamp01(elapsed / 5.4f);
            bool inAlert = elapsed >= 0.30f;

            if (inAlert)
            {
                stampText.color = RedAlert;
                telemetryText.color = RedAlert;
                telemetryText.text = "FX-COM → FX-CMD  |  RED ALERT";

                alertTimer += dt;
                if (alertTimer >= 1.15f)
                {
                    alertTimer = 0f;
                    StationAudio.Play(StationCue.Alert, 0.50f, 0f, 1.0f, priority: 1);
                    Terminal.Vibrate(VibratePreset.Warn, prio: 1);
                }

                float pulse = 0.30f + 0.70f * (0.5f + 0.5f * Mathf.Sin((elapsed - 0.30f) * 8.8f));
                foreach (var lb in ceilingLights)
                {
                    lb.Light.color = RedAlert;
                    lb.Light.intensity = lb.Intensity * pulse;
                }
                foreach (var lb in coveLights)
                {
                    lb.Light.color = RedAlert;
                    lb.Light.intensity = lb.Intensity * 2.2f * pulse;
                }
                if (colorAdjustments != null)
                    colorAdjustments.colorFilter.value = new Color(1f, 0.74f, 0.72f);
            }

            if (mainCam != null)
            {
                Vector3 pos = Vector3.Lerp(new Vector3(0f, 1.55f, -1.5f), new Vector3(0f, 1.55f, -15.5f), Mathf.SmoothStep(0f, 1f, progress));
                float jitterX = inAlert ? Mathf.Sin(elapsed * 29f) * 0.015f : 0f;
                float jitterY = inAlert ? Mathf.Cos(elapsed * 23f) * 0.010f : 0f;
                mainCam.transform.SetPositionAndRotation(pos + new Vector3(jitterX, jitterY, 0f), Quaternion.Euler(0f, 180f, 0f));
            }

            if (!cue1Played && elapsed >= 0.45f)
            {
                cue1Played = true;
                NarrativeDirector.Play("SYS_CC_AUTH");
            }
            if (cue1Played && !cue2Played && !NarrativeDirector.IsPlayingId("SYS_CC_AUTH"))
            {
                if (cue2ReadyAt < 0f) cue2ReadyAt = elapsed + 0.15f;
                if (elapsed >= cue2ReadyAt)
                {
                    cue2Played = true;
                    NarrativeDirector.Play("GND_CC_BRIEF");
                }
            }

            bool voiceDone = cue2Played && !NarrativeDirector.IsPlaying;
            bool shouldFinish = (voiceDone && elapsed >= 5.2f) || elapsed >= 13.5f;
            UpdateOverlayAndFinish(shouldFinish, cutOutColor: new Color(0.18f, 0.02f, 0.02f), cutDuration: 0.35f, staticIntensity: inAlert ? 0.30f : 0.10f);
        }

        private void UpdateOverlayAndFinish(bool shouldFinish, Color cutOutColor, float cutDuration, float staticIntensity)
        {
            if (!finishing && shouldFinish)
            {
                finishing = true;
                cutOutAt = elapsed;
                StationAudio.Play(StationCue.Cut, 0.38f);
            }

            float cutInAlpha = 1f - Mathf.Clamp01(elapsed / 0.35f);
            float outT = finishing ? Mathf.Clamp01((elapsed - cutOutAt) / cutDuration) : 0f;

            if (noiseOverlay != null)
            {
                float alpha = Mathf.Max(staticIntensity, Mathf.Max(cutInAlpha, outT) * 0.92f);
                noiseOverlay.color = new Color(1f, 1f, 1f, alpha);
            }

            if (flashOverlay != null)
            {
                float flashAlpha = id == CutsceneId.RedAlertDeparture && elapsed < 0.25f
                    ? (1f - elapsed / 0.25f) * 0.35f
                    : outT;
                Color c = id == CutsceneId.RedAlertDeparture && elapsed < 0.25f ? Cyan : cutOutColor;
                c.a = flashAlpha;
                flashOverlay.color = c;
            }

            if (finishing && outT >= 1f)
                FinishImmediately();
        }

        private void FinishImmediately()
        {
            var cb = onComplete;
            onComplete = null;
            if (active == this) active = null;
            Destroy(gameObject);
            cb?.Invoke();
        }
    }
}
