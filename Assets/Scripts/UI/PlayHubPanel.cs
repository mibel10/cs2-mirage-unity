using UnityEngine;
using UnityEngine.UI;
using CS2Prototype.Core;

namespace CS2Prototype.UI
{
    public sealed class PlayHubPanel : MonoBehaviour
    {
        private MainMenuController _menu;
        private GameObject _panel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            var menu = FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include);
            if (menu == null || menu.GetComponent<PlayHubPanel>() != null) return;
            menu.gameObject.AddComponent<PlayHubPanel>();
        }

        private void Awake()
        {
            _menu = GetComponent<MainMenuController>();
            Build();
        }

        private void Build()
        {
            if (_menu == null || _menu.playTabPanel == null) return;
            Transform root = _menu.playTabPanel.transform;
            Font font = _menu.playMapNameText != null ? _menu.playMapNameText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var hubBtn = MirageHudSettings.Button(root, "OpenPlayHub", font, new Vector2(420, 610), new Vector2(220, 44), Toggle,
                new Vector2(0f, 0f));
            hubBtn.text = "PLAY HUB";
            MirageMenuPalette.Style(hubBtn.GetComponentInParent<Button>(), "PLAY HUB", MirageMenuPalette.Gold, MirageMenuPalette.Ink);

            _panel = new GameObject("PlayHubPanel", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Shadow));
            _panel.transform.SetParent(_menu.mainMenuRoot != null ? _menu.mainMenuRoot.transform : root, false);
            var pr = _panel.GetComponent<RectTransform>();
            pr.anchorMin = new Vector2(0.5f, 0.5f);
            pr.anchorMax = new Vector2(0.5f, 0.5f);
            pr.pivot = new Vector2(0.5f, 0.5f);
            pr.sizeDelta = new Vector2(1040, 600);
            pr.anchoredPosition = Vector2.zero;
            var bg = _panel.GetComponent<Image>();
            bg.color = new Color32(10, 16, 24, 246);
            var outline = _panel.GetComponent<Outline>();
            outline.effectColor = new Color32(96, 126, 156, 120);
            outline.effectDistance = new Vector2(1, -1);
            outline.useGraphicAlpha = false;
            var shadow = _panel.GetComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, 0.38f);
            shadow.effectDistance = new Vector2(0, -10);
            shadow.useGraphicAlpha = false;

            var accent = new GameObject("Accent", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            accent.transform.SetParent(pr, false);
            accent.rectTransform.anchorMin = new Vector2(0, 1);
            accent.rectTransform.anchorMax = new Vector2(1, 1);
            accent.rectTransform.pivot = new Vector2(0.5f, 1);
            accent.rectTransform.sizeDelta = new Vector2(0, 4);
            accent.rectTransform.anchoredPosition = Vector2.zero;
            accent.color = MirageMenuPalette.Gold;
            accent.raycastTarget = false;

            var title = MirageHudExtras.AddLabel(pr, "Title", font, 38, new Vector2(0.5f, 1f), new Vector2(0, -34), new Vector2(860, 54), TextAnchor.MiddleCenter);
            title.text = "PLAY HUB";
            title.color = MirageMenuPalette.Paper;
            title.fontStyle = FontStyle.Bold;

            var sub = MirageHudExtras.AddLabel(pr, "Sub", font, 16, new Vector2(0.5f, 1f), new Vector2(0, -76), new Vector2(860, 30), TextAnchor.MiddleCenter);
            sub.text = "Escolha um modo e entre rápido. O mapa atual vem da seleção da aba Jogar.";
            sub.color = MirageMenuPalette.Quiet;

            CreateModeCard(pr, font, new Vector2(-330, 58), "COMPETITIVO", "Defuse MR12\nEconomia e ranking\nBots / offline", "MODO PRINCIPAL", () => Click(_menu.startMatchBtn));
            CreateModeCard(pr, font, new Vector2(0, 58), "TREINO", "Arena de treino\nSpray, movimento e utilitários\nSem pressão", "AQUECIMENTO", () => Click(_menu.trainingArenaBtn));
            CreateModeCard(pr, font, new Vector2(330, 58), "CUSTOM / ONLINE", "Crie sala por código\nou entre com amigos", "MULTIJOGADOR", () => Click(_menu.tabOnlineBtn));
            CreateModeCard(pr, font, new Vector2(-170, -170), "OFFLINE BOTS", "Partida rápida local\ncomeça no mapa selecionado", "RÁPIDO", () => Click(_menu.startMatchBtn));
            CreateModeCard(pr, font, new Vector2(170, -170), "ARMS RACE", "Progressão por eliminações\nusando armas do arsenal", "ARCADE", StartArmsRace);

            var close = MirageHudSettings.Button(pr, "CloseHub", font, new Vector2(0, -258), new Vector2(240, 46), Toggle, new Vector2(0.5f, 0.5f));
            close.text = "FECHAR";
            MirageMenuPalette.Style(close.GetComponentInParent<Button>(), "FECHAR", MirageMenuPalette.Card, MirageMenuPalette.Paper);

            _panel.SetActive(false);
        }

        private void CreateModeCard(RectTransform parent, Font font, Vector2 pos, string title, string desc, string badge, UnityEngine.Events.UnityAction action)
        {
            var card = new GameObject("Card_" + title, typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
            card.transform.SetParent(parent, false);
            var rt = card.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(290, 186);
            var img = card.GetComponent<Image>();
            img.color = new Color32(24, 34, 46, 255);
            var outline = card.GetComponent<Outline>();
            outline.effectColor = new Color32(86, 110, 136, 110);
            outline.effectDistance = new Vector2(1, -1);
            outline.useGraphicAlpha = false;

            var btn = card.GetComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color32(255, 225, 170, 255);
            colors.selectedColor = new Color32(255, 206, 126, 255);
            colors.pressedColor = new Color32(210, 184, 145, 255);
            colors.fadeDuration = 0.08f;
            colors.colorMultiplier = 1f;
            btn.colors = colors;
            btn.onClick.AddListener(action);

            var badgeLabel = MirageHudExtras.AddLabel(rt, "Badge", font, 12, new Vector2(0f, 1f), new Vector2(16, -16), new Vector2(160, 20), TextAnchor.MiddleLeft);
            badgeLabel.text = badge;
            badgeLabel.color = MirageMenuPalette.Gold;
            badgeLabel.fontStyle = FontStyle.Bold;

            var t = MirageHudExtras.AddLabel(rt, "Title", font, 28, new Vector2(0.5f, 1f), new Vector2(0, -48), new Vector2(250, 40), TextAnchor.MiddleCenter);
            t.text = title;
            t.color = MirageMenuPalette.Paper;
            t.fontStyle = FontStyle.Bold;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 18;
            t.resizeTextMaxSize = 28;

            var d = MirageHudExtras.AddLabel(rt, "Desc", font, 16, new Vector2(0.5f, 0.5f), new Vector2(0, -18), new Vector2(240, 92), TextAnchor.MiddleCenter);
            d.text = desc;
            d.horizontalOverflow = HorizontalWrapMode.Wrap;
            d.verticalOverflow = VerticalWrapMode.Overflow;
            d.color = new Color32(186, 202, 216, 240);

            var cta = MirageHudExtras.AddLabel(rt, "CTA", font, 13, new Vector2(0.5f, 0f), new Vector2(0, 18), new Vector2(160, 24), TextAnchor.MiddleCenter);
            cta.text = "ENTRAR";
            cta.color = MirageMenuPalette.GoldSoft;
            cta.fontStyle = FontStyle.Bold;
        }

        private void StartArmsRace()
        {
            var gm = FindFirstObjectByType<GameManager>();
            if (gm == null) return;
            gm.StartArmsRace();
            if (_menu != null && _menu.mainMenuRoot != null) _menu.mainMenuRoot.SetActive(false);
            if (_panel != null) _panel.SetActive(false);
        }

        private static void Click(Button btn)
        {
            if (btn != null) btn.onClick.Invoke();
        }

        private void Toggle()
        {
            if (_panel == null) return;
            _panel.SetActive(!_panel.activeSelf);
            _panel.transform.SetAsLastSibling();
        }
    }
}
