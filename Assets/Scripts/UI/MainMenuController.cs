using System;
using System.Collections.Generic;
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
    /// <summary>
    /// Controlador central do menu (navegação, online/UGS, configurações, pausa e lançamento de partida).
    /// UI redesenhada (estrutura/visual dos elementos dinâmicos e feedback) mantendo API/fluxos intactos.
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        // ---------------------------------------------------------------------
        // Serialized references (scene wiring contract - DO NOT RENAME)
        // ---------------------------------------------------------------------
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

        [Header("Settings Tab - Gameplay & Audio")]
        public Slider sensitivitySlider;
        public Text sensitivityValueText;
        public Slider fovSlider;
        public Text fovValueText;
        public Slider volumeSlider;
        public Text volumeValueText;

        [Header("Settings Tab - Graphics & Useful Extras")]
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

        [Header("Settings Tab - Live Crosshair Editor")]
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

        // ---------------------------------------------------------------------
        // Runtime state
        // ---------------------------------------------------------------------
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
        private OnlineMultiplayerManager _boundOnlineManager;
        private float _orbitAngle;
        private GameAction? _listeningAction;

        private WarmupQueueMachine _warmupQueue;
        private GameMode _selectedGameMode = GameMode.Competitive;
        private GameModeRules _selectedGameModeRules;

        public bool IsInMenuOrPaused => _inMainMenu || _isPaused;

        // ---------------------------------------------------------------------
        // Visual theme (premium CS2-inspired)
        // ---------------------------------------------------------------------
        private static readonly Color UiInk = new Color32(10, 16, 24, 255);
        private static readonly Color UiPanel = new Color32(17, 26, 36, 248);
        private static readonly Color UiPanelSoft = new Color32(24, 35, 48, 245);
        private static readonly Color UiCard = new Color32(30, 43, 58, 255);
        private static readonly Color UiCardAlt = new Color32(38, 54, 72, 255);
        private static readonly Color UiLine = new Color32(72, 96, 122, 255);
        private static readonly Color UiText = new Color32(238, 242, 246, 255);
        private static readonly Color UiMuted = new Color32(164, 178, 192, 255);
        private static readonly Color UiAccent = new Color32(228, 164, 64, 255);
        private static readonly Color UiAccentInk = new Color32(24, 20, 12, 255);
        private static readonly Color UiSuccess = new Color32(56, 132, 94, 255);
        private static readonly Color UiInfo = new Color32(58, 120, 176, 255);
        private static readonly Color UiDanger = new Color32(132, 52, 56, 255);
        private static readonly Color UiIdle = new Color32(40, 52, 66, 255);

        private static Font ResolveUiFont(params Text[] candidates)
        {
            for (int i = 0; i < candidates.Length; i++)
                if (candidates[i] != null && candidates[i].font != null) return candidates[i].font;
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private static void StyleActionButton(Button btn, string label, Color bg, Color fg, int fontSize = 18, FontStyle style = FontStyle.Bold)
        {
            if (btn == null) return;
            Image img = btn.GetComponent<Image>();
            if (img != null) img.color = bg;
            ColorBlock colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
            colors.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            colors.selectedColor = new Color(1.04f, 1.04f, 1.04f, 1f);
            colors.disabledColor = new Color(0.7f, 0.7f, 0.7f, 0.55f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            btn.colors = colors;
            Text t = btn.GetComponentInChildren<Text>(true);
            if (t == null) return;
            if (label != null) t.text = label;
            t.color = fg;
            t.fontStyle = style;
            t.alignment = TextAnchor.MiddleCenter;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = Mathf.Max(10, fontSize - 6);
            t.resizeTextMaxSize = fontSize;
            t.raycastTarget = false;
        }

        private static string GetBtnText(Button btn)
        {
            if (btn == null) return string.Empty;
            Text t = btn.GetComponentInChildren<Text>(true);
            return t != null ? t.text : string.Empty;
        }

        private static Image MakePanel(RectTransform parent, string name, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            Image img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = true;
            return img;
        }

        private static Text MakeText(Transform parent, string name, Font font, string text, int size, Color color,
            TextAnchor anchor, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, FontStyle style = FontStyle.Normal)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            Text t = go.GetComponent<Text>();
            t.font = font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = false;
            t.raycastTarget = false;
            return t;
        }

        private static Button MakeButton(Transform parent, string name, Font font, string label, Color bg, Color fg,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 size, int fontSize = 18)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            Button btn = go.GetComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            Text text = MakeText(rt, "Label", font, label, fontSize, fg, TextAnchor.MiddleCenter,
                Vector2.zero, Vector2.one, new Vector2(10, 4), new Vector2(-10, -4), FontStyle.Bold);
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Max(10, fontSize - 6);
            text.resizeTextMaxSize = fontSize;
            StyleActionButton(btn, label, bg, fg, fontSize);
            return btn;
        }

        private RectTransform BuildModalShell(Transform parent, string name, string eyebrow, string title, string subtitle,
            out Text titleText, out Text subtitleText, out RectTransform body, out Button closeButton)
        {
            Font font = ResolveUiFont(playMapNameText, onlineStatusText, activeSkinLabel);
            RectTransform overlay = MakePanel((RectTransform)parent, name, new Color32(7, 12, 18, 236), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).rectTransform;

            RectTransform window = MakePanel(overlay, "Window", UiPanel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero).rectTransform;
            window.pivot = new Vector2(0.5f, 0.5f);
            window.anchoredPosition = Vector2.zero;
            window.sizeDelta = new Vector2(1180, 700);

            MakePanel(window, "TopAccent", UiAccent, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -4), Vector2.zero);
            MakePanel(window, "Header", UiInk, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -118), Vector2.zero);
            MakeText(window, "Eyebrow", font, eyebrow, 13, UiAccent, TextAnchor.MiddleLeft,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(28, -42), new Vector2(520, -18), FontStyle.Bold);
            titleText = MakeText(window, "Title", font, title, 34, UiText, TextAnchor.MiddleLeft,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(28, -92), new Vector2(760, -44), FontStyle.Bold);
            subtitleText = MakeText(window, "Subtitle", font, subtitle, 16, UiMuted, TextAnchor.MiddleLeft,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(28, -118), new Vector2(-220, -92), FontStyle.Normal);

            closeButton = MakeButton(window, "Close", font, "FECHAR", UiCardAlt, UiText,
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-28, -34), new Vector2(150, 44), 16);

            body = MakePanel(window, "Body", UiPanelSoft, new Vector2(0, 0), new Vector2(1, 1), new Vector2(20, 20), new Vector2(-20, -136)).rectTransform;
            MakePanel(body, "BodyLine", UiLine, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -2), Vector2.zero);
            return overlay;
        }

        // ---------------------------------------------------------------------
        // Lifecycle
        // ---------------------------------------------------------------------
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
                if (keybindHintText != null) keybindHintText.text = "Clique em uma ação para remapear.";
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
                    if (keybindHintText != null) keybindHintText.text = $"Tecla definida: [{kc}]";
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

            BindOnlineManager(OnlineMultiplayerManager.Instance ?? FindFirstObjectByType<OnlineMultiplayerManager>());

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
                            if (keybindHintText != null) keybindHintText.text = $"Pressione uma tecla para {(GameAction)idx} (ESC para cancelar)...";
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
                    if (keybindHintText != null) keybindHintText.text = "Atalhos restaurados para o padrão.";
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

        // ---------------------------------------------------------------------
        // Pause / settings panel navigation
        // ---------------------------------------------------------------------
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

        // ---------------------------------------------------------------------
        // Settings / visuals refresh (redesigned feedback)
        // ---------------------------------------------------------------------
        private void RefreshSettingsUI()
        {
            StyleActionButton(qualityBtn, "QUALIDADE: " + GameSettingsManager.QualityNames[GameSettingsManager.QualityLevel], UiCardAlt, UiText, 16);
            StyleActionButton(shadowsBtn, "SOMBRAS: " + (GameSettingsManager.ShadowsEnabled ? "LIGADAS" : "DESLIGADAS"), GameSettingsManager.ShadowsEnabled ? UiInfo : UiIdle, UiText, 16);
            StyleActionButton(vsyncBtn, "VSYNC: " + (GameSettingsManager.VSyncEnabled ? "LIGADO" : "DESLIGADO"), GameSettingsManager.VSyncEnabled ? UiInfo : UiIdle, UiText, 16);
            StyleActionButton(fpsCapBtn, "LIMITE FPS: " + GameSettingsManager.FpsCapNames[GameSettingsManager.FpsCapIndex], UiCardAlt, UiText, 16);
            StyleActionButton(fullscreenBtn, "TELA: " + (GameSettingsManager.IsFullscreen ? "CHEIA" : "JANELA"), UiCardAlt, UiText, 16);
            StyleActionButton(showFpsBtn, "MOSTRAR FPS: " + (GameSettingsManager.ShowFps ? "SIM" : "NÃO"), GameSettingsManager.ShowFps ? UiInfo : UiIdle, UiText, 16);
            StyleActionButton(leftHandBtn, GameSettingsManager.LeftHandedViewmodel ? "ESQUERDA" : "DIREITA", UiCardAlt, UiText, 16);
            StyleActionButton(showSpeedBtn, "VELOCÍMETRO: " + (GameSettingsManager.ShowSpeedometer ? "LIGADO" : "DESLIGADO"), GameSettingsManager.ShowSpeedometer ? UiInfo : UiIdle, UiText, 16);
            StyleActionButton(touchControlsBtn, "TOUCH UI: " + GameSettingsManager.TouchModeNames[GameSettingsManager.TouchControlsMode], UiCardAlt, UiText, 16);

            StyleActionButton(chColorBtn, "COR: " + GameSettingsManager.ColorNames[GameSettingsManager.CrosshairColorIndex], UiCardAlt, UiText, 16);
            StyleActionButton(chDynamicBtn, "ESTILO: " + (GameSettingsManager.CrosshairDynamic ? "DINÂMICO" : "ESTÁTICO"), GameSettingsManager.CrosshairDynamic ? UiInfo : UiIdle, UiText, 16);
            StyleActionButton(chDotBtn, "PONTO CENTRAL: " + (GameSettingsManager.CrosshairDot ? "LIGADO" : "DESLIGADO"), GameSettingsManager.CrosshairDot ? UiInfo : UiIdle, UiText, 16);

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
            Text t = btn.GetComponentInChildren<Text>(true);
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
                activeSkinLabel.text = "Skin equipada: " + WeaponSkinManager.GetSkinDisplayName(active);
            }

            if (skinButtons != null)
            {
                for (int i = 0; i < skinButtons.Length; i++)
                {
                    if (skinButtons[i] == null) continue;
                    bool isSelected = ((WeaponSkinId)i == active);
                    StyleActionButton(skinButtons[i], null, isSelected ? UiAccent : UiCard, isSelected ? UiAccentInk : UiText, 16);
                }
            }
        }

        internal void PreviewArena(string mapId)
        {
            if (_gameManager == null || _gameManager.IsOnlineMatch || _gameManager.maps == null) return;
            for (int i = 0; i < _gameManager.maps.Length; i++)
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
                        keybindValueTexts[i].text = "[ PRESSIONE UMA TECLA... ]";
                        keybindValueTexts[i].color = UiAccent;
                    }
                    else
                    {
                        keybindValueTexts[i].text = KeybindManager.GetKey(act).ToString();
                        keybindValueTexts[i].color = UiText;
                    }
                }
            }

            if (scrollJumpToggleText != null)
            {
                scrollJumpToggleText.text = KeybindManager.ScrollWheelJump
                    ? "SCROLL PARA BAIXO = PULAR (BHOP): ATIVO"
                    : "SCROLL PARA BAIXO = PULAR (BHOP): DESATIVADO";
            }
            if (scrollJumpToggleBtn != null)
            {
                StyleActionButton(scrollJumpToggleBtn, null, KeybindManager.ScrollWheelJump ? UiSuccess : UiIdle, UiText, 15);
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

        // ---------------------------------------------------------------------
        // Map catalog + model editor (redesigned dynamic UI)
        // ---------------------------------------------------------------------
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
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(-14, -10), new Vector2(196, 36));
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
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(-21, -16), new Vector2(220, 40));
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
            image.color = UiCard;
            var button = node.GetComponent<Button>();
            button.targetGraphic = image;
            var label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(rt, false);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(8, 2);
            label.rectTransform.offsetMax = new Vector2(-8, -2);
            label.font = ResolveUiFont(playMapNameText, onlineStatusText, activeSkinLabel);
            label.fontSize = 16;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 11;
            label.resizeTextMaxSize = 16;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = UiText;
            label.fontStyle = FontStyle.Bold;
            label.raycastTarget = false;
            label.text = title;
            StyleActionButton(button, title, UiCard, UiText, 16);
            return button;
        }

        private void OpenModelEditor()
        {
            if (_weaponController == null || settingsTabPanel == null) return;

            Font font = ResolveUiFont(playMapNameText, onlineStatusText, activeSkinLabel);
            Text _title;
            Text _subtitle;
            RectTransform body;
            Button closeBtn;
            RectTransform overlay = BuildModalShell(settingsTabPanel.transform, "ModelEditorModal",
                "CONFIGURAÇÃO DE VIEWMODEL", "MODELO EM PRIMEIRA PESSOA",
                "Ajuste posição e escala do modelo para uma visão confortável e competitiva.", out _title, out _subtitle, out body, out closeBtn);

            var previewFrame = MakePanel(body, "PreviewFrame", UiInk, new Vector2(0.52f, 0.08f), new Vector2(0.98f, 0.94f), Vector2.zero, Vector2.zero).rectTransform;
            MakeText(previewFrame, "PreviewLabel", font, "PRÉVIA AO VIVO", 13, UiAccent, TextAnchor.MiddleLeft,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(18, -34), new Vector2(-18, -10), FontStyle.Bold);

            var preview = new GameObject("Preview", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            preview.transform.SetParent(previewFrame, false);
            preview.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            preview.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            preview.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            preview.rectTransform.anchoredPosition = new Vector2(0, -10);
            preview.rectTransform.sizeDelta = new Vector2(520, 292);
            preview.color = Color.white;

            var camera = new GameObject("Camera de prévia").AddComponent<Camera>();
            camera.enabled = false;
            camera.transform.SetParent(overlay, true);
            camera.transform.position = Vector3.up * 1000;
            camera.transform.rotation = Quaternion.identity;
            camera.nearClipPlane = .015f;
            camera.farClipPlane = 3;
            camera.fieldOfView = playerCamera != null ? playerCamera.fieldOfView : 75;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(22, 31, 42, 255);
            var texture = new RenderTexture(640, 360, 16);
            camera.targetTexture = texture;
            preview.texture = texture;
            overlay.gameObject.AddComponent<ModelPreviewLifetime>().Bind(camera, texture);

            var controls = MakePanel(body, "Controls", UiPanel, new Vector2(0.03f, 0.08f), new Vector2(0.49f, 0.94f), Vector2.zero, Vector2.zero).rectTransform;
            MakeText(controls, "ControlsTitle", font, "AJUSTES", 13, UiAccent, TextAnchor.MiddleLeft,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -34), new Vector2(-20, -10), FontStyle.Bold);

            var labels = new Text[4];
            string[] names = { "Lateral", "Altura", "Distância", "Tamanho" };
            void Refresh()
            {
                for (int i = 0; i < 4; i++)
                    labels[i].text = names[i] + "   " + (i == 3 ? $"{GameSettingsManager.ModelScale:P0}" : $"{GameSettingsManager.ModelOffset[i] * 100:+0;-0;0} cm");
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

            for (int i = 0; i < 4; i++)
            {
                int index = i;
                float y = 150 - i * 86;
                var row = MakePanel(controls, "Row" + i, UiCard, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero).rectTransform;
                row.anchoredPosition = new Vector2(0, y);
                row.sizeDelta = new Vector2(430, 64);

                labels[i] = MakeText(row, "Value", font, names[i], 18, UiText, TextAnchor.MiddleCenter,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-110, -22), new Vector2(110, 22), FontStyle.Bold);

                Button minus = MakeButton(row, "Minus", font, "-", UiCardAlt, UiText,
                    new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(34, 0), new Vector2(48, 44), 22);
                Button plus = MakeButton(row, "Plus", font, "+", UiCardAlt, UiText,
                    new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-34, 0), new Vector2(48, 44), 22);
                minus.onClick.AddListener(() => Adjust(index, -1));
                plus.onClick.AddListener(() => Adjust(index, 1));
            }

            Button reset = MakeButton(controls, "Reset", font, "RESTAURAR PADRÃO", UiCardAlt, UiText,
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-100, 42), new Vector2(190, 44), 15);
            Button done = MakeButton(controls, "Done", font, "CONCLUÍDO", UiAccent, UiAccentInk,
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(100, 42), new Vector2(170, 44), 16);
            reset.onClick.AddListener(() => { GameSettingsManager.SetModel(Vector3.zero, 1); Refresh(); });
            done.onClick.AddListener(() => Destroy(overlay.gameObject));
            closeBtn.onClick.AddListener(() => Destroy(overlay.gameObject));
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

            Text _title;
            Text _subtitle;
            RectTransform body;
            Button closeBtn;
            RectTransform overlay = BuildModalShell(mainMenuRoot.transform, "MapCatalogModal",
                online ? "SELEÇÃO DE ARENA ONLINE" : "SELEÇÃO DE ARENA",
                "CATÁLOGO DE MAPAS",
                online ? "Escolha o mapa da sala. A seleção fica pronta para criar ou compartilhar." : "Escolha o mapa para sua próxima partida local.",
                out _title, out _subtitle, out body, out closeBtn);
            _mapCatalog = overlay.gameObject;
            closeBtn.onClick.AddListener(CloseMapCatalog);

            // Left: map list
            RectTransform listPanel = MakePanel(body, "ListPanel", UiPanel, new Vector2(0.03f, 0.06f), new Vector2(0.54f, 0.94f), Vector2.zero, Vector2.zero).rectTransform;
            MakeText(listPanel, "ListTitle", ResolveUiFont(playMapNameText, onlineStatusText), "MAPAS DISPONÍVEIS", 13, UiAccent, TextAnchor.MiddleLeft,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -34), new Vector2(-20, -10), FontStyle.Bold);

            // Right: preview card
            RectTransform previewCard = MakePanel(body, "PreviewCard", UiInk, new Vector2(0.57f, 0.20f), new Vector2(0.97f, 0.94f), Vector2.zero, Vector2.zero).rectTransform;
            MakeText(previewCard, "PreviewTitle", ResolveUiFont(playMapNameText, onlineStatusText), "PRÉVIA DA ARENA", 13, UiAccent, TextAnchor.MiddleLeft,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(18, -34), new Vector2(-18, -10), FontStyle.Bold);

            var previewFrame = new GameObject("PreviewFrame", typeof(RectTransform));
            var frameBounds = (RectTransform)previewFrame.transform;
            frameBounds.SetParent(previewCard, false);
            frameBounds.anchorMin = new Vector2(0.06f, 0.18f);
            frameBounds.anchorMax = new Vector2(0.94f, 0.86f);
            frameBounds.offsetMin = frameBounds.offsetMax = Vector2.zero;
            var preview = new GameObject("ArenaCapture", typeof(RectTransform), typeof(RawImage));
            preview.transform.SetParent(frameBounds, false);
            _mapCatalogPreview = preview.GetComponent<RawImage>();
            _mapCatalogPreview.raycastTarget = false;
            _mapCatalogPreview.enabled = false;
            var fit = preview.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 16f / 9f;

            RectTransform infoCard = MakePanel(body, "InfoCard", UiPanel, new Vector2(0.57f, 0.06f), new Vector2(0.97f, 0.18f), Vector2.zero, Vector2.zero).rectTransform;
            _mapCatalogCaption = MakeText(infoCard, "Caption", ResolveUiFont(playMapNameText, onlineStatusText), "", 16, UiText, TextAnchor.MiddleCenter,
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 8), new Vector2(-14, -8), FontStyle.Normal);
            _mapCatalogCaption.resizeTextForBestFit = true;
            _mapCatalogCaption.resizeTextMinSize = 11;
            _mapCatalogCaption.resizeTextMaxSize = 18;
            RefreshArenaCaption(_gameManager.ActiveMap);

            int visible = 0;
            var buttons = new List<Button>(8);
            for (int i = 0; i < _gameManager.maps.Length; i++)
            {
                var map = _gameManager.maps[i];
                if (map == null || map.mapId == "training") continue;
                int index = i;
                float x = visible % 2 == 0 ? -0.25f : 0.25f;
                float rowY = 145 - (visible / 2) * 58;
                Button row = MakeButton(listPanel, "Map-" + map.mapId, ResolveUiFont(playMapNameText, onlineStatusText), map.displayName,
                    i == _selectedMapIndex ? UiAccent : UiCard, i == _selectedMapIndex ? UiAccentInk : UiText,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x * 250, rowY), new Vector2(230, 46), 16);
                if (i == _selectedMapIndex) row.image.color = UiAccent;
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
                    // refresh selection visuals
                    for (int b = 0; b < buttons.Count; b++)
                    {
                        var bbtn = buttons[b];
                        if (bbtn == null) continue;
                        bool selected = bbtn.name == "Map-" + (_gameManager.ActiveMap != null ? _gameManager.ActiveMap.mapId : "");
                        StyleActionButton(bbtn, null, selected ? UiAccent : UiCard, selected ? UiAccentInk : UiText, 16);
                    }
                });
                buttons.Add(row);
                visible++;
            }

            _mapCatalogBack = MakeButton(listPanel, "Back", ResolveUiFont(playMapNameText, onlineStatusText), "VOLTAR",
                UiCardAlt, UiText, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-120, 44), new Vector2(210, 46), 16);
            _mapCatalogBack.onClick.AddListener(CloseMapCatalog);
            var confirm = MakeButton(listPanel, "Confirm", ResolveUiFont(playMapNameText, onlineStatusText), "USAR ESTE MAPA",
                UiAccent, UiAccentInk, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(120, 44), new Vector2(210, 46), 16);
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
                : "COMPETITIVO  •  WINGMAN  •  MATA-MATA";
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
            if (_offlineMapLabel != null) _offlineMapLabel.text = $"{count} MAPAS • VER LISTA";
            if (_relayArenaLabel != null) _relayArenaLabel.text = $"{count} MAPAS • VER LISTA";
            UpdateMapButtonHighlights(playMapButtons, _selectedMapIndex);
            UpdateMapButtonHighlights(onlineMapButtons, _selectedMapIndex);
        }

        private void UpdateMapButtonHighlights(Button[] buttons, int activeIdx)
        {
            if (buttons == null) return;
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] == null) continue;
                bool active = (i == activeIdx);
                StyleActionButton(buttons[i], null, active ? UiAccent : UiCard, active ? UiAccentInk : UiText, 16);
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
            UnbindOnlineManager();
        }

        private void BindOnlineManager(OnlineMultiplayerManager net)
        {
            if (net == null || ReferenceEquals(_boundOnlineManager, net)) return;
            UnbindOnlineManager();
            _boundOnlineManager = net;
            _boundOnlineManager.OnStatusChanged += HandleOnlineStatusChanged;
            _boundOnlineManager.OnHostReady += HandleOnlineHostReady;
            _boundOnlineManager.OnClientJoined += HandleOnlineClientJoined;
            _boundOnlineManager.OnConnectionFailed += HandleOnlineConnectionFailed;
        }

        private void UnbindOnlineManager()
        {
            if (_boundOnlineManager == null) return;
            _boundOnlineManager.OnStatusChanged -= HandleOnlineStatusChanged;
            _boundOnlineManager.OnHostReady -= HandleOnlineHostReady;
            _boundOnlineManager.OnClientJoined -= HandleOnlineClientJoined;
            _boundOnlineManager.OnConnectionFailed -= HandleOnlineConnectionFailed;
            _boundOnlineManager = null;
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
            if (onlineStatusText != null) onlineStatusText.text = "Criando sala online. Aguarde...";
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
                if (onlineStatusText != null) onlineStatusText.text = "Entrada confirmada. Conectando com as regras exibidas...";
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
            if (onlineStatusText != null) onlineStatusText.text = "Código copiado. Envie para seus amigos entrarem pela aba ONLINE.";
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
                if (onlineStatusText != null) onlineStatusText.text = "Código colado. Clique em ENTRAR NA SALA.";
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
                    ? "PRÉVIA DA SALA\n" + net.CurrentRoomRules.Summary + "\nClique em ENTRAR novamente para confirmar."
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
            if (onlineStatusText != null) onlineStatusText.text = "Sala criada e código copiado. Entrando no mapa...";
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
            if (onlineStatusText != null) onlineStatusText.text = "Criando sala online. Aguarde...";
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
            StyleActionButton(btn, null, active ? UiAccent : UiIdle, active ? UiAccentInk : UiText, 16);
        }

        private void SelectDifficulty(int diff)
        {
            _selectedDifficulty = diff;
            SetDiffHighlight(diffEasyBtn, diff == 0);
            SetDiffHighlight(diffNormalBtn, diff == 1);
            SetDiffHighlight(diffHardBtn, diff == 2);

            if (difficultyDescText != null)
            {
                if (diff == 0) difficultyDescText.text = "FÁCIL: 3 bots  •  Mira leve  •  Bom para aquecimento e movimento";
                else if (diff == 1) difficultyDescText.text = "NORMAL: 5 bots  •  Combate equilibrado para partidas competitivas";
                else difficultyDescText.text = "PRO: 6 bots  •  Mira rápida e pressão alta";
            }
        }

        private void SetDiffHighlight(Button btn, bool active)
        {
            if (btn == null) return;
            StyleActionButton(btn, null, active ? UiAccent : UiCard, active ? UiAccentInk : UiText, 17);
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
            ShowQueueStatus($"FILA DE AQUECIMENTO: BUSCANDO ({_selectedGameMode})", new Color(0.35f, 0.95f, 0.55f));
        }

        public void CancelWarmupQueue()
        {
            if (_warmupQueue == null)
                _warmupQueue = new WarmupQueueMachine();

            _warmupQueue.Reset();
            ShowQueueStatus("FILA DE AQUECIMENTO: CANCELADA", new Color(1f, 0.75f, 0.25f));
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

            ShowQueueStatus($"MODO DE JOGO: INVÁLIDO ({mode})", new Color(1f, 0.45f, 0.35f));
        }

        public void SetGameMode(int mode)
        {
            if (!Enum.IsDefined(typeof(GameMode), mode))
            {
                ShowQueueStatus($"MODO DE JOGO: INVÁLIDO ({mode})", new Color(1f, 0.45f, 0.35f));
                return;
            }

            _selectedGameMode = (GameMode)mode;
            _selectedGameModeRules = GameModeRules.ForMode(_selectedGameMode);
            if (_gameManager != null) _gameManager.SetGameMode(_selectedGameMode);
            ShowQueueStatus($"MODO DE JOGO: {_selectedGameMode.ToString().ToUpperInvariant()}", new Color(0.35f, 0.85f, 1f));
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
