using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI.UGS
{
    public enum ChatChannel
    {
        All,
        Team
    }

    [Serializable]
    public struct ChatEntry
    {
        public string sender;
        public string text;
        public ChatChannel channel;
        public float time;

        public ChatEntry(string sender, string text, ChatChannel channel)
        {
            this.sender = sender ?? string.Empty;
            this.text = text ?? string.Empty;
            this.channel = channel;
            this.time = Time.unscaledTime;
        }
    }

    /// <summary>
    /// Minimal uGUI chat panel controller for /team and /all messaging.
    /// Compile-safe and backend-agnostic: wire OnMessageSubmitted to your network/chat service.
    /// </summary>
    public class ChatPanelController : MonoBehaviour
    {
        private const int MaxMessages = 100;
        private const int MaxMessageLength = 320;
        private const float SendCooldownSeconds = 0.5f;

        [Header("Roots & Panels")]
        public GameObject panelRoot;
        public GameObject chatWindowRoot;

        [Header("Log Display")]
        public Text chatLogText;
        public ScrollRect scrollRect;

        [Header("Input")]
        public InputField chatInput;
        public Button sendButton;

        [Header("Channel UI")]
        public Button teamTabButton;
        public Button allTabButton;
        public Text channelIndicatorText;

        [Header("Optional")]
        public Text statusText;

        [Header("Behavior")]
        public bool openChatWindowOnSubmit = true;
        public bool closeChatWindowAfterSubmit = false;
        public int maxMessages = MaxMessages;

        private readonly List<ChatEntry> _messages = new List<ChatEntry>();
        private ChatChannel _currentChannel = ChatChannel.All;
        private float _nextSubmitTime;
        private bool _scrollPending;

        /// <summary>Raised when the local player submits a chat message (already parsed for channel/prefix).</summary>
        public event Action<string, ChatChannel> OnMessageSubmitted;

        public ChatChannel CurrentChannel => _currentChannel;
        public bool IsChatOpen => chatWindowRoot != null && chatWindowRoot.activeSelf;
        public bool IsPanelOpen => panelRoot != null && panelRoot.activeSelf;
        public IReadOnlyList<ChatEntry> Messages => _messages;

        private void Awake()
        {
            if (maxMessages < 1)
            {
                maxMessages = MaxMessages;
            }

            if (chatInput != null && chatInput.characterLimit == 0)
            {
                chatInput.characterLimit = MaxMessageLength;
            }
        }

        private void OnEnable()
        {
            if (sendButton != null)
            {
                sendButton.onClick.RemoveListener(Submit);
                sendButton.onClick.AddListener(Submit);
            }

            if (teamTabButton != null)
            {
                teamTabButton.onClick.RemoveListener(SetTeamChannel);
                teamTabButton.onClick.AddListener(SetTeamChannel);
            }

            if (allTabButton != null)
            {
                allTabButton.onClick.RemoveListener(SetAllChannel);
                allTabButton.onClick.AddListener(SetAllChannel);
            }

            if (chatInput != null)
            {
                chatInput.onEndEdit.RemoveListener(OnInputEndEdit);
                chatInput.onEndEdit.AddListener(OnInputEndEdit);
            }

            RefreshChannelUI();
            RefreshChatLog();
        }

        private void OnDisable()
        {
            if (sendButton != null)
            {
                sendButton.onClick.RemoveListener(Submit);
            }

            if (teamTabButton != null)
            {
                teamTabButton.onClick.RemoveListener(SetTeamChannel);
            }

            if (allTabButton != null)
            {
                allTabButton.onClick.RemoveListener(SetAllChannel);
            }

            if (chatInput != null)
            {
                chatInput.onEndEdit.RemoveListener(OnInputEndEdit);
            }
        }

        private void Update()
        {
            if (_scrollPending)
            {
                _scrollPending = false;
                ApplyScrollToBottom();
            }

            if (chatInput == null)
            {
                return;
            }

            if (!chatInput.isFocused)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                Submit();
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                CloseChatInput();
            }
        }

        private void OnInputEndEdit(string _)
        {
            // onEndEdit can fire on deselect; only submit when Enter was pressed is handled in Update.
            // This hook exists for compatibility if needed.
        }

        public void SetPanelVisible(bool visible)
        {
            if (panelRoot != null)
            {
                panelRoot.SetActive(visible);
            }
        }

        public void OpenChatWindow()
        {
            if (chatWindowRoot != null)
            {
                chatWindowRoot.SetActive(true);
            }
        }

        public void CloseChatWindow()
        {
            if (chatWindowRoot != null)
            {
                chatWindowRoot.SetActive(false);
            }
        }

        public void OpenChat(bool teamDefault = false)
        {
            SetPanelVisible(true);
            OpenChatWindow();

            if (teamDefault)
            {
                SetChannel(ChatChannel.Team);
            }
            else
            {
                RefreshChannelUI();
            }

            FocusInput();
        }

        public void CloseChat()
        {
            CloseChatInput();
            if (closeChatWindowAfterSubmit)
            {
                CloseChatWindow();
            }
        }

        public void SetChannel(ChatChannel channel)
        {
            _currentChannel = channel;
            RefreshChannelUI();
        }

        public void SetAllChannel()
        {
            SetChannel(ChatChannel.All);
        }

        public void SetTeamChannel()
        {
            SetChannel(ChatChannel.Team);
        }

        public void ToggleChannel()
        {
            SetChannel(_currentChannel == ChatChannel.All ? ChatChannel.Team : ChatChannel.All);
        }

        public void FocusInput()
        {
            if (chatInput == null)
            {
                return;
            }

            chatInput.ActivateInputField();
            chatInput.Select();
        }

        public void CloseChatInput()
        {
            if (chatInput != null && chatInput.isFocused)
            {
                chatInput.DeactivateInputField();
            }
        }

        public void ClearInput()
        {
            if (chatInput != null)
            {
                chatInput.text = string.Empty;
            }
        }

        public void Submit()
        {
            if (chatInput == null)
            {
                return;
            }

            string raw = chatInput.text;
            if (string.IsNullOrWhiteSpace(raw))
            {
                ClearInput();
                if (closeChatWindowAfterSubmit)
                {
                    CloseChatWindow();
                }
                return;
            }

            ChatChannel targetChannel = _currentChannel;
            string message = raw.Trim();

            if (message.StartsWith("/all ", StringComparison.OrdinalIgnoreCase))
            {
                targetChannel = ChatChannel.All;
                message = message.Substring(5).TrimStart();
            }
            else if (message.Equals("/all", StringComparison.OrdinalIgnoreCase))
            {
                targetChannel = ChatChannel.All;
                message = string.Empty;
            }
            else if (message.StartsWith("/team ", StringComparison.OrdinalIgnoreCase))
            {
                targetChannel = ChatChannel.Team;
                message = message.Substring(6).TrimStart();
            }
            else if (message.Equals("/team", StringComparison.OrdinalIgnoreCase))
            {
                targetChannel = ChatChannel.Team;
                message = string.Empty;
            }

            if (string.IsNullOrWhiteSpace(message))
            {
                SetChannel(targetChannel);
                ClearInput();
                SetStatus(targetChannel == ChatChannel.Team ? "Team chat selected. Type your message." : "All chat selected. Type your message.");
                return;
            }

            if (Time.unscaledTime < _nextSubmitTime)
            {
                SetStatus("Please wait before sending another message.");
                return;
            }

            if (message.Length > MaxMessageLength)
            {
                message = message.Substring(0, MaxMessageLength);
            }

            _nextSubmitTime = Time.unscaledTime + SendCooldownSeconds;

            // Update current channel to reflect command if used
            _currentChannel = targetChannel;
            RefreshChannelUI();

            OnMessageSubmitted?.Invoke(message, targetChannel);

            ClearInput();

            if (closeChatWindowAfterSubmit)
            {
                CloseChatWindow();
            }
            else if (openChatWindowOnSubmit && chatWindowRoot != null && !chatWindowRoot.activeSelf)
            {
                OpenChatWindow();
            }
        }

        public void AddMessage(string sender, string message, ChatChannel channel)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            if (message.Length > MaxMessageLength)
            {
                message = message.Substring(0, MaxMessageLength);
            }

            var entry = new ChatEntry(sender ?? "Player", message, channel);
            _messages.Add(entry);

            int overflow = _messages.Count - Mathf.Max(1, maxMessages);
            if (overflow > 0)
            {
                _messages.RemoveRange(0, overflow);
            }

            RefreshChatLog();
            ScrollToBottom();
        }

        public void AddLocalMessage(string message, ChatChannel channel, string senderName = "You")
        {
            AddMessage(senderName, message, channel);
        }

        public void AddSystemMessage(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            if (message.Length > MaxMessageLength)
            {
                message = message.Substring(0, MaxMessageLength);
            }

            _messages.Add(new ChatEntry("SYSTEM", message, ChatChannel.All));

            int overflow = _messages.Count - Mathf.Max(1, maxMessages);
            if (overflow > 0)
            {
                _messages.RemoveRange(0, overflow);
            }

            RefreshChatLog();
            ScrollToBottom();
        }

        public void ClearMessages()
        {
            _messages.Clear();
            RefreshChatLog();
        }

        private void RefreshChatLog()
        {
            if (chatLogText == null)
            {
                return;
            }

            var sb = new StringBuilder(_messages.Count * 48);
            for (int i = 0; i < _messages.Count; i++)
            {
                ChatEntry e = _messages[i];
                string prefix = e.channel == ChatChannel.Team ? "[TEAM]" : "[ALL]";
                string sender = string.IsNullOrEmpty(e.sender) ? "Player" : e.sender;
                sb.Append(prefix);
                sb.Append(' ');
                sb.Append(SanitizeForLog(sender));
                sb.Append(": ");
                sb.AppendLine(SanitizeForLog(e.text));
            }

            chatLogText.text = sb.ToString();
        }

        private static string SanitizeForLog(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            // Prevent rich-text injection and forged log lines from remote sender/text.
            var sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '<' || c == '>')
                {
                    continue;
                }

                if (c == '\r' || c == '\n')
                {
                    sb.Append(' ');
                    continue;
                }

                if (!char.IsControl(c))
                {
                    sb.Append(c);
                }
            }

            return sb.ToString();
        }

        private void ScrollToBottom()
        {
            if (scrollRect == null)
            {
                return;
            }

            // Coalesce bursts: at most one forced canvas update per frame (see Update).
            _scrollPending = true;
        }

        private void ApplyScrollToBottom()
        {
            if (scrollRect == null)
            {
                return;
            }

            Canvas.ForceUpdateCanvases();
            scrollRect.verticalNormalizedPosition = 0f;
        }

        private void RefreshChannelUI()
        {
            if (channelIndicatorText != null)
            {
                channelIndicatorText.text = _currentChannel == ChatChannel.Team ? "Channel: TEAM (/team)" : "Channel: ALL (/all)";
            }

            if (teamTabButton != null)
            {
                var img = teamTabButton.GetComponent<Image>();
                if (img != null)
                {
                    img.color = _currentChannel == ChatChannel.Team
                        ? new Color(0.90f, 0.58f, 0.12f, 1f)
                        : new Color(0.18f, 0.22f, 0.28f, 1f);
                }
            }

            if (allTabButton != null)
            {
                var img = allTabButton.GetComponent<Image>();
                if (img != null)
                {
                    img.color = _currentChannel == ChatChannel.All
                        ? new Color(0.90f, 0.58f, 0.12f, 1f)
                        : new Color(0.18f, 0.22f, 0.28f, 1f);
                }
            }
        }

        private void SetStatus(string msg)
        {
            if (statusText != null)
            {
                statusText.text = msg ?? string.Empty;
            }
        }
    }
}