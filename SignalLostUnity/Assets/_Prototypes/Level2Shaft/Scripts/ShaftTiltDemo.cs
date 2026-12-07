using static SignalLost.Core.UI.ExhibitLanguage;
using SignalLost.Core.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level2Shaft
{
    /// <summary>
    /// 3D perspective handset tilt demonstration: centered on screen for the 3s Discover intro,
    /// and tucked into the lower-right corner during 30s Swing/Circle stuck hints.
    /// </summary>
    public sealed class ShaftTiltDemo : MonoBehaviour
    {
        public enum DemoMode
        {
            Hidden,
            Discover,
            Swing,
            Circle,
        }

        public const float Duration = 3f;

        private RectTransform panelRect;
        private Image panelImage;
        private ShaftPhone3DGraphic phone3D;
        private Text title, caption;
        private DemoMode activeMode = DemoMode.Hidden;

        public static ShaftTiltDemo Create(RectTransform canvas)
        {
            var panel = CoreHud.Plate(canvas, "TiltDemonstration", new Vector2(0.35f, 0.36f), new Vector2(0.65f, 0.72f));
            var panelImg = panel.GetComponent<Image>();
            panelImg.color = new Color(0.055f, 0.065f, 0.075f, 0.74f);

            var accent = CoreHud.Plate(panel, "TopAccent", new Vector2(0f, 1f), new Vector2(1f, 1f));
            accent.offsetMin = new Vector2(0f, -2f);
            accent.offsetMax = Vector2.zero;
            accent.GetComponent<Image>().color = CoreHud.Cyan;

            var demo = panel.gameObject.AddComponent<ShaftTiltDemo>();
            demo.panelRect = panel;
            demo.panelImage = panelImg;

            demo.title = CoreHud.Label(panel, "Title", 24, CoreHud.Cyan, new Vector2(0.05f, 0.85f), new Vector2(0.95f, 0.97f));
            demo.title.fontStyle = FontStyle.Bold;

            var phoneRect = CoreHud.Region(panel, "Phone3D", new Vector2(0.04f, 0.22f), new Vector2(0.96f, 0.85f));
            phoneRect.gameObject.AddComponent<CanvasRenderer>();
            demo.phone3D = phoneRect.gameObject.AddComponent<ShaftPhone3DGraphic>();
            demo.phone3D.raycastTarget = false;

            demo.caption = CoreHud.Label(panel, "Caption", 24, CoreHud.Cyan, new Vector2(0.05f, 0.03f), new Vector2(0.95f, 0.23f));
            demo.caption.fontStyle = FontStyle.Bold;

            panel.gameObject.SetActive(false);
            return demo;
        }

        public void SetElapsed(float value) =>
            SetDemo(value >= 0f && value < Duration ? DemoMode.Discover : DemoMode.Hidden, value, 1.8f);

        public void SetDemo(DemoMode mode, float elapsed, float period = 1.8f)
        {
            var visible = mode != DemoMode.Hidden && elapsed >= 0f && (mode != DemoMode.Discover || elapsed < Duration);
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
            if (!visible)
            {
                activeMode = DemoMode.Hidden;
                return;
            }

            if (activeMode != mode)
            {
                activeMode = mode;
                ApplyPlacement(mode);
            }

            switch (mode)
            {
                case DemoMode.Discover:
                {
                    var pitchPhase = elapsed < Duration * 0.5f;
                    var wave = Mathf.Sin(elapsed * (4f * Mathf.PI / Duration));
                    phone3D.VisualMode = pitchPhase ? ShaftPhone3DGraphic.MotionKind.Pitch : ShaftPhone3DGraphic.MotionKind.Roll;
                    phone3D.PitchDeg = pitchPhase ? 24f * wave : 0f;
                    phone3D.RollDeg = pitchPhase ? 0f : 24f * wave;
                    phone3D.WaveSign = wave >= 0f ? 1f : -1f;
                    title.text = Local("操作演示 · 空间倾斜手机");
                    caption.text = pitchPhase ? Local("前后倾斜手机 · 改变前后重力方向") : Local("左右倾斜手机 · 改变左右重力方向");
                    break;
                }
                case DemoMode.Swing:
                {
                    var cycle = Mathf.Max(0.6f, period);
                    var wave = Mathf.Sin(elapsed * (2f * Mathf.PI / cycle));
                    phone3D.VisualMode = ShaftPhone3DGraphic.MotionKind.Pitch;
                    phone3D.PitchDeg = 24f * wave;
                    phone3D.RollDeg = 0f;
                    phone3D.WaveSign = wave >= 0f ? 1f : -1f;
                    title.text = Local("节拍演示 · 直线泵摆");
                    caption.text = Local("随节拍前后倾斜\n像荡秋千一样蓄大摆幅");
                    break;
                }
                case DemoMode.Circle:
                {
                    var theta = elapsed * 2.4f;
                    phone3D.VisualMode = ShaftPhone3DGraphic.MotionKind.Circle;
                    phone3D.CircleAngleRad = theta;
                    phone3D.PitchDeg = 22f * Mathf.Sin(theta);
                    phone3D.RollDeg = 22f * Mathf.Cos(theta);
                    phone3D.WaveSign = 1f;
                    title.text = Local("操作演示 · 圆周画圈");
                    caption.text = Local("倾斜方向连续画圈\n绕开管道扫入插座 2");
                    break;
                }
            }

            phone3D.SetVerticesDirty();
        }

        private void ApplyPlacement(DemoMode mode)
        {
            if (mode == DemoMode.Discover)
            {
                panelRect.anchorMin = new Vector2(0.35f, 0.36f);
                panelRect.anchorMax = new Vector2(0.65f, 0.72f);
                panelImage.color = new Color(0.055f, 0.065f, 0.075f, 0.74f);
            }
            else
            {
                panelRect.anchorMin = new Vector2(0.76f, 0.06f);
                panelRect.anchorMax = new Vector2(0.97f, 0.39f);
                panelImage.color = new Color(0.055f, 0.065f, 0.075f, 0.68f);
            }
            panelRect.offsetMin = panelRect.offsetMax = Vector2.zero;
        }
    }
}
