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
        private Text _windowLabel, _refundLabel;
        private Button[] _categoryTabs;
        private CanvasGroup _shopFade;
        private Rect _shopViewport;
        private bool _hadCursor;
        private CursorLockMode _oldCursorLock;
        private bool _oldCursorVisible;
        private Button _refundButton, _armorPageBody;
        private Button[] _baseCards, _extraCards;
        private Button[] _visibleCards;
        private int _category;
        private float _nextRefresh;
        private Text _detailTitle, _detailPrice, _detailDescription, _budgetAfter;
        private WeaponDefinition _previewWeapon;
        private readonly Image[] _statBars = new Image[4];
        // Mantidos por compatibilidade (bindings antigos), mas a UI usa catálogo completo.
        private readonly WeaponId[] _extraWeapons = { WeaponId.AutoPistol, WeaponId.Revolver, WeaponId.SilencedPistol,
            WeaponId.SilencedSMG, WeaponId.Shotgun, WeaponId.LMG };
        private readonly string[] _extraKeys = { "9", "0", "U", "I", "O", "P" };
        private Button[] _grenadeCards;

        private struct ShopEntry
        {
            public string key;
            public string label;
            public WeaponId weapon;
            public UtilityType utility;
            public bool isUtility;
            public bool isEquipment;
            public string equipmentId; // armor/helmet/full/kit
            public ShopEntry(string key, WeaponId w) { this.key = key; label = WeaponDatabase.GetDefinition(w).displayName; weapon = w; utility = UtilityType.Smoke; isUtility = false; isEquipment = false; equipmentId = null; }
            public ShopEntry(string key, string label, UtilityType u) { this.key = key; this.label = label; weapon = WeaponId.Glock; utility = u; isUtility = true; isEquipment = false; equipmentId = null; }
            public ShopEntry(string key, string label, string equipmentId) { this.key = key; this.label = label; weapon = WeaponId.Glock; utility = UtilityType.Smoke; isUtility = false; isEquipment = true; this.equipmentId = equipmentId; }
        }

        private static readonly ShopEntry[] PistolEntries = {
            new ShopEntry("1", WeaponId.Glock),
            new ShopEntry("2", WeaponId.SilencedPistol),
            new ShopEntry("3", WeaponId.AutoPistol),
            new ShopEntry("4", WeaponId.Deagle),
            new ShopEntry("5", WeaponId.Revolver),
        };
        private static readonly ShopEntry[] HeavyEntries = {
            new ShopEntry("1", WeaponId.SilencedSMG),
            new ShopEntry("2", WeaponId.Shotgun),
            new ShopEntry("3", WeaponId.LMG),
        };
        private static readonly ShopEntry[] RifleEntries = {
            new ShopEntry("1", WeaponId.AK47),
            new ShopEntry("2", WeaponId.M4A4),
        };
        private static readonly ShopEntry[] SniperEntries = {
            new ShopEntry("1", WeaponId.Scout),
            new ShopEntry("2", WeaponId.AWP),
        };
        private static readonly ShopEntry[] GearEntries = {
            new ShopEntry("6", "COLETE", "armor"),
            new ShopEntry("7", "CAPACETE", "helmet"),
            new ShopEntry("8", "COLETE + CAPACETE", "full"),
            new ShopEntry("K", "KIT DEFUSE (CT)", "kit"),
            new ShopEntry("Z", "SMOKE", UtilityType.Smoke),
            new ShopEntry("X", "FLASHBANG", UtilityType.Flash),
            new ShopEntry("C", "HE GRENADE", UtilityType.HE),
            new ShopEntry("V", "MOLOTOV/INC", UtilityType.Molotov),
        };

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        private void Start()
        {
            _gameManager = FindFirstObjectByType<GameManager>();
            _playerMovement = FindFirstObjectByType<PlayerMovement>();
            _weaponController = FindFirstObjectByType<WeaponController>();
            if (_playerMovement != null) _playerHealth = _playerMovement.GetComponent<HealthSystem>();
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
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        private void Update()
        {
            if (_mainMenu != null && _mainMenu.IsInMenuOrPaused) return;

            if (CrossPlatformInput.GetBuyMenuDown())
            {
                SetOpen(!IsOpen);
            }

            if (IsOpen)
            {
                FitArsenal();
                if (_shopFade != null && _shopFade.alpha < 1)
                    _shopFade.alpha = Mathf.MoveTowards(_shopFade.alpha, 1f, Time.unscaledDeltaTime * 3.5f);
                if (Time.unscaledTime >= _nextRefresh)
                {
                    _nextRefresh = Time.unscaledTime + .2f;
                    RefreshUI();
                }

                // Category quick-switch
                if (Input.GetKeyDown(KeyCode.F1)) { _category = 0; ShowCategory(); }
                else if (Input.GetKeyDown(KeyCode.F2)) { _category = 1; ShowCategory(); }
                else if (Input.GetKeyDown(KeyCode.F3)) { _category = 2; ShowCategory(); }
                else if (Input.GetKeyDown(KeyCode.F4)) { _category = 3; ShowCategory(); }
                else if (Input.GetKeyDown(KeyCode.F5)) { _category = 4; ShowCategory(); }

                // Item hotkeys (1-5) for current category
                if (Input.GetKeyDown(KeyCode.Alpha1)) BuyCategoryIndex(0);
                else if (Input.GetKeyDown(KeyCode.Alpha2)) BuyCategoryIndex(1);
                else if (Input.GetKeyDown(KeyCode.Alpha3)) BuyCategoryIndex(2);
                else if (Input.GetKeyDown(KeyCode.Alpha4)) BuyCategoryIndex(3);
                else if (Input.GetKeyDown(KeyCode.Alpha5)) BuyCategoryIndex(4);
                else if (Input.GetKeyDown(KeyCode.Alpha6)) BuyCategoryIndex(5);
                else if (Input.GetKeyDown(KeyCode.Alpha7)) BuyCategoryIndex(6);
                else if (Input.GetKeyDown(KeyCode.Alpha8)) BuyCategoryIndex(7);

                // Global shortcuts (always work)
                if (Input.GetKeyDown(KeyCode.K)) TryBuyDefuseKit();
                if (Input.GetKeyDown(KeyCode.Z)) TryBuyUtility(UtilityType.Smoke);
                if (Input.GetKeyDown(KeyCode.X)) TryBuyUtility(UtilityType.Flash);
                if (Input.GetKeyDown(KeyCode.C)) TryBuyUtility(UtilityType.HE);
                if (Input.GetKeyDown(KeyCode.V)) TryBuyUtility(UtilityType.Molotov);
            }
        }

        public void SetOpen(bool open)
        {
            if (panelRoot == null || panelRoot.activeSelf == open) return;
            panelRoot.SetActive(open);
            if (open)
            {
                _oldCursorLock = Cursor.lockState;
                _oldCursorVisible = Cursor.visible;
                _hadCursor = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                if (_shopFade != null) _shopFade.alpha = .72f;
                if (EventSystem.current != null && _categoryTabs != null && _categoryTabs[0] != null)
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
                    EventSystem.current.SetSelectedGameObject(null);
            }

            _playerMovement?.SetInputEnabled(!open);
            _weaponController?.SetCanShoot(!open && (_gameManager == null || _gameManager.CanPlayerFire));

            if (open)
            {
                if (statusText != null) statusText.text = "Escolha uma arma ou equipamento. Use os atalhos dos cards.";
                _category = 0;
                ShowCategory();
                RefreshUI();
            }
        }

        public void RefreshUI()
        {
            if (_gameManager == null) return;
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
                        ? "COMPRA LIVRE" : $"JANELA DE COMPRA  {Mathf.CeilToInt(secs)}s";
                }
            }
            if (_refundButton != null) _refundButton.interactable = _gameManager.CanRefundLastPurchase;
            if (balanceText != null) balanceText.text = $"${money}";

            if (loadoutSummaryText != null)
            {
                string activeWep = _weaponController != null
                    ? _weaponController.ActiveWeaponDisplayName
                    : "Glock-18";
                string armorStatus = "SEM COLETE";
                if (_gameManager.PlayerArmor != null)
                {
                    var armor = _gameManager.PlayerArmor;
                    if (armor.HasBodyArmor && armor.HasHelmet)
                        armorStatus = $"COLETE {Mathf.CeilToInt(armor.BodyArmor)}% + CAPACETE {Mathf.CeilToInt(armor.HelmetArmor)}%";
                    else if (armor.HasBodyArmor) armorStatus = $"COLETE {Mathf.CeilToInt(armor.BodyArmor)}%";
                    else if (armor.HasHelmet) armorStatus = $"CAPACETE {Mathf.CeilToInt(armor.HelmetArmor)}%";
                }
                else if (_playerHealth != null && _playerHealth.CurrentArmor > 0f)
                {
                    armorStatus = $"COLETE: {Mathf.RoundToInt(_playerHealth.CurrentArmor)}%";
                }
                string kit = _gameManager.HasDefuseKit ? "   |   KIT DEFUSE" : "";
                loadoutSummaryText.text = $"EQUIPADO: {activeWep}   |   {armorStatus}{kit}";
            }

            RefreshVisibleCards(canBuy, money);
            RefreshWeaponDetail();
        }

        private string BuyBlockedReason()
        {
            if (_gameManager == null) return "Jogo não iniciado.";
            if (!_gameManager.InBuyZone && !_gameManager.IsFreeBuyModeSafe) return "Você precisa estar na zona de compra (spawn).";
            if (_gameManager.BuySecondsRemaining <= 0f) return "A janela de compra acabou.";
            if (_gameManager.IsOnlineMatch && !_gameManager.CanBuyEquipment) return "Compra indisponível neste momento (online).";
            return "Compra indisponível no momento.";
        }

        private bool ValidateBuyWindow()
        {
            if (_gameManager == null) return false;
            if (_gameManager.CanBuyEquipment) return true;
            if (statusText != null) statusText.text = BuyBlockedReason();
            return false;
        }


        private void BuildCategoryControls()
        {
            if (panelRoot == null) return;
            var panel = panelRoot.transform;
            Font font = balanceText != null ? balanceText.font : null;
            var bottom = new Vector2(.5f, 0);
            _categoryTabs = new Button[5];
            string[] tabs = { "PISTOLAS", "PESADAS / SMG", "RIFLES", "SNIPERS", "EQUIP / GRANADAS" };
            for (int i = 0; i < tabs.Length; i++)
            {
                int slot = i;
                var label = MirageHudSettings.Button(panel, "ArsenalTab" + i, font, Vector2.zero, new Vector2(170, 43),
                    () => { _category = slot; ShowCategory(); RefreshUI(); }, bottom);
                label.text = tabs[i];
                _categoryTabs[i] = label.GetComponentInParent<Button>();
            }
            _refundLabel = MirageHudSettings.Button(panel, "BuyRefund", font, new Vector2(280, 62),
                new Vector2(228, 42), TryRefund, bottom);
            _refundLabel.text = "REEMBOLSAR COMPRA";
            _refundButton = _refundLabel.GetComponentInParent<Button>();
            _windowLabel = MirageHudExtras.AddLabel(panel, "BuyWindow", font, 15,
                new Vector2(1, 1), new Vector2(-150, -74), new Vector2(280, 22), TextAnchor.MiddleRight);
            _windowLabel.color = new Color(.97f, .72f, .34f);

            // Legacy bindings kept for inspector refs; visuals rebuilt below.
            _extraCards = System.Array.Empty<Button>();
            _grenadeCards = System.Array.Empty<Button>();
            _baseCards = new[] { buyDeagleBtn, buyM4a4Btn, buyAk47Btn, buyScoutBtn, buyAwpBtn, buyArmorBtn };
        }

        private void ApplyArsenalDesign()
        {
            if (panelRoot == null) return;
            Transform root = panelRoot.transform;
            var font = balanceText != null ? balanceText.font : null;
            MirageMenuPalette.ColorSurface(root, MirageMenuPalette.Panel);
            MirageMenuPalette.ColorSurface(root.Find("BuyTopAmber"), MirageMenuPalette.Gold);
            MirageMenuPalette.TextAt(root, "ArsenalEyebrow", font, "ARSENAL / LOJA CS2", 13, MirageMenuPalette.Gold, 28, 20, 700, 22)
                .fontStyle = FontStyle.Bold;
            PlaceLabel(root.Find("BuyTitle")?.GetComponent<Text>(), 28, 48, 700, 52, 39, MirageMenuPalette.Paper, "COMPRE SEU LOADOUT");
            PlaceLabel(balanceText, 900, 35, 214, 48, 32, MirageMenuPalette.Teal);
            PlaceLabel(_windowLabel, 800, 86, 314, 26, 14, MirageMenuPalette.Gold);
            PlaceLabel(loadoutSummaryText, 28, 113, 1086, 24, 15, MirageMenuPalette.Quiet);
            var line = MirageMenuPalette.Box(root, "BuyRule", MirageMenuPalette.Line);
            MirageMenuPalette.Position(line, 28, 149, 1086, 1);

            // Hide old static cards/titles (we build dynamic catalog)
            HideLegacyCard(buyDeagleBtn); HideLegacyCard(buyM4a4Btn); HideLegacyCard(buyAk47Btn);
            HideLegacyCard(buyScoutBtn); HideLegacyCard(buyAwpBtn); HideLegacyCard(buyArmorBtn);
            HideLegacyCard(buyHelmetBtn); HideLegacyCard(buyFullArmorBtn);
            PlaceLabel(root.Find("CatLeft")?.GetComponent<Text>(), 220, 166, 330, 24, 12, MirageMenuPalette.Gold, "ARMAS");
            PlaceLabel(root.Find("CatRight")?.GetComponent<Text>(), 526, 166, 280, 24, 12, MirageMenuPalette.Gold, "DETALHES");

            for (int i = 0; i < _categoryTabs.Length; i++)
            {
                MirageMenuPalette.Position(_categoryTabs[i].transform as RectTransform, 28, 198 + i * 62, 170, 52);
                MirageMenuPalette.Style(_categoryTabs[i], null, MirageMenuPalette.Card, MirageMenuPalette.Paper);
            }

            BuildWeaponDetail(root, font);
            BuildDynamicCatalog(root, font);

            MirageMenuPalette.TextAt(root, "CategoryHint", font, "ATALHOS\n\n1-5 item da categoria\nZ/X/C/V granadas\nK kit defuse\nB fecha compra\n\nTodas as armas do jogo\nvisiveis por categoria.", 12,
                MirageMenuPalette.Quiet, 28, 520, 170, 140);
            MirageMenuPalette.Position(closeBtn?.transform as RectTransform, 28, 610, 240, 44);
            MirageMenuPalette.Style(closeBtn, "FECHAR  [B / ESC]", MirageMenuPalette.Card, MirageMenuPalette.Paper);
            MirageMenuPalette.Position(_refundButton?.transform as RectTransform, 842, 610, 272, 44);
            MirageMenuPalette.Style(_refundButton, "REEMBOLSAR COMPRA", MirageMenuPalette.Card, MirageMenuPalette.Teal);
            PlaceLabel(statusText, 288, 610, 530, 44, 14, MirageMenuPalette.Quiet);
            _shopFade = root.GetComponent<CanvasGroup>();
            if (_shopFade == null) _shopFade = root.gameObject.AddComponent<CanvasGroup>();
            FitArsenal();
            ShowCategory();
        }

        private static void HideLegacyCard(Button b)
        {
            if (b == null) return;
            b.gameObject.SetActive(false);
        }

        private void BuildDynamicCatalog(Transform root, Font font)
        {
            // Create a container for dynamic cards
            var old = root.Find("DynamicCatalog");
            if (old != null) Destroy(old.gameObject);
            var go = new GameObject("DynamicCatalog", typeof(RectTransform));
            go.transform.SetParent(root, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(220, -198);
            rt.sizeDelta = new Vector2(600, 400);
            _catalogRoot = rt;
            _catalogFont = font;
        }

        private RectTransform _catalogRoot;
        private Font _catalogFont;

        private ShopEntry[] EntriesForCategory(int cat)
        {
            switch (cat)
            {
                case 0: return PistolEntries;
                case 1: return HeavyEntries;
                case 2: return RifleEntries;
                case 3: return SniperEntries;
                default: return GearEntries;
            }
        }

        private void RebuildVisibleCards()
        {
            if (_catalogRoot == null) return;
            for (int i = _catalogRoot.childCount - 1; i >= 0; i--) Destroy(_catalogRoot.GetChild(i).gameObject);
            var entries = EntriesForCategory(_category);
            _visibleCards = new Button[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                int col = i % 2;
                int row = i / 2;
                var e = entries[i];
                var btn = CreateCatalogCard(_catalogRoot, _catalogFont, "Card_" + _category + "_" + i, e, col, row);
                _visibleCards[i] = btn;
            }
        }

        private Button CreateCatalogCard(RectTransform parent, Font font, string name, ShopEntry e, int col, int row)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            root.transform.SetParent(parent, false);
            var rt = (RectTransform)root.transform;
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(col * 306, -row * 102);
            rt.sizeDelta = new Vector2(292, 92);
            var img = root.GetComponent<Image>(); img.color = MirageMenuPalette.Card;
            var btn = root.GetComponent<Button>(); btn.targetGraphic = img;
            var colors = btn.colors; colors.highlightedColor = new Color(.24f,.34f,.46f,1f); colors.pressedColor = new Color(.16f,.22f,.30f,1f); colors.selectedColor = colors.highlightedColor; colors.disabledColor = new Color(.14f,.16f,.20f,.85f); btn.colors = colors;

            var accent = MirageMenuPalette.Box(rt, "Accent", MirageMenuPalette.Line);
            MirageMenuPalette.Position(accent, 0, 0, 5, 92);

            string title = $"[{e.key}] {e.label}";
            string price = "";
            string stats = "";
            if (e.isUtility)
            {
                price = "$" + _gameManager.UtilityPrice(e.utility);
                stats = UtilityDesc(e.utility);
            }
            else if (e.isEquipment)
            {
                price = EquipmentPriceText(e.equipmentId);
                stats = EquipmentDesc(e.equipmentId);
            }
            else
            {
                var def = WeaponDatabase.GetDefinition(e.weapon);
                price = def.price > 0 ? "$" + def.price : "GRÁTIS";
                stats = $"{def.baseDamage:0} dano  |  {def.magazineSize} munição  |  {def.fireRate:0.0}/s";
                title = $"[{e.key}] {def.displayName}";
            }

            var titleT = MirageMenuPalette.TextAt(rt, "CardTitle", font, title, 17, MirageMenuPalette.Paper, 14, 10, 260, 28);
            titleT.fontStyle = FontStyle.Bold;
            var priceT = MirageMenuPalette.TextAt(rt, "CardPrice", font, price, 16, MirageMenuPalette.Teal, 180, 58, 96, 24);
            priceT.alignment = TextAnchor.MiddleRight;
            MirageMenuPalette.TextAt(rt, "CardStats", font, stats, 11, MirageMenuPalette.Quiet, 14, 42, 260, 24);

            // Click
            ShopEntry captured = e;
            btn.onClick.AddListener(() => OnCardClicked(captured));

            // Hover preview
            var handler = root.AddComponent<BuyWeaponCard>();
            handler.Bind(() => OnCardHover(captured));

            return btn;
        }

        private string EquipmentPriceText(string id)
        {
            switch (id)
            {
                case "armor": return "$" + EconomyManager.BodyArmorPrice;
                case "helmet": return "$" + EconomyManager.HelmetPrice;
                case "full":
                    int full = 0;
                    bool hasBody = _gameManager != null && _gameManager.PlayerArmor?.NeedsBodyArmor == false;
                    bool hasHelmet = _gameManager != null && _gameManager.PlayerArmor?.NeedsHelmet == false;
                    if (!hasBody) full += EconomyManager.BodyArmorPrice;
                    if (!hasHelmet) full += EconomyManager.HelmetPrice;
                    return "$" + full;
                case "kit": return "$400";
                default: return "";
            }
        }
        private string EquipmentDesc(string id)
        {
            switch (id)
            {
                case "armor": return "Proteção corporal (sem capacete)";
                case "helmet": return "Capacete / upgrade de proteção";
                case "full": return "Compra colete + capacete";
                case "kit": return "Defuse mais rápido (CT)";
                default: return "";
            }
        }
        private string UtilityDesc(UtilityType t)
        {
            switch (t)
            {
                case UtilityType.Smoke: return "Bloqueia visão / execute";
                case UtilityType.Flash: return "Cega inimigos (2 max)";
                case UtilityType.HE: return "Dano em área";
                case UtilityType.Molotov: return "Fogo / área denial";
                default: return "Granada";
            }
        }

        private void BuyCategoryIndex(int index)
        {
            var entries = EntriesForCategory(_category);
            if (index < 0 || index >= entries.Length) return;
            OnCardClicked(entries[index]);
        }

        private void OnCardClicked(ShopEntry e)
        {
            if (e.isUtility) { TryBuyUtility(e.utility); return; }
            if (e.isEquipment)
            {
                switch (e.equipmentId)
                {
                    case "armor": TryBuyBodyArmor(); break;
                    case "helmet": TryBuyHelmet(); break;
                    case "full": TryBuyFullArmor(); break;
                    case "kit": TryBuyDefuseKit(); break;
                }
                return;
            }
            TryBuyWeapon(e.weapon);
        }

        private void OnCardHover(ShopEntry e)
        {
            if (e.isUtility)
            {
                ShowUtilityPreview(e.utility);
                return;
            }
            if (e.isEquipment)
            {
                ShowEquipmentPreview(e.equipmentId, e.label);
                return;
            }
            SelectWeaponPreview(e.weapon);
        }

        private void ShowUtilityPreview(UtilityType t)
        {
            _previewWeapon = null;
            if (_detailTitle == null) return;
            _detailTitle.text = t.ToString().ToUpperInvariant();
            _detailPrice.text = "$" + (_gameManager != null ? _gameManager.UtilityPrice(t) : 0);
            _detailDescription.text = UtilityDesc(t) + "\n\nCompra e equipa pela tecla.\nM1 joga longe / M2 joga perto.";
            for (int i = 0; i < _statBars.Length; i++) if (_statBars[i] != null) _statBars[i].rectTransform.sizeDelta = new Vector2(0, 5);
            int money = _gameManager != null ? _gameManager.PlayerMoney : 0;
            int price = _gameManager != null ? _gameManager.UtilityPrice(t) : 0;
            int remaining = money - price;
            _budgetAfter.text = remaining >= 0 ? $"SALDO APOS COMPRA: ${remaining}" : $"FALTAM ${-remaining}";
            _budgetAfter.color = remaining >= 0 ? MirageMenuPalette.Teal : MirageMenuPalette.Danger;
        }

        private void ShowEquipmentPreview(string id, string label)
        {
            _previewWeapon = null;
            if (_detailTitle == null) return;
            _detailTitle.text = label;
            int price = 0;
            if (id == "armor") price = EconomyManager.BodyArmorPrice;
            else if (id == "helmet") price = EconomyManager.HelmetPrice;
            else if (id == "kit") price = 400;
            else if (id == "full") { price = 0; bool hasBody = _gameManager != null && _gameManager.PlayerArmor?.NeedsBodyArmor == false; bool hasHelmet = _gameManager != null && _gameManager.PlayerArmor?.NeedsHelmet == false; if (!hasBody) price += EconomyManager.BodyArmorPrice; if (!hasHelmet) price += EconomyManager.HelmetPrice; }
            _detailPrice.text = "$" + price;
            _detailDescription.text = EquipmentDesc(id);
            for (int i = 0; i < _statBars.Length; i++) if (_statBars[i] != null) _statBars[i].rectTransform.sizeDelta = new Vector2(0, 5);
            int money = _gameManager != null ? _gameManager.PlayerMoney : 0;
            int remaining = money - price;
            _budgetAfter.text = remaining >= 0 ? $"SALDO APOS COMPRA: ${remaining}" : $"FALTAM ${-remaining}";
            _budgetAfter.color = remaining >= 0 ? MirageMenuPalette.Teal : MirageMenuPalette.Danger;
        }

        private static void LayoutCards(Button[] items) { /* legacy no-op; dynamic catalog used */ }

        private static void PlaceLabel(Text label, float x, float y, float w, float h, int fontSize, Color color, string caption = null)
        {
            if (label == null) return;
            MirageMenuPalette.Position(label.rectTransform, x, y, w, h);
            label.color = color;
            label.fontSize = fontSize;
            label.raycastTarget = false;
            if (caption != null) label.text = caption;
        }

        private void FitArsenal()
        {
            if (!(panelRoot?.transform is RectTransform rect) || !(rect.parent is RectTransform parent)) return;
            var viewport = parent.rect;
            if (viewport == _shopViewport || viewport.width < 1 || viewport.height < 1) return;
            _shopViewport = viewport;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(1142, 682);
            float scale = Mathf.Clamp(Mathf.Min((viewport.width - 34) / 1142f, (viewport.height - 34) / 682f), .05f, 1f);
            rect.localScale = new Vector3(scale, scale, 1);
        }

        private static Button ExtraCard(Transform panel, Font font, string name, int slot, string caption, UnityEngine.Events.UnityAction click)
        {
            var text = MirageHudSettings.Button(panel, name, font, new Vector2(slot < 3 ? -195 : 195, 72 - 90 * (slot % 3)),
                new Vector2(368, 78), click, new Vector2(.5f, .5f));
            text.text = caption;
            return text.GetComponentInParent<Button>();
        }

        private void BuildWeaponDetail(Transform root, Font font)
        {
            var panel = MirageMenuPalette.Box(root, "WeaponComparison", MirageMenuPalette.Ink);
            MirageMenuPalette.Position(panel, 842, 166, 272, 410);
            _detailTitle = MirageMenuPalette.TextAt(panel, "WeaponName", font, "", 25, MirageMenuPalette.Paper, 18, 18, 236, 54);
            _detailTitle.fontStyle = FontStyle.Bold;
            _detailPrice = MirageMenuPalette.TextAt(panel, "WeaponPrice", font, "", 22, MirageMenuPalette.Teal, 18, 78, 236, 34);
            _detailDescription = MirageMenuPalette.TextAt(panel, "WeaponDetails", font, "", 13, MirageMenuPalette.Quiet, 18, 120, 236, 150);
            string[] labels = { "DANO", "CADENCIA", "MOBILIDADE", "PENETRAÇÃO" };
            for (int i = 0; i < labels.Length; i++)
            {
                MirageMenuPalette.TextAt(panel, "StatName" + i, font, labels[i], 11, MirageMenuPalette.Quiet, 18, 282 + i * 28, 236, 16);
                var track = MirageMenuPalette.Box(panel, "StatTrack" + i, MirageMenuPalette.Card);
                MirageMenuPalette.Position(track, 18, 298 + i * 28, 236, 5);
                var fill = MirageMenuPalette.Box(track, "Value", MirageMenuPalette.Teal);
                _statBars[i] = fill.GetComponent<Image>();
                MirageMenuPalette.Position(fill, 0, 0, 236, 5);
            }
            _budgetAfter = MirageMenuPalette.TextAt(panel, "BudgetAfter", font, "", 13, MirageMenuPalette.Gold, 18, 390, 236, 18);
            SelectWeaponPreview(WeaponId.AK47);
        }

        private void BindPreview(Button button, WeaponId id, Font font) { /* dynamic cards handle preview */ }

        private void SelectWeaponPreview(WeaponId id)
        {
            _previewWeapon = WeaponDatabase.GetDefinition(id);
            RefreshWeaponDetail();
        }

        private void RefreshVisibleCards(bool canBuy, int money)
        {
            if (_visibleCards == null) return;
            var entries = EntriesForCategory(_category);
            for (int i = 0; i < _visibleCards.Length && i < entries.Length; i++)
            {
                var btn = _visibleCards[i];
                var e = entries[i];
                if (btn == null) continue;
                bool affordable = false;
                bool owned = false;
                string ownedLabel = "EQUIPADO";
                if (e.isUtility)
                {
                    affordable = canBuy && _gameManager != null && money >= _gameManager.UtilityPrice(e.utility);
                    var titleT = btn.transform.Find("CardTitle")?.GetComponent<Text>();
                    if (titleT != null) titleT.text = $"[{e.key}] {e.label}";
                }
                else if (e.isEquipment)
                {
                    bool hasBody = _gameManager?.PlayerArmor?.NeedsBodyArmor == false;
                    bool hasHelmet = _gameManager?.PlayerArmor?.NeedsHelmet == false;
                    if (e.equipmentId == "armor") { owned = hasBody; affordable = canBuy && money >= EconomyManager.BodyArmorPrice && !hasBody; }
                    else if (e.equipmentId == "helmet") { owned = hasHelmet; affordable = canBuy && money >= EconomyManager.HelmetPrice && !hasHelmet; }
                    else if (e.equipmentId == "full") { int full = 0; if (!hasBody) full += EconomyManager.BodyArmorPrice; if (!hasHelmet) full += EconomyManager.HelmetPrice; owned = hasBody && hasHelmet; affordable = canBuy && money >= full && full > 0; }
                    else if (e.equipmentId == "kit") { owned = _gameManager != null && _gameManager.HasDefuseKit; affordable = canBuy && _gameManager != null && _gameManager.LocalPlayerTeam == "CT" && !owned && money >= 400; }
                }
                else
                {
                    var def = WeaponDatabase.GetDefinition(e.weapon);
                    owned = _weaponController != null && _weaponController.HasWeapon(e.weapon);
                    affordable = canBuy && money >= def.price;
                }

                btn.interactable = true; // clickable to show feedback
                var img = btn.GetComponent<Image>();
                var accent = btn.transform.Find("Accent")?.GetComponent<Image>();
                if (img != null) img.color = owned ? new Color(.14f, .26f, .22f, 1f) : (affordable ? MirageMenuPalette.Card : new Color(.20f, .16f, .16f, .95f));
                if (accent != null) accent.color = owned ? MirageMenuPalette.Teal : (affordable ? MirageMenuPalette.Gold : new Color(.50f, .24f, .24f, 1f));
                var priceT = btn.transform.Find("CardPrice")?.GetComponent<Text>();
                if (priceT != null)
                {
                    if (e.isUtility)
                    {
                        priceT.text = "$" + (_gameManager != null ? _gameManager.UtilityPrice(e.utility) : 0);
                        priceT.color = affordable ? MirageMenuPalette.Teal : new Color(.9f, .45f, .45f, 1f);
                    }
                    else if (e.isEquipment)
                    {
                        priceT.text = owned ? "OK" : EquipmentPriceText(e.equipmentId);
                        priceT.color = owned ? MirageMenuPalette.Teal : (affordable ? MirageMenuPalette.Teal : new Color(.9f, .45f, .45f, 1f));
                    }
                    else
                    {
                        var def = WeaponDatabase.GetDefinition(e.weapon);
                        priceT.text = owned ? "EQUIPADO" : (def.price > 0 ? "$" + def.price : "GRÁTIS");
                        priceT.color = owned ? MirageMenuPalette.Teal : (affordable ? MirageMenuPalette.Teal : new Color(.9f, .45f, .45f, 1f));
                    }
                }
            }
        }

        private void RefreshWeaponDetail()
        {
            if (_previewWeapon == null || _detailTitle == null) return;
            var d = _previewWeapon;
            _detailTitle.text = d.displayName;
            _detailPrice.text = d.price > 0 ? "$" + d.price : "PADRÃO";
            string mode = d.hasScope ? "COM MIRA (SCOPE)" : d.isAutomatic ? "AUTOMÁTICA" : "SEMI-AUTO";
            string kill = d.baseDamage >= 100 ? "1 tiro letal" : d.baseDamage >= 60 ? "alto impacto" : "controle";
            _detailDescription.text =
                $"{mode}  |  {kill}\n" +
                $"Dano {d.baseDamage:0}  Pen {Mathf.RoundToInt(d.armorPenetration * 100f)}%  Cadência {d.fireRate:0.0}/s\n" +
                $"Pente {d.magazineSize}/{d.maxReserveAmmo}  Recarga {d.reloadTime:0.0}s  Alcance {d.range:0}m\n" +
                $"Mobilidade {Mathf.RoundToInt(d.moveSpeedMultiplier * 100f)}%";
            float[] values = { d.baseDamage / 115f, d.fireRate / 16f, d.moveSpeedMultiplier / 1.14f, d.armorPenetration };
            for (int i = 0; i < _statBars.Length; i++)
                if (_statBars[i] != null) _statBars[i].rectTransform.sizeDelta = new Vector2(236 * Mathf.Clamp01(values[i]), 5);
            int money = _gameManager != null ? _gameManager.PlayerMoney : 0;
            int remaining = money - d.price;
            _budgetAfter.text = remaining >= 0 ? $"SALDO APÓS COMPRA: ${remaining}" : $"FALTAM ${-remaining}";
            _budgetAfter.color = remaining >= 0 ? MirageMenuPalette.Teal : MirageMenuPalette.Danger;
        }

        private void ShowCategory()
        {
            if (_categoryTabs == null) return;
            for (int i = 0; i < _categoryTabs.Length; i++)
                MirageMenuPalette.Style(_categoryTabs[i], null, i == _category ? MirageMenuPalette.Gold : MirageMenuPalette.Card,
                    i == _category ? MirageMenuPalette.Ink : MirageMenuPalette.Paper);
            RebuildVisibleCards();
            RefreshUI();
        }
        private void TryBuyWeapon(WeaponId id)
        {
            if (_gameManager == null || _weaponController == null || !ValidateBuyWindow()) return;
            WeaponDefinition def = WeaponDatabase.GetDefinition(id);

            if (AlreadyOwns(id))
            {
                if (statusText != null) statusText.text = $"Você já está com {def.displayName}.";
                return;
            }

            if (_gameManager.PlayerMoney < def.price)
            {
                if (statusText != null) statusText.text = $"Dinheiro insuficiente para {def.displayName} (${def.price}).";
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                return;
            }

            if (_gameManager.TryBuyWeapon(id))
            {
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null) statusText.text = $"Comprou {def.displayName} (-${def.price}).";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null) statusText.text = $"Não foi possível comprar {def.displayName}. {BuyBlockedReason()}";
            }
        }

        private void TryBuyBodyArmor()
        {
            if (_gameManager == null || !ValidateBuyWindow()) return;
            if (_gameManager.PlayerArmor?.NeedsBodyArmor == false)
            {
                if (statusText != null) statusText.text = "Você já tem colete.";
                return;
            }

            if (_gameManager.BuyBodyArmor())
            {
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null) statusText.text = $"Colete equipado (-${EconomyManager.BodyArmorPrice}).";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null) statusText.text = $"Não deu para comprar colete. {BuyBlockedReason()}";
            }
        }

        private void TryBuyHelmet()
        {
            if (_gameManager == null || !ValidateBuyWindow()) return;
            if (_gameManager.PlayerArmor?.NeedsHelmet == false)
            {
                if (statusText != null) statusText.text = "Você já tem capacete.";
                return;
            }

            if (_gameManager.BuyHelmet())
            {
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null) statusText.text = $"Capacete equipado (-${EconomyManager.HelmetPrice}).";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null) statusText.text = $"Não deu para comprar capacete. {BuyBlockedReason()}";
            }
        }

        private void TryBuyFullArmor()
        {
            if (_gameManager == null || !ValidateBuyWindow()) return;
            bool hasBody = _gameManager.PlayerArmor?.NeedsBodyArmor == false;
            bool hasHelmet = _gameManager.PlayerArmor?.NeedsHelmet == false;
            if (hasBody && hasHelmet)
            {
                if (statusText != null) statusText.text = "Você já tem colete + capacete.";
                return;
            }

            int cost = 0;
            if (!hasBody) cost += EconomyManager.BodyArmorPrice;
            if (!hasHelmet) cost += EconomyManager.HelmetPrice;

            if (_gameManager.BuyFullArmor())
            {
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null) statusText.text = $"Colete + capacete equipado (-${cost}).";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null) statusText.text = $"Não deu para comprar colete + capacete. {BuyBlockedReason()}";
            }
        }

        private void TryBuyDefuseKit()
        {
            if (!ValidateBuyWindow() || _gameManager == null) return;
            bool bought = _gameManager.TryBuyDefuseKit();
            RefreshUI();
            if (statusText != null)
                statusText.text = bought ? "Kit de defuse comprado (-$400)." : (_gameManager.HasDefuseKit ? "Você já tem kit." : "Kit indisponível (só CT / sem dinheiro / janela fechada).");
        }

        private void RefreshGrenadeCards(bool canBuy, int money)
        {
            if (_grenadeCards == null || _gameManager == null) return;
            var thrower = _playerMovement != null ? _playerMovement.GetComponent<GrenadeThrowController>() : FindFirstObjectByType<GrenadeThrowController>();
            UtilityType[] types = { UtilityType.Smoke, UtilityType.Flash, UtilityType.HE, UtilityType.Molotov };
            for (int i = 0; i < _grenadeCards.Length && i < types.Length; i++)
            {
                var btn = _grenadeCards[i];
                if (btn == null) continue;
                var type = types[i];
                int price = GameManager.UtilityPrice(type);
                bool canAdd = thrower == null || thrower.inventory == null || thrower.inventory.CanAdd(type);
                SetCardAffordable(btn, canBuy && canAdd && money >= price);
                var priceText = btn.transform.Find("CardPrice")?.GetComponent<Text>();
                if (priceText != null) priceText.text = canAdd ? "$" + price : "CHEIO";
                var title = btn.transform.Find("CardTitle")?.GetComponent<Text>();
                if (title != null && thrower != null && thrower.inventory != null)
                {
                    int count = thrower.inventory.GetCount(type);
                    title.text = $"{LabelUtility(type)}  x{count}";
                }
            }
        }

        private static string LabelUtility(UtilityType type) => type switch
        {
            UtilityType.Smoke => "Smoke",
            UtilityType.Flash => "Flashbang",
            UtilityType.HE => "HE Grenade",
            UtilityType.Molotov => "Molotov",
            _ => type.ToString()
        };

        private void TryBuyUtility(UtilityType type)
        {
            if (_gameManager == null || !ValidateBuyWindow()) return;
            int price = GameManager.UtilityPrice(type);
            if (_gameManager.PlayerMoney < price)
            {
                if (statusText != null) statusText.text = $"Dinheiro insuficiente para {LabelUtility(type)} (${price}).";
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                return;
            }
            if (_gameManager.TryBuyUtility(type))
            {
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null) statusText.text = $"{LabelUtility(type)} comprada (-${price}).";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null) statusText.text = $"Não foi possível comprar {LabelUtility(type)}. {BuyBlockedReason()}";
            }
        }

        private bool AlreadyOwns(WeaponId id)
        {
            return _weaponController != null && _weaponController.HasWeapon(id);
        }

        private void TryRefund()
        {
            if (_gameManager == null) return;
            if (_gameManager.TryRefundLastPurchase(out int amount))
            {
                _audio?.PlaySound(SoundType.BuySuccess, 0.7f);
                if (statusText != null) statusText.text = $"Compra reembolsada (+${amount}).";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.5f);
                if (statusText != null) statusText.text = "Nada para reembolsar (ou janela/estado inválido).";
            }
        }

        private static void SetCardAffordable(Button button, bool affordable)
        {
            if (button == null) return;
            button.interactable = true; // keep clickable for feedback
            var img = button.GetComponent<Image>();
            if (img != null) img.color = affordable ? MirageMenuPalette.Card : new Color(.20f, .16f, .16f, .95f);
            var accent = button.transform.Find("Accent")?.GetComponent<Image>();
            if (accent != null) accent.color = affordable ? MirageMenuPalette.Gold : new Color(.50f, .24f, .24f, 1f);
        }
    }
}

