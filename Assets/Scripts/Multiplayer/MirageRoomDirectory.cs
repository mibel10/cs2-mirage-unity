using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using CS2Prototype.Network.UGS.Core;
using CS2Prototype.Core;
using CS2Prototype.Network.UGS.Auth;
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
        private const string Family = "mirage-open-room-v4";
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
            internal RoomRules Rules;
            internal string RulesHash;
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
            if (!await UgsAuthService.EnsureAuthorizedAsync()) throw new InvalidOperationException(Unavailable);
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
                if (!RoomRules.TryValidate(OnlineMultiplayerManager.RoomDecode<RoomRules>(Data(lobby, "rules")), Capacity, out var rules, out _) ||
                    rules.Fingerprint() != Data(lobby, "rulesHash")) continue;
                if (!int.TryParse(Data(lobby, "connected"), NumberStyles.None, CultureInfo.InvariantCulture, out int connected))
                    connected = 1;
                int count = Math.Max(Math.Clamp(connected, 1, Capacity), lobby.Players?.Count ?? 1);
                int maximum = Math.Clamp(lobby.MaxPlayers, 2, Capacity);
                page.Rooms.Add(new Room { Id = lobby.Id, Name = RoomName(lobby.Name), Map = Data(lobby, "map") ?? "", Rules = rules, RulesHash = rules.Fingerprint(),
                    Players = Math.Min(count, maximum), MaxPlayers = maximum,
                    Locked = lobby.IsLocked || lobby.HasPassword || lobby.AvailableSlots <= 0 || count >= maximum });
            }
            return page;
        }

        internal static async Task<Seat> Publish(string room, RoomRules rules, string code, string allocation)
        {
            await Authenticate();
            Lobby lobby = await LobbyService.Instance.CreateLobbyAsync(RoomName(room), rules.Capacity,
                new CreateLobbyOptions
                {
                    IsPrivate = false,
                    Data = new Dictionary<string, DataObject>
                    {
                        { "family", Public(Family, DataObject.IndexOptions.S1) },
                        { "build", Public(Build, DataObject.IndexOptions.S2) },
                        { "map", Public(rules.map) },
                        { "rules", Public(OnlineMultiplayerManager.RoomEncode(rules)) },
                        { "rulesHash", Public(rules.Fingerprint()) },
                        { "connected", Public("1") },
                        { "relay", new DataObject(DataObject.VisibilityOptions.Member, code) },
                    }
                });
            if (string.IsNullOrEmpty(lobby?.Id)) throw new InvalidOperationException("A sala não foi criada.");
            var seat = new Seat { Id = lobby.Id, Player = AuthenticationService.Instance.PlayerId, RelayCode = code, Owner = true };
            try
            {
                await BindAllocation(seat, allocation);
                return seat;
            }
            catch
            {
                await Leave(seat);
                throw;
            }
        }

        internal static async Task<Seat> Join(string lobbyId)
        {
            await Authenticate();
            Lobby lobby = await LobbyService.Instance.JoinLobbyByIdAsync(lobbyId);
            var seat = new Seat { Id = lobby?.Id, Player = AuthenticationService.Instance.PlayerId,
                RelayCode = Data(lobby, "relay"), Owner = false };
            if (string.IsNullOrEmpty(seat.Id) || lobby.IsPrivate || lobby.HasPassword ||
                Data(lobby, "family") != Family || Data(lobby, "build") != Build ||
                !RoomRules.TryValidate(OnlineMultiplayerManager.RoomDecode<RoomRules>(Data(lobby, "rules")), Capacity, out var rules, out _) ||
                rules.Fingerprint() != Data(lobby, "rulesHash") ||
                !OnlineMultiplayerManager.TryParseInviteCode("AB-" + seat.RelayCode, out _, out _))
            {
                await Leave(seat);
                throw new InvalidOperationException("Sala indisponível ou incompatível.");
            }
            return seat;
        }

        internal static async Task BindAllocation(Seat seat, string allocation)
        {
            if (seat == null || string.IsNullOrEmpty(allocation)) return;
            await LobbyService.Instance.UpdatePlayerAsync(seat.Id, seat.Player, new UpdatePlayerOptions { AllocationId = allocation });
        }

        internal static async Task Maintain(Seat seat, int connected, RoomRules rules)
        {
            var lobby = LobbyService.Instance;
            // A publicação dos metadados pode falhar sem impedir a renovação do lobby.
            await lobby.SendHeartbeatPingAsync(seat.Id);
            if (rules != null)
                await lobby.UpdateLobbyAsync(seat.Id, new UpdateLobbyOptions
                {
                    IsLocked = connected >= rules.Capacity,
                    MaxPlayers = rules.Capacity,
                    Data = new Dictionary<string, DataObject>
                    {
                        { "connected", Public(Math.Clamp(connected, 1, Capacity).ToString(CultureInfo.InvariantCulture)) },
                        { "rules", Public(OnlineMultiplayerManager.RoomEncode(rules)) },
                        { "rulesHash", Public(rules.Fingerprint()) },
                    }
                });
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
        internal static Task<Seat> Publish(string room, RoomRules rules, string code, string allocation) => Task.FromException<Seat>(new InvalidOperationException(Unavailable));
        internal static Task<Seat> Join(string lobbyId) => Task.FromException<Seat>(new InvalidOperationException(Unavailable));
        internal static Task Maintain(Seat seat, int connected, RoomRules rules) => Task.CompletedTask;
        internal static Task BindAllocation(Seat seat, string allocation) => Task.CompletedTask;
        internal static Task Leave(Seat seat) => Task.CompletedTask;
#endif
    }
}
