using System;
using System.Threading.Tasks;
using Unity.Netcode;
using UnityEngine;
using CS2Prototype.Multiplayer;
#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
using CS2Prototype.Network.EacSdk;
#endif

namespace CS2Prototype.Network.UGS.Core
{
    public partial class UgsNetworkGameService
    {
        private const string EacPrefix = "MRP1|";
        private const string EacConnectionKey = "relay-opponent";
        private bool _protectedRelay, _eacHello, _eacVerified, _eacRemoteReady, _eacMapReceived;
        private ulong? _eacRemote;
        private double _eacDeadline;
        private string _eacFailure, _pendingProtectedHello;
        internal event Action<string> ProtectedGamePacket;

        private bool _pendingProtectedCapability;

        internal static UgsNetworkGameService GetMatchRelayService()
        {
            if (Instance != null && Instance.IsAvailable) return Instance;
            if (Instance != null || NetworkManager.Singleton != null) return null;
            var node = new GameObject("Mirage Unity Relay");
            DontDestroyOnLoad(node);
            var manager = node.AddComponent<NetworkManager>();
            var transport = node.AddComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
            manager.NetworkConfig ??= new NetworkConfig();
            manager.NetworkConfig.NetworkTransport = transport;
            manager.NetworkConfig.EnableSceneManagement = false;
            return node.AddComponent<UgsNetworkGameService>();
        }

        internal void SendProtectedGamePacket(string text)
        {
            if (_protectedRelay && IsJoined && _eacFailure == null && _eacRemote.HasValue && text?.Length <= 4096)
                SendToClient(_eacRemote.Value, "MRGAME|" + text);
        }
        private int _relayAttempt;
#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
        private MirageEosProvider _relayEac;
#endif
        private async Task<bool> BeginProtectedRelayAsync(int attempt)
        {
#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
            _relayEac = MirageEacRuntime.Provider as MirageEosProvider;
            if (_relayEac == null || !_relayEac.StartPeerClient())
            {
                AbortRelaySetup(_relayEac?.ClientFailureMessage ?? "Abra a build Windows pelo launcher EAC.");
                return false;
            }
            _relayEac.PeerMessage -= SendEacPayload;
            _relayEac.PeerMessage += SendEacPayload;
            _relayEac.PeerVerified -= OnEacPeerVerified;
            _relayEac.PeerVerified += OnEacPeerVerified;
            SetStatus("Faça login na janela oficial da Epic para continuar.");
            double end = Time.realtimeSinceStartupAsDouble + 90;
            while (attempt == _relayAttempt && !_relayEac.ClientReady
                && string.IsNullOrEmpty(_relayEac.ClientFailureMessage) && Time.realtimeSinceStartupAsDouble < end)
                await Task.Delay(50);
            if (attempt != _relayAttempt) return false;
            if (_relayEac.ClientReady) return true;
            AbortRelaySetup(_relayEac.ClientFailureMessage ?? "O login EAC não terminou a tempo.");
#else
            await Task.CompletedTask;
            AbortRelaySetup("A fila EAC via Relay requer uma build Windows com o SDK oficial.");
#endif
            return false;
        }

        private void AbortRelaySetup(string error)
        {
            bool interrupted = _protectedRelay && _retryableRelayDisconnect;
#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
            interrupted = interrupted && _relayEac?.ClientReady == true && _relayEac.ClientFailureMessage == null;
#endif
            if (_protectedRelay || IsOpenMatchBridge) Disconnect();
            if (interrupted) SafeInvoke(() => ProtectedTransportInterrupted?.Invoke(), "ProtectedTransportInterrupted");
            else FailConnection(error);
        }

        private void ConnectProtectedRemote(ulong id)
        {
#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
            if (networkManager.IsServer && id == networkManager.LocalClientId) return;
            if (!networkManager.IsServer && id != networkManager.LocalClientId) return;
            ulong remote = networkManager.IsServer ? id : NetworkManager.ServerClientId;
            if (_eacRemote.HasValue)
            {
                if (networkManager.IsServer && remote != _eacRemote.Value) networkManager.DisconnectClient(remote);
                return;
            }
            _eacRemote = remote;
            _eacDeadline = Time.realtimeSinceStartupAsDouble + 65;
            string user = _relayEac?.ClientProductUserId;
            string token = _relayEac?.ClientIdentityToken;
            if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(token))
            {
                _eacFailure = "O EOS não forneceu a identidade da sessão.";
                return;
            }
            SendToClient(remote, EacPrefix + "HELLO|" + user + "|" + token);
            SetStatus("Validando o outro jogador no Easy Anti-Cheat…");
#endif
        }

        private bool HandleProtectedFrame(ulong sender, string message)
        {
            if (!message.StartsWith(EacPrefix, StringComparison.Ordinal)) return false;
#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
            if (_eacRemote != sender || _eacFailure != null) return true;
            if (message.Length > 4300)
            {
                _eacFailure = "Mensagem EAC acima do limite.";
                return true;
            }
            string[] parts = message.Split('|');
            if (parts.Length < 2)
            {
                _eacFailure = "Sequência EAC inválida.";
                return true;
            }
            switch (parts[1])
            {
                case "HELLO" when parts.Length == 4 && !_eacHello:
                    _eacHello = _relayEac.RegisterRelayPeer(EacConnectionKey, parts[2], parts[3]);
                    if (!_eacHello) _eacFailure = "Identidade EOS do outro jogador recusada.";
                    else _claimedRelayProductUser = parts[2];
                    break;
                case "DATA" when parts.Length == 3 && _eacHello && parts[2].Length <= 684:
                    try
                    {
                        if (!_relayEac.ReceiveRelayPeer(EacConnectionKey, Convert.FromBase64String(parts[2])))
                            _eacFailure = "O EAC não aceitou a mensagem do outro jogador.";
                    }
                    catch (FormatException) { _eacFailure = "Mensagem EAC inválida."; }
                    break;
                case "READY" when parts.Length == 2 && _eacHello && !_eacRemoteReady:
                    _eacRemoteReady = true;
                    break;
                case "MAP" when parts.Length == 3 && !networkManager.IsServer
                    && _eacHello && _eacRemoteReady && parts[2].Length <= 48 && !string.IsNullOrWhiteSpace(parts[2]):
                    CurrentMapId = parts[2];
                    _eacMapReceived = true;
                    break;
                default:
                    _eacFailure = "Sequência EAC inválida.";
                    break;
            }
#endif
            return true;
        }

#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
        private void SendEacPayload(string key, byte[] payload)
        {
            if (key == EacConnectionKey && _eacRemote.HasValue && _eacFailure == null)
                SendToClient(_eacRemote.Value, EacPrefix + "DATA|" + Convert.ToBase64String(payload));
        }

        private void OnEacPeerVerified(string key, bool verified)
        {
            if (key != EacConnectionKey || !_eacRemote.HasValue) return;
            if (!verified)
            {
                _eacFailure = "Easy Anti-Cheat recusou ou removeu o outro jogador.";
                return;
            }
            if (!AcceptRevalidatedPeer())
            {
                _eacFailure = "A conta protegida apresentada não corresponde à reserva da sala.";
                return;
            }
            _eacVerified = true;
            SendToClient(_eacRemote.Value, EacPrefix + "READY");
            if (networkManager.IsServer)
                SendToClient(_eacRemote.Value, EacPrefix + "MAP|" + Sanitize(CurrentMapId));
        }
#endif

        private void Update()
        {
#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
            if (!_protectedRelay || _relayEac == null) return;
            if (_relayEac.ClientFailureMessage != null)
                _eacFailure = _relayEac.ClientFailureMessage;
            else if (_eacRemote.HasValue && !_relayEac.ClientReady)
                _eacFailure = "A proteção local da sala foi interrompida.";
            if (!IsJoined && _eacRemote.HasValue && Time.realtimeSinceStartupAsDouble >= _eacDeadline)
                _eacFailure = "O Easy Anti-Cheat não validou a sala a tempo.";
            if (_eacFailure != null)
            {
                if (!TryRejectProtectedRejoinCandidate()) AbortRelaySetup(_eacFailure);
                return;
            }
            // Never enter from just a remote READY message; require the local native SDK callback too.
            if (IsJoined || !MirageRelayAdmission.CanEnter(_eacRemote.HasValue, _relayEac.ClientReady,
                _eacVerified, _eacRemoteReady, networkManager.IsServer || _eacMapReceived, _eacFailure != null)) return;
            IsJoined = true;
            IsConnecting = false;
            ulong remote = _eacRemote.Value;
            int peerId = networkManager.IsServer ? 2 : 1;
            LocalPeerId = networkManager.IsServer ? 1 : 2;
            _clientIdToPeerId[remote] = peerId;
            _peerIdToClientId[peerId] = remote;
            SetStatus("Sala Relay validada pelo Easy Anti-Cheat.");
            // Isolate each invoke so a throwing subscriber cannot lose the pending capability/hello flush.
            SafeInvoke(() => OnClientJoined?.Invoke(), "OnClientJoined");
            if (_pendingProtectedCapability)
            {
                _pendingProtectedCapability=false;
                SafeInvoke(() => ProtectedGamePacket?.Invoke("SYNC_CAPS|1"), "ProtectedGamePacket");
            }
            if (_pendingProtectedHello != null)
            {
                string hello = _pendingProtectedHello;
                _pendingProtectedHello = null;
                SafeInvoke(() => ProtectedGamePacket?.Invoke(hello), "ProtectedGamePacket");
            }
#endif
        }

        private void CloseProtectedRelay()
        {
#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
            if (_relayEac != null)
            {
                _relayEac.PeerMessage -= SendEacPayload;
                _relayEac.PeerVerified -= OnEacPeerVerified;
                _relayEac.StopClient();
                _relayEac = null;
            }
#endif
            _protectedRelay = _eacHello = _eacVerified = _eacRemoteReady = _eacMapReceived = false;
            _eacRemote = null;
            _eacFailure = _pendingProtectedHello = null;
            _pendingProtectedCapability=false;
            _eacDeadline = 0;
            ClearProtectionReconnectState();
        }
    }
}
