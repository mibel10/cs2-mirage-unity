using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using CS2Prototype.Network.UGS.Core;
using UnityEngine;
#if UNITY_SERVICES_MULTIPLAYER && UNITY_SERVICES_AUTHENTICATION
using Unity.Services.Authentication;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
#endif

namespace CS2Prototype.Multiplayer
{
    // Lobby is only the directory/seat book. The existing DTLS Relay bridge owns gameplay.
    internal static class MirageRoomDirectory
    {
        internal const int Capacity = 10;
        private const string Family = "mirage-open-room-v1";
        internal const string Unavailable = "O catálogo precisa do Unity Lobby e de autenticação neste ambiente.";
        private static string Build => Application.version ?? "";
        internal sealed class Seat
        {
            internal string Id, RelayCode, Player;
            internal bool Owner;
        }
        internal sealed class Room
        {
            internal string Id, Name, Map;
            internal int Players, MaxPlayers;
            internal bool Locked;
        }
        internal sealed class Page
        {
            internal readonly List<Room> Rooms = new List<Room>();
            internal string Next;
        }

        internal static string RoomName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "Sala do Mirage";
            value = value.Trim();
            if (value.Length > 32) value = value.Substring(0, 32);
            var chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (char.IsControl(chars[i]) || char.IsSurrogate(chars[i]) || char.GetUnicodeCategory(chars[i]) == UnicodeCategory.Format)
                    chars[i] = ' ';
            value = new string(chars).Trim();
            return value.Length == 0 ? "Sala do Mirage" : value;
        }

#if UNITY_SERVICES_MULTIPLAYER && UNITY_SERVICES_AUTHENTICATION
        private static Task _authentication;
        private static async Task Authenticate()
        {
            if (!await UgsBootstrap.InitializeAsync())
                throw new InvalidOperationException(Unavailable);
            var auth = AuthenticationService.Instance;
            if (auth.IsSignedIn) return;
            if (_authentication == null || _authentication.IsCompleted)
                _authentication = auth.SignInAnonymouslyAsync();
            await _authentication;
            if (!auth.IsSignedIn) throw new InvalidOperationException(Unavailable);
        }

        private static DataObject Public(string value, DataObject.IndexOptions index = default) =>
            new DataObject(DataObject.VisibilityOptions.Public, value, index);

        private static string Data(Lobby lobby, string key) =>
            lobby?.Data != null && lobby.Data.TryGetValue(key, out DataObject item) ? item?.Value : null;

        internal static async Task<Page> Query(string token)
        {
            await Authenticate();
            QueryResponse result = await LobbyService.Instance.QueryLobbiesAsync(new QueryLobbiesOptions
            {
                Count = 6, ContinuationToken = token,
                Filters = new List<QueryFilter>
                {
                    new QueryFilter(QueryFilter.FieldOptions.S1, Family, QueryFilter.OpOptions.EQ),
                    new QueryFilter(QueryFilter.FieldOptions.S2, Build, QueryFilter.OpOptions.EQ),
                }
            });
            var page = new Page { Next = result?.ContinuationToken };
            if (result?.Results == null) return page;
            foreach (Lobby lobby in result.Results)
            {
                if (string.IsNullOrEmpty(lobby?.Id) || lobby.IsPrivate || Data(lobby, "family") != Family || Data(lobby, "build") != Build)
                    continue;
                if (!int.TryParse(Data(lobby, "connected"), NumberStyles.None, CultureInfo.InvariantCulture, out int connected))
                    connected = 1;
                int count = Math.Max(Math.Clamp(connected, 1, Capacity), lobby.Players?.Count ?? 1);
                int maximum = Math.Clamp(lobby.MaxPlayers, 2, Capacity);
                page.Rooms.Add(new Room { Id = lobby.Id, Name = RoomName(lobby.Name), Map = Data(lobby, "map") ?? "",
                    Players = Math.Min(count, maximum), MaxPlayers = maximum,
                    Locked = lobby.IsLocked || lobby.HasPassword || lobby.AvailableSlots <= 0 || count >= maximum });
            }
            return page;
        }

        internal static async Task<Seat> Publish(string room, string map, string code)
        {
            await Authenticate();
            Lobby lobby = await LobbyService.Instance.CreateLobbyAsync(RoomName(room), Capacity,
                new CreateLobbyOptions
                {
                    IsPrivate = false,
                    Data = new Dictionary<string, DataObject>
                    {
                        { "family", Public(Family, DataObject.IndexOptions.S1) },
                        { "build", Public(Build, DataObject.IndexOptions.S2) },
                        { "map", Public(map) },
                        { "connected", Public("1") },
                        { "relay", new DataObject(DataObject.VisibilityOptions.Member, code) },
                    }
                });
            if (string.IsNullOrEmpty(lobby?.Id)) throw new InvalidOperationException("A sala não foi criada.");
            return new Seat { Id = lobby.Id, Player = AuthenticationService.Instance.PlayerId, RelayCode = code, Owner = true };
        }

        internal static async Task<Seat> Join(string lobbyId)
        {
            await Authenticate();
            Lobby lobby = await LobbyService.Instance.JoinLobbyByIdAsync(lobbyId);
            var seat = new Seat { Id = lobby?.Id, Player = AuthenticationService.Instance.PlayerId,
                RelayCode = Data(lobby, "relay"), Owner = false };
            if (string.IsNullOrEmpty(seat.Id) || lobby.IsPrivate || lobby.HasPassword ||
                Data(lobby, "family") != Family || Data(lobby, "build") != Build ||
                !OnlineMultiplayerManager.TryParseInviteCode("AB-" + seat.RelayCode, out _, out _))
            {
                await Leave(seat);
                throw new InvalidOperationException("Sala indisponível ou incompatível.");
            }
            return seat;
        }

        internal static async Task Maintain(Seat seat, int connected, bool update)
        {
            var lobby = LobbyService.Instance;
            if (update)
                await lobby.UpdateLobbyAsync(seat.Id, new UpdateLobbyOptions
                {
                    IsLocked = connected >= Capacity,
                    Data = new Dictionary<string, DataObject>
                    {
                        { "connected", Public(Math.Clamp(connected, 1, Capacity).ToString(CultureInfo.InvariantCulture)) },
                    }
                });
            await lobby.SendHeartbeatPingAsync(seat.Id);
        }

        internal static async Task Leave(Seat seat)
        {
            if (string.IsNullOrEmpty(seat?.Id)) return;
            try
            {
                if (seat.Owner) await LobbyService.Instance.DeleteLobbyAsync(seat.Id);
                else if (!string.IsNullOrEmpty(seat.Player)) await LobbyService.Instance.RemovePlayerAsync(seat.Id, seat.Player);
            }
            catch (Exception)
            {
                // Failed cleanup is bounded by Unity lobby inactivity and Relay shutdown.
            }
        }
#else
        internal static Task<Page> Query(string token) => Task.FromException<Page>(new InvalidOperationException(Unavailable));
        internal static Task<Seat> Publish(string room, string map, string code) => Task.FromException<Seat>(new InvalidOperationException(Unavailable));
        internal static Task<Seat> Join(string lobbyId) => Task.FromException<Seat>(new InvalidOperationException(Unavailable));
        internal static Task Maintain(Seat seat, int connected, bool update) => Task.CompletedTask;
        internal static Task Leave(Seat seat) => Task.CompletedTask;
#endif
    }
}
