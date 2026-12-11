using System;
using System.Collections.Generic;

namespace CS2Prototype.Network.UGS.Security
{
    /// <summary>
    /// Defines the rate limit for a named action.
    /// Uses a token-bucket model: <see cref="Burst"/> is the maximum instantaneous tokens,
    /// and <see cref="RefillPerSecond"/> controls sustained throughput.
    /// </summary>
    public readonly struct NetworkRateLimitRule
    {
        public NetworkRateLimitRule(int burst, double refillPerSecond)
        {
            if (burst < 1) burst = 1;
            if (refillPerSecond <= 0d || double.IsNaN(refillPerSecond) || double.IsInfinity(refillPerSecond)) refillPerSecond = 0.001d;

            Burst = burst;
            RefillPerSecond = refillPerSecond;
        }

        /// <summary>
        /// Maximum number of tokens available at once.
        /// </summary>
        public int Burst { get; }

        /// <summary>
        /// Tokens added per second, up to <see cref="Burst"/>.
        /// </summary>
        public double RefillPerSecond { get; }

        /// <summary>
        /// Creates a rule allowing <paramref name="maxActions"/> per <paramref name="windowSeconds"/>.
        /// Burst is set to <paramref name="maxActions"/> for simple window-like behavior.
        /// </summary>
        public static NetworkRateLimitRule PerWindow(int maxActions, double windowSeconds)
        {
            if (maxActions < 1) maxActions = 1;
            if (windowSeconds <= 0d || double.IsNaN(windowSeconds) || double.IsInfinity(windowSeconds)) windowSeconds = 1d;
            return new NetworkRateLimitRule(maxActions, maxActions / windowSeconds);
        }
    }

    /// <summary>
    /// Result of a rate-limit evaluation.
    /// </summary>
    public readonly struct NetworkRateLimitDecision
    {
        public NetworkRateLimitDecision(bool allowed, string peerId, string action, int violationCount, double retryAfterSeconds)
        {
            Allowed = allowed;
            PeerId = peerId;
            Action = action;
            ViolationCount = violationCount;
            RetryAfterSeconds = retryAfterSeconds < 0d ? 0d : retryAfterSeconds;
        }

        public bool Allowed { get; }
        public string PeerId { get; }
        public string Action { get; }
        public int ViolationCount { get; }
        public double RetryAfterSeconds { get; }
    }

    /// <summary>
    /// Per-peer, per-action token-bucket rate limiter for anti-spam and anti-cheat telemetry.
    /// Thread-safe for concurrent evaluation from networking callbacks.
    /// </summary>
    public sealed class NetworkRateLimiter
    {
        private sealed class BucketState
        {
            public double Tokens;
            public long LastTicks;
            public int Violations;
        }

        private readonly object _lock = new object();
        private readonly Dictionary<string, NetworkRateLimitRule> _rules = new Dictionary<string, NetworkRateLimitRule>(StringComparer.Ordinal);
        private readonly Dictionary<(string Peer, string Action), BucketState> _buckets = new Dictionary<(string Peer, string Action), BucketState>();
        private readonly Func<long> _ticksProvider;
        private readonly double _tickFrequency;

        private NetworkRateLimitRule _defaultRule;
        private bool _hasDefaultRule;

        /// <summary>
        /// Creates a limiter using <see cref="System.Diagnostics.Stopwatch"/> as the time source.
        /// </summary>
        public NetworkRateLimiter()
            : this(System.Diagnostics.Stopwatch.GetTimestamp, System.Diagnostics.Stopwatch.Frequency)
        {
        }

        /// <summary>
        /// Creates a limiter with an injectable time source for deterministic testing.
        /// </summary>
        public NetworkRateLimiter(Func<long> ticksProvider, double tickFrequency)
        {
            _ticksProvider = ticksProvider ?? throw new ArgumentNullException(nameof(ticksProvider));
            _tickFrequency = tickFrequency > 0d && !double.IsNaN(tickFrequency) && !double.IsInfinity(tickFrequency)
                ? tickFrequency : System.Diagnostics.Stopwatch.Frequency;
        }

        /// <summary>
        /// Sets or replaces the rule for an action.
        /// Existing buckets for that action keep their current state.
        /// </summary>
        public void SetRule(string action, NetworkRateLimitRule rule)
        {
            if (string.IsNullOrEmpty(action)) throw new ArgumentException("Action must not be null or empty.", nameof(action));

            lock (_lock)
            {
                _rules[action] = new NetworkRateLimitRule(rule.Burst, rule.RefillPerSecond);
            }
        }

        /// <summary>
        /// Sets a fallback rule used when no action-specific rule has been registered.
        /// </summary>
        public void SetDefaultRule(NetworkRateLimitRule rule)
        {
            lock (_lock)
            {
                _defaultRule = new NetworkRateLimitRule(rule.Burst, rule.RefillPerSecond);
                _hasDefaultRule = true;
            }
        }

        /// <summary>
        /// Removes the action-specific rule.
        /// </summary>
        public bool RemoveRule(string action)
        {
            if (string.IsNullOrEmpty(action)) return false;

            lock (_lock)
            {
                return _rules.Remove(action);
            }
        }

        /// <summary>
        /// Attempts to consume one token for the given peer and action.
        /// Fail-closed: if no rule is configured for the action and no default rule exists, the request is denied.
        /// Call <see cref="SetDefaultRule"/> to allow unconfigured actions under a bounded rule.
        /// </summary>
        public NetworkRateLimitDecision TryConsume(string peerId, string action)
        {
            return TryConsume(peerId, action, 1);
        }

        /// <summary>
        /// Attempts to consume <paramref name="cost"/> tokens for the given peer and action.
        /// Fail-closed: if no rule is configured for the action and no default rule exists, the request is denied.
        /// </summary>
        public NetworkRateLimitDecision TryConsume(string peerId, string action, int cost)
        {
            peerId = peerId ?? string.Empty;
            action = action ?? string.Empty;
            if (cost < 1) cost = 1;

            long nowTicks = _ticksProvider();

            lock (_lock)
            {
                if (!_rules.TryGetValue(action, out NetworkRateLimitRule rule))
                {
                    if (!_hasDefaultRule)
                    {
                        return new NetworkRateLimitDecision(false, peerId, action, 0, 0d);
                    }

                    rule = _defaultRule;
                }

                var key = (peerId, action);
                if (!_buckets.TryGetValue(key, out BucketState state))
                {
                    state = new BucketState
                    {
                        Tokens = rule.Burst,
                        LastTicks = nowTicks,
                        Violations = 0
                    };
                    _buckets[key] = state;
                }

                Refill(state, rule, nowTicks);

                if (state.Tokens >= cost)
                {
                    state.Tokens -= cost;
                    return new NetworkRateLimitDecision(true, peerId, action, state.Violations, 0d);
                }

                if (state.Violations < int.MaxValue) state.Violations++;
                double deficit = cost - state.Tokens;
                double retryAfterSeconds = cost <= rule.Burst ? deficit / rule.RefillPerSecond : double.PositiveInfinity;
                return new NetworkRateLimitDecision(false, peerId, action, state.Violations, retryAfterSeconds);
            }
        }

        /// <summary>
        /// Returns the current recorded violation count for a peer/action bucket.
        /// </summary>
        public int GetViolationCount(string peerId, string action)
        {
            peerId = peerId ?? string.Empty;
            action = action ?? string.Empty;

            lock (_lock)
            {
                return _buckets.TryGetValue((peerId, action), out BucketState state) ? state.Violations : 0;
            }
        }

        /// <summary>
        /// Clears all bucket state for a specific peer.
        /// </summary>
        public void ResetPeer(string peerId)
        {
            peerId = peerId ?? string.Empty;

            lock (_lock)
            {
                if (_buckets.Count == 0) return;

                List<(string Peer, string Action)> keysToRemove = null;
                foreach (var pair in _buckets)
                {
                    if (string.Equals(pair.Key.Peer, peerId, StringComparison.Ordinal))
                    {
                        keysToRemove ??= new List<(string Peer, string Action)>();
                        keysToRemove.Add(pair.Key);
                    }
                }

                if (keysToRemove == null) return;

                for (int i = 0; i < keysToRemove.Count; i++)
                {
                    _buckets.Remove(keysToRemove[i]);
                }
            }
        }

        /// <summary>
        /// Clears all bucket state and violation telemetry.
        /// </summary>
        public void ResetAll()
        {
            lock (_lock)
            {
                _buckets.Clear();
            }
        }

        /// <summary>
        /// Removes buckets that have been idle for at least <paramref name="idleSeconds"/>
        /// and have refilled to full capacity (including buckets with recorded violations,
        /// whose telemetry the caller explicitly chooses to drop by pruning).
        /// </summary>
        public int PruneStaleBuckets(double idleSeconds)
        {
            if (double.IsNaN(idleSeconds) || double.IsPositiveInfinity(idleSeconds)) return 0;
            if (idleSeconds < 0d) idleSeconds = 0d;
            long nowTicks = _ticksProvider();
            double idleTicks = idleSeconds * _tickFrequency;

            lock (_lock)
            {
                if (_buckets.Count == 0) return 0;

                List<(string Peer, string Action)> keysToRemove = null;
                foreach (var pair in _buckets)
                {
                    BucketState state = pair.Value;
                    double elapsedTicks = (double)nowTicks - state.LastTicks;
                    if (elapsedTicks < idleTicks) continue;

                    if (TryGetRuleForKey(pair.Key, out NetworkRateLimitRule rule))
                    {
                        Refill(state, rule, nowTicks);
                        if (state.Tokens < rule.Burst) continue;
                    }

                    keysToRemove ??= new List<(string Peer, string Action)>();
                    keysToRemove.Add(pair.Key);
                }

                if (keysToRemove == null) return 0;

                for (int i = 0; i < keysToRemove.Count; i++)
                {
                    _buckets.Remove(keysToRemove[i]);
                }

                return keysToRemove.Count;
            }
        }

        private bool TryGetRuleForKey((string Peer, string Action) key, out NetworkRateLimitRule rule)
        {
            if (_rules.TryGetValue(key.Action, out rule))
            {
                return true;
            }

            if (_hasDefaultRule)
            {
                rule = _defaultRule;
                return true;
            }

            rule = default;
            return false;
        }

        private void Refill(BucketState state, NetworkRateLimitRule rule, long nowTicks)
        {
            double elapsedTicks = (double)nowTicks - state.LastTicks;
            if (elapsedTicks <= 0)
            {
                if (state.Tokens > rule.Burst) state.Tokens = rule.Burst;
                return;
            }

            double elapsedSeconds = elapsedTicks / _tickFrequency;
            state.Tokens = Math.Min(rule.Burst, state.Tokens + elapsedSeconds * rule.RefillPerSecond);
            state.LastTicks = nowTicks;
        }

    }
}
