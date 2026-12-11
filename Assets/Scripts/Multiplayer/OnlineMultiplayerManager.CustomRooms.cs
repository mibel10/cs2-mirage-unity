using System;
using System.Threading.Tasks;
using UnityEngine;
using CS2Prototype.Core;
using CS2Prototype.Network.UGS.Sessions;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        private string _pendingPublicRoom;
        private MirageRoomDirectory.Seat _customSeat;
        private bool _customHeartbeatBusy;
        private double _customHeartbeatAt;
        private int _customLastCount = 1;
        // Party (130): service bound by PartyLobbyPanelController / CreateCustomRoomForParty.
        // Deliberately kept across Disconnect (CloseCustomRoom only clears the follow target),
        // so the host tick can publish the room code as soon as the relay room is joined.
        private UgsPartyService _boundPartyService;

        // Deliberately no implementation for the protected pool: its transport and verified
        // trust decisions stay in the EAC flow. This API cannot fall back between pools.
        internal bool CreateCustomRoom(string title, bool publicRoom, string player, string team, string map, RoomRules rules = null)
        {
            if (MirageMatchPoolSelection.Current != MirageMatchPool.Open || IsConnecting || IsOnlineActive) return false;
            CancelPendingSpectatorIntent();
            rules ??= RoomRules.ForPreset(RoomPreset.Competitive, map);
            if (!RoomRules.TryValidate(rules, 10, out var valid, out _)) return false;
            StartOpenRelayMatch(true, "", player, team, valid.map, publicRoom ? MirageRoomDirectory.RoomName(title) : null, rules: valid);
            return true;
        }

        internal async void JoinCustomRoom(MirageRoomDirectory.Room room, string player, string team)
        {
            if (room == null || room.Locked || MirageMatchPoolSelection.Current != MirageMatchPool.Open || IsConnecting || IsOnlineActive)
                return;
            CancelPendingSpectatorIntent();
            IsConnecting = true;
            int generation = _sessionGeneration;
            SetStatus("Reservando lugar na sala pública…");
            try
            {
                var seat = await MirageRoomDirectory.Join(room.Id);
                if (this == null || generation != _sessionGeneration || !IsConnecting ||
                    MirageMatchPoolSelection.Current != MirageMatchPool.Open)
                {
                    LeaveRoomObserved(seat);
                    return;
                }
                _reconnectAttempts = 0;
                StartOpenRelayMatch(false, seat.RelayCode, player, team, room.Map, roomSeat: seat, previewHash: room.RulesHash);
            }
            catch (Exception)
            {
                if (this == null || generation != _sessionGeneration) return;
                IsConnecting = false;
                ConnectionError("A sala fechou, lotou ou o serviço de salas não respondeu. Atualize o catálogo e tente de novo.");
            }
        }

        // Friend spectator (126): join a directory room only to watch. The pending intent is
        // registered BEFORE StartOpenRelayMatch (whose Disconnect deliberately keeps it, see
        // ResetRoomAuthority); admission still happens as a provisional actor, then the host
        // converts it with SPECTATE_REQ and frees the CT/T slot. A directory room that is
        // Locked/full cannot be joined at the Lobby layer either (MirageRoomDirectory).
        internal async void JoinCustomRoomAsSpectator(MirageRoomDirectory.Room room, string player,
            string preferredTeam = "CT", float delaySeconds = 0f)
        {
            if (room == null || room.Locked || MirageMatchPoolSelection.Current != MirageMatchPool.Open || IsConnecting || IsOnlineActive || IsHost)
                return;
            IsConnecting = true;
            int generation = _sessionGeneration;
            SetStatus("Reservando lugar de espectador na sala pública…");
            try
            {
                var seat = await MirageRoomDirectory.Join(room.Id);
                if (this == null || generation != _sessionGeneration || !IsConnecting ||
                    MirageMatchPoolSelection.Current != MirageMatchPool.Open)
                {
                    LeaveRoomObserved(seat);
                    return;
                }
                _reconnectAttempts = 0;
                if (RequestSpectatorMode(true, preferredTeam, delaySeconds))
                    SetStatus("Entrando como espectador… o anfitrião confirma a vaga.");
                StartOpenRelayMatch(false, seat.RelayCode, player, preferredTeam == "T" ? "T" : "CT", room.Map, roomSeat: seat, previewHash: room.RulesHash);
            }
            catch (Exception)
            {
                CancelPendingSpectatorIntent();
                if (this == null || generation != _sessionGeneration) return;
                IsConnecting = false;
                ConnectionError("A sala fechou, lotou ou o serviço de salas não respondeu. Atualize o catálogo e tente de novo.");
            }
        }

        // Friend spectator (126) by friend code (AB-XXXXXX). Map is the same "mirage"
        // placeholder JoinByCodeAsync uses; ROOM_RULES corrects it after admission.
        internal bool JoinByCodeAsSpectator(string inviteCode, string player, string preferredTeam = "CT", float delaySeconds = 0f)
        {
            if (IsConnecting || IsOnlineActive || IsHost) return false;
            if (MirageMatchPoolSelection.Current != MirageMatchPool.Open)
            {
                ConnectionError("Espectador só está disponível no pool aberto. Abra o modo aberto pelo launcher.");
                return false;
            }
            if (!TryParseInviteCode(inviteCode, out _, out string relayCode))
            {
                ConnectionError("Convite aberto inválido. Peça o novo código AB-XXXXXX ao anfitrião.");
                return false;
            }
            if (!RequestSpectatorMode(true, preferredTeam, delaySeconds)) return false;
            _reconnectAttempts = 0;
            StartOpenRelayMatch(false, relayCode, player, preferredTeam == "T" ? "T" : "CT", "mirage");
            return true;
        }

        private async void PublishPublicRoom(string title, string relayCode)
        {
            int generation = _sessionGeneration;
            SetStatus("Publicando sala no catálogo da internet…");
            try
            {
                var seat = await MirageRoomDirectory.Publish(title, _roomRules, relayCode, _matchRelay.MatchAllocationId);
                if (this == null || generation != _sessionGeneration || MirageMatchPoolSelection.Current != MirageMatchPool.Open)
                {
                    LeaveRoomObserved(seat);
                    return;
                }
                _customSeat = seat;
                _customLastCount = 1;
                _customHeartbeatAt = Time.realtimeSinceStartupAsDouble + 12d;
                FinishOpenRelayRoom(relayCode);
            }
            catch (Exception)
            {
                if (this != null && generation == _sessionGeneration)
                    OnOpenRelayFailed("Não deu para publicar no Unity Lobby. Confira a conexão ou crie uma sala só por convite.");
            }
        }

        private async void TickCustomRoom()
        {
            PublishPartyFollowTargetIfNeeded();
            var seat = _customSeat;
            double now = Time.realtimeSinceStartupAsDouble;
            if (!IsHost || seat?.Owner != true || _customHeartbeatBusy || now < _customHeartbeatAt) return;
            _customHeartbeatBusy = true;
            _customHeartbeatAt = now + 12d;
            int count;
            lock (_netLock) count = _hostPeers.Count + 1;
            int generation = _sessionGeneration;
            try
            {
                await MirageRoomDirectory.Maintain(seat, count, _roomRules?.Copy());
                if (this != null && generation == _sessionGeneration) _customLastCount = count;
            }
            catch (Exception)
            {
                if (this != null && generation == _sessionGeneration)
                    SetStatus("Não foi possível atualizar o catálogo da sala. O convite Relay continua disponível.");
            }
            finally
            {
                if (this != null && generation == _sessionGeneration) _customHeartbeatBusy = false;
            }
        }

        private static void LeaveRoomObserved(MirageRoomDirectory.Seat seat)
        {
            try
            {
                MirageRoomDirectory.Leave(seat)?.ContinueWith(
                    t => { _ = t.Exception; },
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
            }
            catch (Exception) { }
        }

        private void CloseCustomRoom()
        {
            // The captain left the room: members must not follow a dead relay code.
            // Leaving the *party* never calls this and never touches the room (130).
            ClearPartyFollowTarget();
            var seat = _customSeat;
            _customSeat = null;
            _pendingPublicRoom = null;
            _customHeartbeatBusy = false;
            _customHeartbeatAt = 0d;
            if (seat != null) LeaveRoomObserved(seat);
        }

        // ---- Party of 2-5 with captain (130) ----
        // No new backend: the captain creates an ordinary open custom room (map/mode from the
        // party selection) and this manager publishes its relay code / directory room id into
        // the existing UgsPartyService follow fields. Members follow with the code or, for
        // public rooms, by re-querying the existing MirageRoomDirectory. Cross-device party
        // sync itself stays with the existing UGS party/lobby layer (out of scope here).

        internal void BindPartyService(UgsPartyService party)
        {
            _boundPartyService = party;
        }

        internal bool CreateCustomRoomForParty(string title, bool publicRoom, UgsPartyService party)
        {
            if (party == null || !party.HasParty || !party.IsLeader) return false;
            if (MirageMatchPoolSelection.Current != MirageMatchPool.Open || IsConnecting || IsOnlineActive) return false;
            UgsPartyState state = party.GetPartyState();
            int members = state.Members != null ? state.Members.Count : 0;
            if (members < UgsPartyService.MinMembers || members > UgsPartyService.PartyHardMaxMembers)
            {
                SetStatus($"A party precisa de {UgsPartyService.MinMembers}–{UgsPartyService.PartyHardMaxMembers} membros para criar a sala.");
                return false;
            }
            string map = RoomRules.ValidMapId(state.SelectedMapId) ? state.SelectedMapId : "mirage";
            RoomPreset preset = Enum.TryParse<RoomPreset>(state.SelectedMode, true, out var parsed) &&
                Enum.IsDefined(typeof(RoomPreset), parsed) ? parsed : RoomPreset.Competitive;
            var rules = RoomRules.ForPreset(preset, map);
            if (members > rules.Capacity)
            {
                SetStatus($"O modo {preset} comporta {rules.Capacity} jogadores; a party tem {members}. Escolha Competitivo ou Casual.");
                return false;
            }
            BindPartyService(party);
            party.TrySetCaptainFollowRoom(null, null, map, preset.ToString());
            return CreateCustomRoom(title, publicRoom, LocalPlayerName, LocalTeam, map, rules);
        }

        // Member side: join the captain's room (relay code first, directory room id fallback).
        internal void FollowPartyCaptain()
        {
            var party = _boundPartyService;
            if (party == null || !party.HasParty || party.IsLeader || IsConnecting || IsOnlineActive) return;
            if (MirageMatchPoolSelection.Current != MirageMatchPool.Open)
            {
                SetStatus("Seguir o capitão só está disponível no pool aberto.");
                return;
            }
            UgsPartyState state = party.GetPartyState();
            if (!string.IsNullOrEmpty(state.FollowRelayCode))
            {
                CancelPendingSpectatorIntent();
                _reconnectAttempts = 0;
                SetStatus("Seguindo o capitão para a sala dele…");
                JoinByCodeAsync(OpenInvitePrefix + state.FollowRelayCode, LocalPlayerName, LocalTeam);
                return;
            }
            if (!string.IsNullOrEmpty(state.FollowRoomId))
            {
                FollowPartyCaptainByDirectory(state.FollowRoomId);
                return;
            }
            SetStatus("O capitão ainda não entrou numa sala. Aguarde ele criar a sala da party.");
        }

        private async void FollowPartyCaptainByDirectory(string roomId)
        {
            int generation = _sessionGeneration;
            SetStatus("Procurando a sala do capitão no catálogo…");
            try
            {
                var page = await MirageRoomDirectory.Query(null);
                if (this == null || generation != _sessionGeneration || IsConnecting || IsOnlineActive) return;
                MirageRoomDirectory.Room captainRoom = null;
                if (page != null)
                    foreach (var room in page.Rooms)
                        if (room != null && room.Id == roomId && !room.Locked) { captainRoom = room; break; }
                if (captainRoom == null)
                {
                    SetStatus("A sala do capitão fechou, lotou ou saiu do catálogo.");
                    return;
                }
                JoinCustomRoom(captainRoom, LocalPlayerName, LocalTeam);
            }
            catch (Exception)
            {
                if (this != null && generation == _sessionGeneration)
                    SetStatus("Não foi possível procurar a sala do capitão. Tente de novo.");
            }
        }

        private void PublishPartyFollowTargetIfNeeded()
        {
            var party = _boundPartyService;
            if (party == null || !party.HasParty || !party.IsLeader || !IsHost || !IsJoined) return;
            if (string.IsNullOrEmpty(RoomCode)) return;
            string roomId = _customSeat?.Id ?? "";
            // Cheap locked string reads first: this runs every Update via TickCustomRoom.
            if (party.FollowRelayCode == RoomCode && party.FollowRoomId == roomId) return;
            UgsPartyState state = party.GetPartyState();
            party.TrySetCaptainFollowRoom(RoomCode, roomId, CurrentMapId,
                _roomRules != null ? _roomRules.preset.ToString() : state.SelectedMode);
        }

        private void ClearPartyFollowTarget()
        {
            var party = _boundPartyService;
            if (party != null && party.HasParty && party.IsLeader)
                party.TrySetCaptainFollowRoom(null, null, null, null);
        }
    }
}
