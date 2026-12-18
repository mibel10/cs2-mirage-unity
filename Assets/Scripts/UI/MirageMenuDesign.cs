using CS2Prototype.Core;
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
        private static readonly Color Ink = MirageMenuPalette.Ink;
        private static readonly Color Deck = MirageMenuPalette.Panel;
        private static readonly Color Tile = MirageMenuPalette.Card;
        private static readonly Color Gold = MirageMenuPalette.Gold;
        private static readonly Color Chalk = MirageMenuPalette.Paper;
        private static readonly Color Muted = MirageMenuPalette.Quiet;
        private static readonly Color Teal = MirageMenuPalette.Teal;

        private RectTransform root, nav, footer;
        private Text brand, sub, sceneTag, heroName, heroMeta;
        private RectTransform hero, heroArt, heroBand, heroAccent;
        private GameManager game;
        private MainMenuController controller;
        private MapDefinition capturedMap;
        private RenderTexture arenaCapture;
        private Camera captureCamera;
        private bool capturePending;
        private float captureReadyAt;
        private float nextHeroUpdate;
        private Button[] tabs;
        private RectTransform[] pages;
        private Vector2[] pageSizes;
        private CanvasGroup[] fades;
        private Rect lastRect;
        private int activePage = -1;
        private RectTransform operationHeader, operationBar;
        private Text operationTitle, operationSub, operationHint;
        private Button featuredButton, collectionButton;
        private Image navActiveGlow;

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
                    if (menu.pauseMenuRoot != null && menu.pauseMenuRoot.GetComponent<MiragePauseDesign>() == null)
                        menu.pauseMenuRoot.AddComponent<MiragePauseDesign>().Setup(menu);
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
            controller = menu;
            root = transform as RectTransform;
            nav = transform.Find("TopNavBar") as RectTransform;
            footer = transform.Find("BottomStatusBar") as RectTransform;
            if (root == null || nav == null) { enabled = false; return; }

            game = FindFirstObjectByType<GameManager>();
            MirageCosmeticsPanel.Install(menu);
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
                fades[i] = page.GetComponent<CanvasGroup>();
                if (fades[i] == null) fades[i] = page.gameObject.AddComponent<CanvasGroup>();

                foreach (var label in page.GetComponentsInChildren<Text>(true))
                    label.raycastTarget = false;
                foreach (var button in page.GetComponentsInChildren<Button>(true))
                    ButtonStyle(button, null, Tile);
            }

            Paint(root, new Color32(5, 10, 16, 118));
            Paint(nav, new Color32(9, 14, 21, 246));
            Paint(nav.Find("TopAmberLine"), Gold);
            Paint(nav.Find("LogoAccent"), Gold);
            navActiveGlow = MirageMenuPalette.ImageAt(nav, "NavActiveGlow", new Color32(255, 176, 72, 22), 10, 150, 220, 70);
            brand = Label(nav, "BrandTitle", "MIRAGE", 44, Chalk);
            if (brand != null) { brand.fontStyle = FontStyle.Bold; brand.resizeTextForBestFit = true; brand.resizeTextMinSize = 24; brand.resizeTextMaxSize = 44; }
            sub = Label(nav, "BrandSub", "CENTRO DE OPERAÇÕES", 12, Gold);
            if (sub != null) sub.fontStyle = FontStyle.Bold;

            operationHeader = MirageMenuPalette.Box(root, "OperationHeader", new Color32(10, 16, 24, 232));
            MirageMenuPalette.AddOutline(operationHeader.gameObject, new Color32(92, 118, 148, 90), new Vector2(1, -1));
            operationBar = MirageMenuPalette.Box(operationHeader, "OperationAccent", Gold);
            var headerFont = brand != null ? brand.font : menu.playMapNameText?.font;
            operationSub = MirageMenuPalette.TextAt(operationHeader, "OperationEyebrow", headerFont,
                "ATUALIZAÇÃO DE CONTEÚDO   /   OPERAÇÃO ATIVA", 12, Gold, 28, 14, 900, 22);
            operationSub.fontStyle = FontStyle.Bold;
            operationTitle = MirageMenuPalette.TextAt(operationHeader, "OperationTitle", headerFont,
                "OPERAÇÃO REATOR", 32, Chalk, 28, 36, 900, 42);
            operationTitle.fontStyle = FontStyle.Bold;
            operationTitle.resizeTextForBestFit = true;
            operationTitle.resizeTextMinSize = 18;
            operationTitle.resizeTextMaxSize = 32;
            operationHint = MirageMenuPalette.TextAt(operationHeader, "OperationHint", headerFont,
                "NOVAS FACAS  •  8 ACABAMENTOS  •  ARENA NUCLEAR", 12, Muted, 28, 78, 900, 20);

            var navNote = MirageMenuPalette.TextAt(nav, "OperationNavigationNote", headerFont,
                "STATUS DA OPERAÇÃO\n• 3 novas facas\n• 8 acabamentos originais\n• 1 instalação nuclear", 11, Muted, 26, 600, 190, 90);
            navNote.rectTransform.anchorMin = navNote.rectTransform.anchorMax = navNote.rectTransform.pivot = new Vector2(0, 0);
            navNote.rectTransform.anchoredPosition = new Vector2(26, 30);
            navNote.verticalOverflow = VerticalWrapMode.Overflow;

            if (footer != null)
            {
                Paint(footer, new Color32(9, 14, 21, 242));
                Paint(footer.Find("BottomTopLine"), new Color32(255, 176, 72, 110));
                Label(footer, "BottomHints", "MIRAGE UNITY  /  CAMPO DE OPERAÇÕES TÁTICO", 14, Muted);
                Label(footer, "BottomVersion", "BUILD LOCAL", 13, Gold);
            }
            Hide(transform, "FooterText");

            Transform side = transform.Find("NewsFeatureCard");
            if (side != null)
            {
                foreach (Transform child in side) child.gameObject.SetActive(false);
                hero = side as RectTransform;
                Paint(side, new Color32(12, 18, 26, 242));
                MirageMenuPalette.AddOutline(side.gameObject, new Color32(90, 120, 150, 100), new Vector2(1, -1));
                var art = new GameObject("ArenaArt", typeof(RectTransform), typeof(RawImage));
                art.transform.SetParent(side, false);
                var raw = art.GetComponent<RawImage>();
                raw.texture = Resources.Load<Texture2D>("MirageMenuBackdrop");
                raw.enabled = raw.texture != null;
                raw.raycastTarget = false;
                heroArt = (RectTransform)art.transform;
                heroBand = MirageMenuPalette.Box(side, "ArenaCaptionBand", new Color32(8, 13, 20, 236));
                heroAccent = MirageMenuPalette.Box(side, "ArenaAccent", Gold);
                var font = brand != null ? brand.font : menu.playMapNameText?.font;
                sceneTag = MirageMenuPalette.TextAt(side, "LiveMapLabel", font, "MAPA SELECIONADO", 13, Gold, 24, 306, 420, 24);
                sceneTag.fontStyle = FontStyle.Bold;
                heroName = MirageMenuPalette.TextAt(side, "LiveMapName", font, "MIRAGE", 38, Chalk, 24, 334, 420, 48);
                heroName.fontStyle = FontStyle.Bold;
                heroName.resizeTextForBestFit = true;
                heroName.resizeTextMinSize = 18;
                heroName.resizeTextMaxSize = 38;
                heroMeta = MirageMenuPalette.TextAt(side, "LiveMapMeta", font, "CAPTURA AO VIVO DA ARENA", 12, Muted, 24, 382, 420, 22);
                featuredButton = ActionButton(side, "FeaturedReactor", "EXPLORAR REATOR", font,
                    () => controller.PreviewArena(MirageReactorMap.MapId));
                collectionButton = ActionButton(side, "OpenCollection", "FACAS & CAIXAS", font,
                    () => controller.tabSkinsBtn?.onClick.Invoke());
            }

            string[] keys = { "01  /  OPERAÇÕES", "02  /  SALAS ONLINE", "03  /  COLEÇÃO", "04  /  AJUSTES", "05  /  CONTROLES" };
            for (int i = 0; i < tabs.Length; i++) ButtonStyle(tabs[i], keys[i], Tile);

            Label(pages[0], "PlayHeader", "JOGAR", 40, Chalk);
            Label(pages[0], "PlaySub", "PARTIDA LOCAL  /  BOTS OU TREINO", 15, Gold);
            Label(pages[0], "DiffLabel", "DIFICULDADE DOS BOTS", 14, Muted);
            Paint(pages[0]?.Find("MapCard"), new Color32(10, 16, 24, 255));
            MirageMenuPalette.Style(menu.startMatchBtn, "INICIAR PARTIDA", Gold, Ink);
            MirageMenuPalette.Style(menu.trainingArenaBtn, "ARENA DE TREINO", new Color32(32, 44, 58, 255), Chalk);
            ButtonStyle(menu.quitGameBtn, "SAIR DO JOGO", new Color32(58, 28, 34, 255));

            Label(pages[1], "OnlineHeader", "JOGAR ONLINE", 34, Chalk);
            Label(pages[1], "OnlineTip", "Crie uma sala ou entre com o código de um amigo.", 16, Muted);
            Label(pages[1], "LblName", "APELIDO NA SALA", 13, Gold);
            Label(pages[1], "LblOnlineMap", "MAPA DA SUA SALA", 13, Gold);
            Label(pages[1], "LblRoomCode", "SEU CÓDIGO DE CONVITE", 13, Gold);
            Label(pages[1], "LblJoinCode", "CÓDIGO DA SALA DO AMIGO", 13, Gold);
            ButtonStyle(menu.hostOnlineBtn, "CRIAR SALA", new Color32(34, 84, 70, 255));
            ButtonStyle(menu.joinOnlineBtn, "ENTRAR COM CÓDIGO", new Color32(126, 82, 28, 255));

            Label(pages[2], "SkinsHeader", "COLEÇÃO & EQUIPAMENTO", 34, Chalk);
            Label(pages[3], "SetHeader", "AJUSTES", 34, Chalk);
            Label(pages[3], "ColVideoHdr", "VÍDEO, ÁUDIO E JOGO", 18, Gold);
            Label(pages[3], "ColChHdr", "EDITOR DE MIRA", 18, Teal);
            Label(pages[4], "CtrlHeader", "CONTROLES", 34, Chalk);
            Layout();
        }

        private void LateUpdate()
        {
            if (root == null || pages == null) return;
            if (root.rect != lastRect) Layout();
            if (capturePending && Time.unscaledTime >= captureReadyAt && captureCamera != null)
                captureCamera.enabled = false;
            if (heroName != null && Time.unscaledTime >= nextHeroUpdate)
            {
                nextHeroUpdate = Time.unscaledTime + .25f;
                var map = game?.ActiveMap;
                heroName.text = (map?.displayName ?? "MIRAGE").ToUpperInvariant();
                if (heroMeta != null)
                    heroMeta.text = map != null && map.mapId == MirageReactorMap.MapId ? "ARENA ESPECIAL  /  OBJETIVOS EM DOIS ANDARES" : "CAPTURA AO VIVO DA ARENA";
                PresentArenaCapture(map);
            }

            int next = -1;
            for (int i = 0; i < pages.Length; i++)
                if (pages[i] != null && pages[i].gameObject.activeInHierarchy) { next = i; break; }
            if (next != activePage)
            {
                ResetFade();
                activePage = next;
                for (int i = 0; i < tabs.Length; i++)
                    MirageMenuPalette.Style(tabs[i], null, i == next ? Gold : new Color32(24, 34, 46, 255), i == next ? Ink : Chalk);
                Layout();
                if (activePage >= 0 && fades[activePage] != null) fades[activePage].alpha = 0.72f;
            }
            if (activePage >= 0 && fades[activePage] != null && fades[activePage].alpha < 1f)
                fades[activePage].alpha = Mathf.MoveTowards(fades[activePage].alpha, 1f, Time.unscaledDeltaTime * 2.4f);
        }

        private void PresentArenaCapture(MapDefinition map)
        {
            bool wants = controller != null && (controller.IsMapCatalogOpen || (hero != null &&
                hero.gameObject.activeInHierarchy && (activePage == 0 || activePage == 1)));
            if (!wants || map == null || controller.menuCamera == null ||
                !controller.menuCamera.gameObject.activeInHierarchy) return;
            if (capturePending)
            {
                if (Time.unscaledTime < captureReadyAt) return;
                captureCamera.enabled = false;
                capturePending = false;
                if (capturedMap != map) capturedMap = null;
            }
            if (capturedMap != map)
            {
                if (arenaCapture == null)
                {
                    arenaCapture = new RenderTexture(640, 360, 16) { name = "ArenaPreviewCapture", useMipMap = false };
                    if (!arenaCapture.Create()) { Destroy(arenaCapture); arenaCapture = null; return; }
                }
                if (captureCamera == null)
                {
                    var cameraNode = new GameObject("ArenaPreviewCamera", typeof(Camera));
                    cameraNode.transform.SetParent(transform, false);
                    captureCamera = cameraNode.GetComponent<Camera>();
                }
                captureCamera.CopyFrom(controller.menuCamera);
                captureCamera.targetTexture = arenaCapture;
                captureCamera.rect = new Rect(0, 0, 1, 1);
                captureCamera.depth = -100f;
                captureCamera.depthTextureMode = DepthTextureMode.None;
                captureCamera.allowMSAA = false;
                captureCamera.useOcclusionCulling = false;
                var pivot = map.menuCamCenter;
                captureCamera.transform.position = pivot + new Vector3(map.menuCamRadius * .73f,
                    map.menuCamHeight + 1.5f, map.menuCamRadius * -.69f);
                captureCamera.transform.LookAt(pivot);
                captureCamera.enabled = true;
                captureReadyAt = Time.unscaledTime + .03f;
                capturePending = true;
                capturedMap = map;
                controller.ShowArenaCapture(null);
                return;
            }
            controller.ShowArenaCapture(arenaCapture);
            if (heroArt != null && heroArt.TryGetComponent<RawImage>(out var raw))
            {
                raw.texture = arenaCapture;
                raw.enabled = arenaCapture != null;
                sceneTag.text = map.mapId == MirageReactorMap.MapId ? "NOVO   /   OBJETIVOS EM DOIS ANDARES" :
                    activePage == 1 ? "ARENA SELECIONADA   /   ONLINE" : "CAPTURA DA ARENA   /   LOCAL";
            }
        }

        private void OnDisable()
        {
            ResetFade();
            activePage = -1;
            if (captureCamera != null) captureCamera.enabled = false;
            if (capturePending) capturedMap = null;
            capturePending = false;
        }

        private void OnDestroy()
        {
            if (captureCamera != null) captureCamera.targetTexture = null;
            if (arenaCapture != null) { arenaCapture.Release(); Destroy(arenaCapture); }
        }

        private void ResetFade()
        {
            if (fades != null && activePage >= 0 && fades[activePage] != null) fades[activePage].alpha = 1f;
        }

        private void Layout()
        {
            lastRect = root.rect;
            float w = lastRect.width, h = lastRect.height;
            if (w < 1f || h < 1f) return;
            float navWidth = w < 1150 ? 206 : 246;
            nav.anchorMin = new Vector2(0, 0); nav.anchorMax = new Vector2(0, 1); nav.pivot = new Vector2(0, 1);
            nav.offsetMin = new Vector2(0, 38); nav.offsetMax = new Vector2(navWidth, 0);
            if (brand != null) MirageMenuPalette.Position(brand.rectTransform, 30, 38, navWidth - 56, 56);
            if (sub != null) MirageMenuPalette.Position(sub.rectTransform, 32, 96, navWidth - 56, 22);
            if (nav.Find("LogoAccent") is RectTransform accent)
                MirageMenuPalette.Position(accent, 14, 44, 4, 68);
            if (nav.Find("TopAmberLine") is RectTransform oldLine)
                MirageMenuPalette.Position(oldLine, navWidth - 1, 0, 1, h);
            for (int i = 0; i < tabs.Length; i++)
            {
                if (tabs[i] == null || !(tabs[i].transform is RectTransform button)) continue;
                MirageMenuPalette.Position(button, 20, 168 + i * 74, navWidth - 40, 58);
                var caption = tabs[i].GetComponentInChildren<Text>(true);
                if (caption != null) { caption.fontSize = 14; caption.fontStyle = FontStyle.Bold; caption.alignment = TextAnchor.MiddleLeft; caption.rectTransform.anchorMin = Vector2.zero; caption.rectTransform.anchorMax = Vector2.one; caption.rectTransform.offsetMin = new Vector2(16, 0); caption.rectTransform.offsetMax = new Vector2(-10, 0); }
            }
            if (navActiveGlow != null && activePage >= 0 && activePage < tabs.Length)
                MirageMenuPalette.Position(navActiveGlow.rectTransform, 12, 162 + activePage * 74, navWidth - 24, 70);

            float contentWidth = Mathf.Max(60, w - navWidth - 64);
            MirageMenuPalette.Position(operationHeader, navWidth + 32, 26, contentWidth, 96);
            MirageMenuPalette.Position(operationBar, 0, 0, 6, 96);
            MirageMenuPalette.Position(operationTitle.rectTransform, 28, 36, contentWidth - 56, 42);
            MirageMenuPalette.Position(operationSub.rectTransform, 28, 14, contentWidth - 56, 22);
            if (operationHint != null) MirageMenuPalette.Position(operationHint.rectTransform, 28, 78, contentWidth - 56, 20);

            bool showHero = contentWidth >= 1120 && h >= 710 && (activePage == 0 || activePage == 1);
            if (hero != null)
            {
                hero.gameObject.SetActive(showHero);
                if (showHero)
                {
                    float hw = Mathf.Min(620, contentWidth * .46f);
                    float ah = Mathf.Min(hw * .5625f, h - 380);
                    MirageMenuPalette.Position(hero, w - hw - 32, 152, hw, ah + 182);
                    MirageMenuPalette.Position(heroArt, 0, 0, hw, ah);
                    if (heroArt.TryGetComponent<RawImage>(out var cover))
                    {
                        float v = Mathf.Clamp01(ah * (16f / 9f) / hw);
                        cover.uvRect = new Rect(0, (1 - v) * .5f, 1, v);
                    }
                    MirageMenuPalette.Position(heroAccent, 0, ah - 2, hw, 3);
                    MirageMenuPalette.Position(heroBand, 0, ah, hw, 182);
                    MirageMenuPalette.Position(sceneTag.rectTransform, 24, ah + 18, hw - 48, 24);
                    MirageMenuPalette.Position(heroName.rectTransform, 24, ah + 46, hw - 48, 52);
                    if (heroMeta != null) MirageMenuPalette.Position(heroMeta.rectTransform, 24, ah + 96, hw - 48, 22);
                    MirageMenuPalette.Position(featuredButton.transform as RectTransform, 24, ah + 124, (hw - 60) * .5f, 44);
                    MirageMenuPalette.Position(collectionButton.transform as RectTransform, 36 + (hw - 60) * .5f, ah + 124, (hw - 60) * .5f, 44);
                    featuredButton.interactable = game != null && !game.IsOnlineMatch;
                }
            }

            for (int i = 0; i < pages.Length; i++)
            {
                var page = pages[i];
                var size = pageSizes[i];
                if (page == null || page.parent != root || size.x < 1 || size.y < 1) continue;
                float availableHeight = Mathf.Max(40f, h - 206f);
                float pageWidth = showHero ? contentWidth * .50f : contentWidth;
                float scale = Mathf.Min(1f, Mathf.Min(pageWidth / size.x, availableHeight / size.y));
                scale = Mathf.Max(0.05f, scale);
                page.anchorMin = page.anchorMax = page.pivot = new Vector2(0, 1);
                page.sizeDelta = size;
                page.localScale = new Vector3(scale, scale, 1);
                page.anchoredPosition = new Vector2(navWidth + 32, -148);
            }
        }

        private static Button ActionButton(Transform parent, string name, string title, Font font, UnityEngine.Events.UnityAction action)
        {
            var rect = MirageMenuPalette.Box(parent, name, new Color32(36, 48, 62, 255));
            rect.GetComponent<Image>().raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.onClick.AddListener(action);
            var label = MirageMenuPalette.TextAt(rect, "Caption", font, title, 13, Chalk, 6, 0, 240, 44, TextAnchor.MiddleCenter);
            label.fontStyle = FontStyle.Bold;
            label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(8, 0); label.rectTransform.offsetMax = new Vector2(-8, 0);
            MirageMenuPalette.Style(button, null, new Color32(36, 48, 62, 255), Chalk);
            return button;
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
            colors.highlightedColor = new Color32(255, 225, 170, 255);
            colors.selectedColor = new Color32(255, 206, 126, 255);
            colors.pressedColor = new Color32(210, 184, 145, 255);
            colors.fadeDuration = 0.10f;
            colors.colorMultiplier = 1f;
            button.colors = colors;
            var nav = button.navigation; nav.mode = Navigation.Mode.Automatic; button.navigation = nav;
            Text text = button.GetComponentInChildren<Text>(true);
            if (text == null) return;
            if (value != null) text.text = value;
            text.color = Chalk;
            text.raycastTarget = false;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 10;
            text.resizeTextMaxSize = Mathf.Max(14, text.fontSize);
            text.fontStyle = FontStyle.Bold;
        }
    }
}
