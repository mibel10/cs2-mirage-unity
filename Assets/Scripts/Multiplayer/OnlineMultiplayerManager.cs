using System;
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
using CS2Prototype.Player;
using CS2Prototype.UI;
using CS2Prototype.Weapons;

namespace CS2Prototype.Multiplayer
{
    /// <summary>
    /// Zero-dependency TCP Online Multiplayer Manager (Host & Client) for playing over Internet/LAN/VPN (Radmin, ZeroTier, Playit.gg).
    /// Works across PC (Windows), Xbox One UWP, and Mobile.
    /// </summary>
    public class OnlineMultiplayerManager : MonoBehaviour
    {
        public static OnlineMultiplayerManager Instance { get; private set; }

        public bool IsOnlineActive => IsHost || IsClient;
        public bool IsHost { get; private set; }
        public bool IsClient { get; private set; }
        public int LocalPeerId { get; private set; } = 1;
        public string LocalPlayerName { get; private set; } = "Player";
        public string LocalTeam { get; private set; } = "CT";
        public string StatusMessage { get; private set; } = "Offline";

        public readonly Dictionary<int, RemotePlayerAvatar> RemotePlayers = new Dictionary<int, RemotePlayerAvatar>();

        // Server state (when hosting)
        private TcpListener _listener;
        private readonly ConcurrentDictionary<int, StreamWriter> _clientWriters = new ConcurrentDictionary<int, StreamWriter>();
        private int _nextPeerId = 2;

        // Client state (when joining)
        private TcpClient _client;
        private StreamWriter _serverWriter;

        private readonly ConcurrentQueue<string> _incomingPackets = new ConcurrentQueue<string>();
        private volatile bool _running;
        private float _stateSendTimer;

        private PlayerMovement _playerMovement;
        private HealthSystem _playerHealth;
        private HUDController _hud;
        private ProceduralAudio _audio;

        public int LocalOnlineKills { get; private set; }
        public int LocalOnlineDeaths { get; private set; }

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
            _playerMovement = FindFirstObjectByType<PlayerMovement>();
            if (_playerMovement != null) _playerHealth = _playerMovement.GetComponent<HealthSystem>();
            _hud = FindFirstObjectByType<HUDController>();
            _audio = FindFirstObjectByType<ProceduralAudio>();
        }

        private void OnDestroy()
        {
            Disconnect();
        }

        private void OnApplicationQuit()
        {
            Disconnect();
        }

        public bool StartHost(string playerName, string team, int port)
        {
            Disconnect();
            LocalPlayerName = string.IsNullOrWhiteSpace(playerName) ? "Host" : playerName.Trim();
            LocalTeam = team == "T" ? "T" : "CT";
            LocalPeerId = 1;
            LocalOnlineKills = 0;
            LocalOnlineDeaths = 0;

            try
            {
                _listener = new TcpListener(IPAddress.Any, port);
                _listener.Start();
                IsHost = true;
                IsClient = false;
                _running = true;
                StatusMessage = $"Hosting on port {port} (share your IP / ZeroTier / Playit.gg)";

                Thread acceptThread = new Thread(AcceptClientsLoop) { IsBackground = true };
                acceptThread.Start();
                return true;
            }
            catch (Exception ex)
            {
                StatusMessage = "Host error: " + ex.Message;
                Disconnect();
                return false;
            }
        }

        public bool JoinServer(string ipAddress, int port, string playerName, string team)
        {
            Disconnect();
            LocalPlayerName = string.IsNullOrWhiteSpace(playerName) ? "Player" : playerName.Trim();
            LocalTeam = team == "T" ? "T" : "CT";
            LocalOnlineKills = 0;
            LocalOnlineDeaths = 0;

            try
            {
                _client = new TcpClient();
                var result = _client.BeginConnect(ipAddress.Trim(), port, null, null);
                bool success = result.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(4));
                if (!success)
                {
                    StatusMessage = $"Connection timed out ({ipAddress}:{port})";
                    Disconnect();
                    return false;
                }
                _client.EndConnect(result);
                _client.NoDelay = true;

                NetworkStream stream = _client.GetStream();
                _serverWriter = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };
                IsClient = true;
                IsHost = false;
                _running = true;
                StatusMessage = $"Connected to {ipAddress}:{port}!";

                Thread readThread = new Thread(() => ClientReadLoop(stream)) { IsBackground = true };
                readThread.Start();

                // Announce ourselves to Host
                SendRawToServer($"HELLO|{Sanitize(LocalPlayerName)}|{LocalTeam}");
                return true;
            }
            catch (Exception ex)
            {
                StatusMessage = "Connect error: " + ex.Message;
                Disconnect();
                return false;
            }
        }

        public void Disconnect()
        {
            _running = false;
            IsHost = false;
            IsClient = false;

            try { _listener?.Stop(); } catch { }
            _listener = null;

            foreach (var kv in _clientWriters)
            {
                try { kv.Value?.Dispose(); } catch { }
            }
            _clientWriters.Clear();

            try { _serverWriter?.Dispose(); } catch { }
            _serverWriter = null;
            try { _client?.Close(); } catch { }
            _client = null;

            foreach (var kv in RemotePlayers)
            {
                if (kv.Value != null) Destroy(kv.Value.gameObject);
            }
            RemotePlayers.Clear();

            while (_incomingPackets.TryDequeue(out _)) { }
        }

        private void AcceptClientsLoop()
        {
            while (_running && _listener != null)
            {
                try
                {
                    TcpClient tcp = _listener.AcceptTcpClient();
                    tcp.NoDelay = true;
                    int peerId = Interlocked.Increment(ref _nextPeerId) - 1;
                    NetworkStream stream = tcp.GetStream();
                    StreamWriter writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };
                    _clientWriters[peerId] = writer;

                    // Tell new client its assigned peerId and send host info
                    writer.WriteLine($"ASSIGN|{peerId}");
                    writer.WriteLine($"JOIN|1|{Sanitize(LocalPlayerName)}|{LocalTeam}");

                    // Send existing remote players to new client
                    foreach (var kv in RemotePlayers)
                    {
                        if (kv.Value != null)
                            writer.WriteLine($"JOIN|{kv.Key}|{Sanitize(kv.Value.playerName)}|{kv.Value.team}");
                    }

                    Thread t = new Thread(() => ServerReadClientLoop(peerId, tcp, stream)) { IsBackground = true };
                    t.Start();
                }
                catch
                {
                    if (!_running) break;
                }
            }
        }

        private void ServerReadClientLoop(int peerId, TcpClient tcp, NetworkStream stream)
        {
            try
            {
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    while (_running)
                    {
                        string line = reader.ReadLine();
                        if (line == null) break;

                        if (line.StartsWith("HELLO|"))
                        {
                            string[] p = line.Split('|');
                            string pName = p.Length > 1 ? p[1] : $"Player_{peerId}";
                            string pTeam = p.Length > 2 ? p[2] : "T";
                            string joinMsg = $"JOIN|{peerId}|{pName}|{pTeam}";
                            _incomingPackets.Enqueue(joinMsg);
                            BroadcastFromServer(joinMsg, peerId);
                        }
                        else
                        {
                            _incomingPackets.Enqueue(line);
                            BroadcastFromServer(line, peerId);
                        }
                    }
                }
            }
            catch { }
            finally
            {
                _clientWriters.TryRemove(peerId, out _);
                try { tcp.Close(); } catch { }
                string leaveMsg = $"LEAVE|{peerId}";
                _incomingPackets.Enqueue(leaveMsg);
                BroadcastFromServer(leaveMsg, peerId);
            }
        }

        private void ClientReadLoop(NetworkStream stream)
        {
            try
            {
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    while (_running)
                    {
                        string line = reader.ReadLine();
                        if (line == null) break;
                        _incomingPackets.Enqueue(line);
                    }
                }
            }
            catch { }
            finally
            {
                if (_running)
                {
                    _incomingPackets.Enqueue("DISCONNECTED");
                }
            }
        }

        private void BroadcastFromServer(string msg, int excludePeerId = -1)
        {
            foreach (var kv in _clientWriters)
            {
                if (kv.Key == excludePeerId) continue;
                try { kv.Value.WriteLine(msg); } catch { }
            }
        }

        private void SendRawToServer(string msg)
        {
            if (IsHost)
            {
                BroadcastFromServer(msg, -1);
            }
            else if (IsClient && _serverWriter != null)
            {
                try { _serverWriter.WriteLine(msg); } catch { }
            }
        }

        private void Update()
        {
            if (!IsOnlineActive) return;

            // Drain incoming packets on Unity main thread
            while (_incomingPackets.TryDequeue(out string packet))
            {
                ProcessPacket(packet);
            }

            // Broadcast local player transform/health at ~25 Hz
            _stateSendTimer -= Time.deltaTime;
            if (_stateSendTimer <= 0f && _playerMovement != null)
            {
                _stateSendTimer = 0.04f;
                Vector3 pos = _playerMovement.transform.position;
                float yaw = _playerMovement.transform.eulerAngles.y;
                int crouch = _playerMovement.IsCrouching ? 1 : 0;
                float hp = _playerHealth != null ? _playerHealth.CurrentHealth : 100f;
                int alive = (_playerHealth == null || !_playerHealth.IsDead) ? 1 : 0;

                string msg = string.Format(CultureInfo.InvariantCulture,
                    "STATE|{0}|{1:0.00}|{2:0.00}|{3:0.00}|{4:0.0}|{5}|{6:0}|{7}|{8}|{9}",
                    LocalPeerId, pos.x, pos.y, pos.z, yaw, crouch, hp, alive, LocalOnlineKills, LocalOnlineDeaths);
                SendRawToServer(msg);
            }
        }

        public void SendHitToRemote(int targetPeerId, float damage, string weaponName, bool isHeadshot)
        {
            if (!IsOnlineActive) return;
            string msg = string.Format(CultureInfo.InvariantCulture,
                "HIT|{0}|{1}|{2:0.0}|{3}|{4}|{5}",
                LocalPeerId, targetPeerId, damage, Sanitize(weaponName), isHeadshot ? 1 : 0, Sanitize(LocalPlayerName));
            SendRawToServer(msg);
        }

        public void SendShootSound(Vector3 origin, SoundType soundType)
        {
            if (!IsOnlineActive) return;
            string msg = string.Format(CultureInfo.InvariantCulture,
                "SHOOT|{0}|{1:0.0}|{2:0.0}|{3:0.0}|{4}",
                LocalPeerId, origin.x, origin.y, origin.z, (int)soundType);
            SendRawToServer(msg);
        }

        private void ProcessPacket(string packet)
        {
            if (packet == "DISCONNECTED")
            {
                _hud?.ShowWarningToast("DISCONNECTED FROM HOST!", Color.red, 4f);
                Disconnect();
                return;
            }

            string[] p = packet.Split('|');
            if (p.Length < 2) return;
            string cmd = p[0];

            switch (cmd)
            {
                case "ASSIGN":
                    if (int.TryParse(p[1], out int assigned)) LocalPeerId = assigned;
                    break;

                case "JOIN":
                    if (p.Length >= 4 && int.TryParse(p[1], out int jId) && jId != LocalPeerId)
                    {
                        if (!RemotePlayers.ContainsKey(jId))
                        {
                            Vector3 sp = p[3] == "CT" ? new Vector3(16f, 0.15f, -31f) : new Vector3(16f, 0.15f, 31f);
                            RemotePlayers[jId] = RemotePlayerAvatar.Spawn(jId, p[2], p[3], sp);
                            _hud?.ShowWarningToast($"{p[2]} JOINED ({p[3]})!", new Color(0.35f, 0.90f, 1f), 3f);
                        }
                    }
                    break;

                case "LEAVE":
                    if (int.TryParse(p[1], out int lId) && RemotePlayers.TryGetValue(lId, out RemotePlayerAvatar leaving))
                    {
                        _hud?.ShowWarningToast($"{leaving.playerName} LEFT THE MATCH", new Color(1f, 0.7f, 0.3f), 3f);
                        Destroy(leaving.gameObject);
                        RemotePlayers.Remove(lId);
                    }
                    break;

                case "STATE":
                    if (p.Length >= 11 && int.TryParse(p[1], out int sId) && sId != LocalPeerId)
                    {
                        if (!RemotePlayers.TryGetValue(sId, out RemotePlayerAvatar av))
                        {
                            av = RemotePlayerAvatar.Spawn(sId, $"Player_{sId}", "T", Vector3.zero);
                            RemotePlayers[sId] = av;
                        }
                        float x = ParseF(p[2]);
                        float y = ParseF(p[3]);
                        float z = ParseF(p[4]);
                        float yaw = ParseF(p[5]);
                        bool crouch = p[6] == "1";
                        float hp = ParseF(p[7]);
                        bool alive = p[8] == "1";
                        int.TryParse(p[9], out int k);
                        int.TryParse(p[10], out int d);
                        av.ApplyNetworkState(new Vector3(x, y, z), yaw, crouch, hp, alive, k, d);
                    }
                    break;

                case "SHOOT":
                    if (p.Length >= 6 && int.TryParse(p[1], out int shId) && shId != LocalPeerId)
                    {
                        Vector3 pos = new Vector3(ParseF(p[2]), ParseF(p[3]), ParseF(p[4]));
                        if (int.TryParse(p[5], out int sType))
                        {
                            _audio?.PlaySoundAtPoint((SoundType)sType, pos, 0.7f);
                        }
                    }
                    break;

                case "HIT":
                    if (p.Length >= 7 && int.TryParse(p[2], out int targetId) && targetId == LocalPeerId)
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
                                SendRawToServer($"KILL|{p[1]}|{Sanitize(attackerName)}|{Sanitize(LocalPlayerName)}|{Sanitize(wep)}|{(hs ? 1 : 0)}");
                            }
                        }
                    }
                    break;

                case "KILL":
                    if (p.Length >= 6)
                    {
                        if (int.TryParse(p[1], out int killerId) && killerId == LocalPeerId)
                        {
                            LocalOnlineKills++;
                            _audio?.PlaySound(SoundType.KillChime, 0.8f);
                            GameManager gm = FindFirstObjectByType<GameManager>();
                            gm?.AddMoney(300);
                        }
                        _hud?.AddKillfeedEntry(p[2], p[4], p[5] == "1", p[3]);
                    }
                    break;
            }
        }

        private float ParseF(string s)
        {
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;
        }

        private string Sanitize(string s)
        {
            return string.IsNullOrEmpty(s) ? "Player" : s.Replace("|", "").Replace("\n", "").Replace("\r", "");
        }
    }
}
