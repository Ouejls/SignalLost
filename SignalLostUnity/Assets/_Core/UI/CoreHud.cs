using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace SignalLost.Core.UI
{
    /// <summary>Shared exhibition HUD. Each room owns its instruments and supplies its current objective and feedback.</summary>
    public sealed class CoreHud : MonoBehaviour
    {
        public static readonly Color Cyan = new(.45f, .92f, 1f);
        public static readonly Color Amber = new(1f, .75f, .3f);
        private static readonly Color Ink = new(.025f, .065f, .075f, .92f);
        private static Font sharedFont;
        public static Font Typeface => sharedFont != null ? sharedFont : sharedFont = Font.CreateDynamicFontFromOSFont(
            new[] { "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "SimHei", "Arial" }, 36);

        public RectTransform Header { get; private set; }
        public Text Stage { get; private set; }
        public Text Objective { get; private set; }
        public bool StaffVisible { get; private set; }
        private readonly List<GameObject> staff = new();
        private RectTransform feedback;
        private Text message;

        public static Canvas CreateCanvas(Transform owner, string name, Camera camera, int order, bool interactive)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(owner, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = camera != null ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
            if (camera != null)
            {
                canvas.worldCamera = camera;
                canvas.planeDistance = camera.nearClipPlane + .1f;
            }
            canvas.sortingOrder = order;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            if (interactive)
            {
                go.AddComponent<GraphicRaycaster>();
                if (FindFirstObjectByType<EventSystem>() == null)
                {
                    var ev = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                    ev.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
                }
            }
            return canvas;
        }

        public static CoreHud Build(RectTransform canvas)
        {
            var hud = canvas.gameObject.AddComponent<CoreHud>();
            hud.Header = Plate(canvas, "CurrentObjective", new Vector2(.15f, .845f), new Vector2(.85f, .976f));
            hud.Stage = Label(hud.Header, "Stage", 21, Cyan, new Vector2(.02f, .68f), new Vector2(.98f, .95f));
            hud.Objective = Label(hud.Header, "Objective", 39, Color.white, new Vector2(.02f, .04f), new Vector2(.98f, .68f));
            hud.feedback = Plate(canvas, "Feedback", new Vector2(.24f, .15f), new Vector2(.76f, .253f));
            hud.message = Label(hud.feedback, "Message", 29, Amber, new Vector2(.023f, .06f), new Vector2(.977f, .94f));
            hud.feedback.gameObject.SetActive(false);
            return hud;
        }

        public static RectTransform Region(Transform parent, string name, Vector2 min, Vector2 max)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        public static RectTransform Plate(Transform parent, string name, Vector2 min, Vector2 max)
        {
            var rect = Region(parent, name, min, max);
            var image = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = Ink;
            image.raycastTarget = false;
            return rect;
        }

        public static Text Label(Transform parent, string name, int size, Color color, Vector2 min, Vector2 max)
        {
            var text = Region(parent, name, min, max).gameObject.AddComponent<Text>();
            text.font = Typeface;
            text.fontSize = size;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Max(16, size * 2 / 3);
            text.resizeTextMaxSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        public void SetFeedback(string hint, string toast, Color toastColor)
        {
            var showToast = !string.IsNullOrEmpty(toast);
            var value = showToast ? toast : hint;
            feedback.gameObject.SetActive(!string.IsNullOrEmpty(value));
            message.text = value ?? "";
            message.color = showToast ? toastColor : Amber;
        }

        public void StaffOnly(GameObject item)
        {
            staff.Add(item);
            item.SetActive(StaffVisible);
        }

        private void Update()
        {
            if (Keyboard.current?.hKey.wasPressedThisFrame != true) return;
            StaffVisible = !StaffVisible;
            foreach (var item in staff) item.SetActive(StaffVisible);
        }

        public Text CreateGripLabel()
        {
            var text = Label(transform, "Grip", 21, Cyan, Vector2.zero, Vector2.zero);
            text.rectTransform.sizeDelta = new Vector2(290, 38);
            var back = text.gameObject.AddComponent<UnityEngine.UI.Outline>();
            back.effectColor = new Color(0, .03f, .04f, .96f);
            back.effectDistance = new Vector2(2, -2);
            return text;
        }

        public void PlaceGrip(Text label, RectTransform reticle, string value, Color color)
        {
            label.enabled = reticle.gameObject.activeSelf && !string.IsNullOrEmpty(value);
            if (!label.enabled) return;
            var bounds = ((RectTransform)transform).rect.size;
            var half = label.rectTransform.sizeDelta * .5f;
            var pos = reticle.anchoredPosition;
            label.rectTransform.anchoredPosition = new Vector2(Mathf.Clamp(pos.x, half.x, bounds.x - half.x),
                Mathf.Clamp(pos.y - 36f, half.y, bounds.y - half.y));
            label.text = value;
            label.color = color;
        }
    }
}
