using System;
using System.Threading.Tasks;
using UnityEngine;
using CS2Prototype.Network.UGS.Auth;
using CS2Prototype.Network.UGS.Core;
using CS2Prototype.UI.UGS;

namespace CS2Prototype.Network.UGS.Vivox
{
    /// <summary>
    /// Runtime coordinator that wires Vivox voice, text chat (/team and /all),
    /// participant speaking/mute state, and opt-in STT to the HUD and Settings UIs.
    /// </summary>
    [DisallowMultipleComponent]
    public class UgsVivoxCoordinator : MonoBehaviour
    {
        public static UgsVivoxCoordinator Instance { get; private set; }

        [Header("UI Controllers (Auto-discovered if null)")]
        [SerializeField] private VoiceHudController voiceHudController;
        [SerializeField] private ScoreboardVoiceController scoreboardVoiceController;
        [SerializeField] private ChatPanelController chatPanelController;
        [SerializeField] private MainMenuVoiceSettingsController voiceSettingsController;

        [Header("Shortcuts")]
        [SerializeField] private KeyCode allChatKey = KeyCode.T;
        [SerializeField] private KeyCode teamChatKey = KeyCode.Y;

        private readonly UgsAuthService _authService = new UgsAuthService();
        private readonly VivoxVoiceService _voiceService = new VivoxVoiceService();
        private readonly VivoxTextChatService _textChatService = new VivoxTextChatService();
        private readonly VivoxSpeechToTextService _sttService = new VivoxSpeechToTextService(enabled: false);

        private bool _loginAttempted;
        private string _activeTeamChannel = string.Empty;
        private string _activeAllChannel = string.Empty;

        public VivoxVoiceService VoiceService => _voiceService;
        public VivoxTextChatService TextChatService => _textChatService;
        public VivoxSpeechToTextService SpeechToTextService => _sttService;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            ResolveReferences();
        }

        private void OnEnable()
        {
            ResolveReferences();
            SubscribeEvents();
            UgsBootstrap.OnInitialized += HandleUgsInitialized;
            if (UgsBootstrap.IsInitialized)
                _ = TryAutoLoginAsync();
        }

        private void OnDisable()
        {
            UgsBootstrap.OnInitialized -= HandleUgsInitialized;
            UnsubscribeEvents();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            if (chatPanelController == null)
                return;

            if (Input.GetKeyDown(allChatKey))
            {
                chatPanelController.OpenChat(teamDefault: false);
            }
            else if (Input.GetKeyDown(teamChatKey))
            {
                chatPanelController.OpenChat(teamDefault: true);
            }
        }

        private void ResolveReferences()
        {
            if (voiceHudController == null)
                voiceHudController = FindFirstObjectByType<VoiceHudController>(FindObjectsInactive.Include);
            if (scoreboardVoiceController == null)
                scoreboardVoiceController = FindFirstObjectByType<ScoreboardVoiceController>(FindObjectsInactive.Include);
            if (chatPanelController == null)
                chatPanelController = FindFirstObjectByType<ChatPanelController>(FindObjectsInactive.Include);
            if (voiceSettingsController == null)
                voiceSettingsController = FindFirstObjectByType<MainMenuVoiceSettingsController>(FindObjectsInactive.Include);
        }

        private void SubscribeEvents()
        {
            if (chatPanelController != null)
            {
                chatPanelController.OnMessageSubmitted -= HandleChatSubmitted;
                chatPanelController.OnMessageSubmitted += HandleChatSubmitted;
            }

            _textChatService.MessageReceived -= HandleVivoxMessageReceived;
            _textChatService.MessageReceived += HandleVivoxMessageReceived;
        }

        private void UnsubscribeEvents()
        {
            if (chatPanelController != null)
                chatPanelController.OnMessageSubmitted -= HandleChatSubmitted;

            _textChatService.MessageReceived -= HandleVivoxMessageReceived;
        }

        private void HandleUgsInitialized()
        {
            _ = TryAutoLoginAsync();
        }

        public async Task<bool> TryAutoLoginAsync()
        {
            if (_loginAttempted && _voiceService.IsLoggedIn)
                return true;

            if (!_authService.IsSignedIn)
                return false;

            _loginAttempted = true;
            bool initOk = await _voiceService.InitializeAsync();
            if (!initOk)
                return false;

            string displayName = string.IsNullOrWhiteSpace(_authService.DisplayName)
                ? _authService.PlayerId
                : _authService.DisplayName;

            bool loginOk = await _voiceService.LoginAsync(displayName);
            if (loginOk && voiceSettingsController != null)
            {
                _sttService.IsEnabled = voiceSettingsController.IsSttEnabled;
                if (_sttService.IsEnabled)
                    await _sttService.InitializeAsync();
            }

            return loginOk;
        }

        public async Task JoinMatchChannelsAsync(string matchId, string team)
        {
            if (!_voiceService.IsLoggedIn)
                await TryAutoLoginAsync();

            string safeMatch = string.IsNullOrWhiteSpace(matchId) ? "default" : matchId.Trim();
            string safeTeam = string.IsNullOrWhiteSpace(team) ? "CT" : team.Trim();

            _activeAllChannel = $"match_{safeMatch}_all";
            _activeTeamChannel = $"match_{safeMatch}_{safeTeam}";

            await _voiceService.JoinChannelAsync(_activeTeamChannel);
        }

        private void HandleChatSubmitted(string text, ChatChannel channel)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;

            VivoxChatChannel vivoxChannel = channel == ChatChannel.Team ? VivoxChatChannel.Team : VivoxChatChannel.All;
            _ = _textChatService.SendMessageAsync(vivoxChannel, text);
        }

        private void HandleVivoxMessageReceived(VivoxChatMessage msg)
        {
            if (chatPanelController == null || msg == null)
                return;

            ChatChannel uiChannel = msg.Channel == VivoxChatChannel.Team ? ChatChannel.Team : ChatChannel.All;
            chatPanelController.AddMessage(msg.SenderDisplayName, msg.Text, uiChannel);
        }
    }
}
