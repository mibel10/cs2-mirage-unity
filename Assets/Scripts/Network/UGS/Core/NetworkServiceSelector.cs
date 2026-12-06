using System;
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
            // the interface to a specific UGS SDK type.
            PropertyInfo availableProp = ugsService.GetType().GetProperty("IsAvailable", BindingFlags.Public | BindingFlags.Instance);
            if (availableProp != null && availableProp.PropertyType == typeof(bool))
            {
                object value = availableProp.GetValue(ugsService);
                return value is bool b && b;
            }

            return true;
        }

        private static bool IsUgsNetworkingEnabled()
        {
            if (MirageMatchPoolSelection.Current == MirageMatchPool.Protected) return false;
            if (UgsBootstrap.ActiveConfig != null && UgsBootstrap.ActiveConfig.UseUGSNetworking)
                return true;

            if (UgsBootstrap.Instance != null && UgsBootstrap.Instance.Config != null && UgsBootstrap.Instance.Config.UseUGSNetworking)
                return true;

            // Compile-safe lookup: UgsConfig may also expose a static UseUGSNetworking flag.
            Type configType = Type.GetType("CS2Prototype.Network.UGS.Core.UgsConfig, Assembly-CSharp")
                ?? Type.GetType("CS2Prototype.Network.UGS.Core.UgsConfig");

            if (configType == null)
            {
                // Fallback: scan loaded assemblies for the expected config type name.
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    configType = asm.GetType("CS2Prototype.Network.UGS.Core.UgsConfig");
                    if (configType != null) break;
                }
            }

            if (configType == null) return false;

            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.IgnoreCase;

            PropertyInfo prop = configType.GetProperty("UseUGSNetworking", flags);
            if (prop != null && prop.PropertyType == typeof(bool))
            {
                object value = prop.GetValue(null);
                return value is bool b && b;
            }

            FieldInfo field = configType.GetField("UseUGSNetworking", flags);
            if (field != null && field.FieldType == typeof(bool))
            {
                object value = field.GetValue(null);
                return value is bool b && b;
            }

            return false;
        }
    }
}
