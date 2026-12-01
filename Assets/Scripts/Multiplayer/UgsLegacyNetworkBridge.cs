using System;
using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    /// <summary>
    /// Adapter bridge between the legacy <see cref="OnlineMultiplayerManager"/> and future
    /// Unity Gaming Services (UGS) multiplayer integration.
    ///
    /// This class intentionally does not reference UGS packages so it can compile in projects
    /// that have not installed them yet. UGS integration code can subscribe to hooks, provide
    /// feature-flag checks, and push status/join-code updates through this bridge while the
    /// legacy Noray-based manager remains the active transport.
    /// </summary>
    public class UgsLegacyNetworkBridge : MonoBehaviour
    {
        /// <summary>
        /// High-level status exposed to UGS/UI integration layers.
        /// Values are transport-agnostic so a future UGS backend can report the same states.
        /// </summary>
        public enum UgsBridgeStatus
        {
            Disabled = 0,
            Idle = 1,
            Connecting = 2,
            Hosting = 3,
            Joining = 4,
            Connected = 5,
            Failed = 6,
            Disconnected = 7
        }

        [Header("Legacy")]
        [SerializeField] private OnlineMultiplayerManager legacyManager;

        [Header("Feature Flags")]
        [Tooltip("Optional local fallback when no external feature-flag provider is wired.")]
        [SerializeField] private bool ugsMultiplayerEnabledFallback;

        [Tooltip("Optional local fallback for UGS relay/join-code flow.")]
        [SerializeField] private bool ugsRelayEnabledFallback;

        private Func<string, bool> _featureFlagCheck;
        private Func<string> _ugsJoinCodeProvider;
        private Func<UgsBridgeStatus> _ugsStatusProvider;
        private bool _legacyEventsSubscribed;
        private string _lastKnownJoinCode = string.Empty;
        private UgsBridgeStatus _lastKnownStatus = UgsBridgeStatus.Idle;

        /// <summary>Raised when the effective bridge status changes.</summary>
        public event Action<UgsBridgeStatus, string> OnStatusChanged;

        /// <summary>Raised when the effective join code changes (legacy or UGS-provided).</summary>
        public event Action<string> OnJoinCodeChanged;

        /// <summary>Raised when a legacy host is ready with an invite/join code.</summary>
        public event Action<string> OnLegacyHostReady;

        /// <summary>Raised when the legacy client has joined a host.</summary>
        public event Action OnLegacyClientJoined;

        /// <summary>Raised when the legacy connection flow fails.</summary>
        public event Action<string> OnLegacyConnectionFailed;

        /// <summary>Wrapped legacy manager. Can be assigned in inspector or resolved at runtime.</summary>
        public OnlineMultiplayerManager LegacyManager
        {
            get => legacyManager;
            set
            {
                if (ReferenceEquals(legacyManager, value))
                    return;

                UnsubscribeLegacyEvents();
                legacyManager = value;
                SubscribeLegacyEvents();
                RefreshFromLegacy();
            }
        }

        /// <summary>Current effective status, preferring an external UGS status provider when present.</summary>
        public UgsBridgeStatus CurrentStatus => EvaluateCurrentStatus();

        /// <summary>Last status message from legacy manager, or a bridge-generated message.</summary>
        public string CurrentStatusMessage => legacyManager != null
            ? legacyManager.StatusMessage
            : GetDefaultStatusMessage(_lastKnownStatus);

        /// <summary>
        /// Current effective join code. Prefers UGS provider when it returns a non-empty code,
        /// otherwise falls back to the legacy invite/room code.
        /// </summary>
        public string CurrentJoinCode => EvaluateCurrentJoinCode();

        /// <summary>True when a feature-flag provider enables UGS multiplayer.</summary>
        public bool IsUgsMultiplayerEnabled => IsFeatureEnabled("ugs.multiplayer", ugsMultiplayerEnabledFallback);

        /// <summary>True when a feature-flag provider enables UGS relay/join-code flow.</summary>
        public bool IsUgsRelayEnabled => IsFeatureEnabled("ugs.relay", ugsRelayEnabledFallback);

        private void Awake()
        {
            if (legacyManager == null)
                legacyManager = OnlineMultiplayerManager.Instance != null
                    ? OnlineMultiplayerManager.Instance
                    : FindFirstObjectByType<OnlineMultiplayerManager>();

            SubscribeLegacyEvents();
            RefreshFromLegacy();
        }

        private void OnEnable()
        {
            SubscribeLegacyEvents();
            RefreshFromLegacy();
        }

        private void OnDisable()
        {
            UnsubscribeLegacyEvents();
        }

        private void OnDestroy()
        {
            UnsubscribeLegacyEvents();
        }

        /// <summary>
        /// Registers a feature-flag check hook. The callback receives a flag key and returns true when enabled.
        /// Pass null to clear the external provider and use local fallbacks.
        /// </summary>
        public void SetFeatureFlagCheck(Func<string, bool> featureFlagCheck)
        {
            _featureFlagCheck = featureFlagCheck;
            NotifyStateIfChanged(force: true);
        }

        /// <summary>
        /// Registers an external UGS join-code provider. The provider should return the current join code,
        /// or null/empty when unavailable.
        /// </summary>
        public void SetUgsJoinCodeProvider(Func<string> joinCodeProvider)
        {
            _ugsJoinCodeProvider = joinCodeProvider;
            NotifyStateIfChanged(force: true);
        }

        /// <summary>
        /// Registers an external UGS status provider. Use this when UGS owns connection state.
        /// Pass null to derive status from the legacy manager.
        /// </summary>
        public void SetUgsStatusProvider(Func<UgsBridgeStatus> statusProvider)
        {
            _ugsStatusProvider = statusProvider;
            NotifyStateIfChanged(force: true);
        }

        /// <summary>
        /// Evaluates a feature flag through the external hook when available, otherwise returns fallback.
        /// Intended for UGS rollout gates without coupling this bridge to a specific flag SDK.
        /// </summary>
        public bool IsFeatureEnabled(string flagName, bool fallback = false)
        {
            if (string.IsNullOrWhiteSpace(flagName))
                return fallback;

            Func<string, bool> check = _featureFlagCheck;
            if (check == null)
                return fallback;

            try
            {
                return check(flagName);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsLegacyNetworkBridge] Feature flag check failed for '{flagName}': {ex.Message}");
                return fallback;
            }
        }

        /// <summary>
        /// Allows UGS integration code to push a status update when it does not use a status provider delegate.
        /// </summary>
        public void ReportUgsStatus(UgsBridgeStatus status, string message = null)
        {
            _lastKnownStatus = status;
            OnStatusChanged?.Invoke(status, string.IsNullOrWhiteSpace(message) ? GetDefaultStatusMessage(status) : message);
        }

        /// <summary>
        /// Allows UGS integration code to push a join code update when it does not use a provider delegate.
        /// </summary>
        public void ReportUgsJoinCode(string joinCode)
        {
            string normalized = NormalizeJoinCode(joinCode);
            if (string.Equals(_lastKnownJoinCode, normalized, StringComparison.Ordinal))
                return;

            _lastKnownJoinCode = normalized;
            OnJoinCodeChanged?.Invoke(_lastKnownJoinCode);
        }

        /// <summary>
        /// Starts hosting through the legacy manager when UGS multiplayer is not enabled.
        /// Returns false when UGS is enabled or the legacy manager is unavailable.
        /// </summary>
        public bool TryStartLegacyHost(string playerName, string team, string mapId = "mirage")
        {
            if (IsUgsMultiplayerEnabled)
            {
                Debug.Log("[UgsLegacyNetworkBridge] Legacy host start skipped because UGS multiplayer is enabled.");
                return false;
            }

            if (legacyManager == null)
            {
                Debug.LogWarning("[UgsLegacyNetworkBridge] Cannot start legacy host: OnlineMultiplayerManager is missing.");
                return false;
            }

            legacyManager.StartHostAsync(playerName, team, mapId);
            NotifyStateIfChanged(force: true);
            return true;
        }

        /// <summary>
        /// Starts joining through the legacy manager when UGS multiplayer is not enabled.
        /// Returns false when UGS is enabled or the legacy manager is unavailable.
        /// </summary>
        public bool TryJoinLegacyByCode(string inviteCode, string playerName, string team)
        {
            if (IsUgsMultiplayerEnabled)
            {
                Debug.Log("[UgsLegacyNetworkBridge] Legacy join skipped because UGS multiplayer is enabled.");
                return false;
            }

            if (legacyManager == null)
            {
                Debug.LogWarning("[UgsLegacyNetworkBridge] Cannot join legacy host: OnlineMultiplayerManager is missing.");
                return false;
            }

            legacyManager.JoinByCodeAsync(inviteCode, playerName, team);
            NotifyStateIfChanged(force: true);
            return true;
        }

        /// <summary>
        /// Disconnects legacy transport. UGS-owned sessions should be disconnected by the UGS integration itself.
        /// </summary>
        public void DisconnectLegacy()
        {
            if (legacyManager == null)
                return;

            legacyManager.Disconnect();
            NotifyStateIfChanged(force: true);
        }

        /// <summary>
        /// Creates a snapshot of bridge state for diagnostics, UI, or UGS migration glue.
        /// </summary>
        public UgsBridgeSnapshot GetSnapshot()
        {
            return new UgsBridgeSnapshot
            {
                Status = CurrentStatus,
                StatusMessage = CurrentStatusMessage,
                JoinCode = CurrentJoinCode,
                LegacyInviteCode = legacyManager != null ? NormalizeJoinCode(legacyManager.InviteCode) : string.Empty,
                LegacyRoomCode = legacyManager != null ? NormalizeJoinCode(legacyManager.RoomCode) : string.Empty,
                IsLegacyOnlineActive = legacyManager != null && legacyManager.IsOnlineActive,
                IsLegacyHost = legacyManager != null && legacyManager.IsHost,
                IsLegacyClient = legacyManager != null && legacyManager.IsClient,
                IsLegacyConnecting = legacyManager != null && legacyManager.IsConnecting,
                IsUgsMultiplayerEnabled = IsUgsMultiplayerEnabled,
                IsUgsRelayEnabled = IsUgsRelayEnabled
            };
        }

        private void SubscribeLegacyEvents()
        {
            if (_legacyEventsSubscribed || legacyManager == null)
                return;

            legacyManager.OnHostReady += HandleLegacyHostReady;
            legacyManager.OnClientJoined += HandleLegacyClientJoined;
            legacyManager.OnConnectionFailed += HandleLegacyConnectionFailed;
            legacyManager.OnStatusChanged += HandleLegacyStatusChanged;
            _legacyEventsSubscribed = true;
        }

        private void UnsubscribeLegacyEvents()
        {
            if (!_legacyEventsSubscribed || legacyManager == null)
                return;

            legacyManager.OnHostReady -= HandleLegacyHostReady;
            legacyManager.OnClientJoined -= HandleLegacyClientJoined;
            legacyManager.OnConnectionFailed -= HandleLegacyConnectionFailed;
            legacyManager.OnStatusChanged -= HandleLegacyStatusChanged;
            _legacyEventsSubscribed = false;
        }

        private void HandleLegacyHostReady(string inviteCode)
        {
            OnLegacyHostReady?.Invoke(NormalizeJoinCode(inviteCode));
            NotifyStateIfChanged(force: true);
        }

        private void HandleLegacyClientJoined()
        {
            OnLegacyClientJoined?.Invoke();
            NotifyStateIfChanged(force: true);
        }

        private void HandleLegacyConnectionFailed(string reason)
        {
            OnLegacyConnectionFailed?.Invoke(reason);
            NotifyStateIfChanged(force: true);
        }

        private void HandleLegacyStatusChanged(string _)
        {
            NotifyStateIfChanged();
        }

        private void RefreshFromLegacy()
        {
            NotifyStateIfChanged(force: true);
        }

        private void NotifyStateIfChanged(bool force = false)
        {
            UgsBridgeStatus status = EvaluateCurrentStatus();
            string joinCode = EvaluateCurrentJoinCode();
            string statusMessage = legacyManager != null ? legacyManager.StatusMessage : GetDefaultStatusMessage(status);

            if (force || status != _lastKnownStatus)
            {
                _lastKnownStatus = status;
                OnStatusChanged?.Invoke(status, statusMessage);
            }

            if (force || !string.Equals(joinCode, _lastKnownJoinCode, StringComparison.Ordinal))
            {
                _lastKnownJoinCode = joinCode;
                OnJoinCodeChanged?.Invoke(_lastKnownJoinCode);
            }
        }

        private UgsBridgeStatus EvaluateCurrentStatus()
        {
            Func<UgsBridgeStatus> provider = _ugsStatusProvider;
            if (provider != null)
            {
                try
                {
                    return provider();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[UgsLegacyNetworkBridge] UGS status provider failed: {ex.Message}");
                }
            }

            return DeriveStatusFromLegacy();
        }

        private UgsBridgeStatus DeriveStatusFromLegacy()
        {
            if (legacyManager == null)
                return UgsBridgeStatus.Idle;

            if (legacyManager.IsConnecting)
                return legacyManager.IsHost ? UgsBridgeStatus.Hosting : UgsBridgeStatus.Connecting;

            if (legacyManager.IsHost && legacyManager.IsOnlineActive)
                return UgsBridgeStatus.Hosting;

            if (legacyManager.IsClient && legacyManager.IsJoined)
                return UgsBridgeStatus.Connected;

            if (legacyManager.IsClient && !legacyManager.IsJoined)
                return UgsBridgeStatus.Joining;

            return UgsBridgeStatus.Idle;
        }

        private string EvaluateCurrentJoinCode()
        {
            Func<string> provider = _ugsJoinCodeProvider;
            if (provider != null)
            {
                try
                {
                    string provided = NormalizeJoinCode(provider());
                    if (!string.IsNullOrEmpty(provided))
                        return provided;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[UgsLegacyNetworkBridge] UGS join code provider failed: {ex.Message}");
                }
            }

            if (legacyManager == null)
                return string.Empty;

            string invite = NormalizeJoinCode(legacyManager.InviteCode);
            if (!string.IsNullOrEmpty(invite))
                return invite;

            return NormalizeJoinCode(legacyManager.RoomCode);
        }

        private static string NormalizeJoinCode(string code)
        {
            return string.IsNullOrWhiteSpace(code) ? string.Empty : code.Trim();
        }

        private static string GetDefaultStatusMessage(UgsBridgeStatus status)
        {
            switch (status)
            {
                case UgsBridgeStatus.Disabled:
                    return "Multiplayer desabilitado por feature flag.";
                case UgsBridgeStatus.Connecting:
                    return "Conectando...";
                case UgsBridgeStatus.Hosting:
                    return "Hospedando sala.";
                case UgsBridgeStatus.Joining:
                    return "Entrando na sala...";
                case UgsBridgeStatus.Connected:
                    return "Conectado.";
                case UgsBridgeStatus.Failed:
                    return "Falha na conexão.";
                case UgsBridgeStatus.Disconnected:
                    return "Desconectado.";
                default:
                    return "Pronto.";
            }
        }

        /// <summary>
        /// Immutable-style data snapshot for UI/diagnostics/UGS glue code.
        /// </summary>
        [Serializable]
        public struct UgsBridgeSnapshot
        {
            public UgsBridgeStatus Status;
            public string StatusMessage;
            public string JoinCode;
            public string LegacyInviteCode;
            public string LegacyRoomCode;
            public bool IsLegacyOnlineActive;
            public bool IsLegacyHost;
            public bool IsLegacyClient;
            public bool IsLegacyConnecting;
            public bool IsUgsMultiplayerEnabled;
            public bool IsUgsRelayEnabled;
        }
    }
}
