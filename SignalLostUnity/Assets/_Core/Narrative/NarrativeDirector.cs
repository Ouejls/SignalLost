using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using SignalLost.Core.Audio;
using SignalLost.Core.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SignalLost.Core.Narrative
{
    /// <summary>
    /// Centralized narrative voice playback, queue management, and unified EN/ZH subtitle overlay.
    /// Falls back gracefully to timed subtitles when a voice AudioClip is not yet present in Resources/Voice/.
    /// </summary>
    public sealed class NarrativeDirector : MonoBehaviour
    {
        private static readonly Color PlateColor = new(.055f, .065f, .075f, .82f);
        private static readonly Color SystemAccent = CoreHud.Cyan;
        private static readonly Color GroundAccent = new(.906f, .490f, .208f, 1f);
        private static readonly Color SubtitleTextColor = new(.95f, .96f, .96f, 1f);

        private sealed class DialogueEntry
        {
            [JsonProperty("id")] public string Id;
            [JsonProperty("group")] public string Group;
            [JsonProperty("speaker")] public string Speaker;
            [JsonProperty("en")] public string En;
            [JsonProperty("zh")] public string Zh;
            [JsonProperty("fallback_duration")] public float FallbackDuration = 3f;
        }

        private static NarrativeDirector active;

        private readonly Dictionary<string, DialogueEntry> entries = new(StringComparer.Ordinal);
        private readonly Dictionary<string, AudioClip> clipCache = new(StringComparer.Ordinal);
        private readonly Dictionary<string, float> lastStartedAt = new(StringComparer.Ordinal);
        private readonly Queue<string> queue = new();

        private AudioSource systemSource;
        private AudioSource groundSource;

        private RectTransform subtitleBar;
        private Image accentBar;
        private Text speakerLabel;
        private Text bodyLabel;
        private CanvasGroup canvasGroup;

        private DialogueEntry current;
        private float lineEndsAt;
        private float subtitleHidesAt;
        private float targetAlpha;

        public static bool LinkAnnounced { get; private set; }
        public static bool IsPlaying => active != null && active.current != null;
        public static string CurrentId => active != null && active.current != null ? active.current.Id : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            active = null;
            LinkAnnounced = false;
            SceneManager.sceneLoaded -= OnSceneLoadedStatic;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterSceneHook()
        {
            SceneManager.sceneLoaded -= OnSceneLoadedStatic;
            SceneManager.sceneLoaded += OnSceneLoadedStatic;
        }

        private static void OnSceneLoadedStatic(Scene scene, LoadSceneMode mode)
        {
            if (active != null && mode == LoadSceneMode.Single)
                active.UpdatePlacementForScene(scene.name);
        }

        private static NarrativeDirector EnsureInstance()
        {
            if (active != null) return active;
            var go = new GameObject("Narrative Director");
            DontDestroyOnLoad(go);
            active = go.AddComponent<NarrativeDirector>();
            return active;
        }

        public static void MarkLinkAnnounced() => LinkAnnounced = true;

        public static void ResetSession()
        {
            LinkAnnounced = false;
            if (active != null) active.ClearPlayback();
        }

        public static bool IsPlayingId(string id) =>
            !string.IsNullOrEmpty(id) && active != null && active.current != null && active.current.Id == id;

        public static bool IsPlayingOrQueued(string id)
        {
            if (string.IsNullOrEmpty(id) || active == null) return false;
            if (active.current != null && active.current.Id == id) return true;
            return active.queue.Contains(id);
        }

        public static void Play(string id, bool interrupt = false, float cooldown = 0f)
        {
            if (string.IsNullOrEmpty(id)) return;
            EnsureInstance().EnqueueOrPlay(id, interrupt, cooldown);
        }

        public static void Queue(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            EnsureInstance().EnqueueOrPlay(id, interrupt: false, cooldown: 0f);
        }

        public static void StopAll()
        {
            if (active != null) active.ClearPlayback();
        }

        private void Awake()
        {
            if (active != null && active != this)
            {
                Destroy(gameObject);
                return;
            }
            active = this;
            DontDestroyOnLoad(gameObject);

            LoadDialogueTable();
            systemSource = CreateVoiceSource("SystemVoice");
            groundSource = CreateVoiceSource("GroundVoice");
            BuildSubtitleUi();
            UpdatePlacementForScene(SceneManager.GetActiveScene().name);
            ExhibitLanguage.LanguageChanged += RefreshSubtitleText;
        }

        private void OnDestroy()
        {
            ExhibitLanguage.LanguageChanged -= RefreshSubtitleText;
            if (active == this) active = null;
        }

        private AudioSource CreateVoiceSource(string channelName)
        {
            var child = new GameObject(channelName);
            child.transform.SetParent(transform, false);
            var src = child.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.dopplerLevel = 0f;
            src.spatialBlend = 0f;
            src.priority = 20;
            src.volume = 0.94f;
            return src;
        }

        private void LoadDialogueTable()
        {
            entries.Clear();
            var asset = Resources.Load<TextAsset>("Narrative/dialogue_table");
            if (asset == null)
            {
                Debug.LogError("[Narrative] Missing Resources/Narrative/dialogue_table.json");
                return;
            }

            try
            {
                var list = JsonConvert.DeserializeObject<DialogueEntry[]>(asset.text);
                if (list == null) return;
                foreach (var entry in list)
                {
                    if (entry != null && !string.IsNullOrEmpty(entry.Id))
                        entries[entry.Id] = entry;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[Narrative] Failed to parse dialogue_table.json: " + ex.Message);
            }
        }

        private void BuildSubtitleUi()
        {
            var canvasGo = new GameObject("NarrativeSubtitleCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            var root = (RectTransform)canvasGo.transform;
            subtitleBar = CoreHud.Region(root, "SubtitleBar", new Vector2(.5f, 0f), new Vector2(.5f, 0f));
            subtitleBar.pivot = new Vector2(.5f, 0f);
            subtitleBar.anchoredPosition = new Vector2(0f, 92f);
            subtitleBar.sizeDelta = new Vector2(1060f, 92f);

            var bg = subtitleBar.gameObject.AddComponent<Image>();
            bg.color = PlateColor;
            bg.raycastTarget = false;

            canvasGroup = subtitleBar.gameObject.AddComponent<CanvasGroup>();
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            var accentRect = CoreHud.Region(subtitleBar, "Accent", new Vector2(0f, 0f), new Vector2(0f, 1f));
            accentRect.pivot = new Vector2(0f, .5f);
            accentRect.sizeDelta = new Vector2(4f, 0f);
            accentBar = accentRect.gameObject.AddComponent<Image>();
            accentBar.color = SystemAccent;
            accentBar.raycastTarget = false;

            speakerLabel = CoreHud.Region(subtitleBar, "Speaker", new Vector2(0f, .64f), new Vector2(1f, .96f)).gameObject.AddComponent<Text>();
            speakerLabel.font = CoreHud.Typeface;
            speakerLabel.fontSize = 16;
            speakerLabel.fontStyle = FontStyle.Bold;
            speakerLabel.alignment = TextAnchor.MiddleLeft;
            speakerLabel.color = SystemAccent;
            speakerLabel.raycastTarget = false;
            speakerLabel.rectTransform.offsetMin = new Vector2(24f, 0f);
            speakerLabel.rectTransform.offsetMax = new Vector2(-24f, 0f);

            bodyLabel = CoreHud.Region(subtitleBar, "Line", new Vector2(0f, .08f), new Vector2(1f, .66f)).gameObject.AddComponent<Text>();
            bodyLabel.font = CoreHud.Typeface;
            bodyLabel.fontSize = 26;
            bodyLabel.resizeTextForBestFit = true;
            bodyLabel.resizeTextMinSize = 18;
            bodyLabel.resizeTextMaxSize = 26;
            bodyLabel.alignment = TextAnchor.MiddleLeft;
            bodyLabel.color = SubtitleTextColor;
            bodyLabel.raycastTarget = false;
            bodyLabel.rectTransform.offsetMin = new Vector2(24f, 0f);
            bodyLabel.rectTransform.offsetMax = new Vector2(-24f, 0f);

            var shadow = bodyLabel.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, .78f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
        }

        private void UpdatePlacementForScene(string sceneName)
        {
            if (subtitleBar == null) return;
            // Level2Shaft places a 316px circular radar centered at y=178 (top at y=336) and telemetry wings beside it.
            float y = sceneName == "Level2Shaft" ? 376f : 92f;
            subtitleBar.anchoredPosition = new Vector2(0f, y);
        }

        private void EnqueueOrPlay(string id, bool interrupt, float cooldown)
        {
            if (!entries.TryGetValue(id, out var entry))
            {
                Debug.LogWarning($"[Narrative] Unknown dialogue id: {id}");
                return;
            }
            if (!interrupt && cooldown > 0f && lastStartedAt.TryGetValue(id, out float prevAt) && Time.unscaledTime < prevAt + cooldown)
                return;

            if (interrupt)
            {
                StopAudioOnly();
                queue.Clear();
                StartEntry(entry);
                return;
            }

            if (current == null)
            {
                StartEntry(entry);
                return;
            }

            if (current.Id == id || queue.Contains(id)) return;
            queue.Enqueue(id);
        }

        private void StartEntry(DialogueEntry entry)
        {
            current = entry;
            lastStartedAt[entry.Id] = Time.unscaledTime;

            var clip = LoadClip(entry.Id);
            var isGround = string.Equals(entry.Speaker, "Ground", StringComparison.OrdinalIgnoreCase);
            var src = isGround ? groundSource : systemSource;
            var other = isGround ? systemSource : groundSource;
            if (other != null && other.isPlaying) other.Stop();

            float duration;
            if (clip != null)
            {
                src.clip = clip;
                src.Play();
                duration = Mathf.Max(0.8f, clip.length);
                StationAudio.DuckForVoice(AudioSettings.dspTime + duration + 0.15);
                Debug.Log($"[Narrative] ▶ {entry.Id} ({duration:0.00}s)");
            }
            else
            {
                duration = Mathf.Max(1.4f, entry.FallbackDuration);
                Debug.Log($"[Narrative] ▶ {entry.Id} (subtitle-only {duration:0.00}s, clip missing)");
            }

            lineEndsAt = Time.unscaledTime + duration + 0.10f;
            subtitleHidesAt = Time.unscaledTime + Mathf.Max(duration + 0.25f, 1.4f);
            targetAlpha = 1f;
            ApplyEntryVisuals(entry);
        }

        private AudioClip LoadClip(string id)
        {
            if (clipCache.TryGetValue(id, out var cached)) return cached;
            var loaded = Resources.Load<AudioClip>("Voice/" + id);
            clipCache[id] = loaded;
            return loaded;
        }

        private void ApplyEntryVisuals(DialogueEntry entry)
        {
            if (subtitleBar == null) return;
            bool isGround = string.Equals(entry.Speaker, "Ground", StringComparison.OrdinalIgnoreCase);
            Color accent = isGround ? GroundAccent : SystemAccent;
            accentBar.color = accent;
            speakerLabel.color = accent;
            RefreshSubtitleText();
        }

        private void RefreshSubtitleText()
        {
            if (current == null || speakerLabel == null || bodyLabel == null) return;
            bool isGround = string.Equals(current.Speaker, "Ground", StringComparison.OrdinalIgnoreCase);
            bool english = ExhibitLanguage.IsEnglish;
            speakerLabel.text = isGround ? (english ? "GROUND" : "指挥中心") : (english ? "SYSTEM" : "系统");
            bodyLabel.text = english ? current.En : current.Zh;
        }

        private void StopAudioOnly()
        {
            if (systemSource != null && systemSource.isPlaying) systemSource.Stop();
            if (groundSource != null && groundSource.isPlaying) groundSource.Stop();
        }

        private void ClearPlayback()
        {
            StopAudioOnly();
            queue.Clear();
            current = null;
            lineEndsAt = 0f;
            subtitleHidesAt = 0f;
            targetAlpha = 0f;
            if (canvasGroup != null) canvasGroup.alpha = 0f;
        }

        private void Update()
        {
            if (current != null)
            {
                var src = string.Equals(current.Speaker, "Ground", StringComparison.OrdinalIgnoreCase) ? groundSource : systemSource;
                bool clipPlaying = src != null && src.isPlaying;
                bool lineDone = !clipPlaying && Time.unscaledTime >= lineEndsAt;

                if (lineDone)
                {
                    if (queue.Count > 0)
                    {
                        var nextId = queue.Dequeue();
                        if (entries.TryGetValue(nextId, out var nextEntry))
                        {
                            StartEntry(nextEntry);
                            return;
                        }
                    }
                    current = null;
                }
            }

            if (current == null && Time.unscaledTime >= subtitleHidesAt)
                targetAlpha = 0f;

            if (canvasGroup != null)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, targetAlpha, dt * 7f);
            }
        }
    }
}
