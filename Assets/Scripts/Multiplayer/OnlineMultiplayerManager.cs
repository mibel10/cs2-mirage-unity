using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using CS2Prototype.Network.UGS.Core;
using CS2Prototype.Player;
using CS2Prototype.UI;

namespace CS2Prototype.Multiplayer
{
    /// <summary>
    /// Zero-config Online Multiplayer Manager using the same Noray relay protocol as CostaLivre (foxssake.studio).
    /// Host creates a room -> gets a CS2-... invite code -> friend pastes code and joins with zero port forwarding or VPN.
    /// Supports reliable UDP messages for CS2 Bomb Defusal rounds, C4 plant/defuse/explosion, hits, kills, and 25 Hz player state.
    /// </summary>
    public partial class OnlineMultiplayerManager : MonoBehaviour, INetworkGameService
    {
        public static OnlineMultiplayerManager Instance { get; private set; }

        private const string RelayHost = "foxssake.studio";
        private const int RelayControlPort = 8890;
        private const int RelayRegistrationPort = 8809;
        private const string RoomCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        private const int MaxPlayers = 10;

        public bool IsOnlineActive => (IsHost && (_matchRelay == null || IsJoined)) || (IsClient && IsJoined);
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

        /// <summary>When true, prefer an injected UGS INetworkGameService over legacy Noray transport.</summary>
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
        private TcpClient _controlTcp;
        private StreamWriter _controlWriter;
        private UdpClient _udp;
        private IPAddress _relayIp;
        private IPEndPoint _hostEndPoint;

        private readonly object _netLock = new object();
        private volatile bool _running;
        private volatile int _sessionGeneration;

        // Host peer tracking (protected by _netLock)
        private readonly Dictionary<int, PeerInfo> _hostPeers = new Dictionary<int, PeerInfo>();
        private readonly Dictionary<string, int> _endpointToPeerId = new Dictionary<string, int>();
        private readonly List<RelayHandshake> _hostHandshakes = new List<RelayHandshake>();
        private int _nextPeerId = 2;

        // Reliable UDP tracking (protected by _netLock)
        private int _nextSeq = 1;
        private readonly Dictionary<int, PendingReliable> _pendingReliable = new Dictionary<int, PendingReliable>();
        private readonly Dictionary<string, HashSet<int>> _seenSeqByEndpoint = new Dictionary<string, HashSet<int>>();
        private readonly Dictionary<string, Queue<int>> _seenSeqOrderByEndpoint = new Dictionary<string, Queue<int>>();

        // Main-thread dispatch queues
        private readonly ConcurrentQueue<IncomingPacket> _incomingPackets = new ConcurrentQueue<IncomingPacket>();
        private readonly ConcurrentQueue<Action> _mainThreadActions = new ConcurrentQueue<Action>();

        private float _stateSendTimer;
        private float _maintenanceTimer;
        private float _pingTimer;
        private long _lastHostPongTicks;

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
        }

        private class RelayHandshake
        {
            public IPEndPoint endPoint;
            public long untilMs;
            public long nextSendMs;
        }

        private class PendingReliable
        {
            public int seq;
            public string rawMessage;
            public IPEndPoint target;
            public long nextSendMs;
            public int attempts;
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
                            gm.StartOnlineMatch("CT");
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

            string trimmed = raw.Trim().Replace(" ", "").Replace("\r", "").Replace("\n", "");
            if (!trimmed.StartsWith("CS2-", StringComparison.OrdinalIgnoreCase)) return false;

            string hex = trimmed.Substring(4);
            if (hex.Length < 4 || hex.Length > 268 || (hex.Length % 2) != 0) return false;

            byte[] bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                if (!byte.TryParse(hex.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i]))
                    return false;
            }

            string decoded;
            try { decoded = Encoding.UTF8.GetString(bytes); }
            catch { return false; }

            string[] parts = decoded.Split('|');
            if (parts.Length != 2) return false;

            string oid = parts[0].Trim();
            string code = parts[1].Trim().ToUpperInvariant();
            if (oid.Length == 0 || oid.Length > 128 || code.Length != 5) return false;

            for (int i = 0; i < oid.Length; i++)
            {
                char c = oid[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_';
                if (!ok) return false;
            }
            for (int i = 0; i < code.Length; i++)
            {
                char c = code[i];
                bool ok = (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
                if (!ok) return false;
            }

            openId = oid;
            roomCode = code;
            return true;
        }

        private static string BuildInviteCode(string openId, string roomCode)
        {
            byte[] data = Encoding.UTF8.GetBytes($"{openId}|{roomCode}");
            StringBuilder sb = new StringBuilder("CS2-", 4 + data.Length * 2);
            for (int i = 0; i < data.Length; i++)
            {
                sb.Append(data[i].ToString("x2", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        private static string GenerateRoomCode()
        {
            System.Random rng = new System.Random();
            char[] chars = new char[5];
            for (int i = 0; i < 5; i++)
            {
                chars[i] = RoomCodeAlphabet[rng.Next(RoomCodeAlphabet.Length)];
            }
            return new string(chars);
        }

        public void StartHostAsync(string playerName, string team, string mapId = "mirage")
        {
            if (MirageMatchPoolSelection.Current == MirageMatchPool.Protected && !IsDedicatedServer)
            {
                StartProtectedRelayMatch(true, "", playerName, team, mapId);
                return;
            }
            Disconnect();
            RefreshSceneRefs();
            _sessionPool = MirageMatchPoolSelection.Current;
            if (_sessionPool == MirageMatchPool.Protected && !StartProtectedSession(server: true)) return;

            LocalPlayerName = string.IsNullOrWhiteSpace(playerName) ? "Host" : Sanitize(playerName.Trim());
            LocalTeam = team == "T" ? "T" : "CT";
            CurrentMapId = string.IsNullOrWhiteSpace(mapId) ? "mirage" : Sanitize(mapId.Trim().ToLowerInvariant());
            LocalPeerId = 1;
            LocalOnlineKills = 0;
            LocalOnlineDeaths = 0;
            IsConnecting = true;
            Telemetry.Reset();
            _running = true;
            int gen = _sessionGeneration;

            if (_sessionPool == MirageMatchPool.Protected)
            {
                StartTlsHost(gen);
                return;
            }

            SetStatus("Criando sala online (conectando ao relay)...");
            Thread t = new Thread(() => HostSetupWorker(gen)) { IsBackground = true };
            t.Start();
        }

        public void JoinByCodeWithCountdown(string inviteCode, string playerName, string team)
        {
            if (IsConnecting || IsOnlineActive) return;
            bool protectedMode = MirageMatchPoolSelection.Current == MirageMatchPool.Protected;
            string code = inviteCode?.Trim() ?? "";
            bool openInvite = TryParseInviteCode(code, out _, out _);
            if (protectedMode ? openInvite || code.Length == 0 || code.Length > 24 : !openInvite)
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
                StartProtectedRelayMatch(false, inviteCode, playerName, team, "");
                return;
            }
            string targetOid, targetRoomCode;
            if (!TryParseInviteCode(inviteCode, out targetOid, out targetRoomCode))
            {
                string trimmed = inviteCode?.Trim() ?? "";
                bool looksLikeRelayCode = trimmed.Length == 6 && Array.TrueForAll(trimmed.ToCharArray(), c =>
                    (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'));
                string err = looksLikeRelayCode
                    ? "Este código parece ser Relay. Para um convite EAC, abra a opção protegida no launcher."
                    : "Convite do modo aberto inválido. Cole o código CS2-... do anfitrião.";
                StatusMessage = err;
                OnStatusChanged?.Invoke(err);
                OnConnectionFailed?.Invoke(err);
                return;
            }

            Disconnect();
            RefreshSceneRefs();
            _sessionPool = MirageMatchPool.Open;

            LocalPlayerName = string.IsNullOrWhiteSpace(playerName) ? "Player" : Sanitize(playerName.Trim());
            LocalTeam = team == "T" ? "T" : "CT";
            LocalPeerId = 0;
            LocalOnlineKills = 0;
            LocalOnlineDeaths = 0;
            RoomCode = targetRoomCode;
            InviteCode = inviteCode.Trim();
            _lastJoinedInviteCode = InviteCode;
            IsConnecting = true;
            Telemetry.Reset();
            _running = true;
            int gen = _sessionGeneration;

            SetStatus("Conectando à sala online...");
            Thread t = new Thread(() => ClientSetupWorker(gen, targetOid, targetRoomCode)) { IsBackground = true };
            t.Start();
        }

        public void Disconnect()
        {
            _sessionGeneration++;
            _running = false;
            CloseRelayMatch();
            CloseProtectedTransport();
            ReleaseProtectedSession();
            IsHost = false;
            IsClient = false;
            IsJoined = false;
            IsConnecting = false;
            RoomCode = "";
            InviteCode = "";
            Interlocked.Exchange(ref _lastHostPongTicks, 0);
            Telemetry.Reset();

            lock (_netLock)
            {
                try { _controlWriter?.Dispose(); } catch { }
                _controlWriter = null;
                try { _controlTcp?.Close(); } catch { }
                _controlTcp = null;
                try { _udp?.Close(); } catch { }
                _udp = null;
                _hostEndPoint = null;
                _relayIp = null;
                _hostPeers.Clear();
                _endpointToPeerId.Clear();
                _hostHandshakes.Clear();
                _pendingReliable.Clear();
                _seenSeqByEndpoint.Clear();
                _seenSeqOrderByEndpoint.Clear();
                _nextPeerId = 2;
            }

            foreach (var kv in RemotePlayers)
            {
                if (kv.Value != null) Destroy(kv.Value.gameObject);
            }
            RemotePlayers.Clear();

            while (_incomingPackets.TryDequeue(out _)) { }
        }

        private bool RegisterOnNoray(int gen, out TcpClient tcp, out StreamReader reader, out StreamWriter writer, out UdpClient udp, out IPAddress relayIp, out string openId, out string error)
        {
            tcp = null;
            reader = null;
            writer = null;
            udp = null;
            relayIp = null;
            openId = "";
            error = "";

            try
            {
                IPAddress[] addrs = Dns.GetHostAddresses(RelayHost);
                for (int i = 0; i < addrs.Length; i++)
                {
                    if (addrs[i].AddressFamily == AddressFamily.InterNetwork)
                    {
                        relayIp = addrs[i];
                        break;
                    }
                }
                if (relayIp == null)
                {
                    error = "Serviço de salas não respondeu (DNS). Confira sua internet.";
                    return false;
                }

                tcp = new TcpClient();
                var connRes = tcp.BeginConnect(relayIp, RelayControlPort, null, null);
                if (!connRes.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(8)))
                {
                    error = "Tempo esgotado ao acessar o serviço de salas.";
                    return false;
                }
                tcp.EndConnect(connRes);
                tcp.NoDelay = true;
                tcp.ReceiveTimeout = 10000;

                NetworkStream stream = tcp.GetStream();
                reader = new StreamReader(stream, Encoding.UTF8);
                writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };

                writer.WriteLine("register-host");

                string pid = "";
                long deadline = NowMs() + 10000;
                while (NowMs() < deadline && _running && gen == _sessionGeneration)
                {
                    string line = reader.ReadLine();
                    if (line == null) break;
                    line = line.Trim();
                    if (line.StartsWith("set-oid ")) openId = line.Substring(8).Trim();
                    else if (line.StartsWith("set-pid ")) pid = line.Substring(8).Trim();

                    if (!string.IsNullOrEmpty(openId) && !string.IsNullOrEmpty(pid))
                        break;
                }

                if (string.IsNullOrEmpty(openId) || string.IsNullOrEmpty(pid))
                {
                    error = "Serviço de salas não retornou credenciais. Tente novamente.";
                    return false;
                }

                udp = new UdpClient(0);
                udp.Client.ReceiveTimeout = 200;
                IPEndPoint regEp = new IPEndPoint(relayIp, RelayRegistrationPort);
                byte[] pidBytes = Encoding.UTF8.GetBytes(pid);

                bool registered = false;
                long regDeadline = NowMs() + 10000;
                long nextSend = 0;
                while (NowMs() < regDeadline && _running && gen == _sessionGeneration)
                {
                    if (NowMs() >= nextSend)
                    {
                        udp.Send(pidBytes, pidBytes.Length, regEp);
                        nextSend = NowMs() + 150;
                    }
                    try
                    {
                        IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                        byte[] resp = udp.Receive(ref remote);
                        if (Encoding.UTF8.GetString(resp).Trim() == "OK")
                        {
                            registered = true;
                            break;
                        }
                    }
                    catch (SocketException)
                    {
                        // Timeout waiting for UDP OK — retry
                    }
                }

                if (!registered)
                {
                    error = "Não foi possível registrar UDP no relay. Confira o firewall.";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = "Erro de conexão: " + ex.Message;
                return false;
            }
        }

        private void HostSetupWorker(int gen)
        {
            if (!RegisterOnNoray(gen, out TcpClient tcp, out StreamReader reader, out StreamWriter writer, out UdpClient udp, out IPAddress relayIp, out string openId, out string err))
            {
                try { writer?.Dispose(); } catch { }
                try { tcp?.Close(); } catch { }
                try { udp?.Close(); } catch { }
                FailConnection(gen, err);
                return;
            }

            if (!_running || gen != _sessionGeneration)
            {
                try { writer?.Dispose(); } catch { }
                try { tcp?.Close(); } catch { }
                try { udp?.Close(); } catch { }
                return;
            }

            string code = GenerateRoomCode();
            string invite = BuildInviteCode(openId, code);

            lock (_netLock)
            {
                if (!_running || gen != _sessionGeneration)
                {
                    try { writer?.Dispose(); } catch { }
                    try { tcp?.Close(); } catch { }
                    try { udp?.Close(); } catch { }
                    return;
                }
                _controlTcp = tcp;
                _controlWriter = writer;
                _udp = udp;
                _relayIp = relayIp;
                RoomCode = code;
                InviteCode = invite;
                IsHost = true;
                IsClient = false;
                IsJoined = true;
                IsConnecting = false;
            }

            tcp.ReceiveTimeout = 0; // blocking reads for incoming connect-relay lines
            udp.Client.ReceiveTimeout = 250;

            Thread ctrlThread = new Thread(() => HostControlLoop(gen, reader, relayIp)) { IsBackground = true };
            ctrlThread.Start();

            Thread udpThread = new Thread(() => UdpReceiveLoop(gen, udp)) { IsBackground = true };
            udpThread.Start();

            SetStatus("Sala pronta! Código copiado — envie para seus amigos.");
            _mainThreadActions.Enqueue(() =>
            {
                if (gen != _sessionGeneration) return;
                GUIUtility.systemCopyBuffer = invite;
                OnHostReady?.Invoke(invite);
            });
        }

        private void ClientSetupWorker(int gen, string targetOid, string targetRoomCode)
        {
            if (!RegisterOnNoray(gen, out TcpClient tcp, out StreamReader reader, out StreamWriter writer, out UdpClient udp, out IPAddress relayIp, out _, out string err))
            {
                try { writer?.Dispose(); } catch { }
                try { tcp?.Close(); } catch { }
                try { udp?.Close(); } catch { }
                FailConnection(gen, err);
                return;
            }

            if (!_running || gen != _sessionGeneration)
            {
                try { writer?.Dispose(); } catch { }
                try { tcp?.Close(); } catch { }
                try { udp?.Close(); } catch { }
                return;
            }

            try
            {
                SetStatus("Localizando sala do anfitrião...");
                writer.WriteLine("connect-relay " + targetOid);

                int relayPort = 0;
                tcp.ReceiveTimeout = 12000;
                long deadline = NowMs() + 12000;
                while (NowMs() < deadline && _running && gen == _sessionGeneration)
                {
                    string line = reader.ReadLine();
                    if (line == null) break;
                    line = line.Trim();
                    if (line.StartsWith("connect-relay "))
                    {
                        string portStr = line.Substring(14).Trim();
                        if (int.TryParse(portStr, out int p) && p > 0 && p <= 65535)
                        {
                            relayPort = p;
                        }
                        break;
                    }
                }

                if (relayPort <= 0)
                {
                    try { writer?.Dispose(); } catch { }
                    try { tcp?.Close(); } catch { }
                    try { udp?.Close(); } catch { }
                    FailConnection(gen, "Sala não encontrada ou encerrada. Confira o código.");
                    return;
                }

                IPEndPoint hostEp = new IPEndPoint(relayIp, relayPort);
                byte[] handshakeBytes = Encoding.ASCII.GetBytes("$rwx");
                udp.Client.ReceiveTimeout = 150;

                SetStatus("Estabelecendo túnel com o anfitrião...");
                bool punched = false;
                long punchDeadline = NowMs() + 10000;
                long nextSend = 0;
                while (NowMs() < punchDeadline && _running && gen == _sessionGeneration)
                {
                    if (NowMs() >= nextSend)
                    {
                        udp.Send(handshakeBytes, handshakeBytes.Length, hostEp);
                        nextSend = NowMs() + 100;
                    }
                    try
                    {
                        IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                        byte[] resp = udp.Receive(ref remote);
                        string s = Encoding.ASCII.GetString(resp);
                        if (s.StartsWith("$") && s.Contains("x"))
                        {
                            udp.Send(handshakeBytes, handshakeBytes.Length, hostEp);
                            punched = true;
                            break;
                        }
                    }
                    catch (SocketException)
                    {
                        // Retry handshake
                    }
                }

                if (!punched)
                {
                    try { writer?.Dispose(); } catch { }
                    try { tcp?.Close(); } catch { }
                    try { udp?.Close(); } catch { }
                    FailConnection(gen, "O anfitrião não respondeu pelo relay. Tente novamente.");
                    return;
                }

                lock (_netLock)
                {
                    if (!_running || gen != _sessionGeneration)
                    {
                        try { writer?.Dispose(); } catch { }
                        try { tcp?.Close(); } catch { }
                        try { udp?.Close(); } catch { }
                        return;
                    }
                    _controlTcp = tcp;
                    _controlWriter = writer;
                    _udp = udp;
                    _relayIp = relayIp;
                    _hostEndPoint = hostEp;
                    IsHost = false;
                    IsClient = true;
                    IsJoined = false;
                    Interlocked.Exchange(ref _lastHostPongTicks, NowMs());
                }

                udp.Client.ReceiveTimeout = 250;
                Thread udpThread = new Thread(() => UdpReceiveLoop(gen, udp)) { IsBackground = true };
                udpThread.Start();

                SetStatus("Autenticando na sala...");
                SendReliableToEndpoint(hostEp, $"HELLO|{targetRoomCode}|{Sanitize(LocalPlayerName)}|{LocalTeam}");
            }
            catch (Exception ex)
            {
                try { writer?.Dispose(); } catch { }
                try { tcp?.Close(); } catch { }
                try { udp?.Close(); } catch { }
                FailConnection(gen, "Falha ao entrar na sala: " + ex.Message);
            }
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

        private void HostControlLoop(int gen, StreamReader reader, IPAddress relayIp)
        {
            try
            {
                while (_running && gen == _sessionGeneration)
                {
                    string line = reader.ReadLine();
                    if (line == null) break;
                    line = line.Trim();
                    if (line.StartsWith("connect-relay "))
                    {
                        string portStr = line.Substring(14).Trim();
                        if (int.TryParse(portStr, out int relayPort) && relayPort > 0 && relayPort <= 65535)
                        {
                            lock (_netLock)
                            {
                                if (_hostHandshakes.Count < 16)
                                {
                                    _hostHandshakes.Add(new RelayHandshake
                                    {
                                        endPoint = new IPEndPoint(relayIp, relayPort),
                                        untilMs = NowMs() + 8000,
                                        nextSendMs = 0
                                    });
                                }
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void UdpReceiveLoop(int gen, UdpClient udp)
        {
            while (_running && gen == _sessionGeneration)
            {
                try
                {
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = udp.Receive(ref remote);
                    if (data == null || data.Length == 0) continue;

                    string msg = Encoding.UTF8.GetString(data);
                    if (string.IsNullOrEmpty(msg)) continue;

                    // Ignore Noray relay handshake / registration control packets
                    if (msg == "OK" || (msg.StartsWith("$") && msg.Contains("x")))
                        continue;

                    if (msg.StartsWith("ACK|"))
                    {
                        if (int.TryParse(msg.Substring(4), out int ackSeq))
                        {
                            lock (_netLock)
                            {
                                _pendingReliable.Remove(ackSeq);
                            }
                        }
                        continue;
                    }

                    // Reliable packet wrapper: R|<seq>|<payload>
                    if (msg.StartsWith("R|"))
                    {
                        int secondBar = msg.IndexOf('|', 2);
                        if (secondBar > 2 && int.TryParse(msg.Substring(2, secondBar - 2), out int seq))
                        {
                            SendRawUdp(remote, $"ACK|{seq}");
                            string epKey = remote.ToString();
                            bool duplicate = false;
                            lock (_netLock)
                            {
                                if (!_seenSeqByEndpoint.TryGetValue(epKey, out HashSet<int> seen))
                                {
                                    seen = new HashSet<int>();
                                    _seenSeqByEndpoint[epKey] = seen;
                                    _seenSeqOrderByEndpoint[epKey] = new Queue<int>();
                                }
                                if (!seen.Add(seq))
                                {
                                    duplicate = true;
                                }
                                else
                                {
                                    Queue<int> q = _seenSeqOrderByEndpoint[epKey];
                                    q.Enqueue(seq);
                                    while (q.Count > 256)
                                    {
                                        seen.Remove(q.Dequeue());
                                    }
                                }
                            }
                            if (duplicate) continue;
                            msg = msg.Substring(secondBar + 1);
                        }
                    }

                    // Heartbeat & RTT Ping/Pong telemetry
                    if (msg.StartsWith("PING|"))
                    {
                        TouchPeerHeartbeat(remote);
                        SendRawUdp(remote, "PONG|" + msg.Substring(5));
                        continue;
                    }
                    if (msg.StartsWith("PONG|"))
                    {
                        if (IsClient)
                        {
                            if (remote.Equals(_hostEndPoint) &&
                                long.TryParse(msg.Substring(5), NumberStyles.None, CultureInfo.InvariantCulture, out long probe) &&
                                Telemetry.RecordPongReceived(probe))
                                Interlocked.Exchange(ref _lastHostPongTicks, NowMs());
                        }
                        else TouchPeerHeartbeat(remote);
                        continue;
                    }
                    if (msg == "PING")
                    {
                        TouchPeerHeartbeat(remote);
                        SendRawUdp(remote, "PONG");
                        continue;
                    }
                    if (msg == "PONG")
                    {
                        if (IsClient) Interlocked.Exchange(ref _lastHostPongTicks, NowMs());
                        else TouchPeerHeartbeat(remote);
                        continue;
                    }

                    Telemetry.RecordBytesReceived(data.Length);

                    TouchPeerHeartbeat(remote);
                    _incomingPackets.Enqueue(new IncomingPacket { sender = remote, payload = msg, generation = gen });
                }
                catch (SocketException)
                {
                    // Normal receive timeout
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch
                {
                    if (!_running) break;
                }
            }
        }

        private void TouchPeerHeartbeat(IPEndPoint ep)
        {
            if (IsClient)
            {
                _lastHostPongTicks = NowMs();
                return;
            }
            lock (_netLock)
            {
                if (_endpointToPeerId.TryGetValue(ep.ToString(), out int pid) && _hostPeers.TryGetValue(pid, out PeerInfo info))
                {
                    info.lastHeardMs = NowMs();
                }
            }
        }

        private void SendRawUdp(IPEndPoint target, string text)
        {
            if (target == null) return;
            if (_matchRelay != null)
            {
                if (target.Equals(RelayRemoteEndpoint)) _matchRelay.SendProtectedGamePacket(text);
                return;
            }
            if (_sessionPool == MirageMatchPool.Protected)
            {
                SendProtectedTransport(target, text);
                return;
            }
            if (Telemetry.ShouldSimulateDrop()) return;
            lock (_netLock)
            {
                if (_udp == null) return;
                try
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(text);
                    _udp.Send(bytes, bytes.Length, target);
                    Telemetry.RecordBytesSent(bytes.Length);
                }
                catch { }
            }
        }

        private void SendReliableToEndpoint(IPEndPoint target, string payload)
        {
            if (target == null) return;
            if (_matchRelay != null)
            {
                if (target.Equals(RelayRemoteEndpoint)) _matchRelay.SendProtectedGamePacket(payload);
                return;
            }
            if (_sessionPool == MirageMatchPool.Protected)
            {
                SendProtectedTransport(target, payload);
                return;
            }
            int seq;
            string wrapped;
            lock (_netLock)
            {
                if (_udp == null) return;
                seq = _nextSeq++;
                wrapped = $"R|{seq}|{payload}";
                _pendingReliable[seq] = new PendingReliable
                {
                    seq = seq,
                    rawMessage = wrapped,
                    target = target,
                    nextSendMs = NowMs() + 150,
                    attempts = 1
                };
            }
            SendRawUdp(target, wrapped);
        }

        private void BroadcastReliableFromHost(string payload, int excludePeerId = -1)
        {
            List<IPEndPoint> targets = new List<IPEndPoint>();
            lock (_netLock)
            {
                foreach (var kv in _hostPeers)
                {
                    if (kv.Key == excludePeerId) continue;
                    targets.Add(kv.Value.endPoint);
                }
            }
            for (int i = 0; i < targets.Count; i++)
            {
                SendReliableToEndpoint(targets[i], payload);
            }
        }

        private void BroadcastUnreliableFromHost(string payload, int excludePeerId = -1)
        {
            List<IPEndPoint> targets = new List<IPEndPoint>();
            lock (_netLock)
            {
                foreach (var kv in _hostPeers)
                {
                    if (kv.Key == excludePeerId) continue;
                    targets.Add(kv.Value.endPoint);
                }
            }
            for (int i = 0; i < targets.Count; i++)
            {
                SendRawUdp(targets[i], payload);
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
                act?.Invoke();
            }

            if (!_running) return;
            if (_matchRelay == null) TickProtection();
            if (!_running) return;

            while (_incomingPackets.TryDequeue(out IncomingPacket pkt))
            {
                if (pkt.generation != _sessionGeneration) continue;
                ProcessPacket(pkt.sender, pkt.payload);
                if (!_running) return;
            }

            // Network maintenance (handshakes + reliable retries + timeouts)
            _maintenanceTimer -= Time.unscaledDeltaTime;
            if (_maintenanceTimer <= 0f)
            {
                _maintenanceTimer = 0.05f;
                RunNetworkMaintenance();
            }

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

            if (!IsOnlineActive) return;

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

        private void RunNetworkMaintenance()
        {
            long now = NowMs();
            List<PendingReliable> toResend = null;
            List<IPEndPoint> handshakesToSend = null;
            List<int> timedOutPeers = null;

            lock (_netLock)
            {
                // Host relay handshakes ($rwx)
                for (int i = _hostHandshakes.Count - 1; i >= 0; i--)
                {
                    RelayHandshake hs = _hostHandshakes[i];
                    if (now > hs.untilMs)
                    {
                        _hostHandshakes.RemoveAt(i);
                    }
                    else if (now >= hs.nextSendMs)
                    {
                        hs.nextSendMs = now + 100;
                        if (handshakesToSend == null) handshakesToSend = new List<IPEndPoint>();
                        handshakesToSend.Add(hs.endPoint);
                    }
                }

                // Reliable retries
                List<int> expiredSeqs = null;
                foreach (var kv in _pendingReliable)
                {
                    PendingReliable pr = kv.Value;
                    if (now >= pr.nextSendMs)
                    {
                        if (pr.attempts >= 15)
                        {
                            if (expiredSeqs == null) expiredSeqs = new List<int>();
                            expiredSeqs.Add(kv.Key);
                        }
                        else
                        {
                            pr.attempts++;
                            pr.nextSendMs = now + 160;
                            if (toResend == null) toResend = new List<PendingReliable>();
                            toResend.Add(pr);
                        }
                    }
                }
                if (expiredSeqs != null)
                {
                    for (int i = 0; i < expiredSeqs.Count; i++) _pendingReliable.Remove(expiredSeqs[i]);
                }

                // Peer heartbeat timeouts on host (12s silence)
                if (IsHost)
                {
                    foreach (var kv in _hostPeers)
                    {
                        if (now - kv.Value.lastHeardMs > 12000)
                        {
                            if (timedOutPeers == null) timedOutPeers = new List<int>();
                            timedOutPeers.Add(kv.Key);
                        }
                    }
                    if (timedOutPeers != null)
                    {
                        for (int i = 0; i < timedOutPeers.Count; i++)
                        {
                            int pid = timedOutPeers[i];
                            if (_hostPeers.TryGetValue(pid, out PeerInfo info))
                            {
                                _endpointToPeerId.Remove(info.endPoint.ToString());
                                _hostPeers.Remove(pid);
                                if (_sessionPool == MirageMatchPool.Protected)
                                {
                                    ForgetProtectedPeer(info.endPoint);
                                    CloseProtectedPeerTransport(info.endPoint);
                                }
                            }
                        }
                    }
                }
            }

            if (handshakesToSend != null)
            {
                for (int i = 0; i < handshakesToSend.Count; i++)
                    SendRawUdp(handshakesToSend[i], "$rwx");
            }

            if (toResend != null)
            {
                for (int i = 0; i < toResend.Count; i++)
                    SendRawUdp(toResend[i].target, toResend[i].rawMessage);
            }

            if (timedOutPeers != null)
            {
                for (int i = 0; i < timedOutPeers.Count; i++)
                {
                    int pid = timedOutPeers[i];
                    string leaveMsg = $"LEAVE|{pid}";
                    BroadcastReliableFromHost(leaveMsg, pid);
                    HandleLeaveLocal(pid);
                }
            }

            // Client host-timeout check with automatic reconnect (up to 3 attempts)
            long lastHostPong = Interlocked.Read(ref _lastHostPongTicks);
            if (_sessionPool == MirageMatchPool.Open && IsClient && lastHostPong > 0 && now - lastHostPong > 12000)
            {
                if (_reconnectAttempts < 3 && !string.IsNullOrEmpty(_lastJoinedInviteCode))
                {
                    _reconnectAttempts++;
                    _hud?.ShowWarningToast($"RECONECTANDO AO ANFITRIÃO ({_reconnectAttempts}/3)...", new Color(1f, 0.78f, 0.24f), 3f);
                    JoinByCodeAsync(_lastJoinedInviteCode, LocalPlayerName, LocalTeam);
                    return;
                }
                _reconnectAttempts = 0;
                _hud?.ShowWarningToast("DESCONECTADO DO ANFITRIÃO!", Color.red, 4f);
                string msg = "Conexão com o anfitrião perdida após tentativas de reconexão.";
                Disconnect();
                StatusMessage = msg;
                OnStatusChanged?.Invoke(msg);
                OnConnectionFailed?.Invoke(msg);
            }
        }

        // ---- Gameplay APIs ----

        public void SendHitToRemote(int targetPeerId, float damage, string weaponName, bool isHeadshot)
        {
            if (!IsOnlineActive) return;
            string msg = string.Format(CultureInfo.InvariantCulture,
                "HIT|{0}|{1}|{2:0.0}|{3}|{4}|{5}",
                LocalPeerId, targetPeerId, damage, Sanitize(weaponName), isHeadshot ? 1 : 0, Sanitize(LocalPlayerName));
            SendToHostOrBroadcast(msg, true);
        }

        public void SendShootSound(Vector3 origin, SoundType soundType)
        {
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
            if (!IsHost) return;
            StoreReconnectSnapshot(roundNum, ctScore, tScore, roundSecs, isFreeze: false, isWarmup, bombCarrierPeerId, false, Vector3.zero, "", 0f);
            string msg = string.Format(CultureInfo.InvariantCulture,
                "ROUND_START|{0}|{1}|{2}|{3:0.0}|{4:0.0}|{5}|{6}",
                roundNum, ctScore, tScore, freezeSecs, roundSecs, bombCarrierPeerId, isWarmup ? 1 : 0);
            BroadcastReliableFromHost(msg, -1);
        }

        public void SendRoundSyncToPeer(int targetPeerId, int roundNum, int ctScore, int tScore, float timeRem, bool isFreeze, bool isWarmup, int bombCarrierPeerId, bool bombPlanted, Vector3 bombPos, string bombSite, float bombTimeRem)
        {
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
            if (!IsHost) return;
            string msg = $"ROUND_END|{(ctWon ? 1 : 0)}|{ctScore}|{tScore}|{Sanitize(bannerMsg)}";
            BroadcastReliableFromHost(msg, -1);
        }

        public void SendBombPlanted(Vector3 pos, string siteName)
        {
            if (!IsOnlineActive) return;
            if (IsHost)
            {
                string msg = string.Format(CultureInfo.InvariantCulture,
                    "BOMB_PLANTED|{0:0.00}|{1:0.00}|{2:0.00}|{3}|{4}",
                    pos.x, pos.y, pos.z, Sanitize(siteName), LocalPeerId);
                BroadcastReliableFromHost(msg, -1);
            }
            else if (_hostEndPoint != null)
            {
                string msg = string.Format(CultureInfo.InvariantCulture,
                    "BOMB_PLANT_REQ|{0:0.00}|{1:0.00}|{2:0.00}|{3}",
                    pos.x, pos.y, pos.z, Sanitize(siteName));
                SendReliableToEndpoint(_hostEndPoint, msg);
            }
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

        // ---- Packet Processing (Main Thread) ----

        private bool AdmitPeer(IPEndPoint sender, string pName, string pTeam, string welcomeSuffix = "")
        {
            int assignedId;
            List<PeerInfo> existingPeers = new List<PeerInfo>();
            lock (_netLock)
            {
                if (_hostPeers.Count + 1 >= MaxPlayers)
                {
                    SendReliableToEndpoint(sender, "REJECT|A sala está cheia (máx. 10 jogadores).");
                    return false;
                }

                string epKey = sender.ToString();
                if (_endpointToPeerId.TryGetValue(epKey, out int existingId))
                {
                    assignedId = existingId;
                }
                else
                {
                    assignedId = _nextPeerId++;
                    PeerInfo info = new PeerInfo
                    {
                        peerId = assignedId,
                        name = pName,
                        team = pTeam,
                        endPoint = sender,
                        lastHeardMs = NowMs()
                    };
                    foreach (var kv in _hostPeers) existingPeers.Add(kv.Value);
                    _hostPeers[assignedId] = info;
                    _endpointToPeerId[epKey] = assignedId;
                }

                // Stop sending $rwx to this endpoint
                _hostHandshakes.RemoveAll(h => h.endPoint.Equals(sender));
            }

            // Welcome new peer and send existing roster + active mapId
            SendReliableToEndpoint(sender, $"WELCOME|{assignedId}|{Sanitize(LocalPlayerName)}|{LocalTeam}|{Sanitize(CurrentMapId)}{welcomeSuffix}");
            for (int i = 0; i < existingPeers.Count; i++)
            {
                PeerInfo ex = existingPeers[i];
                SendReliableToEndpoint(sender, $"JOIN|{ex.peerId}|{Sanitize(ex.name)}|{ex.team}");
            }

            string joinMsg = $"JOIN|{assignedId}|{pName}|{pTeam}";
            BroadcastReliableFromHost(joinMsg, assignedId);
            HandleJoinLocal(assignedId, pName, pTeam);
            return true;
        }

        private void ProcessPacket(IPEndPoint sender, string packet)
        {
            string[] p = packet.Split('|');
            if (p.Length < 2) return;
            string cmd = p[0];
            if (_matchRelay == null)
            {
                if (ProcessProtectedHeartbeat(sender, p, cmd)) return;
                if (HandleProtectionPacket(sender, p, cmd)) return;
            }
            else if (!AllowRelayMatchPacket(sender, p, cmd)) return;

            switch (cmd)
            {
                case "HELLO":
                    if (IsHost && p.Length >= 4)
                    {
                        string reqCode = p[1].Trim().ToUpperInvariant();
                        string pName = Sanitize(p[2]);
                        string pTeam = p[3] == "T" ? "T" : "CT";

                        if (reqCode != RoomCode)
                        {
                            SendReliableToEndpoint(sender, "REJECT|Código da sala incorreto.");
                            return;
                        }

                        AdmitPeer(sender, pName, pTeam);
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
                        HandleJoinLocal(1, p[2], p[3]);
                        SetStatus("Conectado à sala!");
                        OnClientJoined?.Invoke();
                    }
                    break;

                case "JOIN":
                    if (p.Length >= 4 && int.TryParse(p[1], out int jId) && jId != LocalPeerId)
                    {
                        HandleJoinLocal(jId, p[2], p[3]);
                    }
                    break;

                case "LEAVE":
                    if (int.TryParse(p[1], out int lId))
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
                        if (Vector3.Distance(_playerMovement.transform.position, authPos) > 1.5f)
                        {
                            _playerMovement.TeleportTo(authPos, _playerMovement.transform.rotation);
                        }
                    }
                    break;

                case "SHOOT":
                    if (p.Length >= 6 && int.TryParse(p[1], out int shId) && shId != LocalPeerId)
                    {
                        if (IsHost) BroadcastUnreliableFromHost(packet, shId);

                        Vector3 pos = new Vector3(ParseF(p[2]), ParseF(p[3]), ParseF(p[4]));
                        if (int.TryParse(p[5], out int sType))
                        {
                            _audio?.PlaySoundAtPoint((SoundType)sType, pos, 0.7f);
                        }
                    }
                    break;

                case "HIT":
                    if (p.Length >= 7 && int.TryParse(p[2], out int targetId))
                    {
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
                                _playerHealth.TakeDamage(dmg, attackerName, wep, hs);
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
                    }
                    break;

                case "ROUND_END":
                    if (IsClient && p.Length >= 5)
                    {
                        bool ctWon = p[1] == "1";
                        int ctS = ParseI(p[2]);
                        int tS = ParseI(p[3]);
                        string banner = p[4];
                        OnRoundEndReceived?.Invoke(ctWon, ctS, tS, banner);
                    }
                    break;

                case "BOMB_PLANT_REQ":
                    if (IsHost && p.Length >= 5)
                    {
                        int planterId = GetPeerIdByEndpoint(sender);
                        Vector3 bPos = new Vector3(ParseF(p[1]), ParseF(p[2]), ParseF(p[3]));
                        string site = Sanitize(p[4]);
                        string broadcast = string.Format(CultureInfo.InvariantCulture,
                            "BOMB_PLANTED|{0:0.00}|{1:0.00}|{2:0.00}|{3}|{4}",
                            bPos.x, bPos.y, bPos.z, site, planterId);
                        BroadcastReliableFromHost(broadcast, -1);
                        OnBombPlantedReceived?.Invoke(bPos, site, planterId);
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
                        int defId = ParseI(p[1]);
                        string defName = p[2];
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
            if (!RemotePlayers.ContainsKey(peerId))
            {
                Vector3 sp = team == "CT" ? new Vector3(16f, 0.15f, -31f) : new Vector3(16f, 0.15f, 31f);
                RemotePlayers[peerId] = RemotePlayerAvatar.Spawn(peerId, name, team, sp);
                _hud?.ShowWarningToast($"{name} ENTROU ({team})!", new Color(0.35f, 0.90f, 1f), 3f);
                OnPeerJoined?.Invoke(peerId, name, team);
            }
        }

        private void HandleLeaveLocal(int peerId)
        {
            if (RemotePlayers.TryGetValue(peerId, out RemotePlayerAvatar leaving))
            {
                _hud?.ShowWarningToast($"{leaving.playerName} SAIU DA PARTIDA", new Color(1f, 0.7f, 0.3f), 3f);
                Destroy(leaving.gameObject);
                RemotePlayers.Remove(peerId);
                OnPeerLeft?.Invoke(peerId);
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
