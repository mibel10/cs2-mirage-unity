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
        private Text _detailTitle, _detailPrice, _detailDescription, _budgetAfter;
        private WeaponDefinition _previewWeapon;
        private readonly Image[] _statBars = new Image[4];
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
                else if (Input.GetKeyDown(KeyCode.K)) TryBuyDefuseKit();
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

            bool hasBody = _gameManager.PlayerArmor?.NeedsBodyArmor == false;
            bool hasHelmet = _gameManager.PlayerArmor?.NeedsHelmet == false;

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

            SetWeaponCardState(buyDeagleBtn, WeaponId.Deagle, canBuy, money);
            SetWeaponCardState(buyM4a4Btn, WeaponId.M4A4, canBuy, money);
            SetWeaponCardState(buyAk47Btn, WeaponId.AK47, canBuy, money);
            SetWeaponCardState(buyScoutBtn, WeaponId.Scout, canBuy, money);
            SetWeaponCardState(buyAwpBtn, WeaponId.AWP, canBuy, money);

            hasBody = _gameManager.PlayerArmor?.NeedsBodyArmor == false;
            hasHelmet = _gameManager.PlayerArmor?.NeedsHelmet == false;
            int fullArmorCost = 0;
            if (!hasBody) fullArmorCost += EconomyManager.BodyArmorPrice;
            if (!hasHelmet) fullArmorCost += EconomyManager.HelmetPrice;

            SetCardAffordable(buyArmorBtn, canBuy && money >= EconomyManager.BodyArmorPrice && !hasBody);
            SetCardAffordable(buyHelmetBtn, canBuy && money >= EconomyManager.HelmetPrice && !hasHelmet);
            SetCardAffordable(buyFullArmorBtn, canBuy && money >= fullArmorCost && fullArmorCost > 0);
            SetCardAffordable(_armorPageBody, canBuy && money >= EconomyManager.BodyArmorPrice && !hasBody);
            if (_extraCards != null)
                for (int i = 0; i < _extraCards.Length; i++)
                    SetWeaponCardState(_extraCards[i], _extraWeapons[i], canBuy, money);
            RefreshWeaponDetail();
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
            MirageMenuPalette.TextAt(root,"ArsenalEyebrow",font,"OPERAÇÃO REATOR  /  PREPARAÇÃO TÁTICA",13,MirageMenuPalette.Gold,28,20,700,22)
                .fontStyle=FontStyle.Bold;
            PlaceLabel(root.Find("BuyTitle")?.GetComponent<Text>(),28,48,700,52,39,MirageMenuPalette.Paper,"MONTE SEU EQUIPAMENTO");
            PlaceLabel(balanceText,900,35,214,48,32,MirageMenuPalette.Teal);
            PlaceLabel(_windowLabel,827,86,287,26,14,MirageMenuPalette.Gold);
            PlaceLabel(loadoutSummaryText,28,113,1086,24,15,MirageMenuPalette.Quiet);
            var line=MirageMenuPalette.Box(root,"BuyRule",MirageMenuPalette.Line);
            MirageMenuPalette.Position(line,28,149,1086,1);
            for(int i=0;i<_categoryTabs.Length;i++)
            {
                MirageMenuPalette.Position(_categoryTabs[i].transform as RectTransform,28,198+i*80,170,63);
                MirageMenuPalette.Style(_categoryTabs[i],null,MirageMenuPalette.Card,MirageMenuPalette.Paper);
            }
            PlaceLabel(root.Find("CatLeft")?.GetComponent<Text>(),220,166,330,24,12,MirageMenuPalette.Gold);
            PlaceLabel(root.Find("CatRight")?.GetComponent<Text>(),526,166,280,24,12,MirageMenuPalette.Gold);
            LayoutCards(_baseCards);
            LayoutCards(_extraCards);
            LayoutCards(new[]{_armorPageBody,buyFullArmorBtn,null,buyHelmetBtn});
            BuildWeaponDetail(root,font);
            var baseIds=new[]{WeaponId.Deagle,WeaponId.M4A4,WeaponId.AK47,WeaponId.Scout,WeaponId.AWP};
            for(int i=0;i<baseIds.Length;i++)BindPreview(_baseCards[i],baseIds[i],font);
            for(int i=0;i<_extraCards.Length;i++)BindPreview(_extraCards[i],_extraWeapons[i],font);
            MirageMenuPalette.TextAt(root,"CategoryHint",font,"SELECIONE UMA\nCATEGORIA\n\nPasse sobre um item\nou use o controle\npara comparar.",12,
                MirageMenuPalette.Quiet,28,455,170,102);
            MirageMenuPalette.Position(closeBtn?.transform as RectTransform,28,610,240,44);
            MirageMenuPalette.Style(closeBtn,"FECHAR  [B / ESC]",MirageMenuPalette.Card,MirageMenuPalette.Paper);
            MirageMenuPalette.Position(_refundButton?.transform as RectTransform,842,610,272,44);
            MirageMenuPalette.Style(_refundButton,"REEMBOLSAR COMPRA",MirageMenuPalette.Card,MirageMenuPalette.Teal);
            PlaceLabel(statusText,288,610,530,44,14,MirageMenuPalette.Quiet);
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
                MirageMenuPalette.Position(b.transform as RectTransform,i<3?220:526,202+(i%3)*124,288,110);
                MirageMenuPalette.Style(b,null,MirageMenuPalette.Card,MirageMenuPalette.Paper);
                var title=b.transform.Find("CardTitle")?.GetComponent<Text>();
                var price=b.transform.Find("CardPrice")?.GetComponent<Text>();
                var stats=b.transform.Find("CardStats")?.GetComponent<Text>();
                MirageMenuPalette.ColorSurface(b.transform.Find("Accent"),MirageMenuPalette.Line);
                if(title!=null)
                {
                    title.fontStyle=FontStyle.Bold;
                    PlaceLabel(title,13,10,261,28,18,MirageMenuPalette.Paper);
                }
                PlaceLabel(price,183,72,91,25,17,MirageMenuPalette.Teal);
                PlaceLabel(stats,13,42,261,26,11,MirageMenuPalette.Quiet);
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
            rect.sizeDelta=new Vector2(1142,682);
            float scale=Mathf.Clamp(Mathf.Min((viewport.width-34)/1142f,(viewport.height-34)/682f),.05f,1);
            rect.localScale=new Vector3(scale,scale,1);
        }

        private static Button ExtraCard(Transform panel, Font font, string name, int slot, string caption, UnityEngine.Events.UnityAction click)
        {
            var text = MirageHudSettings.Button(panel, name, font, new Vector2(slot < 3 ? -195 : 195, 72 - 90 * (slot % 3)),
                new Vector2(368, 78), click, new Vector2(.5f, .5f));
            text.text = caption;
            return text.GetComponentInParent<Button>();
        }

        private void BuildWeaponDetail(Transform root,Font font)
        {
            var panel=MirageMenuPalette.Box(root,"WeaponComparison",MirageMenuPalette.Ink);
            MirageMenuPalette.Position(panel,842,166,272,410);
            _detailTitle=MirageMenuPalette.TextAt(panel,"WeaponName",font,"",25,MirageMenuPalette.Paper,18,18,236,54);
            _detailTitle.fontStyle=FontStyle.Bold;
            _detailPrice=MirageMenuPalette.TextAt(panel,"WeaponPrice",font,"",22,MirageMenuPalette.Teal,18,78,236,34);
            _detailDescription=MirageMenuPalette.TextAt(panel,"WeaponDetails",font,"",13,MirageMenuPalette.Quiet,18,120,236,67);
            string[] labels={"DANO BASE","CADÊNCIA","MOBILIDADE","PENETRAÇÃO"};
            for(int i=0;i<labels.Length;i++)
            {
                MirageMenuPalette.TextAt(panel,"StatName"+i,font,labels[i],11,MirageMenuPalette.Quiet,18,200+i*39,236,18);
                var track=MirageMenuPalette.Box(panel,"StatTrack"+i,MirageMenuPalette.Card);
                MirageMenuPalette.Position(track,18,223+i*39,236,5);
                var fill=MirageMenuPalette.Box(track,"Value",MirageMenuPalette.Teal);
                _statBars[i]=fill.GetComponent<Image>();
                MirageMenuPalette.Position(fill,0,0,236,5);
            }
            _budgetAfter=MirageMenuPalette.TextAt(panel,"BudgetAfter",font,"",13,MirageMenuPalette.Gold,18,365,236,34);
            SelectWeaponPreview(WeaponId.AK47);
        }

        private void BindPreview(Button button,WeaponId id,Font font)
        {
            if(button==null)return;
            var handler=button.GetComponent<BuyWeaponCard>()??button.gameObject.AddComponent<BuyWeaponCard>();
            handler.Bind(()=>SelectWeaponPreview(id));
            var def=WeaponDatabase.GetDefinition(id);
            var title=button.transform.Find("CardTitle")?.GetComponent<Text>();
            if(title==null)
            {
                var old=button.GetComponentInChildren<Text>();if(old!=null)old.gameObject.SetActive(false);
                title=MirageMenuPalette.TextAt(button.transform,"CardTitle",font,def.displayName,18,MirageMenuPalette.Paper,13,10,261,28);
                MirageMenuPalette.TextAt(button.transform,"CardPrice",font,"$"+def.price,17,MirageMenuPalette.Teal,183,72,91,25).alignment=TextAnchor.MiddleRight;
                MirageMenuPalette.TextAt(button.transform,"CardStats",font,"",11,MirageMenuPalette.Quiet,13,42,261,26);
            }
            var stat=button.transform.Find("CardStats")?.GetComponent<Text>();
            if(stat!=null)stat.text=$"{def.baseDamage:0} DANO   /   {def.magazineSize} MUNIÇÕES   /   {def.reloadTime:0.0}s";
            var accent=MirageMenuPalette.Box(button.transform,"WeaponClassLine",def.hasScope?MirageMenuPalette.Gold:MirageMenuPalette.Teal);
            MirageMenuPalette.Position(accent,13,84,70,3);
        }

        private void SelectWeaponPreview(WeaponId id)
        {
            _previewWeapon=WeaponDatabase.GetDefinition(id);
            RefreshWeaponDetail();
        }
                private void RefreshWeaponDetail()
        {
            if(_previewWeapon==null||_detailTitle==null)return;
            var d=_previewWeapon;
            _detailTitle.text=d.displayName;
            _detailPrice.text="$"+d.price;
            string mode = d.hasScope ? "SCOPED" : d.isAutomatic ? "AUTOMATICA" : "SEMIAUTO";
            string kill = d.baseDamage >= 100 ? "1 tiro letal" : d.baseDamage >= 60 ? "alto impacto" : "controle";
            _detailDescription.text =
                $"{mode}  |  {kill}\n" +
                $"Dano {d.baseDamage:0}  Pen {Mathf.RoundToInt(d.armorPenetration*100f)}%  Cad {d.fireRate:0.0}/s\n" +
                $"Pente {d.magazineSize}/{d.maxReserveAmmo}  Rec {d.reloadTime:0.0}s  Alc {d.range:0}m\n" +
                $"Mobilidade {Mathf.RoundToInt(d.moveSpeedMultiplier*100f)}%";
            float[] values={d.baseDamage/115f,d.fireRate/16f,d.moveSpeedMultiplier/1.14f,d.armorPenetration};
            for(int i=0;i<_statBars.Length;i++)
                if(_statBars[i]!=null)_statBars[i].rectTransform.sizeDelta=new Vector2(236*Mathf.Clamp01(values[i]),5);
            int remaining=(_gameManager!=null?_gameManager.PlayerMoney:0)-d.price;
            _budgetAfter.text=remaining>=0?$"SALDO APOS COMPRA: ${remaining}":$"FALTAM ${-remaining}";
            _budgetAfter.color=remaining>=0?MirageMenuPalette.Teal:MirageMenuPalette.Danger;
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
            if (_gameManager == null) return;
            if (_gameManager.TryRefundLastPurchase(out int amount))
            {
                if (statusText != null) statusText.text = $"Compra devolvida: +${amount}.";
            }
            else if (statusText != null) statusText.text = "Não há uma compra que possa ser devolvida.";
            RefreshUI();
        }

        // Read-only ownership via WeaponController's existing public API (there is no
        // HasWeapon(id) yet): unused purchased weapon in its slot, or the active weapon.
        // PENDENTE (integração, fora do escopo): WeaponController.HasWeapon(id) + guard em
        // GameManager.PurchaseWeapon (GameManager.BuyWindow.cs) p/ arma já usada e trocada.
        private bool AlreadyOwns(WeaponId id)
        {
            if (_weaponController == null) return false;
            if (_weaponController.PurchaseStampIfUnused(id) != 0) return true;
            var def = WeaponDatabase.GetDefinition(id);
            return def != null && _weaponController.ActiveWeaponDisplayName == def.displayName;
        }

        private void SetWeaponCardState(Button btn, WeaponId id, bool canBuy, int money)
        {
            if (btn == null) return;
            var def = WeaponDatabase.GetDefinition(id);
            bool owned = AlreadyOwns(id);
            SetCardAffordable(btn, canBuy && !owned && money >= def.price);
            var price = btn.transform.Find("CardPrice")?.GetComponent<Text>();
            if (price != null) price.text = owned ? "EQUIPADA" : "$" + def.price;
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

            if (AlreadyOwns(id))
            {
                if (statusText != null) statusText.text = "Você já possui esta arma!";
                return;
            }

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
            if (_gameManager.PlayerArmor?.NeedsBodyArmor == false)
            {
                if (statusText != null) statusText.text = "Você já possui Colete!";
                return;
            }

            if (_gameManager.BuyBodyArmor())
            {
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
            if (_gameManager.PlayerArmor?.NeedsHelmet == false)
            {
                if (statusText != null) statusText.text = "Você já possui Capacete!";
                return;
            }

            if (_gameManager.BuyHelmet())
            {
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
            bool hasBody = _gameManager.PlayerArmor?.NeedsBodyArmor == false;
            bool hasHelmet = _gameManager.PlayerArmor?.NeedsHelmet == false;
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

        private void TryBuyDefuseKit()
        {
            if (!ValidateBuyWindow() || _gameManager == null) return;
            bool bought = _gameManager.TryBuyDefuseKit();
            RefreshUI();
            if (statusText != null)
                statusText.text = bought ? "Kit de defuse comprado! (-)" : (_gameManager.HasDefuseKit ? "Voce ja tem kit!" : "Kit indisponivel (CT, ).");
        }

    }
}