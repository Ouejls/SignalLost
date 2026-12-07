using static SignalLost.Core.UI.ExhibitLanguage;
using SignalLost.Core.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level4Eva
{
    /// <summary>Three fixed-pivot demonstrations: pitch, side tilt and screen-normal rotation.</summary>
    public sealed class EvaFlightIntroduction : MonoBehaviour
    {
        public const float Duration = 7.2f;
        private EvaPhoneGraphic phone;
        private Text caption, note;
        public int Phase { get; private set; }
        public Vector2 DemonstratedTilt => phone.tilt;
        public float DemonstratedSpin => phone.spin;

        public static EvaFlightIntroduction Create(RectTransform root)
        {
            var panel = CoreHud.Plate(root, "FlightIntroduction", new Vector2(.30f, .28f), new Vector2(.70f, .69f));
            panel.GetComponent<Image>().color = new Color(.025f, .05f, .065f, .9f);
            var demo = panel.gameObject.AddComponent<EvaFlightIntroduction>();
            var phoneRect = CoreHud.Region(panel, "Phone3D", new Vector2(.14f, .32f), new Vector2(.86f, .95f));
            phoneRect.gameObject.AddComponent<CanvasRenderer>();
            demo.phone = phoneRect.gameObject.AddComponent<EvaPhoneGraphic>();
            demo.phone.color = new Color(.88f, .95f, .97f);
            demo.phone.raycastTarget = false;
            demo.caption = CoreHud.Label(panel, "Action", 36, CoreHud.Cyan, new Vector2(.03f, .16f), new Vector2(.97f, .32f));
            demo.note = CoreHud.Label(panel, "Note", 23, Color.white, new Vector2(.03f, .025f), new Vector2(.97f, .16f));
            demo.SetElapsed(-1);
            return demo;
        }

        public void SetElapsed(float elapsed)
        {
            var visible = elapsed >= 0 && elapsed < Duration;
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
            if (!visible) return;
            const float section = Duration / 3;
            Phase = Mathf.Min(2, Mathf.FloorToInt(elapsed / section));
            // Neutral -> one direction -> neutral -> opposite direction -> neutral.
            // The centre never moves: the phone tilts rather than being shaken.
            var t = elapsed / section - Phase;
            var angle = 28 * Mathf.Sin(t * Mathf.PI * 2);
            phone.tilt = Phase == 0 ? new Vector2(0, angle) : Phase == 1 ? new Vector2(angle, 0) : Vector2.zero;
            phone.spin = Phase == 2 ? angle : 0;
            caption.text = Phase == 0 ? angle >= 0 ? Local("① 前倾手机 · 向上平移") : Local("① 后倾手机 · 向下平移")
                : Phase == 1 ? angle >= 0 ? Local("② 右倾手机 · 向右平移") : Local("② 左倾手机 · 向左平移")
                : angle >= 0 ? Local("③ 顺时针转动 · 向右翻滚") : Local("③ 逆时针转动 · 向左翻滚");
            note.text = Phase == 0 ? angle >= 0 ? Local("远离身体的一侧向下倾 · 回到中立姿态悬停") : Local("靠近身体的一侧向下倾 · 回到中立姿态悬停")
                : Phase == 2 ? Local("像转方向盘一样转动 · 摆正面板") : Local("绕手机中心倾斜 · 回到中立姿态即可悬停");
            phone.SetVerticesDirty();
        }
    }
}
