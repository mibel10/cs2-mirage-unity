using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;

#if UNITY_SERVICES_MULTIPLAYER
using Unity.Services.Multiplayer;
#endif

namespace CS2Prototype.Network.UGS.Sessions
{
    /// <summary>
    /// Filter options for querying available UGS sessions.
    /// </summary>
    public sealed class UgsSessionBrowserFilter
    {
        /// <summary>Optional game mode filter (case-insensitive exact match against session mode).</summary>
        public string Mode { get; set; }

        /// <summary>Optional map filter (case-insensitive exact match against session map).</summary>
        public string Map { get; set; }

        /// <summary>
        /// Optional slot availability filter.
        /// True = only sessions with available slots; False = only full sessions; null = no filter.
        /// </summary>
        public bool? HasSlots { get; set; }

        /// <summary>Maximum number of sessions to request from the query API.</summary>
        public int MaxResults { get; set; } = 20;
    }

    /// <summary>
    /// DTO representing a session entry returned by the session browser.
    /// </summary>
    public sealed class UgsSessionBrowserEntryDto
    {
        public string SessionId { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string HostId { get; set; } = string.Empty;
        public string QuickPlayInvite { get; set; } = string.Empty;
        public string QuickPlayHostTeam { get; set; } = string.Empty;
        public string Mode { get; set; } = string.Empty;
        public string Map { get; set; } = string.Empty;
        public int MaxPlayers { get; set; }
        public int AvailableSlots { get; set; }
        public int CurrentPlayers { get; set; }
        public bool IsLocked { get; set; }
        public bool HasPassword { get; set; }

        /// <summary>True when the session should be treated as private (locked or password-protected).</summary>
        public bool IsPrivate { get; set; }

        /// <summary>UI hint flag indicating a lock/private icon should be shown.</summary>
        public bool ShowLockIcon { get; set; }

        public DateTime LastUpdated { get; set; }
        public DateTime Created { get; set; }
    }

    /// <summary>
    /// Result of a session browser query.
    /// </summary>
    public sealed class UgsSessionBrowserResult
    {
        public bool Success { get; set; }
        public bool Partial { get; set; }
        public string Error { get; set; } = string.Empty;
        public IReadOnlyList<UgsSessionBrowserEntryDto> Sessions { get; set; } = Array.Empty<UgsSessionBrowserEntryDto>();

        public static UgsSessionBrowserResult Failed(string error)
        {
            return new UgsSessionBrowserResult
            {
                Success = false,
                Error = string.IsNullOrWhiteSpace(error) ? "Unknown session browser error." : error,
                Sessions = Array.Empty<UgsSessionBrowserEntryDto>()
            };
        }
    }

    /// <summary>
    /// Provides session listing/querying through Unity Gaming Services Multiplayer Sessions.
    /// Compile-safe when the Multiplayer Services package/define is unavailable.
    /// </summary>
    public sealed class UgsSessionBrowserService
    {
        public const string MultiplayerDefine = "UNITY_SERVICES_MULTIPLAYER";

#if UNITY_SERVICES_MULTIPLAYER
        /// <summary>
        /// Queries available sessions and maps them to DTOs.
        /// </summary>
        /// <param name="filter">Optional browser filter (mode, map, hasSlots, max results).</param>
        /// <returns>Query result containing mapped session DTOs or an error.</returns>
        public async Task<UgsSessionBrowserResult> QuerySessionsAsync(UgsSessionBrowserFilter filter = null)
        {
            try
            {
                var multiplayerService = MultiplayerService.Instance;
                if (multiplayerService == null)
                {
                    return UgsSessionBrowserResult.Failed("MultiplayerService.Instance is null. Ensure Unity Services Multiplayer is initialized.");
                }

                filter ??= new UgsSessionBrowserFilter();
                int maxResults = Mathf.Clamp(filter.MaxResults, 1, 100);

                bool filterLocally = !string.IsNullOrWhiteSpace(filter.Mode) || !string.IsNullOrWhiteSpace(filter.Map);
                var mapped = new List<UgsSessionBrowserEntryDto>(maxResults);
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var tokens = new HashSet<string>(StringComparer.Ordinal);
                string continuation = null;
                int pages = filterLocally ? 4 : 1;
                bool partial = false;
                for (int page = 0; page < pages && mapped.Count < maxResults; page++)
                {
                    if (page > 0) await Task.Delay(1050).ConfigureAwait(false);
                    var options = BuildQueryOptions(filter, filterLocally ? 100 : maxResults);
                    options.ContinuationToken = continuation;
                    QuerySessionsResults result;
                    try
                    {
                        result = await multiplayerService.QuerySessionsAsync(options).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (page > 0)
                    {
                        Debug.LogWarning($"[UgsSessionBrowserService] Partial list: {ex.Message}");
                        partial = true;
                        break;
                    }
                    if (result?.Sessions == null)
                    {
                        if (page == 0 && mapped.Count == 0)
                            return UgsSessionBrowserResult.Failed("Session query returned no result.");
                        partial = true;
                        break;
                    }
                    foreach (var session in result.Sessions)
                    {
                        if (mapped.Count >= maxResults) break;
                        if (session == null || string.IsNullOrEmpty(session.Id) || !seen.Add(session.Id)) continue;
                        var dto = MapSession(session);
                        if (MatchesFilter(dto, filter)) mapped.Add(dto);
                    }
                    continuation = result.ContinuationToken;
                    if (mapped.Count >= maxResults || string.IsNullOrEmpty(continuation)) break;
                    if (!tokens.Add(continuation) || page + 1 >= pages)
                    {
                        partial = true;
                        break;
                    }
                }
                return new UgsSessionBrowserResult { Success = true, Partial = partial, Sessions = mapped.ToArray() };
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UgsSessionBrowserService] QuerySessionsAsync failed: {ex}");
                return UgsSessionBrowserResult.Failed(ex.Message);
            }
        }

        private static QuerySessionsOptions BuildQueryOptions(UgsSessionBrowserFilter filter, int maxResults)
        {
            var options = new QuerySessionsOptions
            {
                Count = maxResults
            };

            if (filter.HasSlots.HasValue)
            {
                // HasSlots == true  => AvailableSlots > 0
                // HasSlots == false => AvailableSlots == 0
                options.FilterOptions.Add(filter.HasSlots.Value
                    ? new FilterOption(FilterField.AvailableSlots, "0", FilterOperation.Greater)
                    : new FilterOption(FilterField.AvailableSlots, "0", FilterOperation.Equal));
            }

            return options;
        }

        private static UgsSessionBrowserEntryDto MapSession(ISessionInfo session)
        {
            int maxPlayers = Math.Max(0, session.MaxPlayers);
            int availableSlots = Mathf.Clamp(session.AvailableSlots, 0, maxPlayers > 0 ? maxPlayers : int.MaxValue);
            int currentPlayers = maxPlayers > 0 ? Math.Max(0, maxPlayers - availableSlots) : 0;

            bool isLocked = session.IsLocked;
            bool hasPassword = session.HasPassword;
            bool isPrivate = isLocked || hasPassword;

            var dto = new UgsSessionBrowserEntryDto
            {
                SessionId = session.Id ?? string.Empty,
                Code = GetMemberValue(session, "Code") as string ?? string.Empty,
                Name = session.Name ?? string.Empty,
                HostId = session.HostId ?? string.Empty,
                MaxPlayers = maxPlayers,
                AvailableSlots = availableSlots,
                CurrentPlayers = currentPlayers,
                IsLocked = isLocked,
                HasPassword = hasPassword,
                IsPrivate = isPrivate,
                ShowLockIcon = isPrivate,
                LastUpdated = session.LastUpdated,
                Created = session.Created,
                Mode = TryGetSessionStringProperty(session, "mode", "Mode", "gameMode", "GameMode"),
                Map = TryGetSessionStringProperty(session, "map", "Map", "mapId", "MapId"),
                QuickPlayInvite = TryGetSessionStringProperty(session, "mirageQuickInvite"),
                QuickPlayHostTeam = TryGetSessionStringProperty(session, "mirageQuickHostTeam")
            };

            return dto;
        }

        private static bool MatchesFilter(UgsSessionBrowserEntryDto dto, UgsSessionBrowserFilter filter)
        {
            if (filter == null)
                return true;

            if (!string.IsNullOrWhiteSpace(filter.Mode) &&
                !string.Equals(dto.Mode, filter.Mode.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(filter.Map) &&
                !string.Equals(dto.Map, filter.Map.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (filter.HasSlots.HasValue)
            {
                bool hasSlots = dto.AvailableSlots > 0;
                if (hasSlots != filter.HasSlots.Value)
                    return false;
            }

            return true;
        }

        private static string TryGetSessionStringProperty(ISessionInfo session, params string[] keys)
        {
            if (session == null || keys == null || keys.Length == 0)
                return string.Empty;

            try
            {
                object properties = GetMemberValue(session, "Properties");
                if (properties != null)
                {
                    string fromProperties = TryReadStringFromProperties(properties, keys);
                    if (!string.IsNullOrWhiteSpace(fromProperties))
                        return fromProperties;
                }

                object lobby = GetMemberValue(session, "Lobby");
                if (lobby != null)
                {
                    object lobbyData = GetMemberValue(lobby, "Data");
                    if (lobbyData != null)
                    {
                        string fromLobbyData = TryReadStringFromProperties(lobbyData, keys);
                        if (!string.IsNullOrWhiteSpace(fromLobbyData))
                            return fromLobbyData;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsSessionBrowserService] Failed to read session property: {ex.Message}");
            }

            return string.Empty;
        }

        private static string TryReadStringFromProperties(object properties, string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                if (string.IsNullOrWhiteSpace(key))
                    continue;

                object value = TryGetIndexedValue(properties, key);
                if (value == null)
                    value = TryGetDictionaryValue(properties, key);

                string extracted = ExtractStringValue(value);
                if (!string.IsNullOrWhiteSpace(extracted))
                    return extracted;
            }

            return string.Empty;
        }

        private static object TryGetIndexedValue(object target, string key)
        {
            try
            {
                Type type = target.GetType();
                PropertyInfo indexer = type.GetProperty("Item", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (indexer != null)
                {
                    return indexer.GetValue(target, new object[] { key });
                }
            }
            catch
            {
                // Ignore indexer access failures and fall back to dictionary lookup.
            }

            return null;
        }

        private static object TryGetDictionaryValue(object target, string key)
        {
            if (target is System.Collections.IDictionary dictionary)
            {
                if (dictionary.Contains(key))
                    return dictionary[key];

                foreach (System.Collections.DictionaryEntry entry in dictionary)
                {
                    if (entry.Key is string entryKey &&
                        string.Equals(entryKey, key, StringComparison.OrdinalIgnoreCase))
                    {
                        return entry.Value;
                    }
                }
            }

            return null;
        }

        private static string ExtractStringValue(object value)
        {
            if (value == null)
                return string.Empty;

            if (value is string str)
                return str;

            object nested = GetMemberValue(value, "Value");
            if (nested is string nestedStr)
                return nestedStr;

            return value.ToString() ?? string.Empty;
        }

        private static object GetMemberValue(object target, string memberName)
        {
            if (target == null || string.IsNullOrWhiteSpace(memberName))
                return null;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type type = target.GetType();

            PropertyInfo property = type.GetProperty(memberName, flags);
            if (property != null && property.CanRead)
            {
                try
                {
                    return property.GetValue(target);
                }
                catch
                {
                    return null;
                }
            }

            FieldInfo field = type.GetField(memberName, flags);
            if (field != null)
            {
                try
                {
                    return field.GetValue(target);
                }
                catch
                {
                    return null;
                }
            }

            return null;
        }
#else
        /// <summary>
        /// Queries available sessions and maps them to DTOs.
        /// </summary>
        /// <param name="filter">Optional browser filter (mode, map, hasSlots, max results).</param>
        /// <returns>Query result containing mapped session DTOs or an error.</returns>
        public Task<UgsSessionBrowserResult> QuerySessionsAsync(UgsSessionBrowserFilter filter = null)
        {
            return Task.FromResult(UgsSessionBrowserResult.Failed(
                "Unity Multiplayer Services is unavailable. Install com.unity.services.multiplayer and define UNITY_SERVICES_MULTIPLAYER."));
        }
#endif
    }
}
