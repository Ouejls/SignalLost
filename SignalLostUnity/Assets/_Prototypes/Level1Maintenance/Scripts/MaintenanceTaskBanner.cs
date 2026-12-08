using SignalLost.Core.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level1Maintenance
{
    /// <summary>One-line task display: turn the central block, split, then scan text into view.</summary>
    public sealed class MaintenanceTaskBanner : MonoBehaviour
    {
        public enum Motion { Calibration, Appear, Rotate, Expand, Hold, Collapse }
        public const float AppearDuration = 0.18f;
        public const float RotateDuration = 0.45f;
        public const float ScanDuration = 0.48f;
        public const float TitleHold = 2.2f;
        private const float MinimumHold = 0.65f;
        public string LevelTitle { get; set; } = "第一关 · 例行检修";
        public string CalibrationTitle { get; set; } = "PWR-01 / 机械臂校准";
        private RectTransform clip, textRect, bars, leftBar, rightBar, backdrop;
        private Image backdropImage;
        private CanvasGroup barOpacity;
        private Text text;
        private float elapsed, halfWidth, rotation, turnStart;
        private string requestedKey, requestedText, displayedKey;
        private bool initialized, started;

        public Motion Phase { get; private set; }
        public string DisplayedText => text != null ? text.text : "";
        public float ScanReveal { get; private set; }
        public float BarHalfSpread => leftBar != null ? Mathf.Abs(leftBar.anchoredPosition.x) : 0;

        public void ResetPresentation() => started = false;

        public void Initialize()
        {
            if (initialized) return;
            initialized = true;
            var rect = (RectTransform)transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.825f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(1540, 108);
            var background = GetComponent<Image>();
            if (background != null) background.enabled = false;
            // The shared HUD remains unchanged for other rooms. This room owns
            // its single large task line rather than the old two-line header.
            foreach (Transform child in transform) child.gameObject.SetActive(false);
            backdrop = Node(transform, "TaskBackdrop", new Vector2(0, 76));
            backdropImage = backdrop.gameObject.AddComponent<Image>();
            backdropImage.color = new Color(0.055f, 0.065f, 0.075f, 0);
            backdropImage.raycastTarget = false;
            clip = Node(transform, "TaskScanMask", new Vector2(0, 108));
            clip.gameObject.AddComponent<RectMask2D>();
            textRect = Node(clip, "TaskText", new Vector2(1460, 108));
            // Compensate for the CJK font's baseline so the visible glyphs sit
            // on the same horizontal center as the rails and backing.
            textRect.anchoredPosition = new Vector2(0, 9);
            text = textRect.gameObject.AddComponent<Text>();
            text.font = CoreHud.Typeface;
            text.fontSize = 52;
            text.fontStyle = FontStyle.Bold;
            text.color = MaintenanceHud.Cyan;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 40;
            text.resizeTextMaxSize = 52;
            text.raycastTarget = false;
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.01f, 0.035f, 0.045f, 0.8f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
            bars = Node(transform, "TaskFrame", new Vector2(12, 76));
            barOpacity = bars.gameObject.AddComponent<CanvasGroup>();
            barOpacity.blocksRaycasts = barOpacity.interactable = false;
            leftBar = Bar("LeftBar", -3);
            rightBar = Bar("RightBar", 3);
            Apply(0, 0, 0);
        }

        public void Present(bool calibrating, string key, string message, float deltaTime)
        {
            Initialize();
            requestedKey = key;
            requestedText = message;
            if (calibrating)
            {
                started = false;
                displayedKey = null;
                Phase = Motion.Calibration;
                SetText(SignalLost.Core.UI.ExhibitLanguage.Local(CalibrationTitle));
                rotation = 0;
                Apply(1, 0, 1);
                return;
            }
            if (!started)
            {
                started = true;
                displayedKey = "intro";
                SetText(SignalLost.Core.UI.ExhibitLanguage.Local(LevelTitle));
                elapsed = rotation = 0;
                Phase = Motion.Appear;
                Apply(0, 0, 0);
            }
            Advance(Mathf.Max(0, deltaTime));
        }

        private void Advance(float dt)
        {
            // Consume complete phases when a frame is long; a queued stage
            // change never interrupts a scan halfway or replaces visible text.
            for (var pass = 0; pass < 12; pass++)
            {
                if (Phase == Motion.Hold)
                {
                    if (displayedKey == requestedKey)
                    {
                        if (text.text != requestedText) { SetText(requestedText); Apply(1, rotation, 1); }
                        elapsed += dt;
                        return;
                    }
                    var wait = displayedKey == "intro" ? TitleHold : MinimumHold;
                    var remaining = Mathf.Max(0, wait - elapsed);
                    if (dt < remaining) { elapsed += dt; return; }
                    dt -= remaining;
                    elapsed = 0;
                    Phase = Motion.Collapse;
                }
                var duration = Phase == Motion.Appear ? AppearDuration : Phase == Motion.Rotate ? RotateDuration : ScanDuration;
                var step = Mathf.Min(dt, duration - elapsed);
                elapsed += step;
                dt -= step;
                var t = Mathf.Clamp01(elapsed / duration);
                var eased = Mathf.SmoothStep(0, 1, t);
                switch (Phase)
                {
                    case Motion.Appear: Apply(0, rotation, eased); break;
                    case Motion.Rotate: rotation = turnStart + eased * 180; Apply(0, rotation, 1); break;
                    case Motion.Expand: Apply(eased, rotation, 1); break;
                    case Motion.Collapse: Apply(1 - eased, rotation, 1); break;
                }
                if (t < 1) return;
                elapsed = 0;
                switch (Phase)
                {
                    case Motion.Appear: turnStart = rotation; Phase = Motion.Rotate; break;
                    case Motion.Rotate: Phase = Motion.Expand; break;
                    case Motion.Expand: Phase = Motion.Hold; break;
                    case Motion.Collapse:
                        displayedKey = requestedKey;
                        SetText(requestedText);
                        turnStart = rotation;
                        Phase = Motion.Rotate;
                        break;
                }
                if (dt <= 0) return;
            }
        }

        private void SetText(string value)
        {
            text.text = value;
            var width = Mathf.Clamp(text.preferredWidth, 80, 1460);
            textRect.sizeDelta = new Vector2(width, 108);
            halfWidth = width * 0.5f + 28;
        }

        private void Apply(float reveal, float angle, float alpha)
        {
            ScanReveal = reveal;
            clip.sizeDelta = new Vector2(halfWidth * 2 * reveal, 108);
            text.enabled = reveal > 0;
            // Keep the scan and the two side rails on one horizontal axis.
            // Rotation only runs while they meet in the center as one block.
            bars.localRotation = Quaternion.Euler(0, 0, angle);
            var spread = Mathf.Lerp(3, halfWidth, reveal);
            backdrop.sizeDelta = new Vector2(Mathf.Max(0, spread * 2 - 6), 76);
            backdropImage.color = new Color(0.055f, 0.065f, 0.075f, 0.72f * reveal * alpha);
            var flipped = Mathf.Cos(angle * Mathf.Deg2Rad) < 0;
            leftBar.anchoredPosition = new Vector2(flipped ? spread : -spread, 0);
            rightBar.anchoredPosition = -leftBar.anchoredPosition;
            barOpacity.alpha = alpha;
        }

        private RectTransform Bar(string name, float x)
        {
            var rect = Node(bars, name, new Vector2(6, 76));
            rect.anchoredPosition = new Vector2(x, 0);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = MaintenanceHud.Cyan;
            image.raycastTarget = false;
            return rect;
        }

        private static RectTransform Node(Transform parent, string name, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            return rect;
        }
    }
}
