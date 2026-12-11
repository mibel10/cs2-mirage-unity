using System;
using System.Threading.Tasks;
using UnityEngine;

namespace CS2Prototype.Network.UGS.Core
{
    /// <summary>
    /// Minimal runtime installer that wires UGS bootstrap/auth when enabled by config.
    /// </summary>
    [DisallowMultipleComponent]
    public class UgsRuntimeInstaller : MonoBehaviour
    {
        private static bool s_attempted;

        private void Awake()
        {
            TryInitializeIfEnabled();
        }

        /// <summary>
        /// Initializes UGS runtime when UgsConfig.UseUGSNetworking is enabled.
        /// Safe to call multiple times; only a successful initialization is latched, so a
        /// failed attempt may be retried by a later Awake (InitializeAsync itself caches the in-flight task).
        /// </summary>
        public static void TryInitializeIfEnabled()
        {
            if (s_attempted)
                return;

            if (!IsUgsNetworkingEnabled())
                return;

            TryInitializeUgsBootstrap();
        }

        private static bool IsUgsNetworkingEnabled()
        {
            if (UgsBootstrap.ActiveConfig != null && UgsBootstrap.ActiveConfig.UseUGSNetworking)
                return true;

            if (UgsBootstrap.Instance != null && UgsBootstrap.Instance.Config != null && UgsBootstrap.Instance.Config.UseUGSNetworking)
                return true;

            return false;
        }

        private static void TryInitializeUgsBootstrap()
        {
            ObserveAsyncResult(UgsBootstrap.InitializeAsync(UgsBootstrap.ActiveConfig));
        }

        private static void ObserveAsyncResult(Task<bool> task)
        {
            if (task == null)
                return;

            try
            {
                TaskScheduler scheduler = TaskScheduler.FromCurrentSynchronizationContext();
                task.ContinueWith(t =>
                {
                    if (t.Exception != null)
                    {
                        Exception inner = t.Exception.InnerException ?? t.Exception;
                        Debug.LogError($"[UgsRuntimeInstaller] UgsBootstrap.InitializeAsync() failed: {inner.Message}");
                        return;
                    }

                    // Latch only on success; a failed/false attempt stays retryable on a later Awake.
                    if (t.Result)
                        s_attempted = true;
                }, scheduler);
            }
            catch
            {
                task.ContinueWith(t =>
                {
                    if (t.Exception != null)
                    {
                        Exception inner = t.Exception.InnerException ?? t.Exception;
                        Debug.LogError($"[UgsRuntimeInstaller] UgsBootstrap.InitializeAsync() failed: {inner.Message}");
                        return;
                    }

                    if (t.Result)
                        s_attempted = true;
                }, TaskContinuationOptions.OnlyOnFaulted);
            }
        }
    }
}
