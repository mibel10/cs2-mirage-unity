using System;
using System.Threading.Tasks;
using UnityEngine;

#if UNITY_SERVICES_RELAY
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
#endif

#if UNITY_SERVICES_RELAY && UNITY_NETWORKING_TRANSPORT
using Unity.Networking.Transport.Relay;
#endif

namespace CS2Prototype.Network.UGS.Relay
{
    /// <summary>
    /// Connection data produced by a Relay host allocation.
    /// </summary>
    public sealed class UgsRelayHostResult
    {
        public bool Success { get; set; }
        public string Error { get; set; }
        public string JoinCode { get; set; }
        public int MaxPlayers { get; set; }

#if UNITY_SERVICES_RELAY
        public Allocation Allocation { get; set; }
#endif

#if UNITY_SERVICES_RELAY && UNITY_NETWORKING_TRANSPORT
        public bool HasServerData { get; set; }
        public RelayServerData ServerData { get; set; }
#endif

        public static UgsRelayHostResult Failed(string error)
        {
            return new UgsRelayHostResult
            {
                Success = false,
                Error = string.IsNullOrWhiteSpace(error) ? "Unknown Relay host allocation error." : error
            };
        }
    }

    /// <summary>
    /// Connection data produced by joining a Relay allocation with a join code.
    /// </summary>
    public sealed class UgsRelayJoinResult
    {
        public bool Success { get; set; }
        public string Error { get; set; }
        public string JoinCode { get; set; }

#if UNITY_SERVICES_RELAY
        public JoinAllocation JoinAllocation { get; set; }
#endif

#if UNITY_SERVICES_RELAY && UNITY_NETWORKING_TRANSPORT
        public bool HasServerData { get; set; }
        public RelayServerData ServerData { get; set; }
#endif

        public static UgsRelayJoinResult Failed(string error, string joinCode = null)
        {
            return new UgsRelayJoinResult
            {
                Success = false,
                Error = string.IsNullOrWhiteSpace(error) ? "Unknown Relay join error." : error,
                JoinCode = joinCode
            };
        }
    }

    /// <summary>
    /// Creates Unity Gaming Services Relay allocations for hosts and joins allocations for clients.
    /// The implementation uses Unity Relay/Transport APIs when available and remains compile-safe when
    /// the related packages or scripting defines are not present.
    /// </summary>
    public sealed class UgsRelayService
    {
        public const string RelayDefine = "UNITY_SERVICES_RELAY";
        public const string TransportDefine = "UNITY_NETWORKING_TRANSPORT";

        /// <summary>
        /// Creates a host Relay allocation and returns the join code and connection data.
        /// </summary>
        /// <param name="maxPlayers">Total player count including the host. Must be at least 2.</param>
        public async Task<UgsRelayHostResult> CreateHostAllocationAsync(int maxPlayers)
        {
            if (maxPlayers < 2)
            {
                return UgsRelayHostResult.Failed("maxPlayers must be at least 2.");
            }

#if UNITY_SERVICES_RELAY
            try
            {
                int maxConnections = Math.Max(1, maxPlayers - 1);
                Allocation allocation = await RelayService.Instance.CreateAllocationAsync(maxConnections).ConfigureAwait(false);
                if (allocation == null)
                {
                    return UgsRelayHostResult.Failed("Relay allocation creation returned null.");
                }

                string joinCode;
                try
                {
                    joinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[UgsRelayService] GetJoinCodeAsync failed; allocation {allocation.AllocationId} may be orphaned until expiry: {ex.Message}");
                    throw;
                }
                if (string.IsNullOrWhiteSpace(joinCode))
                {
                    return UgsRelayHostResult.Failed("Relay join code was empty.");
                }

                var result = new UgsRelayHostResult
                {
                    Success = true,
                    JoinCode = joinCode,
                    MaxPlayers = maxPlayers,
                    Allocation = allocation
                };

#if UNITY_NETWORKING_TRANSPORT
                if (!TryPopulateHostServerData(result, allocation))
                {
                    return new UgsRelayHostResult
                    {
                        Success = false,
                        Error = "Relay allocation was created but RelayServerData could not be built; transport cannot connect.",
                        JoinCode = joinCode,
                        MaxPlayers = maxPlayers,
                        Allocation = allocation,
                        HasServerData = false
                    };
                }
#endif

                return result;
            }
            catch (Exception ex)
            {
                return UgsRelayHostResult.Failed($"Relay host allocation failed: {ex.Message}");
            }
#else
            await Task.CompletedTask.ConfigureAwait(false);
            return UgsRelayHostResult.Failed(
                "Unity Relay is unavailable. Install com.unity.services.relay and define UNITY_SERVICES_RELAY.");
#endif
        }

        /// <summary>
        /// Joins an existing Relay allocation using a join code and returns connection data.
        /// </summary>
        /// <param name="joinCode">Join code returned by the host.</param>
        public async Task<UgsRelayJoinResult> JoinByCodeAsync(string joinCode)
        {
            if (string.IsNullOrWhiteSpace(joinCode))
            {
                return UgsRelayJoinResult.Failed("joinCode is required.");
            }

            string normalizedJoinCode = joinCode.Trim();

#if UNITY_SERVICES_RELAY
            try
            {
                JoinAllocation joinAllocation = await RelayService.Instance.JoinAllocationAsync(normalizedJoinCode).ConfigureAwait(false);
                if (joinAllocation == null)
                {
                    return UgsRelayJoinResult.Failed("Relay join allocation returned null.", normalizedJoinCode);
                }

                var result = new UgsRelayJoinResult
                {
                    Success = true,
                    JoinCode = normalizedJoinCode,
                    JoinAllocation = joinAllocation
                };

#if UNITY_NETWORKING_TRANSPORT
                if (!TryPopulateClientServerData(result, joinAllocation))
                {
                    return new UgsRelayJoinResult
                    {
                        Success = false,
                        Error = "Relay join succeeded but RelayServerData could not be built; transport cannot connect.",
                        JoinCode = normalizedJoinCode,
                        JoinAllocation = joinAllocation,
                        HasServerData = false
                    };
                }
#endif

                return result;
            }
            catch (Exception ex)
            {
                return UgsRelayJoinResult.Failed($"Relay join failed: {ex.Message}", normalizedJoinCode);
            }
#else
            await Task.CompletedTask.ConfigureAwait(false);
            return UgsRelayJoinResult.Failed(
                "Unity Relay is unavailable. Install com.unity.services.relay and define UNITY_SERVICES_RELAY.",
                normalizedJoinCode);
#endif
        }

#if UNITY_SERVICES_RELAY && UNITY_NETWORKING_TRANSPORT
        private static bool TryPopulateHostServerData(UgsRelayHostResult result, Allocation allocation)
        {
            try
            {
                result.ServerData = allocation.ToRelayServerData("dtls");
                result.HasServerData = true;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsRelayService] Failed to build host RelayServerData: {ex.Message}");
                result.HasServerData = false;
                return false;
            }
        }

        private static bool TryPopulateClientServerData(UgsRelayJoinResult result, JoinAllocation joinAllocation)
        {
            try
            {
                result.ServerData = joinAllocation.ToRelayServerData("dtls");
                result.HasServerData = true;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsRelayService] Failed to build client RelayServerData: {ex.Message}");
                result.HasServerData = false;
                return false;
            }
        }
#endif
    }
}
