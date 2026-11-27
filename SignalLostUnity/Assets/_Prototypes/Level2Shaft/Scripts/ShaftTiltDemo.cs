using SignalLost.Core.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level2Shaft
{
    /// <summary>A handset turns about a fixed centre, first in pitch, then side to side.</summary>
    public sealed class ShaftTiltDemo : MonoBehaviour
    {
        public const float Duration = 3f;
        private RectTransform handset, screen;
        private Text caption;

        public static ShaftTiltDemo Create(RectTransform canvas)
        {
            var panel = CoreHud.Plate(canvas, "TiltIntroduction", new Vector2(.37f,.38f), new Vector2(.63f,.64f));
            var demo = panel.gameObject.AddComponent<ShaftTiltDemo>();
            demo.handset = CoreHud.Plate(panel, "Handset", new Vector2(.5f,.62f), new Vector2(.5f,.62f));
            demo.handset.sizeDelta = new Vector2(198f, 100f);
            demo.handset.GetComponent<Image>().color = CoreHud.Cyan;
            demo.screen = CoreHud.Plate(demo.handset, "Glass", new Vector2(.025f,.07f), new Vector2(.975f,.93f));
            demo.screen.GetComponent<Image>().color = new Color(.07f,.20f,.23f);
            var bar = CoreHud.Plate(demo.screen, "HomeIndicator", new Vector2(.40f,.07f), new Vector2(.60f,.105f));
            bar.GetComponent<Image>().color = Color.white;
            demo.caption = CoreHud.Label(panel, "TiltDirection", 30, Color.white, Vector2.zero, new Vector2(1f,.30f));
            demo.SetElapsed(-1f);
            return demo;
        }

        public void SetElapsed(float value)
        {
            bool visible = value >= 0f && value < Duration;
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
            if (!visible) return;
            bool pitch = value < Duration * .5f;
            float angle = Mathf.Sin(value * (4f * Mathf.PI / Duration));
            // Project a tilted handset at a fixed centre. The edge toward the player gets thicker.
            float pitchAngle = 27f + (pitch ? 34f * angle : 0f);
            handset.localScale = new Vector3(1f, Mathf.Cos(pitchAngle * Mathf.Deg2Rad), 1f);
            handset.localRotation = Quaternion.Euler(0, 0, pitch ? 0f : 30f * angle);
            screen.anchoredPosition = Vector2.up * (Mathf.Sin(pitchAngle * Mathf.Deg2Rad) * 4f);
            caption.text = pitch ? "前后倾斜手机" : "左右倾斜手机";
        }
    }
}
