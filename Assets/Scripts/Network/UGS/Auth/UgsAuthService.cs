using System;
using System.Threading.Tasks;
using UnityEngine;

#if UNITY_SERVICES_AUTHENTICATION
using Unity.Services.Authentication;
using Unity.Services.Core;
#endif

namespace CS2Prototype.Network.UGS.Auth
{
    /// <summary>
    /// Wraps Unity Gaming Services Authentication for anonymous sign-in and player profile management.
    /// </summary>
    public class UgsAuthService
    {
        /// <summary>Raised when the player successfully signs in.</summary>
        public event Action SignedIn;

        /// <summary>Raised when the player signs out or the session expires.</summary>
        public event Action SignedOut;

        /// <summary>Raised when sign-in fails. Provides the error message.</summary>
        public event Action<string> SignInFailed;

        /// <summary>Raised when the display name changes. Provides the new name.</summary>
        public event Action<string> DisplayNameChanged;

#if UNITY_SERVICES_AUTHENTICATION
        private bool _eventsSubscribed;

        private static bool IsCoreInitialized()
        {
            try
            {
                return UnityServices.State == ServicesInitializationState.Initialized;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryGetAuthService(out IAuthenticationService service)
        {
            service = null;
            if (!IsCoreInitialized())
                return false;

            try
            {
                service = AuthenticationService.Instance;
                return service != null;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Whether the player is currently signed in.</summary>
        public bool IsSignedIn => TryGetAuthService(out IAuthenticationService auth) && auth.IsAuthorized;

        private static Task<bool> _signIn;
        private static readonly object _signInLock = new object();
        public static async Task<bool> EnsureAuthorizedAsync()
        {
            if (!await CS2Prototype.Network.UGS.Core.UgsBootstrap.InitializeAsync()) return false;
            if (!TryGetAuthService(out IAuthenticationService auth)) return false;
            if (auth.IsAuthorized) return true;
            Task<bool> signInTask;
            lock (_signInLock)
            {
                if (_signIn == null || _signIn.IsCompleted) _signIn = RenewAsync();
                signInTask = _signIn;
            }
            return await signInTask;
        }

        private static async Task<bool> RenewAsync()
        {
            try
            {
                if (!TryGetAuthService(out IAuthenticationService auth)) return false;
                await auth.SignInAnonymouslyAsync();
                return auth.IsAuthorized;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsAuthService] Anonymous sign-in attempt failed: {ex.Message}");
                return false;
            }
        }

        // True when the current session is anonymous (or anonymity cannot be proven).
        // Reflection keeps this compile-safe across Authentication SDK versions; unknown
        // is treated as anonymous so callers never take a blind-success shortcut.
        private static bool IsAnonymousSession(IAuthenticationService auth)
        {
            try
            {
                var prop = auth.GetType().GetProperty("IsAnonymous");
                if (prop != null && prop.PropertyType == typeof(bool))
                {
                    object value = prop.GetValue(auth);
                    if (value is bool b) return b;
                }
            }
            catch
            {
                // Fall through to the safe default below.
            }

            return true;
        }

        /// <summary>The current player's ID, or empty string when not signed in.</summary>
        public string PlayerId
        {
            get
            {
                try
                {
                    return IsSignedIn ? AuthenticationService.Instance.PlayerId ?? string.Empty : string.Empty;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[UgsAuthService] Failed to read PlayerId: {ex.Message}");
                    return string.Empty;
                }
            }
        }

        /// <summary>The current player's display name, or empty string when unavailable.</summary>
        public string DisplayName
        {
            get
            {
                try
                {
                    if (!IsSignedIn)
                        return string.Empty;

                    string name = AuthenticationService.Instance.PlayerName;
                    return string.IsNullOrWhiteSpace(name) ? string.Empty : name;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[UgsAuthService] Failed to read DisplayName: {ex.Message}");
                    return string.Empty;
                }
            }
        }

        /// <summary>
        /// Signs in anonymously. No-op if already signed in.
        /// </summary>
        public async Task<bool> SignInAnonymouslyAsync()
        {
            try
            {
                if (!TryGetAuthService(out IAuthenticationService auth))
                {
                    const string message = "AuthenticationService.Instance is unavailable. Ensure Unity Services are initialized.";
                    Debug.LogError($"[UgsAuthService] {message}");
                    SignInFailed?.Invoke(message);
                    return false;
                }

                SubscribeToAuthEvents();
                if (auth.IsAuthorized)
                {
                    Debug.Log("[UgsAuthService] Already signed in.");
                    return true;
                }

                SubscribeToAuthEvents();
                if (!await EnsureAuthorizedAsync())
                {
                    const string message = "Anonymous sign-in failed. Check the connection and try again.";
                    Debug.LogWarning($"[UgsAuthService] {message}");
                    SignInFailed?.Invoke(message);
                    return false;
                }

                Debug.Log("[UgsAuthService] Signed in anonymously.");
                SignedIn?.Invoke();
                return true;
            }
            catch (AuthenticationException ex)
            {
                Debug.LogError($"[UgsAuthService] Authentication failed: {ex.ErrorCode} - {ex.Message}");
                SignInFailed?.Invoke($"{ex.ErrorCode}: {ex.Message}");
                return false;
            }
            catch (RequestFailedException ex)
            {
                Debug.LogError($"[UgsAuthService] Request failed: {ex.ErrorCode} - {ex.Message}");
                SignInFailed?.Invoke($"{ex.ErrorCode}: {ex.Message}");
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UgsAuthService] Unexpected sign-in error: {ex}");
                SignInFailed?.Invoke(ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Updates the player's display name. Requires an active signed-in session.
        /// </summary>
        public async Task<bool> SetDisplayNameAsync(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                Debug.LogWarning("[UgsAuthService] Cannot set an empty display name.");
                return false;
            }

            try
            {
                if (!IsSignedIn)
                {
                    Debug.LogWarning("[UgsAuthService] Cannot set display name: not signed in.");
                    return false;
                }

                string sanitized = displayName.Trim();
                await AuthenticationService.Instance.UpdatePlayerNameAsync(sanitized);

                string confirmedName = DisplayName;
                if (string.IsNullOrEmpty(confirmedName))
                    confirmedName = sanitized;

                Debug.Log($"[UgsAuthService] Display name updated: {confirmedName}");
                DisplayNameChanged?.Invoke(confirmedName);
                return true;
            }
            catch (AuthenticationException ex)
            {
                Debug.LogError($"[UgsAuthService] Failed to set display name: {ex.ErrorCode} - {ex.Message}");
                return false;
            }
            catch (RequestFailedException ex)
            {
                Debug.LogError($"[UgsAuthService] Failed to set display name: {ex.ErrorCode} - {ex.Message}");
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UgsAuthService] Unexpected error setting display name: {ex}");
                return false;
            }
        }

        /// <summary>
        /// Signs up a new player with username and password.
        /// </summary>
        public async Task<bool> SignUpWithUsernamePasswordAsync(string username, string password)
        {
            try
            {
                if (!TryGetAuthService(out IAuthenticationService auth))
                {
                    const string message = "AuthenticationService.Instance is unavailable. Ensure Unity Services are initialized.";
                    Debug.LogError($"[UgsAuthService] {message}");
                    SignInFailed?.Invoke(message);
                    return false;
                }

                if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                {
                    const string message = "Username and password are required.";
                    Debug.LogWarning($"[UgsAuthService] {message}");
                    SignInFailed?.Invoke(message);
                    return false;
                }

                SubscribeToAuthEvents();
                if (auth.IsSignedIn)
                {
                    if (!IsAnonymousSession(auth))
                    {
                        Debug.Log("[UgsAuthService] Already signed in with a non-anonymous account.");
                        return true;
                    }

                    // Never blind-success on an anonymous session: link the credentials to it.
                    await auth.LinkWithUsernamePasswordAsync(username.Trim(), password);
                    Debug.Log("[UgsAuthService] Linked username/password to the anonymous account.");
                    SignedIn?.Invoke();
                    return true;
                }

                await auth.SignUpWithUsernamePasswordAsync(username.Trim(), password);
                Debug.Log("[UgsAuthService] Signed up with username/password.");
                SignedIn?.Invoke();
                return true;
            }
            catch (AuthenticationException ex)
            {
                Debug.LogError($"[UgsAuthService] Username/password sign-up failed: {ex.ErrorCode} - {ex.Message}");
                SignInFailed?.Invoke($"{ex.ErrorCode}: {ex.Message}");
                return false;
            }
            catch (RequestFailedException ex)
            {
                Debug.LogError($"[UgsAuthService] Username/password sign-up request failed: {ex.ErrorCode} - {ex.Message}");
                SignInFailed?.Invoke($"{ex.ErrorCode}: {ex.Message}");
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UgsAuthService] Unexpected username/password sign-up error: {ex}");
                SignInFailed?.Invoke(ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Signs in an existing player with username and password.
        /// </summary>
        public async Task<bool> SignInWithUsernamePasswordAsync(string username, string password)
        {
            try
            {
                if (!TryGetAuthService(out IAuthenticationService auth))
                {
                    const string message = "AuthenticationService.Instance is unavailable. Ensure Unity Services are initialized.";
                    Debug.LogError($"[UgsAuthService] {message}");
                    SignInFailed?.Invoke(message);
                    return false;
                }

                if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                {
                    const string message = "Username and password are required.";
                    Debug.LogWarning($"[UgsAuthService] {message}");
                    SignInFailed?.Invoke(message);
                    return false;
                }

                SubscribeToAuthEvents();
                if (auth.IsSignedIn)
                {
                    if (!IsAnonymousSession(auth))
                    {
                        Debug.Log("[UgsAuthService] Already signed in with a non-anonymous account.");
                        return true;
                    }

                    // An anonymous session must never be reported as a username/password
                    // sign-in success: the supplied credentials were never authenticated.
                    const string message = "An anonymous session is active. Sign out or link the account before signing in with username/password.";
                    Debug.LogWarning($"[UgsAuthService] {message}");
                    SignInFailed?.Invoke(message);
                    return false;
                }

                await auth.SignInWithUsernamePasswordAsync(username.Trim(), password);
                Debug.Log("[UgsAuthService] Signed in with username/password.");
                SignedIn?.Invoke();
                return true;
            }
            catch (AuthenticationException ex)
            {
                Debug.LogError($"[UgsAuthService] Username/password sign-in failed: {ex.ErrorCode} - {ex.Message}");
                SignInFailed?.Invoke($"{ex.ErrorCode}: {ex.Message}");
                return false;
            }
            catch (RequestFailedException ex)
            {
                Debug.LogError($"[UgsAuthService] Username/password sign-in request failed: {ex.ErrorCode} - {ex.Message}");
                SignInFailed?.Invoke($"{ex.ErrorCode}: {ex.Message}");
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UgsAuthService] Unexpected username/password sign-in error: {ex}");
                SignInFailed?.Invoke(ex.Message);
                return false;
            }
        }

        private void SubscribeToAuthEvents()
        {
            if (_eventsSubscribed)
                return;

            if (!TryGetAuthService(out IAuthenticationService auth))
                return;

            auth.SignedOut += OnSignedOut;
            auth.Expired += OnSessionExpired;
            _eventsSubscribed = true;
        }

        /// <summary>Removes this instance's subscription from the Authentication singleton. Callers that own an instance should call this on teardown.</summary>
        public void UnsubscribeFromAuthEvents()
        {
            if (!_eventsSubscribed)
                return;

            if (TryGetAuthService(out IAuthenticationService auth))
            {
                auth.SignedOut -= OnSignedOut;
                auth.Expired -= OnSessionExpired;
            }

            _eventsSubscribed = false;
        }

        private void OnSignedOut()
        {
            Debug.Log("[UgsAuthService] Signed out.");
            SignedOut?.Invoke();
        }

        private void OnSessionExpired()
        {
            Debug.LogWarning("[UgsAuthService] Session expired.");
            SignedOut?.Invoke();
        }
#else
        public static Task<bool> EnsureAuthorizedAsync() => Task.FromResult(false);
        /// <summary>Whether the player is currently signed in.</summary>
        public bool IsSignedIn => false;

        public void UnsubscribeFromAuthEvents() { }

        /// <summary>The current player's ID, or empty string when not signed in.</summary>
        public string PlayerId => string.Empty;

        /// <summary>The current player's display name, or empty string when unavailable.</summary>
        public string DisplayName => string.Empty;

        /// <summary>
        /// Signs in anonymously. No-op if already signed in.
        /// </summary>
        public Task<bool> SignInAnonymouslyAsync()
        {
            const string message = "Unity Authentication package is not available (UNITY_SERVICES_AUTHENTICATION not defined).";
            Debug.LogError($"[UgsAuthService] {message}");
            SignInFailed?.Invoke(message);
            return Task.FromResult(false);
        }

        /// <summary>
        /// Updates the player's display name. Requires an active signed-in session.
        /// </summary>
        public Task<bool> SetDisplayNameAsync(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                Debug.LogWarning("[UgsAuthService] Cannot set an empty display name.");
                return Task.FromResult(false);
            }

            Debug.LogWarning("[UgsAuthService] Cannot set display name: Unity Authentication package is not available.");
            return Task.FromResult(false);
        }

        public Task<bool> SignUpWithUsernamePasswordAsync(string username, string password)
        {
            const string message = "Unity Authentication package is not available (UNITY_SERVICES_AUTHENTICATION not defined).";
            Debug.LogError($"[UgsAuthService] {message}");
            SignInFailed?.Invoke(message);
            return Task.FromResult(false);
        }

        public Task<bool> SignInWithUsernamePasswordAsync(string username, string password)
        {
            const string message = "Unity Authentication package is not available (UNITY_SERVICES_AUTHENTICATION not defined).";
            Debug.LogError($"[UgsAuthService] {message}");
            SignInFailed?.Invoke(message);
            return Task.FromResult(false);
        }
#endif
    }
}
