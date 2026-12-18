using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using CS2Prototype.AI;
using CS2Prototype.Core;
using CS2Prototype.Multiplayer;
using CS2Prototype.Player;
using CS2Prototype.UI.UGS;
using CS2Prototype.Weapons;

namespace CS2Prototype.UI
{
    // Kill classification shown as extra tags in the killfeed. Produced by the
    // shooter (WeaponController knows head region, wall penetration, scope
    // state and smoke at hit time) and consumed by AddKillfeedEntry below.
    [System.Flags]
    public enum KillFlags
    {
        None = 0,
        Headshot = 1 << 0,
        Wallbang = 1 << 1,
        NoScope = 1 << 2,
        ThroughSmoke = 1 << 3
    }

    public class HUDController : MonoBehaviour
    {
        [Header("Crosshair & Feedback")]
        public RectTransform crosshairTop;
        public RectTransform crosshairBottom;
        public RectTransform crosshairLeft;
        public RectTransform crosshairRight;
        public RectTransform crosshairDot;
        public GameObject crosshairRoot;
        public GameObject scopeOverlay;
        public Image hitmarkerImage;
        public Image damageVignetteImage;
        public Text fpsCounterText;

        [Header("Player Stats & CS2 Weapon HUD")]
        public Text healthText;
        public Image healthBarFill;
        public Text armorText;
        public Image armorBarFill;
        public Text moneyText;
        public Text weaponNameText;
        public Text ammoText;
        public Image ammoBarFill;
        public Text weaponSlotsText;
        public Image[] slotCardBgs;
        public Text[] slotCardTexts;
        public Text speedText;
        public Text reloadPromptText;
        public Text roundKillsText;

        [Header("Top CS2 Scoreboard & Match Info")]
        public Text roundText;
        public Text timerText;
        public Text scoreText;
        public Text ctScoreText;
        public Text tScoreText;
        public Text ctAliveText;
        public Text tAliveText;
        public GameObject bombPlantedBadge;
        public Text roundBannerText;

        [Header("On-Screen Warnings & Prompts")]
        public Text warningToastText;
        public Text interactionPromptText;
        public GameObject defuseBarRoot;
        public Image defuseBarFill;

        [Header("TAB Full Scoreboard")]
        public GameObject tabScoreboardRoot;
        public Text tabScoreboardHeaderText;
        public Text tabCtRowsText;
        public Text tabTRowsText;

        [Header("Killfeed")]
        public Text killfeedText;

        #region Voice / Chat
        [Header("Voice / Chat")]
        [SerializeField] private VoiceHudController voiceHudController;
        [SerializeField] private ScoreboardVoiceController scoreboardVoiceController;
        [SerializeField] private ChatPanelController chatPanelController;

        private void InitializeVoiceChatIntegration()
        {
            if (voiceHudController == null)
                voiceHudController = GetComponentInChildren<VoiceHudController>(true);
            if (scoreboardVoiceController == null)
                scoreboardVoiceController = GetComponentInChildren<ScoreboardVoiceController>(true);
            if (chatPanelController == null)
                chatPanelController = GetComponentInChildren<ChatPanelController>(true);
        }
        #endregion

        [Header("Modular HUD")]
        public ModularHudSystem HudLayout = new ModularHudSystem();

        [Header("CS2 Radar (Top-Left)")]
        public RectTransform radarContainer;
        public RectTransform radarPlayerArrow;
        public RectTransform radarBombIcon;
        public RectTransform[] radarBotDots;
        public float radarRange = 42f;

        private struct KillEntry
        {
            public string text;
            public KillFlags flags;
            public float expiresAt;
        }

        // Shooter-side context armed just before a hit resolves (the killfeed
        // entry itself is emitted synchronously by GameManager's OnDied handler
        // during ApplyHit, or later by the network for remote kills).
        private struct PendingKillContext
        {
            public string victim;
            public KillFlags flags;
            public float expiresAt;
        }

        private readonly List<KillEntry> _killfeed = new List<KillEntry>();
        private readonly List<PendingKillContext> _pendingKills = new List<PendingKillContext>(4);
        private float _hitmarkerTimer;
        private float _damageFlashAlpha;
        private float _warningToastTimer;
        private float _fpsTimer;
        private float _radarTimer;
        private GameManager _radarGame;
        private MapDefinition _shownMap;
        private MirageRadarPlan _radarPlan;
        private RadarCalloutLabels _radarCallouts;
        private Text _currentCallout;
        private Text _radarLabel, _radarA, _radarB, _objectiveIcon, _netPanel;
        private int _shownDeck = int.MinValue;
        private float _nextNetworkRead;
        internal const string NetPanelPreference = "mirage.hud.network";

        internal void BindRadar(GameManager game) => _radarGame = game;
        private int _fpsFrames;
        private float _peakFrameMs;
        private Transform _playerTransform;
        private PlayerMovement _playerMovement;

        // Combat feedback (code-created, no external assets)
        private Text _hitFeedbackText;
        private CanvasGroup _hitFeedbackGroup;
        private float _hitFeedbackTimer;
        private Color _hitFeedbackColor = Color.white;
        private Text _bombStateText;
        private Text _defuseLabelText;
        private bool _bombPlantedState;
        private float _bombStatePulse;

        // Modern HUD visual state
        private Image _warningToastBg;
        private Image _roundBannerBg;
        private Image _killfeedBg;
        private Image _bombStateBg;
        private CanvasGroup _roundBannerGroup;
        private float _roundBannerTimer;
        private float _roundBannerFade;

        private void Start()
        {
            GameSettingsManager.OnSettingsChanged += ApplyVisualSettings;
            ApplyVisualSettings();
            InitializeVoiceChatIntegration();
            var extras = GetComponent<MirageHudExtras>();
            if (extras == null) extras = gameObject.AddComponent<MirageHudExtras>();
            extras.Bind(this);
            PrepareCompetitiveHud();
        }

        private void OnDestroy()
        {
            GameSettingsManager.OnSettingsChanged -= ApplyVisualSettings;
        }

        public void ApplyVisualSettings()
        {
            CrosshairProfile profile = GameSettingsManager.CurrentCrosshairProfile;
            Color col = GameSettingsManager.CurrentCrosshairColor;
            float size = profile.Size;
            float thick = profile.Thickness;

            ApplyCrosshairBar(crosshairTop, new Vector2(thick, size), col);
            ApplyCrosshairBar(crosshairBottom, new Vector2(thick, size), col);
            ApplyCrosshairBar(crosshairLeft, new Vector2(size, thick), col);
            ApplyCrosshairBar(crosshairRight, new Vector2(size, thick), col);

            if (crosshairDot != null)
            {
                crosshairDot.gameObject.SetActive(profile.Dot);
                crosshairDot.sizeDelta = new Vector2(thick + 1f, thick + 1f);
                Image img = crosshairDot.GetComponent<Image>();
                if (img != null) img.color = col;
                MirageHudExtras.ApplyOutline(crosshairDot);
            }

            if (fpsCounterText != null)
            {
                Vector2 sizeNow = fpsCounterText.rectTransform.sizeDelta;
                fpsCounterText.rectTransform.sizeDelta = new Vector2(Mathf.Max(430f, sizeNow.x), sizeNow.y);
                fpsCounterText.supportRichText = false;
                fpsCounterText.gameObject.SetActive(GameSettingsManager.ShowFps);
                if (!GameSettingsManager.ShowFps) { _fpsFrames = 0; _fpsTimer = 0f; _peakFrameMs = 0f; }
            }
            if (speedText != null) speedText.gameObject.SetActive(GameSettingsManager.ShowSpeedometer);
        }

        public void ApplyHudLayout()
        {
            if (HudLayout == null) return;

            float scale = 1f;
            float opacity = 1f;
            if (HudLayout.widgets != null && HudLayout.widgets.Count > 0)
            {
                HudWidget root = null;
                for (int i = 0; i < HudLayout.widgets.Count; i++)
                {
                    HudWidget w = HudLayout.widgets[i];
                    if (w != null && (w.name == "HUD" || w.name == "Root"))
                    {
                        root = w;
                        break;
                    }
                }

                if (root == null) root = HudLayout.widgets[0];
                if (root != null)
                {
                    scale = Mathf.Clamp(root.scale, 0.1f, 3f);
                    opacity = Mathf.Clamp01(root.opacity);
                }
            }

            CanvasGroup canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup != null)
            {
                canvasGroup.alpha = opacity;
            }

            RectTransform rectTransform = transform as RectTransform;
            if (rectTransform != null)
            {
                rectTransform.localScale = new Vector3(scale, scale, 1f);
            }

            ApplyKnownHudWidgets();
        }

        private void ApplyKnownHudWidgets()
        {
            if (HudLayout == null || HudLayout.widgets == null) return;

            for (int i = 0; i < HudLayout.widgets.Count; i++)
            {
                HudWidget w = HudLayout.widgets[i];
                if (w == null || string.IsNullOrEmpty(w.name)) continue;

                string key = w.name.Trim().ToLowerInvariant();
                switch (key)
                {
                    case "health":
                        ApplyWidgetToHudTarget(w, ResolveHudTarget("health", healthText, healthBarFill, armorText, armorBarFill));
                        break;
                    case "ammo":
                        ApplyWidgetToHudTarget(w, ResolveHudTarget("ammo", ammoText, ammoBarFill, weaponNameText, weaponSlotsText));
                        break;
                    case "money":
                        ApplyWidgetToHudTarget(w, ResolveHudTarget("money", moneyText));
                        break;
                    case "radar":
                        ApplyWidgetToHudTarget(w, ResolveHudTarget("radar", radarContainer));
                        break;
                    case "score":
                        ApplyWidgetToHudTarget(w, ResolveHudTarget("score", scoreText, ctScoreText, tScoreText, ctAliveText, tAliveText, roundText));
                        break;
                    case "timer":
                        ApplyWidgetToHudTarget(w, ResolveHudTarget("timer", timerText));
                        break;
                }
            }
        }

        private Component ResolveHudTarget(string widgetName, params Component[] fallbacks)
        {
            // Reflection-safe lookup for explicit RectTransform/CanvasGroup fields like healthRoot, healthRect, etc.
            string[] suffixes = { "Root", "Rect", "RectTransform", "Container", "Group", "CanvasGroup", "Panel" };
            System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            for (int i = 0; i < suffixes.Length; i++)
            {
                string fieldName = widgetName + suffixes[i];
                System.Reflection.FieldInfo field = GetType().GetField(fieldName, flags);
                if (field == null) continue;

                object value = field.GetValue(this);
                if (value is RectTransform rt) return rt;
                if (value is CanvasGroup cg) return cg;
                if (value is Component c) return c;
                if (value is GameObject go) return go.transform as RectTransform;
            }

            for (int i = 0; i < fallbacks.Length; i++)
            {
                if (fallbacks[i] != null) return fallbacks[i];
            }

            return null;
        }

        private void ApplyWidgetToHudTarget(HudWidget widget, Component target)
        {
            if (widget == null || target == null) return;

            RectTransform rt = target as RectTransform;
            if (rt == null)
            {
                if (target is Graphic graphic) rt = graphic.rectTransform;
                else rt = target.transform as RectTransform;
            }

            if (rt != null)
            {
                float s = Mathf.Clamp(widget.scale, 0.1f, 3f);
                rt.localScale = new Vector3(s, s, 1f);
                rt.anchorMin = widget.anchor;
                rt.anchorMax = widget.anchor;
                rt.anchoredPosition = widget.position;
            }

            CanvasGroup cg = target as CanvasGroup;
            if (cg == null && rt != null) cg = rt.GetComponent<CanvasGroup>();
            if (cg != null)
            {
                cg.alpha = Mathf.Clamp01(widget.opacity);
            }
        }

        private void ApplyCrosshairBar(RectTransform rt, Vector2 sizeDelta, Color color)
        {
            if (rt == null) return;
            rt.sizeDelta = sizeDelta;
            Image img = rt.GetComponent<Image>();
            if (img != null) img.color = color;
            MirageHudExtras.ApplyOutline(rt);
        }

        private int _lastPulseMoney = int.MinValue;
        private bool _previousBombPlanted;
        private float _moneyAccentUntil, _objectiveAccentUntil;
        private Color _moneyAccentBase;
        private Image _spectatorShade;

        internal void SetSpectatorShade(float alpha)
        {
            if (_spectatorShade == null)
            {
                if (alpha <= 0f) return;
                _spectatorShade = new GameObject("SpectatorTransition", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                var rect = _spectatorShade.rectTransform;
                rect.SetParent(transform, false);
                rect.SetAsFirstSibling();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                _spectatorShade.raycastTarget = false;
            }
            _spectatorShade.color = new Color(.024f, .031f, .042f, Mathf.Clamp01(alpha));
            if (_spectatorShade.gameObject.activeSelf != (alpha > .005f))
                _spectatorShade.gameObject.SetActive(alpha > .005f);
        }

        private void UpdateVisualAccents()
        {
            float now = Time.unscaledTime;
            if (moneyText != null && _moneyAccentUntil > 0f)
            {
                float weight = Mathf.Clamp01((_moneyAccentUntil - now) / .42f);
                moneyText.color = Color.Lerp(_moneyAccentBase, new Color(.98f, .77f, .43f, _moneyAccentBase.a), weight);
                if (weight <= 0f) _moneyAccentUntil = 0f;
            }
            if (timerText != null)
            {
                Color basis = _previousBombPlanted ? new Color(1f, .36f, .31f) : Color.white;
                float w = Mathf.Clamp01((_objectiveAccentUntil - now) / .65f);
                timerText.color = Color.Lerp(basis, new Color(1f, .84f, .6f), w);
            }

            if (_bombStateText != null && _bombStateText.gameObject.activeSelf && _bombPlantedState)
            {
                float pulse = 0.78f + 0.22f * Mathf.Sin(Time.unscaledTime * 5.5f);
                Color c = _bombStateText.color;
                c.a = pulse;
                _bombStateText.color = c;
                if (_bombStateBg != null)
                {
                    var bg = _bombStateBg.color;
                    bg.a = 0.72f + 0.10f * pulse;
                    _bombStateBg.color = bg;
                }
            }

            if (_roundBannerGroup != null && roundBannerText != null && roundBannerText.gameObject.activeSelf)
            {
                if (_roundBannerTimer > 0f)
                {
                    _roundBannerTimer -= Time.unscaledDeltaTime;
                    _roundBannerFade = 1f;
                }
                else
                {
                    _roundBannerFade = Mathf.MoveTowards(_roundBannerFade, 0f, Time.unscaledDeltaTime * 1.4f);
                    if (_roundBannerFade <= 0.01f)
                    {
                        roundBannerText.gameObject.SetActive(false);
                        if (_roundBannerBg != null) _roundBannerBg.gameObject.SetActive(false);
                    }
                }
                _roundBannerGroup.alpha = Mathf.Clamp01(_roundBannerFade);
            }
        }

        private void OnDisable()
        {
            if (moneyText != null && _moneyAccentUntil > 0f) moneyText.color = _moneyAccentBase;
            _moneyAccentUntil = _objectiveAccentUntil = 0f;
            _lastPulseMoney = int.MinValue;
            _previousBombPlanted = false;
            SetSpectatorShade(0f);
        }

        private void Update()
        {
            ApplyHudLayout();
            UpdateVisualAccents();
            if (_killfeed.Count > 0)
            {
                bool changed = false;
                for (int i = _killfeed.Count - 1; i >= 0; i--)
                {
                    if (Time.time >= _killfeed[i].expiresAt)
                    {
                        _killfeed.RemoveAt(i);
                        changed = true;
                    }
                }
                if (changed) RefreshKillfeedText();
            }

            if (hitmarkerImage != null && _hitmarkerTimer > 0f)
            {
                _hitmarkerTimer -= Time.deltaTime;
                if (_hitmarkerTimer <= 0f)
                {
                    hitmarkerImage.gameObject.SetActive(false);
                    hitmarkerImage.rectTransform.localScale = Vector3.one;
                }
            }

            if (_hitFeedbackText != null && _hitFeedbackTimer > 0f)
            {
                _hitFeedbackTimer -= Time.unscaledDeltaTime;
                float a = Mathf.Clamp01(_hitFeedbackTimer / 0.35f);
                if (_hitFeedbackGroup != null) _hitFeedbackGroup.alpha = Mathf.Max(0f, a);
                if (_hitFeedbackTimer <= 0f)
                {
                    if (_hitFeedbackGroup != null) _hitFeedbackGroup.alpha = 0f;
                    _hitFeedbackText.gameObject.SetActive(false);
                }
            }

            if (damageVignetteImage != null && _damageFlashAlpha > 0f)
            {
                _damageFlashAlpha = Mathf.MoveTowards(_damageFlashAlpha, 0f, 1.8f * Time.deltaTime);
                Color c = damageVignetteImage.color;
                c.a = _damageFlashAlpha;
                damageVignetteImage.color = c;
            }

            if (warningToastText != null && _warningToastTimer > 0f)
            {
                _warningToastTimer -= Time.deltaTime;
                if (_warningToastTimer <= 0f)
                {
                    warningToastText.gameObject.SetActive(false);
                    if (_warningToastBg != null) _warningToastBg.gameObject.SetActive(false);
                }
            }

            if (tabScoreboardRoot != null)
            {
                bool showScoreboard = CrossPlatformInput.GetScoreboardHeld();
                if (tabScoreboardRoot.activeSelf != showScoreboard)
                    tabScoreboardRoot.SetActive(showScoreboard);
            }

            _radarTimer -= Time.deltaTime;
            if (_radarTimer <= 0f)
            {
                _radarTimer = 0.05f; // 20 Hz radar refresh
                UpdateRadar();
            }
            UpdateSpeedometer();
            UpdateFpsCounter();
            if (Time.unscaledTime >= _nextNetworkRead)
            {
                _nextNetworkRead = Time.unscaledTime + .5f;
                UpdateNetworkPanel();
            }
        }

        private void UpdateFpsCounter()
        {
            if (fpsCounterText == null || !GameSettingsManager.ShowFps) return;
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f || float.IsNaN(dt) || float.IsInfinity(dt)) return;
            _fpsFrames++;
            _fpsTimer += dt;
            _peakFrameMs = Mathf.Max(_peakFrameMs, dt * 1000f);
            if (_fpsTimer >= 0.5f)
            {
                float avgMs = _fpsTimer * 1000f / _fpsFrames;
                int fps = Mathf.RoundToInt(_fpsFrames / _fpsTimer);
                fpsCounterText.text = $"{fps} FPS  |  {avgMs:F1} ms avg  |  {_peakFrameMs:F1} ms pico";
                fpsCounterText.color = avgMs <= 1000f / 60f
                    ? new Color(0.52f, 0.96f, 0.62f) : new Color(1f, 0.72f, 0.22f);
                _fpsFrames = 0;
                _fpsTimer = 0f;
                _peakFrameMs = 0f;
            }
        }

        public void ShowWarningToast(string message, Color color, float duration = 2.6f)
        {
            if (warningToastText == null) return;
            EnsureModernHudDecor();
            warningToastText.text = message;
            warningToastText.color = color;
            warningToastText.gameObject.SetActive(true);
            if (_warningToastBg != null)
            {
                _warningToastBg.gameObject.SetActive(true);
                _warningToastBg.color = new Color(0.06f, 0.09f, 0.13f, 0.86f);
            }
            _warningToastTimer = duration;
        }

        public void SetInteractionPrompt(string prompt)
        {
            if (interactionPromptText == null) return;
            bool show = !string.IsNullOrEmpty(prompt);
            interactionPromptText.gameObject.SetActive(show);
            if (show)
            {
                interactionPromptText.text = prompt;
                interactionPromptText.color = new Color(0.95f, 0.97f, 1f, 0.98f);
                if (interactionPromptText.GetComponent<Outline>() == null)
                {
                    var ol = interactionPromptText.gameObject.AddComponent<Outline>();
                    ol.effectColor = new Color(0f, 0f, 0f, 0.9f);
                    ol.effectDistance = new Vector2(1, -1);
                }
            }
        }

        public void SetDefuseProgress(bool active, float progress01)
        {
            EnsureCombatFeedbackUi();
            float p = Mathf.Clamp01(progress01);
            if (defuseBarRoot != null) defuseBarRoot.SetActive(active);
            if (defuseBarFill != null)
            {
                defuseBarFill.fillAmount = p;
                defuseBarFill.color = new Color(0.30f, 0.90f, 1f, 0.95f);
            }
            if (_defuseLabelText != null)
            {
                _defuseLabelText.gameObject.SetActive(active);
                if (active) _defuseLabelText.text = $"DESARMANDO  {Mathf.RoundToInt(p * 100f)}%";
            }
            if (active)
                SetBombState("DESARMANDO A C4...", new Color(0.35f, 0.90f, 1f, 1f));
            else if (_bombPlantedState)
                SetBombState("C4 PLANTADA - DESARME!", new Color(1f, 0.45f, 0.35f, 1f));
            else
                SetBombState(string.Empty, Color.white);
        }

        // Additive helper for plant/defuse-like progress bars without breaking existing callers.
        public void SetPlantProgress(bool active, float progress01)
        {
            EnsureCombatFeedbackUi();
            float p = Mathf.Clamp01(progress01);
            if (defuseBarRoot != null) defuseBarRoot.SetActive(active);
            if (defuseBarFill != null)
            {
                defuseBarFill.fillAmount = p;
                defuseBarFill.color = new Color(1f, 0.62f, 0.22f, 0.95f);
            }
            if (_defuseLabelText != null)
            {
                _defuseLabelText.gameObject.SetActive(active);
                if (active) _defuseLabelText.text = $"PLANTANDO  {Mathf.RoundToInt(p * 100f)}%";
            }
            if (active)
                SetBombState("PLANTANDO A C4...", new Color(1f, 0.72f, 0.25f, 1f));
            else if (_bombPlantedState)
                SetBombState("C4 PLANTADA", new Color(1f, 0.45f, 0.35f, 1f));
        }

        public void SetBombState(string label, Color color)
        {
            EnsureCombatFeedbackUi();
            if (_bombStateText == null) return;
            bool show = !string.IsNullOrEmpty(label);
            _bombStateText.gameObject.SetActive(show);
            if (_bombStateBg != null) _bombStateBg.gameObject.SetActive(show);
            if (show)
            {
                _bombStateText.text = label;
                _bombStateText.color = color;
            }
        }

        public void UpdateTopScoreboard(int roundNumber, float timeRemaining, int ctScore, int tScore, int ctAlive, int tAlive, bool bombPlanted)
        {
            UpdateRoundInfo(roundNumber, timeRemaining, ctScore, tScore);
            if (ctScoreText != null) ctScoreText.text = ctScore.ToString();
            if (tScoreText != null) tScoreText.text = tScore.ToString();
            bool teams = _radarGame == null || _radarGame.CurrentGameMode != GameMode.Deathmatch;
            SetAliveCounter(ctAliveText, ctAlive, teams, new Color32(129, 204, 255, 255));
            SetAliveCounter(tAliveText, tAlive, teams, new Color32(255, 204, 134, 255));
            if (bombPlantedBadge != null) bombPlantedBadge.SetActive(bombPlanted);
            _bombPlantedState = bombPlanted;
            if (bombPlanted != _previousBombPlanted)
            {
                _previousBombPlanted = bombPlanted;
                _objectiveAccentUntil = Time.unscaledTime + .65f;
            }

            if (bombPlanted)
            {
                // Keep defuse progress label if it's already active; otherwise show planted status.
                bool defusing = defuseBarRoot != null && defuseBarRoot.activeSelf && _defuseLabelText != null && _defuseLabelText.text.StartsWith("DESARMANDO");
                if (!defusing)
                {
                    int secs = Mathf.Max(0, Mathf.CeilToInt(timeRemaining));
                    SetBombState($"C4 PLANTADA  {secs:00}s", new Color(1f, 0.42f, 0.34f, 1f));
                }
            }
            else if (defuseBarRoot == null || !defuseBarRoot.activeSelf)
            {
                SetBombState(string.Empty, Color.white);
            }
        }

        public void UpdateTabScoreboard(int ctScore, int tScore, string ctRows, string tRows, string mapDisplayName = "DE_MIRAGE", string phase = null)
        {
            if (tabScoreboardHeaderText != null)
            {
                string status = "LOCAL";
                var net = OnlineMultiplayerManager.Instance;
                if (net != null && net.IsOnlineActive)
                {
                    string ping = net.Telemetry.HasPingSample ? $"{net.Telemetry.PingMs:F0} ms" : "--";
                    status = (net.IsHost ? "ANFITRIAO" : "CONECTADO") + "  |  RTT LOCAL " + ping;
                }
                string round = string.IsNullOrEmpty(phase) ? "" : "  |  " + phase;
                string header = $"{mapDisplayName}  |  CT {ctScore} : {tScore} T{round}  |  {status}";
                if (tabScoreboardHeaderText.text != header) tabScoreboardHeaderText.text = header;
            }
            if (tabCtRowsText != null && tabCtRowsText.text != ctRows) tabCtRowsText.text = ctRows;
            if (tabTRowsText != null && tabTRowsText.text != tRows) tabTRowsText.text = tRows;
        }

﻿        private int _lastSpeedU = int.MinValue;
        private bool _lastSpeedVisible = true;

        private void UpdateSpeedometer()
        {
            if (speedText == null) return;
            bool show = GameSettingsManager.ShowSpeedometer;
            if (show != _lastSpeedVisible)
            {
                _lastSpeedVisible = show;
                speedText.gameObject.SetActive(show);
            }
            if (!show) return;
            if (_playerMovement == null) _playerMovement = FindFirstObjectByType<PlayerMovement>();
            if (_playerMovement == null) return;

            int uSpeed = Mathf.RoundToInt(_playerMovement.SourceUnitsSpeed);
            if (uSpeed == _lastSpeedU) return;
            _lastSpeedU = uSpeed;
            speedText.text = $"{uSpeed} u/s";
            speedText.color = uSpeed > 265 ? new Color(0.40f, 0.96f, 1f) : (uSpeed > 240 ? new Color(0.98f, 0.76f, 0.30f) : new Color(0.82f, 0.86f, 0.92f));
        }

        public void SetCrosshairGap(float dynamicGapPx, bool visible)
        {
            if (crosshairRoot != null) crosshairRoot.SetActive(visible);
            if (!visible) return;

            float finalGap = GameSettingsManager.CurrentCrosshairProfile.BarOffset(dynamicGapPx);

            if (crosshairTop != null) crosshairTop.anchoredPosition = new Vector2(0f, finalGap);
            if (crosshairBottom != null) crosshairBottom.anchoredPosition = new Vector2(0f, -finalGap);
            if (crosshairLeft != null) crosshairLeft.anchoredPosition = new Vector2(-finalGap, 0f);
            if (crosshairRight != null) crosshairRight.anchoredPosition = new Vector2(finalGap, 0f);
        }

        public void TriggerHitMarker(bool isHeadshot) => TriggerHitMarker(isHeadshot, false);

        // Kill hitmarker: stronger/longer red than a plain headshot hit, so a
        // lethal hit is distinguishable without reading the killfeed.
        public void TriggerHitMarker(bool isHeadshot, bool isKill)
        {
            if (hitmarkerImage != null)
            {
                hitmarkerImage.color = isKill
                    ? new Color(1f, 0.22f, 0.22f, 1f)
                    : isHeadshot ? new Color(1f, 0.34f, 0.28f, 0.95f) : new Color(1f, 1f, 1f, 0.9f);
                hitmarkerImage.rectTransform.localScale = isKill ? Vector3.one * 1.45f : (isHeadshot ? Vector3.one * 1.15f : Vector3.one);
                hitmarkerImage.gameObject.SetActive(true);
                _hitmarkerTimer = isKill ? 0.26f : isHeadshot ? 0.18f : 0.10f;
            }

            ShowHitFeedback(isHeadshot, isKill);
        }

        // Compatibility aliases (prompted API names).
        public void ShowHitmarker(bool isHeadshot) => TriggerHitMarker(isHeadshot, false);
        public void ShowHitmarker(bool isHeadshot, bool isKill) => TriggerHitMarker(isHeadshot, isKill);

        private void ShowHitFeedback(bool isHeadshot, bool isKill)
        {
            EnsureCombatFeedbackUi();
            if (_hitFeedbackText == null) return;

            string label;
            if (isKill && isHeadshot) { label = "<color=#FF5A4A>HEADSHOT KILL</color>"; _hitFeedbackColor = new Color(1f, .36f, .28f, 1f); }
            else if (isKill) { label = "<color=#FFD06A>ELIMINADO</color>"; _hitFeedbackColor = new Color(1f, .84f, .42f, 1f); }
            else if (isHeadshot) { label = "<color=#FF7A6A>HEADSHOT</color>"; _hitFeedbackColor = new Color(1f, .52f, .42f, 1f); }
            else { label = "<color=#F2F4F8>HIT</color>"; _hitFeedbackColor = new Color(.95f, .96f, .98f, 1f); }

            _hitFeedbackText.text = label;
            _hitFeedbackText.color = _hitFeedbackColor;
            _hitFeedbackTimer = isKill ? 0.75f : (isHeadshot ? 0.55f : 0.22f);
            if (_hitFeedbackGroup != null) _hitFeedbackGroup.alpha = 1f;
            _hitFeedbackText.gameObject.SetActive(true);
            _hitFeedbackText.rectTransform.anchoredPosition = new Vector2(0f, isKill ? -62f : -56f);
            _hitFeedbackText.rectTransform.localScale = isKill ? Vector3.one * 1.08f : Vector3.one;
        }

        public void TriggerDamageFlash()
        {
            _damageFlashAlpha = 0.42f;
        }

        public void ShowDamageFlash() => TriggerDamageFlash();

        public void SetScopeOverlay(bool active)
        {
            EnsureScopeLens();
            if (scopeOverlay != null) scopeOverlay.SetActive(active);
            if (_scopeLensVignette != null) _scopeLensVignette.enabled = active;
            if (_scopeLensRing != null) _scopeLensRing.enabled = active;
        }

        private Image _scopeLensVignette;
        private Image _scopeLensRing;
        private void EnsureScopeLens()
        {
            if (scopeOverlay == null || _scopeLensVignette != null) return;
            var canvas = scopeOverlay.GetComponentInParent<Canvas>();
            if (canvas == null) return;
            var vigGo = new GameObject("ScopeLensVignette", typeof(RectTransform), typeof(Image));
            vigGo.transform.SetParent(scopeOverlay.transform, false);
            var rt = vigGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            _scopeLensVignette = vigGo.GetComponent<Image>();
            _scopeLensVignette.color = new Color(0f, 0f, 0f, 0.22f);
            _scopeLensVignette.raycastTarget = false;
            var ringGo = new GameObject("ScopeLensRing", typeof(RectTransform), typeof(Image));
            ringGo.transform.SetParent(scopeOverlay.transform, false);
            var rrt = ringGo.GetComponent<RectTransform>();
            rrt.anchorMin = new Vector2(0.5f, 0.5f); rrt.anchorMax = new Vector2(0.5f, 0.5f);
            rrt.sizeDelta = new Vector2(760f, 760f); rrt.anchoredPosition = Vector2.zero;
            _scopeLensRing = ringGo.GetComponent<Image>();
            _scopeLensRing.color = new Color(0.05f, 0.06f, 0.07f, 0.35f);
            _scopeLensRing.raycastTarget = false;
            var lineH = new GameObject("ScopeLineH", typeof(RectTransform), typeof(Image));
            lineH.transform.SetParent(scopeOverlay.transform, false);
            var lh = lineH.GetComponent<RectTransform>();
            lh.anchorMin = new Vector2(0.5f, 0.5f); lh.anchorMax = new Vector2(0.5f, 0.5f);
            lh.sizeDelta = new Vector2(1400f, 2f); lh.anchoredPosition = Vector2.zero;
            var ih = lineH.GetComponent<Image>(); ih.color = new Color(0f, 0f, 0f, 0.75f); ih.raycastTarget = false;
            var lineV = new GameObject("ScopeLineV", typeof(RectTransform), typeof(Image));
            lineV.transform.SetParent(scopeOverlay.transform, false);
            var lv = lineV.GetComponent<RectTransform>();
            lv.anchorMin = new Vector2(0.5f, 0.5f); lv.anchorMax = new Vector2(0.5f, 0.5f);
            lv.sizeDelta = new Vector2(2f, 1400f); lv.anchoredPosition = Vector2.zero;
            var iv = lineV.GetComponent<Image>(); iv.color = new Color(0f, 0f, 0f, 0.75f); iv.raycastTarget = false;
        }

        public void UpdateHealth(float hp, float armor, float armorCapacity = 100f)
        {
            float hp01 = Mathf.Clamp01(hp / 100f);
            if (healthText != null)
            {
                healthText.text = $"{Mathf.CeilToInt(Mathf.Max(0f, hp))}";
                healthText.color = hp <= 25f ? new Color(1f, 0.36f, 0.36f) : (hp <= 50f ? new Color(1f, 0.82f, 0.42f) : new Color(0.96f, 0.98f, 1f));
            }
            if (healthBarFill != null)
            {
                healthBarFill.fillAmount = hp01;
                healthBarFill.color = hp <= 25f ? new Color(0.95f, 0.30f, 0.28f, 0.96f)
                    : (hp <= 50f ? new Color(0.98f, 0.72f, 0.24f, 0.96f) : new Color(0.42f, 0.92f, 0.58f, 0.96f));
            }
            if (armorText != null)
            {
                armorText.text = $"{Mathf.CeilToInt(Mathf.Max(0f, armor))}";
                armorText.color = armor > 0f ? new Color(0.72f, 0.90f, 1f, 1f) : new Color(0.62f, 0.67f, 0.72f, 0.85f);
            }
            if (armorBarFill != null)
            {
                armorBarFill.fillAmount = Mathf.Clamp01(armor / Mathf.Max(1f, armorCapacity));
                armorBarFill.color = armor > 0f ? new Color(0.42f, 0.76f, 1f, 0.96f) : new Color(0.35f, 0.40f, 0.46f, 0.55f);
            }
        }

        public void UpdateMoney(int money)
        {
            if (moneyText == null || money == _lastPulseMoney) return;
            if (_lastPulseMoney != int.MinValue && isActiveAndEnabled)
            {
                if (_moneyAccentUntil <= 0f) _moneyAccentBase = moneyText.color;
                _moneyAccentUntil = Time.unscaledTime + .42f;
            }
            _lastPulseMoney = money;
            moneyText.text = $"${money}";
        }

        private string _ammoCapacityWeapon;
        private int _ammoCapacityCached;

        private static int ResolveMagazineCapacity(string weaponName)
        {
            if (string.IsNullOrEmpty(weaponName)) return 0;
            foreach (WeaponId id in System.Enum.GetValues(typeof(WeaponId)))
            {
                var def = WeaponDatabase.GetDefinition(id);
                if (def != null && def.magazineSize > 0 &&
                    string.Equals(def.displayName, weaponName, System.StringComparison.OrdinalIgnoreCase))
                    return def.magazineSize;
            }
            return 0;
        }

        public void UpdateWeaponInfo(string weaponName, int mag, int reserve, bool isMelee = false, int magazineCapacity = 0)
        {
            if (weaponNameText != null) weaponNameText.text = string.IsNullOrEmpty(weaponName) ? "ARMA" : weaponName.ToUpper();
            if (ammoText != null)
            {
                if (isMelee)
                {
                    ammoText.text = "--";
                    ammoText.color = new Color(0.90f, 0.94f, 0.98f, 1f);
                }
                else
                {
                    ammoText.text = $"{mag} / {reserve}";
                    if (mag <= 0 && reserve <= 0) ammoText.color = new Color(1f, 0.38f, 0.38f, 1f);
                    else if (mag <= 0) ammoText.color = new Color(1f, 0.64f, 0.28f, 1f);
                    else
                    {
                        int cap = magazineCapacity > 0 ? magazineCapacity : (_ammoCapacityWeapon == weaponName ? _ammoCapacityCached : 0);
                        bool low = cap > 0 ? mag <= Mathf.Max(3, Mathf.CeilToInt(cap * 0.2f)) : mag <= 5;
                        ammoText.color = low ? new Color(1f, 0.80f, 0.36f, 1f) : new Color(0.95f, 0.97f, 1f, 1f);
                    }
                }
            }
            if (ammoBarFill != null)
            {
                int capacity = magazineCapacity;
                if (capacity <= 0 && !isMelee)
                {
                    if (_ammoCapacityWeapon != weaponName)
                    {
                        _ammoCapacityWeapon = weaponName;
                        _ammoCapacityCached = ResolveMagazineCapacity(weaponName);
                    }
                    capacity = _ammoCapacityCached;
                }
                float fill = isMelee ? 1f : Mathf.Clamp01(mag / (float)(capacity > 0 ? capacity : 30));
                ammoBarFill.fillAmount = fill;
                if (!isMelee)
                {
                    if (mag <= 0) ammoBarFill.color = new Color(1f, 0.35f, 0.30f, 0.95f);
                    else if (fill <= 0.2f) ammoBarFill.color = new Color(1f, 0.72f, 0.24f, 0.95f);
                    else ammoBarFill.color = new Color(0.90f, 0.94f, 1f, 0.96f);
                }
                else
                {
                    ammoBarFill.color = new Color(0.78f, 0.84f, 0.92f, 0.75f);
                }
            }
        }

        // Compatibility aliases (prompted API names).
        public void UpdateAmmo(int mag, int reserve, bool isMelee = false, int magazineCapacity = 0)
        {
            UpdateWeaponInfo(weaponNameText != null ? weaponNameText.text : string.Empty, mag, reserve, isMelee, magazineCapacity);
        }
        public void UpdateWeapon(string weaponName, int mag, int reserve, bool isMelee = false, int magazineCapacity = 0)
        {
            UpdateWeaponInfo(weaponName, mag, reserve, isMelee, magazineCapacity);
        }
        public void UpdateScore(int ctScore, int tScore)
        {
            if (ctScoreText != null) ctScoreText.text = ctScore.ToString();
            if (tScoreText != null) tScoreText.text = tScore.ToString();
            if (scoreText != null) scoreText.text = $"CT {ctScore}  -  {tScore} T";
        }
        public void UpdateTimer(float timeRemaining)
        {
            if (timerText == null) return;
            int total = Mathf.Max(0, Mathf.CeilToInt(timeRemaining));
            int mins = total / 60;
            int secs = total % 60;
            timerText.text = $"{mins:00}:{secs:00}";
        }

        public void UpdateWeaponSlots(string primaryName, string secondaryName, int activeSlot)
        {
            string[] names = new string[]
            {
                string.IsNullOrEmpty(primaryName) ? "---" : primaryName.ToUpper(),
                string.IsNullOrEmpty(secondaryName) ? "---" : secondaryName.ToUpper(),
                CS2Prototype.Weapons.KnifeLoadout.Name(CS2Prototype.Weapons.KnifeLoadout.Selected).ToUpperInvariant()
            };

            if (slotCardBgs != null && slotCardTexts != null)
            {
                for (int i = 0; i < 3 && i < slotCardBgs.Length && i < slotCardTexts.Length; i++)
                {
                    bool active = (i == activeSlot);
                    if (slotCardBgs[i] != null)
                    {
                        slotCardBgs[i].color = active
                            ? new Color(1.00f, 0.64f, 0.16f, 0.92f)
                            : new Color(0.07f, 0.10f, 0.14f, 0.72f);
                    }
                    if (slotCardTexts[i] != null)
                    {
                        slotCardTexts[i].text = $"[{i + 1}]  {names[i]}";
                        slotCardTexts[i].color = active ? new Color(0.08f, 0.09f, 0.10f, 1f) : new Color(0.78f, 0.83f, 0.90f, 0.95f);
                    }
                }
            }

            if (weaponSlotsText != null)
            {
                weaponSlotsText.text = "";
            }
        }

        public void UpdateRoundKills(int killsThisRound)
        {
            if (roundKillsText == null) return;
            if (killsThisRound <= 0)
            {
                roundKillsText.text = "";
                return;
            }
            string icons = "";
            for (int i = 0; i < killsThisRound; i++) icons += "● ";
            roundKillsText.text = $"<color=#FFB24A>{icons.Trim()}</color>";
        }

        public void SetReloading(bool reloading)
        {
            if (reloadPromptText != null) reloadPromptText.gameObject.SetActive(reloading);
        }

        public void UpdateRoundInfo(int roundNumber, float timeRemaining, int ctScore, int tScore)
        {
            if (roundText != null) roundText.text = $"RODADA {roundNumber}";
            if (scoreText != null) scoreText.text = $"CT {ctScore}  -  {tScore} T";

            if (timerText != null)
            {
                int total = Mathf.Max(0, Mathf.CeilToInt(timeRemaining));
                int mins = total / 60;
                int secs = total % 60;
                timerText.text = $"{mins:00}:{secs:00}";
            }
        }

        public void ShowRoundBanner(string message, Color color)
        {
            if (roundBannerText == null) return;
            EnsureModernHudDecor();
            bool show = !string.IsNullOrEmpty(message);
            roundBannerText.gameObject.SetActive(show);
            if (_roundBannerBg != null) _roundBannerBg.gameObject.SetActive(show);
            if (!show)
            {
                _roundBannerTimer = 0f;
                if (_roundBannerGroup != null) _roundBannerGroup.alpha = 0f;
                return;
            }
            roundBannerText.text = message;
            roundBannerText.color = color;
            _roundBannerTimer = 2.8f;
            _roundBannerFade = 1f;
            if (_roundBannerGroup != null) _roundBannerGroup.alpha = 1f;
        }

        public void AddKillfeedEntry(string killer, string weapon, bool isHeadshot, string victim) =>
            AddKillfeedEntry(killer, weapon, isHeadshot, victim, KillFlags.None);

        public void AddKillfeedEntry(string killer, string weapon, bool isHeadshot, string victim, KillFlags flags)
        {
            KillFlags all = flags | ConsumePendingKillFlags(killer, victim);
            if (isHeadshot) all |= KillFlags.Headshot;
            string hsTag = (all & KillFlags.Headshot) != 0 ? " <color=#FF5A4A>HS</color>" : "";
            string extraTags = "";
            if ((all & KillFlags.Wallbang) != 0) extraTags += " <color=#FFBF66>WB</color>";
            if ((all & KillFlags.NoScope) != 0) extraTags += " <color=#7FD4FF>NO-SCOPE</color>";
            if ((all & KillFlags.ThroughSmoke) != 0) extraTags += " <color=#D0DAE6>SMOKE</color>";
            string killerName = MirageHudExtras.Plain(killer, 18);
            string victimName = MirageHudExtras.Plain(victim, 18);
            string weaponName = MirageHudExtras.Plain(weapon, 16);
            string line = $"<color=#F5F7FA>{killerName}</color>  <color=#8E9AAA>[{weaponName}]</color>{hsTag}{extraTags}  <color=#F5F7FA>{victimName}</color>";
            _killfeed.Add(new KillEntry { text = line, flags = all, expiresAt = Time.time + 5.5f });
            if (_killfeed.Count > 5) _killfeed.RemoveAt(0);
            RefreshKillfeedText();
        }

        // Called by the shooter's WeaponController immediately before a hit
        // resolves. Local bot kills consume it synchronously inside ApplyHit
        // (GameManager's OnDied handler adds the killfeed entry); remote kills
        // consume it when the network kill message arrives, hence the longer
        // lifetime the caller passes for SendHitToRemote hits.
        public void ArmPendingKillFlags(string victim, KillFlags flags, float lifetime = 0.5f)
        {
            if (string.IsNullOrEmpty(victim) || flags == KillFlags.None) return;
            PrunePendingKills();
            _pendingKills.RemoveAll(p => string.Equals(p.victim, victim, System.StringComparison.OrdinalIgnoreCase));
            _pendingKills.Add(new PendingKillContext
            {
                victim = victim,
                flags = flags,
                expiresAt = Time.time + Mathf.Max(0.05f, lifetime)
            });
            if (_pendingKills.Count > 4) _pendingKills.RemoveAt(0);
        }

        // The hit did not kill: drop its context so it cannot leak into the
        // victim's next (unrelated) killfeed entry.
        public void ClearPendingKillFlags(string victim)
        {
            if (string.IsNullOrEmpty(victim)) return;
            _pendingKills.RemoveAll(p => string.Equals(p.victim, victim, System.StringComparison.OrdinalIgnoreCase));
        }

        private KillFlags ConsumePendingKillFlags(string killer, string victim)
        {
            if (string.IsNullOrEmpty(victim)) return KillFlags.None;
            PrunePendingKills();
            // Online, only attach context to kills credited to this player;
            // another player's killfeed entry must not inherit our flags.
            var net = OnlineMultiplayerManager.Instance;
            if (net != null && net.IsOnlineActive &&
                !string.Equals(killer, net.LocalPlayerName, System.StringComparison.Ordinal)) return KillFlags.None;
            for (int i = 0; i < _pendingKills.Count; i++)
            {
                if (!string.Equals(_pendingKills[i].victim, victim, System.StringComparison.OrdinalIgnoreCase)) continue;
                KillFlags flags = _pendingKills[i].flags;
                _pendingKills.RemoveAt(i);
                return flags;
            }
            return KillFlags.None;
        }

        private void PrunePendingKills()
        {
            for (int i = _pendingKills.Count - 1; i >= 0; i--)
                if (Time.time >= _pendingKills[i].expiresAt) _pendingKills.RemoveAt(i);
        }

        private void RefreshKillfeedText()
        {
            if (killfeedText == null) return;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < _killfeed.Count; i++)
            {
                sb.AppendLine(_killfeed[i].text);
            }
            killfeedText.text = sb.ToString();
            if (_killfeedBg != null) _killfeedBg.gameObject.SetActive(_killfeed.Count > 0);
        }

        private static void SetAliveCounter(Text label, int count, bool visible, Color color)
        {
            if (label == null) return;
            if (label.gameObject.activeSelf != visible) label.gameObject.SetActive(visible);
            if (!visible) return;
            string value = Mathf.Max(0, count).ToString();
            if (label.text != value) label.text = value;
            label.color = count > 0 ? color : new Color32(157, 159, 164, 255);
        }

        private void PrepareCompetitiveHud()
        {
            if (healthText != null)
            {
                healthText.fontStyle = FontStyle.Bold;
                var parent = healthText.transform.parent;
                if (parent != null && parent.Find("HPLabel")?.GetComponent<Text>() is Text hp) hp.text = "VIDA";
                if (parent != null && parent.Find("ArmorLabel")?.GetComponent<Text>() is Text vest) vest.text = "COLETE";
            }
            if (ammoText != null) ammoText.fontStyle = FontStyle.Bold;
            if (armorText != null) armorText.fontStyle = FontStyle.Bold;
            if (moneyText != null)
            {
                moneyText.fontStyle = FontStyle.Bold;
                moneyText.color = new Color(0.98f, 0.90f, 0.58f, 1f);
                _moneyAccentBase = moneyText.color;
            }
            if (weaponNameText != null) weaponNameText.fontStyle = FontStyle.Bold;
            if (roundText != null) roundText.fontStyle = FontStyle.Bold;
            if (timerText != null) timerText.fontStyle = FontStyle.Bold;
            if (scoreText != null) scoreText.fontStyle = FontStyle.Bold;
            if (ctScoreText != null) ctScoreText.fontStyle = FontStyle.Bold;
            if (tScoreText != null) tScoreText.fontStyle = FontStyle.Bold;
            if (roundBannerText != null) roundBannerText.fontStyle = FontStyle.Bold;
            if (warningToastText != null) warningToastText.fontStyle = FontStyle.Bold;

            EnsureModernHudDecor();
            if (radarContainer == null) return;

            // The scene's original baked wall rectangles all depict Mirage, including on other maps.
            foreach (Transform child in radarContainer)
                if (child.name.StartsWith("Map_", System.StringComparison.Ordinal)) child.gameObject.SetActive(false);
            _radarLabel = radarContainer.Find("RadarLabel")?.GetComponent<Text>();

            // Modern radar chrome (non-destructive overlay).
            var radarFrame = radarContainer.Find("ModernRadarFrame") as RectTransform;
            if (radarFrame == null)
            {
                var frameGo = new GameObject("ModernRadarFrame", typeof(RectTransform), typeof(Image), typeof(Outline));
                radarFrame = frameGo.GetComponent<RectTransform>();
                radarFrame.SetParent(radarContainer, false);
                radarFrame.SetAsFirstSibling();
                radarFrame.anchorMin = Vector2.zero;
                radarFrame.anchorMax = Vector2.one;
                radarFrame.offsetMin = Vector2.zero;
                radarFrame.offsetMax = Vector2.zero;
                var img = frameGo.GetComponent<Image>();
                img.color = new Color(0.05f, 0.08f, 0.12f, 0.10f);
                img.raycastTarget = false;
                var ol = frameGo.GetComponent<Outline>();
                ol.effectColor = new Color(0.42f, 0.62f, 0.86f, 0.28f);
                ol.effectDistance = new Vector2(1, -1);
            }

            var pane = new GameObject("Estrutura real do mapa", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(MirageRadarPlan));
            var area = (RectTransform)pane.transform;
            area.SetParent(radarContainer, false);
            area.SetSiblingIndex(1);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = new Vector2(8f, 20f);
            area.offsetMax = new Vector2(-8f, -8f);
            _radarPlan = pane.GetComponent<MirageRadarPlan>();
            _radarPlan.raycastTarget = false;

            Font font = _radarLabel != null ? _radarLabel.font : healthText?.font;
            _radarCallouts = new RadarCalloutLabels(radarContainer, font);
            _currentCallout = MirageHudExtras.AddLabel(radarContainer, "Local callout", font, 13,
                new Vector2(.5f, 0), new Vector2(0, -13), new Vector2(240, 24), TextAnchor.MiddleCenter);
            var center = new Vector2(.5f, .5f);
            _radarA = MirageHudExtras.AddLabel(radarContainer, "Objetivo A", font, 14, center,
                Vector2.zero, new Vector2(22f, 19f), TextAnchor.MiddleCenter);
            _radarB = MirageHudExtras.AddLabel(radarContainer, "Objetivo B", font, 14, center,
                Vector2.zero, new Vector2(22f, 19f), TextAnchor.MiddleCenter);
            _radarA.text = "A";
            _radarB.text = "B";
            _radarA.color = _radarB.color = new Color32(255, 218, 140, 235);
            _radarA.transform.SetSiblingIndex(2);
            _radarB.transform.SetSiblingIndex(3);
            if (radarBombIcon != null)
            {
                _objectiveIcon = MirageHudExtras.AddLabel(radarBombIcon, "C4 state glyph", font, 13, center,
                    Vector2.zero, new Vector2(28f, 22f), TextAnchor.MiddleCenter);
                _objectiveIcon.color = new Color32(25, 29, 36, 255);
                _objectiveIcon.fontStyle = FontStyle.Bold;
            }

            _netPanel = MirageHudExtras.AddLabel(radarContainer, "Diagnostico de conexao", font, 12,
                new Vector2(0f, 0f), new Vector2(114f, -49f), new Vector2(228f, 57f), TextAnchor.MiddleLeft);
            _netPanel.color = new Color32(196, 232, 251, 255);
            _netPanel.gameObject.SetActive(false);
            var outline = _netPanel.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color32(7, 16, 24, 236);
            outline.effectDistance = new Vector2(1, -1);
            var netBg = _netPanel.GetComponent<Image>();
            if (netBg == null)
            {
                // Add a subtle backing plate behind the net panel.
                var bgGo = new GameObject("NetPanelBg", typeof(RectTransform), typeof(Image));
                var bgRt = bgGo.GetComponent<RectTransform>();
                bgRt.SetParent(radarContainer, false);
                bgRt.anchorMin = bgRt.anchorMax = new Vector2(0f, 0f);
                bgRt.pivot = new Vector2(0.5f, 0.5f);
                bgRt.anchoredPosition = _netPanel.rectTransform.anchoredPosition;
                bgRt.sizeDelta = _netPanel.rectTransform.sizeDelta + new Vector2(10f, 8f);
                var bgImg = bgGo.GetComponent<Image>();
                bgImg.color = new Color(0.04f, 0.07f, 0.11f, 0.72f);
                bgImg.raycastTarget = false;
                _netPanel.transform.SetAsLastSibling();
            }

            if (_radarLabel != null)
            {
                _radarLabel.color = new Color(0.86f, 0.92f, 1f, 0.95f);
                _radarLabel.fontStyle = FontStyle.Bold;
            }
            if (_currentCallout != null)
            {
                _currentCallout.color = new Color(0.82f, 0.90f, 0.98f, 0.92f);
            }

            EnsureCombatFeedbackUi();
        }

        private void EnsureModernHudDecor()
        {
            // Round banner backdrop
            if (roundBannerText != null && _roundBannerBg == null)
            {
                var bgGo = new GameObject("RoundBannerBg", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
                var bgRt = bgGo.GetComponent<RectTransform>();
                bgRt.SetParent(roundBannerText.transform.parent, false);
                bgRt.anchorMin = roundBannerText.rectTransform.anchorMin;
                bgRt.anchorMax = roundBannerText.rectTransform.anchorMax;
                bgRt.pivot = roundBannerText.rectTransform.pivot;
                bgRt.anchoredPosition = roundBannerText.rectTransform.anchoredPosition;
                bgRt.sizeDelta = roundBannerText.rectTransform.sizeDelta + new Vector2(40f, 18f);
                _roundBannerBg = bgGo.GetComponent<Image>();
                _roundBannerBg.color = new Color(0.05f, 0.08f, 0.12f, 0.72f);
                _roundBannerBg.raycastTarget = false;
                _roundBannerGroup = bgGo.GetComponent<CanvasGroup>();
                _roundBannerGroup.alpha = 0f;
                roundBannerText.transform.SetParent(bgRt, true);
                roundBannerText.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                roundBannerText.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                roundBannerText.rectTransform.anchoredPosition = Vector2.zero;
                bgGo.SetActive(false);
            }

            // Warning toast backdrop
            if (warningToastText != null && _warningToastBg == null)
            {
                var bgGo = new GameObject("WarningToastBg", typeof(RectTransform), typeof(Image));
                var bgRt = bgGo.GetComponent<RectTransform>();
                bgRt.SetParent(warningToastText.transform.parent, false);
                bgRt.anchorMin = warningToastText.rectTransform.anchorMin;
                bgRt.anchorMax = warningToastText.rectTransform.anchorMax;
                bgRt.pivot = warningToastText.rectTransform.pivot;
                bgRt.anchoredPosition = warningToastText.rectTransform.anchoredPosition;
                bgRt.sizeDelta = warningToastText.rectTransform.sizeDelta + new Vector2(28f, 14f);
                _warningToastBg = bgGo.GetComponent<Image>();
                _warningToastBg.color = new Color(0.06f, 0.09f, 0.13f, 0.86f);
                _warningToastBg.raycastTarget = false;
                warningToastText.transform.SetParent(bgRt, true);
                warningToastText.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                warningToastText.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                warningToastText.rectTransform.anchoredPosition = Vector2.zero;
                bgGo.SetActive(false);
            }

            // Killfeed backdrop
            if (killfeedText != null && _killfeedBg == null)
            {
                var bgGo = new GameObject("KillfeedBg", typeof(RectTransform), typeof(Image));
                var bgRt = bgGo.GetComponent<RectTransform>();
                bgRt.SetParent(killfeedText.transform.parent, false);
                bgRt.anchorMin = killfeedText.rectTransform.anchorMin;
                bgRt.anchorMax = killfeedText.rectTransform.anchorMax;
                bgRt.pivot = killfeedText.rectTransform.pivot;
                bgRt.anchoredPosition = killfeedText.rectTransform.anchoredPosition + new Vector2(-4f, 0f);
                bgRt.sizeDelta = killfeedText.rectTransform.sizeDelta + new Vector2(16f, 10f);
                _killfeedBg = bgGo.GetComponent<Image>();
                _killfeedBg.color = new Color(0.04f, 0.06f, 0.10f, 0.40f);
                _killfeedBg.raycastTarget = false;
                killfeedText.transform.SetAsLastSibling();
                bgGo.SetActive(false);
            }
        }

        private void EnsureCombatFeedbackUi()
        {
            if (killfeedText != null)
            {
                killfeedText.supportRichText = true;
                killfeedText.alignment = TextAnchor.UpperRight;
                killfeedText.horizontalOverflow = HorizontalWrapMode.Overflow;
                killfeedText.verticalOverflow = VerticalWrapMode.Overflow;
                killfeedText.color = new Color(0.95f, 0.97f, 1f, 0.98f);
                if (killfeedText.GetComponent<Outline>() == null)
                {
                    var ol = killfeedText.gameObject.AddComponent<Outline>();
                    ol.effectColor = new Color(0f, 0f, 0f, 0.85f);
                    ol.effectDistance = new Vector2(1, -1);
                }
            }

            if (_hitFeedbackText == null)
            {
                Font font = healthText != null ? healthText.font : (timerText != null ? timerText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
                var go = new GameObject("HitFeedback", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(CanvasGroup), typeof(Outline));
                var rt = go.GetComponent<RectTransform>();
                rt.SetParent(transform, false);
                rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
                rt.pivot = new Vector2(.5f, .5f);
                rt.anchoredPosition = new Vector2(0f, -56f);
                rt.sizeDelta = new Vector2(320f, 42f);
                _hitFeedbackText = go.GetComponent<Text>();
                _hitFeedbackText.font = font;
                _hitFeedbackText.fontSize = 24;
                _hitFeedbackText.fontStyle = FontStyle.Bold;
                _hitFeedbackText.alignment = TextAnchor.MiddleCenter;
                _hitFeedbackText.color = Color.white;
                _hitFeedbackText.raycastTarget = false;
                _hitFeedbackText.supportRichText = true;
                var ol = go.GetComponent<Outline>();
                ol.effectColor = new Color(0f, 0f, 0f, .95f);
                ol.effectDistance = new Vector2(1, -1);
                _hitFeedbackGroup = go.GetComponent<CanvasGroup>();
                _hitFeedbackGroup.alpha = 0f;
                go.SetActive(false);
            }

            if (_bombStateText == null)
            {
                Font font = timerText != null ? timerText.font : (healthText != null ? healthText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
                Transform parent = timerText != null ? timerText.transform.parent : transform;
                var go = new GameObject("BombState", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(Outline));
                var rt = go.GetComponent<RectTransform>();
                rt.SetParent(parent, false);
                rt.anchorMin = rt.anchorMax = new Vector2(.5f, 0f);
                rt.pivot = new Vector2(.5f, 1f);
                rt.anchoredPosition = new Vector2(0f, -2f);
                rt.sizeDelta = new Vector2(360f, 30f);
                _bombStateText = go.GetComponent<Text>();
                _bombStateText.font = font;
                _bombStateText.fontSize = 16;
                _bombStateText.fontStyle = FontStyle.Bold;
                _bombStateText.alignment = TextAnchor.MiddleCenter;
                _bombStateText.color = new Color(1f, .45f, .35f, 1f);
                _bombStateText.raycastTarget = false;
                _bombStateText.supportRichText = true;
                var ol = go.GetComponent<Outline>();
                ol.effectColor = new Color(0f, 0f, 0f, .9f);
                ol.effectDistance = new Vector2(1, -1);
                go.SetActive(false);

                // Backplate for bomb state
                var bgGo = new GameObject("BombStateBg", typeof(RectTransform), typeof(Image));
                var bgRt = bgGo.GetComponent<RectTransform>();
                bgRt.SetParent(parent, false);
                bgRt.anchorMin = bgRt.anchorMax = new Vector2(.5f, 0f);
                bgRt.pivot = new Vector2(.5f, 1f);
                bgRt.anchoredPosition = new Vector2(0f, 0f);
                bgRt.sizeDelta = new Vector2(360f, 28f);
                _bombStateBg = bgGo.GetComponent<Image>();
                _bombStateBg.color = new Color(0.06f, 0.08f, 0.12f, 0.78f);
                _bombStateBg.raycastTarget = false;
                _bombStateText.transform.SetParent(bgRt, true);
                _bombStateText.rectTransform.anchorMin = Vector2.zero;
                _bombStateText.rectTransform.anchorMax = Vector2.one;
                _bombStateText.rectTransform.offsetMin = Vector2.zero;
                _bombStateText.rectTransform.offsetMax = Vector2.zero;
                bgGo.SetActive(false);
            }

            if (_defuseLabelText == null && defuseBarRoot != null)
            {
                Font font = healthText != null ? healthText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                var go = new GameObject("DefuseLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(Outline));
                var rt = go.GetComponent<RectTransform>();
                rt.SetParent(defuseBarRoot.transform, false);
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                _defuseLabelText = go.GetComponent<Text>();
                _defuseLabelText.font = font;
                _defuseLabelText.fontSize = 16;
                _defuseLabelText.fontStyle = FontStyle.Bold;
                _defuseLabelText.alignment = TextAnchor.MiddleCenter;
                _defuseLabelText.color = new Color(.95f, .98f, 1f, 1f);
                _defuseLabelText.raycastTarget = false;
                _defuseLabelText.text = "DESARMANDO";
                var ol = go.GetComponent<Outline>();
                ol.effectColor = new Color(0f, 0f, 0f, .9f);
                ol.effectDistance = new Vector2(1, -1);
            }
        }

        private float _nextNetworkText;

        private void UpdateNetworkPanel()
        {
            if (_netPanel == null) return;
            var net = OnlineMultiplayerManager.Instance;
            bool visible = PlayerPrefs.GetInt(NetPanelPreference, 0) != 0 && net != null && net.IsOnlineActive;
            if (_netPanel.gameObject.activeSelf != visible) _netPanel.gameObject.SetActive(visible);
            if (!visible) { _nextNetworkText = 0; return; }
            if (Time.unscaledTime < _nextNetworkText) return;
            _nextNetworkText = Time.unscaledTime + .25f;

            var t = net.Telemetry;
            string first = t.HasPingSample ? $"RTT {t.PingMs:F0} ms   |   Jitter {t.JitterMs:F0} ms" : "RTT: aguardando amostras";
            string second = t.HasPacketLossSample ? $"Sondas expiradas {t.PacketLossPercent:F0}%" : "Perda de sondas: sem amostra";
            var dispatch = t.Dispatch;
            string third = $"Fila {dispatch.FramesWithBacklog}q  |  pico {dispatch.PeakDispatchMs:F1}ms";
            _netPanel.text = first + "\n" + second + "\n" + third;
        }

        private void UpdateRadar()
        {
            if (radarContainer == null) return;
            if (_playerTransform == null)
            {
                var player = GameObject.FindWithTag("Player");
                if (player != null) _playerTransform = player.transform;
            }

            var map = _radarGame != null ? _radarGame.ActiveMap : null;
            if (_shownMap != map)
            {
                _shownMap = map;
                _shownDeck = int.MinValue;
                _radarPlan?.Bind(map);
            }
            int deck = _playerTransform != null && _radarPlan != null
                ? _radarPlan.SetDeck(_playerTransform.position) : 0;
            if (_radarPlan != null) _radarPlan.SetView(GameSettingsManager.RadarZoom,
                _playerTransform != null ? _playerTransform.position : Vector3.zero);
            if (_currentCallout != null)
            {
                bool showCallout = GameSettingsManager.RadarCalloutsEnabled && map != null && _playerTransform != null;
                _currentCallout.gameObject.SetActive(showCallout);
                if (showCallout) _currentCallout.text = MapCallouts.Resolve(map.mapId, _playerTransform.position);
            }
            if (deck != _shownDeck && _radarLabel != null)
            {
                _shownDeck = deck;
                _radarLabel.text = (map != null ? map.displayName : "RADAR") +
                    (deck > 0 ? "   -  ALTO" : deck < 0 ? "   -  BAIXO" : "");
            }

            float halfW = Mathf.Max(0f, (radarContainer.rect.width * .5f) - 8f);
            float halfH = Mathf.Max(0f, (radarContainer.rect.height * .5f) - 14f);
            UpdateSiteLabel(_radarA, map?.bombSiteA, deck, halfW, halfH);
            UpdateSiteLabel(_radarB, map?.bombSiteB, deck, halfW, halfH);
            _radarCallouts?.Refresh(map, _radarPlan, deck, _playerTransform != null ? _playerTransform.position : Vector3.zero);
            EnsureRadarCapacity();
            if (radarPlayerArrow != null && _playerTransform != null)
            {
                radarPlayerArrow.anchoredPosition = WorldToRadarPos(_playerTransform.position, halfW, halfH);
                radarPlayerArrow.localRotation = Quaternion.Euler(0f, 0f, -_playerTransform.eulerAngles.y);
            }
            if (radarBombIcon != null)
            {
                PlantedBomb bomb = _radarGame != null ? _radarGame.ActiveBomb : null;
                Vector3 dropped = default;
                bool planted = bomb != null && !bomb.IsFinished;
                bool loose = !planted && _radarGame != null && _radarGame.TryGetRadarDroppedC4(out dropped) &&
                    _playerTransform != null && (_playerTransform.position - dropped).sqrMagnitude <= 18f * 18f &&
                    !Physics.Linecast(_playerTransform.position + Vector3.up * 1.4f, dropped + Vector3.up * .35f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool inside = (planted || loose) && (_radarPlan == null || _radarPlan.Contains(planted ? bomb.transform.position : dropped, 8));
                radarBombIcon.gameObject.SetActive(inside);
                if (planted || loose)
                {
                    radarBombIcon.anchoredPosition = WorldToRadarPos(planted ? bomb.transform.position : dropped, halfW, halfH);
                    radarBombIcon.localRotation = Quaternion.Euler(0, 0, planted ? 45 : 0);
                    if (radarBombIcon.TryGetComponent<Image>(out var icon))
                        icon.color = planted ? new Color32(255, 116, 82, 255) : new Color32(240, 217, 140, 255);
                    if (_objectiveIcon != null)
                    {
                        _objectiveIcon.text = planted ? "!" : "C4";
                        _objectiveIcon.rectTransform.localRotation = Quaternion.Euler(0, 0, planted ? -45 : 0);
                    }
                }
            }

            if (radarBotDots == null || radarBotDots.Length == 0) return;
            int dot = 0;
            // Bots in local matches are opponents; only training can display every bot.
            if (_radarGame != null && _radarGame.IsTrainingMode)
                foreach (var bot in BotAI.ActiveBots)
                    if (dot < radarBotDots.Length && bot != null && bot.IsAliveForRadar)
                        PlaceRadarDot(radarBotDots[dot++], bot.transform.position, deck, halfW, halfH);
            var net = OnlineMultiplayerManager.Instance;
            if (net != null && net.IsOnlineActive &&
                (_radarGame == null || _radarGame.CurrentGameMode != GameMode.Deathmatch))
                foreach (var avatar in net.RemotePlayers.Values)
                {
                    if (dot >= radarBotDots.Length) break;
                    if (avatar == null || !avatar.isAlive || avatar.team != net.LocalTeam) continue;
                    PlaceRadarDot(radarBotDots[dot++], avatar.transform.position, deck, halfW, halfH);
                }
            for (; dot < radarBotDots.Length; dot++)
                if (radarBotDots[dot] != null) radarBotDots[dot].gameObject.SetActive(false);
        }

        private void UpdateSiteLabel(Text label, Transform site, int deck, float halfW, float halfH)
        {
            if (label == null) return;
            bool stacked = _shownMap != null && (_shownMap.mapId == "reactor" || _shownMap.mapId == "torre");
            bool rightFloor = site == null || _radarPlan == null || deck == _radarPlan.FloorFor(site.position);
            label.gameObject.SetActive(site != null && (!stacked || rightFloor) &&
                (_radarPlan == null || _radarPlan.Contains(site.position, 12)));
            if (site == null) return;
            label.rectTransform.anchoredPosition = WorldToRadarPos(site.position, halfW, halfH);
            label.color = new Color32(255, 218, 140, _radarPlan != null && deck != _radarPlan.FloorFor(site.position)
                ? (byte)110 : (byte)240);
        }

        private void PlaceRadarDot(RectTransform dot, Vector3 point, int deck, float halfW, float halfH)
        {
            if (dot == null) return;
            bool visible = _radarPlan == null || _radarPlan.Contains(point, 5);
            dot.gameObject.SetActive(visible);
            if (!visible) return;
            dot.anchoredPosition = WorldToRadarPos(point, halfW, halfH);
            int floor = _radarPlan != null ? _radarPlan.FloorFor(point) - deck : 0;
            dot.localRotation = Quaternion.Euler(0, 0, floor == 0 ? 0 : 45);
            dot.sizeDelta = floor == 0 ? new Vector2(9, 9) : new Vector2(7, 7);
            if (dot.TryGetComponent<Image>(out var image))
                image.color = floor > 0 ? new Color32(186, 229, 255, 180) : floor < 0
                    ? new Color32(116, 136, 215, 155) : new Color32(101, 206, 255, 255);
        }

        private void EnsureRadarCapacity()
        {
            if (radarBotDots == null || radarBotDots.Length == 0 || radarBotDots[0] == null) return;
            var net = OnlineMultiplayerManager.Instance;
            int needed = Mathf.Min(32, BotAI.ActiveBots.Count + (net != null && net.IsOnlineActive ? net.RemotePlayers.Count : 0));
            if (needed <= radarBotDots.Length) return;
            int oldLength = radarBotDots.Length;
            System.Array.Resize(ref radarBotDots, Mathf.Min(32, Mathf.Max(needed, oldLength * 2)));
            for (int i = oldLength; i < radarBotDots.Length; i++)
            {
                radarBotDots[i] = Instantiate(radarBotDots[0], radarBotDots[0].parent, false);
                radarBotDots[i].gameObject.SetActive(false);
            }
        }

        private Vector2 WorldToRadarPos(Vector3 worldPos, float halfW, float halfH)
        {
            if (_radarPlan != null) return _radarPlan.ProjectTo(radarContainer, worldPos);
            MapDefinition map = _radarGame != null ? _radarGame.ActiveMap : null;
            Rect bounds = map != null ? map.RadarWorldBounds : new Rect(-42f, -40f, 84f, 80f);
            float nx = Mathf.InverseLerp(bounds.xMin, bounds.xMax, worldPos.x) * 2f - 1f;
            float ny = Mathf.InverseLerp(bounds.yMin, bounds.yMax, worldPos.z) * 2f - 1f;
            return new Vector2(nx * halfW, ny * halfH + 6f);
        }
    }
}
