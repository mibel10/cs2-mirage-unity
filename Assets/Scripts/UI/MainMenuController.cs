using System;
using UnityEngine;
using UnityEngine.UI;
using CS2Prototype.Audio;
using CS2Prototype.Core;
using CS2Prototype.Multiplayer;
using CS2Prototype.Player;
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
        public InputField onlineIpInput;
        public InputField onlinePortInput;
        public Button onlineTeamToggleBtn;
        public Button hostOnlineBtn;
        public Button joinOnlineBtn;
        public Text onlineStatusText;

        [Header("Play Tab Controls")]
        public Button diffEasyBtn;
        public Button diffNormalBtn;
        public Button diffHardBtn;
        public Text difficultyDescText;
        public Button startMatchBtn;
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
        private string _selectedOnlineTeam = "CT";
        private bool _inMainMenu = true;
        private bool _isPaused;
        private float _orbitAngle;
        private GameAction? _listeningAction;

        public bool IsInMenuOrPaused => _inMainMenu || _isPaused;

        private void Awake()
        {
            _gameManager = FindFirstObjectByType<GameManager>();
            _playerMovement = FindFirstObjectByType<PlayerMovement>();
            _weaponController = FindFirstObjectByType<WeaponController>();
            _buyMenu = FindFirstObjectByType<BuyMenuController>();
            _audio = FindFirstObjectByType<ProceduralAudio>();
        }

        private void Start()
        {
            WeaponSkinManager.LoadSavedSkin();
            GameSettingsManager.LoadAndApply();
            BindEvents();
            InitSettingsDefaults();
            RefreshSkinsUI();
            RefreshKeybindsUI();
            RefreshSettingsUI();
            SelectDifficulty(1);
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
                    SetBtnText(onlineTeamToggleBtn, "TEAM: " + (_selectedOnlineTeam == "CT" ? "COUNTER-TERRORIST (CT)" : "TERRORIST (T)"));
                });
            }
            if (hostOnlineBtn != null) hostOnlineBtn.onClick.AddListener(OnHostOnlineClicked);
            if (joinOnlineBtn != null) joinOnlineBtn.onClick.AddListener(OnJoinOnlineClicked);

            if (diffEasyBtn != null) diffEasyBtn.onClick.AddListener(() => { PlayClick(); SelectDifficulty(0); });
            if (diffNormalBtn != null) diffNormalBtn.onClick.AddListener(() => { PlayClick(); SelectDifficulty(1); });
            if (diffHardBtn != null) diffHardBtn.onClick.AddListener(() => { PlayClick(); SelectDifficulty(2); });

            if (startMatchBtn != null) startMatchBtn.onClick.AddListener(OnStartMatchClicked);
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
            SetBtnText(leftHandBtn, "VIEWMODEL: " + (GameSettingsManager.LeftHandedViewmodel ? "LEFT HAND" : "RIGHT HAND"));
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
                sensitivitySlider.value = _playerMovement != null ? _playerMovement.mouseSensitivity : 2.0f;
                OnSensitivityChanged(sensitivitySlider.value);
            }

            if (fovSlider != null)
            {
                fovSlider.minValue = 65f;
                fovSlider.maxValue = 100f;
                fovSlider.value = _weaponController != null ? _weaponController.defaultFov : 75f;
                OnFovChanged(fovSlider.value);
            }

            if (volumeSlider != null)
            {
                volumeSlider.minValue = 0f;
                volumeSlider.maxValue = 1f;
                volumeSlider.value = AudioListener.volume;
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
            Vector3 pivot = new Vector3(12f, 2f, -4f);
            float radius = 26f;
            menuCamera.transform.position = pivot + new Vector3(Mathf.Cos(rad) * radius, 12.5f + Mathf.Sin(rad * 1.5f) * 1.5f, Mathf.Sin(rad) * radius);
            menuCamera.transform.LookAt(pivot + Vector3.up * 1.5f);
        }

        private void ShowTab(int idx)
        {
            _listeningAction = null;
            if (playTabPanel != null) playTabPanel.SetActive(idx == 0);
            if (skinsTabPanel != null) skinsTabPanel.SetActive(idx == 1);
            if (settingsTabPanel != null) settingsTabPanel.SetActive(idx == 2);
            if (controlsTabPanel != null) controlsTabPanel.SetActive(idx == 3);
            if (onlineTabPanel != null) onlineTabPanel.SetActive(idx == 4);

            SetTabHighlight(tabPlayBtn, idx == 0);
            SetTabHighlight(tabSkinsBtn, idx == 1);
            SetTabHighlight(tabSettingsBtn, idx == 2);
            SetTabHighlight(tabControlsBtn, idx == 3);
            SetTabHighlight(tabOnlineBtn, idx == 4);
        }

        private void OnHostOnlineClicked()
        {
            PlayClick();
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance ?? FindFirstObjectByType<OnlineMultiplayerManager>();
            if (net == null) return;

            string pName = onlineNameInput != null && !string.IsNullOrWhiteSpace(onlineNameInput.text) ? onlineNameInput.text : "Host";
            int port = 7777;
            if (onlinePortInput != null) int.TryParse(onlinePortInput.text, out port);
            if (port <= 0) port = 7777;

            if (net.StartHost(pName, _selectedOnlineTeam, port))
            {
                EnterOnlineMatchGameplay();
            }
            else if (onlineStatusText != null)
            {
                onlineStatusText.text = net.StatusMessage;
            }
        }

        private void OnJoinOnlineClicked()
        {
            PlayClick();
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance ?? FindFirstObjectByType<OnlineMultiplayerManager>();
            if (net == null) return;

            string ip = onlineIpInput != null && !string.IsNullOrWhiteSpace(onlineIpInput.text) ? onlineIpInput.text : "127.0.0.1";
            string pName = onlineNameInput != null && !string.IsNullOrWhiteSpace(onlineNameInput.text) ? onlineNameInput.text : "Friend";
            int port = 7777;
            if (onlinePortInput != null) int.TryParse(onlinePortInput.text, out port);
            if (port <= 0) port = 7777;

            if (onlineStatusText != null) onlineStatusText.text = $"Connecting to {ip}:{port}...";
            if (net.JoinServer(ip, port, pName, _selectedOnlineTeam))
            {
                EnterOnlineMatchGameplay();
            }
            else if (onlineStatusText != null)
            {
                onlineStatusText.text = net.StatusMessage;
            }
        }

        private void EnterOnlineMatchGameplay()
        {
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
            _gameManager?.StartOnlineMatch(_selectedOnlineTeam);
        }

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
            Time.timeScale = paused ? 0f : 1f;

            if (!paused && settingsTabPanel != null && settingsTabPanel.activeSelf && !_inMainMenu)
            {
                CloseSettingsToPause();
            }
            if (!paused && controlsTabPanel != null && controlsTabPanel.activeSelf && !_inMainMenu)
            {
                CloseKeybindsToPause();
            }

            if (pauseMenuRoot != null) pauseMenuRoot.SetActive(paused);
            _playerMovement?.SetInputEnabled(!paused);
            _weaponController?.SetCanShoot(!paused);
        }

        private void OnSensitivityChanged(float val)
        {
            if (_playerMovement != null) _playerMovement.mouseSensitivity = val;
            if (sensitivityValueText != null) sensitivityValueText.text = val.ToString("0.0");
        }

        private void OnFovChanged(float val)
        {
            if (_weaponController != null) _weaponController.defaultFov = val;
            if (playerCamera != null) playerCamera.fieldOfView = val;
            if (fovValueText != null) fovValueText.text = Mathf.RoundToInt(val) + "°";
        }

        private void OnVolumeChanged(float val)
        {
            AudioListener.volume = val;
            if (volumeValueText != null) volumeValueText.text = Mathf.RoundToInt(val * 100f) + "%";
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
