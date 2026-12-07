using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CS2Prototype.UI
{
    // Restyle the baked scene in place: the existing controller and Selectables
    // remain the source of truth for game modes, focus, and online state.
    [DisallowMultipleComponent]
    public sealed class MirageMenuDesign : MonoBehaviour
    {
        private static readonly Color Ink = new Color32(14, 16, 22, 255);
        private static readonly Color Deck = new Color32(22, 25, 34, 245);
        private static readonly Color Tile = new Color32(35, 39, 50, 255);
        private static readonly Color Gold = new Color32(240, 179, 78, 255);
        private static readonly Color Chalk = new Color32(245, 239, 228, 255);
        private static readonly Color Muted = new Color32(167, 180, 193, 255);
        private static readonly Color Blue = new Color32(116, 190, 230, 255);

        private RectTransform root, nav, footer;
        private Text brand, sub, sceneTag;
        private Button[] tabs;
        private RectTransform[] pages;
        private Vector2[] pageSizes;
        private CanvasGroup[] fades;
        private Rect lastRect;
        private int activePage = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= Install;
            SceneManager.sceneLoaded += Install;
        }

        private static void Install(Scene scene, LoadSceneMode mode)
        {
            foreach (GameObject sceneRoot in scene.GetRootGameObjects())
            {
                foreach (var menu in sceneRoot.GetComponentsInChildren<MainMenuController>(true))
                {
                    var surface = menu.mainMenuRoot;
                    if (surface == null || surface.GetComponent<MirageMenuDesign>() != null ||
                        surface.transform.Find("TopNavBar") == null)
                        continue;
                    surface.AddComponent<MirageMenuDesign>().Initialize(menu);
                }
            }
        }

        private void Initialize(MainMenuController menu)
        {
            root = transform as RectTransform;
            nav = transform.Find("TopNavBar") as RectTransform;
            footer = transform.Find("BottomStatusBar") as RectTransform;
            if (root == null || nav == null) { enabled = false; return; }

            tabs = new[] { menu.tabPlayBtn, menu.tabOnlineBtn, menu.tabSkinsBtn, menu.tabSettingsBtn, menu.tabControlsBtn };
            GameObject[] panels = { menu.playTabPanel, menu.onlineTabPanel, menu.skinsTabPanel, menu.settingsTabPanel, menu.controlsTabPanel };
            pages = new RectTransform[panels.Length];
            pageSizes = new Vector2[panels.Length];
            fades = new CanvasGroup[panels.Length];
            for (int i = 0; i < panels.Length; i++)
            {
                if (panels[i] == null || !(panels[i].transform is RectTransform page)) continue;
                pages[i] = page;
                pageSizes[i] = page.sizeDelta;
                Paint(page, Deck);
                if (page.GetComponent<CanvasGroup>() == null)
                    fades[i] = page.gameObject.AddComponent<CanvasGroup>();

                // Decorative layers should not block keyboard, gamepad, or touch.
                foreach (var label in page.GetComponentsInChildren<Text>(true))
                    label.raycastTarget = false;
                foreach (var button in page.GetComponentsInChildren<Button>(true))
                    ButtonStyle(button, null, Tile);
            }

            Paint(root, new Color32(11, 13, 20, 102));
            Paint(nav, Ink);
            Paint(nav.Find("TopAmberLine"), Gold);
            Paint(nav.Find("LogoAccent"), Gold);
            brand = Label(nav, "BrandTitle", "MIRAGE", 38, Chalk);
            sub = Label(nav, "BrandSub", "UNITY  /  OPERAÇÕES TÁTICAS", 15, Gold);
            if (footer != null)
            {
                Paint(footer, Ink);
                Paint(footer.Find("BottomTopLine"), Tile);
                Label(footer, "BottomHints", "MIRAGE UNITY  /  CAMPO DE OPERAÇÕES", 15, Muted);
                Label(footer, "BottomVersion", "", 14, Gold);
            }
            Hide(transform, "FooterText");

            Transform side = transform.Find("NewsFeatureCard");
            if (side != null)
            {
                Paint(side, new Color32(15, 18, 25, 220));
                Paint(side.Find("NewsTopBar"), Gold);
                Label(side, "NewsTitle", "CAMPO DE OPERAÇÕES", 19, Gold);
                sceneTag = Label(side, "NewsBody", "MIRAGE  /  PARTIDAS LOCAIS E ONLINE", 16, Chalk);
                if (side is RectTransform card)
                {
                    card.anchorMin = card.anchorMax = new Vector2(1, 0);
                    card.pivot = new Vector2(1, 0);
                    card.sizeDelta = new Vector2(400, 102);
                    card.anchoredPosition = new Vector2(-48, 70);
                }
            }

            string[] keys = { "JOGAR", "ONLINE", "EQUIPAMENTO", "AJUSTES", "CONTROLES" };
            for (int i = 0; i < tabs.Length; i++) ButtonStyle(tabs[i], keys[i], Tile);

            Label(pages[0], "PlayHeader", "PARTIDA LOCAL", 34, Chalk);
            Label(pages[0], "PlaySub", "DEFUSE  /  SEM CONEXÃO", 15, Gold);
            Label(pages[0], "DiffLabel", "DIFICULDADE DOS BOTS", 15, Muted);
            Paint(pages[0]?.Find("MapCard"), Ink);
            ButtonStyle(menu.startMatchBtn, "INICIAR PARTIDA", new Color32(119, 78, 25, 255));
            ButtonStyle(menu.trainingArenaBtn, "ABRIR ARENA DE TREINO", new Color32(29, 56, 77, 255));
            ButtonStyle(menu.quitGameBtn, "SAIR DO JOGO", Tile);

            Label(pages[1], "OnlineHeader", "JOGAR ONLINE", 32, Chalk);
            Label(pages[1], "OnlineTip", "Crie uma sala ou entre com o código de um amigo.", 16, Muted);
            Label(pages[1], "LblName", "APELIDO NA SALA", 14, Gold);
            Label(pages[1], "LblOnlineMap", "MAPA DA SUA SALA", 14, Gold);
            Label(pages[1], "LblRoomCode", "SEU CÓDIGO DE CONVITE", 14, Gold);
            Label(pages[1], "LblJoinCode", "CÓDIGO DA SALA DO AMIGO", 14, Gold);
            ButtonStyle(menu.hostOnlineBtn, "CRIAR SALA", new Color32(36, 75, 62, 255));
            ButtonStyle(menu.joinOnlineBtn, "ENTRAR COM CÓDIGO", new Color32(119, 78, 25, 255));

            Label(pages[2], "SkinsHeader", "EQUIPAMENTO", 34, Chalk);
            Label(pages[3], "SetHeader", "AJUSTES", 34, Chalk);
            Label(pages[3], "ColVideoHdr", "VÍDEO, ÁUDIO E JOGO", 18, Gold);
            Label(pages[3], "ColChHdr", "EDITOR DE MIRA", 18, Blue);
            Label(pages[4], "CtrlHeader", "CONTROLES", 34, Chalk);
            Layout();
        }

        private void LateUpdate()
        {
            if (root == null || pages == null) return;
            if (root.rect != lastRect) Layout();

            int next = -1;
            for (int i = 0; i < pages.Length; i++)
                if (pages[i] != null && pages[i].gameObject.activeInHierarchy) { next = i; break; }
            if (next != activePage)
            {
                ResetFade();
                activePage = next;
                if (activePage >= 0 && fades[activePage] != null) fades[activePage].alpha = 0.72f;
            }
            if (activePage >= 0 && fades[activePage] != null && fades[activePage].alpha < 1f)
                fades[activePage].alpha = Mathf.MoveTowards(fades[activePage].alpha, 1f, Time.unscaledDeltaTime * 2f);
        }

        private void OnDisable() { ResetFade(); activePage = -1; }

        private void ResetFade()
        {
            if (fades != null && activePage >= 0 && fades[activePage] != null) fades[activePage].alpha = 1f;
        }

        private void Layout()
        {
            lastRect = root.rect;
            float w = lastRect.width, h = lastRect.height;
            if (w < 1f || h < 1f) return;
            bool narrow = w < 1190f;
            nav.offsetMin = new Vector2(0f, narrow ? -130f : -86f);
            if (brand != null) brand.rectTransform.anchoredPosition = new Vector2(52, narrow ? 31 : 10);
            if (sub != null) sub.rectTransform.anchoredPosition = new Vector2(54, narrow ? 2 : -17);
            if (nav.Find("LogoAccent") is RectTransform accent)
            {
                accent.offsetMin = new Vector2(28, narrow ? 0 : -22);
                accent.offsetMax = new Vector2(36, narrow ? 44 : 22);
            }
            float tabWidth = Mathf.Min(152f, (w - (narrow ? 64f : 445f)) / 5f - 9f);
            for (int i = 0; i < tabs.Length; i++)
            {
                if (tabs[i] == null || !(tabs[i].transform is RectTransform button)) continue;
                button.anchorMin = button.anchorMax = new Vector2(1, 0.5f);
                button.sizeDelta = new Vector2(Mathf.Max(40, tabWidth), 47);
                button.anchoredPosition = new Vector2(-32 - tabWidth * 0.5f - (4 - i) * (tabWidth + 9), narrow ? -36 : 0);
            }
            if (sceneTag != null)
                sceneTag.transform.parent.gameObject.SetActive(w >= 1340f && h >= 710f);

            for (int i = 0; i < pages.Length; i++)
            {
                var page = pages[i];
                var size = pageSizes[i];
                if (page == null || page.parent != root || size.x < 1 || size.y < 1) continue;
                float availableHeight = Mathf.Max(40f, h - (narrow ? 205f : 152f));
                float scale = Mathf.Min(1f, Mathf.Min((w - 64f) / size.x, availableHeight / size.y));
                scale = Mathf.Max(0.05f, scale);
                page.anchorMin = page.anchorMax = new Vector2(0.5f, 0.5f);
                page.sizeDelta = size;
                page.localScale = new Vector3(scale, scale, 1);
                float left = w >= 1120f && i != 3 ? -w * 0.5f + 48f + size.x * scale * 0.5f : 0f;
                page.anchoredPosition = new Vector2(left, narrow ? -44f : -20f);
            }
        }

        private static void Hide(Transform parent, string name)
        {
            Transform child = parent != null ? parent.Find(name) : null;
            if (child != null) child.gameObject.SetActive(false);
        }

        private static void Paint(Transform target, Color color)
        {
            if (target != null && target.TryGetComponent<Image>(out var image)) image.color = color;
        }

        private static Text Label(Transform parent, string name, string value, int size, Color color)
        {
            Transform child = parent != null ? parent.Find(name) : null;
            if (child == null || !child.TryGetComponent<Text>(out var text)) return null;
            text.text = value;
            text.fontSize = size;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        private static void ButtonStyle(Button button, string value, Color surface)
        {
            if (button == null) return;
            Paint(button.transform, surface);
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color32(255, 229, 181, 255);
            colors.selectedColor = new Color32(255, 205, 123, 255);
            colors.pressedColor = new Color32(208, 183, 144, 255);
            colors.fadeDuration = 0.12f;
            button.colors = colors;

            Text text = button.GetComponentInChildren<Text>(true);
            if (text == null) return;
            if (value != null) text.text = value;
            text.color = Chalk;
            text.raycastTarget = false;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 10;
            text.resizeTextMaxSize = Mathf.Max(14, text.fontSize);
        }
    }
}
