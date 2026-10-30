// 关卡 2 的主画面 HUD（白模）：步骤与目标、分级提示、状态读数、短消息，左下角的全息雷达（docs/关卡设计.md 2.5）。
// 界面在 Awake 里用代码搭（uGUI，Screen Space Overlay，按 1920×1080 缩放），场景里只需要挂这个组件。
// 中文用系统字体（微软雅黑等）动态生成，不依赖字体资源。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level2Shaft
{
    public sealed class ShaftHud : MonoBehaviour
    {
        public static readonly Color Info = new(0.45f, 0.92f, 1f);
        public static readonly Color Good = new(0.4f, 1f, 0.55f);
        public static readonly Color Warn = new(1f, 0.75f, 0.3f);
        public static readonly Color Bad = new(1f, 0.42f, 0.36f);

        private static readonly string[] FontNames = { "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "SimHei", "Arial" };

        [SerializeField] private CablePendulum pendulum;
        [Tooltip("机器人镜头，雷达上标出它的位置")]
        [SerializeField] private Transform viewer;
        [Tooltip("雷达直径（参考分辨率 1920×1080 下的像素）")]
        [SerializeField] private float radarSize = 440f;

        private Font font;
        private Text title;
        private Text objective;
        private Text hint;
        private Text center;
        private Text status;
        private Text help;
        private Text radarCaption;
        private RadarGraphic radar;
        private readonly List<(Text text, float until)> toasts = new();
        private RectTransform toastRoot;
        private readonly Dictionary<ShaftSocket, Text> socketLabels = new();
        private int hintLevel;
        private bool helpVisible = true;

        private void Awake()
        {
            font = Font.CreateDynamicFontFromOSFont(FontNames, 32);
            var canvasObject = new GameObject("HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            var root = (RectTransform)canvasObject.transform;

            // 顶部居中：步骤与目标
            var top = Panel(root, "Objective", new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(980f, 112f));
            title = Label(top, "Title", 22, TextAnchor.UpperCenter, Info, new Vector2(0f, -12f), new Vector2(940f, 32f));
            objective = Label(top, "Text", 30, TextAnchor.UpperCenter, Color.white, new Vector2(0f, -46f), new Vector2(940f, 60f));

            // 底部居中：分级提示
            hint = Label(root, "Hint", 30, TextAnchor.LowerCenter, Warn, Vector2.zero, new Vector2(1000f, 120f));
            Anchor(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(60f, 40f));
            hint.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);

            // 中央：大号消息（等待接入、暂停、完成）
            center = Label(root, "Center", 44, TextAnchor.MiddleCenter, Color.white, Vector2.zero, new Vector2(1200f, 220f));
            Anchor(center.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f));
            center.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);

            // 右上：状态读数；右下：快捷键
            status = Label(root, "Status", 20, TextAnchor.UpperRight, new Color(0.75f, 0.9f, 0.95f), Vector2.zero, new Vector2(620f, 80f));
            Anchor(status.rectTransform, new Vector2(1f, 1f), new Vector2(-24f, -24f));
            help = Label(root, "Help", 18, TextAnchor.LowerRight, new Color(0.6f, 0.75f, 0.8f, 0.8f), Vector2.zero, new Vector2(900f, 40f));
            Anchor(help.rectTransform, new Vector2(1f, 0f), new Vector2(-24f, 20f));
            help.text = "R 重置整关 · C 重新校准 · K 跳过（60 秒后，Shift+K 随时）· WASD 键盘倾斜 · F1 网络调试 · H 隐藏本行";

            // 右侧中部：短消息
            toastRoot = new GameObject("Toasts", typeof(RectTransform)).GetComponent<RectTransform>();
            toastRoot.SetParent(root, false);
            Anchor(toastRoot, new Vector2(0.5f, 0.5f), new Vector2(0f, -120f));
            toastRoot.sizeDelta = new Vector2(1000f, 200f);

            // 左下：雷达
            var radarObject = new GameObject("Radar", typeof(RectTransform), typeof(CanvasRenderer), typeof(RadarGraphic));
            var radarRect = radarObject.GetComponent<RectTransform>();
            radarRect.SetParent(root, false);
            radarRect.sizeDelta = new Vector2(radarSize, radarSize);
            radarRect.anchorMin = radarRect.anchorMax = Vector2.zero;
            radarRect.pivot = Vector2.zero;
            radarRect.anchoredPosition = new Vector2(28f, 28f);
            radar = radarObject.GetComponent<RadarGraphic>();
            radar.raycastTarget = false;
            radar.Setup(pendulum, viewer);
            radarCaption = Label(radarRect, "Caption", 18, TextAnchor.LowerLeft, Info, Vector2.zero, new Vector2(radarSize, 28f));
            Anchor(radarCaption.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 4f));
            radarCaption.rectTransform.pivot = new Vector2(0f, 0f);
            radarCaption.text = "竖井雷达 · 俯视 · 上方 = 镜头前方";

            if (pendulum != null)
                foreach (var socket in pendulum.Sockets)
                {
                    if (socket == null) continue;
                    var label = Label(radarRect, socket.name, 16, TextAnchor.MiddleLeft, Color.white, Vector2.zero, new Vector2(120f, 24f));
                    label.rectTransform.anchorMin = label.rectTransform.anchorMax = Vector2.zero;
                    label.rectTransform.pivot = new Vector2(0f, 0.5f);
                    label.text = socket.DisplayName;
                    socketLabels[socket] = label;
                }
        }

        public void SetStep(string titleText, string objectiveText)
        {
            title.text = titleText;
            objective.text = objectiveText;
        }

        /// <summary>level：1 文字，2 动作，3 可跳过（额外显示工作人员提示）；text 为 null 时隐藏</summary>
        public void SetHint(string text, int level)
        {
            hintLevel = level;
            hint.text = text == null ? "" : level >= 3 ? $"{text}\n<size=22><color=#9ab>工作人员：按 K 跳过此步骤</color></size>" : text;
        }

        public void SetCenter(string text) => center.text = text ?? "";

        public void SetStatus(string text) => status.text = text;

        public void ShowOrbitHint(bool on)
        {
            if (radar != null) radar.OrbitHint = on;
        }

        public void Toast(string text, Color color)
        {
            var label = Label(toastRoot, "Toast", 30, TextAnchor.MiddleCenter, color, Vector2.zero, new Vector2(1000f, 44f));
            label.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
            label.text = text;
            toasts.Add((label, Time.unscaledTime + 2.6f));
            while (toasts.Count > 3)
            {
                Destroy(toasts[0].text.gameObject);
                toasts.RemoveAt(0);
            }
        }

        private void Update()
        {
            var k = Keyboard.current;
            if (k != null && k.hKey.wasPressedThisFrame)
            {
                helpVisible = !helpVisible;
                help.enabled = helpVisible;
            }

            // 短消息自下而上排列，最后半秒淡出
            for (var i = toasts.Count - 1; i >= 0; i--)
            {
                var (text, until) = toasts[i];
                var left = until - Time.unscaledTime;
                if (left <= 0f)
                {
                    Destroy(text.gameObject);
                    toasts.RemoveAt(i);
                    continue;
                }
                var c = text.color;
                c.a = Mathf.Clamp01(left / 0.5f);
                text.color = c;
                text.rectTransform.anchoredPosition = new Vector2(0f, (toasts.Count - 1 - i) * 46f);
            }

            if (hintLevel > 0) hint.color = Color.Lerp(Warn, Color.white, 0.25f + 0.25f * Mathf.Sin(Time.unscaledTime * 3f));

            foreach (var (socket, label) in socketLabels)
            {
                label.rectTransform.anchoredPosition = radar.ToLocal(socket.CaptureCenter) + new Vector2(12f, 0f);
                label.color = socket.Current switch
                {
                    ShaftSocket.State.Target => Warn,
                    ShaftSocket.State.Locked => Good,
                    _ => new Color(0.6f, 0.7f, 0.75f),
                };
            }
        }

        private RectTransform Panel(RectTransform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(anchor.x, anchor.y);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var image = go.GetComponent<Image>();
            image.color = new Color(0.02f, 0.08f, 0.1f, 0.55f);
            image.raycastTarget = false;
            return rect;
        }

        private Text Label(RectTransform parent, string name, int size, TextAnchor alignment, Color color, Vector2 position, Vector2 box)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = box;
            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = color;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static void Anchor(RectTransform rect, Vector2 anchor, Vector2 position)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
        }
    }
}
