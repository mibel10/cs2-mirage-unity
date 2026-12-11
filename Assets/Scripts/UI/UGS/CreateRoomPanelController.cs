using System;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI.UGS
{
    /// <summary>
    /// uGUI panel controller for creating a UGS room/session.
    /// Collects room settings from UI controls and delegates creation to UgsSessionCreateService.
    /// </summary>
    public class CreateRoomPanelController : MonoBehaviour
    {
        [Header("Room Settings")]
        [SerializeField] private InputField roomNameInput;
        [SerializeField] private Dropdown mapDropdown;
        [SerializeField] private Dropdown modeDropdown;
        [SerializeField] private InputField maxPlayersInput;
        [SerializeField] private Toggle publicPrivateToggle;
        [SerializeField] private InputField passwordInput;

        [Header("Actions / Feedback")]
        [SerializeField] private Button createRoomButton;
        [SerializeField] private Text statusText;

        [Header("Defaults")]
        [SerializeField] private string defaultRoomName = "My Room";
        [SerializeField] private string defaultMap = "de_dust2";
        [SerializeField] private string defaultMode = "Competitive";
        [SerializeField] private int defaultMaxPlayers = 10;
        [SerializeField] private int minPlayers = 2;
        [SerializeField] private int maxPlayers = 16;
        [SerializeField] private bool defaultIsPublic = true;

        private bool _isCreating;

        private void Awake()
        {
            if (roomNameInput != null && roomNameInput.characterLimit == 0)
            {
                roomNameInput.characterLimit = 32;
            }

            if (passwordInput != null && passwordInput.characterLimit == 0)
            {
                passwordInput.characterLimit = 64;
            }

            if (createRoomButton != null)
            {
                createRoomButton.onClick.RemoveListener(OnCreateRoomClicked);
                createRoomButton.onClick.AddListener(OnCreateRoomClicked);
            }

            if (publicPrivateToggle != null)
            {
                publicPrivateToggle.onValueChanged.RemoveListener(OnPublicPrivateChanged);
                publicPrivateToggle.onValueChanged.AddListener(OnPublicPrivateChanged);
            }
        }

        private void OnEnable()
        {
            ApplyDefaults();
            RefreshPasswordFieldState();
            SetStatus(string.Empty, false);
        }

        private void OnDestroy()
        {
            if (createRoomButton != null)
            {
                createRoomButton.onClick.RemoveListener(OnCreateRoomClicked);
            }

            if (publicPrivateToggle != null)
            {
                publicPrivateToggle.onValueChanged.RemoveListener(OnPublicPrivateChanged);
            }
        }

        public void OnCreateRoomClicked()
        {
            if (_isCreating)
            {
                return;
            }

            TaskScheduler scheduler = TaskScheduler.FromCurrentSynchronizationContext() ?? TaskScheduler.Default;
            CreateRoomAsync().ContinueWith(task =>
            {
                if (task.Exception != null)
                {
                    Debug.LogError($"[CreateRoomPanelController] Create room failed: {task.Exception}");
                }
            }, scheduler);
        }

        public async Task CreateRoomAsync()
        {
            if (_isCreating)
            {
                return;
            }

            string roomName = GetRoomName();
            string map = GetSelectedMap();
            string mode = GetSelectedMode();
            int maxPlayersValue = GetMaxPlayers();
            bool isPublic = IsPublicRoom();
            string password = GetPassword();

            if (string.IsNullOrWhiteSpace(roomName))
            {
                SetStatus("Room name is required.", true);
                return;
            }

            if (!isPublic && string.IsNullOrWhiteSpace(password))
            {
                SetStatus("Password is required for private rooms.", true);
                return;
            }

            if (roomName.Length > 32)
            {
                SetStatus("Room name must be 32 characters or less.", true);
                return;
            }

            if (password.Length > 64)
            {
                SetStatus("Password must be 64 characters or less.", true);
                return;
            }

            _isCreating = true;
            SetInteractable(false);
            SetStatus("Creating room...", false);

            try
            {
                Task<bool> createTask = InvokeSessionCreateServiceAsync(roomName, map, mode, maxPlayersValue, isPublic, password);
                Task completed = await Task.WhenAny(createTask, Task.Delay(15000));
                if (completed != createTask)
                {
                    _ = createTask.ContinueWith(t => { Exception ignored = t.Exception; },
                        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
                    SetStatus("Failed to create room: timed out. Please try again.", true);
                    return;
                }

                bool success = await createTask;
                if (success)
                {
                    SetStatus(isPublic ? "Room created." : "Private room created.", false);
                }
                else
                {
                    SetStatus("Failed to create room. Check logs for details.", true);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[CreateRoomPanelController] Exception while creating room: {ex}");
                SetStatus("Failed to create room due to an unexpected error.", true);
            }
            finally
            {
                _isCreating = false;
                SetInteractable(true);
            }
        }

        private void ApplyDefaults()
        {
            if (roomNameInput != null && string.IsNullOrWhiteSpace(roomNameInput.text))
            {
                roomNameInput.text = defaultRoomName;
            }

            if (maxPlayersInput != null && string.IsNullOrWhiteSpace(maxPlayersInput.text))
            {
                maxPlayersInput.text = Mathf.Clamp(defaultMaxPlayers, minPlayers, maxPlayers).ToString();
            }

            if (publicPrivateToggle != null)
            {
                publicPrivateToggle.isOn = defaultIsPublic;
            }

            EnsureDropdownHasOption(mapDropdown, defaultMap);
            EnsureDropdownHasOption(modeDropdown, defaultMode);
        }

        private void OnPublicPrivateChanged(bool _)
        {
            RefreshPasswordFieldState();
        }

        private void RefreshPasswordFieldState()
        {
            if (passwordInput == null)
            {
                return;
            }

            bool isPublic = IsPublicRoom();
            passwordInput.interactable = !isPublic;

            if (isPublic)
            {
                passwordInput.text = string.Empty;
            }
        }

        private string GetRoomName()
        {
            if (roomNameInput == null)
            {
                return defaultRoomName;
            }

            string value = roomNameInput.text;
            return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
        }

        private string GetSelectedMap()
        {
            string value = GetDropdownValue(mapDropdown);
            return string.IsNullOrWhiteSpace(value) ? defaultMap : value;
        }

        private string GetSelectedMode()
        {
            string value = GetDropdownValue(modeDropdown);
            return string.IsNullOrWhiteSpace(value) ? defaultMode : value;
        }

        private int GetMaxPlayers()
        {
            int parsed = defaultMaxPlayers;
            if (maxPlayersInput != null && !string.IsNullOrWhiteSpace(maxPlayersInput.text))
            {
                int.TryParse(maxPlayersInput.text.Trim(), out parsed);
            }

            if (parsed <= 0)
            {
                parsed = defaultMaxPlayers;
            }

            return Mathf.Clamp(parsed, minPlayers, maxPlayers);
        }

        private bool IsPublicRoom()
        {
            return publicPrivateToggle == null ? defaultIsPublic : publicPrivateToggle.isOn;
        }

        private string GetPassword()
        {
            if (IsPublicRoom() || passwordInput == null)
            {
                return string.Empty;
            }

            return passwordInput.text ?? string.Empty;
        }

        private static string GetDropdownValue(Dropdown dropdown)
        {
            if (dropdown == null || dropdown.options == null || dropdown.options.Count == 0)
            {
                return string.Empty;
            }

            int index = Mathf.Clamp(dropdown.value, 0, dropdown.options.Count - 1);
            return dropdown.options[index] != null ? dropdown.options[index].text : string.Empty;
        }

        private static void EnsureDropdownHasOption(Dropdown dropdown, string option)
        {
            if (dropdown == null || string.IsNullOrWhiteSpace(option) || dropdown.options == null)
            {
                return;
            }

            for (int i = 0; i < dropdown.options.Count; i++)
            {
                Dropdown.OptionData data = dropdown.options[i];
                if (data != null && string.Equals(data.text, option, StringComparison.OrdinalIgnoreCase))
                {
                    dropdown.value = i;
                    return;
                }
            }
        }

        private void SetInteractable(bool interactable)
        {
            if (createRoomButton != null)
            {
                createRoomButton.interactable = interactable;
            }

            if (roomNameInput != null) roomNameInput.interactable = interactable;
            if (mapDropdown != null) mapDropdown.interactable = interactable;
            if (modeDropdown != null) modeDropdown.interactable = interactable;
            if (maxPlayersInput != null) maxPlayersInput.interactable = interactable;
            if (publicPrivateToggle != null) publicPrivateToggle.interactable = interactable;

            if (passwordInput != null)
            {
                passwordInput.interactable = interactable && !IsPublicRoom();
            }
        }

        private void SetStatus(string message, bool isError)
        {
            if (statusText == null)
            {
                return;
            }

            statusText.text = message ?? string.Empty;
            statusText.color = isError ? new Color(0.95f, 0.35f, 0.35f, 1f) : new Color(0.85f, 0.9f, 1f, 1f);
        }

        private async Task<bool> InvokeSessionCreateServiceAsync(string roomName, string map, string mode, int maxPlayersValue, bool isPublic, string password)
        {
            object service = ResolveSessionCreateService();
            if (service == null)
            {
                Debug.LogError("[CreateRoomPanelController] UgsSessionCreateService was not found. Ensure the service exists and is available in the scene or as a static provider.");
                return false;
            }

            MethodInfo method = FindCreateMethod(service.GetType());
            if (method == null)
            {
                Debug.LogError("[CreateRoomPanelController] UgsSessionCreateService does not expose a supported create method.");
                return false;
            }

            object[] args = BuildArguments(method, roomName, map, mode, maxPlayersValue, isPublic, password);
            object result = method.Invoke(service, args);

            return await UnwrapCreateResultAsync(result);
        }

        private static object ResolveSessionCreateService()
        {
            Type serviceType = FindSessionCreateServiceType();
            if (serviceType == null)
            {
                return null;
            }

            object instance = TryGetSingletonInstance(serviceType);
            if (instance != null)
            {
                return instance;
            }

            if (typeof(MonoBehaviour).IsAssignableFrom(serviceType))
            {
                UnityEngine.Object found = FindFirstObjectByType(serviceType) as UnityEngine.Object;
                if (found != null)
                {
                    return found;
                }
            }

            try
            {
                return Activator.CreateInstance(serviceType);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[CreateRoomPanelController] Failed to create UgsSessionCreateService instance: {ex.Message}");
                return null;
            }
        }

        private static Type FindSessionCreateServiceType()
        {
            // Common expected names/locations from UGS wave work.
            string[] typeNames =
            {
                "CS2Prototype.Network.UGS.Sessions.UgsSessionCreateService",
                "CS2Prototype.Network.UGS.UgsSessionCreateService",
                "UgsSessionCreateService"
            };

            foreach (string typeName in typeNames)
            {
                Type resolved = Type.GetType(typeName);
                if (resolved != null)
                {
                    return resolved;
                }
            }

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type[] types;
                try
                {
                    types = assemblies[i].GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types;
                }
                catch
                {
                    continue;
                }

                if (types == null)
                {
                    continue;
                }

                for (int j = 0; j < types.Length; j++)
                {
                    Type type = types[j];
                    if (type != null && type.Name == "UgsSessionCreateService")
                    {
                        return type;
                    }
                }
            }

            return null;
        }

        private static object TryGetSingletonInstance(Type serviceType)
        {
            string[] memberNames = { "Instance", "Current", "Singleton" };
            BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy;

            for (int i = 0; i < memberNames.Length; i++)
            {
                PropertyInfo property = serviceType.GetProperty(memberNames[i], flags);
                if (property != null && property.CanRead && property.GetIndexParameters().Length == 0)
                {
                    try
                    {
                        object value = property.GetValue(null, null);
                        if (value != null)
                        {
                            return value;
                        }
                    }
                    catch
                    {
                        // Ignore inaccessible singleton property.
                    }
                }

                FieldInfo field = serviceType.GetField(memberNames[i], flags);
                if (field != null)
                {
                    try
                    {
                        object value = field.GetValue(null);
                        if (value != null)
                        {
                            return value;
                        }
                    }
                    catch
                    {
                        // Ignore inaccessible singleton field.
                    }
                }
            }

            return null;
        }

        private static MethodInfo FindCreateMethod(Type serviceType)
        {
            string[] methodNames = { "CreateSessionAsync", "CreateRoomAsync", "CreateAsync" };
            BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;

            for (int i = 0; i < methodNames.Length; i++)
            {
                MethodInfo[] methods = serviceType.GetMethods(flags);
                for (int j = 0; j < methods.Length; j++)
                {
                    MethodInfo method = methods[j];
                    if (method.Name == methodNames[i])
                    {
                        return method;
                    }
                }
            }

            return null;
        }

        private static object[] BuildArguments(MethodInfo method, string roomName, string map, string mode, int maxPlayersValue, bool isPublic, string password)
        {
            ParameterInfo[] parameters = method.GetParameters();
            object[] args = new object[parameters.Length];

            for (int i = 0; i < parameters.Length; i++)
            {
                ParameterInfo parameter = parameters[i];
                Type parameterType = parameter.ParameterType;
                string name = parameter.Name ?? string.Empty;
                string lower = name.ToLowerInvariant();

                if (parameterType == typeof(CS2Prototype.Network.UGS.Sessions.CreateSessionRequest))
                {
                    args[i] = new CS2Prototype.Network.UGS.Sessions.CreateSessionRequest(roomName, mode, map,
                        maxPlayersValue, !isPublic, password, true);
                    continue;
                }

                if (parameterType == typeof(string))
                {
                    if (lower.Contains("room") || lower.Contains("name") || lower.Contains("session"))
                    {
                        args[i] = roomName;
                    }
                    else if (lower.Contains("map"))
                    {
                        args[i] = map;
                    }
                    else if (lower.Contains("mode") || lower.Contains("game"))
                    {
                        args[i] = mode;
                    }
                    else if (lower.Contains("password") || lower.Contains("pass"))
                    {
                        args[i] = password;
                    }
                    else
                    {
                        args[i] = parameter.HasDefaultValue ? parameter.DefaultValue : string.Empty;
                    }

                    continue;
                }

                if (parameterType == typeof(int))
                {
                    if (lower.Contains("max") || lower.Contains("player") || lower.Contains("capacity") || lower.Contains("size"))
                    {
                        args[i] = maxPlayersValue;
                    }
                    else
                    {
                        args[i] = parameter.HasDefaultValue ? parameter.DefaultValue : 0;
                    }

                    continue;
                }

                if (parameterType == typeof(bool))
                {
                    if (lower.Contains("public") || lower.Contains("private") || lower.Contains("visible"))
                    {
                        bool value = isPublic;
                        if (lower.Contains("private"))
                        {
                            value = !isPublic;
                        }

                        args[i] = value;
                    }
                    else
                    {
                        args[i] = parameter.HasDefaultValue ? parameter.DefaultValue : false;
                    }

                    continue;
                }

                if (parameter.HasDefaultValue)
                {
                    args[i] = parameter.DefaultValue;
                    continue;
                }

                args[i] = parameterType.IsValueType ? Activator.CreateInstance(parameterType) : null;
            }

            return args;
        }

        private static async Task<bool> UnwrapCreateResultAsync(object result)
        {
            if (result == null)
            {
                return false;
            }

            if (result is bool boolResult)
            {
                return boolResult;
            }

            if (result is Task task)
            {
                await task.ConfigureAwait(true);

                Type taskType = task.GetType();
                PropertyInfo resultProperty = taskType.GetProperty("Result");
                if (resultProperty == null || resultProperty.PropertyType == typeof(void))
                {
                    return task.Status == TaskStatus.RanToCompletion;
                }

                object taskResult = resultProperty.GetValue(task, null);
                return InterpretResultObject(taskResult);
            }

            return InterpretResultObject(result);
        }

        private static bool InterpretResultObject(object result)
        {
            if (result == null)
            {
                return false;
            }

            if (result is bool boolResult)
            {
                return boolResult;
            }

            if (result is string stringResult)
            {
                return !string.IsNullOrWhiteSpace(stringResult);
            }

            Type resultType = result.GetType();

            PropertyInfo successProperty = resultType.GetProperty("Success", BindingFlags.Public | BindingFlags.Instance);
            if (successProperty != null && successProperty.PropertyType == typeof(bool))
            {
                object value = successProperty.GetValue(result, null);
                if (value is bool success)
                {
                    return success;
                }
            }

            PropertyInfo isSuccessProperty = resultType.GetProperty("IsSuccess", BindingFlags.Public | BindingFlags.Instance);
            if (isSuccessProperty != null && isSuccessProperty.PropertyType == typeof(bool))
            {
                object value = isSuccessProperty.GetValue(result, null);
                if (value is bool success)
                {
                    return success;
                }
            }

            return true;
        }
    }
}
