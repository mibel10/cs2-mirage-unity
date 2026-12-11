using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

#if VIVOX && UNITY_SERVICES_VIVOX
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

        private const int MaxMessageLength = 320;

        private readonly object _lock = new object();
        private readonly Dictionary<VivoxChatChannel, string> _joinedChannelNames = new Dictionary<VivoxChatChannel, string>();
        // Optimistic local echoes awaiting the SDK's FromSelf copy, keyed by channelName + text.
        // The SDK assigns its own MessageId, so dedup by our optimistic id cannot match the echo.
        private readonly Dictionary<string, int> _pendingLocalEchoes = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly VivoxChatHistoryBuffer _history;

#if VIVOX && UNITY_SERVICES_VIVOX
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
#if VIVOX && UNITY_SERVICES_VIVOX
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
            return JoinAllChannelAsync(roomId, false);
        }

        public Task<bool> JoinAllChannelAsync(string roomId, bool protectedMode)
        {
            string channelName = BuildRoomChannelName(roomId, "all", protectedMode);
            if (string.IsNullOrEmpty(channelName))
            {
                const string message = "Room ID is required to join /all chat.";
                Debug.LogWarning($"[VivoxTextChatService] {message}");
                Error?.Invoke(message);
                return Task.FromResult(false);
            }

            return JoinChannelAsync(VivoxChatChannel.All, channelName);
        }

        public Task<bool> JoinTeamChannelAsync(string roomId, string teamId)
        {
            return JoinTeamChannelAsync(roomId, teamId, false);
        }

        public Task<bool> JoinTeamChannelAsync(string roomId, string teamId, bool protectedMode)
        {
            string suffix = NormalizeTeamSuffix(teamId);
            if (string.IsNullOrEmpty(suffix))
            {
                const string message = "Team ID must be T or CT to join /team chat.";
                Debug.LogWarning($"[VivoxTextChatService] {message}");
                Error?.Invoke(message);
                return Task.FromResult(false);
            }

            string channelName = BuildRoomChannelName(roomId, suffix, protectedMode);
            if (string.IsNullOrEmpty(channelName))
            {
                const string message = "Room ID is required to join /team chat.";
                Debug.LogWarning($"[VivoxTextChatService] {message}");
                Error?.Invoke(message);
                return Task.FromResult(false);
            }

            return JoinChannelAsync(VivoxChatChannel.Team, channelName);
        }

        /// <summary>
        /// Builds the room-scoped channel name shared with the voice service:
        /// <c>mirage_(eac|open)_&lt;hash24&gt;_(t|ct|all)</c> from the same SHA-256 room hash
        /// the Coordinator uses for the voice channel, so /team text and team voice land in
        /// the same Vivox channel. Returns empty for a blank room or invalid team suffix.
        /// </summary>
        public static string BuildRoomChannelName(string roomId, string suffix, bool protectedMode)
        {
            if (string.IsNullOrWhiteSpace(roomId) || string.IsNullOrWhiteSpace(suffix))
                return string.Empty;

            string normalizedSuffix = suffix.Trim().ToLowerInvariant();
            if (normalizedSuffix != "t" && normalizedSuffix != "ct" && normalizedSuffix != "all")
                return string.Empty;

            using var sha = SHA256.Create();
            string hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(roomId.Trim().ToUpperInvariant()))).Replace("-", "");
            return $"mirage_{(protectedMode ? "eac" : "open")}_{hash.Substring(0, 24)}_{normalizedSuffix}";
        }

        private static string NormalizeTeamSuffix(string teamId)
        {
            if (string.IsNullOrWhiteSpace(teamId))
                return string.Empty;

            string team = teamId.Trim().ToUpperInvariant();
            if (team == "T") return "t";
            if (team == "CT") return "ct";
            return string.Empty;
        }

        /// <summary>
        /// Tracks a channel the SDK has already joined (e.g. the team voice channel joined
        /// with TextAndAudio) without re-joining it in the SDK, which could downgrade its
        /// capability or fail as a duplicate join. Falls back to a normal join when the SDK
        /// is not in the channel. In stub mode this only tracks locally.
        /// </summary>
        public async Task<bool> TrackExistingChannelAsync(VivoxChatChannel channel, string channelName)
        {
            string normalizedName = SanitizeChannelName(channelName);
            if (string.IsNullOrEmpty(normalizedName))
            {
                const string message = "Channel name is required.";
                Debug.LogWarning($"[VivoxTextChatService] {message}");
                Error?.Invoke(message);
                return false;
            }

            if (IsChannelJoined(channel) &&
                string.Equals(GetJoinedChannelName(channel), normalizedName, StringComparison.Ordinal))
                return true;

#if VIVOX && UNITY_SERVICES_VIVOX
            try
            {
                if (VivoxService.Instance != null &&
                    VivoxService.Instance.ActiveChannels.TryGetValue(normalizedName, out _))
                {
                    SubscribeToVivoxEvents();
                    lock (_lock)
                    {
                        _joinedChannelNames[channel] = normalizedName;
                    }

                    Debug.Log($"[VivoxTextChatService] Tracking already-joined {channel} channel '{normalizedName}'.");
                    ChannelJoined?.Invoke(channel, normalizedName);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[VivoxTextChatService] Failed to check active channels for '{normalizedName}': {ex.Message}");
            }
#endif
            return await JoinChannelAsync(channel, normalizedName);
        }

        /// <summary>
        /// Stops tracking a logical channel locally without leaving it in the SDK.
        /// Used for the team channel owned by the voice service: when voice leaves,
        /// the SDK channel is already gone, so only the local tracking is dropped.
        /// </summary>
        public void UntrackChannel(VivoxChatChannel channel)
        {
            string channelName;
            lock (_lock)
            {
                if (!_joinedChannelNames.TryGetValue(channel, out channelName))
                    return;

                _joinedChannelNames.Remove(channel);
            }

            ChannelLeft?.Invoke(channel, channelName);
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

#if VIVOX && UNITY_SERVICES_VIVOX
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

                    bool leftPrevious = await LeaveChannelAsync(channel);
                    if (!leftPrevious)
                    {
                        // Still tracked in (and member of) the previous channel in the SDK:
                        // abort instead of leaking it while overwriting the tracking entry.
                        string message = $"Cannot join {channel} channel '{normalizedName}': leaving '{GetJoinedChannelName(channel)}' failed.";
                        Debug.LogError($"[VivoxTextChatService] {message}");
                        Error?.Invoke(message);
                        return false;
                    }
                }

                await VivoxService.Instance.JoinGroupChannelAsync(normalizedName, ChatCapability.TextOnly);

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
            await Task.CompletedTask;
            lock (_lock)
            {
                _joinedChannelNames[channel] = normalizedName;
            }

            Debug.LogWarning($"[VivoxTextChatService] Vivox defines not set. Tracking {channel} channel '{normalizedName}' locally only.");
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

#if VIVOX && UNITY_SERVICES_VIVOX
            try
            {
                if (VivoxService.Instance != null)
                {
                    await VivoxService.Instance.LeaveChannelAsync(channelName);
                }
            }
            catch (Exception ex)
            {
                string message = $"Failed to leave {channel} channel '{channelName}': {ex.Message}";
                Debug.LogError($"[VivoxTextChatService] {message}\n{ex}");
                Error?.Invoke(message);
                // Keep the tracked entry: the SDK membership may still exist, so a
                // later retry can leave for real instead of becoming untracked here.
                return false;
            }
#else
            await Task.CompletedTask;
#endif

            lock (_lock)
            {
                // Only drop the entry if it still names the channel we just left;
                // a concurrent re-join of the same logical channel must survive.
                if (_joinedChannelNames.TryGetValue(channel, out string current) &&
                    string.Equals(current, channelName, StringComparison.Ordinal))
                {
                    _joinedChannelNames.Remove(channel);
                }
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

            if (!string.IsNullOrEmpty(text) && text.Trim().Length > MaxMessageLength)
                Debug.LogWarning($"[VivoxTextChatService] {channel} message truncated to {MaxMessageLength} characters.");

            string channelName = GetJoinedChannelName(channel);
            if (string.IsNullOrEmpty(channelName))
            {
                string message = $"Cannot send {channel} message: channel is not joined.";
                Debug.LogWarning($"[VivoxTextChatService] {message}");
                Error?.Invoke(message);
                return false;
            }

#if VIVOX && UNITY_SERVICES_VIVOX
            string echoKey = channelName + "\n" + normalizedText;
            lock (_lock)
            {
                _pendingLocalEchoes[echoKey] = _pendingLocalEchoes.TryGetValue(echoKey, out int pending) ? pending + 1 : 1;
            }

            try
            {
                if (VivoxService.Instance == null)
                {
                    const string unavailable = "VivoxService.Instance is null. Cannot send text message.";
                    Debug.LogError($"[VivoxTextChatService] {unavailable}");
                    Error?.Invoke(unavailable);
                    CancelPendingEcho(echoKey);
                    return false;
                }

                await VivoxService.Instance.SendChannelTextMessageAsync(channelName, normalizedText);
                // Optimistic local echo, as in stub mode: the SDK's FromSelf copy is
                // suppressed by OnVivoxChannelMessageReceived via the pending-echo count
                // registered above, so the message appears exactly once either way.
                RecordMessage(CreateLocalMessage(channel, channelName, normalizedText));
                return true;
            }
            catch (Exception ex)
            {
                string message = $"Failed to send {channel} message: {ex.Message}";
                Debug.LogError($"[VivoxTextChatService] {message}\n{ex}");
                Error?.Invoke(message);
                CancelPendingEcho(echoKey);
                return false;
            }
#else
            await Task.CompletedTask;
            VivoxChatMessage localMessage = CreateLocalMessage(channel, channelName, normalizedText);
            RecordMessage(localMessage);
            return true;
#endif
        }

        private void CancelPendingEcho(string echoKey)
        {
            lock (_lock)
            {
                if (_pendingLocalEchoes.TryGetValue(echoKey, out int pending))
                {
                    if (pending <= 1) _pendingLocalEchoes.Remove(echoKey);
                    else _pendingLocalEchoes[echoKey] = pending - 1;
                }
            }
        }

        private bool TryConsumePendingEcho(string echoKey)
        {
            lock (_lock)
            {
                if (!_pendingLocalEchoes.TryGetValue(echoKey, out int pending) || pending <= 0)
                    return false;

                if (pending == 1) _pendingLocalEchoes.Remove(echoKey);
                else _pendingLocalEchoes[echoKey] = pending - 1;
                return true;
            }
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
                await LeaveChannelAsync(channels[i]);
            }
        }

        public void Dispose()
        {
#if VIVOX && UNITY_SERVICES_VIVOX
            UnsubscribeFromVivoxEvents();
#endif
            // Best-effort SDK leave per tracked channel instead of dropping the
            // tracking silently while still a member in the SDK. Entries are
            // removed by LeaveChannelAsync as each leave completes.
            _ = LeaveAllJoinedChannelsAsync();
        }

        private void RecordMessage(VivoxChatMessage message)
        {
            if (message == null)
                return;

            _history.Add(message);
            MessageReceived?.Invoke(message);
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

        private static string NormalizeMessageText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            return TruncateAtBoundary(text.Trim(), MaxMessageLength);
        }

        // Truncates without splitting a surrogate pair at the boundary.
        private static string TruncateAtBoundary(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxLength)
                return text ?? string.Empty;

            int length = maxLength;
            if (char.IsHighSurrogate(text[length - 1]))
                length--;
            return text.Substring(0, length);
        }

        private VivoxChatMessage CreateLocalMessage(VivoxChatChannel channel, string channelName, string text)
        {
            string senderId = "local";
            string senderName = "LocalPlayer";

#if VIVOX && UNITY_SERVICES_VIVOX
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

#if VIVOX && UNITY_SERVICES_VIVOX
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
            if (!_eventsSubscribed)
                return;

            try
            {
                if (VivoxService.Instance != null)
                    VivoxService.Instance.ChannelMessageReceived -= OnVivoxChannelMessageReceived;
            }
            finally
            {
                // Always clear the flag, even if the instance is gone, so a
                // recreated VivoxService.Instance can be subscribed again.
                _eventsSubscribed = false;
            }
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

                string incomingText = TruncateAtBoundary(message.MessageText ?? string.Empty, MaxMessageLength);
                if (message.FromSelf && TryConsumePendingEcho(channelName + "\n" + incomingText))
                    return; // Already shown via the optimistic local echo in SendMessageAsync.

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
                    incomingText,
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
