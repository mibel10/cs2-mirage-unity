using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using UnityEngine;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using CS2Prototype.Network.UGS.Core;
using CS2Prototype.Player;
using CS2Prototype.UI;

namespace CS2Prototype.Multiplayer
{
    /// <summary>Match state for the open and protected Unity Relay pools.</summary>
    public partial class OnlineMultiplayerManager : MonoBehaviour, INetworkGameService
    {
        public static OnlineMultiplayerManager Instance { get; private set; }

        private const int MaxPlayers = 10;
        private const string OpenInvitePrefix = "AB-";

        public bool IsOnlineActive => !IsProtectedReconnectInProgress &&
            ((IsHost && (_matchRelay == null || IsJoined)) || (IsClient && IsJoined));
        public bool IsHost { get; private set; }
        public bool IsClient { get; private set; }
        public bool IsJoined { get; private set; }
        public bool IsConnecting { get; private set; }
        public int LocalPeerId { get; private set; } = 1;
        public string LocalPlayerName { get; private set; } = "Player";
        public string LocalTeam { get; private set; } = "CT";
        public string CurrentMapId { get; set; } = "mirage";
        public string RoomCode { get; private set; } = "";
        public string InviteCode { get; private set; } = "";
        public string StatusMessage { get; private set; } = "Pronto — crie uma sala ou cole o código de um amigo.";

        public int LocalOnlineKills { get; private set; }
        public int LocalOnlineDeaths { get; private set; }
        public int NetworkTickRate { get; set; } = 32; // Configurable up to 64 Hz
        public bool IsDedicatedServer { get; private set; }
        public readonly NetworkTelemetry Telemetry = new NetworkTelemetry();

        private string _lastJoinedInviteCode = "";
        private int _reconnectAttempts;
        private ReconnectSnapshot _lastReconnectSnapshot;
        private Vector3 _lastSentPos;
        private float _lastSentYaw;
        private float _lastSentHp = -1f;
        private int _lastSentAlive = -1;
        private int _lastSentCrouch = -1;
        private int _lastSentKills = -1;
        private int _lastSentDeaths = -1;
        private float _keepAliveStateTimer;

        public readonly Dictionary<int, RemotePlayerAvatar> RemotePlayers = new Dictionary<int, RemotePlayerAvatar>();
        Dictionary<int, RemotePlayerAvatar> INetworkGameService.RemotePlayers => RemotePlayers;

        #region UGS Integration / Fallback Toggle Hooks
        [Header("UGS Integration / Fallback")]
        [SerializeField] private bool preferUgsBackend;
        [SerializeField] private bool ugsFallbackToLegacy = true;

        /// <summary>When true, prefer an injected UGS INetworkGameService over the in-game Unity Relay bridge.</summary>
        public bool PreferUgsBackend { get => preferUgsBackend; set => preferUgsBackend = value; }
        /// <summary>When true, fall back to legacy transport if UGS is preferred but unavailable.</summary>
        public bool UgsFallbackToLegacy { get => ugsFallbackToLegacy; set => ugsFallbackToLegacy = value; }

        /// <summary>Optional UGS backend service. Injected by integration/bootstrap code.</summary>
        public INetworkGameService UgsService { get; set; }
        /// <summary>Optional availability hook for the injected UGS backend.</summary>
        public Func<bool> UgsAvailabilityHook { get; set; }

        public bool IsUgsBackendAvailable => UgsService != null && (UgsAvailabilityHook?.Invoke() ?? true);
        public bool ShouldUseUgsBackend => MirageMatchPoolSelection.Current == MirageMatchPool.Open && preferUgsBackend && IsUgsBackendAvailable;
        public bool CanFallbackToLegacy => MirageMatchPoolSelection.Current == MirageMatchPool.Protected || !preferUgsBackend || ugsFallbackToLegacy;
        public INetworkGameService ActiveNetworkService => ShouldUseUgsBackend ? UgsService : this;

        public bool TrySelectUgsBackend(out INetworkGameService service)
        {
            if (ShouldUseUgsBackend)
            {
                service = UgsService;
                return true;
            }

            service = null;
            if (preferUgsBackend && !ugsFallbackToLegacy)
                Debug.LogWarning("[OnlineMultiplayerManager] UGS backend preferred but unavailable and legacy fallback is disabled.");
            return false;
        }
        #endregion

        // Events for UI & GameManager (always fired on Unity main thread)
        public event Action<string> OnHostReady;
        public event Action OnClientJoined;
        public event Action<string> OnConnectionFailed;
        public event Action<string> OnStatusChanged;
        public event Action<int, string, string> OnPeerJoined;
        public event Action<int> OnPeerLeft;

        // Defuse round sync events (always fired on Unity main thread)
        public event Action<int, int, int, float, float, int, bool> OnRoundStartReceived;
        public event Action<int, int, int, float, bool, bool, int, bool, Vector3, string, float> OnRoundSyncReceived;
        public event Action<bool, int, int, string> OnRoundEndReceived;
        public event Action<Vector3, string, int> OnBombPlantedReceived;
        public event Action<int, string> OnBombDefuseRequested;
        public event Action<Vector3> OnBombExplodedReceived;

        // Network resources
        private IPEndPoint _hostEndPoint;

        private readonly object _netLock = new object();
        private volatile bool _running;
        private volatile int _sessionGeneration;

        // Host peer tracking (protected by _netLock)
        private readonly Dictionary<int, PeerInfo> _hostPeers = new Dictionary<int, PeerInfo>();
        private readonly List<IPEndPoint> _broadcastTargets = new List<IPEndPoint>(10);
        private IPEndPoint[] _broadcastScratch = new IPEndPoint[10];
        private double _lastProtectedRelayPacketWarnAt;
        private double _lastOpenRelayPacketWarnAt;
        private readonly Dictionary<string, int> _endpointToPeerId = new Dictionary<string, int>();
        private int _nextPeerId = 2;

        // Reliable UDP tracking (protected by _netLock)

        // Main-thread dispatch queues
        private readonly ConcurrentQueue<IncomingPacket> _incomingPackets = new ConcurrentQueue<IncomingPacket>();
        private readonly ConcurrentQueue<Action> _mainThreadActions = new ConcurrentQueue<Action>();

        private float _stateSendTimer;
        private float _pingTimer;
        private long _lastHostPongTicks; // direct dedicated TLS path
        private double _lastDispatchErrorAt;

        private PlayerMovement _playerMovement;
        private HealthSystem _playerHealth;
        private HUDController _hud;
        private ProceduralAudio _audio;

        private class PeerInfo
        {
            public int peerId;
            public string name;
            public string team;
            public IPEndPoint endPoint;
            public long lastHeardMs;
            public Vector3 lastValidPos;
            public long lastStateMs;
            public bool openResumeUsed;
        }

        private struct IncomingPacket
        {
            public IPEndPoint sender;
            public string payload;
            public int generation;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            RefreshSceneRefs();
            CheckDedicatedServerArgs();
        }

        private void CheckDedicatedServerArgs()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-dedicated", StringComparison.OrdinalIgnoreCase))
                {
                    IsDedicatedServer = true;
                    string map = "mirage";
                    for (int j = 0; j < args.Length - 1; j++)
                    {
                        if (string.Equals(args[j], "-map", StringComparison.OrdinalIgnoreCase)) map = args[j + 1];
                    }
                    OnHostReady += code =>
                    {
                        Debug.Log(string.IsNullOrEmpty(code) ? $"[DEDICATED SERVER] Protected match ready on map '{map}'." :
                            $"[DEDICATED SERVER] Room ready on map '{map}'. Invite Code: {code}");
                        Core.GameManager gm = FindFirstObjectByType<Core.GameManager>();
                        if (gm != null)
                        {
                            gm.SelectMapById(map);
                            _mainThreadActions.Enqueue(NotifyRoomGameplayReady); // After all scene Start methods.
                        }
                    };
                    StartHostAsync("DedicatedHost", "CT", map);
                    break;
                }
            }
        }

        private void RefreshSceneRefs()
        {
            if (_playerMovement == null) _playerMovement = FindFirstObjectByType<PlayerMovement>();
            if (_playerMovement != null && _playerHealth == null) _playerHealth = _playerMovement.GetComponent<HealthSystem>();
            if (_hud == null) _hud = FindFirstObjectByType<HUDController>();
            if (_audio == null) _audio = FindFirstObjectByType<ProceduralAudio>();
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            Disconnect();
        }

        private void OnApplicationQuit()
        {
            Disconnect();
        }

        private void SetStatus(string msg)
        {
            StatusMessage = msg;
            _mainThreadActions.Enqueue(() => OnStatusChanged?.Invoke(msg));
        }

        public static bool TryParseInviteCode(string raw, out string openId, out string roomCode)
        {
            openId = "";
            roomCode = "";
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string trimmed = raw.Trim();
            if (!trimmed.StartsWith(OpenInvitePrefix, StringComparison.OrdinalIgnoreCase)) return false;
            string code = trimmed.Substring(OpenInvitePrefix.Length).ToUpperInvariant();
            if (!IsRelayJoinCode(code)) return false;
            roomCode = code;
            return true;
        }

        private static bool IsRelayJoinCode(string code)
        {
            if (code == null || code.Length != 6) return false;
            return Array.TrueForAll(code.ToCharArray(), c =>
                (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'));
        }

        public void StartHostAsync(string playerName, string team, string mapId = "mirage")
        {
            if (MirageMatchPoolSelection.Current != MirageMatchPool.Protected)
            {
                StartOpenRelayMatch(true,"",playerName,team,mapId);
                return;
            }
            if (!IsDedicatedServer)
            {
                StartProtectedRelayMatch(true,"",playerName,team,mapId);
                return;
            }
            Disconnect();
            RefreshSceneRefs();
            _sessionPool = MirageMatchPool.Protected;
            if (!StartProtectedSession(server: true)) return;
            LocalPlayerName = string.IsNullOrWhiteSpace(playerName) ? "Host" : Sanitize(playerName.Trim());
            LocalTeam = team == "T" ? "T" : "CT";
            CurrentMapId = string.IsNullOrWhiteSpace(mapId) ? "mirage" : Sanitize(mapId.Trim().ToLowerInvariant());
            LocalPeerId = 0;
            LocalTeam = "SERVER";
            ConfigureHostRoom();
            LocalOnlineKills = LocalOnlineDeaths = 0;
            IsConnecting = true;
            Telemetry.Reset();
            _running = true;
            StartTlsHost(_sessionGeneration);
        }

        public void JoinByCodeWithCountdown(string inviteCode, string playerName, string team)
        {
            if (IsConnecting || IsOnlineActive) return;
            bool protectedMode = MirageMatchPoolSelection.Current == MirageMatchPool.Protected;
            string code = inviteCode?.Trim() ?? "";
            bool openInvite = TryParseInviteCode(code, out _, out _);
            if (protectedMode ? openInvite || !IsRelayJoinCode(code.ToUpperInvariant()) : !openInvite)
            {
                JoinByCodeAsync(code, playerName, team);
                return;
            }

            IsConnecting = true;
            StartCoroutine(ConfirmInviteCountdown(code, playerName, team, _sessionGeneration));
        }

        private IEnumerator ConfirmInviteCountdown(string code, string playerName, string team, int generation)
        {
            double readyAt = Time.realtimeSinceStartupAsDouble + 3d;
            int shown = 0;
            while (generation == _sessionGeneration && IsConnecting)
            {
                int remaining = (int)Math.Ceiling(readyAt - Time.realtimeSinceStartupAsDouble);
                if (remaining <= 0)
                {
                    IsConnecting = false;
                    JoinByCodeAsync(code, playerName, team);
                    yield break;
                }
                if (remaining != shown)
                {
                    shown = remaining;
                    SetStatus($"Entrada confirmada • conectando em {remaining}…");
                }
                yield return null;
            }
        }

        public void JoinByCodeAsync(string inviteCode, string playerName, string team)
        {
            bool isProtected = MirageMatchPoolSelection.Current == MirageMatchPool.Protected;
            if (isProtected)
            {
                if (TryParseInviteCode(inviteCode, out _, out _))
                {
                    ConnectionError("Este convite é do modo aberto. Abra o modo aberto pelo launcher.");
                    return;
                }
                string code = inviteCode?.Trim().ToUpperInvariant();
                if (!IsRelayJoinCode(code))
                {
                    ConnectionError("Convite protegido inválido. Use os seis caracteres do código EAC.");
                    return;
                }
                StartProtectedRelayMatch(false, code, playerName, team, "");
                return;
            }
            if (!TryParseInviteCode(inviteCode, out _, out string relayCode))
            {
                ConnectionError("Convite aberto inválido. Peça o novo código AB-XXXXXX ao anfitrião.");
                return;
            }
            _reconnectAttempts = 0;
            StartOpenRelayMatch(false,relayCode,playerName,team,"mirage");
        }

        public void Disconnect()
        {
            _sessionGeneration++;
            _running = false;
            ResetRoomRuntime();
            ResetProtectedResume();
            CloseRelayMatch();
            CloseOpenRelayBridge();
            CloseCustomRoom();
            ResetHostGameplaySync();
            GrenadeBehavior.ClearRound();
            FireArea.ClearRound();
            GrenadeSmoke.ClearRound();
            CloseProtectedTransport();
            ReleaseProtectedSession();
            IsHost = false;
            IsClient = false;
            IsJoined = false;
            IsConnecting = false;
            RoomCode = "";
            InviteCode = "";
            _lastJoinedInviteCode = "";
            _reconnectAttempts = 0;
            _lastReconnectSnapshot = null;
            _lastSentPos = Vector3.zero;
            _lastSentYaw = 0f;
            _lastSentHp = -1f;
            _lastSentAlive = -1;
            _lastSentCrouch = -1;
            _lastSentKills = -1;
            _lastSentDeaths = -1;
            _keepAliveStateTimer = 0f;
            Telemetry.Reset();

            lock (_netLock)
            {
                _hostEndPoint = null;
                _hostPeers.Clear();
                _endpointToPeerId.Clear();
                _nextPeerId = 2;
            }

            foreach (var kv in RemotePlayers)
            {
                if (kv.Value != null) Destroy(kv.Value.gameObject);
            }
            RemotePlayers.Clear();

            while (_incomingPackets.TryDequeue(out _)) { }
            while (_mainThreadActions.TryDequeue(out _)) { }
        }

        private void FailConnection(int gen, string message)
        {
            _mainThreadActions.Enqueue(() =>
            {
                if (gen != _sessionGeneration) return;
                Disconnect();
                StatusMessage = message;
                OnStatusChanged?.Invoke(message);
                OnConnectionFailed?.Invoke(message);
            });
        }

        private void TouchPeerHeartbeat(IPEndPoint ep)
        {
            if (IsClient) return;
            lock (_netLock)
            {
                if (_endpointToPeerId.TryGetValue(ep.ToString(), out int pid) && _hostPeers.TryGetValue(pid, out PeerInfo info))
                {
                    info.lastHeardMs = NowMs();
                }
            }
        }

        private void SendRawUdp(IPEndPoint target, string text) => SendMatchPayload(target,text,false);
        private void SendReliableToEndpoint(IPEndPoint target, string text) => SendMatchPayload(target,text,true);

        private void SendMatchPayload(IPEndPoint target,string text,bool reliable)
        {
            if (target == null) return;
            if (_matchRelay != null)
            {
                if (_sessionPool == MirageMatchPool.Protected)
                {
                    if (target.Equals(RelayRemoteEndpoint)) _matchRelay.SendProtectedGamePacket(text);
                }
                else if (_openEndpoints.TryGetValue(target,out ulong clientId))
                    _matchRelay.SendOpenMatchFrame(clientId,text,reliable);
                return;
            }
            // The explicitly configured dedicated EAC path uses its existing direct TLS transport.
            if (_sessionPool == MirageMatchPool.Protected) SendProtectedTransport(target,text);
        }

        private void BroadcastReliableFromHost(string payload, int excludePeerId = -1)
        {
            int count = 0;
            lock (_netLock)
            {
                _broadcastTargets.Clear();
                foreach (var kv in _hostPeers)
                {
                    if (kv.Key == excludePeerId) continue;
                    _broadcastTargets.Add(kv.Value.endPoint);
                }
                count = _broadcastTargets.Count;
                if (_broadcastScratch.Length < count) _broadcastScratch = new IPEndPoint[count];
                _broadcastTargets.CopyTo(_broadcastScratch, 0);
            }
            for (int i = 0; i < count; i++)
            {
                SendReliableToEndpoint(_broadcastScratch[i], payload);
            }
        }

        private void BroadcastUnreliableFromHost(string payload, int excludePeerId = -1)
        {
            int count = 0;
            lock (_netLock)
            {
                _broadcastTargets.Clear();
                foreach (var kv in _hostPeers)
                {
                    if (kv.Key == excludePeerId) continue;
                    _broadcastTargets.Add(kv.Value.endPoint);
                }
                count = _broadcastTargets.Count;
                if (_broadcastScratch.Length < count) _broadcastScratch = new IPEndPoint[count];
                _broadcastTargets.CopyTo(_broadcastScratch, 0);
            }
            for (int i = 0; i < count; i++)
            {
                SendRawUdp(_broadcastScratch[i], payload);
            }
        }

        private void SendToHostOrBroadcast(string payload, bool reliable)
        {
            if (IsHost)
            {
                if (reliable) BroadcastReliableFromHost(payload, -1);
                else BroadcastUnreliableFromHost(payload, -1);
            }
            else if (IsClient && _hostEndPoint != null)
            {
                if (reliable) SendReliableToEndpoint(_hostEndPoint, payload);
                else SendRawUdp(_hostEndPoint, payload);
            }
        }

        private void Update()
        {
            while (_mainThreadActions.TryDequeue(out Action act))
            {
                try { act?.Invoke(); }
                catch (Exception ex) { LogDispatchError(ex); }
            }

            TickOpenRelayBridge();
            TickCustomRoom();
            if (!_running) return;
            TickProtectedResume();
            if (!_running) return;
            if (_matchRelay == null) TickProtection();
            if (!_running) return;

            const int packetBudget = 256;
            long dispatchStarted = Telemetry.BeginDispatch();
            int drained = 0, handled = 0;
            int dispatchGeneration = _sessionGeneration;
            while (drained < packetBudget && _incomingPackets.TryDequeue(out IncomingPacket pkt))
            {
                drained++;
                if (pkt.generation != _sessionGeneration) continue;
                handled++;
                try { ProcessPacket(pkt.sender, pkt.payload); }
                catch (Exception ex) { LogDispatchError(ex); }
                if (!_running) return;
                if (dispatchGeneration != _sessionGeneration) break;
            }
            if (dispatchGeneration == _sessionGeneration)
                Telemetry.RecordDispatch(dispatchStarted, handled, drained == packetBudget && !_incomingPackets.IsEmpty);

            // Heartbeat timestamped PING every 1.5s for live RTT/Jitter/Loss telemetry
            _pingTimer -= Time.unscaledDeltaTime;
            if (_pingTimer <= 0f)
            {
                _pingTimer = 1.5f;
                long probe = NowMs();
                string pingMsg = "PING|" + probe.ToString(CultureInfo.InvariantCulture);
                if (IsHost) BroadcastUnreliableFromHost(pingMsg, -1);
                else if (IsClient && _hostEndPoint != null)
                {
                    Telemetry.RecordPingSent(probe);
                    SendRawUdp(_hostEndPoint, pingMsg);
                }
            }

            if (HasRoomRuntime) TickRoomRuntime();
            if (!IsOnlineActive) return;
            if (HasRoomRuntime) return; // v4 poses never contain client-owned HP, kills or balances.

            // Broadcast local player transform/health at configurable tickrate (25..64 Hz) with delta compression
            _stateSendTimer -= Time.deltaTime;
            _keepAliveStateTimer -= Time.deltaTime;
            if (_stateSendTimer <= 0f && _playerMovement != null)
            {
                _stateSendTimer = 1f / Mathf.Clamp(NetworkTickRate, 15, 64);
                Vector3 pos = _playerMovement.transform.position;
                float yaw = _playerMovement.transform.eulerAngles.y;
                int crouch = _playerMovement.IsCrouching ? 1 : 0;
                float hp = _playerHealth != null ? _playerHealth.CurrentHealth : 100f;
                int alive = (_playerHealth == null || !_playerHealth.IsDead) ? 1 : 0;

                bool changed = (pos - _lastSentPos).sqrMagnitude > 0.0004f
                    || Mathf.Abs(Mathf.DeltaAngle(yaw, _lastSentYaw)) > 0.35f
                    || Mathf.Abs(hp - _lastSentHp) > 0.5f
                    || alive != _lastSentAlive
                    || crouch != _lastSentCrouch
                    || LocalOnlineKills != _lastSentKills
                    || LocalOnlineDeaths != _lastSentDeaths
                    || _keepAliveStateTimer <= 0f;

                if (changed)
                {
                    _lastSentPos = pos;
                    _lastSentYaw = yaw;
                    _lastSentHp = hp;
                    _lastSentAlive = alive;
                    _lastSentCrouch = crouch;
                    _lastSentKills = LocalOnlineKills;
                    _lastSentDeaths = LocalOnlineDeaths;
                    _keepAliveStateTimer = 1.0f;

                    string msg = string.Format(CultureInfo.InvariantCulture,
                        "STATE|{0}|{1:0.00}|{2:0.00}|{3:0.00}|{4:0.0}|{5}|{6:0}|{7}|{8}|{9}",
                        LocalPeerId, pos.x, pos.y, pos.z, yaw, crouch, hp, alive, LocalOnlineKills, LocalOnlineDeaths);
                    SendToHostOrBroadcast(msg, false);
                }
            }
        }

        // ---- Gameplay APIs ----

        public void SendHitToRemote(int targetPeerId, float damage, string weaponName, bool isHeadshot)
        {
            // Firearm outcomes are computed by the host from SHOT_REQ, never from this report.
            // Existing knife code calls this API without SendShootSound: translate to melee intent.
            if (HasRoomRuntime)
            {
                SubmitRoomMeleeIntent(damage >= 90f);
                return;
            }
            if (!IsOnlineActive) return;
            string msg = string.Format(CultureInfo.InvariantCulture,
                "HIT|{0}|{1}|{2:0.0}|{3}|{4}|{5}",
                LocalPeerId, targetPeerId, damage, Sanitize(weaponName), isHeadshot ? 1 : 0, Sanitize(LocalPlayerName));
            SendToHostOrBroadcast(msg, true);
        }

        public void SendShootSound(Vector3 origin, SoundType soundType)
        {
            if (HasRoomRuntime) { SubmitRoomShotIntent(false, false); return; }
            if (!IsOnlineActive) return;
            string msg = string.Format(CultureInfo.InvariantCulture,
                "SHOOT|{0}|{1:0.0}|{2:0.0}|{3:0.0}|{4}",
                LocalPeerId, origin.x, origin.y, origin.z, (int)soundType);
            SendToHostOrBroadcast(msg, false);
        }

        public byte[] GetReconnectSnapshotBytes()
        {
            if (_lastReconnectSnapshot == null) return null;
            try { return _lastReconnectSnapshot.ToBytes(); } catch { return null; }
        }

        public void StoreReconnectSnapshot(ReconnectSnapshot snapshot)
        {
            _lastReconnectSnapshot = snapshot;
        }

        private void StoreReconnectSnapshot(int roundNum, int ctScore, int tScore, float timeRem, bool isFreeze, bool isWarmup, int bombCarrierPeerId, bool bombPlanted, Vector3 bombPos, string bombSite, float bombTimeRem)
        {
            _lastReconnectSnapshot = BuildReconnectSnapshot(roundNum, ctScore, tScore, timeRem, isFreeze, isWarmup, bombCarrierPeerId, bombPlanted, bombPos, bombSite, bombTimeRem);
        }

        private static ReconnectSnapshot BuildReconnectSnapshot(int roundNum, int ctScore, int tScore, float timeRem, bool isFreeze, bool isWarmup, int bombCarrierPeerId, bool bombPlanted, Vector3 bombPos, string bombSite, float bombTimeRem)
        {
            return new ReconnectSnapshot
            {
                roundNumber = roundNum,
                ctScore = ctScore,
                tScore = tScore,
                timeRemaining = timeRem,
                isFreeze = isFreeze,
                isWarmup = isWarmup,
                bombCarrierPeerId = bombCarrierPeerId,
                bombPlanted = bombPlanted,
                bombPosition = bombPos,
                bombSite = string.IsNullOrEmpty(bombSite) ? "A" : bombSite,
                bombTimeRemaining = bombTimeRem
            };
        }

        private static string EncodeReconnectSnapshotBase64(ReconnectSnapshot snapshot)
        {
            if (snapshot == null) return null;
            try
            {
                byte[] bytes = snapshot.ToBytes();
                return bytes != null && bytes.Length > 0 ? Convert.ToBase64String(bytes) : null;
            }
            catch
            {
                return null;
            }
        }

        private static ReconnectSnapshot DecodeReconnectSnapshotBase64(string b64)
        {
            if (string.IsNullOrEmpty(b64)) return null;
            try
            {
                byte[] bytes = Convert.FromBase64String(b64);
                return ReconnectSnapshot.FromBytes(bytes);
            }
            catch
            {
                return null;
            }
        }

        private void ApplyReconnectSnapshotBasicState(ReconnectSnapshot snapshot)
        {
            if (snapshot == null) return;
            _lastReconnectSnapshot = snapshot;
            // Basic state is applied by the ROUND_SYNC event flow (GameManager handles round/time/scores).
            // This hook stores the snapshot for reconnect integration and future consumers.
        }

        public void BroadcastRoundStart(int roundNum, int ctScore, int tScore, float freezeSecs, float roundSecs, int bombCarrierPeerId, bool isWarmup)
        {
            if (HasRoomRuntime) return;
            if (!IsHost) return;
            StoreReconnectSnapshot(roundNum, ctScore, tScore, roundSecs, isFreeze: false, isWarmup, bombCarrierPeerId, false, Vector3.zero, "", 0f);
            string msg = string.Format(CultureInfo.InvariantCulture,
                "ROUND_START|{0}|{1}|{2}|{3:0.0}|{4:0.0}|{5}|{6}",
                roundNum, ctScore, tScore, freezeSecs, roundSecs, bombCarrierPeerId, isWarmup ? 1 : 0);
            BroadcastReliableFromHost(msg, -1);
        }

        public void SendRoundSyncToPeer(int targetPeerId, int roundNum, int ctScore, int tScore, float timeRem, bool isFreeze, bool isWarmup, int bombCarrierPeerId, bool bombPlanted, Vector3 bombPos, string bombSite, float bombTimeRem)
        {
            if (HasRoomRuntime) return;
            if (!IsHost) return;
            IPEndPoint ep = null;
            lock (_netLock)
            {
                if (_hostPeers.TryGetValue(targetPeerId, out PeerInfo info)) ep = info.endPoint;
            }
            if (ep == null) return;

            StoreReconnectSnapshot(roundNum, ctScore, tScore, timeRem, isFreeze, isWarmup, bombCarrierPeerId, bombPlanted, bombPos, bombSite, bombTimeRem);
            string msg = string.Format(CultureInfo.InvariantCulture,
                "ROUND_SYNC|{0}|{1}|{2}|{3:0.00}|{4}|{5}|{6}|{7}|{8:0.00}|{9:0.00}|{10:0.00}|{11}|{12:0.00}",
                roundNum, ctScore, tScore, timeRem, isFreeze ? 1 : 0, isWarmup ? 1 : 0, bombCarrierPeerId,
                bombPlanted ? 1 : 0, bombPos.x, bombPos.y, bombPos.z, string.IsNullOrEmpty(bombSite) ? "A" : bombSite, bombTimeRem);
            string snapB64 = EncodeReconnectSnapshotBase64(_lastReconnectSnapshot);
            if (!string.IsNullOrEmpty(snapB64)) msg += "|" + snapB64;
            SendReliableToEndpoint(ep, msg);
        }

        public void BroadcastRoundEnd(bool ctWon, int ctScore, int tScore, string bannerMsg)
        {
            if (HasRoomRuntime) return;
            if (!IsHost) return;
            string msg = $"ROUND_END|{(ctWon ? 1 : 0)}|{ctScore}|{tScore}|{Sanitize(bannerMsg)}";
            BroadcastReliableFromHost(msg, -1);
        }

        public void SendBombDefused()
        {
            if (!IsOnlineActive) return;
            if (IsHost)
            {
                OnBombDefuseRequested?.Invoke(LocalPeerId, LocalPlayerName);
            }
            else if (_hostEndPoint != null)
            {
                SendReliableToEndpoint(_hostEndPoint, $"BOMB_DEFUSE_REQ|{LocalPeerId}|{Sanitize(LocalPlayerName)}");
            }
        }

        public void BroadcastBombExploded(Vector3 pos)
        {
            if (!IsHost) return;
            string msg = string.Format(CultureInfo.InvariantCulture,
                "BOMB_EXPLODED|{0:0.00}|{1:0.00}|{2:0.00}",
                pos.x, pos.y, pos.z);
            BroadcastReliableFromHost(msg, -1);
        }

        private void LogDispatchError(Exception ex)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (now - _lastDispatchErrorAt < 1d) return;
            _lastDispatchErrorAt = now;
            Debug.LogWarning("[OnlineMultiplayerManager] Pacote/ação descartado após erro: " + ex.Message);
        }

        // ---- Packet Processing (Main Thread) ----

        private bool AdmitPeer(IPEndPoint sender, string pName, string pTeam, string welcomeSuffix = "",
            bool openTicket = false, PeerInfo reservedOpenPeer = null)
        {
            int assignedId;
            bool alreadyAdmitted = false;
            List<PeerInfo> existingPeers = new List<PeerInfo>();
            lock (_netLock)
            {
                string epKey = sender.ToString();
                if (_endpointToPeerId.TryGetValue(epKey, out int existingId))
                {
                    assignedId = existingId;
                    alreadyAdmitted = true;
                }
                else
                {
                    if (_roomRules == null || _hostPeers.Count + _openReservations.Count + (IsDedicatedServer ? 0 : 1) >= _roomRules.Capacity)
                    {
                        SendReliableToEndpoint(sender, "REJECT|A sala está cheia (máx. 10 jogadores).");
                        return false;
                    }

                    assignedId = reservedOpenPeer != null ? reservedOpenPeer.peerId : _nextPeerId++;
                    _roomActors.TryGetValue(assignedId, out var reservedActor);
                    var actor = AddRoomActor(assignedId, pName, pTeam, reservedActor);
                    if (actor == null) { SendReliableToEndpoint(sender, "REJECT|Não há vaga nas equipes."); return false; }
                    pTeam = actor.State.team;
                    PeerInfo info = reservedOpenPeer ?? new PeerInfo
                    {
                        peerId = assignedId,
                        name = pName,
                        team = pTeam,
                        endPoint = sender,
                        lastHeardMs = NowMs()
                    };
                    info.endPoint = sender;
                    info.lastHeardMs = NowMs();
                    foreach (var kv in _hostPeers) existingPeers.Add(kv.Value);
                    _hostPeers[assignedId] = info;
                    _endpointToPeerId[epKey] = assignedId;
                }

            }

            if (alreadyAdmitted)
            {
                // HELLO repetido de endpoint já admitido: identidade é a do ator existente,
                // nunca a do pacote; sem broadcast JOIN, PublishActor ou snapshot.
                if (!_roomActors.TryGetValue(assignedId, out var existingActor)) return false;
                SendReliableToEndpoint(sender, $"WELCOME|{assignedId}|{Sanitize(LocalPlayerName)}|{LocalTeam}|{Sanitize(CurrentMapId)}");
                SendReliableToEndpoint(sender, RulesPacket);
                SendReliableToEndpoint(sender, $"ROOM_SEAT|{existingActor.State.team}|{existingActor.State.slot}");
                return true;
            }
            if (!_roomActors.TryGetValue(assignedId, out var admittedActor)) return false;

            // Welcome new peer and send existing roster + active mapId
            if (openTicket) welcomeSuffix = IssueOpenTicket(assignedId, reservedOpenPeer != null);
            SendReliableToEndpoint(sender, $"WELCOME|{assignedId}|{Sanitize(LocalPlayerName)}|{LocalTeam}|{Sanitize(CurrentMapId)}{welcomeSuffix}");
            SendReliableToEndpoint(sender, RulesPacket);
            SendReliableToEndpoint(sender, $"ROOM_SEAT|{pTeam}|{admittedActor.State.slot}");
            for (int i = 0; i < existingPeers.Count; i++)
            {
                PeerInfo ex = existingPeers[i];
                SendReliableToEndpoint(sender, $"JOIN|{ex.peerId}|{Sanitize(ex.name)}|{ex.team}");
            }

            string joinMsg = $"JOIN|{assignedId}|{pName}|{pTeam}";
            BroadcastReliableFromHost(joinMsg, assignedId);
            if (reservedOpenPeer != null && RemotePlayers.TryGetValue(assignedId, out var reservedAvatar) && reservedAvatar != null)
            {
                reservedAvatar.gameObject.SetActive(true);
                if (!HasRoomRuntime) OnPeerJoined?.Invoke(assignedId, pName, pTeam);
            }
            else HandleJoinLocal(assignedId, pName, pTeam);
            _offerTimes.Remove(sender.ToString());
            PublishActor(admittedActor);
            SendRoomSnapshot(sender);
            return true;
        }

        private void ProcessPacket(IPEndPoint sender, string packet)
        {
            if (sender == null || string.IsNullOrEmpty(packet) || packet.Length > 16384) return;
            string[] p = packet.Split('|');
            if (p.Length < 2) return;
            string cmd = p[0];
            if (_matchRelay == null)
            {
                if (ProcessProtectedHeartbeat(sender, p, cmd)) return;
                if (HandleProtectionPacket(sender, p, cmd)) return;
            }
            else if (_sessionPool == MirageMatchPool.Protected ? !AllowRelayMatchPacket(sender,p,cmd) : !AllowOpenRelayPacket(sender,p,cmd)) return;
            if (ReadRoomRuntimePacket(sender, p, cmd)) return;
            if (ReadRoomAuthorityPacket(sender, p, cmd)) return;
            if (ReadContextPingPacket(sender, p, cmd)) return;
            if (ReadHostGameplayPacket(sender, p, cmd)) return;
            if (ReadOnlineC4Packet(sender, p, cmd)) return;

            switch (cmd)
            {
                case "HELLO":
                    if (IsHost && p.Length >= 4)
                    {
                        if (!_roomRate.TryConsume(sender.ToString(), "hello").Allowed) return;
                        string reqCode = p[1].Trim().ToUpperInvariant();
                        string pName = Sanitize(p[2]);
                        string pTeam = p[3] == "T" ? "T" : "CT";

                        if (reqCode != RoomCode)
                        {
                            SendReliableToEndpoint(sender, "REJECT|Código da sala incorreto.");
                            return;
                        }

                        if (_matchRelay != null && _sessionPool == MirageMatchPool.Protected)
                        {
                            if (!_relayGameplayPeerCapable && MirageArenaCatalog.IsLocalArena(CurrentMapId))
                            {
                                SendReliableToEndpoint(sender,"REJECT|Atualize o Mirage para jogar neste mapa.");
                                return;
                            }
                            if (_relayGameplayPeerCapable)
                                SendReliableToEndpoint(sender,"SYNC_CAPS|1");
                        }
                        bool tickets = _matchRelay?.IsOpenMatchBridge == true && p.Length == 8 && p[4] == OpenTicketCapability;
                        string hash = tickets ? p[7] : p.Length == 6 ? p[5] : "";
                        string version = tickets ? p[6] : p.Length == 6 ? p[4] : "";
                        if (version != RoomRules.Protocol.ToString(CultureInfo.InvariantCulture))
                        { SendReliableToEndpoint(sender, "REJECT|Atualize o jogo. Protocolo de sala incompatível."); return; }
                        if (!OfferOrValidateJoin(sender, pName, pTeam, tickets ? p[5] : "", hash)) return;
                        if (tickets && p[5].Length > 0) TryResumeOpenGuest(sender, p[5]);
                        else AdmitPeer(sender, pName, pTeam, openTicket: tickets);
                    }
                    break;

                case "REJECT":
                    if (IsClient)
                    {
                        string reason = p.Length >= 2 ? p[1] : "Entrada recusada pelo anfitrião.";
                        Disconnect();
                        StatusMessage = reason;
                        OnStatusChanged?.Invoke(reason);
                        OnConnectionFailed?.Invoke(reason);
                    }
                    break;

                case "WELCOME":
                    if (IsClient && p.Length >= 4 && int.TryParse(p[1], out int myId))
                    {
                        LocalPeerId = myId;
                        if (p.Length >= 5 && !string.IsNullOrWhiteSpace(p[4]))
                        {
                            CurrentMapId = p[4].Trim().ToLowerInvariant();
                        }
                        IsJoined = true;
                        IsConnecting = false;
                        _reconnectAttempts = 0;
                        CompleteOpenRelayJoin();
                        if (p[3] != "SERVER") HandleJoinLocal(1, p[2], p[3]);
                        bool resumed = ReadOpenWelcome(p) || CompleteProtectedResume(p);
                        if (!resumed || HasRoomRuntime)
                        {
                            SetStatus("Conectado à sala!");
                            OnClientJoined?.Invoke();
                        }
                    }
                    break;

                case "JOIN":
                    // Só o host anuncia entradas/saídas; JOIN/LEAVE originado por cliente é ignorado.
                    if (IsHost || _hostEndPoint == null || !sender.Equals(_hostEndPoint)) break;
                    if (p.Length >= 4 && int.TryParse(p[1], out int jId) && jId >= 1 && jId != LocalPeerId &&
                        p[2].Length <= 48 && (p[3] == "CT" || p[3] == "T"))
                    {
                        HandleJoinLocal(jId, Sanitize(p[2]), p[3]);
                    }
                    break;

                case "LEAVE":
                    if (IsHost || _hostEndPoint == null || !sender.Equals(_hostEndPoint)) break;
                    if (p.Length >= 2 && int.TryParse(p[1], out int lId) && lId != LocalPeerId)
                    {
                        HandleLeaveLocal(lId);
                    }
                    break;

                case "STATE":
                    if (p.Length >= 11 && int.TryParse(p[1], out int sId) && sId != LocalPeerId)
                    {
                        float x = ParseF(p[2]);
                        float y = ParseF(p[3]);
                        float z = ParseF(p[4]);
                        Vector3 incomingPos = new Vector3(x, y, z);

                        // Server-authoritative anti-cheat bounds & speed validation + reconciliation
                        if (IsHost)
                        {
                            bool valid = !float.IsNaN(x) && !float.IsNaN(y) && !float.IsNaN(z)
                                && Mathf.Abs(x) <= 48f && Mathf.Abs(z) <= 46f && y >= -5f && y <= 25f;
                            lock (_netLock)
                            {
                                if (valid && _hostPeers.TryGetValue(sId, out PeerInfo pi))
                                {
                                    long nowMs = NowMs();
                                    if (pi.lastStateMs > 0)
                                    {
                                        float dt = Mathf.Max(0.05f, (nowMs - pi.lastStateMs) / 1000f);
                                        float dist = Vector3.Distance(pi.lastValidPos, incomingPos);
                                        if (dist > 18f * dt + 6f && dist < 45f)
                                        {
                                            // Reject impossible speed burst and reconcile client back
                                            SendReliableToEndpoint(pi.endPoint, string.Format(CultureInfo.InvariantCulture,
                                                "RECONCILE|{0:0.00}|{1:0.00}|{2:0.00}", pi.lastValidPos.x, pi.lastValidPos.y, pi.lastValidPos.z));
                                            return;
                                        }
                                    }
                                    pi.lastValidPos = incomingPos;
                                    pi.lastStateMs = nowMs;
                                }
                            }
                            if (!valid) return;
                            BroadcastUnreliableFromHost(packet, sId);
                        }

                        if (!RemotePlayers.TryGetValue(sId, out RemotePlayerAvatar av))
                        {
                            av = RemotePlayerAvatar.Spawn(sId, $"Player_{sId}", "T", Vector3.zero);
                            RemotePlayers[sId] = av;
                        }
                        float yaw = ParseF(p[5]);
                        bool crouch = p[6] == "1";
                        float hp = Mathf.Clamp(ParseF(p[7]), 0f, 100f);
                        bool alive = p[8] == "1";
                        int.TryParse(p[9], out int k);
                        int.TryParse(p[10], out int d);
                        av.ApplyNetworkState(incomingPos, yaw, crouch, hp, alive, k, d);
                    }
                    break;

                case "RECONCILE":
                    if (IsClient && p.Length >= 4 && _playerMovement != null)
                    {
                        Vector3 authPos = new Vector3(ParseF(p[1]), ParseF(p[2]), ParseF(p[3]));
                        if (HasRoomRuntime)
                        {
                            if (_hostEndPoint != null && sender.Equals(_hostEndPoint))
                                _playerMovement.ApplyRoomPositionCorrection(authPos);
                            break;
                        }
                        if (Vector3.Distance(_playerMovement.transform.position, authPos) > 1.5f)
                        {
                            _playerMovement.TeleportTo(authPos, _playerMovement.transform.rotation);
                        }
                    }
                    break;

                case "SHOOT":
                    if (p.Length >= 6 && int.TryParse(p[1], out int shId) && shId != LocalPeerId)
                    {
                        if (IsHost && FindFirstObjectByType<GameManager>()?.IsPeerUsingObjective(shId) == true) return;
                        if (IsHost) BroadcastUnreliableFromHost(packet, shId);

                        Vector3 pos = new Vector3(ParseF(p[2]), ParseF(p[3]), ParseF(p[4]));
                        if (int.TryParse(p[5], out int sType))
                        {
                            _audio?.PlaySoundAtPoint((SoundType)sType, pos, 0.7f);
                            if (RemotePlayers.TryGetValue(shId, out var shooter) && shooter != null)
                                shooter.PlayShotPose((SoundType)sType);
                        }
                    }
                    break;

                case "HIT":
                    if (p.Length >= 7 && int.TryParse(p[2], out int targetId))
                    {
                        if (IsHost && int.TryParse(p[1],out int hitSource) &&
                            FindFirstObjectByType<GameManager>()?.IsPeerUsingObjective(hitSource) == true) return;
                        float dmgVal = ParseF(p[3]);
                        // Server-authoritative damage clamp anti-cheat (max valid single hit = AWP 115 * 4x HS = 460)
                        if (float.IsNaN(dmgVal) || dmgVal <= 0f || dmgVal > 470f) return;

                        if (IsHost && targetId != LocalPeerId)
                        {
                            IPEndPoint targetEp = null;
                            lock (_netLock)
                            {
                                if (_hostPeers.TryGetValue(targetId, out PeerInfo info)) targetEp = info.endPoint;
                            }
                            if (targetEp != null) SendReliableToEndpoint(targetEp, packet);
                            return;
                        }

                        if (targetId == LocalPeerId)
                        {
                            float dmg = ParseF(p[3]);
                            string wep = p[4];
                            bool hs = p[5] == "1";
                            string attackerName = p[6];
                            if (_playerHealth != null && !_playerHealth.IsDead)
                            {
                                float before = _playerHealth.CurrentHealth;
                                _playerHealth.TakeDamage(dmg, attackerName, wep, hs);
                                if (IsHost && SupportsHostGameplaySync &&
                                    int.TryParse(p[1],NumberStyles.None,CultureInfo.InvariantCulture,out int shooter) &&
                                    shooter == GetPeerIdByEndpoint(sender))
                                    ReportHealthAppliedByHost(shooter, before-_playerHealth.CurrentHealth);
                                if (_playerHealth.IsDead)
                                {
                                    LocalOnlineDeaths++;
                                    string killMsg = $"KILL|{p[1]}|{Sanitize(attackerName)}|{Sanitize(LocalPlayerName)}|{Sanitize(wep)}|{(hs ? 1 : 0)}";
                                    SendToHostOrBroadcast(killMsg, true);
                                    HandleKillLocal(p[1], attackerName, LocalPlayerName, wep, hs);
                                }
                            }
                        }
                    }
                    break;

                case "KILL":
                    if (p.Length >= 6)
                    {
                        if (IsHost)
                        {
                            int senderId = GetPeerIdByEndpoint(sender);
                            BroadcastReliableFromHost(packet, senderId);
                        }
                        HandleKillLocal(p[1], p[2], p[3], p[4], p[5] == "1");
                    }
                    break;

                case "ROUND_START":
                    if (HasRoomRuntime) break;
                    if (IsClient && p.Length >= 8)
                    {
                        int rNum = ParseI(p[1]);
                        int ctS = ParseI(p[2]);
                        int tS = ParseI(p[3]);
                        float freezeS = ParseF(p[4]);
                        float roundS = ParseF(p[5]);
                        int carrierId = ParseI(p[6]);
                        bool warmup = p[7] == "1";
                        OnRoundStartReceived?.Invoke(rNum, ctS, tS, freezeS, roundS, carrierId, warmup);
                    }
                    break;

                case "ROUND_SYNC":
                    if (HasRoomRuntime) break;
                    if (IsClient && p.Length >= 14)
                    {
                        int rNum = ParseI(p[1]);
                        int ctS = ParseI(p[2]);
                        int tS = ParseI(p[3]);
                        float timeRem = ParseF(p[4]);
                        bool isFreeze = p[5] == "1";
                        bool isWarmup = p[6] == "1";
                        int carrierId = ParseI(p[7]);
                        bool bombPlanted = p[8] == "1";
                        Vector3 bPos = new Vector3(ParseF(p[9]), ParseF(p[10]), ParseF(p[11]));
                        string bSite = p[12];
                        float bTime = ParseF(p[13]);
                        ReconnectSnapshot snap = (p.Length >= 15) ? DecodeReconnectSnapshotBase64(p[14]) : null;
                        if (snap == null)
                        {
                            snap = BuildReconnectSnapshot(rNum, ctS, tS, timeRem, isFreeze, isWarmup, carrierId, bombPlanted, bPos, bSite, bTime);
                        }
                        ApplyReconnectSnapshotBasicState(snap);
                        OnRoundSyncReceived?.Invoke(rNum, ctS, tS, timeRem, isFreeze, isWarmup, carrierId, bombPlanted, bPos, bSite, bTime);
                        FinishOpenResumeRoundSync();
                        FinishProtectedResumeSync();
                    }
                    break;

                case "ROUND_END":
                    if (HasRoomRuntime) break;
                    if (IsClient && p.Length >= 5)
                    {
                        bool ctWon = p[1] == "1";
                        int ctS = ParseI(p[2]);
                        int tS = ParseI(p[3]);
                        string banner = p[4];
                        OnRoundEndReceived?.Invoke(ctWon, ctS, tS, banner);
                    }
                    break;

                case "BOMB_PLANTED":
                    if (IsClient && p.Length >= 6)
                    {
                        Vector3 bPos = new Vector3(ParseF(p[1]), ParseF(p[2]), ParseF(p[3]));
                        string site = p[4];
                        int planterId = ParseI(p[5]);
                        OnBombPlantedReceived?.Invoke(bPos, site, planterId);
                    }
                    break;

                case "BOMB_DEFUSE_REQ":
                    if (IsHost && p.Length >= 3)
                    {
                        int defId = GetPeerIdByEndpoint(sender);
                        if (defId <= 1) break;
                        string defName = Sanitize(p[2]);
                        if (defName.Length > 48) defName = defName.Substring(0, 48);
                        OnBombDefuseRequested?.Invoke(defId, defName);
                    }
                    break;

                case "BOMB_EXPLODED":
                    if (IsClient && p.Length >= 4)
                    {
                        Vector3 bPos = new Vector3(ParseF(p[1]), ParseF(p[2]), ParseF(p[3]));
                        OnBombExplodedReceived?.Invoke(bPos);
                    }
                    break;
            }
        }

        private void HandleJoinLocal(int peerId, string name, string team)
        {
            if (peerId == LocalPeerId) return;
            if (_roomDeparted.Contains(peerId)) return;
            if (!RemotePlayers.ContainsKey(peerId))
            {
                Vector3 sp = team == "CT" ? new Vector3(16f, 0.15f, -31f) : new Vector3(16f, 0.15f, 31f);
                RemotePlayers[peerId] = RemotePlayerAvatar.Spawn(peerId, name, team, sp);
                _hud?.ShowWarningToast($"{name} ENTROU ({team})!", new Color(0.35f, 0.90f, 1f), 3f);
                if (!HasRoomRuntime) OnPeerJoined?.Invoke(peerId, name, team);
            }
        }

        private void HandleLeaveLocal(int peerId)
        {
            if (RemotePlayers.TryGetValue(peerId, out RemotePlayerAvatar leaving))
            {
                _hud?.ShowWarningToast($"{leaving.playerName} SAIU DA PARTIDA", new Color(1f, 0.7f, 0.3f), 3f);
                Destroy(leaving.gameObject);
                RemotePlayers.Remove(peerId);
                if (!HasRoomRuntime) OnPeerLeft?.Invoke(peerId);
            }
        }

        private void HandleKillLocal(string killerIdStr, string killerName, string victimName, string weapon, bool hs)
        {
            if (int.TryParse(killerIdStr, out int killerId) && killerId == LocalPeerId)
            {
                LocalOnlineKills++;
                _audio?.PlaySound(SoundType.KillChime, 0.8f);
                GameManager gm = FindFirstObjectByType<GameManager>();
                gm?.AddMoney(300);
            }
            _hud?.AddKillfeedEntry(killerName, weapon, hs, victimName);
        }

        private int GetPeerIdByEndpoint(IPEndPoint ep)
        {
            if (ep == null) return -1;
            lock (_netLock)
            {
                return _endpointToPeerId.TryGetValue(ep.ToString(), out int pid) ? pid : -1;
            }
        }

        private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        private static float ParseF(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;

        private static int ParseI(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;

        private static string Sanitize(string s)
        {
            return string.IsNullOrEmpty(s) ? "Player" : s.Replace("|", "").Replace("\n", "").Replace("\r", "");
        }
    }
}
