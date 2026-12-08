using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using CS2Prototype.Audio;
using CS2Prototype.Multiplayer;
using CS2Prototype.Network.UGS.Auth;
using CS2Prototype.Network.UGS.Relay;
using CS2Prototype.Network.UGS.Security;

namespace CS2Prototype.Network.UGS.Core
{
    /// <summary>
    /// Concrete UGS implementation of <see cref="INetworkGameService"/> backed by
    /// Unity Netcode for GameObjects (NetworkManager + UnityTransport) and UGS Relay.
    /// Uses CustomMessagingManager named messages so gameplay sync works without
    /// requiring NetworkObject prefab registration.
    /// </summary>
    [DisallowMultipleComponent]
    public partial class UgsNetworkGameService : MonoBehaviour, INetworkGameService
    {
        private const string ChannelMessageName = "CS2_MSG";
        private const int DefaultMaxPlayers = 10;

        public static UgsNetworkGameService Instance { get; private set; }

        [Header("Dependencies")]
        [SerializeField] private NetworkManager networkManager;
        [SerializeField] private UnityTransport unityTransport;
        [SerializeField] private HostAuthorityValidator hostAuthorityValidator;

        private readonly UgsRelayService _relayService = new UgsRelayService();
        private readonly UgsAuthService _authService = new UgsAuthService();
        private readonly NetworkRateLimiter _rateLimiter = new NetworkRateLimiter();
        private readonly Dictionary<int, RemotePlayerAvatar> _remotePlayers = new Dictionary<int, RemotePlayerAvatar>();
        private readonly Dictionary<ulong, int> _clientIdToPeerId = new Dictionary<ulong, int>();
        private readonly Dictionary<int, ulong> _peerIdToClientId = new Dictionary<int, ulong>();

        private int _nextPeerId = 2;
        private bool _messagingRegistered;

        public bool IsAvailable => networkManager != null && unityTransport != null;
        public bool IsOnlineActive => (IsHost && (!_protectedRelay || IsJoined)) || (IsClient && IsJoined);
        public bool IsHost { get; private set; }
        public bool IsClient { get; private set; }
        public bool IsJoined { get; private set; }
        public bool IsConnecting { get; private set; }
        public int LocalPeerId { get; private set; } = 1;
        public string LocalPlayerName { get; private set; } = "Player";
        public string LocalTeam { get; private set; } = "CT";
        public string CurrentMapId { get; set; } = "mirage";
        public string RoomCode { get; private set; } = string.Empty;
        public string InviteCode { get; private set; } = string.Empty;
        public string StatusMessage { get; private set; } = "UGS Ready";
        public int LocalOnlineKills { get; private set; }
        public int LocalOnlineDeaths { get; private set; }
        public Dictionary<int, RemotePlayerAvatar> RemotePlayers => _remotePlayers;

        public event Action<string> OnHostReady;
        public event Action OnClientJoined;
        public event Action<string> OnConnectionFailed;
        public event Action<string> OnStatusChanged;
        public event Action<int, string, string> OnPeerJoined;
        public event Action<int> OnPeerLeft;

        public event Action<int, int, int, float, float, int, bool> OnRoundStartReceived;
        public event Action<int, int, int, float, bool, bool, int, bool, Vector3, string, float> OnRoundSyncReceived;
        public event Action<bool, int, int, string> OnRoundEndReceived;

        public event Action<Vector3, string, int> OnBombPlantedReceived;
        public event Action<int, string> OnBombDefuseRequested;
        public event Action<Vector3> OnBombExplodedReceived;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            ResolveDependencies();
            ConfigureRateLimits();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            Disconnect();
        }

        private void ResolveDependencies()
        {
            if (networkManager == null)
                networkManager = GetComponent<NetworkManager>() ?? FindFirstObjectByType<NetworkManager>();
            if (unityTransport == null && networkManager != null)
                unityTransport = networkManager.GetComponent<UnityTransport>();
            if (unityTransport == null)
                unityTransport = GetComponent<UnityTransport>() ?? FindFirstObjectByType<UnityTransport>();
            if (hostAuthorityValidator == null)
                hostAuthorityValidator = GetComponent<HostAuthorityValidator>() ?? FindFirstObjectByType<HostAuthorityValidator>();
        }

        private void ConfigureRateLimits()
        {
            _rateLimiter.SetRule("hit", NetworkRateLimitRule.PerWindow(30, 1.0));
            _rateLimiter.SetRule("shoot", NetworkRateLimitRule.PerWindow(30, 1.0));
            _rateLimiter.SetRule("bomb", NetworkRateLimitRule.PerWindow(4, 5.0));
            _rateLimiter.SetRule("purchase", NetworkRateLimitRule.PerWindow(12, 5.0));
        }

        public async void StartHostAsync(string playerName, string team, string mapId = "mirage")
        {
            await StartHostInternalAsync(playerName, team, mapId);
        }

        public async Task<bool> StartHostInternalAsync(string playerName, string team, string mapId = "mirage", bool openBridge = false)
        {
            ResolveDependencies();
            if (!IsAvailable)
            {
                FailConnection("NetworkManager or UnityTransport missing on UGS_Runtime.");
                return false;
            }

            Disconnect();
            IsConnecting = true;
            int attempt = _relayAttempt;
            _protectedRelay = MirageMatchPoolSelection.Current == MirageMatchPool.Protected;
            if (openBridge && _protectedRelay)
            {
                AbortRelaySetup("O modo EAC não pode usar o canal aberto.");
                return false;
            }
            _openMatchBridge = openBridge;
            if (_protectedRelay && !await BeginProtectedRelayAsync(attempt)) return false;
            if (attempt != _relayAttempt) return false;

            LocalPlayerName = string.IsNullOrWhiteSpace(playerName) ? "Host" : playerName.Trim();
            LocalTeam = string.IsNullOrWhiteSpace(team) ? "CT" : team.Trim();
            CurrentMapId = string.IsNullOrWhiteSpace(mapId) ? "mirage" : mapId.Trim();
            SetStatus("Initializing UGS & allocating Relay...");

            bool authenticated = await EnsureAuthenticatedAsync();
            if (attempt != _relayAttempt) return false;
            if (!authenticated)
            {
                AbortRelaySetup("Não foi possível autenticar no Unity Relay.");
                return false;
            }

            UgsRelayHostResult relayResult = await _relayService.CreateHostAllocationAsync(_protectedRelay ? 2 : DefaultMaxPlayers);
            if (attempt != _relayAttempt) return false;
            if (relayResult == null || !relayResult.Success)
            {
                AbortRelaySetup(relayResult?.Error ?? "Relay host allocation failed.");
                return false;
            }

#if UNITY_SERVICES_RELAY && UNITY_NETWORKING_TRANSPORT
            if ((_protectedRelay || openBridge) && !relayResult.HasServerData)
            {
                AbortRelaySetup("A sala precisa do Unity Relay com DTLS.");
                return false;
            }
            if (relayResult.HasServerData)
            {
                unityTransport.SetRelayServerData(relayResult.ServerData);
            }
            MatchAllocationId = relayResult.Allocation != null ? relayResult.Allocation.AllocationId.ToString() : null;
#endif

#if !UNITY_SERVICES_RELAY || !UNITY_NETWORKING_TRANSPORT
            if (_protectedRelay || openBridge)
            {
                AbortRelaySetup("A build não inclui Relay/Unity Transport.");
                return false;
            }
#endif
            // Let NGO reject mixed protocol builds before any gameplay messages or peer verification.
            networkManager.NetworkConfig.ProtocolVersion = CS2Prototype.Core.RoomRules.Protocol;
            SubscribeNetworkCallbacks();
            if (!networkManager.StartHost())
            {
                UnsubscribeNetworkCallbacks();
                AbortRelaySetup("NetworkManager.StartHost() failed.");
                return false;
            }

            RegisterMessaging();
            IsConnecting = false;
            IsHost = true;
            IsClient = false;
            IsJoined = !_protectedRelay;
            LocalPeerId = 1;
            RoomCode = relayResult.JoinCode;
            InviteCode = relayResult.JoinCode;
            SetStatus(_protectedRelay ? "Sala EAC criada. Aguardando jogador protegido." : $"UGS Relay Host Ready — Code: {InviteCode}");
            OnHostReady?.Invoke(InviteCode);
            return true;
        }

        public async void JoinByCodeAsync(string inviteCode, string playerName, string team)
        {
            await JoinByCodeInternalAsync(inviteCode, playerName, team);
        }

        public async Task<bool> JoinByCodeInternalAsync(string inviteCode, string playerName, string team, string expectedProtectedPeer = null, bool openBridge = false)
        {
            ResolveDependencies();
            if (!IsAvailable)
            {
                FailConnection("NetworkManager or UnityTransport missing on UGS_Runtime.");
                return false;
            }

            if (string.IsNullOrWhiteSpace(inviteCode))
            {
                FailConnection("Join code is required.");
                return false;
            }

            Disconnect();
            IsConnecting = true;
            int attempt = _relayAttempt;
            _protectedRelay = MirageMatchPoolSelection.Current == MirageMatchPool.Protected;
            if (openBridge && _protectedRelay)
            {
                AbortRelaySetup("O modo EAC não pode usar o canal aberto.");
                return false;
            }
            _openMatchBridge = openBridge;
            if (expectedProtectedPeer != null && !_protectedRelay)
            {
                AbortRelaySetup("A reconexão protegida não pode trocar de modo.");
                return false;
            }
            _expectedRelayProductUser = expectedProtectedPeer;
            if (_protectedRelay && !await BeginProtectedRelayAsync(attempt)) return false;
            if (attempt != _relayAttempt) return false;

            LocalPlayerName = string.IsNullOrWhiteSpace(playerName) ? "Player" : playerName.Trim();
            LocalTeam = string.IsNullOrWhiteSpace(team) ? "T" : team.Trim();
            RoomCode = _protectedRelay ? inviteCode.Trim().ToUpperInvariant() : inviteCode.Trim();
            InviteCode = RoomCode;
            SetStatus($"Joining UGS Relay ({InviteCode})...");

            bool authenticated = await EnsureAuthenticatedAsync();
            if (attempt != _relayAttempt) return false;
            if (!authenticated)
            {
                AbortRelaySetup("Não foi possível autenticar no Unity Relay.");
                return false;
            }

            UgsRelayJoinResult joinResult = await _relayService.JoinByCodeAsync(InviteCode);
            if (attempt != _relayAttempt) return false;
            if (joinResult == null || !joinResult.Success)
            {
                AbortRelaySetup(joinResult?.Error ?? "Relay join failed.");
                return false;
            }

#if UNITY_SERVICES_RELAY && UNITY_NETWORKING_TRANSPORT
            if ((_protectedRelay || openBridge) && !joinResult.HasServerData)
            {
                AbortRelaySetup("A sala precisa do Unity Relay com DTLS.");
                return false;
            }
            if (joinResult.HasServerData)
            {
                unityTransport.SetRelayServerData(joinResult.ServerData);
            }
            MatchAllocationId = joinResult.JoinAllocation != null ? joinResult.JoinAllocation.AllocationId.ToString() : null;
#endif

#if !UNITY_SERVICES_RELAY || !UNITY_NETWORKING_TRANSPORT
            if (_protectedRelay || openBridge)
            {
                AbortRelaySetup("A build não inclui Relay/Unity Transport.");
                return false;
            }
#endif
            // Let NGO reject mixed protocol builds before any gameplay messages or peer verification.
            networkManager.NetworkConfig.ProtocolVersion = CS2Prototype.Core.RoomRules.Protocol;
            SubscribeNetworkCallbacks();
            if (!networkManager.StartClient())
            {
                UnsubscribeNetworkCallbacks();
                AbortRelaySetup("NetworkManager.StartClient() failed.");
                return false;
            }

            RegisterMessaging();
            IsClient = true;
            IsHost = false;
            return true;
        }

        public void Disconnect()
        {
            ++_relayAttempt;
            UnregisterMessaging();
            UnsubscribeNetworkCallbacks();
            CloseProtectedRelay();
            _openMatchBridge = false;
            MatchAllocationId = null;

            if (networkManager != null && (networkManager.IsListening || networkManager.IsClient || networkManager.IsServer))
            {
                networkManager.Shutdown();
            }

            IsHost = false;
            IsClient = false;
            IsJoined = false;
            IsConnecting = false;
            RoomCode = string.Empty;
            InviteCode = string.Empty;
            _clientIdToPeerId.Clear();
            _peerIdToClientId.Clear();
            _remotePlayers.Clear();
            _nextPeerId = 2;
            SetStatus("Disconnected");
        }

        public void SendHitToRemote(int targetPeerId, float damage, string weaponName, bool isHeadshot)
        {
            string payload = $"HIT|{LocalPeerId}|{targetPeerId}|{F(damage)}|{Sanitize(weaponName)}|{(isHeadshot ? 1 : 0)}";
            SendToHostOrAll(payload);
        }

        public void SendShootSound(Vector3 origin, SoundType soundType)
        {
            string payload = $"SHOOT|{LocalPeerId}|{F(origin.x)}|{F(origin.y)}|{F(origin.z)}|{(int)soundType}";
            SendToHostOrAll(payload);
        }

        public void BroadcastRoundStart(int roundNum, int ctScore, int tScore, float freezeSecs, float roundSecs, int bombCarrierPeerId, bool isWarmup)
        {
            string payload = $"RSTART|{roundNum}|{ctScore}|{tScore}|{F(freezeSecs)}|{F(roundSecs)}|{bombCarrierPeerId}|{(isWarmup ? 1 : 0)}";
            BroadcastFromHost(payload);
        }

        public void SendRoundSyncToPeer(int targetPeerId, int roundNum, int ctScore, int tScore, float timeRem, bool isFreeze, bool isWarmup, int bombCarrierPeerId, bool bombPlanted, Vector3 bombPos, string bombSite, float bombTimeRem)
        {
            string payload = $"RSYNC|{roundNum}|{ctScore}|{tScore}|{F(timeRem)}|{(isFreeze ? 1 : 0)}|{(isWarmup ? 1 : 0)}|{bombCarrierPeerId}|{(bombPlanted ? 1 : 0)}|{F(bombPos.x)}|{F(bombPos.y)}|{F(bombPos.z)}|{Sanitize(bombSite)}|{F(bombTimeRem)}";
            if (_peerIdToClientId.TryGetValue(targetPeerId, out ulong clientId))
                SendToClient(clientId, payload);
            else
                BroadcastFromHost(payload);
        }

        public void BroadcastRoundEnd(bool ctWon, int ctScore, int tScore, string bannerMsg)
        {
            string payload = $"REND|{(ctWon ? 1 : 0)}|{ctScore}|{tScore}|{Sanitize(bannerMsg)}";
            BroadcastFromHost(payload);
        }

        public void SendBombPlanted(Vector3 pos, string siteName)
        {
            string payload = $"BPLANT|{LocalPeerId}|{F(pos.x)}|{F(pos.y)}|{F(pos.z)}|{Sanitize(siteName)}";
            SendToHostOrAll(payload);
        }

        public void SendBombDefused()
        {
            string payload = $"BDEFUSE|{LocalPeerId}|{Sanitize(LocalPlayerName)}";
            SendToHostOrAll(payload);
        }

        public void BroadcastBombExploded(Vector3 pos)
        {
            string payload = $"BEXPLODE|{F(pos.x)}|{F(pos.y)}|{F(pos.z)}";
            BroadcastFromHost(payload);
        }

        private async Task<bool> EnsureAuthenticatedAsync()
        {
            return await UgsAuthService.EnsureAuthorizedAsync();
        }

        private void SubscribeNetworkCallbacks()
        {
            if (networkManager == null) return;
            networkManager.OnClientConnectedCallback -= HandleClientConnected;
            networkManager.OnClientConnectedCallback += HandleClientConnected;
            networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
            networkManager.OnClientDisconnectCallback += HandleClientDisconnected;
        }

        private void UnsubscribeNetworkCallbacks()
        {
            if (networkManager == null) return;
            networkManager.OnClientConnectedCallback -= HandleClientConnected;
            networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
        }

        private void RegisterMessaging()
        {
            if (_messagingRegistered || networkManager == null || networkManager.CustomMessagingManager == null)
                return;

            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(IsOpenMatchBridge ? OpenMatchChannel : ChannelMessageName, OnNamedMessageReceived);
            _messagingRegistered = true;
        }

        private void UnregisterMessaging()
        {
            if (!_messagingRegistered || networkManager == null || networkManager.CustomMessagingManager == null)
                return;

            networkManager.CustomMessagingManager.UnregisterNamedMessageHandler(IsOpenMatchBridge ? OpenMatchChannel : ChannelMessageName);
            _messagingRegistered = false;
        }

        private void HandleClientConnected(ulong clientId)
        {
            if (IsOpenMatchBridge)
            {
                if (!networkManager.IsServer && clientId == networkManager.LocalClientId)
                {
                    IsConnecting=false;
                    IsJoined=true;
                    OpenMatchConnected?.Invoke();
                }
                return;
            }
            if (_protectedRelay)
            {
                ConnectProtectedRemote(clientId);
                return;
            }
            if (IsHost)
            {
                if (clientId == networkManager.LocalClientId)
                    return;

                int peerId = _nextPeerId++;
                _clientIdToPeerId[clientId] = peerId;
                _peerIdToClientId[peerId] = clientId;
                SendToClient(clientId, $"WELCOME|{peerId}|{Sanitize(CurrentMapId)}");
                OnPeerJoined?.Invoke(peerId, $"Player_{peerId}", "T");
            }
            else if (clientId == networkManager.LocalClientId)
            {
                IsConnecting = false;
                IsJoined = true;
                SetStatus($"Connected to UGS Relay ({InviteCode})");
                SendToClient(NetworkManager.ServerClientId, $"HELLO|{Sanitize(LocalPlayerName)}|{Sanitize(LocalTeam)}");
                OnClientJoined?.Invoke();
            }
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            if (IsOpenMatchBridge)
            {
                if (IsHost || clientId == networkManager.LocalClientId)
                    OpenMatchDisconnected?.Invoke(clientId,IsHost);
                return;
            }
            if (_protectedRelay)
            {
                if (TrySuspendProtectedGuest(clientId)) return;
                if (_eacRemote == clientId || (!IsHost && clientId == networkManager.LocalClientId))
                {
                    // Preserve an existing EAC failure. Only transport loss of an admitted, otherwise
                    // healthy guest can trigger automatic reconnect.
                    _retryableRelayDisconnect = IsHealthyProtectedTransportLoss();
                    _eacFailure ??= "A conexão Relay protegida terminou.";
                }
                return;
            }
            if (IsHost)
            {
                if (_clientIdToPeerId.TryGetValue(clientId, out int peerId))
                {
                    _clientIdToPeerId.Remove(clientId);
                    _peerIdToClientId.Remove(peerId);
                    _remotePlayers.Remove(peerId);
                    OnPeerLeft?.Invoke(peerId);
                }
            }
            else if (clientId == networkManager.LocalClientId)
            {
                bool wasConnecting = IsConnecting;
                IsConnecting = false;
                IsJoined = false;
                if (wasConnecting)
                    FailConnection("Disconnected while joining UGS Relay.");
                else
                    SetStatus("Disconnected from host.");
            }
        }

        private void OnNamedMessageReceived(ulong senderClientId, FastBufferReader reader)
        {
            if (!reader.TryBeginRead(sizeof(int)))
                return;

            reader.ReadValueSafe(out int length);
            if (length <= 0 || length > (IsOpenMatchBridge ? 4096 : (_protectedRelay && !IsJoined ? 4300 : 65536)) || !reader.TryBeginRead(length))
                return;

            byte[] bytes = new byte[length];
            reader.ReadBytesSafe(ref bytes, length);
            string message = Encoding.UTF8.GetString(bytes);
            if (DispatchOpenMatchFrame(senderClientId,message)) return;
            if (_protectedRelay)
            {
                if (HandleProtectedFrame(senderClientId, message)) return;
                if (senderClientId != _eacRemote || !message.StartsWith("MRGAME|", StringComparison.Ordinal)) return;
                string packet = message.Substring(7);
                if (IsJoined && _eacFailure == null) ProtectedGamePacket?.Invoke(packet);
                else if (networkManager.IsServer && _eacVerified && _eacRemoteReady && packet == "SYNC_CAPS|1")
                    _pendingProtectedCapability=true;
                else if (networkManager.IsServer && _eacVerified && _eacRemoteReady && _pendingProtectedHello == null
                         && packet.Length <= 256 && packet.StartsWith("HELLO|", StringComparison.Ordinal))
                    _pendingProtectedHello = packet;
                return;
            }
            DispatchMessage(senderClientId, message);
        }

        private void DispatchMessage(ulong senderClientId, string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            string[] parts = message.Split('|');
            if (parts.Length == 0) return;

            string senderKey = senderClientId.ToString(CultureInfo.InvariantCulture);
            switch (parts[0])
            {
                case "WELCOME" when parts.Length >= 3:
                    LocalPeerId = ParseInt(parts[1], LocalPeerId);
                    CurrentMapId = parts[2];
                    break;

                case "HELLO" when (IsHost || _protectedRelay) && parts.Length >= 3:
                    if (_clientIdToPeerId.TryGetValue(senderClientId, out int helloPeer))
                        OnPeerJoined?.Invoke(helloPeer, parts[1], parts[2]);
                    break;

                case "HIT" when parts.Length >= 6:
                    if (IsHost)
                    {
                        if (!_rateLimiter.TryConsume(senderKey, "hit").Allowed)
                        {
                            Debug.LogWarning($"[UgsNetworkGameService] Rate-limited HIT from client {senderClientId}.");
                            return;
                        }

                        int attacker = ParseInt(parts[1], -1);
                        int target = ParseInt(parts[2], -1);
                        float dmg = ParseFloat(parts[3], 0f);
                        if (hostAuthorityValidator != null)
                        {
                            var req = HitValidationRequest.CreateDefault(attacker, target, dmg, parts[4]);
                            var verdict = hostAuthorityValidator.ValidateHit(req);
                            if (!verdict.IsAccepted)
                            {
                                Debug.LogWarning($"[UgsNetworkGameService] Rejected HIT: {verdict}");
                                return;
                            }
                        }

                        BroadcastFromHost(message);
                    }
                    break;

                case "RSTART" when parts.Length >= 8:
                    OnRoundStartReceived?.Invoke(
                        ParseInt(parts[1]), ParseInt(parts[2]), ParseInt(parts[3]),
                        ParseFloat(parts[4]), ParseFloat(parts[5]), ParseInt(parts[6], -1),
                        parts[7] == "1");
                    break;

                case "RSYNC" when parts.Length >= 14:
                    OnRoundSyncReceived?.Invoke(
                        ParseInt(parts[1]), ParseInt(parts[2]), ParseInt(parts[3]),
                        ParseFloat(parts[4]), parts[5] == "1", parts[6] == "1",
                        ParseInt(parts[7], -1), parts[8] == "1",
                        new Vector3(ParseFloat(parts[9]), ParseFloat(parts[10]), ParseFloat(parts[11])),
                        parts[12], ParseFloat(parts[13]));
                    break;

                case "REND" when parts.Length >= 5:
                    OnRoundEndReceived?.Invoke(parts[1] == "1", ParseInt(parts[2]), ParseInt(parts[3]), parts[4]);
                    break;

                case "BPLANT" when parts.Length >= 6:
                    if (IsHost && !_rateLimiter.TryConsume(senderKey, "bomb").Allowed) return;
                    Vector3 plantPos = new Vector3(ParseFloat(parts[2]), ParseFloat(parts[3]), ParseFloat(parts[4]));
                    OnBombPlantedReceived?.Invoke(plantPos, parts[5], ParseInt(parts[1], -1));
                    if (IsHost) BroadcastFromHost(message);
                    break;

                case "BDEFUSE" when parts.Length >= 3:
                    if (IsHost && !_rateLimiter.TryConsume(senderKey, "bomb").Allowed) return;
                    OnBombDefuseRequested?.Invoke(ParseInt(parts[1], -1), parts[2]);
                    break;

                case "BEXPLODE" when parts.Length >= 4:
                    OnBombExplodedReceived?.Invoke(new Vector3(ParseFloat(parts[1]), ParseFloat(parts[2]), ParseFloat(parts[3])));
                    break;
            }
        }

        private void SendToHostOrAll(string payload)
        {
            if (IsHost)
                BroadcastFromHost(payload);
            else if (IsClient && IsJoined)
                SendToClient(NetworkManager.ServerClientId, payload);
        }

        private void BroadcastFromHost(string payload)
        {
            if (!IsHost || networkManager == null || networkManager.CustomMessagingManager == null)
                return;

            if (_protectedRelay)
            {
                if (IsJoined && _eacRemote.HasValue) SendToClient(_eacRemote.Value, payload);
                return;
            }
            byte[] bytes = Encoding.UTF8.GetBytes(payload);
            using (var writer = new FastBufferWriter(bytes.Length + sizeof(int), Allocator.Temp))
            {
                writer.WriteValueSafe(bytes.Length);
                writer.WriteBytesSafe(bytes, bytes.Length);
                networkManager.CustomMessagingManager.SendNamedMessageToAll(ChannelMessageName, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        private void SendToClient(ulong clientId, string payload)
        {
            if (_protectedRelay && (clientId != _eacRemote || (!IsJoined && !payload.StartsWith(EacPrefix, StringComparison.Ordinal)))) return;
            if (networkManager == null || networkManager.CustomMessagingManager == null)
                return;

            byte[] bytes = Encoding.UTF8.GetBytes(payload);
            using (var writer = new FastBufferWriter(bytes.Length + sizeof(int), Allocator.Temp))
            {
                writer.WriteValueSafe(bytes.Length);
                writer.WriteBytesSafe(bytes, bytes.Length);
                networkManager.CustomMessagingManager.SendNamedMessage(ChannelMessageName, clientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        private void SetStatus(string status)
        {
            StatusMessage = status ?? string.Empty;
            OnStatusChanged?.Invoke(StatusMessage);
        }

        private void FailConnection(string error)
        {
            IsConnecting = false;
            SetStatus(error);
            Debug.LogError($"[UgsNetworkGameService] {error}");
            OnConnectionFailed?.Invoke(error);
        }

        private static string Sanitize(string value) => string.IsNullOrEmpty(value) ? string.Empty : value.Replace("|", "/");
        private static string F(float value) => value.ToString("G9", CultureInfo.InvariantCulture);
        private static int ParseInt(string s, int fallback = 0) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;
        private static float ParseFloat(string s, float fallback = 0f) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;
    }
}
