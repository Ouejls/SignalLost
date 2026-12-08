using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using static SignalLost.Core.UI.ExhibitLanguage;

namespace SignalLost.Core.UI
{
    public sealed class ExhibitionPage : MonoBehaviour
    {
        public static readonly Color Paper = new Color32(226, 237, 230, 255);
        private static readonly Color Night = new Color32(8, 20, 28, 255);
        private static readonly Color Line = new Color32(69, 99, 110, 255);
        private static readonly Color Soft = new Color32(171, 197, 201, 255);
        private static readonly Color Ink = new Color32(16, 45, 54, 255);
        private readonly List<(Text text, string key)> captions = new();
        private Image englishTab, chineseTab;
        private Text englishText, chineseText, status, address, code;
        private RectTransform qrSlot;
        private RawImage qrImage;

        private static ExhibitionPage Frame(RectTransform canvas, string name, bool complete)
        {
            var root = CoreHud.Plate(canvas, name, Vector2.zero, Vector2.one);
            root.GetComponent<Image>().color = Night;
            var page = root.gameObject.AddComponent<ExhibitionPage>();
            var frame = CoreHud.Region(root, "Orbit", complete ? new(.53f,.18f) : new(.306f,.401f),
                complete ? new(.945f,.84f) : new(.618f,.834f));
            var art = CoreHud.Region(frame, "SL-1", Vector2.zero, Vector2.one);
            var fit = art.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 1.3f;
            var chart = art.gameObject.AddComponent<RawImage>();
            chart.texture = Resources.Load<Texture2D>("ExhibitionOrbit");
            chart.raycastTarget = false;
            page.Rule(root, "TopRule", .055f, .868f, .945f, .870f, Line);
            page.Rule(root, "CallsignMark", .055f, .907f, .062f, .937f, CoreHud.Amber);
            page.Copy(root, "Callsign", 24, Paper, .073f,.885f,.58f,.957f, "SL-1 · 地球轨道");
            page.Rule(root, "BottomRule", .055f,.082f,.945f,.084f, Line);
            return page;
        }

        public static ExhibitionPage Lobby(RectTransform canvas, UnityAction start, UnityAction english, UnityAction chinese)
        {
            var page = Frame(canvas, "Pairing", false);
            var root = (RectTransform)page.transform;
            page.englishText = page.Control(root, "English", "English", .69f,.892f,.808f,.953f, english);
            page.chineseText = page.Control(root, "Chinese", "中文", .818f,.892f,.945f,.953f, chinese);
            page.englishTab = page.englishText.transform.parent.GetComponent<Image>();
            page.chineseTab = page.chineseText.transform.parent.GetComponent<Image>();
            page.Copy(root, "GameTitle", 125, Paper, .052f,.49f,.386f,.842f, "SIGNAL\nLOST", true);
            page.Copy(root, "PhoneTitle", 27, CoreHud.Cyan, .055f,.408f,.59f,.465f, "左手拿手机", true);
            page.Copy(root, "PhoneAction", 23, Paper, .055f,.355f,.604f,.412f, "倾斜手机，改变重力方向。");
            page.Rule(root, "ControlsRule", .055f,.33f,.586f,.332f, Line);
            page.Copy(root, "ArmTitle", 27, CoreHud.Cyan, .055f,.261f,.60f,.32f, "右手控制机械臂", true);
            page.Copy(root, "ArmAction", 23, Paper, .055f,.184f,.595f,.26f, "手掌对着电脑摄像头移动。握拳抓住，张手松开。");
            page.Control(root, "Begin", "开始试玩", .055f,.103f,.282f,.17f, start);

            var card = CoreHud.Plate(root, "PhoneTerminal", new(.628f,.118f), new(.945f,.826f));
            card.GetComponent<Image>().color = Paper;
            page.Copy(card, "ScanTitle", 44, Ink, .07f,.835f,.94f,.959f, "连接手机终端", true);
            page.Copy(card, "ScanTip", 23, Ink, .07f,.727f,.935f,.84f, "在手机上打开 Signal Lost，点「扫描二维码」。");
            page.qrSlot = CoreHud.Region(card, "PairingCode", new(.08f,.287f), new(.92f,.718f));
            var divider = new Color32(146, 171, 170, 255);
            page.Rule(card, "CodeRule", .07f,.262f,.93f,.265f, divider);
            page.Copy(card, "AddressLabel", 18, Ink, .07f,.177f,.61f,.249f, "电脑 IP");
            page.Copy(card, "CodeLabel", 18, Ink, .65f,.177f,.94f,.249f, "配对码");
            page.address = page.Copy(card, "Address", 29, Ink, .07f,.10f,.64f,.194f, "", true);
            page.code = page.Copy(card, "Code", 32, Ink, .65f,.10f,.95f,.194f, "", true);
            page.status = page.Copy(card, "Connection", 18, Ink, .07f,.012f,.94f,.099f, "");
            page.RefreshLanguage();
            return page;
        }

        public static ExhibitionPage Completion(RectTransform canvas, UnityAction exit, bool exhibition)
        {
            var page = Frame(canvas, "MissionComplete", true);
            var root = (RectTransform)page.transform;
            page.Copy(root, "LastTransmission", 29, CoreHud.Cyan, .055f,.66f,.59f,.743f, "最终传输 · SECOND LIFE", true);
            page.Copy(root, "Congratulations", 96, Paper, .052f,.45f,.596f,.665f, "恭喜通关！", true);
            page.Rule(root, "SignalLine", .056f,.414f,.155f,.42f, CoreHud.Cyan);
            page.Copy(root, "Message", 32, Soft, .055f,.257f,.55f,.391f, "主引擎已点火，方舟已经启航。谢谢你，操作员。");
            page.Control(root, "Return", exhibition ? "返回大厅" : "再玩一次", .055f,.119f,.317f,.202f, exit);
            page.RefreshLanguage();
            return page;
        }

        public void ShowCode(Texture2D texture)
        {
            if (qrImage == null)
            {
                var rect = CoreHud.Region(qrSlot, "QR", Vector2.zero, Vector2.one);
                var fitter = rect.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                fitter.aspectRatio = 1;
                qrImage = rect.gameObject.AddComponent<RawImage>();
                qrImage.raycastTarget = false;
            }
            qrImage.texture = texture;
            qrImage.enabled = texture != null;
        }

        public void SetConnection(string host, string pairingCode, string message)
        {
            address.text = string.IsNullOrEmpty(host) ? "—" : host;
            code.text = string.IsNullOrEmpty(pairingCode) ? "—" : pairingCode;
            status.text = message;
        }

        public void RefreshLanguage()
        {
            foreach (var (text, key) in captions) text.text = Local(key);
            if (englishTab == null) return;
            englishText.text = "English";
            chineseText.text = "中文";
            englishTab.color = IsEnglish ? Paper : Ink;
            chineseTab.color = IsEnglish ? Ink : Paper;
            englishText.color = IsEnglish ? Ink : Paper;
            chineseText.color = IsEnglish ? Paper : Ink;
        }

        private Text Copy(Transform parent, string name, int size, Color color, float left, float bottom,
            float right, float top, string key, bool bold = false)
        {
            var text = CoreHud.Label(parent, name, size, color, new(left,bottom), new(right,top));
            text.alignment = TextAnchor.MiddleLeft;
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            if (key.Length > 0)
            {
                text.text = Local(key);
                captions.Add((text, key));
            }
            return text;
        }

        private Text Control(Transform parent, string name, string key, float left, float bottom,
            float right, float top, UnityAction action)
        {
            var surface = CoreHud.Plate(parent, name, new(left,bottom), new(right,top));
            var image = surface.GetComponent<Image>();
            image.color = CoreHud.Cyan;
            image.raycastTarget = true;
            var button = surface.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            var label = Copy(surface, "Label", 27, Ink, .04f, .015f, .96f, .985f, key, true);
            label.alignment = TextAnchor.MiddleCenter;
            return label;
        }

        private void Rule(Transform parent, string name, float left, float bottom, float right, float top, Color color)
        {
            CoreHud.Plate(parent, name, new(left,bottom), new(right,top)).GetComponent<Image>().color = color;
        }
    }
}
