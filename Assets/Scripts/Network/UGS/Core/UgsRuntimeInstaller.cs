using System;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;

namespace CS2Prototype.Network.UGS.Core
{
    /// <summary>
    /// Minimal runtime installer that wires UGS bootstrap/auth when enabled by config.
    /// Compile-safe: uses reflection so missing UGS types do not break compilation.
    /// </summary>
    public class UgsRuntimeInstaller : MonoBehaviour
    {
        private static bool s_attempted;

        private void Awake()
        {
            TryInitializeIfEnabled();
        }

        /// <summary>
        /// Initializes UGS runtime when UgsConfig.UseUGSNetworking is enabled.
        /// Safe to call multiple times; initialization is attempted once per domain/load.
        /// </summary>
        public static void TryInitializeIfEnabled()
        {
            if (s_attempted)
                return;

            if (!IsUgsNetworkingEnabled())
                return;

            s_attempted = true;
            TryInitializeUgsBootstrap();
        }

        private static bool IsUgsNetworkingEnabled()
        {
            if (UgsBootstrap.ActiveConfig != null && UgsBootstrap.ActiveConfig.UseUGSNetworking)
                return true;

            if (UgsBootstrap.Instance != null && UgsBootstrap.Instance.Config != null && UgsBootstrap.Instance.Config.UseUGSNetworking)
                return true;

            try
            {
                Type configType = FindType("CS2Prototype.Network.UGS.Core.UgsConfig") ?? FindType("UgsConfig");
                if (configType == null)
                    return false;

                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy;

                PropertyInfo prop = configType.GetProperty("UseUGSNetworking", flags);
                if (prop != null && prop.PropertyType == typeof(bool))
                {
                    object value = prop.GetValue(null);
                    return value is bool enabled && enabled;
                }

                FieldInfo field = configType.GetField("UseUGSNetworking", flags);
                if (field != null && field.FieldType == typeof(bool))
                {
                    object value = field.GetValue(null);
                    return value is bool enabled && enabled;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsRuntimeInstaller] Failed to read UgsConfig.UseUGSNetworking: {ex.Message}");
            }

            return false;
        }

        private static void TryInitializeUgsBootstrap()
        {
            // The concrete bootstrap is part of this assembly. Optional C# parameters are
            // still parameters to reflection; Type.EmptyTypes never found InitializeAsync.
            ObserveAsyncResult(UgsBootstrap.InitializeAsync(UgsBootstrap.ActiveConfig), "InitializeAsync");
        }

        private static void LegacyInitializeUgsBootstrap()
        {
            try
            {
                Type bootstrapType = FindType("CS2Prototype.Network.UGS.Core.UgsBootstrap") ?? FindType("UgsBootstrap");
                if (bootstrapType == null)
                {
                    Debug.LogWarning("[UgsRuntimeInstaller] UGS networking enabled but UgsBootstrap type was not found.");
                    return;
                }

                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy;
                string[] methodNames = { "InitializeAsync", "Initialize", "BootstrapAsync", "Bootstrap", "InitAsync", "Init" };

                for (int i = 0; i < methodNames.Length; i++)
                {
                    MethodInfo method = bootstrapType.GetMethod(methodNames[i], flags, null, Type.EmptyTypes, null);
                    if (method == null)
                        continue;

                    object result = method.Invoke(null, null);
                    ObserveAsyncResult(result, methodNames[i]);
                    Debug.Log($"[UgsRuntimeInstaller] Invoked UgsBootstrap.{methodNames[i]}().");
                    return;
                }

                Debug.LogWarning("[UgsRuntimeInstaller] UGS networking enabled but no supported UgsBootstrap initialization method was found.");
            }
            catch (TargetInvocationException ex)
            {
                Exception inner = ex.InnerException ?? ex;
                Debug.LogError($"[UgsRuntimeInstaller] UgsBootstrap initialization failed: {inner.Message}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UgsRuntimeInstaller] Failed to initialize UGS bootstrap: {ex.Message}");
            }
        }

        private static void ObserveAsyncResult(object result, string methodName)
        {
            if (!(result is Task task))
                return;

            try
            {
                TaskScheduler scheduler = TaskScheduler.FromCurrentSynchronizationContext();
                task.ContinueWith(t =>
                {
                    if (t.Exception != null)
                    {
                        Exception inner = t.Exception.InnerException ?? t.Exception;
                        Debug.LogError($"[UgsRuntimeInstaller] UgsBootstrap.{methodName}() failed: {inner.Message}");
                    }
                }, scheduler);
            }
            catch
            {
                task.ContinueWith(t =>
                {
                    if (t.Exception != null)
                    {
                        Exception inner = t.Exception.InnerException ?? t.Exception;
                        Debug.LogError($"[UgsRuntimeInstaller] UgsBootstrap.{methodName}() failed: {inner.Message}");
                    }
                }, TaskContinuationOptions.OnlyOnFaulted);
            }
        }

        private static Type FindType(string name)
        {
            Type type = Type.GetType(name);
            if (type != null)
                return type;

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Assembly assembly = assemblies[i];
                try
                {
                    type = assembly.GetType(name);
                    if (type != null)
                        return type;
                }
                catch
                {
                    // Ignore assembly inspection failures and continue searching.
                }
            }

            return null;
        }
    }
}
