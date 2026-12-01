using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

#if UNITY_SERVICES_VIVOX
using Unity.Services.Vivox;
#endif

namespace CS2Prototype.Network.UGS.Vivox
{
    /// <summary>
    /// Logical chat channel used by the CS2 prototype.
    /// </summary>
    public enum VivoxChatChannel
    {
        All = 0,
        Team = 1
    }

    /// <summary>
    /// Immutable message model for Vivox text chat history and UI delivery.
    /// </summary>
    [Serializable]
    public sealed class VivoxChatMessage
    {
        public VivoxChatMessage(
            string messageId,
            VivoxChatChannel channel,
            string channelName,
            string senderId,
            string senderDisplayName,
            string text,
            DateTime utcTimestamp,
            bool isLocalPlayer,
            bool isSystemMessage = false)
        {
            MessageId = messageId ?? string.Empty;
            Channel = channel;
            ChannelName = channelName ?? string.Empty;
            SenderId = senderId ?? string.Empty;
            SenderDisplayName = senderDisplayName ?? string.Empty;
            Text = text ?? string.Empty;
            UtcTimestamp = utcTimestamp;
            IsLocalPlayer = isLocalPlayer;
            IsSystemMessage = isSystemMessage;
        }

        public string MessageId { get; }
        public VivoxChatChannel Channel { get; }
        public string ChannelName { get; }
        public string SenderId { get; }
        public string SenderDisplayName { get; }
        public string Text { get; }
        public DateTime UtcTimestamp { get; }
        public bool IsLocalPlayer { get; }
        public bool IsSystemMessage { get; }

        public override string ToString()
        {
            string prefix = Channel == VivoxChatChannel.Team ? "[TEAM]" : "[ALL]";
            string sender = string.IsNullOrWhiteSpace(SenderDisplayName) ? SenderId : SenderDisplayName;
            return $"{prefix} {sender}: {Text}";
        }
    }

    /// <summary>
    /// Fixed-capacity message history buffer. Oldest messages are discarded when capacity is exceeded.
    /// </summary>
    public sealed class VivoxChatHistoryBuffer
    {
        private readonly object _lock = new object();
        private readonly Queue<VivoxChatMessage> _messages;
        private readonly int _capacity;

        public VivoxChatHistoryBuffer(int capacity = 100)
        {
            _capacity = Mathf.Max(1, capacity);
            _messages = new Queue<VivoxChatMessage>(_capacity);
        }

        public int Capacity => _capacity;

        public int Count
        {
            get
            {
                lock (_lock)
                {
                    return _messages.Count;
                }
            }
        }

        public void Add(VivoxChatMessage message)
        {
            if (message == null)
                return;

            lock (_lock)
            {
                while (_messages.Count >= _capacity)
                {
                    _messages.Dequeue();
                }

                _messages.Enqueue(message);
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _messages.Clear();
            }
        }

        public List<VivoxChatMessage> GetSnapshot()
        {
            lock (_lock)
            {
                return new List<VivoxChatMessage>(_messages);
            }
        }

        public List<VivoxChatMessage> GetSnapshot(VivoxChatChannel channel)
        {
            lock (_lock)
            {
                var result = new List<VivoxChatMessage>(_messages.Count);
                foreach (VivoxChatMessage message in _messages)
                {
                    if (message != null && message.Channel == channel)
                    {
                        result.Add(message);
                    }
                }

                return result;
            }
        }
    }

    /// <summary>
    /// Compile-safe Vivox text chat service for /all and /team channels.
    /// When the Vivox package is unavailable, methods return failures and no SDK calls are made.
    /// </summary>
    public sealed class VivoxTextChatService : IDisposable
    {
        public const int DefaultHistoryCapacity = 100;
        public const string AllChannelPrefix = "all";
        public const string TeamChannelPrefix = "team";

        private readonly object _lock = new object();
        private readonly Dictionary<VivoxChatChannel, string> _joinedChannelNames = new Dictionary<VivoxChatChannel, string>();
        private readonly VivoxChatHistoryBuffer _history;

#if UNITY_SERVICES_VIVOX
        private bool _eventsSubscribed;
#endif

        public VivoxTextChatService(int historyCapacity = DefaultHistoryCapacity)
        {
            _history = new VivoxChatHistoryBuffer(historyCapacity);
        }

        /// <summary>Raised when a text message is received or produced locally.</summary>
        public event Action<VivoxChatMessage> MessageReceived;

        /// <summary>Raised when a channel join succeeds.</summary>
        public event Action<VivoxChatChannel, string> ChannelJoined;

        /// <summary>Raised when a channel leave completes.</summary>
        public event Action<VivoxChatChannel, string> ChannelLeft;

        /// <summary>Raised when a chat operation fails.</summary>
        public event Action<string> Error;

        public bool IsInitialized
        {
            get
            {
#if UNITY_SERVICES_VIVOX
                return VivoxService.Instance != null && VivoxService.Instance.IsLoggedIn;
#else
                return false;
#endif
            }
        }

        public VivoxChatHistoryBuffer History => _history;

        public bool IsChannelJoined(VivoxChatChannel channel)
        {
            lock (_lock)
            {
                return _joinedChannelNames.ContainsKey(channel);
            }
        }

        public string GetJoinedChannelName(VivoxChatChannel channel)
        {
            lock (_lock)
            {
                return _joinedChannelNames.TryGetValue(channel, out string name) ? name : string.Empty;
            }
        }

        public IReadOnlyCollection<VivoxChatChannel> GetJoinedChannels()
        {
            lock (_lock)
            {
                return new List<VivoxChatChannel>(_joinedChannelNames.Keys);
            }
        }

        public Task<bool> JoinAllChannelAsync(string roomId)
        {
            return JoinChannelAsync(VivoxChatChannel.All, BuildChannelName(AllChannelPrefix, roomId));
        }

        public Task<bool> JoinTeamChannelAsync(string roomId, string teamId)
        {
            string normalizedTeam = SanitizeToken(teamId);
            if (string.IsNullOrEmpty(normalizedTeam))
            {
                const string message = "Team ID is required to join /team chat.";
                Debug.LogWarning($"[VivoxTextChatService] {message}");
                Error?.Invoke(message);
                return Task.FromResult(false);
            }

            string roomToken = SanitizeToken(roomId);
            string channelName = string.IsNullOrEmpty(roomToken)
                ? $"{TeamChannelPrefix}-{normalizedTeam}"
                : $"{TeamChannelPrefix}-{roomToken}-{normalizedTeam}";

            return JoinChannelAsync(VivoxChatChannel.Team, channelName);
        }

        public Task<bool> LeaveAllChannelAsync()
        {
            return LeaveChannelAsync(VivoxChatChannel.All);
        }

        public Task<bool> LeaveTeamChannelAsync()
        {
            return LeaveChannelAsync(VivoxChatChannel.Team);
        }

        public Task<bool> SendAllMessageAsync(string text)
        {
            return SendMessageAsync(VivoxChatChannel.All, text);
        }

        public Task<bool> SendTeamMessageAsync(string text)
        {
            return SendMessageAsync(VivoxChatChannel.Team, text);
        }

        public async Task<bool> JoinChannelAsync(VivoxChatChannel channel, string channelName)
        {
            string normalizedName = SanitizeChannelName(channelName);
            if (string.IsNullOrEmpty(normalizedName))
            {
                const string message = "Channel name is required.";
                Debug.LogWarning($"[VivoxTextChatService] {message}");
                Error?.Invoke(message);
                return false;
            }

#if UNITY_SERVICES_VIVOX
            try
            {
                if (VivoxService.Instance == null)
                {
                    const string unavailable = "VivoxService.Instance is null. Initialize and login to Vivox before joining channels.";
                    Debug.LogError($"[VivoxTextChatService] {unavailable}");
                    Error?.Invoke(unavailable);
                    return false;
                }

                SubscribeToVivoxEvents();

                if (IsChannelJoined(channel))
                {
                    string existing = GetJoinedChannelName(channel);
                    if (string.Equals(existing, normalizedName, StringComparison.Ordinal))
                    {
                        return true;
                    }

                    await LeaveChannelAsync(channel).ConfigureAwait(false);
                }

                await VivoxService.Instance.JoinGroupChannelAsync(normalizedName, ChatCapability.TextOnly).ConfigureAwait(false);

                lock (_lock)
                {
                    _joinedChannelNames[channel] = normalizedName;
                }

                Debug.Log($"[VivoxTextChatService] Joined {channel} channel '{normalizedName}'.");
                ChannelJoined?.Invoke(channel, normalizedName);
                return true;
            }
            catch (Exception ex)
            {
                string message = $"Failed to join {channel} channel '{normalizedName}': {ex.Message}";
                Debug.LogError($"[VivoxTextChatService] {message}\n{ex}");
                Error?.Invoke(message);
                return false;
            }
#else
            await Task.CompletedTask.ConfigureAwait(false);
            lock (_lock)
            {
                _joinedChannelNames[channel] = normalizedName;
            }

            Debug.LogWarning($"[VivoxTextChatService] UNITY_SERVICES_VIVOX not defined. Tracking {channel} channel '{normalizedName}' locally only.");
            ChannelJoined?.Invoke(channel, normalizedName);
            return true;
#endif
        }

        public async Task<bool> LeaveChannelAsync(VivoxChatChannel channel)
        {
            string channelName;
            lock (_lock)
            {
                if (!_joinedChannelNames.TryGetValue(channel, out channelName))
                {
                    return true;
                }
            }

#if UNITY_SERVICES_VIVOX
            try
            {
                if (VivoxService.Instance != null)
                {
                    await VivoxService.Instance.LeaveChannelAsync(channelName).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                string message = $"Failed to leave {channel} channel '{channelName}': {ex.Message}";
                Debug.LogError($"[VivoxTextChatService] {message}\n{ex}");
                Error?.Invoke(message);
                return false;
            }
#else
            await Task.CompletedTask.ConfigureAwait(false);
#endif

            lock (_lock)
            {
                _joinedChannelNames.Remove(channel);
            }

            Debug.Log($"[VivoxTextChatService] Left {channel} channel '{channelName}'.");
            ChannelLeft?.Invoke(channel, channelName);
            return true;
        }

        public async Task<bool> SendMessageAsync(VivoxChatChannel channel, string text)
        {
            string normalizedText = NormalizeMessageText(text);
            if (string.IsNullOrEmpty(normalizedText))
            {
                return false;
            }

            string channelName = GetJoinedChannelName(channel);
            if (string.IsNullOrEmpty(channelName))
            {
                string message = $"Cannot send {channel} message: channel is not joined.";
                Debug.LogWarning($"[VivoxTextChatService] {message}");
                Error?.Invoke(message);
                return false;
            }

#if UNITY_SERVICES_VIVOX
            try
            {
                if (VivoxService.Instance == null)
                {
                    const string unavailable = "VivoxService.Instance is null. Cannot send text message.";
                    Debug.LogError($"[VivoxTextChatService] {unavailable}");
                    Error?.Invoke(unavailable);
                    return false;
                }

                await VivoxService.Instance.SendChannelTextMessageAsync(channelName, normalizedText).ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
            {
                string message = $"Failed to send {channel} message: {ex.Message}";
                Debug.LogError($"[VivoxTextChatService] {message}\n{ex}");
                Error?.Invoke(message);
                return false;
            }
#else
            await Task.CompletedTask.ConfigureAwait(false);
            VivoxChatMessage localMessage = CreateLocalMessage(channel, channelName, normalizedText);
            RecordMessage(localMessage);
            return true;
#endif
        }

        public List<VivoxChatMessage> GetHistorySnapshot()
        {
            return _history.GetSnapshot();
        }

        public List<VivoxChatMessage> GetHistorySnapshot(VivoxChatChannel channel)
        {
            return _history.GetSnapshot(channel);
        }

        public void ClearHistory()
        {
            _history.Clear();
        }

        public async Task LeaveAllJoinedChannelsAsync()
        {
            List<VivoxChatChannel> channels;
            lock (_lock)
            {
                channels = new List<VivoxChatChannel>(_joinedChannelNames.Keys);
            }

            for (int i = 0; i < channels.Count; i++)
            {
                await LeaveChannelAsync(channels[i]).ConfigureAwait(false);
            }
        }

        public void Dispose()
        {
#if UNITY_SERVICES_VIVOX
            UnsubscribeFromVivoxEvents();
#endif
            lock (_lock)
            {
                _joinedChannelNames.Clear();
            }
        }

        private void RecordMessage(VivoxChatMessage message)
        {
            if (message == null)
                return;

            _history.Add(message);
            MessageReceived?.Invoke(message);
        }

        private static string BuildChannelName(string prefix, string roomId)
        {
            string roomToken = SanitizeToken(roomId);
            if (string.IsNullOrEmpty(roomToken))
                roomToken = "default";

            return $"{prefix}-{roomToken}";
        }

        private static string SanitizeChannelName(string channelName)
        {
            if (string.IsNullOrWhiteSpace(channelName))
                return string.Empty;

            string trimmed = channelName.Trim();
            char[] chars = trimmed.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                bool isValid = (c >= 'a' && c <= 'z')
                    || (c >= 'A' && c <= 'Z')
                    || (c >= '0' && c <= '9')
                    || c == '-' || c == '_' || c == '.';
                if (!isValid)
                {
                    chars[i] = '-';
                }
            }

            return new string(chars);
        }

        private static string SanitizeToken(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            string trimmed = value.Trim();
            char[] buffer = new char[trimmed.Length];
            int count = 0;
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                bool isValid = (c >= 'a' && c <= 'z')
                    || (c >= 'A' && c <= 'Z')
                    || (c >= '0' && c <= '9')
                    || c == '-' || c == '_';
                if (isValid)
                {
                    buffer[count++] = char.ToLowerInvariant(c);
                }
            }

            return count == 0 ? string.Empty : new string(buffer, 0, count);
        }

        private static string NormalizeMessageText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            string trimmed = text.Trim();
            const int maxLength = 320;
            if (trimmed.Length <= maxLength)
                return trimmed;

            return trimmed.Substring(0, maxLength);
        }

        private VivoxChatMessage CreateLocalMessage(VivoxChatChannel channel, string channelName, string text)
        {
            string senderId = "local";
            string senderName = "LocalPlayer";

#if UNITY_SERVICES_VIVOX
            try
            {
                if (VivoxService.Instance != null && VivoxService.Instance.IsLoggedIn)
                {
                    senderId = VivoxService.Instance.SignedInPlayerId ?? senderId;
                    senderName = ResolveLocalDisplayName(senderId);
                }
            }
            catch
            {
                // Best effort identity; local echo should still work.
            }
#endif

            return new VivoxChatMessage(
                Guid.NewGuid().ToString("N"),
                channel,
                channelName,
                senderId,
                senderName,
                text,
                DateTime.UtcNow,
                true);
        }

#if UNITY_SERVICES_VIVOX
        private void SubscribeToVivoxEvents()
        {
            if (_eventsSubscribed || VivoxService.Instance == null)
                return;

            VivoxService.Instance.ChannelMessageReceived += OnVivoxChannelMessageReceived;
            _eventsSubscribed = true;
        }

        private static string ResolveLocalDisplayName(string fallbackId)
        {
#if UNITY_SERVICES_AUTHENTICATION
            try
            {
                if (Unity.Services.Authentication.AuthenticationService.Instance != null &&
                    !string.IsNullOrWhiteSpace(Unity.Services.Authentication.AuthenticationService.Instance.PlayerName))
                {
                    return Unity.Services.Authentication.AuthenticationService.Instance.PlayerName;
                }
            }
            catch
            {
                // Ignore auth lookup failures; fall back to Vivox player ID.
            }
#endif
            return string.IsNullOrWhiteSpace(fallbackId) ? "LocalPlayer" : fallbackId;
        }

        private void UnsubscribeFromVivoxEvents()
        {
            if (!_eventsSubscribed || VivoxService.Instance == null)
                return;

            VivoxService.Instance.ChannelMessageReceived -= OnVivoxChannelMessageReceived;
            _eventsSubscribed = false;
        }

        private void OnVivoxChannelMessageReceived(VivoxMessage message)
        {
            try
            {
                if (message == null)
                    return;

                string channelName = message.ChannelName ?? string.Empty;
                if (!TryResolveChannel(channelName, out VivoxChatChannel channel))
                    return;

                string senderId = message.FromSelf ? (VivoxService.Instance?.SignedInPlayerId ?? string.Empty) : (message.SenderPlayerId ?? string.Empty);
                string senderName = message.FromSelf
                    ? ResolveLocalDisplayName(senderId)
                    : (message.SenderDisplayName ?? senderId);

                var chatMessage = new VivoxChatMessage(
                    message.MessageId ?? Guid.NewGuid().ToString("N"),
                    channel,
                    channelName,
                    senderId,
                    senderName,
                    message.MessageText ?? string.Empty,
                    message.ReceivedTime == default ? DateTime.UtcNow : message.ReceivedTime.ToUniversalTime(),
                    message.FromSelf);

                RecordMessage(chatMessage);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[VivoxTextChatService] Failed to process incoming Vivox message: {ex.Message}\n{ex}");
            }
        }

        private bool TryResolveChannel(string channelName, out VivoxChatChannel channel)
        {
            lock (_lock)
            {
                foreach (KeyValuePair<VivoxChatChannel, string> pair in _joinedChannelNames)
                {
                    if (string.Equals(pair.Value, channelName, StringComparison.Ordinal))
                    {
                        channel = pair.Key;
                        return true;
                    }
                }
            }

            channel = VivoxChatChannel.All;
            return false;
        }
#endif
    }
}
