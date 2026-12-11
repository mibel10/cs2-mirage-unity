using System;
using System.Threading.Tasks;
using UnityEngine;
using CS2Prototype.Core;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        private string _pendingPublicRoom;
        private MirageRoomDirectory.Seat _customSeat;
        private bool _customHeartbeatBusy;
        private double _customHeartbeatAt;
        private int _customLastCount = 1;

        // Deliberately no implementation for the protected pool: its transport and verified
        // trust decisions stay in the EAC flow. This API cannot fall back between pools.
        internal bool CreateCustomRoom(string title, bool publicRoom, string player, string team, string map, RoomRules rules = null)
        {
            if (MirageMatchPoolSelection.Current != MirageMatchPool.Open || IsConnecting || IsOnlineActive) return false;
            rules ??= RoomRules.ForPreset(RoomPreset.Competitive, map);
            if (!RoomRules.TryValidate(rules, 10, out var valid, out _)) return false;
            StartOpenRelayMatch(true, "", player, team, valid.map, publicRoom ? MirageRoomDirectory.RoomName(title) : null, rules: valid);
            return true;
        }

        internal async void JoinCustomRoom(MirageRoomDirectory.Room room, string player, string team)
        {
            if (room == null || room.Locked || MirageMatchPoolSelection.Current != MirageMatchPool.Open || IsConnecting || IsOnlineActive)
                return;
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
            var seat = _customSeat;
            _customSeat = null;
            _pendingPublicRoom = null;
            _customHeartbeatBusy = false;
            _customHeartbeatAt = 0d;
            if (seat != null) LeaveRoomObserved(seat);
        }
    }
}
