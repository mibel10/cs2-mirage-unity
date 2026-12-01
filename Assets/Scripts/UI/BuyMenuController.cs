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
            if (panelRoot != null) panelRoot.SetActive(open);

            _playerMovement?.SetInputEnabled(!open);
            _weaponController?.SetCanShoot(!open);

            if (open)
            {
                if (statusText != null) statusText.text = "Use [1-8] armas/armadura, [9,0,U,I,O,P] arsenal extra";
                RefreshUI();
            }
        }

        public void RefreshUI()
        {
            if (_gameManager == null) return;
            int money = _gameManager.PlayerMoney;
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

            SetCardAffordable(buyDeagleBtn, money >= 700);
            SetCardAffordable(buyM4a4Btn, money >= 3100);
            SetCardAffordable(buyAk47Btn, money >= 2700);
            SetCardAffordable(buyScoutBtn, money >= 1700);
            SetCardAffordable(buyAwpBtn, money >= 4750);

            hasBody = _gameManager.PlayerArmor != null && _gameManager.PlayerArmor.HasBodyArmor;
            hasHelmet = _gameManager.PlayerArmor != null && _gameManager.PlayerArmor.HasHelmet;
            int fullArmorCost = 0;
            if (!hasBody) fullArmorCost += EconomyManager.BodyArmorPrice;
            if (!hasHelmet) fullArmorCost += EconomyManager.HelmetPrice;

            SetCardAffordable(buyArmorBtn, money >= EconomyManager.BodyArmorPrice && !hasBody);
            SetCardAffordable(buyHelmetBtn, money >= EconomyManager.HelmetPrice && !hasHelmet);
            SetCardAffordable(buyFullArmorBtn, money >= fullArmorCost && fullArmorCost > 0);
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
            if (_gameManager == null || _weaponController == null) return;
            WeaponDefinition def = WeaponDatabase.GetDefinition(id);

            if (_gameManager.SpendMoney(def.price))
            {
                _weaponController.GiveWeapon(id, true);
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null) statusText.text = $"Comprou {def.displayName} (-${def.price})!";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null) statusText.text = $"Saldo insuficiente! Precisa de ${def.price}.";
            }
        }

        private void TryBuyBodyArmor()
        {
            if (_gameManager == null) return;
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
            if (_gameManager == null) return;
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
            if (_gameManager == null) return;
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
