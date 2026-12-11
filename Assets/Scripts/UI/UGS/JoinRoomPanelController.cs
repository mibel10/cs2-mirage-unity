using System;
using System.Reflection;
using System.Threading.Tasks;
using CS2Prototype.Network.UGS.Sessions;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI.UGS
{
    /// <summary>
    /// Controls the "Join Room" modal panel: join by code and optional password.
    /// Calls UgsSessionJoinService.JoinBySessionCodeAsync to perform the join.
    /// </summary>
    [DisallowMultipleComponent]
    public class JoinRoomPanelController : MonoBehaviour
    {
        // Only used for an explicitly injected non-typed service; the typed service is preferred.
        private const string JoinServiceMethodName = "JoinBySessionCodeAsync";
        private const int JoinTimeoutMilliseconds = 15000;
        private const int MaxJoinCodeLength = 32;
        private const int MaxPasswordLength = 64;

        [Header("Panel")]
        [SerializeField] private GameObject panelRoot;

        [Header("Inputs")]
        [SerializeField] private InputField joinCodeInput;
        [SerializeField] private InputField passwordInput;

        [Header("Buttons")]
        [SerializeField] private Button joinButton;
        [SerializeField] private Button cancelButton;
        [SerializeField] private Button closeButton;

        [Header("Feedback")]
        [SerializeField] private Text statusText;

        [Header("Behavior")]
        [SerializeField] private bool closeOnSuccess = true;
        [SerializeField] private bool clearPasswordOnClose = true;

        [Header("Service (Optional)")]
        [Tooltip("Optional explicit reference. If unset, the controller resolves UgsSessionJoinService by type at runtime.")]
        [SerializeField] private MonoBehaviour joinServiceBehaviour;

        private object _joinService;
        private bool _isJoining;
        private int _joinGeneration;
        private int _consecutiveJoinFailures;
        private float _nextJoinAttemptTime;

        /// <summary>Raised when a join completes successfully.</summary>
        public event Action JoinSucceeded;

        /// <summary>Raised when a join fails. Provides the error message.</summary>
        public event Action<string> JoinFailed;

        /// <summary>Raised when the panel is closed/cancelled.</summary>
        public event Action Closed;

        /// <summary>Whether a join request is currently in progress.</summary>
        public bool IsJoining => _isJoining;

        /// <summary>Optional explicit join service instance (expected: UgsSessionJoinService).</summary>
        public object JoinService
        {
            get => _joinService != null ? _joinService : joinServiceBehaviour;
            set
            {
                _joinService = value;
                joinServiceBehaviour = value as MonoBehaviour;
            }
        }

        private void Awake()
        {
            if (panelRoot == null)
            {
                panelRoot = gameObject;
            }

            if (joinCodeInput != null && joinCodeInput.characterLimit == 0)
            {
                joinCodeInput.characterLimit = MaxJoinCodeLength;
            }

            if (passwordInput != null && passwordInput.characterLimit == 0)
            {
                passwordInput.characterLimit = MaxPasswordLength;
            }

            if (joinButton != null)
            {
                joinButton.onClick.RemoveListener(OnJoinClicked);
                joinButton.onClick.AddListener(OnJoinClicked);
            }

            if (cancelButton != null)
            {
                cancelButton.onClick.RemoveListener(Close);
                cancelButton.onClick.AddListener(Close);
            }

            if (closeButton != null)
            {
                closeButton.onClick.RemoveListener(Close);
                closeButton.onClick.AddListener(Close);
            }
        }

        private void OnDestroy()
        {
            if (joinButton != null)
            {
                joinButton.onClick.RemoveListener(OnJoinClicked);
            }

            if (cancelButton != null)
            {
                cancelButton.onClick.RemoveListener(Close);
            }

            if (closeButton != null)
            {
                closeButton.onClick.RemoveListener(Close);
            }
        }

        /// <summary>Shows the panel and resets transient UI state.</summary>
        public void Open()
        {
            if (panelRoot != null)
            {
                panelRoot.SetActive(true);
            }

            // Do not reset _isJoining here: a join may still be in flight from a previous Open().
            SetStatus(string.Empty);
            UpdateInteractableState();

            if (joinCodeInput != null)
            {
                joinCodeInput.ActivateInputField();
            }
        }

        /// <summary>Hides the panel and clears sensitive input.</summary>
        public void Close()
        {
            if (_isJoining)
            {
                // Allow closing during a join: invalidate the in-flight attempt so its
                // late completion cannot reopen/update the panel, and release the UI.
                _joinGeneration++;
                _isJoining = false;
            }

            if (clearPasswordOnClose && passwordInput != null)
            {
                passwordInput.text = string.Empty;
            }

            SetStatus(string.Empty);

            if (panelRoot != null)
            {
                panelRoot.SetActive(false);
            }

            try
            {
                Closed?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[JoinRoomPanelController] Closed handler failed: {ex}");
            }
        }

        /// <summary>Sets the join code input value.</summary>
        public void SetJoinCode(string code)
        {
            if (joinCodeInput != null)
            {
                joinCodeInput.text = code ?? string.Empty;
            }
        }

        /// <summary>Clears code and password inputs.</summary>
        public void ClearInputs()
        {
            if (joinCodeInput != null)
            {
                joinCodeInput.text = string.Empty;
            }

            if (passwordInput != null)
            {
                passwordInput.text = string.Empty;
            }
        }

        private void OnJoinClicked()
        {
            if (_isJoining)
            {
                return;
            }

            _ = JoinAsync();
        }

        private async Task JoinAsync()
        {
            if (Time.unscaledTime < _nextJoinAttemptTime)
            {
                int waitSeconds = Mathf.CeilToInt(_nextJoinAttemptTime - Time.unscaledTime);
                HandleFailure($"Too many failed attempts. Try again in {waitSeconds}s.");
                return;
            }

            string joinCode = joinCodeInput != null ? joinCodeInput.text : string.Empty;
            string password = passwordInput != null ? passwordInput.text : string.Empty;

            joinCode = string.IsNullOrWhiteSpace(joinCode) ? string.Empty : joinCode.Trim();
            password = password ?? string.Empty;

            if (string.IsNullOrEmpty(joinCode))
            {
                HandleFailure("Enter a room code to join.");
                return;
            }

            if (joinCode.Length > MaxJoinCodeLength || ContainsWhitespaceOrControl(joinCode))
            {
                HandleFailure("Room code format is invalid.");
                return;
            }

            if (password.Length > MaxPasswordLength)
            {
                HandleFailure("Password is too long.");
                return;
            }

            int generation = ++_joinGeneration;
            _isJoining = true;
            SetStatus("Joining room...");
            UpdateInteractableState();

            try
            {
                bool success = await TryJoinBySessionCodeAsync(generation, joinCode, password);
                if (generation != _joinGeneration || this == null)
                {
                    return;
                }

                if (success)
                {
                    _consecutiveJoinFailures = 0;
                    _nextJoinAttemptTime = 0f;
                    HandleJoinSuccess();
                }
            }
            catch (Exception ex)
            {
                if (generation == _joinGeneration && this != null)
                {
                    Debug.LogError($"[JoinRoomPanelController] Join failed with exception: {ex}");
                    RegisterJoinFailure();
                    HandleFailure("Failed to join room. Please try again.");
                }
            }
            finally
            {
                if (generation == _joinGeneration)
                {
                    _isJoining = false;
                    UpdateInteractableState();
                }
            }
        }

        private static bool ContainsWhitespaceOrControl(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                if (char.IsWhiteSpace(value[i]) || char.IsControl(value[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private void RegisterJoinFailure()
        {
            _consecutiveJoinFailures++;
            if (_consecutiveJoinFailures >= 3)
            {
                int shift = Mathf.Min(_consecutiveJoinFailures - 2, 4);
                float delaySeconds = Mathf.Min(2f * (1 << shift), 30f);
                _nextJoinAttemptTime = Time.unscaledTime + delaySeconds;
            }
        }

        private async Task<bool> TryJoinBySessionCodeAsync(int generation, string joinCode, string password)
        {
            UgsSessionJoinService typedService = ResolveTypedJoinService();
            if (typedService != null)
            {
                Task<UgsSessionJoinResult> joinTask = typedService.JoinBySessionCodeAsync(joinCode, password);
                Task completed = await Task.WhenAny(joinTask, Task.Delay(JoinTimeoutMilliseconds));
                if (generation != _joinGeneration)
                {
                    ObserveAbandoned(joinTask);
                    return false;
                }

                if (completed != joinTask)
                {
                    ObserveAbandoned(joinTask);
                    RegisterJoinFailure();
                    HandleFailure("Join timed out. Please try again.");
                    return false;
                }

                UgsSessionJoinResult result = await joinTask;
                if (generation != _joinGeneration)
                {
                    return false;
                }

                if (result != null && result.Success)
                {
                    return true;
                }

                RegisterJoinFailure();
                HandleFailure(result != null && !string.IsNullOrWhiteSpace(result.Error)
                    ? result.Error
                    : "Unable to join room.");
                return false;
            }

            // Fallback only for an explicitly injected non-typed service object.
            object service = ResolveFallbackJoinService();
            if (service == null)
            {
                if (generation == _joinGeneration)
                {
                    HandleFailure("Join service is unavailable.");
                }
                return false;
            }

            MethodInfo method = ResolveJoinMethod(service.GetType());
            if (method == null)
            {
                if (generation == _joinGeneration)
                {
                    RegisterJoinFailure();
                    HandleFailure("Join service does not support code/password joins.");
                }
                return false;
            }

            object[] args = BuildJoinArguments(method, joinCode, password);
            object invokeResult;
            try
            {
                invokeResult = method.Invoke(service, args);
            }
            catch (TargetInvocationException tie)
            {
                Exception inner = tie.InnerException ?? tie;
                Debug.LogError($"[JoinRoomPanelController] Join service invocation failed: {inner}");
                if (generation == _joinGeneration)
                {
                    RegisterJoinFailure();
                    HandleFailure("Failed to join room. Please try again.");
                }
                return false;
            }

            if (!(invokeResult is Task task))
            {
                if (generation == _joinGeneration)
                {
                    RegisterJoinFailure();
                    HandleFailure("Join failed: no response from join service.");
                }
                return false;
            }

            Task completedTask = await Task.WhenAny(task, Task.Delay(JoinTimeoutMilliseconds));
            if (generation != _joinGeneration)
            {
                ObserveAbandoned(task);
                return false;
            }

            if (completedTask != task)
            {
                ObserveAbandoned(task);
                RegisterJoinFailure();
                HandleFailure("Join timed out. Please try again.");
                return false;
            }

            object resultObject = await UnwrapAsyncResult(task);
            if (generation != _joinGeneration)
            {
                return false;
            }

            bool evaluated = EvaluateJoinResult(resultObject);
            if (!evaluated)
            {
                RegisterJoinFailure();
            }
            return evaluated;
        }

        private static void ObserveAbandoned(Task task)
        {
            // Observe a timed-out/superseded join so a late fault is not unobserved.
            _ = task.ContinueWith(t => { Exception ignored = t.Exception; },
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
        }

        private static MethodInfo ResolveJoinMethod(Type serviceType)
        {
            if (serviceType == null)
            {
                return null;
            }

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo[] methods = serviceType.GetMethods(flags);
            MethodInfo fallback = null;

            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo candidate = methods[i];
                if (!string.Equals(candidate.Name, JoinServiceMethodName, StringComparison.Ordinal))
                {
                    continue;
                }

                // Async-void methods return no Task and cannot be awaited/evaluated.
                if (candidate.ReturnType == typeof(void) || !typeof(Task).IsAssignableFrom(candidate.ReturnType))
                {
                    continue;
                }

                ParameterInfo[] parameters = candidate.GetParameters();
                bool hasCode = false;
                bool hasPassword = false;
                for (int p = 0; p < parameters.Length; p++)
                {
                    string paramName = parameters[p].Name ?? string.Empty;
                    if (paramName.IndexOf("code", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        paramName.IndexOf("join", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        hasCode = true;
                    }

                    if (paramName.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        paramName.IndexOf("pass", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        hasPassword = true;
                    }
                }

                if (hasCode && hasPassword)
                {
                    return candidate;
                }

                if (fallback == null && parameters.Length >= 1)
                {
                    fallback = candidate;
                }
            }

            return fallback;
        }

        private static object[] BuildJoinArguments(MethodInfo method, string joinCode, string password)
        {
            ParameterInfo[] parameters = method.GetParameters();
            object[] args = new object[parameters.Length];

            for (int i = 0; i < parameters.Length; i++)
            {
                ParameterInfo p = parameters[i];
                string name = p.Name ?? string.Empty;
                Type paramType = p.ParameterType;

                if (paramType == typeof(string))
                {
                    if (name.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("pass", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        args[i] = password;
                    }
                    else if (name.IndexOf("code", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             name.IndexOf("join", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             i == 0)
                    {
                        args[i] = joinCode;
                    }
                    else
                    {
                        args[i] = p.HasDefaultValue ? p.DefaultValue : null;
                    }

                    continue;
                }

                if (p.HasDefaultValue)
                {
                    args[i] = p.DefaultValue;
                }
                else if (paramType.IsValueType)
                {
                    args[i] = Activator.CreateInstance(paramType);
                }
                else
                {
                    args[i] = null;
                }
            }

            return args;
        }

        private static async Task<object> UnwrapAsyncResult(object invokeResult)
        {
            if (invokeResult == null)
            {
                return null;
            }

            if (invokeResult is Task task)
            {
                await task.ConfigureAwait(true);

                Type taskType = task.GetType();
                if (taskType.IsGenericType && taskType.GetProperty("Result") != null)
                {
                    return taskType.GetProperty("Result").GetValue(task);
                }

                return null;
            }

            return invokeResult;
        }

        private bool EvaluateJoinResult(object result)
        {
            if (result == null)
            {
                HandleFailure("Join failed: no response from join service.");
                return false;
            }

            if (result is bool boolResult)
            {
                if (!boolResult)
                {
                    HandleFailure("Unable to join room.");
                }

                return boolResult;
            }

            Type resultType = result.GetType();
            bool? success = ReadBoolMember(resultType, result, "Success")
                            ?? ReadBoolMember(resultType, result, "IsSuccess")
                            ?? ReadBoolMember(resultType, result, "Succeeded");

            if (success.HasValue)
            {
                if (success.Value)
                {
                    return true;
                }

                string error = ReadStringMember(resultType, result, "Error")
                               ?? ReadStringMember(resultType, result, "Message")
                               ?? ReadStringMember(resultType, result, "Reason")
                               ?? ReadStringMember(resultType, result, "StatusMessage");
                HandleFailure(string.IsNullOrWhiteSpace(error) ? "Unable to join room." : error);
                return false;
            }

            // Unknown result shape: treat a non-null result object as success to avoid false negatives
            // when the service returns a session/allocation payload directly.
            return true;
        }

        private static bool? ReadBoolMember(Type type, object instance, string name)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.IgnoreCase;
            PropertyInfo prop = type.GetProperty(name, flags);
            if (prop != null && prop.CanRead)
            {
                object value = prop.GetValue(instance);
                if (value is bool b) return b;
            }

            FieldInfo field = type.GetField(name, flags);
            if (field != null)
            {
                object value = field.GetValue(instance);
                if (value is bool b) return b;
            }

            return null;
        }

        private static string ReadStringMember(Type type, object instance, string name)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.IgnoreCase;
            PropertyInfo prop = type.GetProperty(name, flags);
            if (prop != null && prop.CanRead)
            {
                object value = prop.GetValue(instance);
                if (value != null) return value.ToString();
            }

            FieldInfo field = type.GetField(name, flags);
            if (field != null)
            {
                object value = field.GetValue(instance);
                if (value != null) return value.ToString();
            }

            return null;
        }

        private void HandleJoinSuccess()
        {
            SetStatus("Joined room.");
            try
            {
                JoinSucceeded?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[JoinRoomPanelController] JoinSucceeded handler failed: {ex}");
            }

            if (!closeOnSuccess)
            {
                return;
            }

            _isJoining = false;
            UpdateInteractableState();

            if (clearPasswordOnClose && passwordInput != null)
            {
                passwordInput.text = string.Empty;
            }

            if (panelRoot != null)
            {
                panelRoot.SetActive(false);
            }

            try
            {
                Closed?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[JoinRoomPanelController] Closed handler failed: {ex}");
            }
        }

        private void HandleFailure(string message)
        {
            string safeMessage = string.IsNullOrWhiteSpace(message) ? "Unable to join room." : message;
            SetStatus(safeMessage);
            Debug.LogWarning($"[JoinRoomPanelController] {safeMessage}");
            try
            {
                JoinFailed?.Invoke(safeMessage);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[JoinRoomPanelController] JoinFailed handler failed: {ex}");
            }
        }

        private UgsSessionJoinService ResolveTypedJoinService()
        {
            if (_joinService is UgsSessionJoinService typed)
            {
                return typed;
            }

            if (joinServiceBehaviour is UgsSessionJoinService typedBehaviour)
            {
                return typedBehaviour;
            }

            if (_joinService == null && joinServiceBehaviour == null)
            {
                // Default path (prefab leaves the reference unset): the service is a
                // plain class, so create and cache a typed instance directly.
                _joinService = new UgsSessionJoinService();
                return (UgsSessionJoinService)_joinService;
            }

            return null;
        }

        private object ResolveFallbackJoinService()
        {
            if (_joinService != null)
            {
                return _joinService;
            }

            return joinServiceBehaviour;
        }

        private void UpdateInteractableState()
        {
            bool canInteract = !_isJoining;

            if (joinButton != null)
            {
                joinButton.interactable = canInteract;
            }

            // Cancel/Close stay enabled during a join so the user can abandon it.
            if (cancelButton != null)
            {
                cancelButton.interactable = true;
            }

            if (closeButton != null)
            {
                closeButton.interactable = true;
            }

            if (joinCodeInput != null)
            {
                joinCodeInput.interactable = canInteract;
            }

            if (passwordInput != null)
            {
                passwordInput.interactable = canInteract;
            }
        }

        private void SetStatus(string message)
        {
            if (statusText != null)
            {
                statusText.text = message ?? string.Empty;
            }
        }
    }
}
