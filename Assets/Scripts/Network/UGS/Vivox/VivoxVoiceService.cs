using System;
using System.Threading.Tasks;
using UnityEngine;

#if VIVOX
using Unity.Services.Vivox;
#endif

namespace CS2Prototype.Network.UGS.Vivox
{
    /// <summary>
    /// Compile-safe wrapper around Unity Vivox v16+ (<c>VivoxService.Instance</c>).
    /// Provides initialize, login, join channel, leave, and logout operations.
    /// When the VIVOX scripting define or Vivox package is unavailable, methods return
    /// safe failure results without throwing.
    /// </summary>
    public sealed class VivoxVoiceService
    {
        /// <summary>Raised when Vivox initialization completes successfully.</summary>
        public event Action Initialized;

        /// <summary>Raised when initialization fails. Provides the error message.</summary>
        public event Action<string> InitializationFailed;

        /// <summary>Raised when the local user logs in successfully.</summary>
        public event Action LoggedIn;

        /// <summary>Raised when the local user logs out.</summary>
        public event Action LoggedOut;

        /// <summary>Raised when a channel join completes successfully. Provides the channel name.</summary>
        public event Action<string> ChannelJoined;

        /// <summary>Raised when a channel leave completes successfully. Provides the channel name.</summary>
        public event Action<string> ChannelLeft;

        /// <summary>Raised when a Vivox operation fails. Provides the operation name and error message.</summary>
        public event Action<string, string> OperationFailed;

#if VIVOX
        private bool _initialized;
        private string _currentChannelName = string.Empty;

        /// <summary>Whether Vivox has been initialized.</summary>
        public bool IsInitialized
        {
            get
            {
                try
                {
                    return _initialized && VivoxService.Instance != null;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>Whether the local user is currently logged in to Vivox.</summary>
        public bool IsLoggedIn
        {
            get
            {
                try
                {
                    return VivoxService.Instance != null && VivoxService.Instance.IsLoggedIn;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>The name of the currently joined channel, or empty string if none.</summary>
        public string CurrentChannelName => _currentChannelName ?? string.Empty;

        /// <summary>
        /// Initializes the Vivox service. Safe to call multiple times.
        /// </summary>
        public async Task<bool> InitializeAsync()
        {
            try
            {
                if (VivoxService.Instance == null)
                {
                    const string message = "VivoxService.Instance is null. Ensure Unity Services are initialized and the Vivox package is installed.";
                    Debug.LogError($"[VivoxVoiceService] {message}");
                    InitializationFailed?.Invoke(message);
                    return false;
                }

                if (_initialized)
                {
                    Debug.Log("[VivoxVoiceService] Vivox already initialized.");
                    return true;
                }

                await VivoxService.Instance.InitializeAsync();
                _initialized = true;
                Debug.Log("[VivoxVoiceService] Vivox initialized successfully.");
                Initialized?.Invoke();
                return true;
            }
            catch (Exception ex)
            {
                string message = $"Vivox initialization failed: {ex.Message}";
                Debug.LogError($"[VivoxVoiceService] {message}\n{ex}");
                InitializationFailed?.Invoke(message);
                OperationFailed?.Invoke("Initialize", message);
                return false;
            }
        }

        /// <summary>
        /// Logs the local user into Vivox.
        /// </summary>
        /// <param name="displayName">Optional display name. Falls back to the player ID when empty.</param>
        public async Task<bool> LoginAsync(string displayName = null)
        {
            try
            {
                if (!EnsureInitialized("Login"))
                {
                    return false;
                }

                if (VivoxService.Instance.IsLoggedIn)
                {
                    Debug.Log("[VivoxVoiceService] Already logged in to Vivox.");
                    return true;
                }

                LoginOptions options = new LoginOptions();
                if (!string.IsNullOrWhiteSpace(displayName))
                {
                    options.DisplayName = displayName.Trim();
                }

                await VivoxService.Instance.LoginAsync(options);
                Debug.Log($"[VivoxVoiceService] Logged in to Vivox as '{(string.IsNullOrWhiteSpace(displayName) ? "(default)" : displayName.Trim())}'.");
                LoggedIn?.Invoke();
                return true;
            }
            catch (Exception ex)
            {
                string message = $"Vivox login failed: {ex.Message}";
                Debug.LogError($"[VivoxVoiceService] {message}\n{ex}");
                OperationFailed?.Invoke("Login", message);
                return false;
            }
        }

        /// <summary>
        /// Joins a Vivox group channel. Leaves the current tracked channel first if different.
        /// </summary>
        /// <param name="channelName">The channel name to join.</param>
        public async Task<bool> JoinChannelAsync(string channelName)
        {
            if (string.IsNullOrWhiteSpace(channelName))
            {
                const string message = "Channel name is required.";
                Debug.LogWarning($"[VivoxVoiceService] {message}");
                OperationFailed?.Invoke("JoinChannel", message);
                return false;
            }

            string normalizedChannelName = channelName.Trim();

            try
            {
                if (!EnsureInitialized("JoinChannel"))
                {
                    return false;
                }

                if (!VivoxService.Instance.IsLoggedIn)
                {
                    const string message = "Cannot join channel: not logged in to Vivox.";
                    Debug.LogWarning($"[VivoxVoiceService] {message}");
                    OperationFailed?.Invoke("JoinChannel", message);
                    return false;
                }

                if (string.Equals(_currentChannelName, normalizedChannelName, StringComparison.Ordinal))
                {
                    Debug.Log($"[VivoxVoiceService] Already in channel '{normalizedChannelName}'.");
                    return true;
                }

                if (!string.IsNullOrEmpty(_currentChannelName))
                {
                    await LeaveChannelInternalAsync(_currentChannelName, false);
                }

                await VivoxService.Instance.JoinGroupChannelAsync(normalizedChannelName, ChatCapability.TextAndAudio);
                _currentChannelName = normalizedChannelName;
                Debug.Log($"[VivoxVoiceService] Joined channel '{normalizedChannelName}'.");
                ChannelJoined?.Invoke(normalizedChannelName);
                return true;
            }
            catch (Exception ex)
            {
                string message = $"Failed to join Vivox channel '{normalizedChannelName}': {ex.Message}";
                Debug.LogError($"[VivoxVoiceService] {message}\n{ex}");
                OperationFailed?.Invoke("JoinChannel", message);
                return false;
            }
        }

        /// <summary>
        /// Leaves the currently tracked channel, or a specific channel if provided.
        /// </summary>
        /// <param name="channelName">Optional channel name. When empty, leaves the tracked current channel.</param>
        public async Task<bool> LeaveChannelAsync(string channelName = null)
        {
            string targetChannel = string.IsNullOrWhiteSpace(channelName)
                ? _currentChannelName
                : channelName.Trim();

            if (string.IsNullOrEmpty(targetChannel))
            {
                Debug.Log("[VivoxVoiceService] LeaveChannelAsync called with no active channel.");
                return true;
            }

            try
            {
                if (!EnsureInitialized("LeaveChannel"))
                {
                    return false;
                }

                return await LeaveChannelInternalAsync(targetChannel, true);
            }
            catch (Exception ex)
            {
                string message = $"Failed to leave Vivox channel '{targetChannel}': {ex.Message}";
                Debug.LogError($"[VivoxVoiceService] {message}\n{ex}");
                OperationFailed?.Invoke("LeaveChannel", message);
                return false;
            }
        }

        /// <summary>
        /// Logs the local user out of Vivox. Attempts to leave the tracked channel first.
        /// </summary>
        public async Task<bool> LogoutAsync()
        {
            try
            {
                if (VivoxService.Instance == null)
                {
                    Debug.LogWarning("[VivoxVoiceService] Logout skipped: VivoxService.Instance is null.");
                    _initialized = false;
                    _currentChannelName = string.Empty;
                    return false;
                }

                if (!VivoxService.Instance.IsLoggedIn)
                {
                    Debug.Log("[VivoxVoiceService] Logout skipped: not logged in.");
                    _currentChannelName = string.Empty;
                    return true;
                }

                if (!string.IsNullOrEmpty(_currentChannelName))
                {
                    await LeaveChannelInternalAsync(_currentChannelName, false);
                }

                await VivoxService.Instance.LogoutAsync();
                _currentChannelName = string.Empty;
                Debug.Log("[VivoxVoiceService] Logged out of Vivox.");
                LoggedOut?.Invoke();
                return true;
            }
            catch (Exception ex)
            {
                string message = $"Vivox logout failed: {ex.Message}";
                Debug.LogError($"[VivoxVoiceService] {message}\n{ex}");
                OperationFailed?.Invoke("Logout", message);
                return false;
            }
        }

        private async Task<bool> LeaveChannelInternalAsync(string channelName, bool invokeEvent)
        {
            if (string.IsNullOrWhiteSpace(channelName))
            {
                return true;
            }

            try
            {
                await VivoxService.Instance.LeaveChannelAsync(channelName);
            }
            catch (Exception ex)
            {
                // If the service is no longer in the channel, treat it as a benign leave failure during cleanup.
                Debug.LogWarning($"[VivoxVoiceService] LeaveChannelAsync('{channelName}') reported: {ex.Message}");
                if (invokeEvent)
                {
                    throw;
                }
            }

            if (string.Equals(_currentChannelName, channelName, StringComparison.Ordinal))
            {
                _currentChannelName = string.Empty;
            }

            Debug.Log($"[VivoxVoiceService] Left channel '{channelName}'.");
            if (invokeEvent)
            {
                ChannelLeft?.Invoke(channelName);
            }

            return true;
        }

        private bool EnsureInitialized(string operation)
        {
            if (IsInitialized)
            {
                return true;
            }

            string message = $"Cannot {operation}: Vivox is not initialized.";
            Debug.LogWarning($"[VivoxVoiceService] {message}");
            OperationFailed?.Invoke(operation, message);
            return false;
        }
#else
        private string _currentChannelName = string.Empty;

        /// <summary>Whether Vivox has been initialized.</summary>
        public bool IsInitialized => false;

        /// <summary>Whether the local user is currently logged in to Vivox.</summary>
        public bool IsLoggedIn => false;

        /// <summary>The name of the currently joined channel, or empty string if none.</summary>
        public string CurrentChannelName => _currentChannelName ?? string.Empty;

        /// <summary>
        /// Initializes the Vivox service. Safe to call multiple times.
        /// </summary>
        public Task<bool> InitializeAsync()
        {
            const string message = "Vivox is unavailable. Install com.unity.services.vivox and define VIVOX.";
            Debug.LogError($"[VivoxVoiceService] {message}");
            InitializationFailed?.Invoke(message);
            OperationFailed?.Invoke("Initialize", message);
            return Task.FromResult(false);
        }

        /// <summary>
        /// Logs the local user into Vivox.
        /// </summary>
        /// <param name="displayName">Optional display name. Falls back to the player ID when empty.</param>
        public Task<bool> LoginAsync(string displayName = null)
        {
            const string message = "Vivox is unavailable. Install com.unity.services.vivox and define VIVOX.";
            Debug.LogWarning($"[VivoxVoiceService] {message}");
            OperationFailed?.Invoke("Login", message);
            return Task.FromResult(false);
        }

        /// <summary>
        /// Joins a Vivox group channel. Leaves the current tracked channel first if different.
        /// </summary>
        /// <param name="channelName">The channel name to join.</param>
        public Task<bool> JoinChannelAsync(string channelName)
        {
            if (string.IsNullOrWhiteSpace(channelName))
            {
                const string message = "Channel name is required.";
                Debug.LogWarning($"[VivoxVoiceService] {message}");
                OperationFailed?.Invoke("JoinChannel", message);
                return Task.FromResult(false);
            }

            const string unavailable = "Vivox is unavailable. Install com.unity.services.vivox and define VIVOX.";
            Debug.LogWarning($"[VivoxVoiceService] {unavailable}");
            OperationFailed?.Invoke("JoinChannel", unavailable);
            return Task.FromResult(false);
        }

        /// <summary>
        /// Leaves the currently tracked channel, or a specific channel if provided.
        /// </summary>
        /// <param name="channelName">Optional channel name. When empty, leaves the tracked current channel.</param>
        public Task<bool> LeaveChannelAsync(string channelName = null)
        {
            string targetChannel = string.IsNullOrWhiteSpace(channelName)
                ? _currentChannelName
                : channelName.Trim();

            if (string.IsNullOrEmpty(targetChannel))
            {
                Debug.Log("[VivoxVoiceService] LeaveChannelAsync called with no active channel.");
                return Task.FromResult(true);
            }

            const string message = "Vivox is unavailable. Install com.unity.services.vivox and define VIVOX.";
            Debug.LogWarning($"[VivoxVoiceService] {message}");
            OperationFailed?.Invoke("LeaveChannel", message);
            return Task.FromResult(false);
        }

        /// <summary>
        /// Logs the local user out of Vivox. Attempts to leave the tracked channel first.
        /// </summary>
        public Task<bool> LogoutAsync()
        {
            _currentChannelName = string.Empty;
            Debug.Log("[VivoxVoiceService] Logout skipped: Vivox is unavailable.");
            return Task.FromResult(true);
        }
#endif
    }
}