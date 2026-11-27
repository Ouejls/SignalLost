using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using SignalLost.Core.UI;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace SignalLost.Prototypes.ProtoB
{
    public sealed class ArkLobby : MonoBehaviour
    {
        private Text status, manual;
        private Texture2D qr;
        private bool starting;

        private void OnEnable()
        {
            Terminal.Connected += SendScreen;
            Terminal.InputReceived += OnButton;
        }
        private void Start()
        {
            var terminal = Terminal.Instance;
            if (terminal != null && !string.IsNullOrEmpty(terminal.Host)) qr = PairingQr.Create(terminal.ConnectUrl);
            var canvas = CoreHud.CreateCanvas(transform, "StandbyHUD", Camera.main, 10, true);
            var root = (RectTransform)canvas.transform;
            var panel = CoreHud.Plate(root, "Pairing", new Vector2(.10f,.23f), new Vector2(.90f,.77f));
            var title = CoreHud.Label(panel, "Title", 68, Color.white, new Vector2(.055f,.64f), new Vector2(.62f,.90f));
            title.text = "SIGNAL LOST";
            title.alignment = TextAnchor.MiddleLeft;
            status = CoreHud.Label(panel, "Status", 31, CoreHud.Cyan, new Vector2(.055f,.49f), new Vector2(.61f,.65f));
            status.alignment = TextAnchor.MiddleLeft;
            manual = CoreHud.Label(panel, "ManualPairing", 26, Color.white, new Vector2(.055f,.32f), new Vector2(.62f,.47f));
            manual.alignment = TextAnchor.MiddleLeft;
            var start = CoreHud.Plate(panel, "Begin", new Vector2(.055f,.095f), new Vector2(.30f,.255f));
            var surface = start.GetComponent<Image>();
            surface.color = new Color(.13f,.40f,.42f);
            surface.raycastTarget = true;
            var button = start.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            button.onClick.AddListener(Begin);
            CoreHud.Label(start, "Label", 32, Color.white, Vector2.zero, Vector2.one).text = "开始试玩";
            if (qr != null)
            {
                var region = CoreHud.Region(panel, "PairingCode", new Vector2(.65f,.10f), new Vector2(.95f,.90f));
                var square = CoreHud.Region(region, "QR", Vector2.zero, Vector2.one);
                var fitter = square.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                fitter.aspectRatio = 1f;
                var image = square.gameObject.AddComponent<RawImage>();
                image.texture = qr;
                image.raycastTarget = false;
            }
            Refresh();
            if (Terminal.IsOnline) SendScreen();
        }
        private void OnDisable()
        {
            Terminal.Connected -= SendScreen;
            Terminal.InputReceived -= OnButton;
        }
        private void OnDestroy() { if (qr != null) Destroy(qr); }
        private static void SendScreen() => Terminal.Screen(new ScreenData
        {
            Id = "ark-standby", Theme = Theme.Normal, Touch = false,
            Widgets = { Widget.Text("status", "SIGNAL LOST", "终端已接入 · 准备就绪", 4), Widget.Button("begin", "开始试玩", 4) }
        });
        private void OnButton(InputData input) { if (input.Widget == "begin" && input.IsPress) Begin(); }
        private void Update()
        {
            if (Keyboard.current?.enterKey.wasPressedThisFrame == true) Begin();
            Refresh();
        }
        public void Begin()
        {
            if (starting) return;
            starting = true;
            new GameObject("Exhibition run").AddComponent<PlaytestRun>().BeginExhibition();
        }
        private void Refresh()
        {
            var terminal = Terminal.Instance;
            if (terminal == null) { status.text = "正在启动终端"; return; }
            status.text = Terminal.IsOnline ? "手机已接入 · 可以开始试玩" :
                !string.IsNullOrEmpty(terminal.ServerError) ? terminal.ServerError :
                qr != null ? "打开手机终端，扫描右侧二维码" : "在同一局域网内接入手机";
            manual.text = !string.IsNullOrEmpty(terminal.Host) && string.IsNullOrEmpty(terminal.ServerError)
                ? $"手动连接    {terminal.Host}     {terminal.Code}" : "";
        }
    }
}
