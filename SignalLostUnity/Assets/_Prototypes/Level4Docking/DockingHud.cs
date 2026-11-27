using SignalLost.Prototypes.Level4Eva;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level4Docking
{
    public sealed class DockingHud : MonoBehaviour
    {
        private Font font;
        private RectTransform canvas, feed, toleranceFill;
        private Text title, objective, telemetry, controls, sync, phaseStatus, rateStatus;
        private Image indicator, flash, horizontalSight, verticalSight;
        private RectTransform trackingGuide;
        private RenderTexture image;
        private Camera port;

        public void Initialize(Camera camera)
        {
            port = camera;
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Noto Sans CJK SC", "Arial" }, 28);
            canvas = (RectTransform)new GameObject("Docking HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler)).transform;
            canvas.SetParent(transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1440, 900);
            scaler.matchWidthOrHeight = .6f;
            var top = Band("任务", 1f, 130);
            title = Label(top, 25, -8, 760, 44, 31, EvaPalette.White);
            objective = Label(top, 26, -53, 1060, 74, 21, EvaPalette.Info);
            var bottom = Band("遥测", 0f, 118);
            telemetry = Label(bottom, 26, -5, 980, 66, 22, EvaPalette.White);
            controls = Label(bottom, 26, -76, 1250, 35, 19, EvaPalette.Muted);

            feed = Box(canvas, "对接相机", Vector2.one, new Vector2(-22, -150), new Vector2(210, 300), EvaPalette.Panel);
            Label(feed, 12, -3, 188, 29, 17, EvaPalette.Info).text = "对接摄像头　/　04";
            var view = new GameObject("Video", typeof(RectTransform), typeof(RawImage));
            var rect = (RectTransform)view.transform;
            Place(rect, feed, Vector2.up, new Vector2(10,-34), new Vector2(190,165));
            image = new RenderTexture(380, 330, 16);
            port.targetTexture = image;
            port.enabled = true;
            view.GetComponent<RawImage>().texture = image;
            horizontalSight = Box(rect, "横准星", Vector2.one * .5f, Vector2.zero, new Vector2(26,2), EvaPalette.Info).GetComponent<Image>();
            verticalSight = Box(rect, "纵准星", Vector2.one * .5f, Vector2.zero, new Vector2(2,26), EvaPalette.Info).GetComponent<Image>();
            trackingGuide = Box(rect, "追踪方向", Vector2.one * .5f, Vector2.zero, new Vector2(14,3), EvaPalette.Warn);
            trackingGuide.pivot = new Vector2(0, .5f);
            trackingGuide.gameObject.SetActive(false);
            indicator = Box(feed, "同步灯", Vector2.up, new Vector2(12,-215), new Vector2(14,14), EvaPalette.Warn).GetComponent<Image>();
            sync = Label(feed, 36, -203, 174, 37, 17, EvaPalette.White);
            var scale = Box(feed, "接触角度容差", Vector2.up, new Vector2(10,-235), new Vector2(190,4), EvaPalette.Muted);
            toleranceFill = Box(scale, "容差带", Vector2.one * .5f, Vector2.zero, new Vector2(190,4), EvaPalette.Info);
            phaseStatus = Label(feed, 12, -242, 186, 25, 16, EvaPalette.White);
            rateStatus = Label(feed, 12, -267, 186, 25, 16, EvaPalette.White);
            flash = Box(canvas, "接触闪光", Vector2.zero, Vector2.zero, Vector2.zero, Color.clear).GetComponent<Image>();
            flash.rectTransform.anchorMax = Vector2.one;
        }
        public void SetPortVisible(bool value) => feed.gameObject.SetActive(value);
        public void Display(string phase, string prompt, string data, string help, float impact, bool lit, DockingFlight flight, bool outside, bool guide)
        {
            title.text = "04    最后一艘补给舱   /   " + phase;
            objective.text = prompt;
            telemetry.text = data;
            controls.text = help + "　　 Tab 切换输入　 F1 连接　 R 重来";
            if (outside)
            {
                indicator.color = lit ? EvaPalette.Good : EvaPalette.Muted;
                toleranceFill.sizeDelta = new Vector2(190f * flight.AngleLimit / 15f, 4f);
                sync.text = flight.Fault ? "对接轴追踪" : $"同步  {flight.Hold:F1} / 2 s";
                bool aligned = Mathf.Abs(flight.AngleError) <= flight.AngleLimit;
                phaseStatus.color = aligned ? EvaPalette.Good : EvaPalette.Warn;
                phaseStatus.text = aligned ? "标记　已对齐" : flight.AngleError > 0 ? "标记　青色落后" : "标记　青色超前";
                float speedError = flight.ShipSpeed - flight.RingSpeed;
                bool speedMatched = Mathf.Abs(speedError) <= flight.RateLimit;
                rateStatus.color = speedMatched ? EvaPalette.Good : EvaPalette.Warn;
                rateStatus.text = speedMatched ? "转速　已匹配" : speedError > 0 ? "转速　右转加速" : "转速　左转减速";
                Vector2 offset = flight.ShipAxis - flight.RingAxis;
                bool onAxis = offset.magnitude <= flight.axisTolerance;
                horizontalSight.color = verticalSight.color = flight.Fault && onAxis ? EvaPalette.Good : EvaPalette.Info;
                trackingGuide.gameObject.SetActive(guide && !onAxis);
                if (guide && !onAxis)
                {
                    trackingGuide.anchoredPosition = offset.normalized * 14f;
                    trackingGuide.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg);
                }
            }
            flash.color = new Color(1f,.48f,.18f,impact * .55f);
        }
        private RectTransform Band(string name, float anchor, float height)
        {
            var rect = Box(canvas, name, new Vector2(0,anchor), Vector2.zero, new Vector2(0,height), EvaPalette.Panel);
            rect.anchorMax = new Vector2(1,anchor);
            return rect;
        }
        private Text Label(RectTransform parent, float x, float y, float w, float h, int size, Color color)
        {
            var t = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            Place(t.rectTransform, parent, Vector2.up, new Vector2(x,y), new Vector2(w,h));
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAnchor.MiddleLeft;
            t.raycastTarget = false;
            return t;
        }
        private static RectTransform Box(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
        {
            var i = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            Place(i.rectTransform, parent, anchor, pos, size);
            i.color = color;
            i.raycastTarget = false;
            return i.rectTransform;
        }
        private static void Place(RectTransform rect, RectTransform parent, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.sizeDelta = size;
            rect.anchoredPosition = pos;
        }
        private void OnDestroy()
        {
            if (port != null) port.targetTexture = null;
            if (image != null) { image.Release(); Destroy(image); }
            if (font != null) Destroy(font);
        }
    }
}
