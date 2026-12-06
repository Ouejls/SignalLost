using System.Globalization;
using SignalLost.Core.UI;
using SignalLost.Prototypes.Level1Maintenance;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level4Eva
{
    /// <summary>L1 geometry and reveal order, driven by EVA alignment and structure measurements.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class EvaInstrument : MaskableGraphic
    {
        public struct Reading
        {
            public bool Focused, Held, Visible, Calibration, Channels, Aligned;
            public float Fill, Left, Right;
            public string LeftLabel, RightLabel, Caption;
            public bool DecimalLeft, DecimalRight;
            public Color LeftColor, RightColor;
        }

        private Material arcs;
        private Text left, right, leftLabel, rightLabel, caption;
        private float inner, outer;
        private Reading reading;
        public float FocusReveal => Mathf.SmoothStep(0, 1, inner);
        public float ReadoutReveal => Mathf.SmoothStep(0, 1, outer);
        public Reading DisplayedReading => reading;
        public Reading RequestedReading { get; private set; }
        public Color InnerColor => reading.Held || reading.Aligned ? MaintenanceHud.Good : MaintenanceHud.Cyan;

        public void ResetPresentation()
        {
            inner = outer = 0;
            reading = default;
            RequestedReading = default;
            Layout();
            SetMaterialDirty();
        }
        protected override void OnEnable()
        {
            base.OnEnable();
            if (arcs == null)
            {
                arcs = new Material(Resources.Load<Shader>("L1Hud/MaintenanceArc"))
                    { name = "EVA Instrument (Runtime)", hideFlags = HideFlags.HideAndDontSave };
                material = arcs;
            }
            if (left == null)
            {
                left = Label("LeftValue", 128, new Vector2(340, 172), true);
                right = Label("RightValue", 128, new Vector2(340, 172), true);
                leftLabel = Label("LeftLabel", 36, new Vector2(520, 84));
                rightLabel = Label("RightLabel", 36, new Vector2(520, 84));
                caption = Label("ObjectCaption", 36, new Vector2(1440, 96));
                caption.rectTransform.anchoredPosition = new Vector2(0, -111);
            }
            Layout();
        }

        public void Present(Reading next, float deltaTime)
        {
            RequestedReading = next;
            var dt = Mathf.Max(0, deltaTime);
            if (next.Focused || next.Visible)
            {
                var innerTime = (1 - inner) * MaintenanceArcIndicator.FocusDuration;
                inner = Mathf.MoveTowards(inner, 1, dt / MaintenanceArcIndicator.FocusDuration);
                var outerDt = next.Calibration ? dt : Mathf.Max(0, dt - innerTime);
                outer = Mathf.MoveTowards(outer, next.Visible ? 1 : 0, outerDt / MaintenanceArcIndicator.RevealDuration);
            }
            else
            {
                var outerTime = outer * MaintenanceArcIndicator.RevealDuration;
                outer = Mathf.MoveTowards(outer, 0, dt / MaintenanceArcIndicator.RevealDuration);
                inner = Mathf.MoveTowards(inner, 0, Mathf.Max(0, dt - outerTime) / MaintenanceArcIndicator.FocusDuration);
            }
            // Retraction keeps the last actual measurement until its arc closes.
            if (next.Visible || outer == 0) reading = next;
            else { reading.Focused = next.Focused; reading.Held = next.Held; }
            Layout();
            SetMaterialDirty();
        }

        private void Layout()
        {
            if (left == null) return;
            var alpha = ReadoutReveal;
            var spread = Mathf.Lerp(150, 205, alpha);
            left.rectTransform.anchoredPosition = new Vector2(-spread, 0);
            right.rectTransform.anchoredPosition = new Vector2(spread, 0);
            leftLabel.rectTransform.anchoredPosition = new Vector2(-spread, 49);
            rightLabel.rectTransform.anchoredPosition = new Vector2(spread, 49);
            Set(left, Format(reading.Left, reading.DecimalLeft), reading.LeftColor, alpha);
            Set(right, Format(reading.Right, reading.DecimalRight), reading.RightColor, alpha);
            Set(leftLabel, reading.LeftLabel, MaintenanceHud.Cyan, alpha);
            Set(rightLabel, reading.RightLabel, MaintenanceHud.Cyan, alpha);
            Set(caption, reading.Caption, MaintenanceHud.Cyan, FocusReveal);
        }

        protected override void UpdateMaterial()
        {
            base.UpdateMaterial();
            if (arcs == null) return;
            var target = materialForRendering;
            target.SetColor("_GripColor", InnerColor);
            target.SetColor("_Cyan", MaintenanceHud.Cyan);
            target.SetColor("_Green", MaintenanceHud.Good);
            target.SetColor("_LeftColor", reading.LeftColor);
            target.SetColor("_RightColor", reading.RightColor);
            target.SetVector("_Geometry", new Vector4(66, 104, 7, 10));
            target.SetVector("_Reading", new Vector4(ReadoutReveal, reading.Channels ? 0 : 1, Mathf.Clamp01(reading.Fill), MaintenanceArcIndicator.CapRatio));
            target.SetVector("_Focus", new Vector4(FocusReveal, reading.Calibration ? 1 : 0, Mathf.Clamp01(reading.Fill), 0));
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            foreach (var p in new[] { new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMax),
                         new Vector2(r.xMax, r.yMax), new Vector2(r.xMax, r.yMin) }) vh.AddVert(p, color, p);
            vh.AddTriangle(0, 1, 2); vh.AddTriangle(0, 2, 3);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            inner = outer = 0;
            reading = default;
            RequestedReading = default;
            Layout();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (arcs == null) return;
            if (Application.isPlaying) Destroy(arcs); else DestroyImmediate(arcs);
        }

        private Text Label(string name, int size, Vector2 bounds, bool number = false)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)).GetComponent<Text>();
            var rect = text.rectTransform;
            rect.SetParent(transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = bounds;
            // Rasterize digits at their final screen size, matching L1's font atlas.
            rect.localScale = Vector3.one * .5f;
            text.font = number ? MaintenanceArcIndicator.ReadoutFont : CoreHud.Typeface;
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = false;
            text.raycastTarget = false;
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(.01f, .025f, .03f, .95f);
            shadow.effectDistance = new Vector2(2, -2);
            return text;
        }

        private static string Format(float value, bool fractional) => Mathf.Clamp(value, 0, 999)
            .ToString(fractional ? "00.0" : "000", CultureInfo.InvariantCulture);
        private static void Set(Text text, string value, Color tint, float alpha)
        {
            text.text = value ?? "";
            text.color = new Color(tint.r, tint.g, tint.b, alpha);
            text.enabled = alpha > 0;
        }
    }
}
