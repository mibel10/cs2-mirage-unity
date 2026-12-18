using System;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;
using CS2Prototype.Core;
using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        // These credentials never leave the DTLS match channel for which they
        // were issued. No identities, balances or ammo claims come from HELLO.
        private const string OpenTicketCapability = "OPEN2";
        private const string OpenResumedCapability = "OPEN2R";
        private const double OpenReservationSeconds = 20d;
        private const double OpenRoundSyncTimeout = 10d;

        private sealed class OpenGuestTicket
        {
            internal string Value;
            internal int PeerId, Kills, Deaths;
            internal int SnapshotSequence;
            internal string MapId;
            internal string RoomSession;
        }

        private sealed class OpenResumeReservation
        {
            internal PeerInfo Peer;
            internal double Deadline;
            internal int Round, Ct, T, MatchEpoch, RulesRevision;
            internal string RoomSession;
            internal string MapId;
            internal GameManager.LocalRoundPhase Phase;
        }

        private readonly Dictionary<int,string> _openLiveTickets = new Dictionary<int,string>();
        private readonly Dictionary<string,OpenResumeReservation> _openReservations =
            new Dictionary<string,OpenResumeReservation>(StringComparer.Ordinal);
        private OpenGuestTicket _openGuestTicket, _openRetryTicket, _openPresentedTicket;
        private double _openRoundSyncDeadline;
        private int _openMatchEpoch;
        internal bool HoldsOpenClientForReconnect => _openRetryTicket != null || _openPresentedTicket != null || _openRoundSyncDeadline > 0d;
        internal bool HasVerifiedOpenRoundReservation => _openRoundSyncDeadline > 0d;

        internal static bool IsOpenTicket(string candidate)
        {
            if (candidate == null || candidate.Length != 64) return false;
            foreach (char c in candidate)
                if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f')) return false;
            return true;
        }

        private static string NewOpenTicket()
        {
            byte[] random = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(random);
            const string hex = "0123456789abcdef";
            char[] text = new char[64];
            for (int i = 0; i < random.Length; i++)
            {
                text[i * 2] = hex[random[i] >> 4];
                text[i * 2 + 1] = hex[random[i] & 15];
            }
            return new string(text);
        }

        private string IssueOpenTicket(int peerId, bool resumed)
        {
            string ticket = NewOpenTicket();
            _openLiveTickets[peerId] = ticket;
            return "|" + (resumed ? OpenResumedCapability : OpenTicketCapability) + "|" + ticket;
        }

        private bool ReserveOpenPeer(PeerInfo peer)
        {
            if (!_openLiveTickets.Remove(peer.peerId, out var credential) || peer.openResumeUsed)
                return false;
            var game = FindFirstObjectByType<GameManager>();
            if (game == null || !game.IsOnlineMatch || game.RoundNumber <= 0 ||
                !(HasRoomRuntime ? OpenRoomRoundInProgress() : game.CurrentRoundPhase is GameManager.LocalRoundPhase.Live or GameManager.LocalRoundPhase.BuyFreeze))
            {
                Telemetry.RecordStateValidationFailure("open_reconnect_reserve_state");
                return false;
            }
            _openReservations[credential] = new OpenResumeReservation
            {
                Peer = peer, Deadline = Time.realtimeSinceStartupAsDouble + OpenReservationSeconds,
                Round = game.RoundNumber, Ct = game.CtScore, T = game.TScore, Phase = game.CurrentRoundPhase,
                RoomSession = HasRoomRuntime ? _roomSession : null, MapId = CurrentMapId,
                MatchEpoch = _openMatchEpoch, RulesRevision = _rulesRevision
            };
            // Keep the authoritative roster identity reserved but remove the
            // disconnected object from play. Do not freeze the open match.
            if (RemotePlayers.TryGetValue(peer.peerId, out var avatar) && avatar != null)
                avatar.gameObject.SetActive(false);
            game.DropOnlineC4ForSuspendedPeer(this, peer.peerId);
            Telemetry.RecordReconnectAttempt();
            return true;
        }

        private bool TryResumeOpenGuest(IPEndPoint sender, string credential)
        {
            if (!IsOpenTicket(credential))
            {
                Telemetry.RecordStateValidationFailure("open_reconnect_ticket_format");
                SendReliableToEndpoint(sender, "REJECT|A reserva de reconexão não está mais disponível. Entre novamente.");
                return false;
            }
            if (!_openReservations.TryGetValue(credential, out var reserved))
            {
                Telemetry.RecordReconnectFailure("open_reservation_missing");
                SendReliableToEndpoint(sender, "REJECT|A reserva de reconexão não está mais disponível. Entre novamente.");
                return false;
            }
            _openReservations.Remove(credential);

            var game = FindFirstObjectByType<GameManager>();
            bool hasGame = game != null && game.IsOnlineMatch;
            _roomActors.TryGetValue(reserved.Peer.peerId, out var actor);
            bool room = reserved.RoomSession != null;
            double now = Time.realtimeSinceStartupAsDouble;
            bool sameMap = string.IsNullOrEmpty(reserved.MapId) || string.Equals(reserved.MapId, CurrentMapId, StringComparison.OrdinalIgnoreCase);
            bool valid = sameMap && hasGame && (room
                ? OpenRoomResumeWindow(now, reserved.Deadline, reserved.RoomSession == _roomSession && HasRoomRuntime,
                    reserved.MatchEpoch == _openMatchEpoch && reserved.RulesRevision == _rulesRevision,
                    OpenRoomRoundInProgress(), reserved.Round, game.RoundNumber, actor != null && !actor.State.connected)
                : !HasRoomRuntime && now < reserved.Deadline && reserved.Round == game.RoundNumber &&
                    reserved.Ct == game.CtScore && reserved.T == game.TScore && reserved.Phase == game.CurrentRoundPhase);
            if (!valid)
            {
                Telemetry.RecordReconnectFailure("open_reservation_invalid");
                SetRoomPeerConnected(reserved.Peer.peerId, false, remove: true);
                SendReliableToEndpoint(sender, "REJECT|A rodada mudou durante a reconexão. Entre novamente.");
                return false;
            }

            if (room)
            {
                reserved.Peer.team = actor.State.team;
                if (actor.State.round != game.RoundNumber)
                {
                    actor.State.round = game.RoundNumber;
                    actor.State.health = 0f;
                }
            }
            // Bound repeated holding by the same admitted peer.
            reserved.Peer.openResumeUsed = true;
            if (!AdmitPeer(sender, reserved.Peer.name, reserved.Peer.team, openTicket: true, reservedOpenPeer: reserved.Peer))
            {
                Telemetry.RecordReconnectFailure("open_admit_failed");
                SetRoomPeerConnected(reserved.Peer.peerId, false, remove: true);
                return false;
            }
            Telemetry.RecordReconnectSuccess();
            return true;
        }

        private bool OpenRoomRoundInProgress() => _roomMatch != null &&
            _roomMatch.phase is RoomMatchPhase.Freeze or RoomMatchPhase.Live or RoomMatchPhase.PostRound;

        internal static bool OpenRoomResumeWindow(double now, double until, bool sameRoom, bool sameMatch,
            bool playingRound, int beforeRound, int round, bool reservedActor) =>
            now < until && sameRoom && sameMatch && playingRound && reservedActor &&
            beforeRound > 0 && round >= beforeRound && round - beforeRound <= 1;

        private void TryFinishOpenRoomResume()
        {
            if (_openRoundSyncDeadline <= 0 || !_roomGameplayReady || _roomMatch == null ||
                !_roomViews.TryGetValue(LocalPeerId, out var local) || !local.connected || !local.loaded ||
                local.round != _roomMatch.round) return;
            FinishOpenResumeRoundSync();
        }

        private bool ReadOpenWelcome(string[] fields)
        {
            if (_sessionPool != MirageMatchPool.Open || _matchRelay?.IsOpenMatchBridge != true) return false;
            bool markedResume = fields.Length == 7 && fields[5] == OpenResumedCapability;
            bool revalidated = markedResume && IsOpenTicket(fields[6]) && _openPresentedTicket != null &&
                _openPresentedTicket.PeerId == LocalPeerId &&
                (string.IsNullOrEmpty(_openPresentedTicket.MapId) || string.Equals(_openPresentedTicket.MapId, CurrentMapId, StringComparison.OrdinalIgnoreCase));
            if (fields.Length == 7 && (fields[5] == OpenTicketCapability || revalidated) && IsOpenTicket(fields[6]))
            {
                _openGuestTicket = new OpenGuestTicket
                {
                    Value = fields[6],
                    PeerId = LocalPeerId,
                    Kills = revalidated ? _openPresentedTicket.Kills : 0,
                    Deaths = revalidated ? _openPresentedTicket.Deaths : 0,
                    SnapshotSequence = revalidated ? _openPresentedTicket.SnapshotSequence : 0,
                    MapId = CurrentMapId,
                    RoomSession = _roomSession
                };
            }
            if (revalidated)
            {
                LocalOnlineKills = _openPresentedTicket.Kills;
                LocalOnlineDeaths = _openPresentedTicket.Deaths;
                _openRoundSyncDeadline = Time.realtimeSinceStartupAsDouble + OpenRoundSyncTimeout;
                Telemetry.RecordReconnectSuccess();
                SetStatus("Conexão restaurada. Aguardando sincronização da rodada.");
            }
            else if (markedResume)
            {
                Telemetry.RecordReconnectFailure("open_resume_not_revalidated");
            }
            _openPresentedTicket = null;
            return revalidated;
        }

        private void TickOpenReservations(double now)
        {
            if (IsHost && _openReservations.Count > 0)
            {
                List<string> expired = null;
                foreach (var pair in _openReservations)
                    if (pair.Value.Deadline <= now) (expired ??= new List<string>()).Add(pair.Key);
                if (expired != null)
                    foreach (string key in expired)
                        if (_openReservations.Remove(key, out var reservation))
                        {
                            Telemetry.RecordReconnectFailure("open_reservation_expired");
                            SetRoomPeerConnected(reservation.Peer.peerId, false, remove: true);
                        }
            }
            if (_openRoundSyncDeadline > 0d && _openRoundSyncDeadline <= now)
            {
                Telemetry.RecordReconnectFailure("open_round_sync_timeout");
                Disconnect();
                ConnectionError("O anfitrião não sincronizou a rodada após a reconexão.");
            }
        }

        private void FinishOpenResumeRoundSync()
        {
            if (_openRoundSyncDeadline <= 0d) return;
            _openRoundSyncDeadline = 0d;
            Telemetry.RecordReconnectSuccess();
            SetStatus("Reconectado à rodada na sala aberta.");
        }

        private void ClearOpenReservations()
        {
            _openLiveTickets.Clear();
            _openReservations.Clear();
            _openGuestTicket = _openRetryTicket = _openPresentedTicket = null;
            _openRoundSyncDeadline = 0d;
        }
    }
}
