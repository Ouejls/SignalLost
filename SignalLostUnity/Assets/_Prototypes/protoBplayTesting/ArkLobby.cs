using SignalLost.Core.Narrative;
using SignalLost.Core.UI;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static SignalLost.Core.UI.ExhibitLanguage;

namespace SignalLost.Prototypes.ProtoB
{
    public sealed class ArkLobby : MonoBehaviour
    {
        private ExhibitionPage page;
        private Texture2D qr;
        private string qrUrl;
        private bool starting;

        private void Awake() => InitializeExhibition();

        private void OnEnable()
        {
            Terminal.Connected += OnTerminalConnected;
            Terminal.InputReceived += OnButton;
            LanguageChanged += OnLanguageChanged;
        }

        private void Start()
        {
            NarrativeDirector.ResetSession();
            ExhibitionCutscene.Cancel();
            var canvas = CoreHud.CreateCanvas(transform, "StandbyHUD", Camera.main, 10, true);
            page = ExhibitionPage.Lobby((RectTransform)canvas.transform, Begin, () => SelectLanguage(true), () => SelectLanguage(false));
            RefreshStatus();
            if (Terminal.IsOnline) SendScreen();
        }

        private void OnDisable()
        {
            Terminal.Connected -= OnTerminalConnected;
            Terminal.InputReceived -= OnButton;
            LanguageChanged -= OnLanguageChanged;
        }

        private void OnDestroy() { if (qr != null) Destroy(qr); }

        private void SelectLanguage(bool english)
        {
            if (!starting && english != IsEnglish) Select(english);
        }

        private void OnLanguageChanged()
        {
            page?.RefreshLanguage();
            RefreshStatus();
            if (Terminal.IsOnline) SendScreen();
        }

        private void OnTerminalConnected()
        {
            var language = Terminal.Instance?.Device?.Lang;
            if (language == "zh" && IsEnglish) Select(false);
            else if (language == "en" && !IsEnglish) Select(true);
            else SendScreen();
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
            if (input.Widget == "language-zh") SelectLanguage(false);
            else if (input.Widget == "language-en") SelectLanguage(true);
            else if (input.Widget == "begin") Begin();
        }

        private void Update()
        {
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (Keyboard.current?.enterKey.wasPressedThisFrame == true && (selected == null || !selected.GetComponent<Button>())) Begin();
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
            if (page == null) return;
            var terminal = Terminal.Instance;
            var available = terminal != null && string.IsNullOrEmpty(terminal.ServerError) && !string.IsNullOrEmpty(terminal.Host);
            var url = available ? terminal.ConnectUrl : null;
            if (url != qrUrl)
            {
                qrUrl = url;
                if (qr != null) Destroy(qr);
                qr = url == null ? null : PairingQr.Create(url);
                page.ShowCode(qr);
            }
            var message = terminal == null ? Local("正在启动终端") :
                Terminal.IsOnline ? Local("手机已接入 · 可以开始试玩") :
                !string.IsNullOrEmpty(terminal.ServerError) ? terminal.ServerError :
                qr != null ? Local("等待手机连接") : Local("请先将手机和电脑连到同一网络。");
            page.SetConnection(available ? terminal.Host : null, available ? terminal.Code : null, message);
        }
    }
}
