using static SignalLost.Core.UI.ExhibitLanguage;
using SignalLost.Core.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    /// <summary>Illustrated instructions only; never writes to the phone or flight simulation.</summary>
    public sealed class ArkBurnFlightDemo : MonoBehaviour
    {
        private RectTransform handset, glass, station, force;
        private Text title, caption, response;

        public static ArkBurnFlightDemo Create(RectTransform canvas)
        {
            var panel = CoreHud.Plate(canvas, "FlightDemonstration", new Vector2(.81f, .19f), new Vector2(.975f, .54f));
            panel.GetComponent<Image>().color = new Color(.055f, .065f, .075f, .55f);
            var demo = panel.gameObject.AddComponent<ArkBurnFlightDemo>();
            demo.title = CoreHud.Label(panel, "Title", 23, CoreHud.Cyan, new Vector2(.04f, .86f), new Vector2(.96f, .98f));
            demo.handset = CoreHud.Plate(panel, "LandscapePhone", new Vector2(.5f, .66f), new Vector2(.5f, .66f));
            demo.handset.sizeDelta = new Vector2(154f, 80f);
            demo.handset.GetComponent<Image>().color = CoreHud.Cyan;
            demo.glass = CoreHud.Plate(demo.handset, "Glass", new Vector2(.03f, .08f), new Vector2(.97f, .92f));
            demo.glass.GetComponent<Image>().color = new Color(.07f, .2f, .23f);
            CoreHud.Plate(demo.glass, "HomeIndicator", new Vector2(.4f, .06f), new Vector2(.6f, .10f)).GetComponent<Image>().color = Color.white;
            var lane = CoreHud.Plate(panel, "FlightLane", new Vector2(.15f, .39f), new Vector2(.85f, .45f));
            lane.GetComponent<Image>().color = new Color(.1f, .25f, .27f);
            var zone = CoreHud.Plate(lane, "TargetZone", new Vector2(.40f, 0f), new Vector2(.60f, 1f));
            zone.GetComponent<Image>().color = new Color(.15f, .58f, .35f);
            demo.station = CoreHud.Plate(lane, "StationMarker", new Vector2(.5f, .5f), new Vector2(.5f, .5f));
            demo.station.sizeDelta = new Vector2(16f, 28f);
            demo.station.GetComponent<Image>().color = Color.white;
            var arrow = CoreHud.Label(panel, "TiltArrow", 34, CoreHud.Amber, new Vector2(.5f, .66f), new Vector2(.5f, .66f));
            arrow.text = "↓";
            demo.force = arrow.rectTransform;
            demo.force.sizeDelta = new Vector2(32f, 38f);
            demo.response = CoreHud.Label(panel, "Response", 22, CoreHud.Cyan, new Vector2(.03f, .28f), new Vector2(.97f, .38f));
            demo.caption = CoreHud.Label(panel, "Caption", 22, CoreHud.Cyan, new Vector2(.04f, .02f), new Vector2(.96f, .27f));
            panel.gameObject.SetActive(false);
            return demo;
        }

        public void SetElapsed(ArkBurnLevel.Stage stage, float elapsed)
        {
            bool slew = stage == ArkBurnLevel.Stage.Slew;
            bool trim = stage == ArkBurnLevel.Stage.ThrottleMaxQ;
            bool visible = (slew || trim) && elapsed >= 0f;
            gameObject.SetActive(visible);
            if (!visible) return;
            title.text = slew ? Local("操作演示 · 整站转向") : Local("操作演示 · 点火配平");
            var phase = Mathf.Repeat(elapsed, slew ? 12f : 8f);
            float roll, pitch, marker;
            if (slew)
            {
                int step = Mathf.FloorToInt(phase / 3f);
                float t = Mathf.Repeat(phase, 3f) / 3f;
                roll = step == 0 ? -22f : step == 2 ? 22f : 0f;
                pitch = step == 3 ? 32f + Mathf.Sin(t * Mathf.PI * 2f) * 27f : 28f;
                marker = step switch { 0 => Mathf.Lerp(-95f, -65f, t * t), 1 => Mathf.Lerp(-65f, -15f, t), 2 => Mathf.Lerp(-15f, 0f, 1f - (1f - t) * (1f - t)), _ => 0f };
                caption.text = step switch
                {
                    0 => Local("轻轻右倾 → 向右加速\n左右倾斜控制左右转向"),
                    1 => Local("回到中立仍会滑行\n空间站不会自动刹停"),
                    2 => Local("接近目标，提前左倾刹停\n稳定在窗口内完成锁定"),
                    _ => Local("前后倾斜 → 调整上下航向\n配合左右倾斜对准窗口"),
                };
                response.text = step switch { 0 => Local("右倾加速 →"), 1 => Local("中立 · 惯性滑行 →"), 2 => Local("← 反向施力 · 减速"), _ => Local("上下对准 · 保持稳定") };
            }
            else
            {
                bool driftRight = phase < 4f;
                float t = Mathf.Repeat(phase, 4f) / 4f;
                roll = (driftRight ? 24f : -24f) * Mathf.Sin(t * Mathf.PI);
                pitch = 64f; // foreshortened face: keep the handset pushed forward while rolling.
                marker = (driftRight ? 90f : -90f) * (1f - Mathf.SmoothStep(0f, 1f, t));
                caption.text = driftRight ? Local("保持手机向前压平、油门推满\n航向偏右 → 左倾掰回绿区") : Local("保持手机向前压平、油门推满\n航向偏左 → 右倾掰回绿区");
                response.text = driftRight ? Local("← 左倾纠偏") : Local("右倾纠偏 → · 80% 换边");
            }
            handset.localRotation = Quaternion.Euler(0f, 0f, roll);
            handset.localScale = new Vector3(1f, Mathf.Cos(pitch * Mathf.Deg2Rad), 1f);
            glass.anchoredPosition = Vector2.up * Mathf.Sin(pitch * Mathf.Deg2Rad) * 3f;
            station.anchoredPosition = new Vector2(marker, 0f);
            station.GetComponent<Image>().color = trim && Mathf.Abs(marker) > 28f ? CoreHud.Amber : Color.white;
            force.gameObject.SetActive(Mathf.Abs(roll) > 2f);
            force.anchoredPosition = new Vector2(roll > 0f ? -108f : 108f, -10f);
        }
    }
}
