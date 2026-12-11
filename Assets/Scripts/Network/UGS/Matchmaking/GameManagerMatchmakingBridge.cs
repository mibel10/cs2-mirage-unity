using System;
using UnityEngine;
using CS2Prototype.Core;
using CS2Prototype.Multiplayer;

namespace CS2Prototype.Network.UGS.Matchmaking
{
    /// <summary>
    /// Lightweight bridge that exposes matchmaking + warmup queue hooks to <see cref="GameManager"/>.
    /// Other systems (UGS Matchmaker, custom queue, etc.) should call the Notify* methods or wire their
    /// own flow to invoke these callbacks. This file does not modify GameManager.
    /// </summary>
    public class GameManagerMatchmakingBridge : MonoBehaviour
    {
        public static GameManagerMatchmakingBridge Instance { get; private set; }

        [Header("Refs")]
        public GameManager gameManager;

        [Header("Behavior")]
        [Tooltip("If true, NotifyMatchFound will automatically call GameManager.StartOnlineMatch with the found team.")]
        public bool autoStartOnlineMatchOnFound = true;

        /// <summary>True while a matchmaking request is considered in progress (set by Start/Cancel/MatchFound).</summary>
        public bool IsMatchmakingActive { get; private set; }

        public string LastMatchmakingTeam { get; private set; } = "CT";
        public string LastMatchmakingMapId { get; private set; } = "mirage";

        // --- Events: matchmaking ---
        public event Action OnMatchmakingStarted;
        public event Action<string> OnMatchmakingCancelled; // reason (may be null/empty)
        public event Action<MatchFoundData> OnMatchFound;

        // --- Events: warmup queue bridge callbacks ---
        public event Action OnWarmupQueueEntered;
        public event Action<int, int> OnWarmupQueueUpdated; // (currentCount, requiredCount)
        public event Action OnWarmupQueueLeft;
        public event Action OnWarmupQueueReady;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;

            if (gameManager == null)
            {
                gameManager = FindFirstObjectByType<GameManager>();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// Start matchmaking flow (caller/integrator is responsible for talking to the backend).
        /// This toggles local state and raises <see cref="OnMatchmakingStarted"/>.
        /// </summary>
        public void StartMatchmaking(string preferredTeam = "CT", string preferredMapId = "mirage")
        {
            LastMatchmakingTeam = preferredTeam == "T" ? "T" : "CT";
            LastMatchmakingMapId = string.IsNullOrWhiteSpace(preferredMapId) ? "mirage" : preferredMapId.Trim();

            if (IsMatchmakingActive)
                return;

            IsMatchmakingActive = true;
            InvokeSafely(OnMatchmakingStarted, "OnMatchmakingStarted");
        }

        private static void InvokeSafely(Action eventHandler, string eventName)
        {
            if (eventHandler == null) return;
            foreach (Delegate handler in eventHandler.GetInvocationList())
            {
                try { ((Action)handler)(); }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[GameManagerMatchmakingBridge] {eventName} handler threw: {ex}");
                }
            }
        }

        private static void InvokeSafely<T>(Action<T> eventHandler, T arg, string eventName)
        {
            if (eventHandler == null) return;
            foreach (Delegate handler in eventHandler.GetInvocationList())
            {
                try { ((Action<T>)handler)(arg); }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[GameManagerMatchmakingBridge] {eventName} handler threw: {ex}");
                }
            }
        }

        /// <summary>
        /// Cancel an in-progress matchmaking request and raise <see cref="OnMatchmakingCancelled"/>.
        /// </summary>
        public void CancelMatchmaking(string reason = null)
        {
            if (!IsMatchmakingActive)
            {
                return;
            }

            IsMatchmakingActive = false;
            InvokeSafely(OnMatchmakingCancelled, reason, "OnMatchmakingCancelled");
        }

        /// <summary>
        /// Call when a match has been found by the matchmaking backend/queue system.
        /// Raises <see cref="OnMatchFound"/> and optionally starts the online match on <see cref="GameManager"/>.
        /// </summary>
        public void NotifyMatchFound(MatchFoundData data)
        {
            if (MirageMatchPoolSelection.Current == MirageMatchPool.Protected)
            {
                if (IsMatchmakingActive)
                {
                    IsMatchmakingActive = false;
                    InvokeSafely(OnMatchmakingCancelled, "Match found ignored in Protected (EAC) pool.", "OnMatchmakingCancelled");
                }
                return;
            }
            if (data == null)
            {
                data = new MatchFoundData
                {
                    Team = LastMatchmakingTeam,
                    MapId = LastMatchmakingMapId
                };
            }

            IsMatchmakingActive = false;

            InvokeSafely(OnMatchFound, data, "OnMatchFound");

            if (autoStartOnlineMatchOnFound)
            {
                if (gameManager == null)
                {
                    gameManager = FindFirstObjectByType<GameManager>();
                }

                if (gameManager != null)
                {
                    if (!string.IsNullOrWhiteSpace(data.MapId))
                    {
                        gameManager.SelectMapById(data.MapId);
                    }

                    gameManager.StartOnlineMatch(data.Team == "T" ? "T" : "CT");
                }
                else
                {
                    Debug.LogWarning("[GameManagerMatchmakingBridge] Match found but GameManager reference is missing.");
                }
            }
        }

        /// <summary>Bridge callback: player/system entered the warmup queue.</summary>
        public void NotifyWarmupQueueEntered()
        {
            try
            {
                OnWarmupQueueEntered?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameManagerMatchmakingBridge] OnWarmupQueueEntered handler threw: {ex.Message}");
            }
        }

        /// <summary>Bridge callback: warmup queue counts updated.</summary>
        public void NotifyWarmupQueueUpdated(int currentCount, int requiredCount)
        {
            try
            {
                OnWarmupQueueUpdated?.Invoke(currentCount, requiredCount);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameManagerMatchmakingBridge] OnWarmupQueueUpdated handler threw: {ex.Message}");
            }
        }

        /// <summary>Bridge callback: player/system left the warmup queue.</summary>
        public void NotifyWarmupQueueLeft()
        {
            try
            {
                OnWarmupQueueLeft?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameManagerMatchmakingBridge] OnWarmupQueueLeft handler threw: {ex.Message}");
            }
        }

        /// <summary>Bridge callback: warmup queue is ready to proceed (e.g., enough players / timer elapsed).</summary>
        public void NotifyWarmupQueueReady()
        {
            try
            {
                OnWarmupQueueReady?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameManagerMatchmakingBridge] OnWarmupQueueReady handler threw: {ex.Message}");
            }
        }
    }

    [Serializable]
    public class MatchFoundData
    {
        public string Team = "CT";
        public string MapId = "mirage";
        public string MatchId;
        public string JoinCode;
        public string RoomCode;
        public bool IsHost;
    }
}
