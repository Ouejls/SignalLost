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
                text = $"<b>终端在线</b>  {hello.Device?.Model} · {hello.Device?.Os}{(terminal.PhoneInBackground ? "  <color=#c0392b>（手机在后台）</color>" : "")}\n" +
                       $"motion {terminal.MotionRate}/s   配对码 {terminal.Code}\n\n" +
                       string.Join("\n", terminal.History.Take(8));
            }
            else
            {
                var others = terminal.OtherAddresses.Count > 0
                    ? $"\n其他网卡：{string.Join("，", terminal.OtherAddresses.Select(c => c.Address))}"
                    : "";
                text = "<b>等待手机连接</b>\n" +
                       $"IP      <b>{terminal.Host ?? "（没有局域网 IPv4）"}</b>\n" +
                       $"端口    <b>{terminal.Port}</b>\n" +
                       $"配对码  <b>{terminal.Code}</b>{others}\n" +
                       "手机和电脑连同一网络，在 App 里手动输入 IP 和配对码；\n" +
                       $"USB 连接时先 adb reverse tcp:{terminal.Port} tcp:{terminal.Port}，IP 填 127.0.0.1" +
                       (terminal.Port == Protocol.DefaultPort ? "" : $":{terminal.Port}");
            }
            GUI.Label(new Rect(16, 12, Screen.width - 32, Screen.height - 24), text + "\n\n<size=12>F1 隐藏</size>", style);
        }
    }
}
