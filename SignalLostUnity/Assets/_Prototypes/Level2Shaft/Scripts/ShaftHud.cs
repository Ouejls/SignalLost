// 关卡 2 的主画面 HUD（白模）：步骤与目标、分级提示、状态读数、短消息，左下角的全息雷达（docs/关卡设计.md 2.5）。
// 界面在 Awake 里用代码搭（uGUI，Screen Space Overlay，按 1920×1080 缩放），场景里只需要挂这个组件。
// 中文用系统字体（微软雅黑等）动态生成，不依赖字体资源。

using System.Collections.Generic;
using UnityEngine;
using SignalLost.Core.UI;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level2Shaft
{
    public sealed class ShaftHud : MonoBehaviour
    {
        public static readonly Color Info = new(0.45f, 0.92f, 1f);
        public static readonly Color Good = new(0.4f, 1f, 0.55f);
        public static readonly Color Warn = new(1f, 0.75f, 0.3f);
        public static readonly Color Bad = new(1f, 0.42f, 0.36f);

        [SerializeField] private CablePendulum pendulum;
        [Tooltip("机器人镜头，雷达上标出它的位置")]
        [SerializeField] private Transform viewer;
        [Tooltip("雷达直径（参考分辨率 1920×1080 下的像素）")]
        [SerializeField] private float radarSize = 440f;

        private CoreHud core;
        private Font font;
        private string hint, toast;
        private Color toastColor;
        private float toastUntil;
        private Text center;
        private ShaftTiltDemo tutorial;
        private Text status;
        private Text help;
        private Text radarCaption;
        private RadarGraphic radar;
        private readonly Dictionary<ShaftSocket, Text> socketLabels = new();
        private void Awake()
        {
            font = CoreHud.Typeface;
            var camera = viewer != null ? viewer.GetComponent<Camera>() : Camera.main;
            var root = (RectTransform)CoreHud.CreateCanvas(transform, "ShaftHUD", camera, 10, false).transform;
            core = CoreHud.Build(root);
            center = CoreHud.Label(root, "Center", 36, Color.white, new Vector2(.25f,.43f), new Vector2(.75f,.60f));
            center.gameObject.AddComponent<Outline>().effectColor = Color.black;
            tutorial = ShaftTiltDemo.Create(root);
            status = Label(root, "Status", 20, TextAnchor.UpperRight, new Color(0.75f, 0.9f, 0.95f), Vector2.zero, new Vector2(620f, 80f));
            Anchor(status.rectTransform, new Vector2(1f, 1f), new Vector2(-24f, -24f));
            help = Label(root, "Help", 18, TextAnchor.LowerRight, new Color(0.6f, 0.75f, 0.8f, 0.8f), Vector2.zero, new Vector2(900f, 40f));
            Anchor(help.rectTransform, new Vector2(1f, 0f), new Vector2(-24f, 20f));
            help.text = "Tab 切换倾斜输入 · 方向键倾斜 · C 校准 · Shift+K 跳步 · F8 跳关 · F10 返回待机";

            core.StaffOnly(status.gameObject);
            core.StaffOnly(help.gameObject);

            var radarObject = new GameObject("Radar", typeof(RectTransform), typeof(CanvasRenderer), typeof(RadarGraphic));
            var radarRect = radarObject.GetComponent<RectTransform>();
            radarRect.SetParent(root, false);
            radarRect.sizeDelta = Vector2.one * (radarSize * 1.13f);
            radarRect.anchorMin = radarRect.anchorMax = new Vector2(.21f, .45f);
            radarRect.pivot = Vector2.zero;
            radarRect.anchoredPosition = -radarRect.sizeDelta * .5f;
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
            core.Stage.text = "02  /  竖井接线     " + titleText;
            core.Objective.text = objectiveText;
            toast = null;
        }

        public void SetHint(string text) => hint = text;
        public void SetCenter(string text) => center.text = text ?? "";
        public void SetTutorial(float elapsed) => tutorial.SetElapsed(elapsed);

        public void SetStatus(string text) => status.text = text;

        public void ShowOrbitHint(bool on)
        {
            if (radar != null) radar.OrbitHint = on;
        }

        public void Toast(string text, Color color)
        {
            toast = text;
            toastColor = color;
            toastUntil = Time.unscaledTime + 2.6f;
        }

        private void LateUpdate()
        {
            var blocked = !string.IsNullOrEmpty(center.text);
            core.SetFeedback(blocked ? null : hint, !blocked && Time.unscaledTime < toastUntil ? toast : null, toastColor);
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
