using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using CS2Prototype.Multiplayer;
using CS2Prototype.Network.UGS.Sessions;

namespace CS2Prototype.UI.UGS
{
    /// <summary>
    /// Party pre-game lobby panel: member list, ready toggle, leader start, and invite code.
    /// Calls <see cref="UgsPartyService"/> for party operations.
    /// </summary>
    [DisallowMultipleComponent]
    public class PartyLobbyPanelController : MonoBehaviour
    {
        [Header("Service")]
        [SerializeField] private UgsPartyService partyService;
        [Tooltip("Optional component that provides a UgsPartyService via a GetPartyService() method or PartyService property.")]
        [SerializeField] private MonoBehaviour partyServiceProvider;

        [Header("Member List")]
        [SerializeField] private Text memberListText;
        [SerializeField] private Transform memberListContainer;
        [SerializeField] private Text memberEntryTemplate;

        [Header("Ready")]
        [SerializeField] private Button readyButton;
        [SerializeField] private Text readyButtonText;
        [SerializeField] private Text readyStatusText;

        [Header("Leader Start")]
        [SerializeField] private Button startButton;
        [SerializeField] private Text startButtonText;
        [SerializeField] private UnityEvent onLeaderStartRequested;

        [Header("Invite Code")]
        [SerializeField] private Text inviteCodeText;
        [SerializeField] private InputField inviteCodeInputField;
        [SerializeField] private Button copyInviteCodeButton;
        [SerializeField] private Button createPartyButton;
        [SerializeField] private Button joinByCodeButton;
        [SerializeField] private InputField joinCodeInputField;

        [Header("Status")]
        [SerializeField] private Text statusText;

        [Header("Party 2-5 (130)")]
        [SerializeField] private Button leavePartyButton;
        [SerializeField] private Button followCaptainButton;
        [SerializeField] private Text captainSelectionText;
        [Tooltip("Leader-only: map id applied on end-edit via UgsPartyService.TrySetCaptainSelection.")]
        [SerializeField] private InputField captainMapInputField;
        [Tooltip("Leader-only: Competitive/Wingman/Casual/Practice, applied on end-edit.")]
        [SerializeField] private InputField captainModeInputField;
        [Tooltip("When true, leader start creates the captain's custom room through OnlineMultiplayerManager instead of only firing LeaderStartRequested/onLeaderStartRequested. The shipped prefab has no persistent call and no C# subscriber, so this is the functional path; uncheck to restore event-only behavior.")]
        [SerializeField] private bool createPartyRoomOnLeaderStart = true;

        private readonly List<Text> _spawnedMemberEntries = new List<Text>();
        private bool _eventsSubscribed;
        private bool _isBusy;
        private bool _localReady;
        private OnlineMultiplayerManager _manager;

        /// <summary>Raised when the local leader requests match start.</summary>
        public event Action LeaderStartRequested;

        /// <summary>Current party service used by this panel.</summary>
        public UgsPartyService PartyService
        {
            get => partyService;
            set
            {
                if (ReferenceEquals(partyService, value))
                    return;

                UnsubscribeFromService();
                partyService = value;
                if (isActiveAndEnabled)
                {
                    SubscribeToService();
                }

                BindServiceToManager();

                RefreshAll();
            }
        }

        private void Awake()
        {
            if (memberEntryTemplate != null)
                memberEntryTemplate.gameObject.SetActive(false);

            if (joinCodeInputField != null && joinCodeInputField.characterLimit == 0)
                joinCodeInputField.characterLimit = 6;
        }

        private void OnEnable()
        {
            ResolveServiceIfNeeded();
            BindUi();
            SubscribeToService();
            BindServiceToManager();
            RefreshAll();
        }

        private OnlineMultiplayerManager ResolveManager()
        {
            if (_manager == null)
                _manager = FindFirstObjectByType<OnlineMultiplayerManager>();
            return _manager;
        }

        private void BindServiceToManager()
        {
            if (partyService == null)
                return;

            OnlineMultiplayerManager manager = ResolveManager();
            if (manager != null)
                manager.BindPartyService(partyService);
        }

        private void OnDisable()
        {
            UnbindUi();
            UnsubscribeFromService();
        }

        private void ResolveServiceIfNeeded()
        {
            if (partyService != null)
                return;

            if (partyServiceProvider != null)
            {
                partyService = ExtractServiceFromProvider(partyServiceProvider);
                if (partyService != null)
                    return;
            }

#if UNITY_2023_1_OR_NEWER
            MonoBehaviour[] behaviours = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#else
            MonoBehaviour[] behaviours = FindObjectsOfType<MonoBehaviour>(true);
#endif
            for (int i = 0; i < behaviours.Length; i++)
            {
                UgsPartyService service = ExtractServiceFromProvider(behaviours[i]);
                if (service != null)
                {
                    partyService = service;
                    return;
                }
            }
        }

        private static UgsPartyService ExtractServiceFromProvider(object provider)
        {
            if (provider == null)
                return null;

            if (provider is UgsPartyService direct)
                return direct;

            Type type = provider.GetType();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

            try
            {
                System.Reflection.PropertyInfo prop = type.GetProperty("PartyService", flags);
                if (prop != null && typeof(UgsPartyService).IsAssignableFrom(prop.PropertyType))
                {
                    if (prop.GetValue(provider) is UgsPartyService p) return p;
                }

                System.Reflection.FieldInfo field = type.GetField("partyService", flags) ?? type.GetField("PartyService", flags);
                if (field != null && typeof(UgsPartyService).IsAssignableFrom(field.FieldType))
                {
                    if (field.GetValue(provider) is UgsPartyService f) return f;
                }

                System.Reflection.MethodInfo method = type.GetMethod("GetPartyService", flags, null, Type.EmptyTypes, null);
                if (method != null && typeof(UgsPartyService).IsAssignableFrom(method.ReturnType))
                {
                    if (method.Invoke(provider, null) is UgsPartyService m) return m;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PartyLobbyPanelController] Failed to extract UgsPartyService from provider '{type.Name}': {ex.Message}");
            }

            return null;
        }

        private void BindUi()
        {
            if (readyButton != null)
            {
                readyButton.onClick.RemoveListener(OnReadyClicked);
                readyButton.onClick.AddListener(OnReadyClicked);
            }

            if (startButton != null)
            {
                startButton.onClick.RemoveListener(OnStartClicked);
                startButton.onClick.AddListener(OnStartClicked);
            }

            if (copyInviteCodeButton != null)
            {
                copyInviteCodeButton.onClick.RemoveListener(OnCopyInviteCodeClicked);
                copyInviteCodeButton.onClick.AddListener(OnCopyInviteCodeClicked);
            }

            if (createPartyButton != null)
            {
                createPartyButton.onClick.RemoveListener(OnCreatePartyClicked);
                createPartyButton.onClick.AddListener(OnCreatePartyClicked);
            }

            if (joinByCodeButton != null)
            {
                joinByCodeButton.onClick.RemoveListener(OnJoinByCodeClicked);
                joinByCodeButton.onClick.AddListener(OnJoinByCodeClicked);
            }

            if (leavePartyButton != null)
            {
                leavePartyButton.onClick.RemoveListener(OnLeavePartyClicked);
                leavePartyButton.onClick.AddListener(OnLeavePartyClicked);
            }

            if (followCaptainButton != null)
            {
                followCaptainButton.onClick.RemoveListener(OnFollowCaptainClicked);
                followCaptainButton.onClick.AddListener(OnFollowCaptainClicked);
            }

            if (captainMapInputField != null)
            {
                captainMapInputField.onEndEdit.RemoveListener(OnCaptainSelectionEdited);
                captainMapInputField.onEndEdit.AddListener(OnCaptainSelectionEdited);
            }

            if (captainModeInputField != null)
            {
                captainModeInputField.onEndEdit.RemoveListener(OnCaptainSelectionEdited);
                captainModeInputField.onEndEdit.AddListener(OnCaptainSelectionEdited);
            }
        }

        private void UnbindUi()
        {
            if (readyButton != null) readyButton.onClick.RemoveListener(OnReadyClicked);
            if (startButton != null) startButton.onClick.RemoveListener(OnStartClicked);
            if (copyInviteCodeButton != null) copyInviteCodeButton.onClick.RemoveListener(OnCopyInviteCodeClicked);
            if (createPartyButton != null) createPartyButton.onClick.RemoveListener(OnCreatePartyClicked);
            if (joinByCodeButton != null) joinByCodeButton.onClick.RemoveListener(OnJoinByCodeClicked);
            if (leavePartyButton != null) leavePartyButton.onClick.RemoveListener(OnLeavePartyClicked);
            if (followCaptainButton != null) followCaptainButton.onClick.RemoveListener(OnFollowCaptainClicked);
            if (captainMapInputField != null) captainMapInputField.onEndEdit.RemoveListener(OnCaptainSelectionEdited);
            if (captainModeInputField != null) captainModeInputField.onEndEdit.RemoveListener(OnCaptainSelectionEdited);
        }

        private void SubscribeToService()
        {
            if (_eventsSubscribed || partyService == null)
                return;

            partyService.PartyChanged += HandlePartyChanged;
            partyService.Error += HandlePartyError;
            partyService.ReadyStateChanged += HandleReadyStateChanged;
            partyService.LeaderChanged += HandleLeaderChanged;
            partyService.InviteUpdated += HandleInviteUpdated;
            partyService.CaptainSelectionChanged += HandlePartyChanged;
            partyService.FollowTargetChanged += HandlePartyChanged;
            _eventsSubscribed = true;
        }

        private void UnsubscribeFromService()
        {
            if (!_eventsSubscribed || partyService == null)
                return;

            partyService.PartyChanged -= HandlePartyChanged;
            partyService.Error -= HandlePartyError;
            partyService.ReadyStateChanged -= HandleReadyStateChanged;
            partyService.LeaderChanged -= HandleLeaderChanged;
            partyService.InviteUpdated -= HandleInviteUpdated;
            partyService.CaptainSelectionChanged -= HandlePartyChanged;
            partyService.FollowTargetChanged -= HandlePartyChanged;
            _eventsSubscribed = false;
        }

        private void HandlePartyChanged(UgsPartyState state)
        {
            SyncLocalReady(state);
            RefreshAll(state);
        }

        private void HandlePartyError(string message)
        {
            SetStatus(message, true);
            RefreshButtons();
        }

        private void HandleReadyStateChanged(UgsPartyMemberInfo member)
        {
            if (member != null && partyService != null && string.Equals(member.PlayerId, partyService.LocalPlayerId, StringComparison.Ordinal))
                _localReady = member.IsReady;

            RefreshAll();
        }

        private void HandleLeaderChanged(string _)
        {
            RefreshAll();
        }

        private void HandleInviteUpdated(UgsPartyInviteInfo _)
        {
            RefreshInviteCode();
        }

        public void RefreshAll()
        {
            UgsPartyState state = partyService != null ? partyService.GetPartyState() : null;
            SyncLocalReady(state);
            RefreshAll(state);
        }

        private void RefreshAll(UgsPartyState state)
        {
            RefreshMemberList(state);
            RefreshInviteCode(state);
            RefreshReadyStatus(state);
            RefreshCaptainSelection(state);
            RefreshButtons(state);
        }

        private void SyncLocalReady(UgsPartyState state)
        {
            if (partyService == null || state == null || state.Members == null)
                return;

            string localId = partyService.LocalPlayerId;
            if (string.IsNullOrEmpty(localId))
                return;

            for (int i = 0; i < state.Members.Count; i++)
            {
                UgsPartyMemberInfo member = state.Members[i];
                if (member != null && string.Equals(member.PlayerId, localId, StringComparison.Ordinal))
                {
                    _localReady = member.IsReady;
                    return;
                }
            }
        }

        private void RefreshMemberList(UgsPartyState state)
        {
            IReadOnlyList<UgsPartyMemberInfo> members = state != null ? state.Members : null;
            int count = members != null ? members.Count : 0;
            string localId = partyService != null ? partyService.LocalPlayerId : string.Empty;

            if (memberListText != null)
            {
                var sb = new StringBuilder(128);
                if (count == 0)
                {
                    sb.Append("No party members.");
                }
                else
                {
                    for (int i = 0; i < count; i++)
                    {
                        UgsPartyMemberInfo m = members[i];
                        if (m == null) continue;
                        if (sb.Length > 0) sb.AppendLine();
                        sb.Append(FormatMemberLine(m, localId));
                    }
                }

                memberListText.text = sb.ToString();
            }

            RefreshMemberEntries(members, localId);
        }

        private void RefreshMemberEntries(IReadOnlyList<UgsPartyMemberInfo> members, string localId)
        {
            if (memberListContainer == null || memberEntryTemplate == null)
                return;

            int count = members != null ? members.Count : 0;
            EnsureMemberEntryCount(count);

            for (int i = 0; i < _spawnedMemberEntries.Count; i++)
            {
                Text entry = _spawnedMemberEntries[i];
                if (entry == null) continue;

                bool active = i < count;
                entry.gameObject.SetActive(active);
                if (!active) continue;

                UgsPartyMemberInfo m = members[i];
                entry.text = m != null ? FormatMemberLine(m, localId) : string.Empty;
            }
        }

        private void EnsureMemberEntryCount(int count)
        {
            while (_spawnedMemberEntries.Count < count)
            {
                Text clone = Instantiate(memberEntryTemplate, memberListContainer);
                clone.gameObject.SetActive(true);
                _spawnedMemberEntries.Add(clone);
            }
        }

        private static string FormatMemberLine(UgsPartyMemberInfo member, string localId)
        {
            string name = string.IsNullOrWhiteSpace(member.DisplayName) ? "Player" : member.DisplayName.Trim();
            string role = member.IsLeader ? "Leader" : "Member";
            string ready = member.IsReady ? "Ready" : "Not Ready";
            bool isLocal = !string.IsNullOrEmpty(localId) && string.Equals(member.PlayerId, localId, StringComparison.Ordinal);
            string local = isLocal ? " (You)" : string.Empty;
            return $"{name}{local} - {role} - {ready}";
        }

        private void RefreshInviteCode(UgsPartyState state = null)
        {
            if (state == null && partyService != null)
                state = partyService.GetPartyState();

            string code = string.Empty;
            if (partyService != null && !string.IsNullOrWhiteSpace(partyService.PartyCode))
                code = partyService.PartyCode.Trim();
            else if (state != null && !string.IsNullOrWhiteSpace(state.PartyCode))
                code = state.PartyCode.Trim();

            if (inviteCodeText != null)
                inviteCodeText.text = string.IsNullOrEmpty(code) ? "Invite Code: -" : $"Invite Code: {code}";

            if (inviteCodeInputField != null && inviteCodeInputField.text != code)
                inviteCodeInputField.text = code;
        }

        private void RefreshReadyStatus(UgsPartyState state)
        {
            bool inParty = partyService != null && partyService.HasParty;
            bool isLeader = partyService != null && partyService.IsLeader;

            if (readyStatusText != null)
            {
                if (!inParty)
                    readyStatusText.text = "Not in a party.";
                else if (isLeader)
                    readyStatusText.text = "You are the party leader.";
                else
                    readyStatusText.text = _localReady ? "You are ready." : "You are not ready.";
            }

            if (readyButtonText != null)
                readyButtonText.text = _localReady ? "UNREADY" : "READY";
        }

        private void RefreshCaptainSelection(UgsPartyState state)
        {
            if (state == null && partyService != null)
                state = partyService.GetPartyState();

            string map = state != null && !string.IsNullOrWhiteSpace(state.SelectedMapId) ? state.SelectedMapId : "mirage";
            string mode = state != null && !string.IsNullOrWhiteSpace(state.SelectedMode) ? state.SelectedMode : "Competitive";
            bool hasFollow = state != null && (!string.IsNullOrWhiteSpace(state.FollowRelayCode) || !string.IsNullOrWhiteSpace(state.FollowRoomId));

            if (captainSelectionText != null)
            {
                if (partyService == null || !partyService.HasParty)
                    captainSelectionText.text = "Captain: -";
                else if (!string.IsNullOrWhiteSpace(state.FollowRelayCode))
                    captainSelectionText.text = $"Captain: {map} / {mode} • Room: AB-{state.FollowRelayCode}";
                else if (!string.IsNullOrWhiteSpace(state.FollowRoomId))
                    captainSelectionText.text = $"Captain: {map} / {mode} • Room: directory room";
                else
                    captainSelectionText.text = $"Captain: {map} / {mode}" + (hasFollow ? string.Empty : " • Room: none yet");
            }

            // Reflect the leader's selection without fighting the user while they type.
            if (captainMapInputField != null && !captainMapInputField.isFocused && captainMapInputField.text != map)
                captainMapInputField.text = map;
            if (captainModeInputField != null && !captainModeInputField.isFocused && captainModeInputField.text != mode)
                captainModeInputField.text = mode;
        }

        private int PartyMemberCount(UgsPartyState state)
        {
            if (state == null && partyService != null)
                state = partyService.GetPartyState();
            return state != null && state.Members != null ? state.Members.Count : 0;
        }

        private void RefreshButtons(UgsPartyState state = null)
        {
            bool inParty = partyService != null && partyService.HasParty;
            bool isLeader = partyService != null && partyService.IsLeader;
            string code = partyService != null ? partyService.PartyCode : string.Empty;

            if (readyButton != null)
                readyButton.interactable = inParty && !_isBusy;

            if (startButton != null)
            {
                startButton.gameObject.SetActive(!inParty || isLeader);
                int count = PartyMemberCount(state);
                bool canStart = inParty && isLeader && !_isBusy &&
                    count >= UgsPartyService.MinMembers && count <= UgsPartyService.PartyHardMaxMembers &&
                    AreAllMembersReady(state);
                startButton.interactable = canStart;
            }

            if (leavePartyButton != null)
                leavePartyButton.interactable = inParty && !_isBusy;

            if (followCaptainButton != null)
            {
                UgsPartyState followState = state ?? partyService?.GetPartyState();
                bool hasFollowTarget = followState != null &&
                    (!string.IsNullOrWhiteSpace(followState.FollowRelayCode) || !string.IsNullOrWhiteSpace(followState.FollowRoomId));
                followCaptainButton.interactable = inParty && !isLeader && !_isBusy && hasFollowTarget;
            }

            if (startButtonText != null)
                startButtonText.text = _isBusy ? "WORKING..." : "START MATCH";

            if (copyInviteCodeButton != null)
                copyInviteCodeButton.interactable = !_isBusy && !string.IsNullOrWhiteSpace(code);

            if (createPartyButton != null)
                createPartyButton.interactable = !_isBusy && !inParty;

            if (joinByCodeButton != null)
                joinByCodeButton.interactable = !_isBusy;
        }

        private bool AreAllMembersReady(UgsPartyState state)
        {
            if (state == null && partyService != null)
                state = partyService.GetPartyState();

            if (state == null || state.Members == null || state.Members.Count == 0)
                return false;

            for (int i = 0; i < state.Members.Count; i++)
            {
                UgsPartyMemberInfo member = state.Members[i];
                if (member == null) continue;
                if (!member.IsReady)
                    return false;
            }

            return true;
        }

        private void OnReadyClicked()
        {
            if (partyService == null)
            {
                SetStatus("Party service unavailable.", true);
                return;
            }

            if (!partyService.HasParty)
            {
                SetStatus("Not in a party.", true);
                return;
            }

            bool targetReady = !_localReady;
            RunPartyOperation(async () =>
            {
                bool ok = await partyService.SetReadyAsync(targetReady);
                if (ok)
                {
                    _localReady = targetReady;
                    SetStatus(targetReady ? "Ready." : "Not ready.", false);
                }
                else
                {
                    SetStatus("Failed to update ready state.", true);
                }
                return ok;
            });
        }

        private void OnStartClicked()
        {
            if (partyService == null)
            {
                SetStatus("Party service unavailable.", true);
                return;
            }

            if (!partyService.IsLeader)
            {
                SetStatus("Only the leader can start the match.", true);
                RefreshButtons();
                return;
            }

            UgsPartyState state = partyService.GetPartyState();
            int count = PartyMemberCount(state);
            if (count < UgsPartyService.MinMembers || count > UgsPartyService.PartyHardMaxMembers)
            {
                SetStatus($"Party needs {UgsPartyService.MinMembers}-{UgsPartyService.PartyHardMaxMembers} members to start (now {count}).", true);
                RefreshButtons();
                return;
            }

            if (!AreAllMembersReady(state))
            {
                SetStatus("All party members must be ready.", true);
                RefreshButtons();
                return;
            }

            if (createPartyRoomOnLeaderStart)
            {
                OnlineMultiplayerManager manager = ResolveManager();
                if (manager != null && manager.CreateCustomRoomForParty("Party Room", false, partyService))
                {
                    // The captain's room now exists; members follow via FollowRelayCode
                    // (published by the manager tick). The shipped prefab/scene has no
                    // LeaderStartRequested subscriber, so returning here is safe; uncheck
                    // createPartyRoomOnLeaderStart to use the event-only path instead.
                    SetStatus("Captain room created. Members: use FOLLOW CAPTAIN.", false);
                    RefreshButtons(state);
                    return;
                }
            }

            SetStatus("Leader start requested.", false);
            try
            {
                LeaderStartRequested?.Invoke();
                onLeaderStartRequested?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[PartyLobbyPanelController] Leader start handler failed: {ex}");
                SetStatus("Failed to start match.", true);
            }
        }

        private void OnLeavePartyClicked()
        {
            if (partyService == null)
            {
                SetStatus("Party service unavailable.", true);
                return;
            }

            // Leaving the party only mutates UgsPartyService state; it never touches the
            // room transport, so an active room connection survives leaving (130).
            RunPartyOperation(async () =>
            {
                bool ok = await partyService.LeavePartyAsync();
                SetStatus(ok ? "Left party. Room connection (if any) is unchanged." : "Failed to leave party.", !ok);
                return ok;
            });
        }

        private void OnFollowCaptainClicked()
        {
            if (partyService == null || !partyService.HasParty)
            {
                SetStatus("Not in a party.", true);
                return;
            }

            if (partyService.IsLeader)
            {
                SetStatus("You are the captain; create/start the room instead of following.", true);
                return;
            }

            OnlineMultiplayerManager manager = ResolveManager();
            if (manager == null)
            {
                SetStatus("Online manager unavailable.", true);
                return;
            }

            manager.BindPartyService(partyService);
            manager.FollowPartyCaptain();
            SetStatus("Following captain…", false);
        }

        private void OnCaptainSelectionEdited(string _)
        {
            if (partyService == null || !partyService.HasParty)
                return;

            if (!partyService.IsLeader)
            {
                SetStatus("Only the leader can choose map/mode.", true);
                RefreshCaptainSelection(partyService.GetPartyState());
                return;
            }

            UgsPartyState state = partyService.GetPartyState();
            string map = captainMapInputField != null && !string.IsNullOrWhiteSpace(captainMapInputField.text)
                ? captainMapInputField.text : state.SelectedMapId;
            string mode = captainModeInputField != null && !string.IsNullOrWhiteSpace(captainModeInputField.text)
                ? captainModeInputField.text : state.SelectedMode;

            if (partyService.TrySetCaptainSelection(map, mode))
                SetStatus($"Captain selection: {partyService.SelectedMapId} / {partyService.SelectedMode}.", false);
            // Failure is already surfaced through the service Error event (HandlePartyError).
            RefreshCaptainSelection(partyService.GetPartyState());
        }

        private void OnCopyInviteCodeClicked()
        {
            string code = partyService != null ? partyService.PartyCode : string.Empty;
            if (string.IsNullOrWhiteSpace(code))
            {
                SetStatus("No invite code to copy.", true);
                return;
            }

            GUIUtility.systemCopyBuffer = code.Trim();
            SetStatus("Invite code copied.", false);
            RefreshButtons();
        }

        private void OnCreatePartyClicked()
        {
            if (partyService == null)
            {
                SetStatus("Party service unavailable.", true);
                return;
            }

            RunPartyOperation(async () =>
            {
                bool ok = await partyService.CreatePartyAsync();
                SetStatus(ok ? "Party created." : "Failed to create party.", !ok);
                return ok;
            });
        }

        private void OnJoinByCodeClicked()
        {
            if (partyService == null)
            {
                SetStatus("Party service unavailable.", true);
                return;
            }

            string code = joinCodeInputField != null ? joinCodeInputField.text : string.Empty;
            if (string.IsNullOrWhiteSpace(code))
            {
                SetStatus("Enter an invite code to join.", true);
                return;
            }

            string normalized = code.Trim().ToUpperInvariant();
            if (normalized.Length != 6)
            {
                SetStatus("Invite code must be 6 characters.", true);
                return;
            }

            for (int i = 0; i < normalized.Length; i++)
            {
                if (!char.IsLetterOrDigit(normalized[i]))
                {
                    SetStatus("Invite code must be alphanumeric.", true);
                    return;
                }
            }

            RunPartyOperation(async () =>
            {
                bool ok = await partyService.JoinByCodeAsync(normalized);
                SetStatus(ok ? "Joined party." : "Failed to join party.", !ok);
                return ok;
            });
        }

        private async void RunPartyOperation(Func<Task<bool>> operation)
        {
            if (operation == null || _isBusy)
                return;

            _isBusy = true;

            try
            {
                RefreshButtons();
                await operation();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[PartyLobbyPanelController] Party operation failed: {ex}");
                SetStatus("Party operation failed.", true);
            }
            finally
            {
                _isBusy = false;
                try
                {
                    RefreshAll();
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[PartyLobbyPanelController] Refresh after party operation failed: {ex}");
                }
            }
        }

        private void SetStatus(string message, bool isError)
        {
            if (statusText != null)
            {
                statusText.text = message ?? string.Empty;
                statusText.color = isError ? new Color(1f, 0.45f, 0.45f, 1f) : new Color(0.8f, 0.95f, 0.8f, 1f);
            }

            if (!string.IsNullOrWhiteSpace(message))
            {
                if (isError)
                    Debug.LogWarning($"[PartyLobbyPanelController] {message}");
                else
                    Debug.Log($"[PartyLobbyPanelController] {message}");
            }
        }
    }
}
