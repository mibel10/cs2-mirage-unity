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
                    _shopFade.alpha = Mathf.MoveTowards(_shopFade.alpha,1,Time.unscaledDeltaTime*3.5f);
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
            if(open)
            {
                _oldCursorLock=Cursor.lockState;
                _oldCursorVisible=Cursor.visible;
                _hadCursor=true;
                Cursor.lockState=CursorLockMode.None;
                Cursor.visible=true;
                if(_shopFade!=null) _shopFade.alpha=.72f;
                if(EventSystem.current!=null && _categoryTabs!=null && _categoryTabs[0]!=null)
                    EventSystem.current.SetSelectedGameObject(_categoryTabs[0].gameObject);
            }
            else if(_hadCursor)
            {
                _hadCursor=false;
                if(_mainMenu==null || !_mainMenu.IsInMenuOrPaused)
                {
                    Cursor.lockState=_oldCursorLock;
                    Cursor.visible=_oldCursorVisible;
                }
                if(EventSystem.current!=null && EventSystem.current.currentSelectedGameObject!=null &&
                    EventSystem.current.currentSelectedGameObject.transform.IsChildOf(panelRoot.transform))
                    EventSystem.current.SetSelectedGameObject(null);
            }

            _playerMovement?.SetInputEnabled(!open);
            _weaponController?.SetCanShoot(!open && (_gameManager == null || _gameManager.CanPlayerFire));

            if (open)
            {
                if (statusText != null) statusText.text = "Selecione um item. Os atalhos estão nos cartões.";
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
            _categoryTabs = new Button[3];
            string[] tabs={"PRINCIPAIS","ARSENAL","PROTEÇÃO"};
            for(int i=0;i<tabs.Length;i++)
            {
                int slot=i;
                var label=MirageHudSettings.Button(panel,"ArsenalTab"+i,font,Vector2.zero,new Vector2(155,43),
                    () => { _category=slot; ShowCategory(); RefreshUI(); },bottom);
                label.text=tabs[i];
                _categoryTabs[i]=label.GetComponentInParent<Button>();
            }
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

        private void ApplyArsenalDesign()
        {
            if (panelRoot == null) return;
            Transform root=panelRoot.transform;
            var font=balanceText!=null?balanceText.font:null;
            MirageMenuPalette.ColorSurface(root,MirageMenuPalette.Panel);
            MirageMenuPalette.ColorSurface(root.Find("BuyTopAmber"),MirageMenuPalette.Gold);
            MirageMenuPalette.TextAt(root,"ArsenalEyebrow",font,"MIRAGE  /  SUPRIMENTOS",14,MirageMenuPalette.Gold,34,21,515,22)
                .fontStyle=FontStyle.Bold;
            PlaceLabel(root.Find("BuyTitle")?.GetComponent<Text>(),34,48,450,56,42,MirageMenuPalette.Paper,"ARSENAL");
            PlaceLabel(balanceText,654,36,185,48,32,MirageMenuPalette.Teal);
            PlaceLabel(_windowLabel,610,86,229,26,15,MirageMenuPalette.Gold);
            PlaceLabel(loadoutSummaryText,34,113,805,24,17,MirageMenuPalette.Quiet);
            var line=MirageMenuPalette.Box(root,"BuyRule",MirageMenuPalette.Line);
            MirageMenuPalette.Position(line,34,146,805,1);
            for(int i=0;i<_categoryTabs.Length;i++)
            {
                MirageMenuPalette.Position(_categoryTabs[i].transform as RectTransform,34+i*176,163,164,42);
                MirageMenuPalette.Style(_categoryTabs[i],null,MirageMenuPalette.Card,MirageMenuPalette.Paper);
            }
            PlaceLabel(root.Find("CatLeft")?.GetComponent<Text>(),34,220,384,24,14,MirageMenuPalette.Gold);
            PlaceLabel(root.Find("CatRight")?.GetComponent<Text>(),444,220,384,24,14,MirageMenuPalette.Gold);
            LayoutCards(_baseCards);
            LayoutCards(_extraCards);
            LayoutCards(new[]{_armorPageBody,buyFullArmorBtn,null,buyHelmetBtn});
            MirageMenuPalette.Position(closeBtn?.transform as RectTransform,34,530,232,44);
            MirageMenuPalette.Style(closeBtn,"FECHAR  [B / ESC]",MirageMenuPalette.Card,MirageMenuPalette.Paper);
            MirageMenuPalette.Position(_refundButton?.transform as RectTransform,606,530,233,44);
            MirageMenuPalette.Style(_refundButton,"REEMBOLSAR COMPRA",MirageMenuPalette.Card,MirageMenuPalette.Teal);
            PlaceLabel(statusText,34,585,805,30,16,MirageMenuPalette.Quiet);
            _shopFade=root.GetComponent<CanvasGroup>();
            if(_shopFade==null) _shopFade=root.gameObject.AddComponent<CanvasGroup>();
            FitArsenal();
            ShowCategory();
        }

        private static void LayoutCards(Button[] items)
        {
            if(items==null)return;
            for(int i=0;i<items.Length;i++)
            {
                Button b=items[i];
                if(b==null)continue;
                MirageMenuPalette.Position(b.transform as RectTransform,i<3?34:444,249+(i%3)*86,395,76);
                MirageMenuPalette.Style(b,null,MirageMenuPalette.Card,MirageMenuPalette.Paper);
                var title=b.transform.Find("CardTitle")?.GetComponent<Text>();
                var price=b.transform.Find("CardPrice")?.GetComponent<Text>();
                var stats=b.transform.Find("CardStats")?.GetComponent<Text>();
                MirageMenuPalette.ColorSurface(b.transform.Find("Accent"),MirageMenuPalette.Line);
                if(title!=null)
                {
                    title.fontStyle=FontStyle.Bold;
                    PlaceLabel(title,17,11,259,28,19,MirageMenuPalette.Paper);
                }
                PlaceLabel(price,298,12,81,30,18,MirageMenuPalette.Teal);
                PlaceLabel(stats,17,45,364,22,13,MirageMenuPalette.Quiet);
            }
        }

        private static void PlaceLabel(Text label,float x,float y,float w,float h,int fontSize,Color color,string caption=null)
        {
            if(label==null)return;
            MirageMenuPalette.Position(label.rectTransform,x,y,w,h);
            label.color=color;
            label.fontSize=fontSize;
            label.raycastTarget=false;
            if(caption!=null)label.text=caption;
        }

        private void FitArsenal()
        {
            if(!(panelRoot?.transform is RectTransform rect) || !(rect.parent is RectTransform parent)) return;
            var viewport=parent.rect;
            if(viewport==_shopViewport || viewport.width<1 || viewport.height<1) return;
            _shopViewport=viewport;
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);
            rect.anchoredPosition=Vector2.zero;
            rect.sizeDelta=new Vector2(874,630);
            float scale=Mathf.Clamp(Mathf.Min((viewport.width-34)/874f,(viewport.height-34)/630f),.05f,1);
            rect.localScale=new Vector3(scale,scale,1);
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
            if (_categoryTabs == null) return;
            for(int i=0;i<_categoryTabs.Length;i++)
                MirageMenuPalette.Style(_categoryTabs[i],null,i==_category?MirageMenuPalette.Gold:MirageMenuPalette.Card,
                    i==_category?MirageMenuPalette.Ink:MirageMenuPalette.Paper);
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
            var price=btn.transform.Find("CardPrice")?.GetComponent<Text>();
            if(price!=null) price.color=affordable?MirageMenuPalette.Teal:MirageMenuPalette.Quiet;
            Image img = btn.GetComponent<Image>();
            if (img != null)
            {
                img.color = affordable
                    ? MirageMenuPalette.Card
                    : new Color32(23,31,43,255);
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
