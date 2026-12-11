using System.Reflection;
using CS2Prototype.Multiplayer;

namespace CS2Prototype.Network.UGS.Core
{
    /// <summary>
    /// Selects the network service implementation for GameManager.
    /// Prefers UGS when UgsConfig.UseUGSNetworking is enabled and a UGS service is available;
    /// otherwise falls back to the legacy service.
    /// </summary>
    public static class NetworkServiceSelector
    {
        /// <summary>
        /// Returns the selected service. Legacy is used when UGS is disabled/unavailable.
        /// </summary>
        public static INetworkGameService Select(INetworkGameService legacyService, INetworkGameService ugsService = null)
        {
            if (IsUgsNetworkingEnabled() && IsUgsServiceAvailable(ugsService))
            {
                return ugsService;
            }

            return legacyService;
        }

        /// <summary>
        /// Returns true when the selector would choose the UGS service.
        /// </summary>
        public static bool ShouldUseUgs(INetworkGameService ugsService = null)
        {
            return IsUgsNetworkingEnabled() && IsUgsServiceAvailable(ugsService);
        }

        private static bool IsUgsServiceAvailable(INetworkGameService ugsService)
        {
            if (ugsService == null) return false;

            // Allow implementations to expose an availability signal without hard-coupling
            // the interface to a specific UGS SDK type. Without the signal, fail closed.
            PropertyInfo availableProp = ugsService.GetType().GetProperty("IsAvailable", BindingFlags.Public | BindingFlags.Instance);
            if (availableProp != null && availableProp.PropertyType == typeof(bool))
            {
                try
                {
                    object value = availableProp.GetValue(ugsService);
                    return value is bool b && b;
                }
                catch
                {
                    return false;
                }
            }

            return false;
        }

        private static bool IsUgsNetworkingEnabled()
        {
            if (MirageMatchPoolSelection.Current == MirageMatchPool.Protected) return false;
            if (UgsBootstrap.ActiveConfig != null && UgsBootstrap.ActiveConfig.UseUGSNetworking)
                return true;

            if (UgsBootstrap.Instance != null && UgsBootstrap.Instance.Config != null && UgsBootstrap.Instance.Config.UseUGSNetworking)
                return true;

            return false;
        }
    }
}
