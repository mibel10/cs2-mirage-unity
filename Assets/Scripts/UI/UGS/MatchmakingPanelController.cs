using CS2Prototype.Multiplayer;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI.UGS
{
    /// <summary>
    /// UI controller for matchmaking queue selection, search status, cancellation,
    /// estimated wait time, and ping filtering.
    /// Designed to be compile-safe and integration-friendly for UGS matchmaking flows.
    /// </summary>
    public class MatchmakingPanelController : MonoBehaviour
    {
        public enum SearchState
        {
            Idle = 0,
            Searching = 1,
            MatchFound = 2,
            Connecting = 3,
            Cancelled = 4,
            Failed = 5
        }

        [Serializable]
        public class QueueOption
        {
            [Tooltip("Internal queue identifier used by matchmaking integration.")]
            public string queueId = "casual";

            [Tooltip("Display label shown in the UI.")]
            public string displayName = "Casual";

            [Tooltip("Optional short description shown when this queue is selected.")]
            public string description = string.Empty;

            [Tooltip("Optional button bound to this queue option.")]
            public Button button;
        }

        [Header("Panel")]
        [SerializeField] private GameObject panelRoot;

        [Header("Queue Selection")]
        [SerializeField] private List<QueueOption> queueOptions = new List<QueueOption>();
        [SerializeField] private int defaultQueueIndex;
        [SerializeField] private Text selectedQueueText;
        [SerializeField] private Text queueDescriptionText;

        [Header("Search Controls")]
        [SerializeField] private Button searchButton;
        [SerializeField] private Button cancelButton;
        [SerializeField] private Text searchButtonText;
        [SerializeField] private Text cancelButtonText;

        [Header("Status")]
        [SerializeField] private Text statusText;
        [SerializeField] private Text elapsedTimeText;
        [SerializeField] private Text estimatedTimeText;
        [SerializeField] private GameObject searchingIndicator;

        [Header("Ping Filter")]
        [SerializeField] private Slider pingFilterSlider;
        [SerializeField] private Text pingFilterValueText;
        [SerializeField] private int pingFilterMin = 25;
        [SerializeField] private int pingFilterMax = 200;
        [SerializeField] private int pingFilterDefault = 80;

        [Header("Behavior")]
        [SerializeField] private bool autoHideOnMatchFound;
        [SerializeField] private float matchFoundDisplaySeconds = 2f;
        [Tooltip("Fail Searching after this many seconds. Zero disables the deadline.")]
        [SerializeField] private float searchTimeoutSeconds = 180f;
        [Tooltip("Fail Connecting after this many seconds. Zero disables the deadline.")]
        [SerializeField] private float connectingTimeoutSeconds = 60f;

        private readonly List<Button> _runtimeQueueButtons = new List<Button>();
        private readonly List<UnityEngine.Events.UnityAction> _runtimeQueueActions = new List<UnityEngine.Events.UnityAction>();
        private int _selectedQueueIndex = -1;
        private SearchState _state = SearchState.Idle;
        private float _searchElapsedSeconds;
        private float _estimatedWaitSeconds = -1f;
        private float _matchFoundTimer;
        private float _connectingElapsedSeconds;
        private bool _listenersBound;
        private bool _pingConfigured;
        private bool _matchFoundAutoHidden;

        /// <summary>Raised when the player requests to start searching the selected queue.</summary>
        public event Action<string> QueueSearchRequested;

        /// <summary>Raised when the player requests to cancel the active search.</summary>
        public event Action<string> QueueCancelRequested;

        /// <summary>Raised when the selected queue changes. Provides queue id.</summary>
        public event Action<string> QueueSelectionChanged;

        /// <summary>Raised when the ping filter changes. Provides max ping in ms.</summary>
        public event Action<int> PingFilterChanged;

        /// <summary>Raised when the matchmaking UI state changes.</summary>
        public event Action<SearchState> SearchStateChanged;

        public SearchState CurrentState => _state;
        public bool IsVisible => panelRoot == null || panelRoot.activeSelf;
        public bool IsSearching => _state == SearchState.Searching;
        public float SearchElapsedSeconds => _searchElapsedSeconds;
        public float EstimatedWaitSeconds => _estimatedWaitSeconds;
        public int MaxPing => GetCurrentPingFilter();
        public string SelectedQueueId => GetSelectedQueueId();
        public string SelectedQueueDisplayName => GetSelectedQueueDisplayName();

        private void Awake()
        {
            EnsureDefaultQueueOptions();
            ClampQueueSelection();
        }

        private void OnEnable()
        {
            BindListeners();
            ConfigurePingSlider();
            RefreshQueueSelectionUI();
            RefreshPingFilterUI();
            RefreshStateUI();
        }

        private void OnDisable()
        {
            UnbindListeners();
        }

        private void Update()
        {
            if (_state == SearchState.Searching)
            {
                _searchElapsedSeconds += Time.unscaledDeltaTime;
                UpdateTimeLabels();
                if (searchTimeoutSeconds > 0f && _searchElapsedSeconds >= searchTimeoutSeconds)
                {
                    SetFailed("Tempo de busca esgotado. Tente novamente.");
                    QueueCancelRequested?.Invoke(GetSelectedQueueId());
                }
            }
            else if (_state == SearchState.Connecting)
            {
                _connectingElapsedSeconds += Time.unscaledDeltaTime;
                if (connectingTimeoutSeconds > 0f && _connectingElapsedSeconds >= connectingTimeoutSeconds)
                {
                    SetFailed("Connection timed out. Please try again.");
                }
            }
            else if (_state == SearchState.MatchFound && autoHideOnMatchFound && matchFoundDisplaySeconds > 0f && !_matchFoundAutoHidden)
            {
                _matchFoundTimer -= Time.unscaledDeltaTime;
                if (_matchFoundTimer <= 0f)
                {
                    _matchFoundAutoHidden = true;
                    SetVisible(false);
                }
            }
        }

        public void SetVisible(bool visible)
        {
            if (panelRoot != null)
            {
                panelRoot.SetActive(visible);
            }
            else
            {
                gameObject.SetActive(visible);
            }

            if (visible)
            {
                RefreshQueueSelectionUI();
                RefreshPingFilterUI();
                RefreshStateUI();
            }
        }

        public void ToggleVisible()
        {
            SetVisible(!IsVisible);
        }

        public void SetQueueOptions(IEnumerable<QueueOption> options, int selectedIndex = 0)
        {
            queueOptions.Clear();
            if (options != null)
            {
                foreach (QueueOption option in options)
                {
                    if (option == null)
                        continue;

                    queueOptions.Add(new QueueOption
                    {
                        queueId = NormalizeQueueId(option.queueId),
                        displayName = string.IsNullOrWhiteSpace(option.displayName) ? option.queueId : option.displayName.Trim(),
                        description = option.description ?? string.Empty,
                        button = option.button
                    });
                }
            }

            EnsureDefaultQueueOptions();
            _selectedQueueIndex = Mathf.Clamp(selectedIndex, 0, queueOptions.Count - 1);
            RebindQueueButtons();
            RefreshQueueSelectionUI();
        }

        public void SelectQueueByIndex(int index)
        {
            EnsureDefaultQueueOptions();
            if (queueOptions.Count == 0)
                return;

            int clamped = Mathf.Clamp(index, 0, queueOptions.Count - 1);
            if (_selectedQueueIndex == clamped)
            {
                RefreshQueueSelectionUI();
                return;
            }

            _selectedQueueIndex = clamped;
            RefreshQueueSelectionUI();
            QueueSelectionChanged?.Invoke(GetSelectedQueueId());
        }

        public bool SelectQueueById(string queueId)
        {
            string normalized = NormalizeQueueId(queueId);
            if (string.IsNullOrEmpty(normalized))
                return false;

            EnsureDefaultQueueOptions();
            for (int i = 0; i < queueOptions.Count; i++)
            {
                if (string.Equals(NormalizeQueueId(queueOptions[i].queueId), normalized, StringComparison.OrdinalIgnoreCase))
                {
                    SelectQueueByIndex(i);
                    return true;
                }
            }

            return false;
        }

        public void StartSearch()
        {
            if (MirageMatchPoolSelection.Current == MirageMatchPool.Protected)
            {
                FindFirstObjectByType<CS2Prototype.UI.MainMenuController>()?.SearchProtectedMatch();
                return;
            }
            EnsureDefaultQueueOptions();
            ClampQueueSelection();

            if (_state == SearchState.Searching)
                return;

            _state = SearchState.Searching;
            _searchElapsedSeconds = 0f;
            _connectingElapsedSeconds = 0f;
            _matchFoundTimer = 0f;
            _matchFoundAutoHidden = false;
            _estimatedWaitSeconds = -1f;

            RefreshStateUI();
            SearchStateChanged?.Invoke(_state);
            QueueSearchRequested?.Invoke(GetSelectedQueueId());
        }

        public void CancelSearch()
        {
            if (_state != SearchState.Searching && _state != SearchState.MatchFound && _state != SearchState.Connecting)
            {
                SetStatusMessage("No active matchmaking search to cancel.", new Color(1f, 0.8f, 0.35f, 1f));
                RefreshStateUI();
                return;
            }

            string queueId = GetSelectedQueueId();
            _state = SearchState.Cancelled;
            _matchFoundTimer = 0f;
            RefreshStateUI();
            SearchStateChanged?.Invoke(_state);
            QueueCancelRequested?.Invoke(queueId);
        }

        public void SetSearching(string statusMessage = null, float estimatedWaitSeconds = -1f)
        {
            _state = SearchState.Searching;
            if (_searchElapsedSeconds <= 0f)
                _searchElapsedSeconds = 0f;
            if (estimatedWaitSeconds >= 0f)
                _estimatedWaitSeconds = estimatedWaitSeconds;

            RefreshStateUI(statusMessage);
            SearchStateChanged?.Invoke(_state);
        }

        public void SetMatchFound(string statusMessage = null)
        {
            _state = SearchState.MatchFound;
            _matchFoundAutoHidden = false;
            _matchFoundTimer = Mathf.Max(0f, matchFoundDisplaySeconds);
            RefreshStateUI(string.IsNullOrWhiteSpace(statusMessage) ? "Match found! Connecting..." : statusMessage);
            SearchStateChanged?.Invoke(_state);
        }

        public void SetConnecting(string statusMessage = null)
        {
            _state = SearchState.Connecting;
            _connectingElapsedSeconds = 0f;
            RefreshStateUI(string.IsNullOrWhiteSpace(statusMessage) ? "Connecting to match..." : statusMessage);
            SearchStateChanged?.Invoke(_state);
        }

        public void SetFailed(string errorMessage)
        {
            _state = SearchState.Failed;
            RefreshStateUI(string.IsNullOrWhiteSpace(errorMessage) ? "Matchmaking failed." : errorMessage, new Color(1f, 0.45f, 0.35f, 1f));
            SearchStateChanged?.Invoke(_state);
        }

        public void ResetToIdle(string statusMessage = null)
        {
            _state = SearchState.Idle;
            _searchElapsedSeconds = 0f;
            _connectingElapsedSeconds = 0f;
            _matchFoundTimer = 0f;
            _matchFoundAutoHidden = false;
            RefreshStateUI(string.IsNullOrWhiteSpace(statusMessage) ? "Select a queue and start matchmaking." : statusMessage);
            SearchStateChanged?.Invoke(_state);
        }

        public void SetEstimatedWaitSeconds(float seconds)
        {
            _estimatedWaitSeconds = seconds;
            UpdateTimeLabels();
        }

        public void SetPingFilter(int maxPing)
        {
            int clamped = ClampPing(maxPing);
            if (pingFilterSlider != null)
            {
                pingFilterSlider.SetValueWithoutNotify(clamped);
            }

            RefreshPingFilterUI();
        }

        public void SetStatusMessage(string message, Color? color = null)
        {
            if (statusText == null)
                return;

            statusText.text = message ?? string.Empty;
            statusText.color = color ?? GetStateColor(_state);
        }

        private void BindListeners()
        {
            if (_listenersBound)
                return;

            if (searchButton != null)
                searchButton.onClick.AddListener(HandleSearchClicked);

            if (cancelButton != null)
                cancelButton.onClick.AddListener(HandleCancelClicked);

            if (pingFilterSlider != null)
                pingFilterSlider.onValueChanged.AddListener(HandlePingFilterChanged);

            RebindQueueButtons();
            _listenersBound = true;
        }

        private void UnbindListeners()
        {
            if (!_listenersBound)
                return;

            if (searchButton != null)
                searchButton.onClick.RemoveListener(HandleSearchClicked);

            if (cancelButton != null)
                cancelButton.onClick.RemoveListener(HandleCancelClicked);

            if (pingFilterSlider != null)
                pingFilterSlider.onValueChanged.RemoveListener(HandlePingFilterChanged);

            UnbindQueueButtons();
            _listenersBound = false;
        }

        private void RebindQueueButtons()
        {
            UnbindQueueButtons();
            EnsureDefaultQueueOptions();

            for (int i = 0; i < queueOptions.Count; i++)
            {
                Button button = queueOptions[i] != null ? queueOptions[i].button : null;
                if (button == null)
                    continue;

                int capturedIndex = i;
                UnityEngine.Events.UnityAction action = () => SelectQueueByIndex(capturedIndex);
                button.onClick.AddListener(action);
                _runtimeQueueButtons.Add(button);
                _runtimeQueueActions.Add(action);
            }
        }

        private void UnbindQueueButtons()
        {
            for (int i = 0; i < _runtimeQueueButtons.Count; i++)
            {
                Button button = _runtimeQueueButtons[i];
                UnityEngine.Events.UnityAction action = i < _runtimeQueueActions.Count ? _runtimeQueueActions[i] : null;
                if (button != null && action != null)
                    button.onClick.RemoveListener(action);
            }

            _runtimeQueueButtons.Clear();
            _runtimeQueueActions.Clear();
        }

        private void HandleSearchClicked()
        {
            StartSearch();
        }

        private void HandleCancelClicked()
        {
            CancelSearch();
        }

        private void HandlePingFilterChanged(float value)
        {
            int ping = ClampPing(Mathf.RoundToInt(value));
            RefreshPingFilterUI();
            PingFilterChanged?.Invoke(ping);
        }

        private void ConfigurePingSlider()
        {
            if (pingFilterSlider == null)
                return;

            int min = Mathf.Max(1, Mathf.Min(pingFilterMin, pingFilterMax));
            int max = Mathf.Max(min, Mathf.Max(pingFilterMin, pingFilterMax));
            pingFilterMin = min;
            pingFilterMax = max;

            pingFilterSlider.wholeNumbers = true;
            pingFilterSlider.minValue = min;
            pingFilterSlider.maxValue = max;
            if (!_pingConfigured)
            {
                pingFilterSlider.SetValueWithoutNotify(ClampPing(pingFilterDefault));
                _pingConfigured = true;
            }
            else
            {
                // Preserve the user's current value on re-enable instead of silently
                // resetting the slider to the default without notifying subscribers.
                pingFilterSlider.SetValueWithoutNotify(ClampPing(Mathf.RoundToInt(pingFilterSlider.value)));
            }
        }

        private void RefreshQueueSelectionUI()
        {
            EnsureDefaultQueueOptions();
            ClampQueueSelection();

            QueueOption selected = _selectedQueueIndex >= 0 && _selectedQueueIndex < queueOptions.Count
                ? queueOptions[_selectedQueueIndex]
                : null;

            if (selectedQueueText != null)
            {
                selectedQueueText.text = selected != null ? selected.displayName : "No Queue";
            }

            if (queueDescriptionText != null)
            {
                string description = selected != null ? selected.description : string.Empty;
                queueDescriptionText.text = string.IsNullOrWhiteSpace(description)
                    ? "Choose a queue mode to begin matchmaking."
                    : description;
            }

            for (int i = 0; i < queueOptions.Count; i++)
            {
                QueueOption option = queueOptions[i];
                if (option?.button == null)
                    continue;

                bool isSelected = i == _selectedQueueIndex;
                option.button.interactable = _state != SearchState.Searching || isSelected;

                Image image = option.button.GetComponent<Image>();
                if (image != null)
                {
                    image.color = isSelected
                        ? new Color(0.90f, 0.58f, 0.12f, 1f)
                        : new Color(0.18f, 0.22f, 0.28f, 1f);
                }

                Text label = option.button.GetComponentInChildren<Text>();
                if (label != null && !string.IsNullOrWhiteSpace(option.displayName))
                {
                    label.text = option.displayName;
                }
            }
        }

        private void RefreshPingFilterUI()
        {
            if (pingFilterValueText != null)
            {
                pingFilterValueText.text = $"Max Ping: {GetCurrentPingFilter()} ms";
            }
        }

        private void RefreshStateUI(string statusOverride = null, Color? statusColorOverride = null)
        {
            bool searching = _state == SearchState.Searching;
            bool canCancel = _state == SearchState.Searching || _state == SearchState.MatchFound || _state == SearchState.Connecting;

            if (searchButton != null)
                searchButton.interactable = !searching;

            if (cancelButton != null)
                cancelButton.interactable = canCancel;

            if (searchButtonText != null)
                searchButtonText.text = searching ? "SEARCHING..." : "FIND MATCH";

            if (cancelButtonText != null)
                cancelButtonText.text = "CANCEL";

            if (searchingIndicator != null)
                searchingIndicator.SetActive(searching || _state == SearchState.Connecting);

            RefreshQueueSelectionUI();
            UpdateTimeLabels();

            string status = statusOverride;
            if (string.IsNullOrWhiteSpace(status))
            {
                status = BuildDefaultStatusMessage();
            }

            SetStatusMessage(status, statusColorOverride ?? GetStateColor(_state));
        }

        private void UpdateTimeLabels()
        {
            if (elapsedTimeText != null)
            {
                elapsedTimeText.text = $"Elapsed: {FormatDuration(_searchElapsedSeconds)}";
            }

            if (estimatedTimeText != null)
            {
                if (_estimatedWaitSeconds < 0f)
                {
                    estimatedTimeText.text = "Estimated: --:--";
                }
                else
                {
                    float remaining = _state == SearchState.Searching
                        ? Mathf.Max(0f, _estimatedWaitSeconds - _searchElapsedSeconds)
                        : Mathf.Max(0f, _estimatedWaitSeconds);
                    estimatedTimeText.text = $"Estimated: {FormatDuration(remaining)}";
                }
            }
        }

        private string BuildDefaultStatusMessage()
        {
            string queueName = GetSelectedQueueDisplayName();
            switch (_state)
            {
                case SearchState.Searching:
                    return $"Searching {queueName}... Max ping {GetCurrentPingFilter()} ms.";
                case SearchState.MatchFound:
                    return $"Match found for {queueName}.";
                case SearchState.Connecting:
                    return $"Connecting to {queueName} match...";
                case SearchState.Cancelled:
                    return "Matchmaking cancelled.";
                case SearchState.Failed:
                    return "Matchmaking failed. Please try again.";
                default:
                    return "Select a queue and start matchmaking.";
            }
        }

        private static Color GetStateColor(SearchState state)
        {
            switch (state)
            {
                case SearchState.Searching:
                    return new Color(0.35f, 0.85f, 1f, 1f);
                case SearchState.MatchFound:
                case SearchState.Connecting:
                    return new Color(0.35f, 0.95f, 0.55f, 1f);
                case SearchState.Cancelled:
                    return new Color(1f, 0.75f, 0.25f, 1f);
                case SearchState.Failed:
                    return new Color(1f, 0.45f, 0.35f, 1f);
                default:
                    return new Color(0.85f, 0.85f, 0.85f, 1f);
            }
        }

        private int GetCurrentPingFilter()
        {
            if (pingFilterSlider == null)
                return ClampPing(pingFilterDefault);

            return ClampPing(Mathf.RoundToInt(pingFilterSlider.value));
        }

        private int ClampPing(int ping)
        {
            int min = Mathf.Max(1, Mathf.Min(pingFilterMin, pingFilterMax));
            int max = Mathf.Max(min, Mathf.Max(pingFilterMin, pingFilterMax));
            return Mathf.Clamp(ping, min, max);
        }

        private void EnsureDefaultQueueOptions()
        {
            if (queueOptions == null)
                queueOptions = new List<QueueOption>();

            if (queueOptions.Count > 0)
                return;

            queueOptions.Add(new QueueOption
            {
                queueId = "competitive",
                displayName = "Competitive",
                description = "Ranked 5v5 competitive matchmaking."
            });
            queueOptions.Add(new QueueOption
            {
                queueId = "casual",
                displayName = "Casual",
                description = "Relaxed matches with quick queue times."
            });
            queueOptions.Add(new QueueOption
            {
                queueId = "deathmatch",
                displayName = "Deathmatch",
                description = "Fast respawn warmup and aim practice."
            });
        }

        private void ClampQueueSelection()
        {
            EnsureDefaultQueueOptions();
            if (queueOptions.Count == 0)
            {
                _selectedQueueIndex = -1;
                return;
            }

            if (_selectedQueueIndex < 0 || _selectedQueueIndex >= queueOptions.Count)
            {
                _selectedQueueIndex = Mathf.Clamp(defaultQueueIndex, 0, queueOptions.Count - 1);
            }
        }

        private string GetSelectedQueueId()
        {
            QueueOption option = GetSelectedOption();
            return option != null ? NormalizeQueueId(option.queueId) : string.Empty;
        }

        private string GetSelectedQueueDisplayName()
        {
            QueueOption option = GetSelectedOption();
            if (option == null)
                return "Queue";

            if (!string.IsNullOrWhiteSpace(option.displayName))
                return option.displayName.Trim();

            if (!string.IsNullOrWhiteSpace(option.queueId))
                return option.queueId.Trim();

            return "Queue";
        }

        private QueueOption GetSelectedOption()
        {
            if (queueOptions == null || queueOptions.Count == 0)
                return null;

            if (_selectedQueueIndex < 0 || _selectedQueueIndex >= queueOptions.Count)
                return null;

            return queueOptions[_selectedQueueIndex];
        }

        private static string NormalizeQueueId(string queueId)
        {
            return string.IsNullOrWhiteSpace(queueId) ? string.Empty : queueId.Trim();
        }

        private static string FormatDuration(float seconds)
        {
            if (seconds < 0f)
                seconds = 0f;

            int totalSeconds = Mathf.FloorToInt(seconds);
            int minutes = totalSeconds / 60;
            int secs = totalSeconds % 60;
            return $"{minutes:00}:{secs:00}";
        }
    }
}
