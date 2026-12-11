using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using CS2Prototype.Core;

namespace CS2Prototype.Network.UGS.Matchmaking
{
    /// <summary>
    /// Observes competitive match completion and reports results to a UGS/placeholder endpoint.
    /// Hooks GameManager match-end events when available (reflection) and falls back to polling
    /// CompetitiveRankManager match history for newly recorded results.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UgsMatchResultReporter : MonoBehaviour
    {
        private const string PlaceholderEndpoint = "https://ugs-placeholder.example/api/match-results";
        private const float PollIntervalSeconds = 2f;

        [Header("Reporting")]
        [SerializeField] private string endpointUrl = PlaceholderEndpoint;
        [SerializeField] private bool reportOnStart = false;
        [SerializeField] private bool verboseLogging = true;

        private readonly HashSet<string> _reportedMatchIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _reportInFlight = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<Delegate> _subscribedDelegates = new List<Delegate>(4);
        private readonly List<MemberInfo> _subscribedMembers = new List<MemberInfo>(4);
        private object _subscribedTarget;
        private Coroutine _pollRoutine;
        private bool _isQuitting;

        /// <summary>Raised after a match result payload has been prepared for reporting.</summary>
        public event Action<MatchResultPayload> MatchResultReported;

        /// <summary>Endpoint used for reporting. Defaults to a placeholder UGS endpoint.</summary>
        public string EndpointUrl
        {
            get => string.IsNullOrWhiteSpace(endpointUrl) ? PlaceholderEndpoint : endpointUrl.Trim();
            set => endpointUrl = string.IsNullOrWhiteSpace(value) ? PlaceholderEndpoint : value.Trim();
        }

        [Serializable]
        public sealed class MatchResultPayload
        {
            public string matchId;
            public string timestampUtc;
            public string mapName;
            public string result;
            public int ctScore;
            public int tScore;
            public int kills;
            public int deaths;
            public int mmrDelta;
            public int mmrAfter;
            public string source;
            public string playerId;
        }

        private void Awake()
        {
            // Seed with existing history to avoid reporting stale matches on startup unless explicitly requested.
            if (!reportOnStart)
            {
                SeedReportedIdsFromHistory();
            }
        }

        private void OnEnable()
        {
            TryHookGameManagerEvents();
            if (_pollRoutine == null)
            {
                _pollRoutine = StartCoroutine(PollMatchHistoryRoutine());
            }
        }

        private void OnDisable()
        {
            UnhookGameManagerEvents();
            if (_pollRoutine != null)
            {
                StopCoroutine(_pollRoutine);
                _pollRoutine = null;
            }
        }

        private void OnApplicationQuit()
        {
            _isQuitting = true;
        }

        /// <summary>
        /// Attempts to locate GameManager and subscribe to match-end events via reflection.
        /// Safe when events are absent; polling fallback remains active.
        /// </summary>
        public void TryHookGameManagerEvents()
        {
            UnhookGameManagerEvents();

            GameManager gm = FindGameManager();
            if (gm == null)
            {
                LogVerbose("GameManager not found; using polling fallback only.");
                return;
            }

            _subscribedTarget = gm;
            Type gmType = gm.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            // Try common event names that may exist now or be added later.
            string[] eventNames =
            {
                "OnMatchEnded",
                "OnMatchFinished",
                "OnMatchResult",
                "MatchEnded",
                "MatchFinished",
                "MatchResult"
            };

            for (int i = 0; i < eventNames.Length; i++)
            {
                TrySubscribeEvent(gm, gmType, eventNames[i], flags);
            }

            if (_subscribedDelegates.Count > 0)
            {
                LogVerbose($"Subscribed to {_subscribedDelegates.Count} GameManager match event(s) via reflection.");
            }
            else
            {
                LogVerbose("No GameManager match-end events found; using polling fallback.");
            }
        }

        /// <summary>
        /// Forces a history scan and reports any unreported match results.
        /// </summary>
        public void ScanAndReport()
        {
            ReportUnseenHistoryRecords("scan");
        }

        private IEnumerator PollMatchHistoryRoutine()
        {
            WaitForSeconds wait = new WaitForSeconds(PollIntervalSeconds);
            while (!_isQuitting)
            {
                // GameManager may be created (or replaced) after this component; re-hook
                // when nothing is subscribed or the subscribed target is no longer current.
                GameManager currentGm = FindGameManager();
                if (currentGm != null &&
                    (_subscribedDelegates.Count == 0 || !ReferenceEquals(_subscribedTarget, currentGm)))
                {
                    TryHookGameManagerEvents();
                }

                ReportUnseenHistoryRecords("poll");
                yield return wait;
            }
        }

        private void SeedReportedIdsFromHistory()
        {
            CompetitiveProfileData profile = CompetitiveRankManager.Profile;
            if (profile == null || profile.history == null) return;

            for (int i = 0; i < profile.history.Count; i++)
            {
                MatchHistoryRecord record = profile.history[i];
                if (record != null && !string.IsNullOrWhiteSpace(record.matchId))
                {
                    _reportedMatchIds.Add(record.matchId);
                }
            }
        }

        private void ReportUnseenHistoryRecords(string source)
        {
            CompetitiveProfileData profile = CompetitiveRankManager.Profile;
            if (profile == null || profile.history == null || profile.history.Count == 0) return;

            // History is newest-first in CompetitiveRankManager; report oldest unseen first for stable ordering.
            for (int i = profile.history.Count - 1; i >= 0; i--)
            {
                MatchHistoryRecord record = profile.history[i];
                if (record == null || string.IsNullOrWhiteSpace(record.matchId)) continue;
                if (_reportedMatchIds.Contains(record.matchId)) continue;
                if (_reportInFlight.Contains(record.matchId)) continue;

                // Only marked as reported after a successful send (see SendReportCoroutine);
                // in-flight tracking prevents duplicate sends from event + poll meanwhile.
                _reportInFlight.Add(record.matchId);
                ReportMatchRecord(record, source);
            }
        }

        private void ReportMatchRecord(MatchHistoryRecord record, string source)
        {
            if (record == null) return;

            MatchResultPayload payload = new MatchResultPayload
            {
                matchId = record.matchId,
                timestampUtc = record.timestampUtc,
                mapName = record.mapName,
                result = record.result,
                ctScore = record.ctScore,
                tScore = record.tScore,
                kills = record.kills,
                deaths = record.deaths,
                mmrDelta = record.mmrDelta,
                mmrAfter = record.mmrAfter,
                source = source,
                playerId = ResolvePlayerId()
            };

            LogVerbose($"Match result detected ({source}): {payload.matchId} {payload.result} {payload.ctScore}:{payload.tScore} MMR {payload.mmrAfter} ({payload.mmrDelta:+#;-#;0})");

            try
            {
                MatchResultReported?.Invoke(payload);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsMatchResultReporter] MatchResultReported handler failed: {ex.Message}");
            }

            try
            {
                StartCoroutine(SendReportCoroutine(payload));
            }
            catch (Exception ex)
            {
                _reportInFlight.Remove(payload.matchId);
                Debug.LogWarning($"[UgsMatchResultReporter] Failed to start report coroutine: {ex.Message}");
            }
        }

        private IEnumerator SendReportCoroutine(MatchResultPayload payload)
        {
            string json = JsonUtility.ToJson(payload);
            string url = EndpointUrl;

            // Placeholder endpoint: log and skip network I/O for obvious placeholder domains.
            if (IsPlaceholderEndpoint(url))
            {
                Debug.Log($"[UgsMatchResultReporter] Placeholder report (no network send): {url}\n{json}");
                MarkReported(payload.matchId);
                yield break;
            }

            byte[] body = Encoding.UTF8.GetBytes(json);
            const int maxAttempts = 3;
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                bool ok = false;
                long responseCode = 0;
                string requestError = null;
                using (UnityWebRequest req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
                {
                    req.uploadHandler = new UploadHandlerRaw(body);
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = 10;

                    yield return req.SendWebRequest();

#if UNITY_2020_2_OR_NEWER
                    ok = req.result == UnityWebRequest.Result.Success;
#else
                    ok = !req.isNetworkError && !req.isHttpError;
#endif
                    responseCode = req.responseCode;
                    requestError = req.error;
                }

                if (ok)
                {
                    LogVerbose($"Reported match {payload.matchId} to {url} (HTTP {responseCode}, attempt {attempt}).");
                    MarkReported(payload.matchId);
                    yield break;
                }

                Debug.LogWarning($"[UgsMatchResultReporter] Report failed for {payload.matchId} (attempt {attempt}/{maxAttempts}): HTTP {responseCode} {requestError}");
                if (attempt < maxAttempts)
                    yield return new WaitForSeconds(2f * attempt);
            }

            // All retries failed: stay unreported so the next poll/event scan retries.
            _reportInFlight.Remove(payload.matchId);
        }

        private static bool IsPlaceholderEndpoint(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return true;
            return url.IndexOf("placeholder.example", StringComparison.OrdinalIgnoreCase) >= 0
                || url.IndexOf("example.invalid", StringComparison.OrdinalIgnoreCase) >= 0
                || url.IndexOf("localhost/placeholder", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void MarkReported(string matchId)
        {
            if (!string.IsNullOrWhiteSpace(matchId))
                _reportedMatchIds.Add(matchId);
            _reportInFlight.Remove(matchId);
        }

        private static string ResolvePlayerId()
        {
            // Best-effort compile-safe player identity resolution. PlayerId on
            // UgsAuthService is an instance property, so read it from an instance;
            // never fall back to deviceUniqueIdentifier as a player identity.
            try
            {
                Type authType = FindType("CS2Prototype.Network.UGS.Auth.UgsAuthService");
                if (authType != null)
                {
                    object instance = Activator.CreateInstance(authType);
                    string[] memberNames = { "PlayerId", "CurrentPlayerId", "UserId", "CurrentUserId" };
                    for (int i = 0; i < memberNames.Length; i++)
                    {
                        string value = ReadInstanceStringMember(authType, instance, memberNames[i]);
                        if (!string.IsNullOrWhiteSpace(value)) return value;
                    }
                }
            }
            catch
            {
                // Ignore; player id is optional metadata.
            }

            return string.Empty;
        }

        private static string ReadInstanceStringMember(Type type, object instance, string name)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.IgnoreCase;
            PropertyInfo prop = type.GetProperty(name, flags);
            if (prop != null && prop.PropertyType == typeof(string))
            {
                object value = prop.GetValue(instance);
                return value as string;
            }

            FieldInfo field = type.GetField(name, flags);
            if (field != null && field.FieldType == typeof(string))
            {
                object value = field.GetValue(instance);
                return value as string;
            }

            return null;
        }

        private void TrySubscribeEvent(object target, Type targetType, string eventName, BindingFlags flags)
        {
            EventInfo evt = targetType.GetEvent(eventName, flags);
            if (evt == null || evt.EventHandlerType == null) return;

            try
            {
                Delegate handler = CreateDelegateForEvent(evt.EventHandlerType);
                if (handler == null) return;

                evt.AddEventHandler(target, handler);
                _subscribedDelegates.Add(handler);
                _subscribedMembers.Add(evt);
            }
            catch (Exception ex)
            {
                LogVerbose($"Failed to subscribe {eventName}: {ex.Message}");
            }
        }

        private Delegate CreateDelegateForEvent(Type handlerType)
        {
            MethodInfo invoke = handlerType.GetMethod("Invoke");
            if (invoke == null) return null;

            ParameterInfo[] parameters = invoke.GetParameters();
            // Prefer no-arg handler: Action
            if (parameters.Length == 0)
            {
                Action action = HandleReflectedMatchEvent;
                return Delegate.CreateDelegate(handlerType, action.Target, action.Method, false);
            }

            // For any single-arg or multi-arg event, subscribe with a dynamic proxy if possible.
            // We use a generic wrapper method via reflection to match the signature.
            if (parameters.Length == 1)
            {
                MethodInfo method = typeof(UgsMatchResultReporter).GetMethod(nameof(HandleReflectedMatchEventOneArg), BindingFlags.Instance | BindingFlags.NonPublic);
                if (method == null) return null;
                MethodInfo closed = method.MakeGenericMethod(parameters[0].ParameterType);
                return Delegate.CreateDelegate(handlerType, this, closed, false);
            }

            // Unsupported signature; polling fallback covers this case.
            return null;
        }

        private void HandleReflectedMatchEvent()
        {
            ReportUnseenHistoryRecords("event");
        }

        private void HandleReflectedMatchEventOneArg<T>(T _)
        {
            ReportUnseenHistoryRecords("event");
        }

        private void UnhookGameManagerEvents()
        {
            if (_subscribedTarget == null || _subscribedDelegates.Count == 0)
            {
                _subscribedDelegates.Clear();
                _subscribedMembers.Clear();
                _subscribedTarget = null;
                return;
            }

            for (int i = 0; i < _subscribedDelegates.Count && i < _subscribedMembers.Count; i++)
            {
                try
                {
                    if (_subscribedMembers[i] is EventInfo evt)
                    {
                        evt.RemoveEventHandler(_subscribedTarget, _subscribedDelegates[i]);
                    }
                }
                catch
                {
                    // Best-effort unsubscribe.
                }
            }

            _subscribedDelegates.Clear();
            _subscribedMembers.Clear();
            _subscribedTarget = null;
        }

        private static GameManager FindGameManager()
        {
            try
            {
#if UNITY_2023_1_OR_NEWER
                return UnityEngine.Object.FindFirstObjectByType<GameManager>();
#else
                return UnityEngine.Object.FindObjectOfType<GameManager>();
#endif
            }
            catch
            {
                return null;
            }
        }

        private static Type FindType(string name)
        {
            Type type = Type.GetType(name);
            if (type != null) return type;

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try
                {
                    type = assemblies[i].GetType(name);
                    if (type != null) return type;
                }
                catch
                {
                    // Ignore assembly inspection failures.
                }
            }

            return null;
        }

        private void LogVerbose(string message)
        {
            if (verboseLogging)
            {
                Debug.Log($"[UgsMatchResultReporter] {message}");
            }
        }
    }
}