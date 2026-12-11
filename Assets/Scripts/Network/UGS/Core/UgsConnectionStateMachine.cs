using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.Network.UGS.Core
{
    /// <summary>
    /// Connection lifecycle states for Unity Gaming Services networking.
    /// </summary>
    public enum UgsConnectionState
    {
        Disconnected = 0,
        Initializing = 1,
        Authenticating = 2,
        Authenticated = 3,
        CreatingRelay = 4,
        JoiningRelay = 5,
        ConnectedHost = 6,
        ConnectedClient = 7,
        Reconnecting = 8,
        Failed = 9
    }

    /// <summary>
    /// Thread-safe state machine for UGS connection flow. Optionally publishes
    /// <see cref="ConnectionStateChangedEvent"/> to a <see cref="UgsEventBus"/>.
    /// </summary>
    public sealed class UgsConnectionStateMachine
    {
        private static readonly Dictionary<UgsConnectionState, HashSet<UgsConnectionState>> DefaultTransitions =
            new Dictionary<UgsConnectionState, HashSet<UgsConnectionState>>
            {
                { UgsConnectionState.Disconnected,   new HashSet<UgsConnectionState> { UgsConnectionState.Initializing } },
                { UgsConnectionState.Initializing,   new HashSet<UgsConnectionState> { UgsConnectionState.Authenticating, UgsConnectionState.Failed, UgsConnectionState.Disconnected } },
                { UgsConnectionState.Authenticating, new HashSet<UgsConnectionState> { UgsConnectionState.Authenticated, UgsConnectionState.Failed, UgsConnectionState.Disconnected } },
                { UgsConnectionState.Authenticated,  new HashSet<UgsConnectionState> { UgsConnectionState.CreatingRelay, UgsConnectionState.JoiningRelay, UgsConnectionState.Failed, UgsConnectionState.Disconnected } },
                { UgsConnectionState.CreatingRelay,  new HashSet<UgsConnectionState> { UgsConnectionState.ConnectedHost, UgsConnectionState.Failed, UgsConnectionState.Disconnected, UgsConnectionState.Reconnecting } },
                { UgsConnectionState.JoiningRelay,   new HashSet<UgsConnectionState> { UgsConnectionState.ConnectedClient, UgsConnectionState.Failed, UgsConnectionState.Disconnected, UgsConnectionState.Reconnecting } },
                { UgsConnectionState.ConnectedHost,  new HashSet<UgsConnectionState> { UgsConnectionState.Reconnecting, UgsConnectionState.Failed, UgsConnectionState.Disconnected } },
                { UgsConnectionState.ConnectedClient,new HashSet<UgsConnectionState> { UgsConnectionState.Reconnecting, UgsConnectionState.Failed, UgsConnectionState.Disconnected } },
                { UgsConnectionState.Reconnecting,   new HashSet<UgsConnectionState> { UgsConnectionState.Initializing, UgsConnectionState.Authenticating, UgsConnectionState.Authenticated, UgsConnectionState.CreatingRelay, UgsConnectionState.JoiningRelay, UgsConnectionState.ConnectedHost, UgsConnectionState.ConnectedClient, UgsConnectionState.Failed, UgsConnectionState.Disconnected } },
                { UgsConnectionState.Failed,         new HashSet<UgsConnectionState> { UgsConnectionState.Disconnected, UgsConnectionState.Initializing, UgsConnectionState.Reconnecting } }
            };

        private readonly object _lock = new object();
        private readonly Dictionary<UgsConnectionState, HashSet<UgsConnectionState>> _transitions;
        private UgsConnectionState _currentState;
        private UgsEventBus _eventBus;

        /// <summary>
        /// Creates a new state machine starting in <see cref="UgsConnectionState.Disconnected"/>.
        /// </summary>
        public UgsConnectionStateMachine(UgsEventBus eventBus = null)
        {
            _currentState = UgsConnectionState.Disconnected;
            _eventBus = eventBus;
            _transitions = CloneTransitions(DefaultTransitions);
        }

        /// <summary>
        /// Gets the current connection state.
        /// </summary>
        public UgsConnectionState CurrentState
        {
            get
            {
                lock (_lock)
                {
                    return _currentState;
                }
            }
        }

        /// <summary>
        /// Gets or sets the event bus used to publish <see cref="ConnectionStateChangedEvent"/>.
        /// </summary>
        public UgsEventBus EventBus
        {
            get
            {
                lock (_lock)
                {
                    return _eventBus;
                }
            }
            set
            {
                lock (_lock)
                {
                    _eventBus = value;
                }
            }
        }

        /// <summary>
        /// Raised after a successful state transition. Invoked outside the state lock.
        /// </summary>
        public event Action<ConnectionStateChangedEvent> StateChanged;

        /// <summary>
        /// Returns true when a transition from the current state to <paramref name="nextState"/> is allowed.
        /// </summary>
        public bool CanTransition(UgsConnectionState nextState)
        {
            lock (_lock)
            {
                return CanTransitionUnlocked(_currentState, nextState);
            }
        }

        /// <summary>
        /// Attempts to transition to <paramref name="nextState"/>.
        /// Returns false when the transition is not allowed or the state is unchanged.
        /// </summary>
        public bool TryTransition(UgsConnectionState nextState, string reason = null)
        {
            ConnectionStateChangedEvent evt;
            Action<ConnectionStateChangedEvent> stateChangedHandlers;
            UgsEventBus bus;

            lock (_lock)
            {
                if (!CanTransitionUnlocked(_currentState, nextState))
                {
                    return false;
                }

                UgsConnectionState previous = _currentState;
                _currentState = nextState;
                evt = new ConnectionStateChangedEvent(previous, nextState, reason);
                stateChangedHandlers = StateChanged;
                bus = _eventBus;
            }

            bus?.Publish(evt);
            InvokeStateChangedSafely(stateChangedHandlers, evt);
            return true;
        }

        /// <summary>
        /// Sets the current state without validating the transition graph.
        /// Intended for recovery, reconnection resets, or initialization paths.
        /// Internal: external callers must go through the validated TryTransition graph.
        /// </summary>
        internal bool ForceSetState(UgsConnectionState nextState, string reason = null)
        {
            ConnectionStateChangedEvent evt;
            Action<ConnectionStateChangedEvent> stateChangedHandlers;
            UgsEventBus bus;
            bool changed;

            lock (_lock)
            {
                changed = _currentState != nextState;
                UgsConnectionState previous = _currentState;
                _currentState = nextState;
                evt = new ConnectionStateChangedEvent(previous, nextState, reason);
                stateChangedHandlers = StateChanged;
                bus = _eventBus;
            }

            if (!changed)
            {
                return false;
            }

            bus?.Publish(evt);
            InvokeStateChangedSafely(stateChangedHandlers, evt);
            return true;
        }

        /// <summary>
        /// Adds or replaces an allowed transition rule. Useful for tests or specialized flows.
        /// Internal: external callers must not widen the validated transition graph.
        /// </summary>
        internal void AllowTransition(UgsConnectionState fromState, UgsConnectionState toState)
        {
            lock (_lock)
            {
                if (!_transitions.TryGetValue(fromState, out HashSet<UgsConnectionState> allowed))
                {
                    allowed = new HashSet<UgsConnectionState>();
                    _transitions[fromState] = allowed;
                }

                allowed.Add(toState);
            }
        }

        /// <summary>
        /// Resets the state machine to <see cref="UgsConnectionState.Disconnected"/> without validation.
        /// </summary>
        public void Reset(string reason = "Reset")
        {
            ForceSetState(UgsConnectionState.Disconnected, reason);
        }

        private static void InvokeStateChangedSafely(Action<ConnectionStateChangedEvent> handlers, ConnectionStateChangedEvent evt)
        {
            if (handlers == null)
                return;
            foreach (Action<ConnectionStateChangedEvent> handler in handlers.GetInvocationList())
            {
                try { handler(evt); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }

        private bool CanTransitionUnlocked(UgsConnectionState fromState, UgsConnectionState toState)
        {
            if (fromState == toState) return false;

            return _transitions.TryGetValue(fromState, out HashSet<UgsConnectionState> allowed)
                   && allowed.Contains(toState);
        }

        private static Dictionary<UgsConnectionState, HashSet<UgsConnectionState>> CloneTransitions(
            Dictionary<UgsConnectionState, HashSet<UgsConnectionState>> source)
        {
            var clone = new Dictionary<UgsConnectionState, HashSet<UgsConnectionState>>(source.Count);
            foreach (KeyValuePair<UgsConnectionState, HashSet<UgsConnectionState>> pair in source)
            {
                clone[pair.Key] = new HashSet<UgsConnectionState>(pair.Value);
            }

            return clone;
        }
    }
}
