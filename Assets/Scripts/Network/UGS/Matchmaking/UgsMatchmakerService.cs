using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

#if UNITY_SERVICES_MATCHMAKER
using Unity.Services.Matchmaker;
using Unity.Services.Matchmaker.Models;
#endif

namespace CS2Prototype.Network.UGS.Matchmaking
{
    /// <summary>
    /// Simplified ticket status exposed by <see cref="UgsMatchmakerService"/>.
    /// </summary>
    public enum UgsMatchmakerTicketStatus
    {
        Unknown = 0,
        InProgress = 1,
        Found = 2,
        Failed = 3,
        Timeout = 4,
        Cancelled = 5,
        Lost = 6
    }

    /// <summary>
    /// Assignment data returned when a matchmaker ticket is matched.
    /// </summary>
    public sealed class UgsMatchmakerAssignment
    {
        public UgsMatchmakerTicketStatus Status { get; set; } = UgsMatchmakerTicketStatus.Unknown;
        public string MatchId { get; set; } = string.Empty;
        public string Ip { get; set; } = string.Empty;
        public int Port { get; set; }
        public string ConnectionString { get; set; } = string.Empty;
        public string QueueName { get; set; } = string.Empty;
        public string LastError { get; set; } = string.Empty;

#if UNITY_SERVICES_MATCHMAKER
        public MultiplayAssignment RawAssignment { get; set; }
#endif
    }

    /// <summary>
    /// Result of creating a matchmaker ticket.
    /// </summary>
    public sealed class UgsMatchmakerTicketResult
    {
        public bool Success { get; set; }
        public string Error { get; set; } = string.Empty;
        public string TicketId { get; set; } = string.Empty;
        public string QueueName { get; set; } = string.Empty;

        public static UgsMatchmakerTicketResult Failed(string error, string queueName = "")
        {
            return new UgsMatchmakerTicketResult
            {
                Success = false,
                Error = string.IsNullOrWhiteSpace(error) ? "Unknown matchmaker ticket error." : error,
                QueueName = queueName ?? string.Empty
            };
        }
    }

    /// <summary>
    /// Result of polling a matchmaker ticket status.
    /// </summary>
    public sealed class UgsMatchmakerTicketStatusResult
    {
        public bool Success { get; set; }
        public string Error { get; set; } = string.Empty;
        public string TicketId { get; set; } = string.Empty;
        public UgsMatchmakerTicketStatus Status { get; set; } = UgsMatchmakerTicketStatus.Unknown;
        public UgsMatchmakerAssignment Assignment { get; set; }

#if UNITY_SERVICES_MATCHMAKER
        public TicketStatusResponse RawStatusResponse { get; set; }
#endif

        public static UgsMatchmakerTicketStatusResult Failed(string ticketId, string error)
        {
            return new UgsMatchmakerTicketStatusResult
            {
                Success = false,
                TicketId = ticketId ?? string.Empty,
                Error = string.IsNullOrWhiteSpace(error) ? "Unknown matchmaker status error." : error,
                Status = UgsMatchmakerTicketStatus.Unknown
            };
        }
    }

    /// <summary>
    /// Wraps Unity Gaming Services Matchmaker ticket lifecycle:
    /// create ticket, poll status, get assignment, and cancel ticket.
    /// Compile-safe when the Matchmaker package/scripting define is unavailable.
    /// </summary>
    public sealed class UgsMatchmakerService
    {
        public const string MatchmakerDefine = "UNITY_SERVICES_MATCHMAKER";

        public event Action<UgsMatchmakerTicketResult> TicketCreated;
        public event Action<UgsMatchmakerTicketStatusResult> TicketStatusUpdated;
        public event Action<UgsMatchmakerAssignment> AssignmentReceived;
        public event Action<string> TicketCancelled;
        public event Action<string> MatchmakerError;

        /// <summary>Last created ticket id, or empty when none.</summary>
        public string CurrentTicketId { get; private set; } = string.Empty;

        /// <summary>Last known ticket status.</summary>
        public UgsMatchmakerTicketStatus CurrentStatus { get; private set; } = UgsMatchmakerTicketStatus.Unknown;

        private string _assignmentNotifiedTicketId = string.Empty;

        /// <summary>True when a ticket exists and has not reached a terminal local state.</summary>
        public bool HasActiveTicket =>
            !string.IsNullOrWhiteSpace(CurrentTicketId) &&
            CurrentStatus != UgsMatchmakerTicketStatus.Found &&
            CurrentStatus != UgsMatchmakerTicketStatus.Failed &&
            CurrentStatus != UgsMatchmakerTicketStatus.Timeout &&
            CurrentStatus != UgsMatchmakerTicketStatus.Cancelled &&
            CurrentStatus != UgsMatchmakerTicketStatus.Lost;

#if UNITY_SERVICES_MATCHMAKER
        /// <summary>
        /// Creates a matchmaker ticket for the given queue and player.
        /// </summary>
        public async Task<UgsMatchmakerTicketResult> CreateTicketAsync(
            string queueName,
            string playerId,
            Dictionary<string, object> playerAttributes = null,
            Dictionary<string, object> ticketAttributes = null)
        {
            if (string.IsNullOrWhiteSpace(queueName))
            {
                var failed = UgsMatchmakerTicketResult.Failed("queueName is required.");
                NotifyError(failed.Error);
                return failed;
            }

            if (string.IsNullOrWhiteSpace(playerId))
            {
                var failed = UgsMatchmakerTicketResult.Failed("playerId is required.", queueName);
                NotifyError(failed.Error);
                return failed;
            }

            string normalizedQueue = queueName.Trim();
            string normalizedPlayerId = playerId.Trim();

            if (HasActiveTicket)
            {
                var failed = UgsMatchmakerTicketResult.Failed(
                    $"A matchmaker ticket is already active ({CurrentTicketId}). Cancel it before creating a new ticket.",
                    normalizedQueue);
                NotifyError(failed.Error);
                return failed;
            }

            try
            {
                var players = new List<Unity.Services.Matchmaker.Models.Player>
                {
                    new Unity.Services.Matchmaker.Models.Player(normalizedPlayerId, playerAttributes ?? new Dictionary<string, object>())
                };

                var options = new CreateTicketOptions(normalizedQueue, ticketAttributes ?? new Dictionary<string, object>());
                CreateTicketResponse response = await MatchmakerService.Instance.CreateTicketAsync(players, options);

                if (response == null || string.IsNullOrWhiteSpace(response.Id))
                {
                    var failed = UgsMatchmakerTicketResult.Failed("Matchmaker CreateTicketAsync returned an empty ticket id.", normalizedQueue);
                    NotifyError(failed.Error);
                    return failed;
                }

                CurrentTicketId = response.Id;
                CurrentStatus = UgsMatchmakerTicketStatus.InProgress;
                _assignmentNotifiedTicketId = string.Empty;

                var result = new UgsMatchmakerTicketResult
                {
                    Success = true,
                    TicketId = response.Id,
                    QueueName = normalizedQueue
                };

                Debug.Log($"[UgsMatchmakerService] Ticket created. Queue={normalizedQueue}, TicketId={result.TicketId}");
                TicketCreated?.Invoke(result);
                return result;
            }
            catch (Exception ex)
            {
                var failed = UgsMatchmakerTicketResult.Failed($"Matchmaker ticket creation failed: {ex.Message}", normalizedQueue);
                Debug.LogError($"[UgsMatchmakerService] {failed.Error}\n{ex}");
                NotifyError(failed.Error);
                return failed;
            }
        }

        /// <summary>
        /// Polls the current status for a matchmaker ticket.
        /// </summary>
        public async Task<UgsMatchmakerTicketStatusResult> GetTicketStatusAsync(string ticketId = null)
        {
            string id = ResolveTicketId(ticketId);
            if (string.IsNullOrWhiteSpace(id))
            {
                var failed = UgsMatchmakerTicketStatusResult.Failed(string.Empty, "ticketId is required and no active ticket is available.");
                NotifyError(failed.Error);
                return failed;
            }

            try
            {
                TicketStatusResponse response = await MatchmakerService.Instance.GetTicketAsync(id);
                if (response == null)
                {
                    var failed = UgsMatchmakerTicketStatusResult.Failed(id, "Matchmaker GetTicketAsync returned null.");
                    NotifyError(failed.Error);
                    return failed;
                }

                UgsMatchmakerAssignment assignment = BuildAssignment(response.Value as MultiplayAssignment);
                UgsMatchmakerTicketStatus status = assignment?.Status ?? UgsMatchmakerTicketStatus.Unknown;

                // Only adopt the polled ticket as current when it is the current one
                // (or none is tracked); a stale poll must not hijack current state.
                if (string.IsNullOrWhiteSpace(CurrentTicketId) ||
                    string.Equals(CurrentTicketId, id, StringComparison.Ordinal))
                {
                    CurrentTicketId = id;
                    CurrentStatus = status;
                }

                var result = new UgsMatchmakerTicketStatusResult
                {
                    Success = true,
                    TicketId = id,
                    Status = status,
                    Assignment = assignment,
                    RawStatusResponse = response
                };

                TicketStatusUpdated?.Invoke(result);

                if (status == UgsMatchmakerTicketStatus.Found && assignment != null &&
                    !string.Equals(_assignmentNotifiedTicketId, id, StringComparison.Ordinal))
                {
                    _assignmentNotifiedTicketId = id;
                    Debug.Log($"[UgsMatchmakerService] Match assignment found. TicketId={id}, MatchId={assignment.MatchId}, Ip={assignment.Ip}, Port={assignment.Port}");
                    AssignmentReceived?.Invoke(assignment);
                }

                return result;
            }
            catch (Exception ex)
            {
                var failed = UgsMatchmakerTicketStatusResult.Failed(id, $"Matchmaker status poll failed: {ex.Message}");
                Debug.LogError($"[UgsMatchmakerService] {failed.Error}\n{ex}");
                NotifyError(failed.Error);
                return failed;
            }
        }

        /// <summary>
        /// Polls ticket status and returns the current assignment, if any.
        /// </summary>
        public async Task<UgsMatchmakerAssignment> GetAssignmentAsync(string ticketId = null)
        {
            UgsMatchmakerTicketStatusResult status = await GetTicketStatusAsync(ticketId);
            if (!status.Success)
            {
                return new UgsMatchmakerAssignment
                {
                    Status = UgsMatchmakerTicketStatus.Failed,
                    LastError = status.Error
                };
            }

            return status.Assignment ?? new UgsMatchmakerAssignment { Status = status.Status };
        }

        /// <summary>
        /// Cancels/deletes an active matchmaker ticket.
        /// </summary>
        public async Task<bool> CancelTicketAsync(string ticketId = null)
        {
            string id = ResolveTicketId(ticketId);
            if (string.IsNullOrWhiteSpace(id))
            {
                const string message = "Cannot cancel matchmaker ticket: ticketId is required and no active ticket is available.";
                Debug.LogWarning($"[UgsMatchmakerService] {message}");
                NotifyError(message);
                return false;
            }

            try
            {
                await MatchmakerService.Instance.DeleteTicketAsync(id);

                if (string.Equals(CurrentTicketId, id, StringComparison.Ordinal))
                {
                    CurrentTicketId = string.Empty;
                    CurrentStatus = UgsMatchmakerTicketStatus.Cancelled;
                    _assignmentNotifiedTicketId = string.Empty;
                }

                Debug.Log($"[UgsMatchmakerService] Ticket cancelled. TicketId={id}");
                TicketCancelled?.Invoke(id);
                return true;
            }
            catch (Exception ex)
            {
                string message = $"Matchmaker ticket cancellation failed: {ex.Message}";
                Debug.LogError($"[UgsMatchmakerService] {message}\n{ex}");
                NotifyError(message);
                return false;
            }
        }

        private static UgsMatchmakerAssignment BuildAssignment(MultiplayAssignment assignment)
        {
            if (assignment == null)
            {
                return new UgsMatchmakerAssignment { Status = UgsMatchmakerTicketStatus.Unknown };
            }

            int port = assignment.Port.GetValueOrDefault();
            var result = new UgsMatchmakerAssignment
            {
                Status = MapStatus(assignment.Status),
                MatchId = assignment.MatchId ?? string.Empty,
                Ip = assignment.Ip ?? string.Empty,
                Port = port,
                ConnectionString = (!string.IsNullOrWhiteSpace(assignment.Ip) && port > 0) ? $"{assignment.Ip}:{port}" : string.Empty,
                LastError = assignment.Message ?? string.Empty,
                RawAssignment = assignment
            };

            return result;
        }

        private static UgsMatchmakerTicketStatus MapStatus(MultiplayAssignment.StatusOptions status)
        {
            switch (status)
            {
                case MultiplayAssignment.StatusOptions.Found:
                    return UgsMatchmakerTicketStatus.Found;
                case MultiplayAssignment.StatusOptions.InProgress:
                    return UgsMatchmakerTicketStatus.InProgress;
                case MultiplayAssignment.StatusOptions.Failed:
                    return UgsMatchmakerTicketStatus.Failed;
                case MultiplayAssignment.StatusOptions.Timeout:
                    return UgsMatchmakerTicketStatus.Timeout;
                default:
                    return UgsMatchmakerTicketStatus.Unknown;
            }
        }
#else
        /// <summary>
        /// Creates a matchmaker ticket for the given queue and player.
        /// </summary>
        public Task<UgsMatchmakerTicketResult> CreateTicketAsync(
            string queueName,
            string playerId,
            Dictionary<string, object> playerAttributes = null,
            Dictionary<string, object> ticketAttributes = null)
        {
            string normalizedQueue = queueName?.Trim() ?? string.Empty;
            var failed = UgsMatchmakerTicketResult.Failed(
                "Unity Matchmaker package is not available (UNITY_SERVICES_MATCHMAKER not defined).",
                normalizedQueue);
            Debug.LogError($"[UgsMatchmakerService] {failed.Error}");
            NotifyError(failed.Error);
            return Task.FromResult(failed);
        }

        /// <summary>
        /// Polls the current status for a matchmaker ticket.
        /// </summary>
        public Task<UgsMatchmakerTicketStatusResult> GetTicketStatusAsync(string ticketId = null)
        {
            string id = ResolveTicketId(ticketId);
            var failed = UgsMatchmakerTicketStatusResult.Failed(
                id,
                "Unity Matchmaker package is not available (UNITY_SERVICES_MATCHMAKER not defined).");
            Debug.LogError($"[UgsMatchmakerService] {failed.Error}");
            NotifyError(failed.Error);
            return Task.FromResult(failed);
        }

        /// <summary>
        /// Polls ticket status and returns the current assignment, if any.
        /// </summary>
        public Task<UgsMatchmakerAssignment> GetAssignmentAsync(string ticketId = null)
        {
            string message = "Unity Matchmaker package is not available (UNITY_SERVICES_MATCHMAKER not defined).";
            Debug.LogError($"[UgsMatchmakerService] {message}");
            NotifyError(message);
            return Task.FromResult(new UgsMatchmakerAssignment
            {
                Status = UgsMatchmakerTicketStatus.Failed,
                LastError = message
            });
        }

        /// <summary>
        /// Cancels/deletes an active matchmaker ticket.
        /// </summary>
        public Task<bool> CancelTicketAsync(string ticketId = null)
        {
            string message = "Unity Matchmaker package is not available (UNITY_SERVICES_MATCHMAKER not defined).";
            Debug.LogWarning($"[UgsMatchmakerService] {message}");
            NotifyError(message);
            return Task.FromResult(false);
        }
#endif

        /// <summary>
        /// Clears local ticket tracking state. Does not cancel a remote ticket.
        /// </summary>
        public void ResetLocalState()
        {
            CurrentTicketId = string.Empty;
            CurrentStatus = UgsMatchmakerTicketStatus.Unknown;
            _assignmentNotifiedTicketId = string.Empty;
        }

        private string ResolveTicketId(string ticketId)
        {
            if (!string.IsNullOrWhiteSpace(ticketId))
                return ticketId.Trim();

            return CurrentTicketId ?? string.Empty;
        }

        private void NotifyError(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                message = "Unknown matchmaker error.";

            MatchmakerError?.Invoke(message);
        }
    }
}