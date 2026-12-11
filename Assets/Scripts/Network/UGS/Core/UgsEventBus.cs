using System;
using System.Collections.Generic;

namespace CS2Prototype.Network.UGS.Core
{
    /// <summary>
    /// Thread-safe typed publish/subscribe event bus for UGS networking.
    /// Handlers are invoked synchronously on the publishing thread; for Unity
    /// main-thread delivery, publish from the main thread or marshal at the call site.
    /// </summary>
    public sealed class UgsEventBus
    {
        private readonly object _lock = new object();
        private readonly Dictionary<Type, List<Delegate>> _subscriptions = new Dictionary<Type, List<Delegate>>();

        /// <summary>
        /// Subscribes a handler for events of type <typeparamref name="T"/>.
        /// Returns an IDisposable token that removes the subscription when disposed.
        /// The handler delegate is held strongly until the token is disposed: dispose it
        /// before the handler's owner is destroyed, or the owner stays reachable and keeps receiving events.
        /// Subscribing the same handler twice is a no-op (it is invoked once per Publish).
        /// </summary>
        public IDisposable Subscribe<T>(Action<T> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));

            Type type = typeof(T);
            lock (_lock)
            {
                if (!_subscriptions.TryGetValue(type, out List<Delegate> handlers))
                {
                    handlers = new List<Delegate>(4);
                    _subscriptions[type] = handlers;
                }

                if (!handlers.Contains(handler))
                    handlers.Add(handler);
            }

            return new Subscription(this, type, handler);
        }

        /// <summary>
        /// Removes a previously registered handler for events of type <typeparamref name="T"/>.
        /// </summary>
        public void Unsubscribe<T>(Action<T> handler)
        {
            if (handler == null) return;

            Type type = typeof(T);
            lock (_lock)
            {
                if (_subscriptions.TryGetValue(type, out List<Delegate> handlers))
                {
                    while (handlers.Remove(handler)) { }
                    if (handlers.Count == 0)
                    {
                        _subscriptions.Remove(type);
                    }
                }
            }
        }

        /// <summary>
        /// Publishes an event to all current subscribers of type <typeparamref name="T"/>.
        /// Subscriber snapshot is taken under lock; handlers are invoked outside the lock.
        /// </summary>
        public void Publish<T>(T evt)
        {
            Delegate[] snapshot = null;
            Type type = typeof(T);
            lock (_lock)
            {
                if (_subscriptions.TryGetValue(type, out List<Delegate> handlers) && handlers.Count > 0)
                {
                    snapshot = handlers.ToArray();
                }
            }

            if (snapshot == null) return;

            for (int i = 0; i < snapshot.Length; i++)
            {
                try
                {
                    ((Action<T>)snapshot[i]).Invoke(evt);
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogException(ex);
                }
            }
        }

        /// <summary>
        /// Removes all subscriptions.
        /// </summary>
        public void Clear()
        {
            lock (_lock)
            {
                _subscriptions.Clear();
            }
        }

        private void Remove(Type type, Delegate handler)
        {
            lock (_lock)
            {
                if (_subscriptions.TryGetValue(type, out List<Delegate> handlers))
                {
                    while (handlers.Remove(handler)) { }
                    if (handlers.Count == 0)
                    {
                        _subscriptions.Remove(type);
                    }
                }
            }
        }

        private sealed class Subscription : IDisposable
        {
            private UgsEventBus _bus;
            private readonly Type _type;
            private readonly Delegate _handler;

            public Subscription(UgsEventBus bus, Type type, Delegate handler)
            {
                _bus = bus;
                _type = type;
                _handler = handler;
            }

            public void Dispose()
            {
                UgsEventBus bus = _bus;
                if (bus == null) return;
                _bus = null;
                bus.Remove(_type, _handler);
            }
        }
    }

    /// <summary>
    /// Raised when the UGS connection state changes.
    /// </summary>
    public readonly struct ConnectionStateChangedEvent
    {
        public ConnectionStateChangedEvent(UgsConnectionState previousState, UgsConnectionState currentState, string reason = null)
        {
            PreviousState = previousState;
            CurrentState = currentState;
            Reason = reason;
            TimestampUtc = DateTime.UtcNow;
        }

        public UgsConnectionState PreviousState { get; }
        public UgsConnectionState CurrentState { get; }
        public string Reason { get; }
        public DateTime TimestampUtc { get; }
    }

    /// <summary>
    /// Raised when session data or session lifecycle state changes.
    /// </summary>
    public readonly struct SessionChangedEvent
    {
        public SessionChangedEvent(string sessionId, string sessionCode, SessionChangeKind changeKind, string details = null)
        {
            SessionId = sessionId;
            SessionCode = sessionCode;
            ChangeKind = changeKind;
            Details = details;
            TimestampUtc = DateTime.UtcNow;
        }

        public string SessionId { get; }
        public string SessionCode { get; }
        public SessionChangeKind ChangeKind { get; }
        public string Details { get; }
        public DateTime TimestampUtc { get; }
    }

    /// <summary>
    /// Describes the kind of session change carried by <see cref="SessionChangedEvent"/>.
    /// </summary>
    public enum SessionChangeKind
    {
        Unknown = 0,
        Created = 1,
        Joined = 2,
        Updated = 3,
        Left = 4,
        Deleted = 5,
        PlayerJoined = 6,
        PlayerLeft = 7
    }

    /// <summary>
    /// Raised when a UGS networking operation reports an error.
    /// </summary>
    public readonly struct UgsErrorEvent
    {
        public UgsErrorEvent(string source, string message, Exception exception = null, bool isFatal = false)
        {
            Source = source;
            Message = message;
            Exception = exception;
            IsFatal = isFatal;
            TimestampUtc = DateTime.UtcNow;
        }

        public string Source { get; }
        public string Message { get; }
        public Exception Exception { get; }
        public bool IsFatal { get; }
        public DateTime TimestampUtc { get; }
    }
}
