using static SignalLost.Core.UI.ExhibitLanguage;
// 调试叠加层：连接地址、配对码、连接状态和最近 20 条收发消息。F1 开关。
// 二维码还没做，先显示地址和配对码，手机上手动输入。

using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SignalLost.Prototypes.PhoneTerminal
{
    public sealed class TerminalOverlay : MonoBehaviour
    {
        [SerializeField] private bool visible = true;
        [SerializeField] private Color textColor = new(0.11f, 0.17f, 0.16f);

        private static TerminalOverlay instance;
        private GUIStyle style;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this);
                return;
            }
            instance = this;
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f1Key.wasPressedThisFrame) visible = !visible;
        }

        private void OnGUI()
        {
            var terminal = Terminal.Instance;
            if (!visible || terminal == null) return;
            style ??= new GUIStyle(GUI.skin.label) { richText = true, wordWrap = false };
            style.fontSize = Mathf.RoundToInt(Mathf.Max(14f, Screen.height / 50f));
            style.normal.textColor = textColor;

            string text;
            if (terminal.ServerError != null)
            {
                text = $"<color=#c0392b><b>{terminal.ServerError}</b></color>";
            }
            else if (terminal.Device is { } hello)
            {
                text = string.Format(Local("<b>终端在线</b>  {0} · {1}{2}\n"), hello.Device?.Model, hello.Device?.Os, (terminal.PhoneInBackground ? Local("  <color=#c0392b>（手机在后台）</color>") : "")) +
                       string.Format(Local("motion {0}/s   配对码 {1}\n\n"), terminal.MotionRate, terminal.Code) +
                       string.Join("\n", terminal.History.Take(8));
            }
            else
            {
                var others = terminal.OtherAddresses.Count > 0
                    ? string.Format(Local("\n其他网卡：{0}"), string.Join("，", terminal.OtherAddresses.Select(c => c.Address)))
                    : "";
                text = Local("<b>等待手机连接</b>\n") +
                       $"IP      <b>{terminal.Host ?? Local("（没有局域网 IPv4）")}</b>\n" +
                       string.Format(Local("端口    <b>{0}</b>\n"), terminal.Port) +
                       string.Format(Local("配对码  <b>{0}</b>{1}\n"), terminal.Code, others) +
                       Local("手机和电脑连同一网络，在 App 里手动输入 IP 和配对码；\n") +
                       string.Format(Local("USB 连接时先 adb reverse tcp:{0} tcp:{1}，IP 填 127.0.0.1"), terminal.Port, terminal.Port) +
                       (terminal.Port == Protocol.DefaultPort ? "" : $":{terminal.Port}");
            }
            GUI.Label(new Rect(16, 12, Screen.width - 32, Screen.height - 24), text + Local("\n\n<size=12>F1 隐藏</size>"), style);
        }
    }
}
