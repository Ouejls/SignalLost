using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level1Maintenance
{
    /// <summary>Resolution-independent grip arcs and a shared bolt/voltage instrument.</summary>
    public sealed class MaintenanceArcIndicator : MaskableGraphic
    {
        public enum ReadoutMode { None, Bolt, Voltage, Calibration, Alignment }

        public const float InstrumentScale = 2f;
        public const float GripRadius = 66f;
        public const float OuterRadius = 104f;
        public const float GripWidth = 7f;
        public const float OuterWidth = 10f;
        public const float CapRatio = 0.76604444f; // sin(50 degrees); horizontal cap across the full stroke.
        public const float RevealDuration = 0.24f;
        public const float FocusDuration = 0.20f;
        private static Font readoutFont;
        public static Font ReadoutFont => readoutFont != null ? readoutFont : readoutFont = Resources.Load<Font>("L1Hud/B612Mono-Regular");
        private Material arcMaterial;
        private Text leftNumber, rightNumber;
        private float reveal, focusReveal, leftValue, rightValue;
        private bool held;
        private ReadoutMode drawnMode;

        public ReadoutMode Mode { get; private set; }
        public float ReadoutAlpha => Mathf.SmoothStep(0, 1, reveal);
        public float FocusReveal => Mathf.SmoothStep(0, 1, focusReveal);
        public Color GripColor => held ? MaintenanceHud.Good : MaintenanceHud.Cyan;
        public float BoltFill => rightValue > 0 ? Mathf.Clamp01(leftValue / rightValue) : 0;
        public Color LeftVoltageColor => leftValue > 0 ? MaintenanceHud.Good : MaintenanceHud.Bad;
        public Color RightVoltageColor => rightValue > 0 ? MaintenanceHud.Good : MaintenanceHud.Bad;
        public float CalibrationFill => Mathf.Clamp01(leftValue / 100f);
        public bool Aligned => leftValue <= rightValue + 0.001f;
        public float AlignmentFill => Aligned ? 1 : 1 - Mathf.InverseLerp(rightValue, 180, leftValue);

        protected override void OnEnable()
        {
            base.OnEnable();
            if (arcMaterial == null)
            {
                arcMaterial = new Material(Resources.Load<Shader>("L1Hud/MaintenanceArc"))
                    { name = "L1 Arc Instrument (Runtime)", hideFlags = HideFlags.HideAndDontSave };
                material = arcMaterial;
            }
            if (leftNumber == null) leftNumber = Number("LeftValue");
            if (rightNumber == null) rightNumber = Number("RightValue");
            UpdateNumbers();
        }

        public void Present(bool focused, bool grabbing, ReadoutMode mode, float left, float right, float deltaTime)
        {
            var dt = Mathf.Max(0, deltaTime);
            var previousFocus = focusReveal;
            var previousReveal = reveal;
            var wantsReadout = mode != ReadoutMode.None;
            if (focused || wantsReadout)
            {
                var innerTime = (1 - focusReveal) * FocusDuration;
                focusReveal = Mathf.MoveTowards(focusReveal, 1, dt / FocusDuration);
                // Calibration brings both rings in together. In normal use the
                // outer readout expands only once its inner grip arc is open.
                var outerDt = mode == ReadoutMode.Calibration || !wantsReadout ? dt : Mathf.Max(0, dt - innerTime);
                reveal = Mathf.MoveTowards(reveal, wantsReadout ? 1 : 0, outerDt / RevealDuration);
            }
            else
            {
                var outerTime = reveal * RevealDuration;
                reveal = Mathf.MoveTowards(reveal, 0, dt / RevealDuration);
                // Consume the remainder, so even a long frame preserves the
                // order: retract the outer ring, then fold the inner to y = 0.
                focusReveal = Mathf.MoveTowards(focusReveal, 0, Mathf.Max(0, dt - outerTime) / FocusDuration);
            }
            var changed = held != grabbing || Mode != mode || previousReveal != reveal || previousFocus != focusReveal;
            held = grabbing;
            Mode = mode;
            // Retain the last readings during the retract animation.
            if (mode != ReadoutMode.None)
            {
                changed |= drawnMode != mode || leftValue != left || rightValue != right;
                drawnMode = mode;
                leftValue = left;
                rightValue = right;
            }
            else if (reveal == 0 && drawnMode != ReadoutMode.None)
            {
                drawnMode = ReadoutMode.None;
                changed = true;
            }
            if (!changed) return;
            UpdateNumbers();
            SetMaterialDirty();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            reveal = focusReveal = 0;
            Mode = drawnMode = ReadoutMode.None;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (arcMaterial == null) return;
            if (Application.isPlaying) Destroy(arcMaterial);
            else DestroyImmediate(arcMaterial);
        }

        protected override void UpdateMaterial()
        {
            base.UpdateMaterial();
            if (arcMaterial == null) return;
            // Update the actual rendering material, including a stencil variant
            // if this instrument is later placed beneath a UI mask.
            var target = materialForRendering;
            target.SetColor("_GripColor", GripColor);
            target.SetColor("_Cyan", MaintenanceHud.Cyan);
            target.SetColor("_Green", MaintenanceHud.Good);
            target.SetColor("_LeftColor", LeftVoltageColor);
            target.SetColor("_RightColor", RightVoltageColor);
            target.SetVector("_Geometry", new Vector4(GripRadius, OuterRadius, GripWidth, OuterWidth));
            var calibration = drawnMode == ReadoutMode.Calibration;
            target.SetVector("_Reading", new Vector4(ReadoutAlpha, drawnMode is ReadoutMode.Bolt or ReadoutMode.Calibration or ReadoutMode.Alignment ? 1 : 0,
                calibration ? CalibrationFill : drawnMode == ReadoutMode.Alignment ? AlignmentFill : BoltFill, CapRatio));
            target.SetVector("_Focus", new Vector4(FocusReveal, calibration ? 1 : 0, CalibrationFill, 0));
        }

        protected override void OnPopulateMesh(VertexHelper helper)
        {
            helper.Clear();
            var rect = rectTransform.rect;
            AddCorner(helper, new Vector2(rect.xMin, rect.yMin));
            AddCorner(helper, new Vector2(rect.xMin, rect.yMax));
            AddCorner(helper, new Vector2(rect.xMax, rect.yMax));
            AddCorner(helper, new Vector2(rect.xMax, rect.yMin));
            helper.AddTriangle(0, 1, 2); helper.AddTriangle(0, 2, 3);
        }

        private void AddCorner(VertexHelper helper, Vector2 point) => helper.AddVert(point, color, point);

        private Text Number(string name)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)).GetComponent<Text>();
            var rect = text.rectTransform;
            rect.SetParent(rectTransform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(328, 172);
            rect.localScale = Vector3.one * 0.5f;
            text.font = ReadoutFont;
            // Cap height matches the old 44-unit digits; parent scaling doubles
            // the whole instrument, including the text and its font atlas.
            text.fontSize = 128;
            text.alignment = TextAnchor.MiddleCenter;
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private void UpdateNumbers()
        {
            if (leftNumber == null || rightNumber == null) return;
            var alpha = ReadoutAlpha;
            leftNumber.gameObject.SetActive(alpha > 0);
            rightNumber.gameObject.SetActive(alpha > 0);
            var spread = Mathf.Lerp(150, 205, alpha);
            leftNumber.rectTransform.anchoredPosition = new Vector2(-spread, 0);
            rightNumber.rectTransform.anchoredPosition = new Vector2(spread, 0);
            leftNumber.text = Format(leftValue);
            rightNumber.text = Format(rightValue);
            var calibrationColor = CalibrationFill >= 1 ? MaintenanceHud.Good : MaintenanceHud.Cyan;
            leftNumber.color = Fade(drawnMode == ReadoutMode.Calibration ? calibrationColor : drawnMode == ReadoutMode.Voltage ? LeftVoltageColor :
                (drawnMode == ReadoutMode.Alignment ? Aligned : BoltFill >= 1) ? MaintenanceHud.Good : MaintenanceHud.Cyan, alpha);
            rightNumber.color = Fade(drawnMode == ReadoutMode.Calibration ? calibrationColor : drawnMode == ReadoutMode.Voltage ? RightVoltageColor : MaintenanceHud.Good, alpha);
        }

        private static string Format(float value) => Mathf.Clamp(Mathf.RoundToInt(value), 0, 999).ToString("000", CultureInfo.InvariantCulture);
        private static Color Fade(Color tint, float alpha) => new(tint.r, tint.g, tint.b, tint.a * alpha);
    }
}
