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
            if (buyArmorBtn != null) buyArmorBtn.onClick.AddListener(TryBuyArmor);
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
                else if (Input.GetKeyDown(KeyCode.Alpha6)) TryBuyArmor();
            }
        }

        public void SetOpen(bool open)
        {
            if (panelRoot != null) panelRoot.SetActive(open);

            _playerMovement?.SetInputEnabled(!open);
            _weaponController?.SetCanShoot(!open);

            if (open)
            {
                if (statusText != null) statusText.text = "Use o mouse ou teclas [1-6] para comprar";
                RefreshUI();
            }
        }

        public void RefreshUI()
        {
            if (_gameManager == null) return;
            int money = _gameManager.PlayerMoney;
            if (balanceText != null) balanceText.text = $"${money}";

            if (loadoutSummaryText != null)
            {
                float armor = _playerHealth != null ? _playerHealth.CurrentArmor : 0f;
                string activeWep = _weaponController != null
                    ? _weaponController.ActiveWeaponDisplayName
                    : "Glock-18";
                loadoutSummaryText.text = $"EQUIPADO: {activeWep}   |   COLETE: {Mathf.RoundToInt(armor)}%";
            }

            SetCardAffordable(buyDeagleBtn, money >= 700);
            SetCardAffordable(buyM4a4Btn, money >= 3100);
            SetCardAffordable(buyAk47Btn, money >= 2700);
            SetCardAffordable(buyScoutBtn, money >= 1700);
            SetCardAffordable(buyAwpBtn, money >= 4750);
            bool needsArmor = _playerHealth == null || _playerHealth.CurrentArmor < 100f;
            SetCardAffordable(buyArmorBtn, money >= 650 && needsArmor);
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

        private void TryBuyArmor()
        {
            if (_gameManager == null || _playerHealth == null) return;
            const int armorCost = 650;

            if (_playerHealth.CurrentArmor >= 100f)
            {
                if (statusText != null) statusText.text = "Colete já está em 100%!";
                return;
            }

            if (_gameManager.SpendMoney(armorCost))
            {
                _playerHealth.GiveArmor(100f);
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                if (statusText != null) statusText.text = "Colete Kevlar + Capacete equipado!";
                RefreshUI();
            }
            else
            {
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                if (statusText != null) statusText.text = "Saldo insuficiente para Colete ($650)!";
            }
        }
    }
}
