using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SignalLost.Prototypes.ProtoB
{
    public sealed class ArkLobby : MonoBehaviour
    {
        private Font font;
        private GUIStyle heading, body, button;
        private Texture2D qr;
        private bool starting;

        private void OnEnable()
        {
            Terminal.Connected += SendScreen;
            Terminal.InputReceived += OnButton;
        }
        private void Start()
        {
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Arial" }, 24);
            var terminal = Terminal.Instance;
            if (terminal != null && !string.IsNullOrEmpty(terminal.Host)) qr = PairingQr.Create(terminal.ConnectUrl);
            if (Terminal.IsOnline) SendScreen();
        }
        private void OnDisable()
        {
            Terminal.Connected -= SendScreen;
            Terminal.InputReceived -= OnButton;
        }
        private void OnDestroy() { if (qr != null) Destroy(qr); if (font != null) Destroy(font); }
        private static void SendScreen() => Terminal.Screen(new ScreenData
        {
            Id = "ark-standby", Theme = Theme.Normal, Touch = false,
            Widgets = { Widget.Text("status", "SIGNAL LOST", "终端已接入 · 准备就绪", 4), Widget.Button("begin", "开始试玩", 4) }
        });
        private void OnButton(InputData input) { if (input.Widget == "begin" && input.IsPress) Begin(); }
        private void Update() { if (Keyboard.current?.enterKey.wasPressedThisFrame == true) Begin(); }
        public void Begin()
        {
            if (starting) return;
            starting = true;
            new GameObject("Exhibition run").AddComponent<PlaytestRun>().BeginExhibition();
        }
        private void OnGUI()
        {
            var terminal = Terminal.Instance;
            if (terminal == null) return;
            float size = Mathf.Min(Screen.width / 1100f, Screen.height / 650f);
            var previous = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1100*size)*.5f,(Screen.height - 650*size)*.5f),Quaternion.identity,Vector3.one*size);
            heading ??= new GUIStyle(GUI.skin.label) { font=font, fontSize=58, alignment=TextAnchor.MiddleLeft };
            body ??= new GUIStyle(GUI.skin.label) { font=font, fontSize=22, alignment=TextAnchor.MiddleLeft };
            button ??= new GUIStyle(GUI.skin.button) { font=font, fontSize=23 };
            var old=GUI.color;
            GUI.color=new Color(.3f,.92f,.9f); GUI.DrawTexture(new Rect(95,179,70,4),Texture2D.whiteTexture);
            GUI.color=old;
            GUI.Label(new Rect(90,207,585,92),"SIGNAL LOST",heading);
            string status = Terminal.IsOnline ? "手机已接入 · 可以开始试玩" :
                !string.IsNullOrEmpty(terminal.ServerError) ? terminal.ServerError :
                qr != null ? "打开手机终端，扫描右侧二维码" :
                string.IsNullOrEmpty(terminal.Host) ? "电脑连接局域网后可配对手机" : "在手机终端输入电脑地址和配对码";
            GUI.Label(new Rect(95,303,570,48),status,body);
            if (!string.IsNullOrEmpty(terminal.Host) && string.IsNullOrEmpty(terminal.ServerError))
                GUI.Label(new Rect(95,364,605,48),"手动连接    " + terminal.Host + "     " + terminal.Code,body);
            if (GUI.Button(new Rect(95,445,240,57),"开始试玩   ↵",button)) Begin();
            if (qr != null) GUI.DrawTexture(new Rect(691,178,287,287),qr,ScaleMode.ScaleToFit);
            GUI.matrix=previous;
        }
    }
}
