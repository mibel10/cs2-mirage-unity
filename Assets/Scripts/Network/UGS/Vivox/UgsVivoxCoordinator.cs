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
        private readonly VivoxParticipantService _participants = new VivoxParticipantService();

        private bool _loginAttempted;
        private Task<bool> _loginWork;
        private readonly VivoxInputDeviceService _input = new VivoxInputDeviceService();
        private Task _channelWork;
        private Task<bool> _transmissionWork;
        // Bumped at the start of every channel switch. A leave deferred from
        // OnDisable only runs if the generation it captured is still current,
        // so it can never tear down a channel joined by a later re-enable.
        private int _channelGeneration;
        private bool _rosterOpen, _transmitting;
        private float _nextChannelAttempt;
        private float _nextLateJoinerMuteSync;
        private Vector2 _rosterScroll;
        private readonly HashSet<string> _localMutedPlayers = new HashSet<string>(StringComparer.Ordinal);
        private CursorLockMode _oldCursorLock;
        private bool _oldCursorVisible;
        private string _activeTeamChannel = string.Empty;
        private string _activeAllChannel = string.Empty;

        public VivoxVoiceService VoiceService => _voiceService;
        public VivoxTextChatService TextChatService => _textChatService;
        public VivoxSpeechToTextService SpeechToTextService => _sttService;
        public VivoxParticipantService ParticipantService => _participants;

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
            // Capture generation + channel names now: the deferred leave must only
            // ever leave the channel that was active at disable time, and only if
            // no newer switch has superseded it in the meantime (re-enable/rejoin).
            int generation = _channelGeneration;
            string capturedTeamChannel = _activeTeamChannel;
            string capturedAllChannel = _activeAllChannel;
            _ = LeaveAfterWorkAsync(generation, capturedTeamChannel, capturedAllChannel);
        }

        private void OnDestroy()
        {
            _channelGeneration++;
            UnsubscribeEvents();
            _input.Shutdown();
            _textChatService.Dispose();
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
            string desiredAll = string.IsNullOrEmpty(room) || string.IsNullOrEmpty(desired)
                ? string.Empty
                : BuildAllChannel(room, protectedMode);
            if (desired != _activeTeamChannel || desiredAll != _activeAllChannel)
            {
                Silence();
                if ((_channelWork == null || _channelWork.IsCompleted) && Time.unscaledTime >= _nextChannelAttempt)
                {
                    _nextChannelAttempt = Time.unscaledTime + 8f;
                    _channelWork = SwitchTeamChannelAsync(desired, desiredAll);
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
                if (!string.IsNullOrEmpty(_activeTeamChannel) && Time.unscaledTime >= _nextLateJoinerMuteSync)
                {
                    _nextLateJoinerMuteSync = Time.unscaledTime + 1f;
                    SyncLateJoinerMutes();
                }
            }
#endif
            // Keep the STT flag in sync with the settings toggle so toggling it
            // applies without a relogin (the bridge is unavailable today, so
            // this stays false until a real bridge is wired).
            bool wantStt = voiceSettingsController != null && voiceSettingsController.IsSttEnabled && _sttService.IsAvailable;
            if (_sttService.IsEnabled != wantStt) _sttService.IsEnabled = wantStt;
            if (chatPanelController == null) return;
            if (Input.GetKeyDown(allChatKey)) chatPanelController.OpenChat(teamDefault: false);
            else if (Input.GetKeyDown(teamChatKey)) chatPanelController.OpenChat(teamDefault: true);
        }

        // Pure name builders (no SDK types), shared by the real flow and the stub flow
        // (JoinMatchChannelsAsync). Team text chat reuses the voice team channel name;
        // /all derives from the same room hash with an "_all" suffix.
        private static string BuildTeamChannel(string room, string team, bool protectedMode)
        {
            string suffix = NormalizeTeamSuffix(team);
            return string.IsNullOrEmpty(suffix)
                ? string.Empty
                : BuildRoomChannel(room, protectedMode, suffix);
        }

        private static string BuildAllChannel(string room, bool protectedMode)
        {
            return BuildRoomChannel(room, protectedMode, "all");
        }

        private static string NormalizeTeamSuffix(string team)
        {
            if (string.IsNullOrWhiteSpace(team))
                return string.Empty;

            string normalized = team.Trim().ToUpperInvariant();
            if (normalized == "T") return "t";
            if (normalized == "CT") return "ct";
            // Fail closed: anything else (e.g. "SERVER", typos) gets no channel
            // instead of silently landing in the CT channel.
            return string.Empty;
        }

        private static string BuildRoomChannel(string room, bool protectedMode, string suffix)
        {
            if (string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(suffix))
                return string.Empty;

            using var sha = SHA256.Create();
            string hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(room.Trim().ToUpperInvariant()))).Replace("-", "");
            return $"mirage_{(protectedMode ? "eac" : "open")}_{hash.Substring(0, 24)}_{suffix}";
        }

#if VIVOX && UNITY_SERVICES_VIVOX

        private async Task SwitchTeamChannelAsync(string desiredTeam, string desiredAll)
        {
            int generation = ++_channelGeneration;
            await LeaveTextChannelsAsync();
            await _voiceService.LeaveChannelAsync();
            _activeTeamChannel = string.Empty;
            _activeAllChannel = string.Empty;
            voiceHudController?.ClearAllSpeakers();
            _participants.Clear();
            if (string.IsNullOrEmpty(desiredTeam)) return;
            if (!UgsBootstrap.IsInitialized) await UgsBootstrap.InitializeAsync();
            if (!_authService.IsSignedIn) await _authService.SignInAnonymouslyAsync();
            if (!this || !isActiveAndEnabled || !await TryAutoLoginAsync()) return;
            // The input stays muted until an explicit open-mic or PTT request.
            Silence();
            bool joined = await _voiceService.JoinChannelAsync(desiredTeam);
            if (!this || !isActiveAndEnabled)
            {
                if (joined) await _voiceService.LeaveChannelAsync(desiredTeam);
                return;
            }
            if (!joined) return;

            // Join succeeded: only now drop the previous channel's local mutes, so a
            // failed join/retry for the same channel keeps them.
            _localMutedPlayers.Clear();
            _activeTeamChannel = desiredTeam;
            // Replay scoreboard mutes set before the channel was active: the
            // original events were mirrored locally but never reached the SDK.
            scoreboardVoiceController?.ReplayAllPlayerVoiceStates();

            // Text chat shares the voice team channel (tracked, not re-joined in the
            // SDK) and gets its own /all channel from the same room hash.
            await _textChatService.TrackExistingChannelAsync(VivoxChatChannel.Team, desiredTeam);
            bool joinedAll = !string.IsNullOrEmpty(desiredAll) &&
                await _textChatService.JoinChannelAsync(VivoxChatChannel.All, desiredAll);
            if (generation == _channelGeneration)
                _activeAllChannel = joinedAll ? desiredAll : string.Empty;
        }

        private async Task LeaveTextChannelsAsync()
        {
            try
            {
                await _textChatService.LeaveAllChannelAsync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsVivoxCoordinator] Leaving /all text channel failed: {ex.Message}");
            }

            // The team text channel is the voice channel itself: the voice leave
            // below removes the SDK membership, so only drop local tracking here.
            _textChatService.UntrackChannel(VivoxChatChannel.Team);
        }

        private async Task<bool> EnableMicrophoneAsync(string channel)
        {
            // Recheck BEFORE arming the SDK transmission: arming first and then
            // bailing out would leave Vivox armed in Single while we report muted.
            if (!CanTransmit(channel)) return false;
            if (!await _input.SetInputModeAsync(VivoxInputMode.OpenMic, channel))
            {
                await DisarmTransmissionAsync(channel);
                return false;
            }

            // Focus/key state may have changed during the await: recheck before
            // unmuting, and disarm the transmission if we no longer may transmit.
            if (!CanTransmit(channel))
            {
                await DisarmTransmissionAsync(channel);
                return false;
            }

            _input.UnmuteSelf();
            _transmitting = true;
            voiceHudController?.SetLocalMuted(false);
            voiceHudController?.SetLocalSpeaking(true);
            return true;
        }

        private bool CanTransmit(string channel)
        {
            return this && isActiveAndEnabled && _voiceService.IsLoggedIn && _activeTeamChannel == channel &&
                Application.isFocused && !_rosterOpen && VoiceEnabled &&
                (!RequiresPushToTalk || Input.GetKey(pushToTalkKey)) &&
                !(chatPanelController?.IsChatOpen ?? false);
        }

        private async Task DisarmTransmissionAsync(string channel)
        {
            // PushToTalk mode maps to TransmissionMode.None in the input service.
            try
            {
                await _input.SetInputModeAsync(VivoxInputMode.PushToTalk, channel);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsVivoxCoordinator] Disarming transmission failed: {ex.Message}");
            }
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
            // Keep the participant service wired to the real roster: add newcomers,
            // drop departures. Existing entries keep their speaking state (a plain
            // Upsert every OnGUI would reset it), so only mute-for-me is re-synced.
            var seenParticipantIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in members)
            {
                string seenId = member.PlayerId;
                if (string.IsNullOrEmpty(seenId) || seenId == _authService.PlayerId) continue;
                seenParticipantIds.Add(seenId);
                if (!_participants.HasParticipant(seenId))
                    _participants.UpsertParticipant(seenId, member.DisplayName, isSpeaking: false,
                        isMutedForMe: IsEffectivelyMuted(seenId));
                else
                    _participants.SetMutedForMe(seenId, IsEffectivelyMuted(seenId));
            }
            foreach (var tracked in _participants.GetParticipants())
            {
                if (!seenParticipantIds.Contains(tracked.PlayerId))
                    _participants.RemoveParticipant(tracked.PlayerId);
            }
            _rosterScroll = GUILayout.BeginScrollView(_rosterScroll);
            foreach (var member in members)
            {
                if (member.PlayerId == _authService.PlayerId) continue;
                string playerId = member.PlayerId;
                bool muted = IsEffectivelyMuted(playerId);
                GUILayout.BeginHorizontal();
                GUILayout.Label(string.IsNullOrEmpty(member.DisplayName) ? "Jogador" : member.DisplayName);
                if (GUILayout.Button(muted ? "Reativar voz" : "Silenciar", GUILayout.Width(118)))
                {
                    bool newMuted = !muted;
                    if (scoreboardVoiceController != null) scoreboardVoiceController.SetPlayerMuted(playerId, newMuted);
                    else if (newMuted) member.MutePlayerLocally();
                    else member.UnmutePlayerLocally();

                    // Keep the mirror set + participant tracking in sync whichever
                    // path applied the change (the scoreboard event also syncs them).
                    if (newMuted) _localMutedPlayers.Add(playerId);
                    else _localMutedPlayers.Remove(playerId);
                    _participants.SetMutedForMe(playerId, newMuted);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        // Single read path for roster mute state: the scoreboard is the source when
        // present, the local set is its mirror (synced in HandleParticipantMute and
        // on roster toggles) and the fallback when there is no scoreboard.
        private bool IsEffectivelyMuted(string playerId)
        {
            return scoreboardVoiceController != null
                ? scoreboardVoiceController.IsPlayerMuted(playerId)
                : _localMutedPlayers.Contains(playerId);
        }

        // Participants who join after a mute was set never re-raise
        // PlayerVoiceChanged, and the roster GUI only syncs while open.
        // Periodically re-apply scoreboard mutes directly to SDK members.
        // Mute-only: fresh members start unmuted, and unmuting stays event-driven.
        private void SyncLateJoinerMutes()
        {
            if (string.IsNullOrEmpty(_activeTeamChannel) || _voiceService == null || !_voiceService.IsLoggedIn ||
                VivoxService.Instance == null ||
                !VivoxService.Instance.ActiveChannels.TryGetValue(_activeTeamChannel, out var members)) return;
            foreach (var member in members)
            {
                string playerId = member.PlayerId;
                if (string.IsNullOrEmpty(playerId)) continue;
                if (_authService != null && playerId == _authService.PlayerId) continue;
                if (IsEffectivelyMuted(playerId)) member.MutePlayerLocally();
            }
        }

        private void HandleParticipantMute(ScoreboardVoiceController.PlayerVoiceChangedEventArgs change)
        {
            // Mirror into the local set + participant tracking first, so the roster
            // read path stays consistent even if the SDK lookup below misses.
            if (change.IsMuted) _localMutedPlayers.Add(change.PlayerId);
            else _localMutedPlayers.Remove(change.PlayerId);
            _participants.SetMutedForMe(change.PlayerId, change.IsMuted);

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
            if (voiceHudController != null && !voiceHudController.IsLocalMuted) voiceHudController.SetLocalMuted(true);
            voiceHudController?.SetLocalSpeaking(false);
        }

        private async Task LeaveAfterWorkAsync(int generation, string capturedTeamChannel, string capturedAllChannel)
        {
            try
            {
                if (_channelWork != null) await _channelWork;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsVivoxCoordinator] Pending channel work failed during leave: {ex.Message}");
            }

            // A newer switch (re-enable/rejoin) superseded this leave: never tear
            // down the channel it joined.
            if (generation != _channelGeneration) return;

            try
            {
                await _textChatService.LeaveAllChannelAsync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsVivoxCoordinator] Leaving /all text channel on disable failed: {ex.Message}");
            }

            // Team text shares the voice channel; the voice leave below ends the
            // SDK membership, so only the local text tracking is dropped here.
            _textChatService.UntrackChannel(VivoxChatChannel.Team);

            if (!string.IsNullOrEmpty(capturedTeamChannel))
                await _voiceService.LeaveChannelAsync(capturedTeamChannel);
            else
                await _voiceService.LeaveChannelAsync();
            // capturedAllChannel needs no SDK leave of its own: /all was left via
            // the text service's tracked entry above (its captured name at disable).

            if (generation != _channelGeneration) return;
            _activeTeamChannel = string.Empty;
            _activeAllChannel = string.Empty;
            _localMutedPlayers.Clear();
            voiceHudController?.ClearAllSpeakers();
            _participants.Clear();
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

        public Task<bool> TryAutoLoginAsync()
        {
            if (_loginAttempted && _voiceService.IsLoggedIn)
                return Task.FromResult(true);

            // Single-flight: concurrent callers share the one in-flight login
            // instead of racing duplicate Initialize/Login calls.
            if (_loginWork != null && !_loginWork.IsCompleted)
                return _loginWork;

            _loginWork = TryAutoLoginInternalAsync();
            return _loginWork;
        }

        private async Task<bool> TryAutoLoginInternalAsync()
        {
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
            if (loginOk)
            {
                // Wire input-device change events now that Vivox is logged in;
                // Shutdown() mirrors this in OnDestroy.
                _input.Initialize();

                // STT has no real bridge yet (IsAvailable is false): never enable
                // the setting-backed flag without one.
                _sttService.IsEnabled = voiceSettingsController != null &&
                    voiceSettingsController.IsSttEnabled && _sttService.IsAvailable;
                if (_sttService.IsEnabled)
                    await _sttService.InitializeAsync();
            }

            return loginOk;
        }

        public async Task JoinMatchChannelsAsync(string matchId, string team)
        {
            if (string.IsNullOrWhiteSpace(matchId))
                return;

            bool protectedMode = MirageMatchPoolSelection.Current == MirageMatchPool.Protected;
            string teamChannel = BuildTeamChannel(matchId, team, protectedMode);
            string allChannel = string.IsNullOrEmpty(teamChannel)
                ? string.Empty
                : BuildAllChannel(matchId, protectedMode);
            if (string.IsNullOrEmpty(teamChannel))
                return;

#if VIVOX && UNITY_SERVICES_VIVOX
            // Same serialized switch as the Update flow, with the same hashed
            // names, the same bootstrap/login, and active channels set only
            // after the joins succeed (inside SwitchTeamChannelAsync).
            if (_channelWork != null)
            {
                try
                {
                    await _channelWork;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[UgsVivoxCoordinator] Previous channel work failed: {ex.Message}");
                }
            }

            _channelWork = SwitchTeamChannelAsync(teamChannel, allChannel);
            try
            {
                await _channelWork;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsVivoxCoordinator] JoinMatchChannelsAsync switch failed: {ex.Message}");
            }
#else
            if (!_voiceService.IsLoggedIn)
                await TryAutoLoginAsync();

            bool joined = await _voiceService.JoinChannelAsync(teamChannel);
            if (joined)
            {
                _channelGeneration++;
                _activeTeamChannel = teamChannel;
                _activeAllChannel = allChannel;
            }
#endif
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
