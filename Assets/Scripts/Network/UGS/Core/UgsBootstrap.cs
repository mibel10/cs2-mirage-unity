using System;
using System.Threading.Tasks;
using UnityEngine;

#if UNITY_SERVICES_CORE
using Unity.Services.Core;
using Unity.Services.Core.Environments;
#endif
#if UNITY_SERVICES_AUTHENTICATION
using Unity.Services.Authentication;
#endif

namespace CS2Prototype.Network.UGS.Core
{
    /// <summary>
    /// Initialization states exposed by <see cref="UgsBootstrap"/>.
    /// Mirrors the Unity Services lifecycle while remaining compile-safe when UGS packages are absent.
    /// </summary>
    public enum UgsInitializationState
    {
        NotInitialized = 0,
        Initializing = 1,
        Initialized = 2,
        Failed = 3
    }

    /// <summary>
    /// Bootstraps Unity Gaming Services for the CS2 prototype.
    /// Handles already-initialized services, exposes state/events, and logs failures.
    /// </summary>
    [DisallowMultipleComponent]
    public class UgsBootstrap : MonoBehaviour
    {
        public static UgsBootstrap Instance { get; private set; }

        [Header("Config")]
        [SerializeField] private UgsConfig config = UgsConfig.CreateDefault();

        public static event Action OnInitialized;
        public static event Action<string> OnInitializationFailed;
        public static event Action<UgsInitializationState> OnStateChanged;

        public static UgsInitializationState State { get; private set; } = UgsInitializationState.NotInitialized;
        public static bool IsInitialized => State == UgsInitializationState.Initialized;
        public static bool IsInitializing => State == UgsInitializationState.Initializing;
        public static string LastError { get; private set; } = string.Empty;
        public static UgsConfig ActiveConfig { get; private set; } = UgsConfig.CreateDefault();

        private static Task<bool> _initializationTask;

        public UgsConfig Config => config ??= UgsConfig.CreateDefault();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            ActiveConfig = Config.Clone();
            SyncStateFromServices();
        }

        private async void Start()
        {
            if (Config.InitializeOnStartup)
            {
                await InitializeAsync(Config);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                // Static state/events must not outlive the singleton: stale subscribers and a stale
                // Initialized state would make later InitializeAsync calls no-op without initializing.
                OnInitialized = null;
                OnInitializationFailed = null;
                OnStateChanged = null;
                _initializationTask = null;
                State = UgsInitializationState.NotInitialized;
                LastError = string.Empty;
                ActiveConfig = UgsConfig.CreateDefault();
            }
        }

        /// <summary>
        /// Initializes Unity Services asynchronously. Safe to call multiple times.
        /// </summary>
        public static Task<bool> InitializeAsync(UgsConfig configOverride = null)
        {
            if (IsInitialized)
            {
                LogVerbose("Unity Services already initialized.");
                return Task.FromResult(true);
            }

            if (_initializationTask != null && !_initializationTask.IsCompleted)
            {
                return _initializationTask;
            }

            _initializationTask = InitializeInternalAsync(configOverride);
            return _initializationTask;
        }

        private static async Task<bool> InitializeInternalAsync(UgsConfig configOverride)
        {
            UgsConfig effectiveConfig = (configOverride ?? ActiveConfig ?? UgsConfig.CreateDefault()).Clone();
            ActiveConfig = effectiveConfig;
            LastError = string.Empty;

            if (IsInitialized)
            {
                SetState(UgsInitializationState.Initialized);
                return true;
            }

            SetState(UgsInitializationState.Initializing);

#if UNITY_SERVICES_CORE
            try
            {
                if (UnityServices.State == ServicesInitializationState.Initialized)
                {
                    SetState(UgsInitializationState.Initialized);
                    LogInfo("Unity Services were already initialized.");
                    InvokeInitializedSafely();
                    return true;
                }

                if (UnityServices.State == ServicesInitializationState.Initializing)
                {
                    LogVerbose("Unity Services initialization already in progress; awaiting completion.");
                    await WaitForUnityServicesInitializationAsync();
                    if (UnityServices.State == ServicesInitializationState.Initialized)
                    {
                        SetState(UgsInitializationState.Initialized);
                        LogInfo("Unity Services initialization completed.");
                        InvokeInitializedSafely();
                        return true;
                    }
                    if (UnityServices.State == ServicesInitializationState.Initializing)
                    {
                        // Wait window exhausted while still initializing: do not start a second InitializeAsync.
                        HandleInitializationFailure("Unity Services initialization did not complete within the wait window.", null);
                        return false;
                    }
                }

                InitializationOptions options = BuildInitializationOptions(effectiveConfig);
                LogInfo($"Initializing Unity Services (environment='{effectiveConfig.EnvironmentName}', profile='{effectiveConfig.ProfileName}', useUGSNetworking={effectiveConfig.UseUGSNetworking}).");

                if (options != null)
                {
                    await UnityServices.InitializeAsync(options);
                }
                else
                {
                    await UnityServices.InitializeAsync();
                }

                if (UnityServices.State == ServicesInitializationState.Initialized)
                {
                    SetState(UgsInitializationState.Initialized);
                    LogInfo("Unity Services initialized successfully.");
                    InvokeInitializedSafely();
                    return true;
                }

                string unexpectedState = $"Unity Services initialization ended in unexpected state: {UnityServices.State}.";
                HandleInitializationFailure(unexpectedState, null);
                return false;
            }
            catch (Exception ex)
            {
                HandleInitializationFailure("Unity Services initialization failed.", ex);
                return false;
            }
#else
            try
            {
                await Task.Yield();
                string message = "Unity Services Core package is not available; UGS bootstrap is running in stub mode.";
                LastError = message;
                SetState(UgsInitializationState.NotInitialized);
                Debug.LogWarning($"[UgsBootstrap] {message}");
                return false;
            }
            catch (Exception ex)
            {
                HandleInitializationFailure("UGS bootstrap stub failed.", ex);
                return false;
            }
#endif
        }

#if UNITY_SERVICES_CORE
        private static InitializationOptions BuildInitializationOptions(UgsConfig effectiveConfig)
        {
            InitializationOptions options = new InitializationOptions();

            if (!string.IsNullOrWhiteSpace(effectiveConfig.EnvironmentName))
            {
                options.SetEnvironmentName(effectiveConfig.EnvironmentName);
            }

            if (!string.IsNullOrWhiteSpace(effectiveConfig.ProfileName))
            {
#if UNITY_SERVICES_AUTHENTICATION
                options.SetProfile(effectiveConfig.ProfileName);
#else
                options.SetOption("com.unity.services.core.profile", effectiveConfig.ProfileName);
#endif
            }

            return options;
        }

        private static async Task WaitForUnityServicesInitializationAsync()
        {
            const int maxAttempts = 120;
            const int delayMs = 100;

            for (int i = 0; i < maxAttempts; i++)
            {
                ServicesInitializationState state = UnityServices.State;
                if (state == ServicesInitializationState.Initialized ||
                    state == ServicesInitializationState.Uninitialized)
                {
                    return;
                }

                await Task.Delay(delayMs);
            }
        }
#endif

        private static void SyncStateFromServices()
        {
#if UNITY_SERVICES_CORE
            UgsInitializationState previous = State;
            switch (UnityServices.State)
            {
                case ServicesInitializationState.Initialized:
                    SetState(UgsInitializationState.Initialized);
                    if (previous != UgsInitializationState.Initialized)
                        InvokeInitializedSafely();
                    break;
                case ServicesInitializationState.Initializing:
                    SetState(UgsInitializationState.Initializing);
                    break;
                default:
                    if (State == UgsInitializationState.Initialized || State == UgsInitializationState.Initializing || State == UgsInitializationState.Failed)
                    {
                        SetState(UgsInitializationState.NotInitialized);
                    }
                    break;
            }
#endif
        }

        private static void HandleInitializationFailure(string message, Exception ex)
        {
            LastError = ex != null ? $"{message} {ex.Message}" : message;
            SetState(UgsInitializationState.Failed);

            if (ex != null)
            {
                Debug.LogError($"[UgsBootstrap] {message}\n{ex}");
            }
            else
            {
                Debug.LogError($"[UgsBootstrap] {message}");
            }

            InvokeInitializationFailedSafely(LastError);
        }

        private static void SetState(UgsInitializationState newState)
        {
            if (State == newState)
            {
                return;
            }

            State = newState;
            if (OnStateChanged == null)
                return;
            // Isolate each subscriber: one throwing handler must not block the others or fault initialization.
            foreach (Action<UgsInitializationState> handler in OnStateChanged.GetInvocationList())
            {
                try { handler(State); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }

        private static void InvokeInitializedSafely()
        {
            if (OnInitialized == null)
                return;
            foreach (Action handler in OnInitialized.GetInvocationList())
            {
                try { handler(); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }

        private static void InvokeInitializationFailedSafely(string error)
        {
            if (OnInitializationFailed == null)
                return;
            foreach (Action<string> handler in OnInitializationFailed.GetInvocationList())
            {
                try { handler(error); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }

        private static void LogInfo(string message)
        {
            Debug.Log($"[UgsBootstrap] {message}");
        }

        private static void LogVerbose(string message)
        {
            if (ActiveConfig != null && ActiveConfig.VerboseLogging)
            {
                Debug.Log($"[UgsBootstrap] {message}");
            }
        }
    }
}
