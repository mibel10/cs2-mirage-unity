using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using CS2Prototype.Multiplayer;
using UnityEngine;

namespace CS2Prototype.Network.UGS.Sessions
{
    /// <summary>
    /// Hooks UGS/session host-migration signals and rebinds local gameplay state
    /// (ReconnectSnapshot / GameManager) after host changes.
    /// Uses reflection/adapters so it remains compile-safe when optional UGS or game types change.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UgsHostMigrationService : MonoBehaviour
    {
        private sealed class EventBinding
        {
            public object Target;
            public EventInfo EventInfo;
            public Delegate Delegate;
        }

        private readonly List<EventBinding> _sessionEventBindings = new List<EventBinding>(8);
        private readonly object _lock = new object();

        private object _boundSession;
        private GameManagerAdapter _gameManager;
        private OnlineMultiplayerManagerAdapter _onlineManager;
        private ReconnectSnapshot _lastSnapshot;
        private string _lastSnapshotHostId = string.Empty;
        private string _pendingHostId;
        private object _pendingContext;
        private string _pendingSourceEvent;
        private bool _hasPendingSignal;
        private Coroutine _pendingRoutine;
        private string _lastHostId = string.Empty;
        private bool _migrationInProgress;
        private float _lastMigrationTime = -999f;

        /// <summary>Raised when a host-migration/host-changed signal is detected. Arg: new host id (may be empty).</summary>
        public event Action<string> HostMigrationDetected;

        /// <summary>Raised after rebind/snapshot handling completes. Arg: true if a snapshot was captured/applied.</summary>
        public event Action<bool> HostMigrationRebound;

        /// <summary>Last host id observed from session events.</summary>
        public string LastHostId => _lastHostId;

        /// <summary>True while a migration is being handled.</summary>
        public bool IsMigrationInProgress => _migrationInProgress;

        /// <summary>Last reconnect snapshot captured by this service.</summary>
        public ReconnectSnapshot LastSnapshot => _lastSnapshot;

        /// <summary>Optional GameManager target. If null, the service auto-discovers one.</summary>
        public GameObject GameManagerObject;

        /// <summary>Optional OnlineMultiplayerManager/legacy network manager target. If null, auto-discovers.</summary>
        public GameObject OnlineManagerObject;

        [SerializeField] private bool autoDiscoverTargets = true;
        [SerializeField] private bool logEvents = true;

        private void Awake()
        {
            RefreshAdapters();
        }

        private void OnEnable()
        {
            RefreshAdapters();
        }

        private void OnDisable()
        {
            UnbindSession();
        }

        private void OnDestroy()
        {
            UnbindSession();
        }

        /// <summary>
        /// Binds to a session-like object and hooks host migration/host changed events via reflection.
        /// Safe to call repeatedly; previous bindings are removed first.
        /// </summary>
        public void BindSession(object session)
        {
            if (ReferenceEquals(_boundSession, session) && _sessionEventBindings.Count > 0)
                return;

            UnbindSession();
            if (session == null)
                return;

            _boundSession = session;
            TryBindKnownSessionEvents(session);

            // Also inspect nested/common session properties (e.g., CurrentSession, Session, ActiveSession).
            TryBindNestedSession(session, "CurrentSession");
            TryBindNestedSession(session, "Session");
            TryBindNestedSession(session, "ActiveSession");
            TryBindNestedSession(session, "Current");

            if (logEvents)
                Debug.Log($"[UgsHostMigrationService] Bound session '{session.GetType().FullName}' with {_sessionEventBindings.Count} event hook(s).");
        }

        /// <summary>Unbinds all session event hooks.</summary>
        public void UnbindSession()
        {
            lock (_lock)
            {
                for (int i = _sessionEventBindings.Count - 1; i >= 0; i--)
                {
                    EventBinding b = _sessionEventBindings[i];
                    try
                    {
                        if (b?.Target != null && b.EventInfo != null && b.Delegate != null)
                            b.EventInfo.RemoveEventHandler(b.Target, b.Delegate);
                    }
                    catch (Exception ex)
                    {
                        if (logEvents)
                            Debug.LogWarning($"[UgsHostMigrationService] Failed to unbind {b?.EventInfo?.Name}: {ex.Message}");
                    }
                }

                _sessionEventBindings.Clear();
                _boundSession = null;
            }
        }

        /// <summary>
        /// Manually signals host migration. Useful when another UGS service detects migration but cannot expose the session object.
        /// </summary>
        public void NotifyHostMigration(string newHostId = null, object session = null)
        {
            HandleHostMigrationSignal(newHostId, session);
        }

        /// <summary>
        /// Captures a reconnect snapshot from the bound online manager / GameManager state.
        /// </summary>
        public ReconnectSnapshot CaptureSnapshot()
        {
            RefreshAdapters();

            ReconnectSnapshot snapshot = null;
            try
            {
                snapshot = _onlineManager?.CaptureReconnectSnapshot();
            }
            catch (Exception ex)
            {
                if (logEvents)
                    Debug.LogWarning($"[UgsHostMigrationService] Snapshot capture from OnlineMultiplayerManager failed: {ex.Message}");
            }

            if (snapshot == null)
            {
                try
                {
                    snapshot = _gameManager?.CaptureReconnectSnapshot();
                }
                catch (Exception ex)
                {
                    if (logEvents)
                        Debug.LogWarning($"[UgsHostMigrationService] Snapshot capture from GameManager failed: {ex.Message}");
                }
            }

            if (snapshot != null)
            {
                _lastSnapshot = snapshot;
                _lastSnapshotHostId = _lastHostId;
            }

            return snapshot;
        }

        private bool SnapshotMatchesCurrentHost()
        {
            if (_lastSnapshot == null) return false;
            if (string.IsNullOrEmpty(_lastHostId) || string.IsNullOrEmpty(_lastSnapshotHostId)) return true;
            return string.Equals(_lastSnapshotHostId, _lastHostId, StringComparison.Ordinal);
        }

        /// <summary>
        /// Applies the last (or provided) snapshot to available game/network managers.
        /// Returns true if any rebind target accepted the snapshot.
        /// </summary>
        public bool TryRebindState(ReconnectSnapshot snapshot = null)
        {
            RefreshAdapters();
            ReconnectSnapshot snap = snapshot ?? _lastSnapshot ?? CaptureSnapshot();
            if (snap == null)
            {
                if (logEvents)
                    Debug.LogWarning("[UgsHostMigrationService] Rebind requested but no ReconnectSnapshot is available.");
                return false;
            }

            bool rebound = false;
            try
            {
                rebound |= _onlineManager != null && _onlineManager.ApplyReconnectSnapshot(snap);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsHostMigrationService] OnlineMultiplayerManager rebind failed: {ex.Message}");
            }

            try
            {
                rebound |= _gameManager != null && _gameManager.ApplyReconnectSnapshot(snap);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsHostMigrationService] GameManager rebind failed: {ex.Message}");
            }

            _lastSnapshot = snap;
            return rebound;
        }

        private void RefreshAdapters()
        {
            if (!autoDiscoverTargets && GameManagerObject == null && OnlineManagerObject == null)
                return;

            if (_gameManager == null || !_gameManager.IsValid)
            {
                object gm = ResolveTarget(GameManagerObject, "CS2Prototype.Core.GameManager");
                _gameManager = gm != null ? new GameManagerAdapter(gm) : null;
            }

            if (_onlineManager == null || !_onlineManager.IsValid)
            {
                object om = ResolveTarget(OnlineManagerObject, "CS2Prototype.Multiplayer.OnlineMultiplayerManager");
                _onlineManager = om != null ? new OnlineMultiplayerManagerAdapter(om) : null;
            }
        }

        private object ResolveTarget(GameObject explicitObject, string typeName)
        {
            if (explicitObject != null)
            {
                Component[] comps = explicitObject.GetComponents<Component>();
                for (int i = 0; i < comps.Length; i++)
                {
                    Component c = comps[i];
                    if (c != null && IsTypeOrAssignable(c.GetType(), typeName))
                        return c;
                }
            }

            if (!autoDiscoverTargets)
                return null;

            Type t = FindType(typeName);
            if (t == null)
                return null;

            // Prefer singleton/static Instance if available.
            try
            {
                PropertyInfo p = t.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
                if (p != null)
                {
                    object inst = p.GetValue(null, null);
                    if (IsUnityObjectAlive(inst)) return inst;
                }

                FieldInfo f = t.GetField("Instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
                if (f != null)
                {
                    object inst = f.GetValue(null);
                    if (IsUnityObjectAlive(inst)) return inst;
                }
            }
            catch { /* ignore */ }

            try
            {
                UnityEngine.Object found = FindFirstObjectByTypeCompat(t);
                if (IsUnityObjectAlive(found)) return found;
            }
            catch { /* ignore */ }

            return null;
        }

        private void TryBindNestedSession(object parent, string memberName)
        {
            if (parent == null || string.IsNullOrEmpty(memberName)) return;
            try
            {
                Type type = parent.GetType();
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                object nested = null;
                PropertyInfo p = type.GetProperty(memberName, flags);
                if (p != null && p.CanRead && p.GetIndexParameters().Length == 0)
                    nested = p.GetValue(parent, null);
                else
                {
                    FieldInfo f = type.GetField(memberName, flags);
                    if (f != null) nested = f.GetValue(parent);
                }

                if (nested != null && !ReferenceEquals(nested, parent))
                    TryBindKnownSessionEvents(nested);
            }
            catch { /* best-effort */ }
        }

        private void TryBindKnownSessionEvents(object session)
        {
            if (session == null) return;

            // Common UGS/session host-migration event names across SDK versions/wrappers.
            string[] eventNames =
            {
                "SessionHostChanged",
                "HostChanged",
                "HostIdChanged",
                "OnSessionHostChanged",
                "OnHostChanged",
                "HostMigration",
                "HostMigrationStarted",
                "HostMigrationCompleted",
                "OnHostMigration",
                "OnHostMigrationStarted",
                "OnHostMigrationCompleted",
                "SessionMigrated",
                "Migrated",
                "OnMigrated"
            };

            for (int i = 0; i < eventNames.Length; i++)
                TryBindEvent(session, eventNames[i]);
        }

        private void TryBindEvent(object target, string eventName)
        {
            if (target == null || string.IsNullOrEmpty(eventName)) return;
            Type type = target.GetType();
            EventInfo evt = null;
            try
            {
                evt = type.GetEvent(eventName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            }
            catch { /* ignore */ }
            if (evt == null || evt.EventHandlerType == null) return;

            lock (_lock)
            {
                for (int i = 0; i < _sessionEventBindings.Count; i++)
                {
                    EventBinding existing = _sessionEventBindings[i];
                    if (ReferenceEquals(existing.Target, target) && string.Equals(existing.EventInfo?.Name, eventName, StringComparison.Ordinal))
                        return;
                }
            }

            Delegate handler = CreateBridgeDelegate(evt.EventHandlerType, eventName);
            if (handler == null) return;

            try
            {
                evt.AddEventHandler(target, handler);
                lock (_lock)
                {
                    _sessionEventBindings.Add(new EventBinding { Target = target, EventInfo = evt, Delegate = handler });
                }
            }
            catch (Exception ex)
            {
                if (logEvents)
                    Debug.LogWarning($"[UgsHostMigrationService] Could not bind {type.Name}.{eventName}: {ex.Message}");
            }
        }

        private Delegate CreateBridgeDelegate(Type handlerType, string eventName)
        {
            try
            {
                MethodInfo invoke = handlerType.GetMethod("Invoke");
                if (invoke == null) return null;

                ParameterInfo[] ps = invoke.GetParameters();
                if (ps.Length == 0)
                {
                    Action action = () => HandleHostMigrationSignal(string.Empty, null, eventName);
                    return Delegate.CreateDelegate(handlerType, action.Target, action.Method, false);
                }

                if (ps.Length == 1)
                {
                    Type pType = ps[0].ParameterType;
                    if (pType == typeof(string))
                    {
                        Action<string> action = hostId => HandleHostMigrationSignal(hostId, null, eventName);
                        return Delegate.CreateDelegate(handlerType, action.Target, action.Method, false);
                    }

                    // Generic single-arg handler: capture arg and try to extract host id.
                    MethodInfo bridge = typeof(UgsHostMigrationService).GetMethod(nameof(OnSingleArgEventBridge), BindingFlags.NonPublic | BindingFlags.Instance);
                    if (bridge != null)
                    {
                        MethodInfo closed = bridge.MakeGenericMethod(pType);
                        return Delegate.CreateDelegate(handlerType, this, closed, false);
                    }
                }

                if (ps.Length == 2)
                {
                    // Common patterns: (object sender, EventArgs/T args) or (oldHost, newHost)
                    MethodInfo bridge2 = typeof(UgsHostMigrationService).GetMethod(nameof(OnTwoArgEventBridge), BindingFlags.NonPublic | BindingFlags.Instance);
                    if (bridge2 != null)
                    {
                        MethodInfo closed = bridge2.MakeGenericMethod(ps[0].ParameterType, ps[1].ParameterType);
                        return Delegate.CreateDelegate(handlerType, this, closed, false);
                    }
                }
            }
            catch (Exception ex)
            {
                if (logEvents)
                    Debug.LogWarning($"[UgsHostMigrationService] Failed creating delegate for {eventName}: {ex.Message}");
            }

            return null;
        }

        private void OnSingleArgEventBridge<T>(T arg)
        {
            string hostId = ExtractHostId(arg);
            HandleHostMigrationSignal(hostId, arg);
        }

        private void OnTwoArgEventBridge<T1, T2>(T1 arg1, T2 arg2)
        {
            // Prefer arg2 as event args / new host, but inspect both.
            string hostId = ExtractHostId(arg2);
            if (string.IsNullOrEmpty(hostId)) hostId = ExtractHostId(arg1);
            object context = (object)arg2 ?? arg1;
            HandleHostMigrationSignal(hostId, context);
        }

        private void HandleHostMigrationSignal(string newHostId, object context, string sourceEvent = null)
        {
            // Debounce noisy duplicate events from multiple bound surfaces, but
            // coalesce the latest signal instead of dropping it silently.
            if (Time.unscaledTime - _lastMigrationTime < 0.35f)
            {
                _pendingHostId = newHostId;
                _pendingContext = context;
                _pendingSourceEvent = sourceEvent;
                _hasPendingSignal = true;
                if (_pendingRoutine == null)
                    _pendingRoutine = StartCoroutine(ProcessPendingSignalRoutine());
                return;
            }

            _migrationInProgress = true;
            _lastMigrationTime = Time.unscaledTime;
            if (!string.IsNullOrEmpty(newHostId))
                _lastHostId = newHostId;
            else
            {
                string extracted = ExtractHostId(context);
                if (!string.IsNullOrEmpty(extracted)) _lastHostId = extracted;
            }

            if (logEvents)
            {
                string src = string.IsNullOrEmpty(sourceEvent) ? "manual/context" : sourceEvent;
                Debug.Log($"[UgsHostMigrationService] Host migration signal ({src}). hostId='{_lastHostId}'.");
            }

            bool rebound = false;
            try
            {
                HostMigrationDetected?.Invoke(_lastHostId);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsHostMigrationService] HostMigrationDetected handler error: {ex.Message}");
            }

            try
            {
                ReconnectSnapshot snapshot = CaptureSnapshot();
                if (snapshot != null)
                {
                    _lastSnapshot = snapshot;
                    rebound = TryRebindState(snapshot);
                }
                else if (SnapshotMatchesCurrentHost())
                {
                    rebound = TryRebindState(_lastSnapshot);
                }
                else if (logEvents)
                {
                    Debug.LogWarning("[UgsHostMigrationService] Skipping stale snapshot rebind: snapshot host does not match the current signal host.");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsHostMigrationService] Host migration rebind failed: {ex.Message}");
            }
            finally
            {
                _migrationInProgress = false;
            }

            try
            {
                HostMigrationRebound?.Invoke(rebound);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsHostMigrationService] HostMigrationRebound handler error: {ex.Message}");
            }
        }

        private IEnumerator ProcessPendingSignalRoutine()
        {
            while (Time.unscaledTime - _lastMigrationTime < 0.35f)
                yield return null;

            _pendingRoutine = null;
            if (!_hasPendingSignal)
                yield break;

            _hasPendingSignal = false;
            HandleHostMigrationSignal(_pendingHostId, _pendingContext, _pendingSourceEvent);
        }

        private static string ExtractHostId(object obj)
        {
            if (obj == null) return string.Empty;
            if (obj is string s) return s;

            Type t = obj.GetType();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

            // Direct common properties/fields.
            string[] names = { "HostId", "NewHostId", "HostPlayerId", "PlayerId", "Id", "SessionHostId", "NewHost" };
            for (int i = 0; i < names.Length; i++)
            {
                string val = TryReadStringMember(t, obj, names[i], flags);
                if (!string.IsNullOrEmpty(val)) return val;
            }

            // Nested session/host objects.
            string[] nestedNames = { "Session", "CurrentSession", "Host", "NewHost", "Player", "HostPlayer" };
            for (int i = 0; i < nestedNames.Length; i++)
            {
                object nested = TryReadMember(t, obj, nestedNames[i], flags);
                if (nested == null || ReferenceEquals(nested, obj)) continue;
                string nestedId = ExtractHostId(nested);
                if (!string.IsNullOrEmpty(nestedId)) return nestedId;
                if (nested is string ns && !string.IsNullOrEmpty(ns)) return ns;
            }

            return string.Empty;
        }

        private static string TryReadStringMember(Type type, object obj, string name, BindingFlags flags)
        {
            try
            {
                PropertyInfo p = type.GetProperty(name, flags);
                if (p != null && p.CanRead && p.GetIndexParameters().Length == 0)
                {
                    object v = p.GetValue(obj, null);
                    if (v is string s && !string.IsNullOrEmpty(s)) return s;
                    if (v != null)
                    {
                        // Value may be a wrapper with Id/Value.
                        string nested = ExtractHostId(v);
                        if (!string.IsNullOrEmpty(nested)) return nested;
                    }
                }

                FieldInfo f = type.GetField(name, flags);
                if (f != null)
                {
                    object v = f.GetValue(obj);
                    if (v is string s && !string.IsNullOrEmpty(s)) return s;
                    if (v != null)
                    {
                        string nested = ExtractHostId(v);
                        if (!string.IsNullOrEmpty(nested)) return nested;
                    }
                }
            }
            catch { /* ignore */ }

            return string.Empty;
        }

        private static object TryReadMember(Type type, object obj, string name, BindingFlags flags)
        {
            try
            {
                PropertyInfo p = type.GetProperty(name, flags);
                if (p != null && p.CanRead && p.GetIndexParameters().Length == 0)
                    return p.GetValue(obj, null);
                FieldInfo f = type.GetField(name, flags);
                if (f != null) return f.GetValue(obj);
            }
            catch { /* ignore */ }
            return null;
        }

        private static bool IsTypeOrAssignable(Type type, string fullName)
        {
            while (type != null)
            {
                if (string.Equals(type.FullName, fullName, StringComparison.Ordinal))
                    return true;
                type = type.BaseType;
            }
            return false;
        }

        private static bool IsUnityObjectAlive(object obj)
        {
            if (obj == null) return false;
            if (obj is UnityEngine.Object uo) return uo != null;
            return true;
        }

        private static Type FindType(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Type t = Type.GetType(name);
            if (t != null) return t;

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try
                {
                    t = assemblies[i].GetType(name);
                    if (t != null) return t;
                }
                catch { /* ignore */ }
            }

            return null;
        }

        private static UnityEngine.Object FindFirstObjectByTypeCompat(Type type)
        {
            if (type == null) return null;
            try
            {
                // Unity 2023+ API
                MethodInfo m = typeof(UnityEngine.Object).GetMethod(
                    "FindFirstObjectByType",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new[] { typeof(Type) },
                    null);
                if (m != null)
                    return m.Invoke(null, new object[] { type }) as UnityEngine.Object;
            }
            catch { /* ignore */ }

#pragma warning disable CS0618
            try { return UnityEngine.Object.FindObjectOfType(type); }
            catch { return null; }
#pragma warning restore CS0618
        }

        private sealed class GameManagerAdapter
        {
            private readonly object _target;
            private readonly Type _type;

            public GameManagerAdapter(object target)
            {
                _target = target;
                _type = target?.GetType();
            }

            public bool IsValid => IsUnityObjectAlive(_target);

            public ReconnectSnapshot CaptureReconnectSnapshot()
            {
                if (!IsValid) return null;

                // Try direct known methods/properties on GameManager.
                ReconnectSnapshot snap = TryInvokeSnapshotMethod(_target, _type, "GetReconnectSnapshot");
                if (snap != null) return snap;

                snap = TryInvokeSnapshotMethod(_target, _type, "BuildReconnectSnapshot");
                if (snap != null) return snap;

                // Fallback: build from public properties/fields commonly present on GameManager.
                return BuildSnapshotFromState(_target, _type);
            }

            public bool ApplyReconnectSnapshot(ReconnectSnapshot snapshot)
            {
                if (!IsValid || snapshot == null) return false;

                // Stop at the first successful apply; never apply the same snapshot twice.
                bool applied = TryInvokeApply(_target, _type, "ApplyReconnectSnapshot", snapshot)
                    || TryInvokeApply(_target, _type, "ApplyReconnectSnapshotBasicState", snapshot)
                    || TryInvokeApply(_target, _type, "StoreReconnectSnapshot", snapshot)
                    || TryInvokeApply(_target, _type, "OnHostMigrationSnapshot", snapshot)
                    || TryInvokeApply(_target, _type, "RebindAfterHostMigration", snapshot);

                if (!applied)
                {
                    // Minimal state rebind via known properties/fields.
                    applied |= TrySetMember(_type, _target, "RoundNumber", snapshot.roundNumber);
                    applied |= TrySetMember(_type, _target, "CtScore", snapshot.ctScore);
                    applied |= TrySetMember(_type, _target, "TScore", snapshot.tScore);
                }

                return applied;
            }

            private static ReconnectSnapshot BuildSnapshotFromState(object target, Type type)
            {
                try
                {
                    int round = ReadInt(type, target, "RoundNumber");
                    int ct = ReadInt(type, target, "CtScore");
                    int t = ReadInt(type, target, "TScore");
                    if (round == 0 && ct == 0 && t == 0) return null;

                    // Read the real planted-bomb state; never fabricate timer/site.
                    // If a bomb is planted but its site/timer cannot be read, return
                    // null so no partial snapshot is applied.
                    const BindingFlags instanceFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    object plantedObj = TryReadMember(type, target, "_plantedBomb", instanceFlags);
                    bool bombPlanted = false;
                    string bombSite = string.Empty;
                    float bombTimeRemaining = 0f;
                    if (plantedObj != null)
                    {
                        Type plantedType = plantedObj.GetType();
                        object finished = TryReadMember(plantedType, plantedObj, "IsFinished", instanceFlags);
                        bombPlanted = !(finished is bool finishedBool && finishedBool);
                        if (bombPlanted)
                        {
                            object siteObj = TryReadMember(plantedType, plantedObj, "siteName", instanceFlags);
                            object timeObj = TryReadMember(plantedType, plantedObj, "TimeRemaining", instanceFlags);
                            bombSite = siteObj as string ?? string.Empty;
                            if (timeObj is float timeFloat) bombTimeRemaining = timeFloat;
                            else if (timeObj is int timeInt) bombTimeRemaining = timeInt;
                            else return null;
                            if (string.IsNullOrWhiteSpace(bombSite)) return null;
                        }
                    }

                    return new ReconnectSnapshot
                    {
                        roundNumber = round,
                        ctScore = ct,
                        tScore = t,
                        timeRemaining = ReadFloat(type, target, "_roundTimer", "RoundTimer", "TimeRemaining"),
                        isFreeze = ReadBool(type, target, "_onlineIsFreeze", "IsFreezeTime"),
                        isWarmup = ReadBool(type, target, "_onlineIsWarmup", "IsWarmup"),
                        bombCarrierPeerId = ReadInt(type, target, "_onlineBombCarrierPeerId", "BombCarrierPeerId", -1),
                        bombPlanted = bombPlanted,
                        bombTimeRemaining = bombTimeRemaining,
                        bombSite = bombSite
                    };
                }
                catch
                {
                    return null;
                }
            }
        }

        private sealed class OnlineMultiplayerManagerAdapter
        {
            private readonly object _target;
            private readonly Type _type;

            public OnlineMultiplayerManagerAdapter(object target)
            {
                _target = target;
                _type = target?.GetType();
            }

            public bool IsValid => IsUnityObjectAlive(_target);

            public ReconnectSnapshot CaptureReconnectSnapshot()
            {
                if (!IsValid) return null;

                ReconnectSnapshot snap = TryInvokeSnapshotMethod(_target, _type, "GetReconnectSnapshot");
                if (snap != null) return snap;

                // Try GetReconnectSnapshotBytes() -> ReconnectSnapshot.FromBytes.
                try
                {
                    MethodInfo bytesMethod = _type.GetMethod("GetReconnectSnapshotBytes", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
                    if (bytesMethod != null && typeof(byte[]).IsAssignableFrom(bytesMethod.ReturnType))
                    {
                        byte[] bytes = bytesMethod.Invoke(_target, null) as byte[];
                        if (bytes != null && bytes.Length > 0)
                        {
                            return ReconnectSnapshot.FromBytes(bytes);
                        }
                    }
                }
                catch { /* ignore */ }

                // Fallback: private _lastReconnectSnapshot field.
                try
                {
                    FieldInfo f = _type.GetField("_lastReconnectSnapshot", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (f != null && typeof(ReconnectSnapshot).IsAssignableFrom(f.FieldType))
                        return f.GetValue(_target) as ReconnectSnapshot;
                }
                catch { /* ignore */ }

                return null;
            }

            public bool ApplyReconnectSnapshot(ReconnectSnapshot snapshot)
            {
                if (!IsValid || snapshot == null) return false;
                bool applied = TryInvokeApply(_target, _type, "StoreReconnectSnapshot", snapshot)
                    || TryInvokeApply(_target, _type, "ApplyReconnectSnapshot", snapshot)
                    || TryInvokeApply(_target, _type, "ApplyReconnectSnapshotBasicState", snapshot);

                if (!applied)
                {
                    try
                    {
                        FieldInfo f = _type.GetField("_lastReconnectSnapshot", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (f != null && f.FieldType.IsAssignableFrom(typeof(ReconnectSnapshot)))
                        {
                            f.SetValue(_target, snapshot);
                            applied = true;
                        }
                    }
                    catch { /* ignore */ }
                }

                return applied;
            }
        }

        private static ReconnectSnapshot TryInvokeSnapshotMethod(object target, Type type, string methodName)
        {
            if (target == null || type == null) return null;
            try
            {
                MethodInfo m = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
                if (m == null) return null;
                object result = m.Invoke(target, null);
                if (result is ReconnectSnapshot rs) return rs;
                if (result is byte[] bytes && bytes.Length > 0) return ReconnectSnapshot.FromBytes(bytes);
            }
            catch { /* ignore */ }
            return null;
        }

        private static bool TryInvokeApply(object target, Type type, string methodName, ReconnectSnapshot snapshot)
        {
            if (target == null || type == null || snapshot == null) return false;
            try
            {
                MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                for (int i = 0; i < methods.Length; i++)
                {
                    MethodInfo m = methods[i];
                    if (!string.Equals(m.Name, methodName, StringComparison.Ordinal)) continue;
                    ParameterInfo[] ps = m.GetParameters();
                    try
                    {
                        if (ps.Length == 1 && ps[0].ParameterType.IsAssignableFrom(typeof(ReconnectSnapshot)))
                        {
                            m.Invoke(target, new object[] { snapshot });
                            return true;
                        }
                        if (ps.Length == 1 && ps[0].ParameterType == typeof(byte[]))
                        {
                            m.Invoke(target, new object[] { snapshot.ToBytes() });
                            return true;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[UgsHostMigrationService] Apply method '{methodName}' on {type.Name} failed: {ex.GetBaseException().Message}");
                        return false;
                    }
                }
            }
            catch { /* ignore */ }
            return false;
        }

        private static bool TrySetMember(Type type, object target, string name, object value)
        {
            try
            {
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                PropertyInfo p = type.GetProperty(name, flags);
                if (p != null && p.CanWrite)
                {
                    p.SetValue(target, ConvertValue(value, p.PropertyType), null);
                    return true;
                }
                FieldInfo f = type.GetField(name, flags);
                if (f != null && !f.IsInitOnly)
                {
                    f.SetValue(target, ConvertValue(value, f.FieldType));
                    return true;
                }
            }
            catch { /* ignore */ }
            return false;
        }

        private static object ConvertValue(object value, Type targetType)
        {
            if (value == null) return null;
            Type vType = value.GetType();
            if (targetType.IsAssignableFrom(vType)) return value;
            try { return Convert.ChangeType(value, targetType); }
            catch { return value; }
        }

        private static int ReadInt(Type type, object target, params object[] namesOrDefault)
        {
            int def = 0;
            for (int i = 0; i < namesOrDefault.Length; i++)
            {
                if (namesOrDefault[i] is int d) { def = d; continue; }
                string name = namesOrDefault[i] as string;
                if (string.IsNullOrEmpty(name)) continue;
                object v = TryReadMember(type, target, name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (v is int iv) return iv;
                if (v is float fv) return (int)fv;
            }
            return def;
        }

        private static float ReadFloat(Type type, object target, params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                object v = TryReadMember(type, target, names[i], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (v is float fv) return fv;
                if (v is int iv) return iv;
            }
            return 0f;
        }

        private static bool ReadBool(Type type, object target, params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                object v = TryReadMember(type, target, names[i], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (v is bool bv) return bv;
                if (v != null && !(v is UnityEngine.Object uo && uo == null)) return true; // presence means true for object refs like _plantedBomb
                if (v is UnityEngine.Object uo2 && uo2 == null) return false;
            }
            return false;
        }
    }
}
