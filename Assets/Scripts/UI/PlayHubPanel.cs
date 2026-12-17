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

            // UI 2: Unified Play Hub button
            var hubBtn = MirageHudSettings.Button(root, "OpenPlayHub", font, new Vector2(420, 610), new Vector2(220, 44), Toggle,
                new Vector2(0f, 0f));
            hubBtn.text = "PLAY HUB";
            MirageMenuPalette.Style(hubBtn.GetComponentInParent<Button>(), "PLAY HUB", MirageMenuPalette.Gold, MirageMenuPalette.Ink);

            _panel = new GameObject("PlayHubPanel", typeof(RectTransform), typeof(Image));
            _panel.transform.SetParent(_menu.mainMenuRoot != null ? _menu.mainMenuRoot.transform : root, false);
            var pr = _panel.GetComponent<RectTransform>();
            pr.anchorMin = new Vector2(0.5f, 0.5f); pr.anchorMax = new Vector2(0.5f, 0.5f);
            pr.pivot = new Vector2(0.5f, 0.5f);
            pr.sizeDelta = new Vector2(980, 560);
            pr.anchoredPosition = Vector2.zero;
            _panel.GetComponent<Image>().color = new Color(0.04f, 0.06f, 0.09f, 0.97f);

            MirageHudExtras.AddLabel(pr, "Title", font, 34, new Vector2(0.5f, 1f), new Vector2(0, -28), new Vector2(800, 50), TextAnchor.MiddleCenter).text = "PLAY HUB";
            MirageHudExtras.AddLabel(pr, "Sub", font, 16, new Vector2(0.5f, 1f), new Vector2(0, -64), new Vector2(800, 28), TextAnchor.MiddleCenter).text = "Escolha um modo e entre rapido. Mapa atual: selecao do menu Play.";

            // UI 1/2: cinematic/simple mode cards
            CreateModeCard(pr, font, new Vector2(-320, 40), "COMPETITIVO", "Defuse MR12\nEconomia + ranking\nBots / offline", () => Click(_menu.startMatchBtn));
            CreateModeCard(pr, font, new Vector2(0, 40), "TREINO", "Arena de treino\nSpray, movimento, bots\nSem pressao", () => Click(_menu.trainingArenaBtn));
            CreateModeCard(pr, font, new Vector2(320, 40), "CUSTOM / ONLINE", "Crie sala por codigo\nou entre com amigos", () => Click(_menu.tabOnlineBtn));
            CreateModeCard(pr, font, new Vector2(-160, -170), "OFFLINE BOTS", "Partida rapida local\ncomeca no mapa selecionado", () => Click(_menu.startMatchBtn));
            CreateModeCard(pr, font, new Vector2(160, -170), "ARMS RACE", "Progressao por kills\nusando armas do arsenal", StartArmsRace);

            var close = MirageHudSettings.Button(pr, "CloseHub", font, new Vector2(0, -245), new Vector2(220, 42), Toggle, new Vector2(0.5f, 0.5f));
            close.text = "FECHAR";
            MirageMenuPalette.Style(close.GetComponentInParent<Button>(), "FECHAR", MirageMenuPalette.Card, MirageMenuPalette.Paper);

            _panel.SetActive(false);
        }

        private void CreateModeCard(RectTransform parent, Font font, Vector2 pos, string title, string desc, UnityEngine.Events.UnityAction action)
        {
            var card = new GameObject("Card_" + title, typeof(RectTransform), typeof(Image), typeof(Button));
            card.transform.SetParent(parent, false);
            var rt = card.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(260, 170);
            var img = card.GetComponent<Image>();
            img.color = new Color(0.10f, 0.14f, 0.18f, 1f);
            var btn = card.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(action);

            var t = MirageHudExtras.AddLabel(rt, "Title", font, 24, new Vector2(0.5f, 1f), new Vector2(0, -24), new Vector2(230, 36), TextAnchor.MiddleCenter);
            t.text = title;
            t.color = new Color(0.98f, 0.78f, 0.34f, 1f);
            var d = MirageHudExtras.AddLabel(rt, "Desc", font, 16, new Vector2(0.5f, 0.5f), new Vector2(0, -10), new Vector2(220, 90), TextAnchor.MiddleCenter);
            d.text = desc;
            d.horizontalOverflow = HorizontalWrapMode.Wrap;
            d.verticalOverflow = VerticalWrapMode.Overflow;
            d.color = new Color(0.88f, 0.92f, 0.96f, 0.95f);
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
