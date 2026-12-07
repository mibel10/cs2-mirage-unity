using UnityEngine;
using UnityEngine.UI;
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
        private Text _categoryLabel, _windowLabel, _refundLabel;
        private Button _refundButton, _armorPageBody;
        private Button[] _baseCards, _extraCards;
        private int _category;
        private float _nextRefresh;
        private readonly WeaponId[] _extraWeapons = { WeaponId.AutoPistol, WeaponId.Revolver, WeaponId.SilencedPistol,
            WeaponId.SilencedSMG, WeaponId.Shotgun, WeaponId.LMG };
        private readonly string[] _extraKeys = { "9", "0", "U", "I", "O", "P" };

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
                if (Time.unscaledTime >= _nextRefresh)
                {
                    _nextRefresh = Time.unscaledTime + .2f;
                    RefreshUI();
                }
                if (Input.GetKeyDown(KeyCode.Alpha1)) TryBuyWeapon(WeaponId.Deagle);
                else if (Input.GetKeyDown(KeyCode.Alpha2)) TryBuyWeapon(WeaponId.M4A4);
                else if (Input.GetKeyDown(KeyCode.Alpha3)) TryBuyWeapon(WeaponId.AK47);
                else if (Input.GetKeyDown(KeyCode.Alpha4)) TryBuyWeapon(WeaponId.Scout);
                else if (Input.GetKeyDown(KeyCode.Alpha5)) TryBuyWeapon(WeaponId.AWP);
                else if (Input.GetKeyDown(KeyCode.Alpha6)) TryBuyBodyArmor();
                else if (Input.GetKeyDown(KeyCode.Alpha7)) TryBuyHelmet();
                else if (Input.GetKeyDown(KeyCode.Alpha8)) TryBuyFullArmor();
                else if (Input.GetKeyDown(KeyCode.Alpha9)) TryBuyWeapon(WeaponId.AutoPistol);
                else if (Input.GetKeyDown(KeyCode.Alpha0)) TryBuyWeapon(WeaponId.Revolver);
                else if (Input.GetKeyDown(KeyCode.U)) TryBuyWeapon(WeaponId.SilencedPistol);
                else if (Input.GetKeyDown(KeyCode.I)) TryBuyWeapon(WeaponId.SilencedSMG);
                else if (Input.GetKeyDown(KeyCode.O)) TryBuyWeapon(WeaponId.Shotgun);
                else if (Input.GetKeyDown(KeyCode.P)) TryBuyWeapon(WeaponId.LMG);
            }
        }

        public void SetOpen(bool open)
        {
            if (panelRoot == null || panelRoot.activeSelf == open) return;
            panelRoot.SetActive(open);

            _playerMovement?.SetInputEnabled(!open);
            _weaponController?.SetCanShoot(!open && (_gameManager == null || _gameManager.CanPlayerFire));

            if (open)
            {
                if (statusText != null) statusText.text = "Escolha uma categoria ou use a tecla indicada no item.";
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
                _windowLabel.text = !canBuy ? "COMPRAS ENCERRADAS" : float.IsPositiveInfinity(secs)
                    ? "COMPRA LIVRE" : $"JANELA DE COMPRA  {Mathf.CeilToInt(secs)} s";
            if (_refundButton != null) _refundButton.interactable = _gameManager.CanRefundLastPurchase;
            if (balanceText != null) balanceText.text = $"${money}";

            bool hasBody = _gameManager.PlayerArmor != null && _gameManager.PlayerArmor.HasBodyArmor;
            bool hasHelmet = _gameManager.PlayerArmor != null && _gameManager.PlayerArmor.HasHelmet;

            if (loadoutSummaryText != null)
            {
                string activeWep = _weaponController != null
                    ? _weaponController.ActiveWeaponDisplayName
                    : "Glock-18";
                string armorStatus = "SEM COLETE";
                if (_gameManager.PlayerArmor != null)
                {
                    if (hasBody && hasHelmet) armorStatus = "COLETE + CAPACETE";
                    else if (hasBody) armorStatus = "COLETE";
                    else if (hasHelmet) armorStatus = "CAPACETE";
                }
                else if (_playerHealth != null && _playerHealth.CurrentArmor > 0f)
                {
                    armorStatus = $"COLETE: {Mathf.RoundToInt(_playerHealth.CurrentArmor)}%";
                }
                loadoutSummaryText.text = $"EQUIPADO: {activeWep}   |   {armorStatus}";
            }

            SetCardAffordable(buyDeagleBtn, canBuy && money >= WeaponDatabase.GetDefinition(WeaponId.Deagle).price);
            SetCardAffordable(buyM4a4Btn, canBuy && money >= WeaponDatabase.GetDefinition(WeaponId.M4A4).price);
            SetCardAffordable(buyAk47Btn, canBuy && money >= WeaponDatabase.GetDefinition(WeaponId.AK47).price);
            SetCardAffordable(buyScoutBtn, canBuy && money >= WeaponDatabase.GetDefinition(WeaponId.Scout).price);
            SetCardAffordable(buyAwpBtn, canBuy && money >= WeaponDatabase.GetDefinition(WeaponId.AWP).price);

            hasBody = _gameManager.PlayerArmor != null && _gameManager.PlayerArmor.HasBodyArmor;
            hasHelmet = _gameManager.PlayerArmor != null && _gameManager.PlayerArmor.HasHelmet;
            int fullArmorCost = 0;
            if (!hasBody) fullArmorCost += EconomyManager.BodyArmorPrice;
            if (!hasHelmet) fullArmorCost += EconomyManager.HelmetPrice;

            SetCardAffordable(buyArmorBtn, canBuy && money >= EconomyManager.BodyArmorPrice && !hasBody);
            SetCardAffordable(buyHelmetBtn, canBuy && money >= EconomyManager.HelmetPrice && !hasHelmet);
            SetCardAffordable(buyFullArmorBtn, canBuy && money >= fullArmorCost && fullArmorCost > 0);
            SetCardAffordable(_armorPageBody, canBuy && money >= EconomyManager.BodyArmorPrice && !hasBody);
            if (_extraCards != null)
                for (int i = 0; i < _extraCards.Length; i++)
                    SetCardAffordable(_extraCards[i], canBuy && money >= WeaponDatabase.GetDefinition(_extraWeapons[i]).price);
        }

        private bool ValidateBuyWindow()
        {
            if (_gameManager.CanBuyEquipment) return true;
            if (statusText != null) statusText.text = "A janela de compra terminou.";
            return false;
        }

        private void BuildCategoryControls()
        {
            if (panelRoot == null) return;
            var panel = panelRoot.transform;
            Font font = balanceText != null ? balanceText.font : null;
            var bottom = new Vector2(.5f, 0);
            _baseCards = new[] { buyDeagleBtn, buyM4a4Btn, buyAk47Btn, buyScoutBtn, buyAwpBtn, buyArmorBtn };
            _categoryLabel = MirageHudSettings.Button(panel, "BuyCategory", font, new Vector2(-280, 62),
                new Vector2(228, 42), () => { _category = (_category + 1) % 3; ShowCategory(); RefreshUI(); }, bottom);
            _refundLabel = MirageHudSettings.Button(panel, "BuyRefund", font, new Vector2(280, 62),
                new Vector2(228, 42), TryRefund, bottom);
            _refundLabel.text = "REEMBOLSAR COMPRA";
            _refundButton = _refundLabel.GetComponentInParent<Button>();
            _windowLabel = MirageHudExtras.AddLabel(panel, "BuyWindow", font, 15,
                new Vector2(1, 1), new Vector2(-150, -74), new Vector2(250, 22), TextAnchor.MiddleRight);
            _windowLabel.color = new Color(.97f, .72f, .34f);

            _extraCards = new Button[_extraWeapons.Length];
            for (int i = 0; i < _extraCards.Length; ++i)
            {
                WeaponId id = _extraWeapons[i];
                var w = WeaponDatabase.GetDefinition(id);
                _extraCards[i] = ExtraCard(panel, font, "Extra" + i, i,
                    $"[{_extraKeys[i]}] {w.displayName}    ${w.price}", () => TryBuyWeapon(id));
            }
            _armorPageBody = ExtraCard(panel, font, "ArmorBodyPage", 0,
                $"[6] COLETE    ${EconomyManager.BodyArmorPrice}", TryBuyBodyArmor);
            if (buyHelmetBtn == null)
                buyHelmetBtn = ExtraCard(panel, font, "ArmorHelmetPage", 3,
                    $"[7] CAPACETE    ${EconomyManager.HelmetPrice}", TryBuyHelmet);
            if (buyFullArmorBtn == null)
                buyFullArmorBtn = ExtraCard(panel, font, "ArmorFullPage", 1,
                    "[8] COLETE + CAPACETE", TryBuyFullArmor);
        }

        private static Button ExtraCard(Transform panel, Font font, string name, int slot, string caption, UnityEngine.Events.UnityAction click)
        {
            var text = MirageHudSettings.Button(panel, name, font, new Vector2(slot < 3 ? -195 : 195, 72 - 90 * (slot % 3)),
                new Vector2(368, 78), click, new Vector2(.5f, .5f));
            text.text = caption;
            return text.GetComponentInParent<Button>();
        }

        private void ShowCategory()
        {
            if (_categoryLabel == null) return;
            _categoryLabel.text = "CATEGORIA: " + (_category == 0 ? "PRINCIPAL" : _category == 1 ? "ARSENAL" : "PROTEÇÃO");
            MatchVisibility(_baseCards, _category == 0);
            MatchVisibility(_extraCards, _category == 1);
            MatchVisibility(new[] { _armorPageBody, buyHelmetBtn, buyFullArmorBtn }, _category == 2);
            var left = panelRoot.transform.Find("CatLeft")?.GetComponent<Text>();
            var right = panelRoot.transform.Find("CatRight")?.GetComponent<Text>();
            if (left != null) left.text = _category == 0 ? "PISTOLAS & RIFLES" : _category == 1 ? "ARMAS SECUNDÁRIAS" : "COLETES";
            if (right != null) right.text = _category == 0 ? "PRECISÃO & PROTEÇÃO" : _category == 1 ? "ARMAS PRIMÁRIAS" : "CAPACETES";
        }

        private static void MatchVisibility(Button[] buttons, bool visible)
        {
            if (buttons == null) return;
            foreach (Button button in buttons)
                if (button != null) button.gameObject.SetActive(visible);
        }

        private void TryRefund()
        {
            if (_gameManager == null || statusText == null) return;
            if (_gameManager.TryRefundLastPurchase(out int amount))
            {
                if (_playerHealth != null && _gameManager.PlayerArmor != null)
                    _playerHealth.GiveArmor(_gameManager.PlayerArmor.TotalArmor);
                statusText.text = $"Compra devolvida: +${amount}.";
            }
            else statusText.text = "Não há uma compra que possa ser devolvida.";
            RefreshUI();
        }

        private void SetCardAffordable(Button btn, bool affordable)
        {
            if (btn == null) return;
            btn.interactable = affordable;
            Image img = btn.GetComponent<Image>();
            if (img != null)
            {
                img.color = affordable
                    ? new Color(0.14f, 0.18f, 0.24f, 0.98f)
                    : new Color(0.09f, 0.10f, 0.12f, 0.72f);
            }
        }

        private void TryBuyWeapon(WeaponId id)
        {
            if (_gameManager == null || _weaponController == null || !ValidateBuyWindow()) return;
            WeaponDefinition def = WeaponDatabase.GetDefinition(id);

            if (_gameManager.TryBuyWeapon(id))
            {
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null) statusText.text = $"Comprou {def.displayName} (-${def.price})!";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null) statusText.text = $"Não foi possível comprar {def.displayName} (${def.price}).";
            }
        }

        private void TryBuyBodyArmor()
        {
            if (_gameManager == null || !ValidateBuyWindow()) return;
            if (_gameManager.PlayerArmor != null && _gameManager.PlayerArmor.HasBodyArmor)
            {
                if (statusText != null) statusText.text = "Você já possui Colete!";
                return;
            }

            if (_gameManager.BuyBodyArmor())
            {
                SyncPlayerArmorHealth();
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null) statusText.text = $"Colete Kevlar equipado (-${EconomyManager.BodyArmorPrice})!";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null) statusText.text = $"Saldo insuficiente para Colete (${EconomyManager.BodyArmorPrice})!";
            }
        }

        private void TryBuyHelmet()
        {
            if (_gameManager == null || !ValidateBuyWindow()) return;
            if (_gameManager.PlayerArmor != null && _gameManager.PlayerArmor.HasHelmet)
            {
                if (statusText != null) statusText.text = "Você já possui Capacete!";
                return;
            }

            if (_gameManager.BuyHelmet())
            {
                SyncPlayerArmorHealth();
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null) statusText.text = $"Capacete equipado (-${EconomyManager.HelmetPrice})!";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null) statusText.text = $"Saldo insuficiente para Capacete (${EconomyManager.HelmetPrice})!";
            }
        }

        private void TryBuyFullArmor()
        {
            if (_gameManager == null || !ValidateBuyWindow()) return;
            bool hasBody = _gameManager.PlayerArmor != null && _gameManager.PlayerArmor.HasBodyArmor;
            bool hasHelmet = _gameManager.PlayerArmor != null && _gameManager.PlayerArmor.HasHelmet;
            if (hasBody && hasHelmet)
            {
                if (statusText != null) statusText.text = "Você já possui Colete + Capacete!";
                return;
            }

            int cost = 0;
            if (!hasBody) cost += EconomyManager.BodyArmorPrice;
            if (!hasHelmet) cost += EconomyManager.HelmetPrice;

            if (_gameManager.BuyFullArmor())
            {
                SyncPlayerArmorHealth();
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null) statusText.text = $"Colete + Capacete equipado (-${cost})!";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null) statusText.text = $"Saldo insuficiente para Colete + Capacete (${cost})!";
            }
        }

        private void SyncPlayerArmorHealth()
        {
            if (_playerHealth == null || _gameManager == null || _gameManager.PlayerArmor == null) return;
            float armorValue = Mathf.Max(_playerHealth.CurrentArmor, _gameManager.PlayerArmor.TotalArmor);
            _playerHealth.GiveArmor(armorValue);
        }
    }
}
