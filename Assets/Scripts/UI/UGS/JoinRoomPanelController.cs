using System;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI.UGS
{
    /// <summary>
    /// Controls the "Join Room" modal panel: join by code and optional password.
    /// Calls UgsSessionJoinService.JoinByCodeAsync to perform the join.
    /// </summary>
    [DisallowMultipleComponent]
    public class JoinRoomPanelController : MonoBehaviour
    {
        private const string JoinServiceTypeName = "CS2Prototype.Network.UGS.Sessions.UgsSessionJoinService";
        private const string JoinServiceMethodName = "JoinByCodeAsync";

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

            if (joinButton != null)
            {
                joinButton.onClick.AddListener(OnJoinClicked);
            }

            if (cancelButton != null)
            {
                cancelButton.onClick.AddListener(Close);
            }

            if (closeButton != null)
            {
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

            _isJoining = false;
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
                return;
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

            Closed?.Invoke();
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
            string joinCode = joinCodeInput != null ? joinCodeInput.text : string.Empty;
            string password = passwordInput != null ? passwordInput.text : string.Empty;

            joinCode = string.IsNullOrWhiteSpace(joinCode) ? string.Empty : joinCode.Trim();
            password = password ?? string.Empty;

            if (string.IsNullOrEmpty(joinCode))
            {
                HandleFailure("Enter a room code to join.");
                return;
            }

            object service = ResolveJoinService();
            if (service == null)
            {
                HandleFailure("Join service is unavailable.");
                return;
            }

            _isJoining = true;
            SetStatus("Joining room...");
            UpdateInteractableState();

            try
            {
                bool success = await TryJoinByCodeAsync(service, joinCode, password);
                if (success)
                {
                    HandleJoinSuccess();
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[JoinRoomPanelController] Join failed with exception: {ex}");
                HandleFailure("Failed to join room. Please try again.");
            }
            finally
            {
                _isJoining = false;
                UpdateInteractableState();
            }
        }

        private async Task<bool> TryJoinByCodeAsync(object service, string joinCode, string password)
        {
            if (service == null)
            {
                HandleFailure("Join service is unavailable.");
                return false;
            }

            MethodInfo method = ResolveJoinMethod(service.GetType());
            if (method == null)
            {
                HandleFailure("Join service does not support code/password joins.");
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
                Debug.LogError($"[JoinRoomPanelController] UgsSessionJoinService invocation failed: {inner}");
                HandleFailure("Failed to join room. Please try again.");
                return false;
            }

            object result = await UnwrapAsyncResult(invokeResult);
            return EvaluateJoinResult(result);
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
            JoinSucceeded?.Invoke();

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

            Closed?.Invoke();
        }

        private void HandleFailure(string message)
        {
            string safeMessage = string.IsNullOrWhiteSpace(message) ? "Unable to join room." : message;
            SetStatus(safeMessage);
            Debug.LogWarning($"[JoinRoomPanelController] {safeMessage}");
            JoinFailed?.Invoke(safeMessage);
        }

        private object ResolveJoinService()
        {
            if (_joinService != null)
            {
                return _joinService;
            }

            if (joinServiceBehaviour != null)
            {
                _joinService = joinServiceBehaviour;
                return _joinService;
            }

            Type serviceType = FindType(JoinServiceTypeName);
            if (serviceType == null)
            {
                return null;
            }

            if (typeof(Component).IsAssignableFrom(serviceType))
            {
                Component found = GetComponent(serviceType);
                if (found == null)
                {
                    found = FindFirstObjectByType(serviceType) as Component;
                }

                if (found != null)
                {
                    _joinService = found;
                    return _joinService;
                }
            }

            try
            {
                _joinService = Activator.CreateInstance(serviceType);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[JoinRoomPanelController] Failed to create {serviceType.Name}: {ex.Message}");
            }

            return _joinService;
        }

        private static Type FindType(string qualifiedName)
        {
            Type type = Type.GetType(qualifiedName);
            if (type != null)
            {
                return type;
            }

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Assembly assembly = assemblies[i];
                try
                {
                    type = assembly.GetType(qualifiedName);
                    if (type != null)
                    {
                        return type;
                    }
                }
                catch
                {
                    // Ignore assembly inspection failures and continue searching.
                }
            }

            return null;
        }

        private void UpdateInteractableState()
        {
            bool canInteract = !_isJoining;

            if (joinButton != null)
            {
                joinButton.interactable = canInteract;
            }

            if (cancelButton != null)
            {
                cancelButton.interactable = canInteract;
            }

            if (closeButton != null)
            {
                closeButton.interactable = canInteract;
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
