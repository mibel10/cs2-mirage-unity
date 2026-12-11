using System;
using System.Reflection;
using System.Threading.Tasks;
using CS2Prototype.Core;
using UnityEngine;

namespace CS2Prototype.Network.UGS.Matchmaking
{
    /// <summary>
    /// Bridges a UGS matchmaking queue to the local warmup/training flow.
    /// Drives <see cref="WarmupQueueMachine"/> and <see cref="TrainingArenaController"/>,
    /// and coordinates with <see cref="GameManager"/> through FindFirstObjectByType/reflection
    /// so GameManager does not need to be edited.
    /// </summary>
    [DisallowMultipleComponent]
    public class UgsWarmupQueueBridge : MonoBehaviour
    {
        public static UgsWarmupQueueBridge Instance { get; private set; }

        [Header("Warmup / Training")]
        [SerializeField] private bool autoEnterTrainingArenaOnSearch = true;
        [SerializeField] private TrainingChallengeType defaultChallenge = TrainingChallengeType.Reflex30s;
        [SerializeField] [Range(0, 2)] private int defaultDifficulty = 1;

        [Header("Matchmaking")]
        [SerializeField] private bool autoBindMatchmakingService = true;
        [SerializeField] private string matchmakingServiceTypeName = "CS2Prototype.Network.UGS.Matchmaking.UgsMatchmakingService";

        private readonly WarmupQueueMachine _queue = new WarmupQueueMachine();
        private GameManager _gameManager;
        private TrainingArenaController _trainingArena;
        private object _boundMatchmakingService;
        private Delegate _boundMatchFoundHandler;
        private Delegate _boundSearchingHandler;
        private Delegate _boundCancelledHandler;
        private Delegate _boundFailedHandler;
        private EventInfo _boundMatchFoundEvent;
        private EventInfo _boundSearchingEvent;
        private EventInfo _boundCancelledEvent;
        private EventInfo _boundFailedEvent;
        private string _pendingMatchId = string.Empty;

        /// <summary>Raised whenever the warmup queue state changes.</summary>
        public event Action<WarmupState, WarmupState> QueueStateChanged;

        /// <summary>Raised when matchmaking reports a match. Argument is match/session id when available.</summary>
        public event Action<string> MatchFound;

        /// <summary>Raised when matchmaking search is cancelled or fails.</summary>
        public event Action<string> QueueCancelled;

        /// <summary>Raised when the local warmup/training arena is entered from queue flow.</summary>
        public event Action WarmupArenaEntered;

        public WarmupQueueMachine Queue => _queue;
        public WarmupState CurrentState => _queue.State;
        public bool IsSearching => _queue.State == WarmupState.Searching;
        public bool IsInWarmupArena => _queue.State == WarmupState.InWarmupArena;
        public bool HasPendingMatch => _queue.State == WarmupState.MatchFound || _queue.State == WarmupState.Transitioning;
        public string PendingMatchId => _pendingMatchId;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
        }

        private void OnEnable()
        {
            ResolveSceneReferences();
            if (autoBindMatchmakingService)
            {
                TryAutoBindMatchmakingService();
            }
        }

        private void OnDisable()
        {
            UnbindMatchmakingService();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            UnbindMatchmakingService();
        }

        /// <summary>
        /// Starts matchmaking search and moves the warmup queue into Searching.
        /// Optionally enters the local training arena so the player can warm up while waiting.
        /// </summary>
        public void StartSearching(bool enterWarmupArena = true)
        {
            ResolveSceneReferences();
            _pendingMatchId = string.Empty;

            if (_queue.State != WarmupState.Searching)
            {
                TransitionQueue(WarmupState.Searching, WarmupQueueMachineState.Searching);
            }

            if (enterWarmupArena && autoEnterTrainingArenaOnSearch)
            {
                EnterWarmupArena();
            }

            bool started = TryInvokeMatchmakingMethod(_boundMatchmakingService, "StartSearch", "BeginSearch", "StartMatchmaking", "FindMatch", "JoinQueue");
            if (_boundMatchmakingService != null && !started)
            {
                Debug.LogWarning("[UgsWarmupQueueBridge] Bound matchmaking service exposes no start method; search cannot begin.");
                Cancel("Matchmaking service unavailable");
            }
        }

        /// <summary>Compatibility alias for queue-driven UIs.</summary>
        public void StartMatchmakingQueue()
        {
            StartSearching(true);
        }

        /// <summary>
        /// Cancels matchmaking search and resets the local warmup queue.
        /// </summary>
        public void Cancel(string reason = "Cancelled")
        {
            bool wasSearchingOrWarmup = _queue.State == WarmupState.Searching || _queue.State == WarmupState.InWarmupArena;
            _pendingMatchId = string.Empty;

            if (wasSearchingOrWarmup)
            {
                TryInvokeMatchmakingMethod(_boundMatchmakingService, "CancelSearch", "CancelMatchmaking", "LeaveQueue", "Cancel");
            }

            if (_queue.State != WarmupState.Idle)
            {
                TransitionQueue(WarmupState.Idle, WarmupQueueMachineState.Idle);
            }

            QueueCancelled?.Invoke(reason);
        }

        /// <summary>Compatibility alias for queue-driven UIs.</summary>
        public void CancelMatchmakingQueue()
        {
            Cancel("Cancelled");
        }

        /// <summary>
        /// Called by matchmaking when a suitable match/session is found.
        /// Moves queue to MatchFound and stops local training activity.
        /// </summary>
        public void NotifyMatchFound(string matchId = "")
        {
            string normalizedMatchId = matchId ?? string.Empty;
            if ((_queue.State == WarmupState.MatchFound || _queue.State == WarmupState.Transitioning) &&
                string.Equals(_pendingMatchId, normalizedMatchId, StringComparison.Ordinal))
            {
                return;
            }

            ResolveSceneReferences();
            _pendingMatchId = normalizedMatchId;

            if (_queue.State == WarmupState.Idle)
            {
                // Ensure queue reflects that we went through searching before match found.
                TransitionQueue(WarmupState.Searching, WarmupQueueMachineState.Searching);
            }

            if (_queue.State == WarmupState.Searching || _queue.State == WarmupState.InWarmupArena)
            {
                TransitionQueue(WarmupState.MatchFound, WarmupQueueMachineState.MatchFound);
            }

            StopTrainingArenaIfActive();
            MatchFound?.Invoke(_pendingMatchId);

            // If GameManager is in an online warmup context, keep it ready for host-driven round start.
            TryPrepareGameManagerForMatchFound();
        }

        /// <summary>
        /// Enters the local Training Arena warmup flow while preserving queue state semantics.
        /// </summary>
        public void EnterWarmupArena()
        {
            ResolveSceneReferences();

            if (_queue.State == WarmupState.Idle)
            {
                TransitionQueue(WarmupState.Searching, WarmupQueueMachineState.Searching);
            }

            if (_queue.State == WarmupState.Searching)
            {
                TransitionQueue(WarmupState.InWarmupArena, WarmupQueueMachineState.InWarmupArena);
            }

            if (_trainingArena == null)
            {
                _trainingArena = FindTrainingArena();
            }

            if (_trainingArena != null && !_trainingArena.IsTrainingActive)
            {
                _trainingArena.BeginTraining(defaultChallenge, defaultDifficulty);
            }

            if (_trainingArena != null && _trainingArena.IsTrainingActive)
            {
                WarmupArenaEntered?.Invoke();
            }
        }

        /// <summary>
        /// Transitions from a found match into active match handoff.
        /// Stops training and marks queue as Transitioning.
        /// </summary>
        public void TransitionToMatch()
        {
            if (_queue.State == WarmupState.Searching || _queue.State == WarmupState.InWarmupArena)
            {
                NotifyMatchFound(_pendingMatchId);
            }

            if (_queue.State == WarmupState.MatchFound)
            {
                TransitionQueue(WarmupState.Transitioning, WarmupQueueMachineState.Transitioning);
            }

            StopTrainingArenaIfActive();
            TryPrepareGameManagerForMatchFound();
        }

        /// <summary>Resets queue and local bridge state.</summary>
        public void ResetQueue()
        {
            if (_queue.State == WarmupState.Searching || _queue.State == WarmupState.InWarmupArena)
            {
                TryInvokeMatchmakingMethod(_boundMatchmakingService, "CancelSearch", "CancelMatchmaking", "LeaveQueue", "Cancel");
            }

            _pendingMatchId = string.Empty;
            StopTrainingArenaIfActive();
            if (_queue.State != WarmupState.Idle)
            {
                TransitionQueue(WarmupState.Idle, WarmupQueueMachineState.Idle);
            }
        }

        /// <summary>
        /// Attempts to bind to an external matchmaking queue/service object using reflection.
        /// Supports common event names: MatchFound/OnMatchFound, SearchStarted/OnSearchStarted,
        /// SearchCancelled/OnSearchCancelled, SearchFailed/OnSearchFailed.
        /// </summary>
        public bool BindMatchmakingService(object service)
        {
            if (service == null) return false;
            if (ReferenceEquals(_boundMatchmakingService, service)) return true;

            UnbindMatchmakingService();
            _boundMatchmakingService = service;

            bool boundAny = false;
            boundAny |= TryBindEvent(service, new[] { "MatchFound", "OnMatchFound", "OnMatchmakingMatchFound" }, nameof(HandleBoundMatchFound), out _boundMatchFoundEvent, out _boundMatchFoundHandler);
            boundAny |= TryBindEvent(service, new[] { "SearchStarted", "OnSearchStarted", "OnMatchmakingStarted", "QueueStarted" }, nameof(HandleBoundSearchStarted), out _boundSearchingEvent, out _boundSearchingHandler);
            boundAny |= TryBindEvent(service, new[] { "SearchCancelled", "OnSearchCancelled", "Cancelled", "OnCancelled", "QueueCancelled" }, nameof(HandleBoundCancelled), out _boundCancelledEvent, out _boundCancelledHandler);
            boundAny |= TryBindEvent(service, new[] { "SearchFailed", "OnSearchFailed", "Failed", "OnFailed", "QueueFailed" }, nameof(HandleBoundFailed), out _boundFailedEvent, out _boundFailedHandler);

            if (boundAny)
            {
                Debug.Log($"[UgsWarmupQueueBridge] Bound matchmaking service: {service.GetType().FullName}");
                SyncFromMatchmakingService(service);
            }

            return boundAny;
        }

        /// <summary>Unbinds any reflection-wired matchmaking service handlers.</summary>
        public void UnbindMatchmakingService()
        {
            if (_boundMatchmakingService == null) return;

            TryUnbindEvent(_boundMatchmakingService, _boundMatchFoundEvent, _boundMatchFoundHandler);
            TryUnbindEvent(_boundMatchmakingService, _boundSearchingEvent, _boundSearchingHandler);
            TryUnbindEvent(_boundMatchmakingService, _boundCancelledEvent, _boundCancelledHandler);
            TryUnbindEvent(_boundMatchmakingService, _boundFailedEvent, _boundFailedHandler);

            _boundMatchmakingService = null;
            _boundMatchFoundEvent = _boundSearchingEvent = _boundCancelledEvent = _boundFailedEvent = null;
            _boundMatchFoundHandler = _boundSearchingHandler = _boundCancelledHandler = _boundFailedHandler = null;
        }

        /// <summary>
        /// Attempts to locate and bind a matchmaking service by configured type name or common names.
        /// </summary>
        public bool TryAutoBindMatchmakingService()
        {
            if (_boundMatchmakingService != null) return true;

            string[] typeNames =
            {
                matchmakingServiceTypeName,
                "CS2Prototype.Network.UGS.Matchmaking.UgsMatchmakerService",
                "CS2Prototype.Network.UGS.Matchmaking.UgsMatchmakingService",
                "CS2Prototype.Network.UGS.Matchmaking.MatchmakingService",
                "CS2Prototype.Network.MatchmakingService",
                "MatchmakingService"
            };

            for (int i = 0; i < typeNames.Length; i++)
            {
                object service = FindServiceInstanceByTypeName(typeNames[i]);
                if (service != null && BindMatchmakingService(service))
                {
                    return true;
                }
            }

            return false;
        }

        private void ResolveSceneReferences()
        {
            if (_gameManager == null)
            {
                _gameManager = FindFirstObjectByType<GameManager>();
            }

            if (_trainingArena == null)
            {
                _trainingArena = FindTrainingArena();
            }
        }

        private static TrainingArenaController FindTrainingArena()
        {
            TrainingArenaController arena = TrainingArenaController.Instance;
            if (arena != null) return arena;
            return FindFirstObjectByType<TrainingArenaController>();
        }

        private void TransitionQueue(WarmupState targetState, WarmupQueueMachineState machineAction)
        {
            WarmupState previous = _queue.State;
            ApplyQueueMachineAction(machineAction);

            if (previous == _queue.State)
            {
                // Ensure state reflects requested target even if machine API changes in future.
                ForceQueueState(targetState);
            }

            if (previous != _queue.State)
            {
                Debug.Log($"[UgsWarmupQueueBridge] Queue state: {previous} -> {_queue.State}");
                QueueStateChanged?.Invoke(previous, _queue.State);
            }
        }

        private enum WarmupQueueMachineState
        {
            Idle,
            Searching,
            InWarmupArena,
            MatchFound,
            Transitioning
        }

        private void ApplyQueueMachineAction(WarmupQueueMachineState action)
        {
            switch (action)
            {
                case WarmupQueueMachineState.Searching:
                    _queue.StartSearching();
                    break;
                case WarmupQueueMachineState.InWarmupArena:
                    _queue.EnterWarmupArena();
                    break;
                case WarmupQueueMachineState.MatchFound:
                    _queue.MatchFound();
                    break;
                case WarmupQueueMachineState.Transitioning:
                    _queue.Transition();
                    break;
                default:
                    _queue.Reset();
                    break;
            }
        }

        private void ForceQueueState(WarmupState target)
        {
            // WarmupQueueMachine has private setter; reflection keeps bridge compile-safe against minor API drift.
            try
            {
                PropertyInfo prop = typeof(WarmupQueueMachine).GetProperty("State", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (prop != null && prop.CanWrite)
                {
                    prop.SetValue(_queue, target);
                    return;
                }

                FieldInfo field = typeof(WarmupQueueMachine).GetField("<State>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
                if (field != null)
                {
                    field.SetValue(_queue, target);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsWarmupQueueBridge] Failed to force queue state to {target}: {ex.Message}");
            }
        }

        private void StopTrainingArenaIfActive()
        {
            if (_trainingArena == null)
            {
                _trainingArena = FindTrainingArena();
            }

            if (_trainingArena != null && _trainingArena.IsTrainingActive)
            {
                _trainingArena.StopTraining();
            }
        }

        private void TryPrepareGameManagerForMatchFound()
        {
            if (_gameManager == null)
            {
                _gameManager = FindFirstObjectByType<GameManager>();
            }

            if (_gameManager == null) return;

            try
            {
                bool isOnline = GetBoolMember(_gameManager, "IsOnlineMatch");
                bool isWarmup = GetBoolMember(_gameManager, "_onlineIsWarmup");
                bool isHost = GetBoolMember(_gameManager, "IsHost") || GetOnlineHostState(_gameManager);

                // If we're in an online host warmup, ensure warmup is active so match handoff can proceed cleanly.
                if (isOnline && isHost && !isWarmup)
                {
                    InvokeMemberIfExists(_gameManager, "StartOnlineWarmup");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsWarmupQueueBridge] GameManager matchmaking integration warning: {ex.Message}");
            }
        }

        private static bool GetOnlineHostState(GameManager gm)
        {
            try
            {
                Type onlineType = FindType("CS2Prototype.Multiplayer.OnlineMultiplayerManager");
                if (onlineType == null) return false;

                object instance = GetStaticMember(onlineType, "Instance");
                if (instance == null) return false;

                object isHost = GetInstanceMember(instance, "IsHost");
                return isHost is bool b && b;
            }
            catch
            {
                return false;
            }
        }

        private void SyncFromMatchmakingService(object service)
        {
            try
            {
                object searching = GetInstanceMember(service, "IsSearching") ?? GetInstanceMember(service, "IsInQueue");
                if (searching is bool isSearching && isSearching)
                {
                    StartSearching(true);
                }

                object found = GetInstanceMember(service, "HasMatch") ?? GetInstanceMember(service, "IsMatchFound");
                object matchId = GetInstanceMember(service, "MatchId") ?? GetInstanceMember(service, "CurrentMatchId");
                if (found is bool hasMatch && hasMatch)
                {
                    NotifyMatchFound(matchId as string ?? string.Empty);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsWarmupQueueBridge] Failed to sync matchmaking service state: {ex.Message}");
            }
        }

        private bool TryBindEvent(object target, string[] eventNames, string handlerMethodName, out EventInfo boundEvent, out Delegate boundHandler)
        {
            boundEvent = null;
            boundHandler = null;
            if (target == null || eventNames == null) return false;

            Type targetType = target.GetType();
            for (int i = 0; i < eventNames.Length; i++)
            {
                string eventName = eventNames[i];
                if (string.IsNullOrWhiteSpace(eventName)) continue;

                EventInfo evt = targetType.GetEvent(eventName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (evt == null || evt.AddMethod == null || evt.EventHandlerType == null) continue;

                try
                {
                    MethodInfo handlerMethod = ResolveHandlerMethod(handlerMethodName, evt.EventHandlerType);
                    if (handlerMethod == null) continue;

                    Delegate handler = CreateDelegateForEvent(evt.EventHandlerType, handlerMethod);
                    if (handler == null) continue;

                    evt.AddEventHandler(target, handler);
                    boundEvent = evt;
                    boundHandler = handler;
                    return true;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[UgsWarmupQueueBridge] Failed to bind event '{eventName}' on {targetType.Name}: {ex.Message}");
                }
            }

            return false;
        }

        private MethodInfo ResolveHandlerMethod(string handlerMethodName, Type eventHandlerType)
        {
            if (string.IsNullOrWhiteSpace(handlerMethodName) || eventHandlerType == null) return null;

            MethodInfo invoke = eventHandlerType.GetMethod("Invoke");
            ParameterInfo[] invokeParams = invoke != null ? invoke.GetParameters() : Array.Empty<ParameterInfo>();
            Type[] paramTypes = new Type[invokeParams.Length];
            for (int i = 0; i < invokeParams.Length; i++)
            {
                paramTypes[i] = invokeParams[i].ParameterType;
            }

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            MethodInfo exact = typeof(UgsWarmupQueueBridge).GetMethod(handlerMethodName, flags, null, paramTypes, null);
            if (exact != null) return exact;

            // Prefer no-arg handler for parameterless events, otherwise single-string handler.
            if (paramTypes.Length == 0)
            {
                return typeof(UgsWarmupQueueBridge).GetMethod(handlerMethodName, flags, null, Type.EmptyTypes, null);
            }

            if (paramTypes.Length == 1)
            {
                MethodInfo stringHandler = typeof(UgsWarmupQueueBridge).GetMethod(handlerMethodName, flags, null, new[] { typeof(string) }, null);
                if (stringHandler != null) return stringHandler;

                return typeof(UgsWarmupQueueBridge).GetMethod(handlerMethodName, flags, null, Type.EmptyTypes, null);
            }

            return null;
        }

        private static void TryUnbindEvent(object target, EventInfo evt, Delegate handler)
        {
            if (target == null || evt == null || handler == null) return;
            try
            {
                evt.RemoveEventHandler(target, handler);
            }
            catch
            {
                // Ignore unbind failures during teardown.
            }
        }

        private Delegate CreateDelegateForEvent(Type eventHandlerType, MethodInfo handlerMethod)
        {
            if (eventHandlerType == null || handlerMethod == null) return null;

            try
            {
                if (eventHandlerType == typeof(Action))
                {
                    return Delegate.CreateDelegate(eventHandlerType, this, handlerMethod, false);
                }

                if (eventHandlerType == typeof(Action<string>))
                {
                    return Delegate.CreateDelegate(eventHandlerType, this, handlerMethod, false);
                }

                if (eventHandlerType.IsGenericType && eventHandlerType.GetGenericTypeDefinition() == typeof(Action<>))
                {
                    return Delegate.CreateDelegate(eventHandlerType, this, handlerMethod, false);
                }

                // Fallback: try direct create; works when signature matches.
                return Delegate.CreateDelegate(eventHandlerType, this, handlerMethod, false);
            }
            catch
            {
                return null;
            }
        }

        private void HandleBoundMatchFound()
        {
            NotifyMatchFound(string.Empty);
        }

        private void HandleBoundMatchFound(string matchId)
        {
            NotifyMatchFound(matchId);
        }

        private void HandleBoundSearchStarted()
        {
            StartSearching(true);
        }

        private void HandleBoundSearchStarted(string _)
        {
            StartSearching(true);
        }

        private void HandleBoundCancelled()
        {
            Cancel("Matchmaking cancelled");
        }

        private void HandleBoundCancelled(string reason)
        {
            Cancel(string.IsNullOrWhiteSpace(reason) ? "Matchmaking cancelled" : reason);
        }

        private void HandleBoundFailed()
        {
            Cancel("Matchmaking failed");
        }

        private void HandleBoundFailed(string reason)
        {
            Cancel(string.IsNullOrWhiteSpace(reason) ? "Matchmaking failed" : reason);
        }

        private static bool TryInvokeMatchmakingMethod(object target, params string[] methodNames)
        {
            if (target == null || methodNames == null) return false;

            Type type = target.GetType();
            for (int i = 0; i < methodNames.Length; i++)
            {
                string name = methodNames[i];
                if (string.IsNullOrWhiteSpace(name)) continue;

                MethodInfo method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (method == null) continue;

                try
                {
                    object result = method.Invoke(target, null);
                    if (result is Task task)
                    {
                        task.ContinueWith(completed =>
                        {
                            if (completed.IsFaulted && completed.Exception != null)
                            {
                                Debug.LogWarning($"[UgsWarmupQueueBridge] Matchmaking method {type.Name}.{name} failed: {completed.Exception.GetBaseException().Message}");
                            }
                        }, TaskContinuationOptions.OnlyOnFaulted);
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[UgsWarmupQueueBridge] Failed invoking matchmaking method {type.Name}.{name}: {ex.Message}");
                }
            }

            return false;
        }

        private static object FindServiceInstanceByTypeName(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName)) return null;

            Type type = FindType(typeName);
            if (type == null) return null;

            object instance = GetStaticMember(type, "Instance") ?? GetStaticMember(type, "Current") ?? GetStaticMember(type, "Singleton");
            if (instance != null) return instance;

            if (typeof(UnityEngine.Object).IsAssignableFrom(type))
            {
                try
                {
                    UnityEngine.Object found = UnityEngine.Object.FindFirstObjectByType(type) as UnityEngine.Object;
                    return found;
                }
                catch
                {
                    // Fallback below.
                }
            }

            try
            {
                UnityEngine.Object[] objects = Resources.FindObjectsOfTypeAll(type);
                for (int i = 0; i < objects.Length; i++)
                {
                    UnityEngine.Object obj = objects[i];
                    if (obj != null) return obj;
                }
            }
            catch
            {
                // Ignore lookup failures.
            }

            return null;
        }

        private static bool GetBoolMember(object obj, string name)
        {
            object value = GetInstanceMember(obj, name);
            return value is bool b && b;
        }

        private static object GetInstanceMember(object obj, string name)
        {
            if (obj == null || string.IsNullOrWhiteSpace(name)) return null;
            Type type = obj.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            try
            {
                PropertyInfo prop = type.GetProperty(name, flags);
                if (prop != null && prop.CanRead && prop.GetIndexParameters().Length == 0)
                {
                    return prop.GetValue(obj);
                }

                FieldInfo field = type.GetField(name, flags);
                if (field != null)
                {
                    return field.GetValue(obj);
                }
            }
            catch
            {
                // Ignore reflection read failures.
            }

            return null;
        }

        private static object GetStaticMember(Type type, string name)
        {
            if (type == null || string.IsNullOrWhiteSpace(name)) return null;
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

            try
            {
                PropertyInfo prop = type.GetProperty(name, flags);
                if (prop != null && prop.CanRead && prop.GetIndexParameters().Length == 0)
                {
                    return prop.GetValue(null);
                }

                FieldInfo field = type.GetField(name, flags);
                if (field != null)
                {
                    return field.GetValue(null);
                }
            }
            catch
            {
                // Ignore reflection read failures.
            }

            return null;
        }

        private static void InvokeMemberIfExists(object obj, string methodName)
        {
            if (obj == null || string.IsNullOrWhiteSpace(methodName)) return;
            Type type = obj.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo method = type.GetMethod(methodName, flags, null, Type.EmptyTypes, null);
            if (method == null) return;
            method.Invoke(obj, null);
        }

        private static Type FindType(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;

            Type type = Type.GetType(name);
            if (type != null) return type;

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Assembly assembly = assemblies[i];
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types;
                }
                catch
                {
                    continue;
                }

                if (types == null) continue;
                for (int j = 0; j < types.Length; j++)
                {
                    Type t = types[j];
                    if (t == null) continue;
                    if (t.FullName == name || t.Name == name)
                    {
                        return t;
                    }
                }
            }

            return null;
        }
    }
}