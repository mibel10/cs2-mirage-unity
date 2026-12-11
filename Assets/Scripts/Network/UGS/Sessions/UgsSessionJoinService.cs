using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

#if UNITY_SERVICES_MULTIPLAYER
using Unity.Services.Multiplayer;
#endif

namespace CS2Prototype.Network.UGS.Sessions
{
    /// <summary>
    /// Identifies how a session join was attempted.
    /// </summary>
    public enum UgsSessionJoinMethod
    {
        SessionId = 0,
        SessionCode = 1
    }

    /// <summary>
    /// Normalized error categories for session join operations.
    /// </summary>
    public enum UgsSessionJoinErrorCode
    {
        None = 0,
        InvalidArgument = 1,
        ServiceUnavailable = 2,
        SessionNotFound = 3,
        SessionLocked = 4,
        SessionFull = 5,
        PasswordRequired = 6,
        InvalidPassword = 7,
        AlreadyJoined = 8,
        NotAuthorized = 9,
        RateLimited = 10,
        NetworkError = 11,
        Cancelled = 12,
        Unknown = 13
    }

    /// <summary>
    /// Immutable-style result for a session join attempt.
    /// </summary>
    public sealed class UgsSessionJoinResult
    {
        public bool Success { get; set; }
        public UgsSessionJoinErrorCode ErrorCode { get; set; }
        public string Error { get; set; }
        public UgsSessionJoinMethod JoinMethod { get; set; }
        public string SessionId { get; set; }
        public string SessionCode { get; set; }
        public string SessionName { get; set; }
        public bool RequiresPassword { get; set; }
        public UgsSessionPasswordModalData PasswordModal { get; set; }

#if UNITY_SERVICES_MULTIPLAYER
        public ISession Session { get; set; }
#endif

        public static UgsSessionJoinResult Succeeded(
            UgsSessionJoinMethod joinMethod,
            string sessionId,
            string sessionCode,
            string sessionName
#if UNITY_SERVICES_MULTIPLAYER
            , ISession session = null
#endif
        )
        {
            return new UgsSessionJoinResult
            {
                Success = true,
                ErrorCode = UgsSessionJoinErrorCode.None,
                JoinMethod = joinMethod,
                SessionId = sessionId ?? string.Empty,
                SessionCode = sessionCode ?? string.Empty,
                SessionName = sessionName ?? string.Empty,
#if UNITY_SERVICES_MULTIPLAYER
                Session = session,
#endif
                RequiresPassword = false
            };
        }

        public static UgsSessionJoinResult Failed(
            UgsSessionJoinMethod joinMethod,
            UgsSessionJoinErrorCode errorCode,
            string error,
            string sessionId = null,
            string sessionCode = null,
            bool requiresPassword = false,
            UgsSessionPasswordModalData passwordModal = null)
        {
            return new UgsSessionJoinResult
            {
                Success = false,
                ErrorCode = errorCode,
                Error = string.IsNullOrWhiteSpace(error) ? "Session join failed." : error,
                JoinMethod = joinMethod,
                SessionId = sessionId ?? string.Empty,
                SessionCode = sessionCode ?? string.Empty,
                SessionName = string.Empty,
                RequiresPassword = requiresPassword,
                PasswordModal = passwordModal
            };
        }
    }

    /// <summary>
    /// UI-facing data model for prompting the player for a session password.
    /// This model is intentionally plain so it can be bound to a modal/dialog.
    /// </summary>
    [Serializable]
    public sealed class UgsSessionPasswordModalData
    {
        [SerializeField] private string sessionId = string.Empty;
        [SerializeField] private string sessionCode = string.Empty;
        [SerializeField] private string sessionName = string.Empty;
        [SerializeField] private string title = "Password Required";
        [SerializeField] private string message = "Enter the session password to join.";
        [SerializeField] private string placeholder = "Session password";
        [SerializeField] private string password = string.Empty;
        [SerializeField] private string confirmButtonLabel = "Join";
        [SerializeField] private string cancelButtonLabel = "Cancel";
        [SerializeField] private string errorMessage = string.Empty;
        [SerializeField] private bool isVisible;
        [SerializeField] private bool isSubmitting;
        [SerializeField] private int attemptCount;
        [SerializeField] private int maxAttempts;

        public UgsSessionJoinMethod JoinMethod { get; set; }

        public string SessionId
        {
            get => sessionId ?? string.Empty;
            set => sessionId = value ?? string.Empty;
        }

        public string SessionCode
        {
            get => sessionCode ?? string.Empty;
            set => sessionCode = value ?? string.Empty;
        }

        public string SessionName
        {
            get => sessionName ?? string.Empty;
            set => sessionName = value ?? string.Empty;
        }

        public string Title
        {
            get => title ?? string.Empty;
            set => title = value ?? string.Empty;
        }

        public string Message
        {
            get => message ?? string.Empty;
            set => message = value ?? string.Empty;
        }

        public string Placeholder
        {
            get => placeholder ?? string.Empty;
            set => placeholder = value ?? string.Empty;
        }

        public string Password
        {
            get => password ?? string.Empty;
            set => password = value ?? string.Empty;
        }

        public string ConfirmButtonLabel
        {
            get => confirmButtonLabel ?? string.Empty;
            set => confirmButtonLabel = value ?? string.Empty;
        }

        public string CancelButtonLabel
        {
            get => cancelButtonLabel ?? string.Empty;
            set => cancelButtonLabel = value ?? string.Empty;
        }

        public string ErrorMessage
        {
            get => errorMessage ?? string.Empty;
            set => errorMessage = value ?? string.Empty;
        }

        public bool IsVisible
        {
            get => isVisible;
            set => isVisible = value;
        }

        public bool IsSubmitting
        {
            get => isSubmitting;
            set => isSubmitting = value;
        }

        public int AttemptCount
        {
            get => attemptCount;
            set => attemptCount = Mathf.Max(0, value);
        }

        /// <summary>
        /// Maximum password attempts. Zero means unlimited.
        /// </summary>
        public int MaxAttempts
        {
            get => maxAttempts;
            set => maxAttempts = Mathf.Max(0, value);
        }

        public bool HasAttemptLimit => MaxAttempts > 0;
        public bool HasReachedAttemptLimit => HasAttemptLimit && AttemptCount >= MaxAttempts;
        public bool HasPassword => !string.IsNullOrWhiteSpace(Password);
        public string SessionIdentifier => JoinMethod == UgsSessionJoinMethod.SessionCode ? SessionCode : SessionId;

        public void ClearPassword()
        {
            Password = string.Empty;
        }

        public void ResetForRetry(string nextErrorMessage = null)
        {
            IsSubmitting = false;
            IsVisible = true;
            ErrorMessage = nextErrorMessage ?? string.Empty;
            ClearPassword();
        }

        public void MarkSubmitting()
        {
            IsSubmitting = true;
            ErrorMessage = string.Empty;
        }

        public void MarkDismissed()
        {
            IsVisible = false;
            IsSubmitting = false;
        }
    }

    /// <summary>
    /// Optional hooks for UI and telemetry around session join attempts.
    /// </summary>
    public sealed class UgsSessionJoinCallbacks
    {
        public Action<UgsSessionPasswordModalData> PasswordRequired { get; set; }
        public Action<UgsSessionJoinResult> JoinSucceeded { get; set; }
        public Action<UgsSessionJoinResult> JoinFailed { get; set; }
    }

    /// <summary>
    /// Joins Unity Gaming Services sessions by session ID or session code.
    /// Provides password modal data and normalized error handling.
    /// </summary>
    public sealed class UgsSessionJoinService
    {
        public const string MultiplayerDefine = "UNITY_SERVICES_MULTIPLAYER";
        public const int DefaultPasswordAttemptLimit = 3;

        private readonly Dictionary<string, int> _passwordFailuresByTarget =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Raised when a join attempt requires a password from the user.
        /// </summary>
        public event Action<UgsSessionPasswordModalData> PasswordRequired;

        /// <summary>
        /// Raised when a session join succeeds.
        /// </summary>
        public event Action<UgsSessionJoinResult> JoinSucceeded;

        /// <summary>
        /// Raised when a session join fails.
        /// </summary>
        public event Action<UgsSessionJoinResult> JoinFailed;

        /// <summary>
        /// Maximum password attempts before the service returns an invalid-password failure.
        /// Zero disables the limit.
        /// </summary>
        public int PasswordAttemptLimit { get; set; } = DefaultPasswordAttemptLimit;

        /// <summary>
        /// Joins a session by its session ID.
        /// </summary>
        public Task<UgsSessionJoinResult> JoinBySessionIdAsync(
            string sessionId,
            string password = null,
            UgsSessionJoinCallbacks callbacks = null)
        {
            return JoinAsync(UgsSessionJoinMethod.SessionId, sessionId, password, callbacks);
        }

        /// <summary>
        /// Joins a session by its session code.
        /// </summary>
        public Task<UgsSessionJoinResult> JoinBySessionCodeAsync(
            string sessionCode,
            string password = null,
            UgsSessionJoinCallbacks callbacks = null)
        {
            return JoinAsync(UgsSessionJoinMethod.SessionCode, sessionCode, password, callbacks);
        }

        /// <summary>
        /// Creates password modal data for a session join target.
        /// UI can display this model and then call the appropriate join method with the entered password.
        /// </summary>
        public UgsSessionPasswordModalData CreatePasswordModalData(
            UgsSessionJoinMethod joinMethod,
            string sessionIdentifier,
            string sessionName = null,
            string errorMessage = null,
            int attemptCount = 0)
        {
            string normalizedIdentifier = NormalizeIdentifier(sessionIdentifier);
            var modal = new UgsSessionPasswordModalData
            {
                JoinMethod = joinMethod,
                SessionId = joinMethod == UgsSessionJoinMethod.SessionId ? normalizedIdentifier : string.Empty,
                SessionCode = joinMethod == UgsSessionJoinMethod.SessionCode ? normalizedIdentifier : string.Empty,
                SessionName = sessionName ?? string.Empty,
                Title = "Session Password Required",
                Message = BuildPasswordPromptMessage(joinMethod, normalizedIdentifier, sessionName),
                Placeholder = "Enter password",
                ConfirmButtonLabel = "Join Session",
                CancelButtonLabel = "Cancel",
                ErrorMessage = errorMessage ?? string.Empty,
                IsVisible = true,
                IsSubmitting = false,
                AttemptCount = Mathf.Max(0, attemptCount),
                MaxAttempts = Mathf.Max(0, PasswordAttemptLimit)
            };

            modal.ClearPassword();
            return modal;
        }

        /// <summary>
        /// Retries a join using the password currently stored in the modal model.
        /// </summary>
        public async Task<UgsSessionJoinResult> SubmitPasswordModalAsync(
            UgsSessionPasswordModalData modalData,
            UgsSessionJoinCallbacks callbacks = null)
        {
            if (modalData == null)
            {
                return Fail(
                    UgsSessionJoinMethod.SessionId,
                    UgsSessionJoinErrorCode.InvalidArgument,
                    "Password modal data is required.",
                    callbacks: callbacks);
            }

            if (modalData.HasReachedAttemptLimit)
            {
                string limitError = "Password attempt limit reached.";
                modalData.ErrorMessage = limitError;
                modalData.IsSubmitting = false;
                modalData.IsVisible = true;
                return Fail(
                    modalData.JoinMethod,
                    UgsSessionJoinErrorCode.InvalidPassword,
                    limitError,
                    modalData.SessionId,
                    modalData.SessionCode,
                    requiresPassword: true,
                    passwordModal: modalData,
                    callbacks: callbacks);
            }

            if (!modalData.HasPassword)
            {
                modalData.ErrorMessage = "Password is required.";
                modalData.IsSubmitting = false;
                modalData.IsVisible = true;
                return Fail(
                    modalData.JoinMethod,
                    UgsSessionJoinErrorCode.PasswordRequired,
                    modalData.ErrorMessage,
                    modalData.SessionId,
                    modalData.SessionCode,
                    requiresPassword: true,
                    passwordModal: modalData,
                    callbacks: callbacks);
            }

            modalData.MarkSubmitting();

            UgsSessionJoinResult result = modalData.JoinMethod == UgsSessionJoinMethod.SessionCode
                ? await JoinBySessionCodeAsync(modalData.SessionCode, modalData.Password, callbacks).ConfigureAwait(false)
                : await JoinBySessionIdAsync(modalData.SessionId, modalData.Password, callbacks).ConfigureAwait(false);

            // Only a wrong-password outcome consumes an attempt (not network/other failures).
            if (!result.Success && result.ErrorCode == UgsSessionJoinErrorCode.InvalidPassword)
                modalData.AttemptCount++;

            if (result.Success)
            {
                modalData.IsSubmitting = false;
                modalData.IsVisible = false;
                modalData.ErrorMessage = string.Empty;
                modalData.ClearPassword();
                return result;
            }

            if (result.RequiresPassword)
            {
                modalData.ResetForRetry(result.Error);
                result.PasswordModal = modalData;
                return result;
            }

            modalData.IsSubmitting = false;
            modalData.IsVisible = true;
            modalData.ErrorMessage = result.Error ?? string.Empty;
            return result;
        }

        private async Task<UgsSessionJoinResult> JoinAsync(
            UgsSessionJoinMethod joinMethod,
            string sessionIdentifier,
            string password,
            UgsSessionJoinCallbacks callbacks)
        {
            string normalizedIdentifier = NormalizeIdentifier(sessionIdentifier);
            if (string.IsNullOrEmpty(normalizedIdentifier))
            {
                string missingName = joinMethod == UgsSessionJoinMethod.SessionCode ? "Session code" : "Session ID";
                return Fail(
                    joinMethod,
                    UgsSessionJoinErrorCode.InvalidArgument,
                    $"{missingName} is required.",
                    sessionId: joinMethod == UgsSessionJoinMethod.SessionId ? normalizedIdentifier : null,
                    sessionCode: joinMethod == UgsSessionJoinMethod.SessionCode ? normalizedIdentifier : null,
                    callbacks: callbacks);
            }

            // Service-level password attempt limit: direct Join* calls share the same
            // counter as modal submits, so recreating a modal cannot reset the limit.
            string passwordAttemptKey = $"{joinMethod}:{normalizedIdentifier}";
            if (PasswordAttemptLimit > 0 && !string.IsNullOrEmpty(password) &&
                _passwordFailuresByTarget.TryGetValue(passwordAttemptKey, out int recordedFailures) &&
                recordedFailures >= PasswordAttemptLimit)
            {
                var limitModal = CreatePasswordModalData(joinMethod, normalizedIdentifier,
                    sessionName: null, errorMessage: "Password attempt limit reached.", attemptCount: recordedFailures);
                return Fail(
                    joinMethod,
                    UgsSessionJoinErrorCode.InvalidPassword,
                    "Password attempt limit reached.",
                    sessionId: joinMethod == UgsSessionJoinMethod.SessionId ? normalizedIdentifier : null,
                    sessionCode: joinMethod == UgsSessionJoinMethod.SessionCode ? normalizedIdentifier : null,
                    requiresPassword: true,
                    passwordModal: limitModal,
                    callbacks: callbacks);
            }

            UgsSessionJoinResult successResult = null;
#if UNITY_SERVICES_MULTIPLAYER
            try
            {
                if (MultiplayerService.Instance == null)
                {
                    return Fail(
                        joinMethod,
                        UgsSessionJoinErrorCode.ServiceUnavailable,
                        "MultiplayerService.Instance is not available. Initialize Unity Multiplayer Services before joining.",
                        sessionId: joinMethod == UgsSessionJoinMethod.SessionId ? normalizedIdentifier : null,
                        sessionCode: joinMethod == UgsSessionJoinMethod.SessionCode ? normalizedIdentifier : null,
                        callbacks: callbacks);
                }

                JoinSessionOptions options = BuildJoinOptions(password);
                ISession session = joinMethod == UgsSessionJoinMethod.SessionCode
                    ? await MultiplayerService.Instance.JoinSessionByCodeAsync(normalizedIdentifier, options).ConfigureAwait(false)
                    : await MultiplayerService.Instance.JoinSessionByIdAsync(normalizedIdentifier, options).ConfigureAwait(false);

                if (session == null)
                {
                    return Fail(
                        joinMethod,
                        UgsSessionJoinErrorCode.Unknown,
                        "Session join returned no session.",
                        sessionId: joinMethod == UgsSessionJoinMethod.SessionId ? normalizedIdentifier : null,
                        sessionCode: joinMethod == UgsSessionJoinMethod.SessionCode ? normalizedIdentifier : null,
                        callbacks: callbacks);
                }

                successResult = UgsSessionJoinResult.Succeeded(
                    joinMethod,
                    session.Id,
                    session.Code,
                    session.Name,
                    session);
            }
            catch (SessionException ex)
            {
                return HandleSessionException(joinMethod, normalizedIdentifier, password, ex, callbacks);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UgsSessionJoinService] Unexpected join failure. method={joinMethod}.\n{ex}");
                return Fail(
                    joinMethod,
                    UgsSessionJoinErrorCode.Unknown,
                    ex.Message,
                    sessionId: joinMethod == UgsSessionJoinMethod.SessionId ? normalizedIdentifier : null,
                    sessionCode: joinMethod == UgsSessionJoinMethod.SessionCode ? normalizedIdentifier : null,
                    callbacks: callbacks);
            }

            // Success events fire outside the join try/catch: a throwing handler must
            // never turn a completed server-side join into a failure.
            _passwordFailuresByTarget.Remove(passwordAttemptKey);
            Debug.Log($"[UgsSessionJoinService] Joined session. method={joinMethod}, name='{successResult.SessionName}'.");
            InvokeJoinSafely(callbacks?.JoinSucceeded, successResult, "JoinSucceeded callback");
            InvokeJoinSafely(JoinSucceeded, successResult, "JoinSucceeded event");
            return successResult;
#else
            await Task.CompletedTask.ConfigureAwait(false);
            return Fail(
                joinMethod,
                UgsSessionJoinErrorCode.ServiceUnavailable,
                "Unity Multiplayer Services package is unavailable. Install com.unity.services.multiplayer and define UNITY_SERVICES_MULTIPLAYER.",
                sessionId: joinMethod == UgsSessionJoinMethod.SessionId ? normalizedIdentifier : null,
                sessionCode: joinMethod == UgsSessionJoinMethod.SessionCode ? normalizedIdentifier : null,
                callbacks: callbacks);
#endif
        }

#if UNITY_SERVICES_MULTIPLAYER
        private static JoinSessionOptions BuildJoinOptions(string password)
        {
            if (string.IsNullOrEmpty(password))
            {
                return null;
            }

            return new JoinSessionOptions
            {
                Password = password
            };
        }

        private UgsSessionJoinResult HandleSessionException(
            UgsSessionJoinMethod joinMethod,
            string normalizedIdentifier,
            string password,
            SessionException ex,
            UgsSessionJoinCallbacks callbacks)
        {
            UgsSessionJoinErrorCode errorCode = MapSessionError(ex, password);
            bool requiresPassword = IsPasswordError(errorCode);
            string sessionId = joinMethod == UgsSessionJoinMethod.SessionId ? normalizedIdentifier : string.Empty;
            string sessionCode = joinMethod == UgsSessionJoinMethod.SessionCode ? normalizedIdentifier : string.Empty;

            string passwordAttemptKey = $"{joinMethod}:{normalizedIdentifier}";
            if (errorCode == UgsSessionJoinErrorCode.InvalidPassword && PasswordAttemptLimit > 0)
            {
                _passwordFailuresByTarget.TryGetValue(passwordAttemptKey, out int failures);
                _passwordFailuresByTarget[passwordAttemptKey] = failures + 1;
            }

            UgsSessionPasswordModalData modal = null;
            if (requiresPassword)
            {
                string promptError = errorCode == UgsSessionJoinErrorCode.InvalidPassword
                    ? "The password you entered is incorrect."
                    : "This session requires a password.";

                _passwordFailuresByTarget.TryGetValue(passwordAttemptKey, out int recordedFailures);
                modal = CreatePasswordModalData(
                    joinMethod,
                    normalizedIdentifier,
                    sessionName: null,
                    errorMessage: string.IsNullOrWhiteSpace(password) ? string.Empty : promptError,
                    attemptCount: recordedFailures);

                modal.Message = promptError;
                RaisePasswordRequired(modal, callbacks);
            }

            string errorMessage = BuildErrorMessage(errorCode, ex);
            if (requiresPassword)
            {
                Debug.LogWarning($"[UgsSessionJoinService] Password required for session join. method={joinMethod}, mapped={errorCode}, error={ex.Error}: {ex.Message}");
            }
            else
            {
                Debug.LogError($"[UgsSessionJoinService] Session join failed. method={joinMethod}, mapped={errorCode}, error={ex.Error}: {ex.Message}");
            }

            return Fail(
                joinMethod,
                errorCode,
                errorMessage,
                sessionId,
                sessionCode,
                requiresPassword,
                modal,
                callbacks);
        }

        private static UgsSessionJoinErrorCode MapSessionError(SessionException ex, string password)
        {
            if (ex == null)
            {
                return UgsSessionJoinErrorCode.Unknown;
            }

            string message = ex.Message ?? string.Empty;
            bool messageMentionsPassword = message.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0;
            bool messageMentionsFull = message.IndexOf("full", StringComparison.OrdinalIgnoreCase) >= 0
                || message.IndexOf("capacity", StringComparison.OrdinalIgnoreCase) >= 0;
            bool messageMentionsLocked = message.IndexOf("locked", StringComparison.OrdinalIgnoreCase) >= 0;
            bool messageMentionsNotFound = message.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0
                || message.IndexOf("does not exist", StringComparison.OrdinalIgnoreCase) >= 0;
            bool messageMentionsRateLimit = message.IndexOf("rate", StringComparison.OrdinalIgnoreCase) >= 0
                || message.IndexOf("too many", StringComparison.OrdinalIgnoreCase) >= 0;
            bool messageMentionsNetwork = message.IndexOf("network", StringComparison.OrdinalIgnoreCase) >= 0
                || message.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0
                || message.IndexOf("connection", StringComparison.OrdinalIgnoreCase) >= 0;

            switch (ex.Error)
            {
                case SessionError.SessionNotFound:
                case SessionError.SessionDeleted:
                    return UgsSessionJoinErrorCode.SessionNotFound;

                case SessionError.NotAuthorized:
                    if (messageMentionsPassword)
                    {
                        return string.IsNullOrWhiteSpace(password)
                            ? UgsSessionJoinErrorCode.PasswordRequired
                            : UgsSessionJoinErrorCode.InvalidPassword;
                    }

                    return UgsSessionJoinErrorCode.NotAuthorized;

                case SessionError.Forbidden:
                    if (messageMentionsPassword)
                    {
                        return string.IsNullOrWhiteSpace(password)
                            ? UgsSessionJoinErrorCode.PasswordRequired
                            : UgsSessionJoinErrorCode.InvalidPassword;
                    }

                    if (messageMentionsLocked)
                    {
                        return UgsSessionJoinErrorCode.SessionLocked;
                    }

                    if (messageMentionsFull)
                    {
                        return UgsSessionJoinErrorCode.SessionFull;
                    }

                    return UgsSessionJoinErrorCode.NotAuthorized;

                case SessionError.RateLimitExceeded:
                    return UgsSessionJoinErrorCode.RateLimited;

                case SessionError.InvalidParameter:
                case SessionError.InvalidSessionMetadata:
                case SessionError.InvalidOperation:
                    if (messageMentionsPassword)
                    {
                        return string.IsNullOrWhiteSpace(password)
                            ? UgsSessionJoinErrorCode.PasswordRequired
                            : UgsSessionJoinErrorCode.InvalidPassword;
                    }

                    if (messageMentionsLocked)
                    {
                        return UgsSessionJoinErrorCode.SessionLocked;
                    }

                    if (messageMentionsFull)
                    {
                        return UgsSessionJoinErrorCode.SessionFull;
                    }

                    if (messageMentionsNotFound)
                    {
                        return UgsSessionJoinErrorCode.SessionNotFound;
                    }

                    return UgsSessionJoinErrorCode.InvalidArgument;

                case SessionError.AlreadySubscribedToLobby:
                case SessionError.LobbyAlreadyExists:
                case SessionError.SessionTypeAlreadyExists:
                    return UgsSessionJoinErrorCode.AlreadyJoined;

                case SessionError.Unknown:
                default:
                    if (messageMentionsPassword)
                    {
                        return string.IsNullOrWhiteSpace(password)
                            ? UgsSessionJoinErrorCode.PasswordRequired
                            : UgsSessionJoinErrorCode.InvalidPassword;
                    }

                    if (messageMentionsLocked)
                    {
                        return UgsSessionJoinErrorCode.SessionLocked;
                    }

                    if (messageMentionsFull)
                    {
                        return UgsSessionJoinErrorCode.SessionFull;
                    }

                    if (messageMentionsNotFound)
                    {
                        return UgsSessionJoinErrorCode.SessionNotFound;
                    }

                    if (messageMentionsRateLimit)
                    {
                        return UgsSessionJoinErrorCode.RateLimited;
                    }

                    if (messageMentionsNetwork)
                    {
                        return UgsSessionJoinErrorCode.NetworkError;
                    }

                    return UgsSessionJoinErrorCode.Unknown;
            }
        }

        private static string BuildErrorMessage(UgsSessionJoinErrorCode errorCode, SessionException ex)
        {
            switch (errorCode)
            {
                case UgsSessionJoinErrorCode.SessionNotFound:
                    return "Session was not found or has expired.";
                case UgsSessionJoinErrorCode.SessionLocked:
                    return "Session is locked and cannot be joined.";
                case UgsSessionJoinErrorCode.SessionFull:
                    return "Session is full.";
                case UgsSessionJoinErrorCode.PasswordRequired:
                    return "Session password is required.";
                case UgsSessionJoinErrorCode.InvalidPassword:
                    return "Session password is incorrect.";
                case UgsSessionJoinErrorCode.AlreadyJoined:
                    return "Already joined this session.";
                case UgsSessionJoinErrorCode.NotAuthorized:
                    return "Not authorized to join this session.";
                case UgsSessionJoinErrorCode.RateLimited:
                    return "Too many join requests. Please try again shortly.";
                case UgsSessionJoinErrorCode.NetworkError:
                    return "Network error while joining session.";
                case UgsSessionJoinErrorCode.InvalidArgument:
                    return "Invalid session join request.";
                default:
                    return ex != null && !string.IsNullOrWhiteSpace(ex.Message)
                        ? ex.Message
                        : "Session join failed.";
            }
        }
#endif

        private static void InvokeJoinSafely(Action<UgsSessionJoinResult> handler, UgsSessionJoinResult result, string handlerName)
        {
            if (handler == null) return;
            foreach (Delegate invocation in handler.GetInvocationList())
            {
                try { ((Action<UgsSessionJoinResult>)invocation)(result); }
                catch (Exception ex) { Debug.LogWarning($"[UgsSessionJoinService] {handlerName} handler failed: {ex.Message}"); }
            }
        }

        private void RaisePasswordRequired(UgsSessionPasswordModalData modal, UgsSessionJoinCallbacks callbacks)
        {
            if (modal == null)
            {
                return;
            }

            try { callbacks?.PasswordRequired?.Invoke(modal); }
            catch (Exception ex) { Debug.LogWarning($"[UgsSessionJoinService] PasswordRequired callback failed: {ex.Message}"); }
            try { PasswordRequired?.Invoke(modal); }
            catch (Exception ex) { Debug.LogWarning($"[UgsSessionJoinService] PasswordRequired event handler failed: {ex.Message}"); }
        }

        private UgsSessionJoinResult Fail(
            UgsSessionJoinMethod joinMethod,
            UgsSessionJoinErrorCode errorCode,
            string error,
            string sessionId = null,
            string sessionCode = null,
            bool requiresPassword = false,
            UgsSessionPasswordModalData passwordModal = null,
            UgsSessionJoinCallbacks callbacks = null)
        {
            UgsSessionJoinResult result = UgsSessionJoinResult.Failed(
                joinMethod,
                errorCode,
                error,
                sessionId,
                sessionCode,
                requiresPassword,
                passwordModal);

            InvokeJoinSafely(callbacks?.JoinFailed, result, "JoinFailed callback");
            InvokeJoinSafely(JoinFailed, result, "JoinFailed event");
            return result;
        }

        private static bool IsPasswordError(UgsSessionJoinErrorCode errorCode)
        {
            return errorCode == UgsSessionJoinErrorCode.PasswordRequired
                || errorCode == UgsSessionJoinErrorCode.InvalidPassword;
        }

        private static string NormalizeIdentifier(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
        }

        private static string BuildPasswordPromptMessage(
            UgsSessionJoinMethod joinMethod,
            string identifier,
            string sessionName)
        {
            string target = !string.IsNullOrWhiteSpace(sessionName)
                ? $"session '{sessionName}'"
                : joinMethod == UgsSessionJoinMethod.SessionCode
                    ? "this session code"
                    : "this session";

            if (!string.IsNullOrWhiteSpace(identifier) && string.IsNullOrWhiteSpace(sessionName))
            {
                target = joinMethod == UgsSessionJoinMethod.SessionCode
                    ? $"session code '{identifier}'"
                    : $"session '{identifier}'";
            }

            return $"Enter the password to join {target}.";
        }
    }
}
