using SignalLost.Core.Narrative;
using SignalLost.Core.UI;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static SignalLost.Core.UI.ExhibitLanguage;

namespace SignalLost.Prototypes.ProtoB
{
    public sealed class ArkLobby : MonoBehaviour
    {
        private Text status, manual, startLabel, languageLabel, phoneTitle, phoneTip, armTitle, armTip, scan;
        private Texture2D qr;
        private bool starting;

        private void Awake() => Select(true);

        private void OnEnable()
        {
            Terminal.Connected += OnTerminalConnected;
            Terminal.InputReceived += OnButton;
        }

        private void Start()
        {
            NarrativeDirector.ResetSession();
            ExhibitionCutscene.Cancel();
            var terminal = Terminal.Instance;
            if (terminal != null && !string.IsNullOrEmpty(terminal.Host)) qr = PairingQr.Create(terminal.ConnectUrl);
            var canvas = CoreHud.CreateCanvas(transform, "StandbyHUD", Camera.main, 10, true);
            var panel = CoreHud.Plate(canvas.transform, "Pairing", new Vector2(.07f, .12f), new Vector2(.93f, .88f));
            Left(panel, "Title", 66, Color.white, .81f, .97f).text = "SIGNAL LOST";
            phoneTitle = Left(panel, "PhoneTitle", 30, CoreHud.Cyan, .68f, .77f);
            phoneTip = Left(panel, "PhoneAction", 30, Color.white, .56f, .68f);
            armTitle = Left(panel, "ArmTitle", 30, CoreHud.Cyan, .45f, .54f);
            armTip = Left(panel, "ArmAction", 30, Color.white, .25f, .45f);
            startLabel = MakeButton(panel, "Begin", .045f, .325f, Begin);
            languageLabel = MakeButton(panel, "Language", .35f, .54f, SwitchLanguage);
            scan = CoreHud.Label(panel, "ScanPrompt", 29, CoreHud.Cyan, new Vector2(.61f,.81f), new Vector2(.98f,.91f));
            status = CoreHud.Label(panel, "Status", 27, Color.white, new Vector2(.585f,.17f), new Vector2(.98f,.30f));
            manual = CoreHud.Label(panel, "ManualPairing", 24, CoreHud.Cyan, new Vector2(.57f,.055f), new Vector2(.985f,.16f));
            if (qr != null)
            {
                var region = CoreHud.Region(panel, "PairingCode", new Vector2(.64f,.32f), new Vector2(.94f,.79f));
                var square = CoreHud.Region(region, "QR", Vector2.zero, Vector2.one);
                var fitter = square.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                fitter.aspectRatio = 1f;
                var image = square.gameObject.AddComponent<RawImage>();
                image.texture = qr;
                image.raycastTarget = false;
            }
            RefreshCopy();
            RefreshStatus();
            if (Terminal.IsOnline) SendScreen();
        }

        private static Text Left(Transform parent, string name, int size, Color color, float bottom, float top)
        {
            var label = CoreHud.Label(parent, name, size, color, new Vector2(.045f,bottom), new Vector2(.555f,top));
            label.alignment = TextAnchor.MiddleLeft;
            return label;
        }

        private static Text MakeButton(Transform parent, string name, float left, float right, UnityEngine.Events.UnityAction action)
        {
            var rect = CoreHud.Plate(parent, name, new Vector2(left,.065f), new Vector2(right,.205f));
            var surface = rect.GetComponent<Image>();
            surface.color = new Color(.13f,.40f,.42f);
            surface.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            button.onClick.AddListener(action);
            return CoreHud.Label(rect, "Label", 32, Color.white, Vector2.zero, Vector2.one);
        }

        private void RefreshCopy()
        {
            phoneTitle.text = Local("左手拿手机");
            phoneTip.text = Local("倾斜手机，改变重力方向。");
            armTitle.text = Local("右手控制机械臂");
            armTip.text = Local("手掌对着电脑摄像头移动。握拳抓住，张手松开。");
            scan.text = Local("扫描屏幕上的二维码");
            startLabel.text = Local("开始试玩");
            languageLabel.text = IsEnglish ? "中文" : "English";
        }

        private void SwitchLanguage()
        {
            if (starting || languageLabel == null) return;
            Select(!IsEnglish);
            RefreshCopy();
            RefreshStatus();
            if (Terminal.IsOnline) SendScreen();
        }

        private void OnDisable()
        {
            Terminal.Connected -= OnTerminalConnected;
            Terminal.InputReceived -= OnButton;
        }
        private void OnDestroy() { if (qr != null) Destroy(qr); }

        private void OnTerminalConnected()
        {
            SendScreen();
            if (!starting && !NarrativeDirector.LinkAnnounced)
            {
                NarrativeDirector.MarkLinkAnnounced();
                NarrativeDirector.Play("SYS_00_LINK");
            }
        }

        private static void SendScreen() => Terminal.Screen(new ScreenData
        {
            Id = "ark-standby", Theme = Theme.Normal, Touch = false,
            Widgets = {
                Widget.Text("status", "SIGNAL LOST", Local("请在电脑屏幕上查看操作提示。"), 4),
                Widget.Button("begin", Local("开始试玩"), 3),
                Widget.Button(IsEnglish ? "language-zh" : "language-en", IsEnglish ? "中文" : "English", 1)
            }
        });

        private void OnButton(InputData input)
        {
            if (!input.IsPress) return;
            if (input.Widget == "begin") Begin();
            if ((input.Widget == "language-zh" && IsEnglish) || (input.Widget == "language-en" && !IsEnglish)) SwitchLanguage();
        }

        private void Update()
        {
            if (Keyboard.current?.enterKey.wasPressedThisFrame == true) Begin();
            RefreshStatus();
        }

        public void Begin()
        {
            if (starting) return;
            starting = true;
            new GameObject("Exhibition run").AddComponent<PlaytestRun>().BeginExhibition();
        }

        private void RefreshStatus()
        {
            var terminal = Terminal.Instance;
            if (terminal == null) { status.text = Local("正在启动终端"); return; }
            status.text = Terminal.IsOnline ? Local("手机已接入 · 可以开始试玩") :
                !string.IsNullOrEmpty(terminal.ServerError) ? terminal.ServerError :
                qr != null ? Local("在手机上打开 Signal Lost。") : Local("请先将手机和电脑连到同一网络。");
            manual.text = !string.IsNullOrEmpty(terminal.Host) && string.IsNullOrEmpty(terminal.ServerError)
                ? string.Format(Local("手动连接    {0}     {1}"), terminal.Host, terminal.Code) : "";
        }
    }
}
