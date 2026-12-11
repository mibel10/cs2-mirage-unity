using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace CS2Prototype.Network.UGS.Matchmaking
{
    /// <summary>
    /// Backfill ticket lifecycle for a running match.
    /// </summary>
    public enum UgsBackfillTicketStatus
    {
        None = 0,
        Creating = 1,
        Active = 2,
        Updating = 3,
        Removing = 4,
        Closed = 5,
        Failed = 6
    }

    /// <summary>
    /// Snapshot of a local backfill ticket tracked by <see cref="UgsBackfillService"/>.
    /// </summary>
    public sealed class UgsBackfillTicket
    {
        public string TicketId = string.Empty;
        public string MatchId = string.Empty;
        public string QueueName = string.Empty;
        public string GameMode = string.Empty;
        public string MapId = string.Empty;
        public int CurrentPlayerCount;
        public int MaxPlayerCount;
        public UgsBackfillTicketStatus Status = UgsBackfillTicketStatus.None;
        public string LastError = string.Empty;
        public DateTime CreatedUtc;
        public DateTime LastUpdatedUtc;

        public bool NeedsPlayers => Status == UgsBackfillTicketStatus.Active && CurrentPlayerCount < MaxPlayerCount;

        public int OpenSlots => Math.Max(0, MaxPlayerCount - CurrentPlayerCount);

        public UgsBackfillTicket Clone()
        {
            return new UgsBackfillTicket
            {
                TicketId = TicketId,
                MatchId = MatchId,
                QueueName = QueueName,
                GameMode = GameMode,
                MapId = MapId,
                CurrentPlayerCount = CurrentPlayerCount,
                MaxPlayerCount = MaxPlayerCount,
                Status = Status,
                LastError = LastError,
                CreatedUtc = CreatedUtc,
                LastUpdatedUtc = LastUpdatedUtc
            };
        }
    }

    /// <summary>
    /// Result returned by backfill ticket operations.
    /// </summary>
    public sealed class UgsBackfillOperationResult
    {
        public bool Success;
        public string Error = string.Empty;
        public UgsBackfillTicket Ticket;

        public static UgsBackfillOperationResult Ok(UgsBackfillTicket ticket)
        {
            return new UgsBackfillOperationResult
            {
                Success = true,
                Ticket = ticket?.Clone()
            };
        }

        public static UgsBackfillOperationResult Fail(string error, UgsBackfillTicket ticket = null)
        {
            return new UgsBackfillOperationResult
            {
                Success = false,
                Error = string.IsNullOrWhiteSpace(error) ? "Unknown backfill error." : error,
                Ticket = ticket?.Clone()
            };
        }
    }

    /// <summary>
    /// Request used to create or refresh a Deathmatch backfill ticket.
    /// </summary>
    public sealed class UgsBackfillTicketRequest
    {
        public string MatchId = string.Empty;
        public string QueueName = "deathmatch";
        public string GameMode = "Deathmatch";
        public string MapId = string.Empty;
        public int CurrentPlayerCount;
        public int MaxPlayerCount = 10;
        public Dictionary<string, string> Attributes;

        public UgsBackfillTicketRequest Clone()
        {
            Dictionary<string, string> attrsCopy = null;
            if (Attributes != null)
            {
                attrsCopy = new Dictionary<string, string>(Attributes.Count, StringComparer.Ordinal);
                foreach (KeyValuePair<string, string> pair in Attributes)
                {
                    attrsCopy[pair.Key] = pair.Value;
                }
            }

            return new UgsBackfillTicketRequest
            {
                MatchId = MatchId,
                QueueName = QueueName,
                GameMode = GameMode,
                MapId = MapId,
                CurrentPlayerCount = CurrentPlayerCount,
                MaxPlayerCount = MaxPlayerCount,
                Attributes = attrsCopy
            };
        }
    }

    /// <summary>
    /// Manages the local lifecycle for Deathmatch backfill tickets.
    /// The service is compile-safe when Unity Matchmaker packages are not installed and can be
    /// extended with UGS Matchmaker SDK calls behind a compile define when available.
    /// </summary>
    public sealed class UgsBackfillService
    {
        private readonly object _lock = new object();
        private readonly Dictionary<string, UgsBackfillTicket> _ticketsByMatchId = new Dictionary<string, UgsBackfillTicket>(StringComparer.Ordinal);
        private int _nextLocalTicketId = 1;

        /// <summary>Raised when a ticket is created, updated, or closed.</summary>
        public event Action<UgsBackfillTicket> TicketChanged;

        /// <summary>Raised when a backfill operation fails.</summary>
        public event Action<string, string> TicketFailed;

        /// <summary>True when the UGS Matchmaker package is available at compile time.</summary>
        public bool IsMatchmakerAvailable
        {
            get
            {
#if UNITY_SERVICES_MATCHMAKER
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>
        /// Creates or reopens a backfill ticket for a Deathmatch match when open slots exist.
        /// </summary>
        public Task<UgsBackfillOperationResult> CreateOrUpdateBackfillTicketAsync(UgsBackfillTicketRequest request, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromResult(UgsBackfillOperationResult.Fail("Backfill ticket creation was cancelled."));
            }

            if (request == null)
            {
                return Task.FromResult(UgsBackfillOperationResult.Fail("Backfill ticket request is required."));
            }

            UgsBackfillTicketRequest normalized = NormalizeRequest(request);
            if (string.IsNullOrWhiteSpace(normalized.MatchId))
            {
                return Task.FromResult(UgsBackfillOperationResult.Fail("MatchId is required for a backfill ticket."));
            }

            if (normalized.MaxPlayerCount <= 0)
            {
                return Task.FromResult(UgsBackfillOperationResult.Fail("MaxPlayerCount must be greater than zero."));
            }

            // No real UGS Matchmaker backfill call is wired in this service, so an open
            // slot must never be reported as an active remote ticket. Fail explicitly
            // instead of returning a locally invented "Active" ticket.
            if (normalized.CurrentPlayerCount < normalized.MaxPlayerCount)
            {
                string unavailable = IsMatchmakerAvailable
                    ? "UGS Matchmaker backfill is not wired in UgsBackfillService; no remote backfill ticket was created."
                    : "Unity Matchmaker package is not available; no remote backfill ticket was created.";
                Debug.LogWarning($"[UgsBackfillService] {unavailable} matchId='{normalized.MatchId}'.");
                try { TicketFailed?.Invoke(normalized.MatchId, unavailable); }
                catch (Exception ex) { Debug.LogWarning($"[UgsBackfillService] TicketFailed handler failed: {ex.Message}"); }
                return Task.FromResult(UgsBackfillOperationResult.Fail(unavailable));
            }

            UgsBackfillTicket snapshot;
            string failureMessage = null;
            lock (_lock)
            {
                _ticketsByMatchId.TryGetValue(normalized.MatchId, out UgsBackfillTicket existing);

                if (normalized.CurrentPlayerCount >= normalized.MaxPlayerCount)
                {
                    if (existing != null)
                    {
                        existing.CurrentPlayerCount = normalized.CurrentPlayerCount;
                        existing.MaxPlayerCount = normalized.MaxPlayerCount;
                        existing.Status = UgsBackfillTicketStatus.Closed;
                        existing.LastError = string.Empty;
                        existing.LastUpdatedUtc = DateTime.UtcNow;
                        snapshot = existing.Clone();
                    }
                    else
                    {
                        snapshot = null;
                    }

                    // No backfill ticket needed when the match is full.
                }
                else
                {
                    UgsBackfillTicket ticket = existing ?? new UgsBackfillTicket
                    {
                        TicketId = CreateLocalTicketId(normalized.MatchId),
                        MatchId = normalized.MatchId,
                        CreatedUtc = DateTime.UtcNow
                    };

                    ticket.MatchId = normalized.MatchId;
                    ticket.QueueName = normalized.QueueName;
                    ticket.GameMode = normalized.GameMode;
                    ticket.MapId = normalized.MapId;
                    ticket.CurrentPlayerCount = normalized.CurrentPlayerCount;
                    ticket.MaxPlayerCount = normalized.MaxPlayerCount;
                    ticket.Status = UgsBackfillTicketStatus.Active;
                    ticket.LastError = string.Empty;
                    ticket.LastUpdatedUtc = DateTime.UtcNow;

                    _ticketsByMatchId[normalized.MatchId] = ticket;
                    snapshot = ticket.Clone();
                }
            }

            if (snapshot == null)
            {
                return Task.FromResult(UgsBackfillOperationResult.Ok(null));
            }

            if (snapshot.Status == UgsBackfillTicketStatus.Failed)
            {
                failureMessage = snapshot.LastError;
            }

            try { TicketChanged?.Invoke(snapshot.Clone()); }
            catch (Exception ex) { Debug.LogWarning($"[UgsBackfillService] TicketChanged handler failed: {ex.Message}"); }

            if (!string.IsNullOrEmpty(failureMessage))
            {
                try { TicketFailed?.Invoke(snapshot.MatchId, failureMessage); }
                catch (Exception ex) { Debug.LogWarning($"[UgsBackfillService] TicketFailed handler failed: {ex.Message}"); }
            }

            LogVerbose($"Backfill ticket {(snapshot.Status == UgsBackfillTicketStatus.Closed ? "closed" : "active")} for match '{snapshot.MatchId}' ({snapshot.CurrentPlayerCount}/{snapshot.MaxPlayerCount}, mode={snapshot.GameMode}, map={snapshot.MapId}).");
            return Task.FromResult(UgsBackfillOperationResult.Ok(snapshot));
        }

        /// <summary>
        /// Marks an active backfill ticket as needing players for the provided match.
        /// Intended for Deathmatch servers that lose players mid-session.
        /// </summary>
        public Task<UgsBackfillOperationResult> RequestBackfillIfNeededAsync(string matchId, int currentPlayerCount, int maxPlayerCount, string mapId = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(matchId))
            {
                return Task.FromResult(UgsBackfillOperationResult.Fail("MatchId is required."));
            }

            UgsBackfillTicket existing = GetTicket(matchId);
            var request = new UgsBackfillTicketRequest
            {
                MatchId = matchId,
                QueueName = existing?.QueueName ?? "deathmatch",
                GameMode = existing?.GameMode ?? "Deathmatch",
                MapId = string.IsNullOrWhiteSpace(mapId) ? existing?.MapId : mapId,
                CurrentPlayerCount = currentPlayerCount,
                MaxPlayerCount = maxPlayerCount
            };

            return CreateOrUpdateBackfillTicketAsync(request, cancellationToken);
        }

        /// <summary>
        /// Gets a snapshot of the current ticket for a match, or null if none exists.
        /// </summary>
        public UgsBackfillTicket GetTicket(string matchId)
        {
            if (string.IsNullOrWhiteSpace(matchId))
            {
                return null;
            }

            lock (_lock)
            {
                return _ticketsByMatchId.TryGetValue(matchId.Trim(), out UgsBackfillTicket ticket) ? ticket.Clone() : null;
            }
        }

        /// <summary>
        /// Returns true when the match has an active backfill ticket and open slots.
        /// </summary>
        public bool NeedsBackfill(string matchId)
        {
            UgsBackfillTicket ticket = GetTicket(matchId);
            return ticket != null && ticket.NeedsPlayers;
        }

        /// <summary>
        /// Stops backfill for a match and marks the ticket closed.
        /// </summary>
        public Task<UgsBackfillOperationResult> StopBackfillAsync(string matchId, string reason = null, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromResult(UgsBackfillOperationResult.Fail("Backfill stop was cancelled."));
            }

            if (string.IsNullOrWhiteSpace(matchId))
            {
                return Task.FromResult(UgsBackfillOperationResult.Fail("MatchId is required."));
            }

            string normalizedMatchId = matchId.Trim();
            UgsBackfillTicket snapshot;
            lock (_lock)
            {
                if (!_ticketsByMatchId.TryGetValue(normalizedMatchId, out UgsBackfillTicket ticket))
                {
                    return Task.FromResult(UgsBackfillOperationResult.Ok(null));
                }

                ticket.Status = UgsBackfillTicketStatus.Closed;
                ticket.LastError = string.Empty;
                ticket.LastUpdatedUtc = DateTime.UtcNow;
                snapshot = ticket.Clone();
            }

            try { TicketChanged?.Invoke(snapshot.Clone()); }
            catch (Exception ex) { Debug.LogWarning($"[UgsBackfillService] TicketChanged handler failed: {ex.Message}"); }
            LogVerbose($"Backfill ticket closed for match '{normalizedMatchId}'. Reason={reason ?? "unspecified"}.");
            return Task.FromResult(UgsBackfillOperationResult.Ok(snapshot));
        }

        /// <summary>
        /// Removes a ticket from local tracking. Intended for terminal match teardown.
        /// </summary>
        public Task<UgsBackfillOperationResult> RemoveTicketAsync(string matchId, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromResult(UgsBackfillOperationResult.Fail("Backfill ticket removal was cancelled."));
            }

            if (string.IsNullOrWhiteSpace(matchId))
            {
                return Task.FromResult(UgsBackfillOperationResult.Fail("MatchId is required."));
            }

            string normalizedMatchId = matchId.Trim();
            UgsBackfillTicket removed;
            lock (_lock)
            {
                if (!_ticketsByMatchId.TryGetValue(normalizedMatchId, out removed))
                {
                    return Task.FromResult(UgsBackfillOperationResult.Ok(null));
                }

                _ticketsByMatchId.Remove(normalizedMatchId);
                removed = removed.Clone();
                removed.Status = UgsBackfillTicketStatus.Closed;
                removed.LastUpdatedUtc = DateTime.UtcNow;
            }

            try { TicketChanged?.Invoke(removed.Clone()); }
            catch (Exception ex) { Debug.LogWarning($"[UgsBackfillService] TicketChanged handler failed: {ex.Message}"); }
            LogVerbose($"Backfill ticket removed for match '{normalizedMatchId}'.");
            return Task.FromResult(UgsBackfillOperationResult.Ok(removed));
        }

        /// <summary>
        /// Removes all locally tracked tickets.
        /// </summary>
        public void Clear()
        {
            lock (_lock)
            {
                _ticketsByMatchId.Clear();
            }
        }

        private static UgsBackfillTicketRequest NormalizeRequest(UgsBackfillTicketRequest request)
        {
            UgsBackfillTicketRequest clone = request.Clone();
            clone.MatchId = clone.MatchId?.Trim() ?? string.Empty;
            clone.QueueName = string.IsNullOrWhiteSpace(clone.QueueName) ? "deathmatch" : clone.QueueName.Trim();
            clone.GameMode = string.IsNullOrWhiteSpace(clone.GameMode) ? "Deathmatch" : clone.GameMode.Trim();
            clone.MapId = clone.MapId?.Trim() ?? string.Empty;
            clone.CurrentPlayerCount = Math.Max(0, clone.CurrentPlayerCount);
            clone.MaxPlayerCount = Math.Max(0, clone.MaxPlayerCount);
            return clone;
        }

        private string CreateLocalTicketId(string matchId)
        {
            int id = _nextLocalTicketId++;
            string safeMatchId = string.IsNullOrWhiteSpace(matchId) ? "match" : matchId.Trim();
            return $"local-backfill-{safeMatchId}-{id}-{DateTime.UtcNow.Ticks}";
        }

        private static void LogVerbose(string message)
        {
            Debug.Log($"[UgsBackfillService] {message}");
        }
    }
}
