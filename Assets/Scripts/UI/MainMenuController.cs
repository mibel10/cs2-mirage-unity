using System;
using UnityEngine;
using UnityEngine.UI;
using CS2Prototype.Audio;
using CS2Prototype.Core;
using CS2Prototype.Multiplayer;
using CS2Prototype.Player;
using CS2Prototype.UI.UGS;
using CS2Prototype.Weapons;

namespace CS2Prototype.UI
{
    public class MainMenuController : MonoBehaviour
    {
        [Header("Cameras & Roots")]
        public Camera menuCamera;
        public Camera playerCamera;
        public GameObject mainMenuRoot;
        public GameObject teamSelectRoot;
        public GameObject gameplayHudRoot;
        public GameObject pauseMenuRoot;

        [Header("Team Select Controls")]
        public Button chooseCtBtn;
        public Button chooseTBtn;
        public Button teamSelectBackBtn;

        [Header("Tabs & Subpanels")]
        public GameObject playTabPanel;
        public GameObject onlineTabPanel;
        public GameObject skinsTabPanel;
        public GameObject settingsTabPanel;
        public GameObject controlsTabPanel;

        public Button tabPlayBtn;
        public Button tabOnlineBtn;
        public Button tabSkinsBtn;
        public Button tabSettingsBtn;
        public Button tabControlsBtn;

        [Header("Online Multiplayer Tab Controls")]
        public InputField onlineNameInput;
        public InputField onlineRoomCodeDisplay;
        public Button onlineCopyCodeBtn;
        public InputField onlineJoinCodeInput;
        public Button onlinePasteCodeBtn;
        public Button onlineTeamToggleBtn;
        public Button[] onlineMapButtons;
        public Button hostOnlineBtn;
        public Button joinOnlineBtn;
        public Text onlineStatusText;

        #region UGS Lobby Integration
        [Header("UGS Lobby Integration")]
        public LobbyRoomListPresenter lobbyRoomListPresenter;
        public CreateRoomPanelController createRoomPanelController;
        public JoinRoomPanelController joinRoomPanelController;
        public PartyLobbyPanelController partyLobbyPanelController;

        [Header("UGS Lobby Controls (Optional)")]
        public Button ugsCreateRoomBtn;
        public Button ugsJoinRoomBtn;
        public Button ugsRefreshLobbyBtn;
        public Button ugsLeaveLobbyBtn;
        public GameObject ugsLobbyPanelRoot;
        #endregion

        [Header("Play Tab Controls")]
        public Button[] playMapButtons;
        public Text playMapNameText;
        public Text playMapInfoText;
        public Text competitiveRankText;
        public Button diffEasyBtn;
        public Button diffNormalBtn;
        public Button diffHardBtn;
        public Text difficultyDescText;
        public Button startMatchBtn;
        public Button trainingArenaBtn;
        public Button quitGameBtn;

        [Header("Skins Tab Controls")]
        public Button[] skinButtons;
        public Text activeSkinLabel;

        [Header("Settings Tab — Gameplay & Audio")]
        public Slider sensitivitySlider;
        public Text sensitivityValueText;
        public Slider fovSlider;
        public Text fovValueText;
        public Slider volumeSlider;
        public Text volumeValueText;

        [Header("Settings Tab — Graphics & Useful Extras")]
        public Button qualityBtn;
        public Button shadowsBtn;
        public Button vsyncBtn;
        public Button fpsCapBtn;
        public Button fullscreenBtn;
        public Button showFpsBtn;
        public Button leftHandBtn;
        public Button showSpeedBtn;
        public Button touchControlsBtn;
        public Button settingsCloseFromPauseBtn;

        [Header("Settings Tab — Live Crosshair Editor")]
        public Button chColorBtn;
        public Slider chSizeSlider;
        public Text chSizeValueText;
        public Slider chThickSlider;
        public Text chThickValueText;
        public Slider chGapSlider;
        public Text chGapValueText;
        public Button chDynamicBtn;
        public Button chDotBtn;
        public RectTransform previewChTop;
        public RectTransform previewChBottom;
        public RectTransform previewChLeft;
        public RectTransform previewChRight;
        public RectTransform previewChDot;

        [Header("Editable Keybinds Controls")]
        public Button[] keybindButtons;
        public Text[] keybindValueTexts;
        public Button scrollJumpToggleBtn;
        public Text scrollJumpToggleText;
        public Button resetKeybindsBtn;
        public Button keybindsCloseFromPauseBtn;
        public Text keybindHintText;

        [Header("Pause Menu Controls")]
        public Button resumeBtn;
        public Button pauseCopyCodeBtn;
        public Button pauseSettingsBtn;
        public Button pauseKeybindsBtn;
        public Button backToMenuBtn;
        public Button pauseQuitBtn;

        private GameManager _gameManager;
        private PlayerMovement _playerMovement;
        private WeaponController _weaponController;
        private BuyMenuController _buyMenu;
        private ProceduralAudio _audio;

        private int _selectedDifficulty = 1;
        private int _selectedMapIndex = 0;
        private string _selectedOnlineTeam = "CT";
        private bool _inMainMenu = true;
        private MirageEpicSignIn _lastEpicSignIn;
        private bool _isPaused;
        private float _orbitAngle;
        private GameAction? _listeningAction;

        private WarmupQueueMachine _warmupQueue;
        private GameMode _selectedGameMode = GameMode.Competitive;
        private GameModeRules _selectedGameModeRules;

        public bool IsInMenuOrPaused => _inMainMenu || _isPaused;

        private void Awake()
        {
            _gameManager = FindFirstObjectByType<GameManager>();
            _playerMovement = FindFirstObjectByType<PlayerMovement>();
            _weaponController = FindFirstObjectByType<WeaponController>();
            _buyMenu = FindFirstObjectByType<BuyMenuController>();
            _audio = FindFirstObjectByType<ProceduralAudio>();

            _warmupQueue = new WarmupQueueMachine();
            _selectedGameModeRules = GameModeRules.ForMode(_selectedGameMode);
        }

        private void Start()
        {
            WeaponSkinManager.LoadSavedSkin();
            GameSettingsManager.LoadAndApply();
            BindEvents();
            MirageCosmeticsPanel.Install(this);
            BuildExpansionMapPicker();
            BuildRelayMapPicker();
            InitSettingsDefaults();
            MirageHudSettings.Bind(this, RefreshSettingsUI);
            RefreshSkinsUI();
            RefreshKeybindsUI();
            RefreshSettingsUI();
            SelectDifficulty(1);
            SelectMap(0);
            ShowTab(0);
            ShowMainMenu();
        }

        private void Update()
        {
            if (_listeningAction.HasValue)
            {
                CaptureKeybindInput();
                return;
            }

            if (_inMainMenu)
            {
                if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                if (onlineTabPanel != null && onlineTabPanel.activeInHierarchy && _lastEpicSignIn != MirageEacRuntime.EpicSignIn)
                    UpdateEpicSignInUi();
                AnimateMenuCamera();
                return;
            }

            if (_isPaused && (Cursor.lockState != CursorLockMode.None || !Cursor.visible))
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if (CrossPlatformInput.GetPauseDown())
            {
                if (_buyMenu != null && _buyMenu.IsOpen)
                {
                    _buyMenu.SetOpen(false);
                }
                else
                {
                    SetPaused(!_isPaused);
                }
            }
        }

        private void CaptureKeybindInput()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                _listeningAction = null;
                if (keybindHintText != null) keybindHintText.text = "Click any action to rebind";
                RefreshKeybindsUI();
                return;
            }

            foreach (KeyCode kc in Enum.GetValues(typeof(KeyCode)))
            {
                if (kc == KeyCode.None || kc == KeyCode.Mouse0 || kc == KeyCode.Mouse1 || kc == KeyCode.Escape) continue;
                if (Input.GetKeyDown(kc))
                {
                    KeybindManager.SetKey(_listeningAction.Value, kc);
                    _listeningAction = null;
                    PlayClick();
                    if (keybindHintText != null) keybindHintText.text = $"Bound to [{kc}]!";
                    RefreshKeybindsUI();
                    return;
                }
            }
        }

        private void BindEvents()
        {
            if (tabPlayBtn != null) tabPlayBtn.onClick.AddListener(() => { PlayClick(); ShowTab(0); });
            if (tabOnlineBtn != null) tabOnlineBtn.onClick.AddListener(() => { PlayClick(); ShowTab(4); });
            if (tabSkinsBtn != null) tabSkinsBtn.onClick.AddListener(() => { PlayClick(); ShowTab(1); });
            if (tabSettingsBtn != null) tabSettingsBtn.onClick.AddListener(() => { PlayClick(); ShowTab(2); });
            if (tabControlsBtn != null) tabControlsBtn.onClick.AddListener(() => { PlayClick(); ShowTab(3); });

            if (onlineTeamToggleBtn != null)
            {
                onlineTeamToggleBtn.onClick.AddListener(() =>
                {
                    PlayClick();
                    _selectedOnlineTeam = _selectedOnlineTeam == "CT" ? "T" : "CT";
                    SetBtnText(onlineTeamToggleBtn, "TIME: " + (_selectedOnlineTeam == "CT" ? "COUNTER-TERRORIST (CT)" : "TERRORIST (T)"));
                });
            }
            if (hostOnlineBtn != null) hostOnlineBtn.onClick.AddListener(OnHostOnlineClicked);
            if (joinOnlineBtn != null) joinOnlineBtn.onClick.AddListener(OnJoinOnlineClicked);
            if (onlineCopyCodeBtn != null) onlineCopyCodeBtn.onClick.AddListener(OnCopyRoomCodeClicked);
            if (onlinePasteCodeBtn != null) onlinePasteCodeBtn.onClick.AddListener(OnPasteRoomCodeClicked);
            if (pauseCopyCodeBtn != null) pauseCopyCodeBtn.onClick.AddListener(OnCopyRoomCodeClicked);

            #region UGS Lobby Integration
            BindUgsLobbyUi();
            #endregion

            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance ?? FindFirstObjectByType<OnlineMultiplayerManager>();
            if (net != null)
            {
                net.OnStatusChanged += HandleOnlineStatusChanged;
                net.OnHostReady += HandleOnlineHostReady;
                net.OnClientJoined += HandleOnlineClientJoined;
                net.OnConnectionFailed += HandleOnlineConnectionFailed;
            }

            if (playMapButtons != null)
            {
                for (int i = 0; i < playMapButtons.Length; i++)
                {
                    int idx = i;
                    if (playMapButtons[idx] != null)
                        playMapButtons[idx].onClick.AddListener(() => { PlayClick(); SelectMap(idx); });
                }
            }
            if (onlineMapButtons != null)
            {
                for (int i = 0; i < onlineMapButtons.Length; i++)
                {
                    int idx = i;
                    if (onlineMapButtons[idx] != null)
                        onlineMapButtons[idx].onClick.AddListener(() => { PlayClick(); SelectMap(idx); });
                }
            }

            if (diffEasyBtn != null) diffEasyBtn.onClick.AddListener(() => { PlayClick(); SelectDifficulty(0); });
            if (diffNormalBtn != null) diffNormalBtn.onClick.AddListener(() => { PlayClick(); SelectDifficulty(1); });
            if (diffHardBtn != null) diffHardBtn.onClick.AddListener(() => { PlayClick(); SelectDifficulty(2); });

            if (startMatchBtn != null) startMatchBtn.onClick.AddListener(OnStartMatchClicked);
            if (trainingArenaBtn != null) trainingArenaBtn.onClick.AddListener(OnTrainingArenaClicked);
            if (quitGameBtn != null) quitGameBtn.onClick.AddListener(QuitGame);

            if (chooseCtBtn != null) chooseCtBtn.onClick.AddListener(() => LaunchMatchWithTeam("CT"));
            if (chooseTBtn != null) chooseTBtn.onClick.AddListener(() => LaunchMatchWithTeam("T"));
            if (teamSelectBackBtn != null) teamSelectBackBtn.onClick.AddListener(() => { PlayClick(); ShowMainMenu(); });

            if (skinButtons != null)
            {
                for (int i = 0; i < skinButtons.Length; i++)
                {
                    int idx = i;
                    if (skinButtons[idx] != null)
                    {
                        skinButtons[idx].onClick.AddListener(() =>
                        {
                            PlayClick();
                            WeaponSkinManager.SetSkin((WeaponSkinId)idx);
                            RefreshSkinsUI();
                        });
                    }
                }
            }

            if (keybindButtons != null)
            {
                for (int i = 0; i < keybindButtons.Length; i++)
                {
                    int idx = i;
                    if (keybindButtons[idx] != null)
                    {
                        keybindButtons[idx].onClick.AddListener(() =>
                        {
                            PlayClick();
                            _listeningAction = (GameAction)idx;
                            if (keybindHintText != null) keybindHintText.text = $"Press any key for {(GameAction)idx} (ESC to cancel)...";
                            RefreshKeybindsUI();
                        });
                    }
                }
            }

            if (scrollJumpToggleBtn != null)
            {
                scrollJumpToggleBtn.onClick.AddListener(() =>
                {
                    PlayClick();
                    KeybindManager.SetScrollWheelJump(!KeybindManager.ScrollWheelJump);
                    RefreshKeybindsUI();
                });
            }

            if (resetKeybindsBtn != null)
            {
                resetKeybindsBtn.onClick.AddListener(() =>
                {
                    PlayClick();
                    _listeningAction = null;
                    KeybindManager.ResetToDefaults();
                    if (keybindHintText != null) keybindHintText.text = "Keybinds reset to CS2 defaults.";
                    RefreshKeybindsUI();
                });
            }

            if (resumeBtn != null) resumeBtn.onClick.AddListener(() => { PlayClick(); SetPaused(false); });
            if (pauseSettingsBtn != null) pauseSettingsBtn.onClick.AddListener(() => { PlayClick(); OpenSettingsFromPause(); });
            if (pauseKeybindsBtn != null) pauseKeybindsBtn.onClick.AddListener(() => { PlayClick(); OpenKeybindsFromPause(); });
            if (settingsCloseFromPauseBtn != null) settingsCloseFromPauseBtn.onClick.AddListener(() => { PlayClick(); CloseSettingsToPause(); });
            if (keybindsCloseFromPauseBtn != null) keybindsCloseFromPauseBtn.onClick.AddListener(() => { PlayClick(); CloseKeybindsToPause(); });
            if (backToMenuBtn != null) backToMenuBtn.onClick.AddListener(() => { PlayClick(); ShowMainMenu(); });
            if (pauseQuitBtn != null) pauseQuitBtn.onClick.AddListener(QuitGame);

            if (sensitivitySlider != null) sensitivitySlider.onValueChanged.AddListener(OnSensitivityChanged);
            if (fovSlider != null) fovSlider.onValueChanged.AddListener(OnFovChanged);
            if (volumeSlider != null) volumeSlider.onValueChanged.AddListener(OnVolumeChanged);

            // Graphics & Utility toggles
            if (qualityBtn != null) qualityBtn.onClick.AddListener(() => { PlayClick(); GameSettingsManager.CycleQuality(); RefreshSettingsUI(); });
            if (shadowsBtn != null) shadowsBtn.onClick.AddListener(() => { PlayClick(); GameSettingsManager.ToggleShadows(); RefreshSettingsUI(); });
            if (vsyncBtn != null) vsyncBtn.onClick.AddListener(() => { PlayClick(); GameSettingsManager.ToggleVSync(); RefreshSettingsUI(); });
            if (fpsCapBtn != null) fpsCapBtn.onClick.AddListener(() => { PlayClick(); GameSettingsManager.CycleFpsCap(); RefreshSettingsUI(); });
            if (fullscreenBtn != null) fullscreenBtn.onClick.AddListener(() => { PlayClick(); GameSettingsManager.ToggleFullscreen(); RefreshSettingsUI(); });
            if (showFpsBtn != null) showFpsBtn.onClick.AddListener(() => { PlayClick(); GameSettingsManager.ToggleShowFps(); RefreshSettingsUI(); });
            if (leftHandBtn != null && settingsTabPanel != null)
            {
                var hand = (RectTransform)leftHandBtn.transform;
                var previous = hand.anchoredPosition;
                hand.sizeDelta = new Vector2(108, hand.sizeDelta.y);
                hand.anchoredPosition = previous - Vector2.right * 59;
                CreateMapCatalogButton(hand.parent, "ModelEditor", "AJUSTAR", hand.anchorMin, hand.pivot,
                    previous + Vector2.right * 59, hand.sizeDelta).onClick.AddListener(OpenModelEditor);
            }
            if (leftHandBtn != null) leftHandBtn.onClick.AddListener(() => { PlayClick(); GameSettingsManager.ToggleLeftHanded(); RefreshSettingsUI(); });
            if (showSpeedBtn != null) showSpeedBtn.onClick.AddListener(() => { PlayClick(); GameSettingsManager.ToggleShowSpeedometer(); RefreshSettingsUI(); });
            if (touchControlsBtn != null) touchControlsBtn.onClick.AddListener(() => { PlayClick(); GameSettingsManager.CycleTouchControlsMode(); RefreshSettingsUI(); });

            // Crosshair Editor
            if (chColorBtn != null) chColorBtn.onClick.AddListener(() => { PlayClick(); GameSettingsManager.CycleCrosshairColor(); RefreshSettingsUI(); });
            if (chDynamicBtn != null) chDynamicBtn.onClick.AddListener(() => { PlayClick(); GameSettingsManager.ToggleCrosshairDynamic(); RefreshSettingsUI(); });
            if (chDotBtn != null) chDotBtn.onClick.AddListener(() => { PlayClick(); GameSettingsManager.ToggleCrosshairDot(); RefreshSettingsUI(); });
            if (chSizeSlider != null) chSizeSlider.onValueChanged.AddListener(v => { GameSettingsManager.SetCrosshairSize(v); RefreshSettingsUI(); });
            if (chThickSlider != null) chThickSlider.onValueChanged.AddListener(v => { GameSettingsManager.SetCrosshairThickness(v); RefreshSettingsUI(); });
            if (chGapSlider != null) chGapSlider.onValueChanged.AddListener(v => { GameSettingsManager.SetCrosshairGap(v); RefreshSettingsUI(); });
        }

        private void OpenSettingsFromPause()
        {
            if (pauseMenuRoot != null) pauseMenuRoot.SetActive(false);
            if (settingsTabPanel != null)
            {
                if (pauseMenuRoot != null && pauseMenuRoot.transform.parent != null)
                    settingsTabPanel.transform.SetParent(pauseMenuRoot.transform.parent, false);
                settingsTabPanel.SetActive(true);
            }
            if (settingsCloseFromPauseBtn != null) settingsCloseFromPauseBtn.gameObject.SetActive(true);
            RefreshSettingsUI();
        }

        private void CloseSettingsToPause()
        {
            if (settingsTabPanel != null)
            {
                if (mainMenuRoot != null) settingsTabPanel.transform.SetParent(mainMenuRoot.transform, false);
                settingsTabPanel.SetActive(false);
            }
            if (settingsCloseFromPauseBtn != null) settingsCloseFromPauseBtn.gameObject.SetActive(false);
            if (!_inMainMenu && pauseMenuRoot != null) pauseMenuRoot.SetActive(true);
        }

        private void OpenKeybindsFromPause()
        {
            if (pauseMenuRoot != null) pauseMenuRoot.SetActive(false);
            if (controlsTabPanel != null)
            {
                if (pauseMenuRoot != null && pauseMenuRoot.transform.parent != null)
                    controlsTabPanel.transform.SetParent(pauseMenuRoot.transform.parent, false);
                controlsTabPanel.SetActive(true);
            }
            if (keybindsCloseFromPauseBtn != null) keybindsCloseFromPauseBtn.gameObject.SetActive(true);
            RefreshKeybindsUI();
        }

        private void CloseKeybindsToPause()
        {
            _listeningAction = null;
            if (controlsTabPanel != null)
            {
                if (mainMenuRoot != null) controlsTabPanel.transform.SetParent(mainMenuRoot.transform, false);
                controlsTabPanel.SetActive(false);
            }
            if (keybindsCloseFromPauseBtn != null) keybindsCloseFromPauseBtn.gameObject.SetActive(false);
            if (!_inMainMenu && pauseMenuRoot != null) pauseMenuRoot.SetActive(true);
        }

        private void RefreshSettingsUI()
        {
            SetBtnText(qualityBtn, "QUALITY: " + GameSettingsManager.QualityNames[GameSettingsManager.QualityLevel]);
            SetBtnText(shadowsBtn, "SHADOWS: " + (GameSettingsManager.ShadowsEnabled ? "ON" : "OFF"));
            SetBtnText(vsyncBtn, "VSYNC: " + (GameSettingsManager.VSyncEnabled ? "ON" : "OFF"));
            SetBtnText(fpsCapBtn, "FPS LIMIT: " + GameSettingsManager.FpsCapNames[GameSettingsManager.FpsCapIndex]);
            SetBtnText(fullscreenBtn, "DISPLAY: " + (GameSettingsManager.IsFullscreen ? "FULLSCREEN" : "WINDOWED"));
            SetBtnText(showFpsBtn, "SHOW FPS: " + (GameSettingsManager.ShowFps ? "ON" : "OFF"));
            SetBtnText(leftHandBtn, GameSettingsManager.LeftHandedViewmodel ? "ESQUERDA" : "DIREITA");
            SetBtnText(showSpeedBtn, "SPEEDOMETER: " + (GameSettingsManager.ShowSpeedometer ? "ON" : "OFF"));
            SetBtnText(touchControlsBtn, "TOUCH UI: " + GameSettingsManager.TouchModeNames[GameSettingsManager.TouchControlsMode]);

            SetBtnText(chColorBtn, "COLOR: " + GameSettingsManager.ColorNames[GameSettingsManager.CrosshairColorIndex]);
            SetBtnText(chDynamicBtn, "STYLE: " + (GameSettingsManager.CrosshairDynamic ? "DYNAMIC" : "STATIC"));
            SetBtnText(chDotBtn, "CENTER DOT: " + (GameSettingsManager.CrosshairDot ? "ON" : "OFF"));

            if (chSizeValueText != null) chSizeValueText.text = Mathf.RoundToInt(GameSettingsManager.CrosshairSize).ToString();
            if (chThickValueText != null) chThickValueText.text = Mathf.RoundToInt(GameSettingsManager.CrosshairThickness).ToString();
            if (chGapValueText != null) chGapValueText.text = Mathf.RoundToInt(GameSettingsManager.CrosshairGap).ToString();

            // Live Crosshair Preview
            Color col = GameSettingsManager.CurrentCrosshairColor;
            float sz = GameSettingsManager.CrosshairSize;
            float th = GameSettingsManager.CrosshairThickness;
            float gap = GameSettingsManager.CrosshairGap + sz * 0.5f;

            SetPreviewBar(previewChTop, new Vector2(th, sz), new Vector2(0, gap), col);
            SetPreviewBar(previewChBottom, new Vector2(th, sz), new Vector2(0, -gap), col);
            SetPreviewBar(previewChLeft, new Vector2(sz, th), new Vector2(-gap, 0), col);
            SetPreviewBar(previewChRight, new Vector2(sz, th), new Vector2(gap, 0), col);
            if (previewChDot != null)
            {
                previewChDot.gameObject.SetActive(GameSettingsManager.CrosshairDot);
                previewChDot.sizeDelta = new Vector2(th + 1f, th + 1f);
                Image img = previewChDot.GetComponent<Image>();
                if (img != null) img.color = col;
            }
        }

        private void SetBtnText(Button btn, string text)
        {
            if (btn == null) return;
            Text t = btn.GetComponentInChildren<Text>();
            if (t != null) t.text = text;
        }

        private void SetPreviewBar(RectTransform rt, Vector2 size, Vector2 pos, Color col)
        {
            if (rt == null) return;
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            Image img = rt.GetComponent<Image>();
            if (img != null) img.color = col;
        }

        private void InitSettingsDefaults()
        {
            if (sensitivitySlider != null)
            {
                sensitivitySlider.minValue = 0.5f;
                sensitivitySlider.maxValue = 5.0f;
                sensitivitySlider.value = PlayerPrefs.HasKey("CS2_Set_Sensitivity")
                    ? Mathf.Clamp(PlayerPrefs.GetFloat("CS2_Set_Sensitivity"), 0.5f, 5.0f)
                    : (_playerMovement != null ? _playerMovement.mouseSensitivity : 2.0f);
                OnSensitivityChanged(sensitivitySlider.value);
            }

            if (fovSlider != null)
            {
                fovSlider.minValue = 65f;
                fovSlider.maxValue = 100f;
                fovSlider.value = PlayerPrefs.HasKey("CS2_Set_Fov")
                    ? Mathf.Clamp(PlayerPrefs.GetFloat("CS2_Set_Fov"), 65f, 100f)
                    : (_weaponController != null ? _weaponController.defaultFov : 75f);
                OnFovChanged(fovSlider.value);
            }

            if (volumeSlider != null)
            {
                volumeSlider.minValue = 0f;
                volumeSlider.maxValue = 1f;
                volumeSlider.value = PlayerPrefs.HasKey("CS2_Set_Volume")
                    ? Mathf.Clamp01(PlayerPrefs.GetFloat("CS2_Set_Volume"))
                    : AudioListener.volume;
                OnVolumeChanged(volumeSlider.value);
            }

            if (chSizeSlider != null) { chSizeSlider.minValue = 4f; chSizeSlider.maxValue = 22f; chSizeSlider.value = GameSettingsManager.CrosshairSize; }
            if (chThickSlider != null) { chThickSlider.minValue = 1f; chThickSlider.maxValue = 6f; chThickSlider.value = GameSettingsManager.CrosshairThickness; }
            if (chGapSlider != null) { chGapSlider.minValue = 0f; chGapSlider.maxValue = 18f; chGapSlider.value = GameSettingsManager.CrosshairGap; }
        }

        private void RefreshSkinsUI()
        {
            WeaponSkinId active = WeaponSkinManager.ActiveSkin;
            if (activeSkinLabel != null)
            {
                activeSkinLabel.text = "Equipped Skin: " + WeaponSkinManager.GetSkinDisplayName(active);
            }

            if (skinButtons != null)
            {
                for (int i = 0; i < skinButtons.Length; i++)
                {
                    if (skinButtons[i] == null) continue;
                    Image img = skinButtons[i].GetComponent<Image>();
                    if (img != null)
                    {
                        bool isSelected = ((WeaponSkinId)i == active);
                        img.color = isSelected ? new Color(0.90f, 0.58f, 0.12f, 1f) : new Color(0.16f, 0.20f, 0.26f, 0.95f);
                    }
                }
            }
        }

        internal void PreviewArena(string mapId)
        {
            if (_gameManager == null || _gameManager.IsOnlineMatch || _gameManager.maps == null) return;
            for (int i=0;i<_gameManager.maps.Length;i++)
                if (_gameManager.maps[i] != null && _gameManager.maps[i].mapId == mapId)
                {
                    SelectMap(i); ShowTab(0); PlayClick(); return;
                }
        }

        private void RefreshKeybindsUI()
        {
            if (keybindValueTexts != null)
            {
                for (int i = 0; i < keybindValueTexts.Length; i++)
                {
                    if (keybindValueTexts[i] == null) continue;
                    GameAction act = (GameAction)i;
                    if (_listeningAction.HasValue && _listeningAction.Value == act)
                    {
                        keybindValueTexts[i].text = "[ PRESS KEY... ]";
                        keybindValueTexts[i].color = new Color(1f, 0.85f, 0.25f);
                    }
                    else
                    {
                        keybindValueTexts[i].text = KeybindManager.GetKey(act).ToString();
                        keybindValueTexts[i].color = Color.white;
                    }
                }
            }

            if (scrollJumpToggleText != null)
            {
                scrollJumpToggleText.text = KeybindManager.ScrollWheelJump
                    ? "SCROLL WHEEL DOWN = JUMP (BHOP): ON"
                    : "SCROLL WHEEL DOWN = JUMP (BHOP): OFF";
            }
            if (scrollJumpToggleBtn != null)
            {
                Image img = scrollJumpToggleBtn.GetComponent<Image>();
                if (img != null)
                {
                    img.color = KeybindManager.ScrollWheelJump
                        ? new Color(0.18f, 0.62f, 0.34f, 1f)
                        : new Color(0.22f, 0.24f, 0.28f, 1f);
                }
            }
        }

        private void AnimateMenuCamera()
        {
            if (menuCamera == null) return;
            _orbitAngle += Time.deltaTime * 6.5f;
            float rad = _orbitAngle * Mathf.Deg2Rad;
            MapDefinition map = _gameManager != null ? _gameManager.ActiveMap : null;
            Vector3 pivot = map != null ? map.menuCamCenter : new Vector3(12f, 2f, -4f);
            float radius = map != null ? map.menuCamRadius : 26f;
            float height = map != null ? map.menuCamHeight : 12.5f;
            menuCamera.transform.position = pivot + new Vector3(Mathf.Cos(rad) * radius, height + Mathf.Sin(rad * 1.5f) * 1.5f, Mathf.Sin(rad) * radius);
            menuCamera.transform.LookAt(pivot + Vector3.up * 1.5f);
        }

        private GameObject _mapCatalog;
        private Button _mapCatalogOpener, _mapCatalogBack;
        private RawImage _mapCatalogPreview;
        private Text _mapCatalogCaption;
        private int _mapBeforeCatalog;
        private bool _catalogApply, _catalogOnline;
        internal void ShowArenaCapture(Texture image)
        {
            if (_mapCatalogPreview == null) return;
            _mapCatalogPreview.texture = image;
            _mapCatalogPreview.enabled = image != null;
        }
        private Text _offlineMapLabel, _relayArenaLabel;
        internal bool IsMapCatalogOpen => _mapCatalog != null && _mapCatalog.activeInHierarchy;

        private void BuildExpansionMapPicker()
        {
            if (playMapNameText == null || playMapNameText.transform.parent == null) return;
            Button open = CreateMapCatalogButton(playMapNameText.transform.parent, "MapCatalog", "VER TODOS OS MAPAS",
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(-14, -10), new Vector2(176, 34));
            _offlineMapLabel = open.GetComponentInChildren<Text>(true);
            open.onClick.AddListener(() => OpenMapCatalog(open, false));
            var name = playMapNameText.rectTransform;
            name.sizeDelta = new Vector2(Mathf.Min(310, name.sizeDelta.x), name.sizeDelta.y);
            playMapNameText.resizeTextForBestFit = true;
            playMapNameText.resizeTextMinSize = 17;
            playMapNameText.resizeTextMaxSize = 25;
        }

        private void BuildRelayMapPicker()
        {
            if (onlineTabPanel == null || playMapNameText == null) return;
            Button open = CreateMapCatalogButton(onlineTabPanel.transform, "RelayMapCatalog", "VER TODOS OS MAPAS",
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(-21, -16), new Vector2(207, 40));
            _relayArenaLabel = open.GetComponentInChildren<Text>(true);
            open.onClick.AddListener(() => OpenMapCatalog(open, true));
        }

        private Button CreateMapCatalogButton(Transform parent, string name, string title, Vector2 anchor, Vector2 pivot,
            Vector2 offset, Vector2 size)
        {
            var node = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            var rt = (RectTransform)node.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
            var image = node.GetComponent<Image>();
            image.color = new Color32(42, 60, 74, 255);
            var button = node.GetComponent<Button>();
            button.targetGraphic = image;
            var label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(rt, false);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(5, 0);
            label.rectTransform.offsetMax = new Vector2(-5, 0);
            label.font = playMapNameText?.font ?? onlineStatusText?.font
                ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 17;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 12;
            label.resizeTextMaxSize = 17;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;
            label.text = title;
            return button;
        }

        private void OpenModelEditor()
        {
            if (_weaponController == null || settingsTabPanel == null) return;
            var panel = new GameObject("Modelo em primeira pessoa", typeof(RectTransform), typeof(Image));
            var root = (RectTransform)panel.transform;
            root.SetParent(settingsTabPanel.transform, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            panel.GetComponent<Image>().color = new Color32(18,28,38,255);
            var preview = new GameObject("Prévia", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            preview.transform.SetParent(root, false);
            preview.rectTransform.sizeDelta = new Vector2(576,324);
            preview.rectTransform.anchoredPosition = new Vector2(212,28);
            var camera = new GameObject("Câmera de prévia").AddComponent<Camera>();
            camera.enabled = false;
            camera.transform.SetParent(root, true);
            camera.transform.position = Vector3.up * 1000;
            camera.transform.rotation = Quaternion.identity;
            camera.nearClipPlane = .015f;
            camera.farClipPlane = 3;
            camera.fieldOfView = playerCamera != null ? playerCamera.fieldOfView : 75;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(48,65,79,255);
            var texture = new RenderTexture(640,360,16);
            camera.targetTexture = texture;
            preview.texture = texture;
            panel.AddComponent<ModelPreviewLifetime>().Bind(camera, texture);
            var labels = new Text[4];
            string[] names = { "Lateral", "Altura", "Distância", "Tamanho" };
            void Refresh()
            {
                for (int i=0; i<4; i++)
                    labels[i].text = names[i] + "   " + (i == 3 ? $"{GameSettingsManager.ModelScale:P0}" :
                        $"{GameSettingsManager.ModelOffset[i]*100:+0;-0;0} cm");
                _weaponController.RenderPreview(camera);
            }
            void Adjust(int i, int sign)
            {
                Vector3 offset = GameSettingsManager.ModelOffset;
                float scale = GameSettingsManager.ModelScale;
                if (i == 3) scale += sign * .05f;
                else offset[i] += sign * .01f;
                GameSettingsManager.SetModel(offset, scale);
                Refresh();
            }
            Button ActionButton(string text, int x, int y, int width) =>
                CreateMapCatalogButton(root, text, text, Vector2.one*.5f, Vector2.one*.5f,
                    new Vector2(x,y),new Vector2(width,48));
            for (int i=0; i<4; i++)
            {
                int index = i, y = 152 - i*78;
                labels[i] = MirageHudExtras.AddLabel(root,names[i],null,18,Vector2.one*.5f,
                    new Vector2(-285,y),new Vector2(245,44),TextAnchor.MiddleCenter);
                ActionButton("−",-450,y,60).onClick.AddListener(() => Adjust(index,-1));
                ActionButton("+",-120,y,60).onClick.AddListener(() => Adjust(index,1));
            }
            ActionButton("RESTAURAR PADRÃO",-280,-210,260).onClick.AddListener(() =>
            { GameSettingsManager.SetModel(Vector3.zero,1); Refresh(); });
            ActionButton("CONCLUIR",214,-210,250).onClick.AddListener(() => Destroy(panel));
            Refresh();
        }

        internal void CloseMapCatalog()
        {
            if (_mapCatalog == null) return;
            GameObject old = _mapCatalog;
            _mapCatalog = null;
            _mapCatalogPreview = null;
            _mapCatalogCaption = null;
            var net = OnlineMultiplayerManager.Instance;
            if (!_catalogApply && _mapBeforeCatalog != _selectedMapIndex &&
                (!_catalogOnline || net == null || (!net.IsConnecting && !net.IsOnlineActive)))
                SelectMap(_mapBeforeCatalog);
            old.SetActive(false);
            Destroy(old);
            if (_mapCatalogOpener != null && _mapCatalogOpener.gameObject.activeInHierarchy)
                _mapCatalogOpener.Select();
        }

        private void OpenMapCatalog(Button opener, bool online)
        {
            if (mainMenuRoot == null || _gameManager == null || _gameManager.maps == null) return;
            var net = OnlineMultiplayerManager.Instance;
            if (online && net != null && (net.IsConnecting || net.IsOnlineActive)) return;
            CloseMapCatalog();
            _mapCatalogOpener = opener;
            _mapBeforeCatalog = _selectedMapIndex;
            _catalogApply = false;
            _catalogOnline = online;
            _mapCatalog = new GameObject("Todos os mapas", typeof(RectTransform), typeof(Image));
            var root = (RectTransform)_mapCatalog.transform;
            root.SetParent(mainMenuRoot.transform, false);
            root.SetAsLastSibling();
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            _mapCatalog.GetComponent<Image>().color = new Color32(17, 27, 38, 252);

            var previewFrame = new GameObject("Quadro da captura da arena", typeof(RectTransform));
            var frameBounds = (RectTransform)previewFrame.transform;
            frameBounds.SetParent(root, false);
            frameBounds.anchorMin = new Vector2(.55f, .41f);
            frameBounds.anchorMax = new Vector2(.87f, .73f);
            frameBounds.offsetMin = frameBounds.offsetMax = Vector2.zero;
            var preview = new GameObject("Captura feita na arena", typeof(RectTransform), typeof(RawImage));
            preview.transform.SetParent(frameBounds, false);
            _mapCatalogPreview = preview.GetComponent<RawImage>();
            _mapCatalogPreview.raycastTarget = false;
            _mapCatalogPreview.enabled = false;
            var fit = preview.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 16f / 9f;
            var frame = new GameObject("Ficha da arena", typeof(RectTransform), typeof(Text));
            var title = (RectTransform)frame.transform;
            title.SetParent(root, false);
            title.anchorMin = new Vector2(.56f, .24f);
            title.anchorMax = new Vector2(.87f, .38f);
            title.offsetMin = title.offsetMax = Vector2.zero;
            _mapCatalogCaption = frame.GetComponent<Text>();
            _mapCatalogCaption.font = playMapNameText?.font ?? onlineStatusText?.font
                ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _mapCatalogCaption.fontSize = 18;
            _mapCatalogCaption.resizeTextForBestFit = true;
            _mapCatalogCaption.resizeTextMinSize = 11;
            _mapCatalogCaption.resizeTextMaxSize = 18;
            _mapCatalogCaption.alignment = TextAnchor.UpperCenter;
            _mapCatalogCaption.color = Color.white;
            _mapCatalogCaption.raycastTarget = false;
            RefreshArenaCaption(_gameManager.ActiveMap);

            int visible = 0;
            var buttons = new System.Collections.Generic.List<Button>(8);
            for (int i = 0; i < _gameManager.maps.Length; i++)
            {
                var map = _gameManager.maps[i];
                if (map == null || map.mapId == "training") continue;
                int index = i;
                float x = visible % 2 == 0 ? -.5f : .5f;
                Button row = CreateMapCatalogButton(root, "Map-" + map.mapId, map.displayName,
                    new Vector2(.29f, .53f), new Vector2(.5f, .5f),
                    new Vector2(x * 167, 102 - (visible / 2) * 45), new Vector2(157, 40));
                if (i == _selectedMapIndex) row.image.color = new Color32(87, 71, 39, 255);
                row.onClick.AddListener(() =>
                {
                    var current = OnlineMultiplayerManager.Instance;
                    if (online && current != null && (current.IsConnecting || current.IsOnlineActive))
                    {
                        CloseMapCatalog();
                        return;
                    }
                    PlayClick();
                    SelectMap(index);
                    RefreshArenaCaption(_gameManager.ActiveMap);
                });
                buttons.Add(row);
                visible++;
            }
            _mapCatalogBack = CreateMapCatalogButton(root, "Fechar", "VOLTAR",
                new Vector2(.29f, .53f), new Vector2(.5f, .5f), new Vector2(-82f, -126), new Vector2(157, 44));
            _mapCatalogBack.onClick.AddListener(CloseMapCatalog);
            var confirm = CreateMapCatalogButton(root, "Confirmar arena", "USAR ESTE MAPA",
                new Vector2(.29f, .53f), new Vector2(.5f, .5f), new Vector2(82f, -126), new Vector2(157, 44));
            confirm.onClick.AddListener(() => { _catalogApply = true; CloseMapCatalog(); });
            buttons.Add(confirm);
            buttons.Add(_mapCatalogBack);
            // Prevent controller navigation from escaping through the overlay to background buttons.
            for (int i = 0; i < buttons.Count; i++)
            {
                var nav = buttons[i].navigation;
                nav.mode = Navigation.Mode.Explicit;
                nav.selectOnUp = buttons[(i + buttons.Count - 1) % buttons.Count];
                nav.selectOnDown = buttons[(i + 1) % buttons.Count];
                nav.selectOnLeft = buttons[(i + buttons.Count - 1) % buttons.Count];
                nav.selectOnRight = buttons[(i + 1) % buttons.Count];
                buttons[i].navigation = nav;
            }
            if (buttons.Count > 0) buttons[0].Select();
        }

        private void RefreshArenaCaption(MapDefinition map)
        {
            if (_mapCatalogCaption == null || map == null) return;
            string modes = _catalogOnline
                ? MirageMatchPoolSelection.Current == MirageMatchPool.Protected ? "RELAY PROTEGIDO" : "RELAY ABERTO"
                : "COMPETITIVO  ·  WINGMAN  ·  MATA-MATA";
            _mapCatalogCaption.text = map.displayName + "\n" + modes + "\n" + map.subtitle;
            if (_mapCatalogPreview != null)
            {
                _mapCatalogPreview.texture = null;
                _mapCatalogPreview.enabled = false;
            }
        }

        private void SelectMap(int index)
        {
            _selectedMapIndex = index;
            _gameManager?.SelectMap(index);
            if (_gameManager != null) _selectedMapIndex = _gameManager.ActiveMapIndex;
            MapDefinition active = _gameManager != null ? _gameManager.ActiveMap : null;

            if (playMapNameText != null && active != null) playMapNameText.text = active.displayName;
            if (playMapInfoText != null && active != null) playMapInfoText.text = active.subtitle;

            int count = 0;
            if (_gameManager?.maps != null)
                foreach (var map in _gameManager.maps)
                    if (map != null && map.mapId != "training") count++;
            if (_offlineMapLabel != null) _offlineMapLabel.text = $"{count} MAPAS · VER LISTA";
            if (_relayArenaLabel != null) _relayArenaLabel.text = $"{count} MAPAS · VER LISTA";
            UpdateMapButtonHighlights(playMapButtons, _selectedMapIndex);
            UpdateMapButtonHighlights(onlineMapButtons, _selectedMapIndex);
        }

        private void UpdateMapButtonHighlights(Button[] buttons, int activeIdx)
        {
            if (buttons == null) return;
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] == null) continue;
                Image img = buttons[i].GetComponent<Image>();
                if (img != null)
                {
                    img.color = (i == activeIdx)
                        ? new Color(0.90f, 0.58f, 0.12f, 1f)
                        : new Color(0.16f, 0.20f, 0.26f, 0.95f);
                }
            }
        }

        private void ShowTab(int idx)
        {
            CloseMapCatalog();
            _listeningAction = null;
            if (playTabPanel != null) playTabPanel.SetActive(idx == 0);
            if (skinsTabPanel != null) skinsTabPanel.SetActive(idx == 1);
            if (settingsTabPanel != null) settingsTabPanel.SetActive(idx == 2);
            if (controlsTabPanel != null) controlsTabPanel.SetActive(idx == 3);
            if (idx != 4) _customRoomBrowser?.Hide();
            if (onlineTabPanel != null) onlineTabPanel.SetActive(idx == 4);
            if (idx == 4 && MirageMatchPoolSelection.Current == MirageMatchPool.Protected)
            {
                HideUgsLobbyPanels();
                if (hostOnlineBtn != null) hostOnlineBtn.interactable = true;
                if (onlineCopyCodeBtn != null) onlineCopyCodeBtn.interactable = true;
                if (onlinePasteCodeBtn != null) onlinePasteCodeBtn.interactable = true;
                if (onlineJoinCodeInput != null) onlineJoinCodeInput.interactable = true;
                if (joinOnlineBtn != null)
                    SetBtnText(joinOnlineBtn, OnlineMultiplayerManager.Instance?.IsConnecting == true ? "CANCELAR CONEXÃO" : "ENTRAR EM SALA EAC");
                if (onlineStatusText != null)
                    onlineStatusText.text = "Relay protegido (1v1): crie uma sala ou cole o código do outro jogador.";
                UpdateEpicSignInUi();
            }

            SetTabHighlight(tabPlayBtn, idx == 0);
            SetTabHighlight(tabSkinsBtn, idx == 1);
            SetTabHighlight(tabSettingsBtn, idx == 2);
            SetTabHighlight(tabControlsBtn, idx == 3);
            SetTabHighlight(tabOnlineBtn, idx == 4);
        }

        private void UpdateEpicSignInUi()
        {
            _lastEpicSignIn = MirageEacRuntime.EpicSignIn;
            if (_lastEpicSignIn == MirageEpicSignIn.NotRequested) return;
            bool ready = _lastEpicSignIn == MirageEpicSignIn.SignedIn;
            if (hostOnlineBtn != null) hostOnlineBtn.interactable = ready;
            if (joinOnlineBtn != null) joinOnlineBtn.interactable = ready;
            if (onlineStatusText != null) onlineStatusText.text = MirageEacRuntime.AccountStatusText;
        }

        private bool AwaitingLauncherSignIn()
        {
            var state = MirageEacRuntime.EpicSignIn;
            if (MirageMatchPoolSelection.Current != MirageMatchPool.Protected ||
                state == MirageEpicSignIn.SignedIn || state == MirageEpicSignIn.NotRequested) return false;
            UpdateEpicSignInUi();
            return true;
        }

        private void OnDestroy()
        {
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net != null)
            {
                net.OnStatusChanged -= HandleOnlineStatusChanged;
                net.OnHostReady -= HandleOnlineHostReady;
                net.OnClientJoined -= HandleOnlineClientJoined;
                net.OnConnectionFailed -= HandleOnlineConnectionFailed;
            }
        }

        private void OnHostOnlineClicked()
        {
            PlayClick();
            if (MirageMatchPoolSelection.Current == MirageMatchPool.Open && _customRoomBrowser != null)
            {
                _customRoomBrowser.Show();
                return;
            }
            if (AwaitingLauncherSignIn()) return;
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance ?? FindFirstObjectByType<OnlineMultiplayerManager>();
            if (net == null) return;

            if (net.IsHost && !string.IsNullOrEmpty(net.InviteCode))
            {
                if (MirageMatchPoolSelection.Current != MirageMatchPool.Protected || net.IsJoined)
                    EnterOnlineMatchGameplay();
                return;
            }

            string pName = onlineNameInput != null && !string.IsNullOrWhiteSpace(onlineNameInput.text) ? onlineNameInput.text : "Host";
            string mapId = (_gameManager != null && _gameManager.ActiveMap != null) ? _gameManager.ActiveMap.mapId : "mirage";
            if (onlineRoomCodeDisplay != null) onlineRoomCodeDisplay.text = "Gerando código...";
            if (onlineStatusText != null) onlineStatusText.text = "Criando sala online (aguarde)...";
            net.StartHostAsync(pName, _selectedOnlineTeam, mapId);
        }

        public void SearchProtectedMatch()
        {
            if (MirageMatchPoolSelection.Current != MirageMatchPool.Protected) return;
            ShowTab(4);
            if (!string.IsNullOrWhiteSpace(onlineJoinCodeInput?.text))
                OnJoinOnlineClicked();
            else
            {
                var net = OnlineMultiplayerManager.Instance ?? FindFirstObjectByType<OnlineMultiplayerManager>();
                net?.JoinProtectedDedicated(GetOnlinePlayerName(), _selectedOnlineTeam,
                    _gameManager?.ActiveMap?.mapId ?? "mirage");
            }
        }

        private void OnJoinOnlineClicked()
        {
            PlayClick();
            if (AwaitingLauncherSignIn()) return;
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance ?? FindFirstObjectByType<OnlineMultiplayerManager>();
            if (net == null) return;

            bool isProtected = MirageMatchPoolSelection.Current == MirageMatchPool.Protected;
            if (net.HasRoomOffer)
            {
                net.AcceptRoomOffer();
                if (onlineStatusText != null) onlineStatusText.text = "Entrada confirmada. Conectando com as regras exibidas…";
                return;
            }
            if (net.IsConnecting)
            {
                if (isProtected)
                {
                    net.Disconnect();
                    HandleOnlineStatusChanged("Busca EAC cancelada.");
                }
                return;
            }
            string code = onlineJoinCodeInput != null ? onlineJoinCodeInput.text : "";
            string pName = onlineNameInput != null && !string.IsNullOrWhiteSpace(onlineNameInput.text) ? onlineNameInput.text : "Jogador";
            if (onlineStatusText != null) onlineStatusText.text = "Conectando à sala...";
            net.JoinByCodeWithCountdown(code, pName, _selectedOnlineTeam);
            if (isProtected) RefreshProtectedButton();
        }

        private void OnCopyRoomCodeClicked()
        {
            PlayClick();
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance ?? FindFirstObjectByType<OnlineMultiplayerManager>();
            if (net == null || string.IsNullOrEmpty(net.InviteCode))
            {
                if (onlineStatusText != null) onlineStatusText.text = "Crie uma sala primeiro para gerar o código.";
                return;
            }
            GUIUtility.systemCopyBuffer = net.InviteCode;
            if (onlineStatusText != null) onlineStatusText.text = "Código copiado! Envie para seus amigos colarem na aba ONLINE.";
            HUDController hud = FindFirstObjectByType<HUDController>();
            hud?.ShowWarningToast("CÓDIGO DA SALA COPIADO!", new Color(0.35f, 0.95f, 0.55f), 2.5f);
        }

        private void OnPasteRoomCodeClicked()
        {
            PlayClick();
            string clip = GUIUtility.systemCopyBuffer;
            if (string.IsNullOrWhiteSpace(clip))
            {
                if (onlineStatusText != null) onlineStatusText.text = "Área de transferência vazia.";
                return;
            }
            if (onlineJoinCodeInput != null) onlineJoinCodeInput.text = clip.Trim();
            if (MirageMatchPoolSelection.Current == MirageMatchPool.Protected ||
                OnlineMultiplayerManager.TryParseInviteCode(clip, out _, out _))
            {
                if (onlineStatusText != null) onlineStatusText.text = "Código colado! Clique em ENTRAR NA SALA.";
            }
            else
            {
                if (onlineStatusText != null) onlineStatusText.text = "Use o convite AB-XXXXXX de uma sala aberta no Unity Relay.";
            }
        }

        private void RefreshProtectedButton()
        {
            if (MirageMatchPoolSelection.Current == MirageMatchPool.Protected && joinOnlineBtn != null)
                SetBtnText(joinOnlineBtn, OnlineMultiplayerManager.Instance?.IsConnecting == true ? "CANCELAR CONEXÃO" : "ENTRAR EM SALA EAC");
        }

        private void HandleOnlineStatusChanged(string msg)
        {
            var net = OnlineMultiplayerManager.Instance;
            if (onlineStatusText != null)
                onlineStatusText.text = net?.HasRoomOffer == true && net.CurrentRoomRules != null
                    ? "PRÉVIA DA SALA\n" + net.CurrentRoomRules.Summary + "\nClique ENTRAR novamente para confirmar."
                    : msg;
            RefreshProtectedButton();
        }

        private void HandleOnlineHostReady(string inviteCode)
        {
            if (OnlineMultiplayerManager.Instance?.IsDedicatedServer == true) return;
            if (onlineRoomCodeDisplay != null) onlineRoomCodeDisplay.text = inviteCode;
            if (MirageMatchPoolSelection.Current == MirageMatchPool.Protected)
            {
                GUIUtility.systemCopyBuffer = inviteCode;
                if (onlineStatusText != null) onlineStatusText.text = "Código copiado. Aguardando o outro jogador ser validado.";
                return;
            }
            if (onlineStatusText != null) onlineStatusText.text = "Sala criada e código copiado! Entrando no mapa...";
            EnterOnlineMatchGameplay();
            HUDController hud = FindFirstObjectByType<HUDController>();
            hud?.ShowWarningToast("SALA CRIADA! CÓDIGO COPIADO (ESC PARA COPIAR DE NOVO)", new Color(0.35f, 0.95f, 0.55f), 4.5f);
        }

        private void HandleOnlineClientJoined()
        {
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net != null && !string.IsNullOrEmpty(net.CurrentMapId))
            {
                _gameManager?.SelectMapById(net.CurrentMapId);
            }
            EnterOnlineMatchGameplay();
        }

        private void HandleOnlineConnectionFailed(string reason)
        {
            if (onlineStatusText != null) onlineStatusText.text = reason;
            if (!_inMainMenu)
            {
                ShowMainMenu();
                ShowTab(4);
                if (onlineStatusText != null) onlineStatusText.text = reason;
            }
        }

        private void EnterOnlineMatchGameplay()
        {
            if (MirageLoadingOverlay.Begin(this, _gameManager?.ActiveMap?.displayName ?? "MIRAGE", EnterOnlineMatchGameplay,
                    () => OnlineMultiplayerManager.Instance?.IsOnlineActive == true)) return;
            _inMainMenu = false;
            _isPaused = false;
            _listeningAction = null;
            Time.timeScale = 1f;

            if (mainMenuRoot != null) mainMenuRoot.SetActive(false);
            if (pauseMenuRoot != null) pauseMenuRoot.SetActive(false);
            if (gameplayHudRoot != null) gameplayHudRoot.SetActive(true);

            if (menuCamera != null) menuCamera.gameObject.SetActive(false);
            if (playerCamera != null) playerCamera.gameObject.SetActive(true);

            _playerMovement?.SetInputEnabled(true);
            _weaponController?.SetCanShoot(true);
            var online = OnlineMultiplayerManager.Instance;
            if (online?.HasRoomRuntime == true) online.NotifyRoomGameplayReady();
            else _gameManager?.StartOnlineMatch(online?.LocalTeam ?? _selectedOnlineTeam);
        }

        #region UGS Lobby Integration
        private CustomRoomBrowserPanel _customRoomBrowser;

        private void BindUgsLobbyUi()
        {
            if (onlineTabPanel != null && MirageMatchPoolSelection.Current == MirageMatchPool.Open)
            {
                Font font = onlineStatusText?.font ?? playMapNameText?.font;
                _customRoomBrowser = CustomRoomBrowserPanel.Mount(onlineTabPanel.transform, font,
                    GetOnlinePlayerName, GetSelectedOnlineTeam, GetSelectedMapId,
                    () => _gameManager?.ActiveMap?.displayName ?? "Mirage", button => OpenMapCatalog(button, true));
                Button browse = CreateMapCatalogButton(onlineTabPanel.transform, "BrowseRooms",
                    "SALAS PERSONALIZADAS", new Vector2(0, 1), new Vector2(0, 1),
                    new Vector2(21, -16), new Vector2(226, 40));
                browse.onClick.AddListener(() => { PlayClick(); _customRoomBrowser.Show(); });
            }
            if (ugsCreateRoomBtn != null)
            {
                ugsCreateRoomBtn.onClick.RemoveListener(OnUgsCreateRoomClicked);
                ugsCreateRoomBtn.onClick.AddListener(OnUgsCreateRoomClicked);
            }

            if (ugsJoinRoomBtn != null)
            {
                ugsJoinRoomBtn.onClick.RemoveListener(OnUgsJoinRoomClicked);
                ugsJoinRoomBtn.onClick.AddListener(OnUgsJoinRoomClicked);
            }

            if (ugsRefreshLobbyBtn != null)
            {
                ugsRefreshLobbyBtn.onClick.RemoveListener(OnUgsRefreshLobbyClicked);
                ugsRefreshLobbyBtn.onClick.AddListener(OnUgsRefreshLobbyClicked);
            }

            if (ugsLeaveLobbyBtn != null)
            {
                ugsLeaveLobbyBtn.onClick.RemoveListener(OnUgsLeaveLobbyClicked);
                ugsLeaveLobbyBtn.onClick.AddListener(OnUgsLeaveLobbyClicked);
            }

            // Non-breaking: optional init hook for UGS panel controllers when present.
            SendUgsPanelMessage(lobbyRoomListPresenter, "BindMainMenu", this);
            SendUgsPanelMessage(createRoomPanelController, "BindMainMenu", this);
            SendUgsPanelMessage(joinRoomPanelController, "BindMainMenu", this);
            SendUgsPanelMessage(partyLobbyPanelController, "BindMainMenu", this);
        }

        private static void SendUgsPanelMessage(Component panel, string methodName, object arg = null)
        {
            if (panel == null || string.IsNullOrEmpty(methodName)) return;
            if (arg == null) panel.SendMessage(methodName, SendMessageOptions.DontRequireReceiver);
            else panel.SendMessage(methodName, arg, SendMessageOptions.DontRequireReceiver);
        }

        private static void SetUgsPanelVisible(Component panel, bool visible)
        {
            if (panel == null) return;
            // Prefer panel-provided show/hide hooks; fall back to GameObject active state.
            SendUgsPanelMessage(panel, visible ? "ShowPanel" : "HidePanel");
            if (panel.gameObject.activeSelf != visible)
                panel.gameObject.SetActive(visible);
        }

        private void OnUgsCreateRoomClicked()
        {
            PlayClick();
            ShowUgsCreateRoomPanel();
        }

        private void OnUgsJoinRoomClicked()
        {
            PlayClick();
            ShowUgsJoinRoomPanel();
        }

        private void OnUgsRefreshLobbyClicked()
        {
            PlayClick();
            SendUgsPanelMessage(lobbyRoomListPresenter, "RefreshList");
            SendUgsPanelMessage(lobbyRoomListPresenter, "Refresh");
        }

        private void OnUgsLeaveLobbyClicked()
        {
            PlayClick();
            SendUgsPanelMessage(partyLobbyPanelController, "LeaveLobby");
            SendUgsPanelMessage(partyLobbyPanelController, "Leave");
            HideUgsLobbyPanels();
        }

        public void ShowUgsLobbyRoot(bool show)
        {
            if (ugsLobbyPanelRoot != null) ugsLobbyPanelRoot.SetActive(show && MirageMatchPoolSelection.Current == MirageMatchPool.Open);
        }

        public void ShowUgsCreateRoomPanel()
        {
            ShowUgsLobbyRoot(true);
            SetUgsPanelVisible(createRoomPanelController, true);
            SetUgsPanelVisible(joinRoomPanelController, false);
        }

        public void ShowUgsJoinRoomPanel()
        {
            ShowUgsLobbyRoot(true);
            SetUgsPanelVisible(joinRoomPanelController, true);
            SetUgsPanelVisible(createRoomPanelController, false);
        }

        public void ShowUgsPartyLobbyPanel()
        {
            ShowUgsLobbyRoot(true);
            SetUgsPanelVisible(partyLobbyPanelController, true);
        }

        public void HideUgsLobbyPanels()
        {
            SetUgsPanelVisible(createRoomPanelController, false);
            SetUgsPanelVisible(joinRoomPanelController, false);
            SetUgsPanelVisible(partyLobbyPanelController, false);
            ShowUgsLobbyRoot(false);
        }

        // Fallback wrappers so UGS lobby controllers can reuse the existing online flow without duplicating it.
        public void UgsHostFallback(string playerName, string team, string mapId)
        {
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance ?? FindFirstObjectByType<OnlineMultiplayerManager>();
            if (net == null) return;
            if (onlineStatusText != null) onlineStatusText.text = "Criando sala online (aguarde)...";
            net.StartHostAsync(playerName, team, mapId);
        }

        public void UgsJoinFallback(string joinCode, string playerName, string team)
        {
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance ?? FindFirstObjectByType<OnlineMultiplayerManager>();
            if (net == null) return;
            if (onlineStatusText != null) onlineStatusText.text = "Conectando à sala...";
            net.JoinByCodeAsync(joinCode, playerName, team);
        }

        public string GetSelectedOnlineTeam() => _selectedOnlineTeam;
        public string GetSelectedMapId()
        {
            return (_gameManager != null && _gameManager.ActiveMap != null) ? _gameManager.ActiveMap.mapId : "mirage";
        }

        public string GetOnlinePlayerName()
        {
            return onlineNameInput != null && !string.IsNullOrWhiteSpace(onlineNameInput.text) ? onlineNameInput.text : "Player";
        }

        public void SetOnlineStatus(string msg)
        {
            if (onlineStatusText != null) onlineStatusText.text = msg;
        }
        #endregion

        private void SetTabHighlight(Button btn, bool active)
        {
            if (btn == null) return;
            Image img = btn.GetComponent<Image>();
            if (img != null)
            {
                img.color = active ? new Color(0.90f, 0.58f, 0.12f, 1f) : new Color(0.14f, 0.17f, 0.22f, 0.9f);
            }
        }

        private void SelectDifficulty(int diff)
        {
            _selectedDifficulty = diff;
            SetDiffHighlight(diffEasyBtn, diff == 0);
            SetDiffHighlight(diffNormalBtn, diff == 1);
            SetDiffHighlight(diffHardBtn, diff == 2);

            if (difficultyDescText != null)
            {
                if (diff == 0) difficultyDescText.text = "EASY: 3 Bots  |  Relaxed aim  |  Great for bhop & warmup";
                else if (diff == 1) difficultyDescText.text = "NORMAL: 5 Bots  |  Balanced Competitive combat";
                else difficultyDescText.text = "PRO: 6 Bots  |  Sharp aim & fast fire rate";
            }
        }

        private void SetDiffHighlight(Button btn, bool active)
        {
            if (btn == null) return;
            Image img = btn.GetComponent<Image>();
            if (img != null)
            {
                img.color = active ? new Color(0.90f, 0.58f, 0.12f, 1f) : new Color(0.18f, 0.22f, 0.28f, 1f);
            }
        }

        public void ShowMainMenu()
        {
            _inMainMenu = true;
            _isPaused = false;
            _listeningAction = null;
            Time.timeScale = 1f;
            HideUgsLobbyPanels();

            if (mainMenuRoot != null) mainMenuRoot.SetActive(true);
            if (teamSelectRoot != null) teamSelectRoot.SetActive(false);
            if (gameplayHudRoot != null) gameplayHudRoot.SetActive(false);
            if (pauseMenuRoot != null) pauseMenuRoot.SetActive(false);

            if (menuCamera != null) menuCamera.gameObject.SetActive(true);
            if (playerCamera != null) playerCamera.gameObject.SetActive(false);

            _buyMenu?.SetOpen(false);
            _playerMovement?.SetInputEnabled(false);
            _weaponController?.SetCanShoot(false);
            _gameManager?.ReturnToMainMenu();

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            RefreshCompetitiveRankUI();
        }

        private void RefreshCompetitiveRankUI()
        {
            if (competitiveRankText == null) return;
            var p = CompetitiveRankManager.Profile;
            string div = CompetitiveRankManager.GetDivisionLabel(CompetitiveRankManager.CurrentDivision);
            competitiveRankText.text = $"TEMP {p.season}  •  {div}  •  {p.mmr} MMR  •  V:{p.totalWins} D:{p.totalLosses}";
        }

        private void OnTrainingArenaClicked()
        {
            if (MirageLoadingOverlay.Begin(this, "ARENA DE TREINO", OnTrainingArenaClicked)) return;
            PlayClick();
            _inMainMenu = false;
            _isPaused = false;
            _listeningAction = null;
            Time.timeScale = 1f;

            if (mainMenuRoot != null) mainMenuRoot.SetActive(false);
            if (teamSelectRoot != null) teamSelectRoot.SetActive(false);
            if (pauseMenuRoot != null) pauseMenuRoot.SetActive(false);
            if (gameplayHudRoot != null) gameplayHudRoot.SetActive(true);

            if (menuCamera != null) menuCamera.gameObject.SetActive(false);
            if (playerCamera != null) playerCamera.gameObject.SetActive(true);

            _playerMovement?.SetInputEnabled(true);
            _weaponController?.SetCanShoot(true);
            _gameManager?.StartTrainingMode();
        }

        private void OnStartMatchClicked()
        {
            PlayClick();
            if (teamSelectRoot != null)
            {
                if (mainMenuRoot != null) mainMenuRoot.SetActive(false);
                teamSelectRoot.SetActive(true);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                LaunchMatchWithTeam("CT");
            }
        }

        private void LaunchMatchWithTeam(string team)
        {
            if (MirageLoadingOverlay.Begin(this, _gameManager?.ActiveMap?.displayName ?? "MIRAGE", () => LaunchMatchWithTeam(team))) return;
            PlayClick();
            _inMainMenu = false;
            _isPaused = false;
            _listeningAction = null;
            Time.timeScale = 1f;

            if (mainMenuRoot != null) mainMenuRoot.SetActive(false);
            if (teamSelectRoot != null) teamSelectRoot.SetActive(false);
            if (pauseMenuRoot != null) pauseMenuRoot.SetActive(false);
            if (gameplayHudRoot != null) gameplayHudRoot.SetActive(true);

            if (menuCamera != null) menuCamera.gameObject.SetActive(false);
            if (playerCamera != null) playerCamera.gameObject.SetActive(true);

            _playerMovement?.SetInputEnabled(true);
            _weaponController?.SetCanShoot(true);

            int botCount = _selectedDifficulty == 0 ? 3 : (_selectedDifficulty == 1 ? 5 : 6);
            float inaccuracy = _selectedDifficulty == 0 ? 6.0f : (_selectedDifficulty == 1 ? 3.5f : 1.8f);
            float fireInterval = _selectedDifficulty == 0 ? 0.80f : (_selectedDifficulty == 1 ? 0.52f : 0.34f);

            _gameManager?.StartMatch(botCount, inaccuracy, fireInterval, team);
        }

        public void SetPaused(bool paused)
        {
            _isPaused = paused;
            bool onlineActive = OnlineMultiplayerManager.Instance != null && OnlineMultiplayerManager.Instance.IsOnlineActive;
            Time.timeScale = (paused && !onlineActive) ? 0f : 1f;

            if (!paused && settingsTabPanel != null && settingsTabPanel.activeSelf && !_inMainMenu)
            {
                CloseSettingsToPause();
            }
            if (!paused && controlsTabPanel != null && controlsTabPanel.activeSelf && !_inMainMenu)
            {
                CloseKeybindsToPause();
            }

            if (pauseCopyCodeBtn != null)
            {
                bool hasCode = onlineActive && !string.IsNullOrEmpty(OnlineMultiplayerManager.Instance.InviteCode);
                pauseCopyCodeBtn.gameObject.SetActive(hasCode);
            }

            if (pauseMenuRoot != null) pauseMenuRoot.SetActive(paused);
            _playerMovement?.SetInputEnabled(!paused);
            _weaponController?.SetCanShoot(!paused);
        }

        private void OnSensitivityChanged(float val)
        {
            val = Mathf.Clamp(val, 0.5f, 5f);
            PlayerPrefs.SetFloat("CS2_Set_Sensitivity", val);
            if (_playerMovement != null) _playerMovement.mouseSensitivity = val;
            if (sensitivityValueText != null) sensitivityValueText.text = val.ToString("0.0");
        }

        private void OnFovChanged(float val)
        {
            val = Mathf.Clamp(val, 65f, 100f);
            PlayerPrefs.SetFloat("CS2_Set_Fov", val);
            if (_weaponController != null) _weaponController.defaultFov = val;
            if (playerCamera != null) playerCamera.fieldOfView = val;
            if (fovValueText != null) fovValueText.text = Mathf.RoundToInt(val) + "°";
        }

        private void OnVolumeChanged(float val)
        {
            val = Mathf.Clamp01(val);
            PlayerPrefs.SetFloat("CS2_Set_Volume", val);
            AudioListener.volume = val;
            if (volumeValueText != null) volumeValueText.text = Mathf.RoundToInt(val * 100f) + "%";
        }

        public void StartWarmupQueue()
        {
            if (_warmupQueue == null)
                _warmupQueue = new WarmupQueueMachine();

            _warmupQueue.StartSearching();
            ShowQueueStatus($"WARMUP QUEUE: SEARCHING ({_selectedGameMode})", new Color(0.35f, 0.95f, 0.55f));
        }

        public void CancelWarmupQueue()
        {
            if (_warmupQueue == null)
                _warmupQueue = new WarmupQueueMachine();

            _warmupQueue.Reset();
            ShowQueueStatus("WARMUP QUEUE: CANCELLED", new Color(1f, 0.75f, 0.25f));
        }

        public void SetGameMode(string mode)
        {
            if (string.IsNullOrWhiteSpace(mode))
                return;

            try
            {
                object parsed = Enum.Parse(typeof(GameMode), mode, true);
                if (parsed is GameMode gm)
                {
                    SetGameMode((int)gm);
                    return;
                }
            }
            catch
            {
                // Fall through to integer parsing.
            }

            if (int.TryParse(mode, out int modeInt))
            {
                SetGameMode(modeInt);
                return;
            }

            ShowQueueStatus($"GAME MODE: INVALID ({mode})", new Color(1f, 0.45f, 0.35f));
        }

        public void SetGameMode(int mode)
        {
            if (!Enum.IsDefined(typeof(GameMode), mode))
            {
                ShowQueueStatus($"GAME MODE: INVALID ({mode})", new Color(1f, 0.45f, 0.35f));
                return;
            }

            _selectedGameMode = (GameMode)mode;
            _selectedGameModeRules = GameModeRules.ForMode(_selectedGameMode);
            if (_gameManager != null) _gameManager.SetGameMode(_selectedGameMode);
            ShowQueueStatus($"GAME MODE: {_selectedGameMode.ToString().ToUpperInvariant()}", new Color(0.35f, 0.85f, 1f));
        }

        private void ShowQueueStatus(string message, Color color)
        {
            if (onlineStatusText != null) onlineStatusText.text = message;
            HUDController hud = FindFirstObjectByType<HUDController>();
            hud?.ShowWarningToast(message, color, 2.5f);
        }

        private void PlayClick()
        {
            _audio?.PlaySound(SoundType.ScopeClick, 0.7f);
        }

        private void QuitGame()
        {
            Time.timeScale = 1f;
            Application.Quit();
        }
    }
}
