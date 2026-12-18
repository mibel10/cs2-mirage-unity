using System;
using System.Collections;
using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        private const float ProtectedReconnectGraceSeconds = 50f;
        private PeerInfo _protectedResumePeer;
        private double _protectedResumeDeadline;
        private string _protectedHostIdentity;
        private bool _protectedTryingResume, _protectedResumeUsed, _protectedWaitingRoundSync;
        private double _protectedRoundSyncDeadline;
        private int _protectedResumeKills, _protectedResumeDeaths;

        public bool IsProtectedReconnectGrace => _protectedResumePeer != null;
        public bool IsProtectedReconnectInProgress => _protectedTryingResume || _protectedWaitingRoundSync;
        internal bool HasRevalidatedRoundReservation => _protectedWaitingRoundSync;

        private void OnProtectedGuestSuspended()
        {
            if (!IsHost || _matchRelay == null || !IsJoined) return;
            int peerId = GetPeerIdByEndpoint(RelayRemoteEndpoint);
            if (peerId < 1 || !_hostPeers.TryGetValue(peerId, out PeerInfo peer)) return;

            _protectedResumePeer = peer;
            _protectedResumeDeadline = Time.realtimeSinceStartupAsDouble + ProtectedReconnectGraceSeconds;
            // PeerInfo has no kill/death counters; preserve zeroed resume stats safely (compile-safe).
            _protectedResumeKills = 0;
            _protectedResumeDeaths = 0;
            IsJoined = false;
            SetRoomPeerConnected(peerId, false);
            lock (_netLock)
            {
                _hostPeers.Remove(peerId);
                _endpointToPeerId.Remove(RelayRemoteEndpoint.ToString());
            }
            if (RemotePlayers.TryGetValue(peerId, out var avatar))
            {
                if (avatar != null) Destroy(avatar.gameObject);
                RemotePlayers.Remove(peerId);
            }
            ResetHostGameplaySync();
            Telemetry.RecordReconnectAttempt();
            Telemetry.RecordSnapshotSent(_lastReconnectSnapshot?.sequence ?? 0);
            SetStatus("Jogador protegido desconectado. A sala está reservada para ele por até 50 s.");
        }

        private void OnProtectedTransportInterrupted()
        {
            if (_protectedTryingResume || _protectedResumeUsed) return;
            if (!IsClient || !IsJoined || _matchRelay == null ||
                string.IsNullOrEmpty(_protectedHostIdentity) || string.IsNullOrEmpty(RoomCode))
            {
                Telemetry.RecordReconnectFailure("protected_resume_unavailable");
                OnRelayMatchFailed("A conexão Relay protegida terminou.");
                return;
            }
            string expectedHost = _protectedHostIdentity;
            string room = RoomCode;
            string name = LocalPlayerName, team = LocalTeam;
            int kills = LocalOnlineKills, deaths = LocalOnlineDeaths;
            IsJoined = false;
            IsConnecting = true;
            _protectedTryingResume = _protectedResumeUsed = true;
            Telemetry.RecordReconnectAttempt();
            SetStatus("Conexão interrompida. Preparando nova validação...");
            StartCoroutine(ReconnectAfterRelayShutdown(_sessionGeneration, room, name, team,
                expectedHost, kills, deaths));
        }

        private IEnumerator ReconnectAfterRelayShutdown(int generation, string room, string name, string team,
            string expectedHost, int kills, int deaths)
        {
            // Let NGO finish shutting down the previous transport before a new StartClient.
            yield return new WaitForSecondsRealtime(1.5f);
            if (generation != _sessionGeneration || !_protectedTryingResume) yield break;
            // Never carry forward the previous session's protected state.
            StartProtectedRelayMatch(false, room, name, team, "", expectedHost, kills, deaths);
        }

        private bool TryAdmitReservedProtectedGuest(string text)
        {
            if (_protectedResumePeer == null || _matchRelay?.IsJoined != true || !IsHost || !text.StartsWith("HELLO|", StringComparison.Ordinal))
                return false;
            if (Time.realtimeSinceStartupAsDouble >= _protectedResumeDeadline)
            {
                TickProtectedResume();
                return true;
            }
            string[] parts = text.Split('|');
            if (parts.Length != 4 || !string.Equals(parts[1], RoomCode, StringComparison.OrdinalIgnoreCase))
            {
                Telemetry.RecordStateValidationFailure("protected_resume_hello_mismatch");
                return true;
            }
            if (!_relayGameplayPeerCapable && CS2Prototype.Core.MirageArenaCatalog.IsLocalArena(CurrentMapId))
            {
                Telemetry.RecordReconnectFailure("protected_resume_map_incompatible");
                SendReliableToEndpoint(RelayRemoteEndpoint,"REJECT|Atualize o Mirage para voltar neste mapa.");
                return true;
            }
            if (_relayGameplayPeerCapable) SendReliableToEndpoint(RelayRemoteEndpoint,"SYNC_CAPS|1");
            // The Unity service only reached IsJoined after validating this exact reserved PUID again.
            PeerInfo reserved = _protectedResumePeer;
            int previousNextPeerId = _nextPeerId;
            _nextPeerId = reserved.peerId;
            if (!AdmitPeer(RelayRemoteEndpoint, reserved.name, reserved.team, "|RESUME1"))
            {
                if (_nextPeerId == reserved.peerId + 1) _nextPeerId = previousNextPeerId;
                _protectedResumePeer = null;
                _protectedResumeDeadline = 0;
                SetRoomPeerConnected(reserved.peerId, false, remove: true);
                _matchRelay.CompleteHostRejoinReservation(admitted: false);
                IsJoined = true;
                Telemetry.RecordReconnectFailure("protected_resume_admit_failed");
                SetStatus("A vaga reservada não pôde ser restaurada. A sala continua aberta por código.");
                return true;
            }
            _protectedResumePeer = null;
            _protectedResumeDeadline = 0;
            _matchRelay.CompleteHostRejoinReservation(admitted: true);
            IsJoined = true;
            Telemetry.RecordReconnectSuccess();
            SetStatus("A conta original voltou e foi revalidada no EAC.");
            return true;
        }

        private void TickProtectedResume()
        {
            if (_protectedWaitingRoundSync && Time.realtimeSinceStartupAsDouble >= _protectedRoundSyncDeadline)
            {
                Telemetry.RecordReconnectFailure("protected_round_sync_timeout");
                OnRelayMatchFailed("A conta foi revalidada, mas o anfitrião não sincronizou a rodada.");
                return;
            }
            if (_protectedResumePeer == null || Time.realtimeSinceStartupAsDouble < _protectedResumeDeadline) return;
            int peerId = _protectedResumePeer.peerId;
            _protectedResumePeer = null;
            _protectedResumeDeadline = 0;
            _matchRelay?.CompleteHostRejoinReservation(admitted: false);
            SetRoomPeerConnected(peerId, false, remove: true);
            if (IsHost) IsJoined = true;
            Telemetry.RecordReconnectFailure("protected_reservation_expired");
            OnPeerLeft?.Invoke(peerId);
            SetStatus("A reserva de reconexão expirou. A sala continua aberta por código.");
        }

        private bool CompleteProtectedResume(string[] welcome)
        {
            if (!_protectedTryingResume) return false;
            _protectedTryingResume = false;
            if (welcome.Length != 6 || welcome[5] != "RESUME1")
            {
                Telemetry.RecordReconnectFailure("protected_resume_not_granted");
                return false; // Same host revalidated, but reservation expired: normal fresh join.
            }
            LocalOnlineKills = _protectedResumeKills;
            LocalOnlineDeaths = _protectedResumeDeaths;
            _protectedResumeKills = _protectedResumeDeaths = 0;
            _protectedWaitingRoundSync = true;
            _protectedRoundSyncDeadline = Time.realtimeSinceStartupAsDouble + 10d;
            Telemetry.RecordReconnectSuccess();
            SetStatus("Reconectado e revalidado. Sincronizando a rodada do anfitrião…");
            return true;
        }

        private void FinishProtectedResumeSync()
        {
            if (!_protectedWaitingRoundSync) return;
            _protectedWaitingRoundSync = false;
            _protectedRoundSyncDeadline = 0;
            Telemetry.RecordReconnectSuccess();
            SetStatus("Reconectado à rodada e revalidado no EAC.");
        }

        private void ResetProtectedResume()
        {
            _protectedResumePeer = null;
            _protectedHostIdentity = null;
            _protectedResumeDeadline = 0;
            _protectedTryingResume = _protectedResumeUsed = _protectedWaitingRoundSync = false;
            _protectedRoundSyncDeadline = 0;
            _protectedResumeKills = _protectedResumeDeaths = 0;
        }
    }
}
