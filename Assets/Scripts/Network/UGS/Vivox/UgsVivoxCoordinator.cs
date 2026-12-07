using System;
using System.Threading.Tasks;
using UnityEngine;
using CS2Prototype.Network.UGS.Auth;
using CS2Prototype.Network.UGS.Core;
using CS2Prototype.UI.UGS;
using CS2Prototype.Multiplayer;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Text;
#if VIVOX && UNITY_SERVICES_VIVOX
using Unity.Services.Vivox;
#endif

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
        [SerializeField] private KeyCode pushToTalkKey = KeyCode.V;
        [SerializeField] private KeyCode voiceRosterKey = KeyCode.F8;

        private readonly UgsAuthService _authService = new UgsAuthService();
        private readonly VivoxVoiceService _voiceService = new VivoxVoiceService();
        private readonly VivoxTextChatService _textChatService = new VivoxTextChatService();
        private readonly VivoxSpeechToTextService _sttService = new VivoxSpeechToTextService(enabled: false);

        private bool _loginAttempted;
        private readonly VivoxInputDeviceService _input = new VivoxInputDeviceService();
        private Task _channelWork;
        private Task<bool> _transmissionWork;
        private bool _rosterOpen, _transmitting;
        private float _nextChannelAttempt;
        private Vector2 _rosterScroll;
        private readonly HashSet<string> _localMutedPlayers = new HashSet<string>(StringComparer.Ordinal);
        private CursorLockMode _oldCursorLock;
        private bool _oldCursorVisible;
        private string _activeTeamChannel = string.Empty;
        private string _activeAllChannel = string.Empty;

        public VivoxVoiceService VoiceService => _voiceService;
        public VivoxTextChatService TextChatService => _textChatService;
        public VivoxSpeechToTextService SpeechToTextService => _sttService;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallIfMissing()
        {
#if VIVOX && UNITY_SERVICES_VIVOX
            if (FindFirstObjectByType<UgsVivoxCoordinator>(FindObjectsInactive.Include) != null) return;
            var host = new GameObject("Mirage Team Voice");
            DontDestroyOnLoad(host);
            host.AddComponent<UgsVivoxCoordinator>();
#endif
        }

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

        }

        private void OnDisable()
        {
            UnsubscribeEvents();
            Silence();
            SetRosterOpen(false);
            _ = LeaveAfterWorkAsync();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
#if VIVOX && UNITY_SERVICES_VIVOX
            var net = OnlineMultiplayerManager.Instance;
            bool protectedMode = MirageMatchPoolSelection.Current == MirageMatchPool.Protected;
            bool active = net != null && net.IsOnlineActive && (!protectedMode || net.IsJoined);
            bool voiceEnabled = VoiceEnabled;
            if (active && Input.GetKeyDown(voiceRosterKey)) SetRosterOpen(!_rosterOpen);
            if ((!active || Input.GetKeyDown(KeyCode.Escape)) && _rosterOpen) SetRosterOpen(false);
            string room = active && voiceEnabled ? (protectedMode ? net.RoomCode : net.InviteCode) : null;
            string desired = string.IsNullOrEmpty(room) ? string.Empty : BuildTeamChannel(room, net.LocalTeam, protectedMode);
            if (desired != _activeTeamChannel)
            {
                Silence();
                if ((_channelWork == null || _channelWork.IsCompleted) && Time.unscaledTime >= _nextChannelAttempt)
                {
                    _nextChannelAttempt = Time.unscaledTime + 8f;
                    _channelWork = SwitchTeamChannelAsync(desired);
                }
            }
            else if (!string.IsNullOrEmpty(desired))
            {
                bool requiresKey = RequiresPushToTalk;
                bool shouldTalk = Application.isFocused && !_rosterOpen && !(chatPanelController?.IsChatOpen ?? false) &&
                    (!requiresKey || Input.GetKey(pushToTalkKey));
                if (!shouldTalk) Silence();
                if (shouldTalk && !_transmitting && (_channelWork == null || _channelWork.IsCompleted) &&
                    (_transmissionWork == null || _transmissionWork.IsCompleted))
                    _transmissionWork = EnableMicrophoneAsync(desired);
            }
#endif
            if (chatPanelController == null) return;
            if (Input.GetKeyDown(allChatKey)) chatPanelController.OpenChat(teamDefault: false);
            else if (Input.GetKeyDown(teamChatKey)) chatPanelController.OpenChat(teamDefault: true);
        }

#if VIVOX && UNITY_SERVICES_VIVOX
        private static string BuildTeamChannel(string room, string team, bool protectedMode)
        {
            using var sha = SHA256.Create();
            string hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(room.Trim().ToUpperInvariant()))).Replace("-", "");
            return $"mirage_{(protectedMode ? "eac" : "open")}_{hash.Substring(0, 24)}_{(team == "T" ? "t" : "ct")}";
        }

        private async Task SwitchTeamChannelAsync(string desired)
        {
            await _voiceService.LeaveChannelAsync();
            _activeTeamChannel = string.Empty;
            _localMutedPlayers.Clear();
            voiceHudController?.ClearAllSpeakers();
            if (string.IsNullOrEmpty(desired)) return;
            if (!UgsBootstrap.IsInitialized) await UgsBootstrap.InitializeAsync();
            if (!_authService.IsSignedIn) await _authService.SignInAnonymouslyAsync();
            if (!this || !isActiveAndEnabled || !await TryAutoLoginAsync()) return;
            // The input stays muted until an explicit open-mic or PTT request.
            Silence();
            bool joined = await _voiceService.JoinChannelAsync(desired);
            if (!this || !isActiveAndEnabled)
            {
                if (joined) await _voiceService.LeaveChannelAsync(desired);
                return;
            }
            if (joined) _activeTeamChannel = desired;
        }

        private async Task<bool> EnableMicrophoneAsync(string channel)
        {
            if (!await _input.SetInputModeAsync(VivoxInputMode.OpenMic, channel)) return false;
            if (!this || !isActiveAndEnabled || !_voiceService.IsLoggedIn || _activeTeamChannel != channel ||
                !Application.isFocused || _rosterOpen || !VoiceEnabled ||
                (RequiresPushToTalk && !Input.GetKey(pushToTalkKey)) ||
                (chatPanelController?.IsChatOpen ?? false)) return false;
            _input.UnmuteSelf();
            _transmitting = true;
            voiceHudController?.SetLocalSpeaking(true);
            return true;
        }

        private bool VoiceEnabled => voiceSettingsController?.IsVoiceEnabled ?? MainMenuVoiceSettingsController.SavedVoiceEnabled;
        private bool RequiresPushToTalk => voiceSettingsController?.IsPushToTalkEnabled ?? MainMenuVoiceSettingsController.SavedPushToTalk;

        private void OnGUI()
        {
            if (!_rosterOpen) return;
            float width = Mathf.Max(1f, Mathf.Min(320f, Screen.width - 36f));
            GUILayout.BeginArea(new Rect(Screen.width - width - 18f, 42f, width, 232f), GUI.skin.box);
            GUILayout.Label("VOZ DA EQUIPE   •   F8 para fechar");
            if (GUILayout.Button(VoiceEnabled ? "Desativar voz" : "Ativar voz"))
            {
                if (voiceSettingsController != null) voiceSettingsController.SetTeamVoiceEnabled(!VoiceEnabled);
                else MainMenuVoiceSettingsController.StoreVoiceEnabled(!VoiceEnabled);
            }
            if (string.IsNullOrEmpty(_activeTeamChannel) || !_voiceService.IsLoggedIn ||
                !VivoxService.Instance.ActiveChannels.TryGetValue(_activeTeamChannel, out var members))
            {
                GUILayout.Label(VoiceEnabled ? "Canal indisponível ou conectando…" : "Ative para entrar no canal da equipe.");
                GUILayout.EndArea();
                return;
            }
            GUILayout.Label(RequiresPushToTalk ? "Segure V para falar" : "Microfone aberto");
            _rosterScroll = GUILayout.BeginScrollView(_rosterScroll);
            foreach (var member in members)
            {
                if (member.PlayerId == _authService.PlayerId) continue;
                string playerId = member.PlayerId;
                bool muted = scoreboardVoiceController?.IsPlayerMuted(playerId) ?? _localMutedPlayers.Contains(playerId);
                GUILayout.BeginHorizontal();
                GUILayout.Label(string.IsNullOrEmpty(member.DisplayName) ? "Jogador" : member.DisplayName);
                if (GUILayout.Button(muted ? "Reativar voz" : "Silenciar", GUILayout.Width(118)))
                {
                    if (scoreboardVoiceController != null) scoreboardVoiceController.SetPlayerMuted(playerId, !muted);
                    else if (muted)
                    {
                        member.UnmutePlayerLocally();
                        _localMutedPlayers.Remove(playerId);
                    }
                    else
                    {
                        member.MutePlayerLocally();
                        _localMutedPlayers.Add(playerId);
                    }
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void HandleParticipantMute(ScoreboardVoiceController.PlayerVoiceChangedEventArgs change)
        {
            if (string.IsNullOrEmpty(_activeTeamChannel) || !_voiceService.IsLoggedIn ||
                !VivoxService.Instance.ActiveChannels.TryGetValue(_activeTeamChannel, out var members)) return;
            foreach (var member in members)
            {
                if (member.PlayerId != change.PlayerId) continue;
                if (change.IsMuted) member.MutePlayerLocally();
                else member.UnmutePlayerLocally();
                return;
            }
        }
#endif

        private void SetRosterOpen(bool open)
        {
            if (_rosterOpen == open) return;
            _rosterOpen = open;
            if (open)
            {
                _oldCursorLock = Cursor.lockState;
                _oldCursorVisible = Cursor.visible;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                Cursor.lockState = _oldCursorLock;
                Cursor.visible = _oldCursorVisible;
            }
        }

        private void Silence()
        {
            if (_transmitting || _voiceService.IsLoggedIn && !_input.IsMuted) _input.MuteSelf();
            _transmitting = false;
            voiceHudController?.SetLocalSpeaking(false);
        }

        private async Task LeaveAfterWorkAsync()
        {
            if (_channelWork != null) await _channelWork;
            _activeTeamChannel = string.Empty;
            await _voiceService.LeaveChannelAsync();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) Silence();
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
#if VIVOX && UNITY_SERVICES_VIVOX
            if (scoreboardVoiceController != null)
            {
                scoreboardVoiceController.PlayerVoiceChanged -= HandleParticipantMute;
                scoreboardVoiceController.PlayerVoiceChanged += HandleParticipantMute;
            }
#endif
        }

        private void UnsubscribeEvents()
        {
            if (chatPanelController != null)
                chatPanelController.OnMessageSubmitted -= HandleChatSubmitted;

            _textChatService.MessageReceived -= HandleVivoxMessageReceived;
#if VIVOX && UNITY_SERVICES_VIVOX
            if (scoreboardVoiceController != null)
                scoreboardVoiceController.PlayerVoiceChanged -= HandleParticipantMute;
#endif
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
