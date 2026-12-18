using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using CS2Prototype.Player;
using CS2Prototype.Weapons;

namespace CS2Prototype.UI
{
    /// <summary>
    /// In-match buy menu (CS2-style): categories, full catalog, equipment and grenades.
    /// Redesigned visuals with preserved public API/behavior.
    /// </summary>
    public class BuyMenuController : MonoBehaviour
    {
        [Header("UI References")]
        public GameObject panelRoot;
        public Text balanceText;
        public Text loadoutSummaryText;
        public Text statusText;

        public Button buyDeagleBtn;
        public Button buyM4a4Btn;
        public Button buyAk47Btn;
        public Button buyScoutBtn;
        public Button buyAwpBtn;
        public Button buyArmorBtn;
        public Button buyHelmetBtn;
        public Button buyFullArmorBtn;
        public Button closeBtn;

        private GameManager _gameManager;
        private PlayerMovement _playerMovement;
        private WeaponController _weaponController;
        private HealthSystem _playerHealth;
        private ProceduralAudio _audio;
        private MainMenuController _mainMenu;

        private Text _windowLabel;
        private Text _categoryTitle;
        private Text _categoryHint;
        private Text _detailTitle;
        private Text _detailPrice;
        private Text _detailDescription;
        private Text _budgetAfter;
        private Text _refundLabel;
        private Button _refundButton;
        private Button[] _categoryTabs;
        private Button[] _visibleCards;
        private CanvasGroup _shopFade;
        private Rect _shopViewport;
        private RectTransform _catalogRoot;
        private Font _catalogFont;
        private bool _hadCursor;
        private CursorLockMode _oldCursorLock;
        private bool _oldCursorVisible;
        private int _category;
        private float _nextRefresh;
        private WeaponDefinition _previewWeapon;
        private readonly Image[] _statBars = new Image[4];

        // Legacy inspector bindings kept for compatibility.
        private readonly WeaponId[] _extraWeapons =
        {
            WeaponId.AutoPistol, WeaponId.Revolver, WeaponId.SilencedPistol,
            WeaponId.SilencedSMG, WeaponId.Shotgun, WeaponId.LMG
        };
        private readonly string[] _extraKeys = { "9", "0", "U", "I", "O", "P" };

        private struct ShopEntry
        {
            public string key;
            public string label;
            public WeaponId weapon;
            public UtilityType utility;
            public bool isUtility;
            public bool isEquipment;
            public string equipmentId;

            public ShopEntry(string key, WeaponId w)
            {
                this.key = key;
                label = WeaponDatabase.GetDefinition(w).displayName;
                weapon = w;
                utility = UtilityType.Smoke;
                isUtility = false;
                isEquipment = false;
                equipmentId = null;
            }

            public ShopEntry(string key, string label, UtilityType utility)
            {
                this.key = key;
                this.label = label;
                weapon = WeaponId.Glock;
                this.utility = utility;
                isUtility = true;
                isEquipment = false;
                equipmentId = null;
            }

            public ShopEntry(string key, string label, string equipmentId)
            {
                this.key = key;
                this.label = label;
                weapon = WeaponId.Glock;
                utility = UtilityType.Smoke;
                isUtility = false;
                isEquipment = true;
                this.equipmentId = equipmentId;
            }
        }

        private static readonly ShopEntry[] PistolEntries =
        {
            new ShopEntry("1", WeaponId.Glock),
            new ShopEntry("2", WeaponId.SilencedPistol),
            new ShopEntry("3", WeaponId.AutoPistol),
            new ShopEntry("4", WeaponId.Deagle),
            new ShopEntry("5", WeaponId.Revolver),
        };

        private static readonly ShopEntry[] HeavyEntries =
        {
            new ShopEntry("1", WeaponId.SilencedSMG),
            new ShopEntry("2", WeaponId.Shotgun),
            new ShopEntry("3", WeaponId.LMG),
        };

        private static readonly ShopEntry[] RifleEntries =
        {
            new ShopEntry("1", WeaponId.AK47),
            new ShopEntry("2", WeaponId.M4A4),
        };

        private static readonly ShopEntry[] SniperEntries =
        {
            new ShopEntry("1", WeaponId.Scout),
            new ShopEntry("2", WeaponId.AWP),
        };

        private static readonly ShopEntry[] GearEntries =
        {
            new ShopEntry("6", "COLETE", "armor"),
            new ShopEntry("7", "CAPACETE", "helmet"),
            new ShopEntry("8", "COLETE + CAPACETE", "full"),
            new ShopEntry("K", "KIT DEFUSE (CT)", "kit"),
            new ShopEntry("Z", "SMOKE", UtilityType.Smoke),
            new ShopEntry("X", "FLASHBANG", UtilityType.Flash),
            new ShopEntry("C", "HE GRENADE", UtilityType.HE),
            new ShopEntry("V", "MOLOTOV / INC", UtilityType.Molotov),
        };

        private static readonly string[] CategoryNames =
        {
            "PISTOLAS",
            "PESADAS / SMG",
            "RIFLES",
            "SNIPERS",
            "EQUIP / GRANADAS"
        };

        private static readonly string[] CategorySubtitles =
        {
            "Armas secundárias para rounds eco e força.",
            "Controle de curta distância e poder de impacto.",
            "Rifles principais para rounds de compra.",
            "Precisão de longo alcance e alto risco.",
            "Proteção, kit e utilitários táticos."
        };

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        private void Start()
        {
            _gameManager = FindFirstObjectByType<GameManager>();
            _playerMovement = FindFirstObjectByType<PlayerMovement>();
            _weaponController = FindFirstObjectByType<WeaponController>();
            if (_playerMovement != null)
                _playerHealth = _playerMovement.GetComponent<HealthSystem>();
            _audio = FindFirstObjectByType<ProceduralAudio>();
            _mainMenu = FindFirstObjectByType<MainMenuController>();

            if (buyDeagleBtn != null) buyDeagleBtn.onClick.AddListener(() => TryBuyWeapon(WeaponId.Deagle));
            if (buyM4a4Btn != null) buyM4a4Btn.onClick.AddListener(() => TryBuyWeapon(WeaponId.M4A4));
            if (buyAk47Btn != null) buyAk47Btn.onClick.AddListener(() => TryBuyWeapon(WeaponId.AK47));
            if (buyScoutBtn != null) buyScoutBtn.onClick.AddListener(() => TryBuyWeapon(WeaponId.Scout));
            if (buyAwpBtn != null) buyAwpBtn.onClick.AddListener(() => TryBuyWeapon(WeaponId.AWP));
            if (buyArmorBtn != null) buyArmorBtn.onClick.AddListener(TryBuyBodyArmor);
            if (buyHelmetBtn != null) buyHelmetBtn.onClick.AddListener(TryBuyHelmet);
            if (buyFullArmorBtn != null) buyFullArmorBtn.onClick.AddListener(TryBuyFullArmor);
            if (closeBtn != null) closeBtn.onClick.AddListener(() => SetOpen(false));

            BuildCategoryControls();
            ApplyArsenalDesign();

            if (panelRoot != null)
                panelRoot.SetActive(false);
        }

        private void Update()
        {
            if (_mainMenu != null && _mainMenu.IsInMenuOrPaused)
                return;

            if (CrossPlatformInput.GetBuyMenuDown())
                SetOpen(!IsOpen);

            if (!IsOpen)
                return;

            FitArsenal();

            if (_shopFade != null && _shopFade.alpha < 1f)
                _shopFade.alpha = Mathf.MoveTowards(_shopFade.alpha, 1f, Time.unscaledDeltaTime * 4f);

            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 0.2f;
                RefreshUI();
            }

            HandleCategoryHotkeys();
            HandleItemHotkeys();
            HandleGlobalHotkeys();
        }

        private void HandleCategoryHotkeys()
        {
            if (Input.GetKeyDown(KeyCode.F1)) SetCategory(0);
            else if (Input.GetKeyDown(KeyCode.F2)) SetCategory(1);
            else if (Input.GetKeyDown(KeyCode.F3)) SetCategory(2);
            else if (Input.GetKeyDown(KeyCode.F4)) SetCategory(3);
            else if (Input.GetKeyDown(KeyCode.F5)) SetCategory(4);
        }

        private void HandleItemHotkeys()
        {
            if (Input.GetKeyDown(KeyCode.Alpha1)) BuyCategoryIndex(0);
            else if (Input.GetKeyDown(KeyCode.Alpha2)) BuyCategoryIndex(1);
            else if (Input.GetKeyDown(KeyCode.Alpha3)) BuyCategoryIndex(2);
            else if (Input.GetKeyDown(KeyCode.Alpha4)) BuyCategoryIndex(3);
            else if (Input.GetKeyDown(KeyCode.Alpha5)) BuyCategoryIndex(4);
            else if (Input.GetKeyDown(KeyCode.Alpha6)) BuyCategoryIndex(5);
            else if (Input.GetKeyDown(KeyCode.Alpha7)) BuyCategoryIndex(6);
            else if (Input.GetKeyDown(KeyCode.Alpha8)) BuyCategoryIndex(7);
        }

        private void HandleGlobalHotkeys()
        {
            if (Input.GetKeyDown(KeyCode.K)) TryBuyDefuseKit();
            if (Input.GetKeyDown(KeyCode.Z)) TryBuyUtility(UtilityType.Smoke);
            if (Input.GetKeyDown(KeyCode.X)) TryBuyUtility(UtilityType.Flash);
            if (Input.GetKeyDown(KeyCode.C)) TryBuyUtility(UtilityType.HE);
            if (Input.GetKeyDown(KeyCode.V)) TryBuyUtility(UtilityType.Molotov);
        }

        public void SetOpen(bool open)
        {
            if (panelRoot == null || panelRoot.activeSelf == open)
                return;

            panelRoot.SetActive(open);

            if (open)
            {
                _oldCursorLock = Cursor.lockState;
                _oldCursorVisible = Cursor.visible;
                _hadCursor = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                if (_shopFade != null)
                    _shopFade.alpha = 0.72f;
                if (EventSystem.current != null && _categoryTabs != null && _categoryTabs.Length > 0 && _categoryTabs[0] != null)
                    EventSystem.current.SetSelectedGameObject(_categoryTabs[0].gameObject);
            }
            else if (_hadCursor)
            {
                _hadCursor = false;
                if (_mainMenu == null || !_mainMenu.IsInMenuOrPaused)
                {
                    Cursor.lockState = _oldCursorLock;
                    Cursor.visible = _oldCursorVisible;
                }
                if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null &&
                    EventSystem.current.currentSelectedGameObject.transform.IsChildOf(panelRoot.transform))
                {
                    EventSystem.current.SetSelectedGameObject(null);
                }
            }

            _playerMovement?.SetInputEnabled(!open);
            _weaponController?.SetCanShoot(!open && (_gameManager == null || _gameManager.CanPlayerFire));

            if (open)
            {
                if (statusText != null)
                    statusText.text = "Escolha uma categoria, passe o mouse para ver detalhes e use os atalhos para comprar mais rápido.";
                _category = 0;
                ShowCategory();
                RefreshUI();
            }
        }

        public void RefreshUI()
        {
            if (_gameManager == null)
                return;

            int money = _gameManager.PlayerMoney;
            bool canBuy = _gameManager.CanBuyEquipment;
            float secs = _gameManager.BuySecondsRemaining;

            if (_windowLabel != null)
            {
                if (!canBuy)
                {
                    if (secs <= 0f && !_gameManager.IsFreeBuyModeSafe)
                        _windowLabel.text = "JANELA DE COMPRA FECHADA";
                    else if (!_gameManager.InBuyZone)
                        _windowLabel.text = "VOLTE PARA A ZONA DE COMPRA";
                    else
                        _windowLabel.text = "COMPRA INDISPONÍVEL";
                }
                else
                {
                    _windowLabel.text = float.IsPositiveInfinity(secs)
                        ? "COMPRA LIVRE"
                        : $"TEMPO DE COMPRA  {Mathf.CeilToInt(secs)}s";
                }
            }

            if (_refundButton != null)
                _refundButton.interactable = _gameManager.CanRefundLastPurchase;

            if (balanceText != null)
                balanceText.text = $"${money}";

            if (loadoutSummaryText != null)
            {
                string activeWeapon = _weaponController != null
                    ? _weaponController.ActiveWeaponDisplayName
                    : "Glock-18";

                string armorStatus = "SEM COLETE";
                if (_gameManager.PlayerArmor != null)
                {
                    ArmorSystem armor = _gameManager.PlayerArmor;
                    if (armor.HasBodyArmor && armor.HasHelmet)
                        armorStatus = $"COLETE {Mathf.CeilToInt(armor.BodyArmor)}% + CAPACETE {Mathf.CeilToInt(armor.HelmetArmor)}%";
                    else if (armor.HasBodyArmor)
                        armorStatus = $"COLETE {Mathf.CeilToInt(armor.BodyArmor)}%";
                    else if (armor.HasHelmet)
                        armorStatus = $"CAPACETE {Mathf.CeilToInt(armor.HelmetArmor)}%";
                }
                else if (_playerHealth != null && _playerHealth.CurrentArmor > 0f)
                {
                    armorStatus = $"COLETE {Mathf.RoundToInt(_playerHealth.CurrentArmor)}%";
                }

                string kit = _gameManager.HasDefuseKit ? "   |   KIT DEFUSE" : string.Empty;
                loadoutSummaryText.text = $"EQUIPADO: {activeWeapon}   |   {armorStatus}{kit}";
            }

            RefreshVisibleCards(canBuy, money);
            RefreshWeaponDetail();
        }

        private string BuyBlockedReason()
        {
            if (_gameManager == null)
                return "Jogo não iniciado.";
            if (!_gameManager.InBuyZone && !_gameManager.IsFreeBuyModeSafe)
                return "Você precisa estar na zona de compra (spawn).";
            if (_gameManager.BuySecondsRemaining <= 0f)
                return "A janela de compra acabou.";
            if (_gameManager.IsOnlineMatch && !_gameManager.CanBuyEquipment)
                return "Compra indisponível neste momento (online).";
            return "Compra indisponível no momento.";
        }

        private bool ValidateBuyWindow()
        {
            if (_gameManager == null)
                return false;
            if (_gameManager.CanBuyEquipment)
                return true;

            if (statusText != null)
                statusText.text = BuyBlockedReason();
            return false;
        }

        private void BuildCategoryControls()
        {
            if (panelRoot == null)
                return;

            Transform panel = panelRoot.transform;
            Font font = balanceText != null ? balanceText.font : null;
            Vector2 bottom = new Vector2(0.5f, 0f);

            _categoryTabs = new Button[CategoryNames.Length];
            for (int i = 0; i < CategoryNames.Length; i++)
            {
                int slot = i;
                Text label = MirageHudSettings.Button(panel, "ArsenalTab" + i, font, Vector2.zero, new Vector2(176f, 46f), () =>
                {
                    SetCategory(slot);
                }, bottom);
                label.text = $"F{i + 1}  {CategoryNames[i]}";
                _categoryTabs[i] = label.GetComponentInParent<Button>();
            }

            _refundLabel = MirageHudSettings.Button(panel, "BuyRefund", font, new Vector2(0f, 0f), new Vector2(228f, 44f), TryRefund, bottom);
            _refundLabel.text = "REEMBOLSAR COMPRA";
            _refundButton = _refundLabel.GetComponentInParent<Button>();
        }

        private void ApplyArsenalDesign()
        {
            if (panelRoot == null)
                return;

            Transform root = panelRoot.transform;
            Font font = balanceText != null ? balanceText.font : null;
            _catalogFont = font;

            MirageMenuPalette.ColorSurface(root, MirageMenuPalette.Panel);
            MirageMenuPalette.AddOutline(panelRoot, MirageMenuPalette.Line, new Vector2(1f, -1f));

            // Top accent + header
            MirageMenuPalette.ColorSurface(root.Find("BuyTopAmber"), MirageMenuPalette.Gold);

            Text eyebrow = MirageMenuPalette.TextAt(root, "ArsenalEyebrow", font, "ARSENAL / LOJA TÁTICA", 13, MirageMenuPalette.Gold, 28f, 18f, 500f, 22f);
            eyebrow.fontStyle = FontStyle.Bold;

            PlaceLabel(root.Find("BuyTitle")?.GetComponent<Text>(), 28f, 42f, 760f, 50f, 40, MirageMenuPalette.Paper, "COMPRE SEU LOADOUT");
            if (root.Find("BuyTitle")?.GetComponent<Text>() is Text title)
                title.fontStyle = FontStyle.Bold;

            // Balance chip
            RectTransform balanceChip = MirageMenuPalette.Box(root, "BalanceChip", MirageMenuPalette.CardAlt);
            MirageMenuPalette.Position(balanceChip, 900f, 24f, 214f, 62f);
            MirageMenuPalette.AddOutline(balanceChip.gameObject, MirageMenuPalette.Line, new Vector2(1f, -1f));
            Text balanceCaption = MirageMenuPalette.TextAt(balanceChip, "BalanceCaption", font, "SALDO", 11, MirageMenuPalette.Quiet, 14f, 10f, 100f, 16f);
            balanceCaption.fontStyle = FontStyle.Bold;
            if (balanceText != null)
            {
                balanceText.transform.SetParent(balanceChip, false);
                PlaceLabel(balanceText, 14f, 24f, 186f, 34f, 30, MirageMenuPalette.Teal);
                balanceText.alignment = TextAnchor.MiddleLeft;
            }

            if (_windowLabel == null)
                _windowLabel = MirageMenuPalette.TextAt(root, "BuyWindow", font, string.Empty, 14, MirageMenuPalette.Gold, 800f, 92f, 314f, 24f);
            else
                PlaceLabel(_windowLabel, 800f, 92f, 314f, 24f, 14, MirageMenuPalette.Gold);
            _windowLabel.alignment = TextAnchor.MiddleRight;

            if (loadoutSummaryText != null)
                PlaceLabel(loadoutSummaryText, 28f, 102f, 860f, 24f, 14, MirageMenuPalette.Quiet);

            RectTransform divider = MirageMenuPalette.Box(root, "BuyRule", MirageMenuPalette.Line);
            MirageMenuPalette.Position(divider, 28f, 136f, 1086f, 1f);

            // Hide legacy static cards (kept for inspector compatibility)
            HideLegacyCard(buyDeagleBtn);
            HideLegacyCard(buyM4a4Btn);
            HideLegacyCard(buyAk47Btn);
            HideLegacyCard(buyScoutBtn);
            HideLegacyCard(buyAwpBtn);
            HideLegacyCard(buyArmorBtn);
            HideLegacyCard(buyHelmetBtn);
            HideLegacyCard(buyFullArmorBtn);

            // Section labels
            Text leftLabel = MirageMenuPalette.TextAt(root, "CatLeft", font, "CATEGORIAS", 12, MirageMenuPalette.Gold, 28f, 152f, 170f, 20f);
            leftLabel.fontStyle = FontStyle.Bold;
            Text centerLabel = MirageMenuPalette.TextAt(root, "CatCenter", font, "CATÁLOGO", 12, MirageMenuPalette.Gold, 220f, 152f, 300f, 20f);
            centerLabel.fontStyle = FontStyle.Bold;
            Text rightLabel = MirageMenuPalette.TextAt(root, "CatRight", font, "DETALHES", 12, MirageMenuPalette.Gold, 842f, 152f, 260f, 20f);
            rightLabel.fontStyle = FontStyle.Bold;

            // Category rail
            for (int i = 0; i < _categoryTabs.Length; i++)
            {
                if (_categoryTabs[i] == null) continue;
                MirageMenuPalette.Position(_categoryTabs[i].transform as RectTransform, 28f, 180f + i * 62f, 176f, 52f);
                MirageMenuPalette.Style(_categoryTabs[i], $"F{i + 1}  {CategoryNames[i]}", MirageMenuPalette.Card, MirageMenuPalette.Paper);
            }

            _categoryHint = MirageMenuPalette.TextAt(root, "CategoryHint", font,
                "ATALHOS\n\nF1-F5 categorias\n1-8 item da categoria\nZ Smoke  X Flash\nC HE  V Molotov\nK Kit defuse\nB fecha compra\n\nTodas as armas e equipamentos\ndo jogo estão neste menu.",
                12, MirageMenuPalette.Quiet, 28f, 500f, 176f, 170f);
            _categoryHint.verticalOverflow = VerticalWrapMode.Overflow;

            // Category header above catalog
            _categoryTitle = MirageMenuPalette.TextAt(root, "CategoryTitle", font, string.Empty, 24, MirageMenuPalette.Paper, 220f, 176f, 560f, 32f);
            _categoryTitle.fontStyle = FontStyle.Bold;
            Text categorySubtitle = MirageMenuPalette.TextAt(root, "CategorySubtitle", font, string.Empty, 12, MirageMenuPalette.Quiet, 220f, 210f, 560f, 20f);
            categorySubtitle.name = "CategorySubtitle";

            // Catalog container
            Transform old = root.Find("DynamicCatalog");
            if (old != null)
                Destroy(old.gameObject);
            GameObject catalog = new GameObject("DynamicCatalog", typeof(RectTransform));
            catalog.transform.SetParent(root, false);
            _catalogRoot = (RectTransform)catalog.transform;
            _catalogRoot.anchorMin = new Vector2(0f, 1f);
            _catalogRoot.anchorMax = new Vector2(0f, 1f);
            _catalogRoot.pivot = new Vector2(0f, 1f);
            _catalogRoot.anchoredPosition = new Vector2(220f, -236f);
            _catalogRoot.sizeDelta = new Vector2(600f, 420f);

            BuildWeaponDetail(root, font);

            // Footer
            RectTransform footer = MirageMenuPalette.Box(root, "Footer", new Color(0f, 0f, 0f, 0.10f));
            MirageMenuPalette.Position(footer, 220f, 604f, 894f, 52f);

            if (closeBtn != null)
            {
                MirageMenuPalette.Position(closeBtn.transform as RectTransform, 28f, 610f, 176f, 44f);
                MirageMenuPalette.Style(closeBtn, "FECHAR  [B]", MirageMenuPalette.CardAlt, MirageMenuPalette.Paper);
            }

            if (_refundButton != null)
            {
                MirageMenuPalette.Position(_refundButton.transform as RectTransform, 886f, 610f, 228f, 44f);
                MirageMenuPalette.Style(_refundButton, "REEMBOLSAR COMPRA", MirageMenuPalette.CardAlt, MirageMenuPalette.Teal);
            }

            if (statusText != null)
            {
                statusText.transform.SetParent(root, false);
                PlaceLabel(statusText, 230f, 612f, 640f, 40f, 13, MirageMenuPalette.Quiet);
                statusText.alignment = TextAnchor.MiddleLeft;
                statusText.verticalOverflow = VerticalWrapMode.Truncate;
            }

            _shopFade = root.GetComponent<CanvasGroup>();
            if (_shopFade == null)
                _shopFade = root.gameObject.AddComponent<CanvasGroup>();

            FitArsenal();
            ShowCategory();
        }

        private static void HideLegacyCard(Button button)
        {
            if (button == null)
                return;
            button.gameObject.SetActive(false);
        }

        private ShopEntry[] EntriesForCategory(int category)
        {
            switch (category)
            {
                case 0: return PistolEntries;
                case 1: return HeavyEntries;
                case 2: return RifleEntries;
                case 3: return SniperEntries;
                default: return GearEntries;
            }
        }

        private void SetCategory(int category)
        {
            _category = Mathf.Clamp(category, 0, CategoryNames.Length - 1);
            ShowCategory();
            RefreshUI();
        }

        private void ShowCategory()
        {
            if (_categoryTabs == null)
                return;

            for (int i = 0; i < _categoryTabs.Length; i++)
            {
                bool active = i == _category;
                if (_categoryTabs[i] == null) continue;
                MirageMenuPalette.Style(_categoryTabs[i], $"F{i + 1}  {CategoryNames[i]}", active ? MirageMenuPalette.Gold : MirageMenuPalette.Card, active ? MirageMenuPalette.Ink : MirageMenuPalette.Paper);
            }

            if (_categoryTitle != null)
                _categoryTitle.text = CategoryNames[_category];

            Text subtitle = panelRoot != null ? panelRoot.transform.Find("CategorySubtitle")?.GetComponent<Text>() : null;
            if (subtitle != null)
                subtitle.text = CategorySubtitles[_category];

            RebuildVisibleCards();

            ShopEntry[] entries = EntriesForCategory(_category);
            if (entries.Length > 0)
                OnCardHover(entries[0]);
        }

        private void RebuildVisibleCards()
        {
            if (_catalogRoot == null)
                return;

            for (int i = _catalogRoot.childCount - 1; i >= 0; i--)
                Destroy(_catalogRoot.GetChild(i).gameObject);

            ShopEntry[] entries = EntriesForCategory(_category);
            _visibleCards = new Button[entries.Length];

            for (int i = 0; i < entries.Length; i++)
            {
                int col = i % 2;
                int row = i / 2;
                _visibleCards[i] = CreateCatalogCard(_catalogRoot, _catalogFont, $"Card_{_category}_{i}", entries[i], col, row);
            }
        }

        private Button CreateCatalogCard(RectTransform parent, Font font, string name, ShopEntry entry, int col, int row)
        {
            GameObject root = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            root.transform.SetParent(parent, false);

            RectTransform rt = (RectTransform)root.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(col * 306f, -row * 102f);
            rt.sizeDelta = new Vector2(292f, 92f);

            Image image = root.GetComponent<Image>();
            image.color = MirageMenuPalette.Card;

            Button button = root.GetComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.10f, 1.10f, 1.10f, 1f);
            colors.pressedColor = new Color(0.90f, 0.92f, 0.95f, 1f);
            colors.selectedColor = new Color(1.12f, 1.10f, 1.02f, 1f);
            colors.disabledColor = new Color(0.55f, 0.58f, 0.62f, 0.75f);
            colors.fadeDuration = 0.08f;
            colors.colorMultiplier = 1f;
            button.colors = colors;

            Image accent = MirageMenuPalette.ImageAt(rt, "Accent", MirageMenuPalette.Line, 0f, 0f, 5f, 92f);
            accent.rectTransform.anchorMin = new Vector2(0f, 0f);
            accent.rectTransform.anchorMax = new Vector2(0f, 1f);
            accent.rectTransform.pivot = new Vector2(0f, 0.5f);
            accent.rectTransform.anchoredPosition = Vector2.zero;
            accent.rectTransform.sizeDelta = new Vector2(5f, 0f);

            string title = BuildCardTitle(entry);
            string price = GetEntryPriceText(entry);
            string stats = GetEntryDescription(entry);

            Text keyLabel = MirageMenuPalette.TextAt(rt, "Key", font, entry.key, 11, MirageMenuPalette.Gold, 14f, 10f, 42f, 18f);
            keyLabel.fontStyle = FontStyle.Bold;

            Text titleLabel = MirageMenuPalette.TextAt(rt, "CardTitle", font, title, 18, MirageMenuPalette.Paper, 52f, 8f, 164f, 28f);
            titleLabel.fontStyle = FontStyle.Bold;
            titleLabel.verticalOverflow = VerticalWrapMode.Truncate;

            Text priceLabel = MirageMenuPalette.TextAt(rt, "CardPrice", font, price, 16, MirageMenuPalette.Teal, 180f, 10f, 96f, 24f);
            priceLabel.alignment = TextAnchor.MiddleRight;
            priceLabel.fontStyle = FontStyle.Bold;

            Text statsLabel = MirageMenuPalette.TextAt(rt, "CardStats", font, stats, 11, MirageMenuPalette.Quiet, 14f, 42f, 262f, 40f);
            statsLabel.verticalOverflow = VerticalWrapMode.Truncate;

            Text stateLabel = MirageMenuPalette.TextAt(rt, "CardState", font, string.Empty, 10, MirageMenuPalette.Quiet, 14f, 72f, 160f, 16f);
            stateLabel.fontStyle = FontStyle.Bold;

            ShopEntry captured = entry;
            button.onClick.AddListener(() => OnCardClicked(captured));

            BuyWeaponCard hover = root.AddComponent<BuyWeaponCard>();
            hover.Bind(() => OnCardHover(captured));

            return button;
        }

        private string BuildCardTitle(ShopEntry entry)
        {
            if (entry.isUtility)
                return entry.label;
            if (entry.isEquipment)
                return entry.label;
            return WeaponDatabase.GetDefinition(entry.weapon).displayName;
        }

        private string GetEntryPriceText(ShopEntry entry)
        {
            if (entry.isUtility)
                return "$" + (_gameManager != null ? _gameManager.UtilityPrice(entry.utility) : GameManager.UtilityPrice(entry.utility));
            if (entry.isEquipment)
                return GetEquipmentPriceText(entry.equipmentId);
            WeaponDefinition def = WeaponDatabase.GetDefinition(entry.weapon);
            return def.price > 0 ? "$" + def.price : "GRÁTIS";
        }

        private string GetEquipmentPriceText(string equipmentId)
        {
            switch (equipmentId)
            {
                case "armor":
                    return "$" + EconomyManager.BodyArmorPrice;
                case "helmet":
                    return "$" + EconomyManager.HelmetPrice;
                case "full":
                {
                    int full = 0;
                    bool hasBody = _gameManager != null && _gameManager.PlayerArmor?.NeedsBodyArmor == false;
                    bool hasHelmet = _gameManager != null && _gameManager.PlayerArmor?.NeedsHelmet == false;
                    if (!hasBody) full += EconomyManager.BodyArmorPrice;
                    if (!hasHelmet) full += EconomyManager.HelmetPrice;
                    return "$" + full;
                }
                case "kit":
                    return "$400";
                default:
                    return string.Empty;
            }
        }

        private string GetEquipmentDescription(string equipmentId)
        {
            switch (equipmentId)
            {
                case "armor":
                    return "Proteção corporal. Absorve parte do dano recebido.";
                case "helmet":
                    return "Capacete / proteção extra para a cabeça.";
                case "full":
                    return "Compra colete + capacete no melhor pacote disponível.";
                case "kit":
                    return "Defuse mais rápido (apenas CT).";
                default:
                    return string.Empty;
            }
        }

        private string GetUtilityDescription(UtilityType type)
        {
            switch (type)
            {
                case UtilityType.Smoke:
                    return "Bloqueia visão e corta linhas de tiro.";
                case UtilityType.Flash:
                    return "Cega inimigos que olham para a explosão.";
                case UtilityType.HE:
                    return "Granada explosiva de dano em área.";
                case UtilityType.Molotov:
                    return "Fogo em área para negar espaço / delay.";
                default:
                    return "Utilitário tático.";
            }
        }

        private string GetEntryDescription(ShopEntry entry)
        {
            if (entry.isUtility)
                return GetUtilityDescription(entry.utility);
            if (entry.isEquipment)
                return GetEquipmentDescription(entry.equipmentId);

            WeaponDefinition def = WeaponDatabase.GetDefinition(entry.weapon);
            return $"{def.baseDamage:0} dano  •  pente {def.magazineSize}  •  {def.fireRate:0.0}/s";
        }

        private void BuyCategoryIndex(int index)
        {
            ShopEntry[] entries = EntriesForCategory(_category);
            if (index < 0 || index >= entries.Length)
                return;
            OnCardClicked(entries[index]);
        }

        private void OnCardClicked(ShopEntry entry)
        {
            if (entry.isUtility)
            {
                TryBuyUtility(entry.utility);
                return;
            }

            if (entry.isEquipment)
            {
                switch (entry.equipmentId)
                {
                    case "armor": TryBuyBodyArmor(); break;
                    case "helmet": TryBuyHelmet(); break;
                    case "full": TryBuyFullArmor(); break;
                    case "kit": TryBuyDefuseKit(); break;
                }
                return;
            }

            TryBuyWeapon(entry.weapon);
        }

        private void OnCardHover(ShopEntry entry)
        {
            if (entry.isUtility)
            {
                ShowUtilityPreview(entry.utility);
                return;
            }

            if (entry.isEquipment)
            {
                ShowEquipmentPreview(entry.equipmentId, entry.label);
                return;
            }

            SelectWeaponPreview(entry.weapon);
        }

        private void BuildWeaponDetail(Transform root, Font font)
        {
            RectTransform panel = MirageMenuPalette.Box(root, "WeaponComparison", MirageMenuPalette.Ink);
            MirageMenuPalette.Position(panel, 842f, 180f, 272f, 420f);
            MirageMenuPalette.AddOutline(panel.gameObject, MirageMenuPalette.Line, new Vector2(1f, -1f));

            Text detailEyebrow = MirageMenuPalette.TextAt(panel, "DetailEyebrow", font, "PRÉVIA DO ITEM", 11, MirageMenuPalette.Gold, 18f, 14f, 220f, 18f);
            detailEyebrow.fontStyle = FontStyle.Bold;

            _detailTitle = MirageMenuPalette.TextAt(panel, "WeaponName", font, string.Empty, 28, MirageMenuPalette.Paper, 18f, 36f, 236f, 62f);
            _detailTitle.fontStyle = FontStyle.Bold;
            _detailTitle.verticalOverflow = VerticalWrapMode.Overflow;

            _detailPrice = MirageMenuPalette.TextAt(panel, "WeaponPrice", font, string.Empty, 24, MirageMenuPalette.Teal, 18f, 98f, 236f, 30f);
            _detailPrice.fontStyle = FontStyle.Bold;

            _detailDescription = MirageMenuPalette.TextAt(panel, "WeaponDetails", font, string.Empty, 13, MirageMenuPalette.Quiet, 18f, 136f, 236f, 150f);
            _detailDescription.verticalOverflow = VerticalWrapMode.Overflow;

            string[] labels = { "DANO", "CADÊNCIA", "MOBILIDADE", "PENETRAÇÃO" };
            for (int i = 0; i < labels.Length; i++)
            {
                Text label = MirageMenuPalette.TextAt(panel, "StatName" + i, font, labels[i], 10, MirageMenuPalette.Quiet, 18f, 292f + i * 28f, 236f, 14f);
                label.fontStyle = FontStyle.Bold;

                RectTransform track = MirageMenuPalette.Box(panel, "StatTrack" + i, MirageMenuPalette.Card);
                MirageMenuPalette.Position(track, 18f, 308f + i * 28f, 236f, 6f);

                RectTransform fill = MirageMenuPalette.Box(track, "Value", MirageMenuPalette.Teal);
                fill.anchorMin = new Vector2(0f, 0f);
                fill.anchorMax = new Vector2(0f, 1f);
                fill.pivot = new Vector2(0f, 0.5f);
                fill.anchoredPosition = Vector2.zero;
                fill.sizeDelta = new Vector2(0f, 0f);
                _statBars[i] = fill.GetComponent<Image>();
            }

            _budgetAfter = MirageMenuPalette.TextAt(panel, "BudgetAfter", font, string.Empty, 13, MirageMenuPalette.Gold, 18f, 392f, 236f, 20f);
            _budgetAfter.fontStyle = FontStyle.Bold;

            SelectWeaponPreview(WeaponId.AK47);
        }

        private void SelectWeaponPreview(WeaponId weaponId)
        {
            _previewWeapon = WeaponDatabase.GetDefinition(weaponId);
            RefreshWeaponDetail();
        }

        private void ShowUtilityPreview(UtilityType type)
        {
            _previewWeapon = null;
            if (_detailTitle == null)
                return;

            _detailTitle.text = LabelUtility(type).ToUpperInvariant();
            int price = _gameManager != null ? _gameManager.UtilityPrice(type) : GameManager.UtilityPrice(type);
            _detailPrice.text = "$" + price;
            _detailDescription.text = GetUtilityDescription(type) + "\n\nCompra e equipa no inventário de utilitários.\nUse M1 para arremesso longo e M2 para curto.";

            SetStatBars(0.15f, 0.25f, 0.80f, 0.10f);
            UpdateBudgetAfter(price);
        }

        private void ShowEquipmentPreview(string equipmentId, string label)
        {
            _previewWeapon = null;
            if (_detailTitle == null)
                return;

            _detailTitle.text = label;
            int price = GetEquipmentPriceValue(equipmentId);
            _detailPrice.text = "$" + price;
            _detailDescription.text = GetEquipmentDescription(equipmentId) + "\n\nEquipamento aplicado imediatamente ao comprar.";

            float protection = equipmentId == "kit" ? 0.25f : (equipmentId == "helmet" ? 0.45f : 0.75f);
            SetStatBars(protection, 0.10f, 0.95f, protection);
            UpdateBudgetAfter(price);
        }

        private int GetEquipmentPriceValue(string equipmentId)
        {
            switch (equipmentId)
            {
                case "armor":
                    return EconomyManager.BodyArmorPrice;
                case "helmet":
                    return EconomyManager.HelmetPrice;
                case "kit":
                    return 400;
                case "full":
                {
                    int full = 0;
                    bool hasBody = _gameManager != null && _gameManager.PlayerArmor?.NeedsBodyArmor == false;
                    bool hasHelmet = _gameManager != null && _gameManager.PlayerArmor?.NeedsHelmet == false;
                    if (!hasBody) full += EconomyManager.BodyArmorPrice;
                    if (!hasHelmet) full += EconomyManager.HelmetPrice;
                    return full;
                }
                default:
                    return 0;
            }
        }

        private void SetStatBars(float damage, float cadence, float mobility, float penetration)
        {
            float[] values = { damage, cadence, mobility, penetration };
            for (int i = 0; i < _statBars.Length; i++)
            {
                if (_statBars[i] == null)
                    continue;
                RectTransform rect = _statBars[i].rectTransform;
                rect.anchorMax = new Vector2(Mathf.Clamp01(values[i]), 1f);
                rect.sizeDelta = Vector2.zero;
            }
        }

        private void UpdateBudgetAfter(int price)
        {
            int money = _gameManager != null ? _gameManager.PlayerMoney : 0;
            int remaining = money - price;
            if (_budgetAfter == null)
                return;
            _budgetAfter.text = remaining >= 0 ? $"SALDO APÓS COMPRA: ${remaining}" : $"FALTAM ${-remaining}";
            _budgetAfter.color = remaining >= 0 ? MirageMenuPalette.Teal : MirageMenuPalette.Danger;
        }

        private void RefreshWeaponDetail()
        {
            if (_previewWeapon == null || _detailTitle == null)
                return;

            WeaponDefinition def = _previewWeapon;
            _detailTitle.text = def.displayName;
            _detailPrice.text = def.price > 0 ? "$" + def.price : "PADRÃO";

            string mode = def.hasScope ? "Com mira (scope)" : (def.isAutomatic ? "Automática" : "Semi-auto");
            string killProfile = def.baseDamage >= 100f ? "Potencial de 1 tiro letal" : (def.baseDamage >= 60f ? "Alto impacto por disparo" : "Foco em controle e cadência");
            _detailDescription.text =
                $"{mode}  •  {killProfile}\n" +
                $"Dano {def.baseDamage:0}   Penetração {Mathf.RoundToInt(def.armorPenetration * 100f)}%\n" +
                $"Cadência {def.fireRate:0.0}/s   Pente {def.magazineSize}/{def.maxReserveAmmo}\n" +
                $"Recarga {def.reloadTime:0.0}s   Alcance {def.range:0}m\n" +
                $"Mobilidade {Mathf.RoundToInt(def.moveSpeedMultiplier * 100f)}%";

            SetStatBars(
                def.baseDamage / 115f,
                def.fireRate / 16f,
                def.moveSpeedMultiplier / 1.14f,
                def.armorPenetration);

            UpdateBudgetAfter(def.price);
        }

        private void RefreshVisibleCards(bool canBuy, int money)
        {
            if (_visibleCards == null)
                return;

            ShopEntry[] entries = EntriesForCategory(_category);
            for (int i = 0; i < _visibleCards.Length && i < entries.Length; i++)
            {
                Button button = _visibleCards[i];
                ShopEntry entry = entries[i];
                if (button == null)
                    continue;

                bool owned = false;
                bool affordable = false;
                string state = string.Empty;

                if (entry.isUtility)
                {
                    int price = _gameManager != null ? _gameManager.UtilityPrice(entry.utility) : GameManager.UtilityPrice(entry.utility);
                    affordable = canBuy && money >= price;
                    state = affordable ? "DISPONÍVEL" : "SEM SALDO / BLOQUEADO";
                }
                else if (entry.isEquipment)
                {
                    EvaluateEquipmentState(entry.equipmentId, canBuy, money, out owned, out affordable, out state);
                }
                else
                {
                    WeaponDefinition def = WeaponDatabase.GetDefinition(entry.weapon);
                    owned = _weaponController != null && _weaponController.HasWeapon(entry.weapon);
                    affordable = canBuy && money >= def.price;
                    state = owned ? "EQUIPADA" : (affordable ? "DISPONÍVEL" : "SEM SALDO / BLOQUEADO");
                }

                ApplyCardState(button, entry, owned, affordable, state);
            }
        }

        private void EvaluateEquipmentState(string equipmentId, bool canBuy, int money, out bool owned, out bool affordable, out string state)
        {
            bool hasBody = _gameManager != null && _gameManager.PlayerArmor?.NeedsBodyArmor == false;
            bool hasHelmet = _gameManager != null && _gameManager.PlayerArmor?.NeedsHelmet == false;

            owned = false;
            affordable = false;
            state = string.Empty;

            switch (equipmentId)
            {
                case "armor":
                    owned = hasBody;
                    affordable = canBuy && !hasBody && money >= EconomyManager.BodyArmorPrice;
                    state = owned ? "EQUIPADO" : (affordable ? "DISPONÍVEL" : "INDISPONÍVEL");
                    return;
                case "helmet":
                    owned = hasHelmet;
                    affordable = canBuy && !hasHelmet && money >= EconomyManager.HelmetPrice;
                    state = owned ? "EQUIPADO" : (affordable ? "DISPONÍVEL" : "INDISPONÍVEL");
                    return;
                case "full":
                {
                    owned = hasBody && hasHelmet;
                    int fullPrice = 0;
                    if (!hasBody) fullPrice += EconomyManager.BodyArmorPrice;
                    if (!hasHelmet) fullPrice += EconomyManager.HelmetPrice;
                    affordable = canBuy && !owned && money >= fullPrice && fullPrice > 0;
                    state = owned ? "COMPLETO" : (affordable ? "DISPONÍVEL" : "INDISPONÍVEL");
                    return;
                }
                case "kit":
                    owned = _gameManager != null && _gameManager.HasDefuseKit;
                    affordable = canBuy && _gameManager != null && _gameManager.LocalPlayerTeam == "CT" && !owned && money >= 400;
                    if (owned) state = "EQUIPADO";
                    else if (_gameManager != null && _gameManager.LocalPlayerTeam != "CT") state = "APENAS CT";
                    else state = affordable ? "DISPONÍVEL" : "INDISPONÍVEL";
                    return;
                default:
                    state = string.Empty;
                    return;
            }
        }

        private void ApplyCardState(Button button, ShopEntry entry, bool owned, bool affordable, string state)
        {
            button.interactable = true;

            Image background = button.GetComponent<Image>();
            Image accent = button.transform.Find("Accent")?.GetComponent<Image>();
            Text priceLabel = button.transform.Find("CardPrice")?.GetComponent<Text>();
            Text stateLabel = button.transform.Find("CardState")?.GetComponent<Text>();
            Text titleLabel = button.transform.Find("CardTitle")?.GetComponent<Text>();

            Color bg = owned ? new Color(0.12f, 0.24f, 0.20f, 1f) : (affordable ? MirageMenuPalette.Card : new Color(0.24f, 0.17f, 0.17f, 0.96f));
            Color line = owned ? MirageMenuPalette.Teal : (affordable ? MirageMenuPalette.Gold : new Color(0.70f, 0.34f, 0.34f, 1f));
            Color priceColor = owned ? MirageMenuPalette.Teal : (affordable ? MirageMenuPalette.Teal : new Color(0.95f, 0.55f, 0.55f, 1f));

            if (background != null) background.color = bg;
            if (accent != null) accent.color = line;
            if (titleLabel != null) titleLabel.color = MirageMenuPalette.Paper;

            if (priceLabel != null)
            {
                if (owned && !entry.isUtility)
                    priceLabel.text = entry.isEquipment ? "OK" : "EQUIPADA";
                else
                    priceLabel.text = GetEntryPriceText(entry);
                priceLabel.color = priceColor;
            }

            if (stateLabel != null)
            {
                stateLabel.text = state;
                stateLabel.color = owned ? MirageMenuPalette.Teal : (affordable ? MirageMenuPalette.Quiet : new Color(0.95f, 0.62f, 0.62f, 1f));
            }
        }

        private void TryBuyWeapon(WeaponId id)
        {
            if (_gameManager == null || _weaponController == null || !ValidateBuyWindow())
                return;

            WeaponDefinition def = WeaponDatabase.GetDefinition(id);
            if (AlreadyOwns(id))
            {
                if (statusText != null)
                    statusText.text = $"Você já está com {def.displayName}.";
                return;
            }

            if (_gameManager.PlayerMoney < def.price)
            {
                if (statusText != null)
                    statusText.text = $"Dinheiro insuficiente para {def.displayName} (${def.price}).";
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                return;
            }

            if (_gameManager.TryBuyWeapon(id))
            {
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null)
                    statusText.text = $"Comprou {def.displayName} (-${def.price}).";
                SelectWeaponPreview(id);
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null)
                    statusText.text = $"Não foi possível comprar {def.displayName}. {BuyBlockedReason()}";
            }
        }

        private void TryBuyBodyArmor()
        {
            if (_gameManager == null || !ValidateBuyWindow())
                return;

            if (_gameManager.PlayerArmor?.NeedsBodyArmor == false)
            {
                if (statusText != null)
                    statusText.text = "Você já tem colete.";
                return;
            }

            if (_gameManager.BuyBodyArmor())
            {
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null)
                    statusText.text = $"Colete equipado (-${EconomyManager.BodyArmorPrice}).";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null)
                    statusText.text = $"Não foi possível comprar colete. {BuyBlockedReason()}";
            }
        }

        private void TryBuyHelmet()
        {
            if (_gameManager == null || !ValidateBuyWindow())
                return;

            if (_gameManager.PlayerArmor?.NeedsHelmet == false)
            {
                if (statusText != null)
                    statusText.text = "Você já tem capacete.";
                return;
            }

            if (_gameManager.BuyHelmet())
            {
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null)
                    statusText.text = $"Capacete equipado (-${EconomyManager.HelmetPrice}).";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null)
                    statusText.text = $"Não foi possível comprar capacete. {BuyBlockedReason()}";
            }
        }

        private void TryBuyFullArmor()
        {
            if (_gameManager == null || !ValidateBuyWindow())
                return;

            bool hasBody = _gameManager.PlayerArmor?.NeedsBodyArmor == false;
            bool hasHelmet = _gameManager.PlayerArmor?.NeedsHelmet == false;
            if (hasBody && hasHelmet)
            {
                if (statusText != null)
                    statusText.text = "Você já tem colete + capacete.";
                return;
            }

            int cost = 0;
            if (!hasBody) cost += EconomyManager.BodyArmorPrice;
            if (!hasHelmet) cost += EconomyManager.HelmetPrice;

            if (_gameManager.BuyFullArmor())
            {
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null)
                    statusText.text = $"Colete + capacete equipado (-${cost}).";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null)
                    statusText.text = $"Não foi possível comprar colete + capacete. {BuyBlockedReason()}";
            }
        }

        private void TryBuyDefuseKit()
        {
            if (!ValidateBuyWindow() || _gameManager == null)
                return;

            bool bought = _gameManager.TryBuyDefuseKit();
            RefreshUI();
            if (statusText != null)
            {
                statusText.text = bought
                    ? "Kit de defuse comprado (-$400)."
                    : (_gameManager.HasDefuseKit ? "Você já tem kit." : "Kit indisponível (apenas CT / sem dinheiro / janela fechada).");
            }
        }

        private void TryBuyUtility(UtilityType type)
        {
            if (_gameManager == null || !ValidateBuyWindow())
                return;

            int price = GameManager.UtilityPrice(type);
            if (_gameManager.PlayerMoney < price)
            {
                if (statusText != null)
                    statusText.text = $"Dinheiro insuficiente para {LabelUtility(type)} (${price}).";
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                return;
            }

            if (_gameManager.TryBuyUtility(type))
            {
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null)
                    statusText.text = $"{LabelUtility(type)} comprada (-${price}).";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null)
                    statusText.text = $"Não foi possível comprar {LabelUtility(type)}. {BuyBlockedReason()}";
            }
        }

        private bool AlreadyOwns(WeaponId id)
        {
            return _weaponController != null && _weaponController.HasWeapon(id);
        }

        private void TryRefund()
        {
            if (_gameManager == null)
                return;

            if (_gameManager.TryRefundLastPurchase(out int amount))
            {
                _audio?.PlaySound(SoundType.BuySuccess, 0.7f);
                if (statusText != null)
                    statusText.text = $"Compra reembolsada (+${amount}).";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.5f);
                if (statusText != null)
                    statusText.text = "Nada para reembolsar (ou janela/estado inválido).";
            }
        }

        private static string LabelUtility(UtilityType type)
        {
            switch (type)
            {
                case UtilityType.Smoke: return "Smoke";
                case UtilityType.Flash: return "Flashbang";
                case UtilityType.HE: return "HE Grenade";
                case UtilityType.Molotov: return "Molotov";
                default: return type.ToString();
            }
        }

        private static void PlaceLabel(Text label, float x, float y, float w, float h, int fontSize, Color color, string caption = null)
        {
            if (label == null)
                return;
            MirageMenuPalette.Position(label.rectTransform, x, y, w, h);
            label.color = color;
            label.fontSize = fontSize;
            label.raycastTarget = false;
            if (caption != null)
                label.text = caption;
        }

        private void FitArsenal()
        {
            if (!(panelRoot?.transform is RectTransform rect) || !(rect.parent is RectTransform parent))
                return;

            Rect viewport = parent.rect;
            if (viewport == _shopViewport || viewport.width < 1f || viewport.height < 1f)
                return;

            _shopViewport = viewport;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(1142f, 682f);

            float scale = Mathf.Clamp(Mathf.Min((viewport.width - 34f) / 1142f, (viewport.height - 34f) / 682f), 0.05f, 1f);
            rect.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
