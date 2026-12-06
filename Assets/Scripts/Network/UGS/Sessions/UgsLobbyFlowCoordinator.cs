using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using CS2Prototype.Network.UGS.Auth;
using CS2Prototype.Network.UGS.Core;
using CS2Prototype.Network.UGS.Matchmaking;
using CS2Prototype.UI.UGS;

namespace CS2Prototype.Network.UGS.Sessions
{
    /// <summary>
    /// Runtime coordinator that glues Lobby UI panels, Matchmaking UI panels,
    /// MatchFound acceptance, Host Migration, and UGS services together.
    /// </summary>
    [DisallowMultipleComponent]
    public class UgsLobbyFlowCoordinator : MonoBehaviour
    {
        public static UgsLobbyFlowCoordinator Instance { get; private set; }

        [Header("UI Panels (Auto-discovered if null)")]
        [SerializeField] private LobbyRoomListPresenter lobbyRoomListPresenter;
        [SerializeField] private JoinRoomPanelController joinRoomPanelController;
        [SerializeField] private MatchmakingPanelController matchmakingPanelController;
        [SerializeField] private MatchFoundPanelController matchFoundPanelController;

        [Header("Runtime Services (Auto-discovered if null)")]
        [SerializeField] private UgsHostMigrationService hostMigrationService;
        [SerializeField] private GameManagerMatchmakingBridge matchmakingBridge;
        [SerializeField] private UgsNetworkGameService networkGameService;

        private readonly UgsAuthService _authService = new UgsAuthService();
        private readonly UgsSessionBrowserService _browserService = new UgsSessionBrowserService();
        private readonly UgsSessionJoinService _joinService = new UgsSessionJoinService();
        private readonly UgsMatchmakerService _matchmakerService = new UgsMatchmakerService();
        private readonly UgsQoSService _qosService = new UgsQoSService();

        private CancellationTokenSource _pollCts;
        private UgsMatchmakerAssignment _pendingAssignment;
        private string _activeQueueId = string.Empty;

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
            SubscribeUiEvents();
        }

        private void OnDisable()
        {
            UnsubscribeUiEvents();
            CancelPolling();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            CancelPolling();
        }

        private void ResolveReferences()
        {
            if (lobbyRoomListPresenter == null)
                lobbyRoomListPresenter = FindFirstObjectByType<LobbyRoomListPresenter>(FindObjectsInactive.Include);
            if (joinRoomPanelController == null)
                joinRoomPanelController = FindFirstObjectByType<JoinRoomPanelController>(FindObjectsInactive.Include);
            if (matchmakingPanelController == null)
                matchmakingPanelController = FindFirstObjectByType<MatchmakingPanelController>(FindObjectsInactive.Include);
            if (matchFoundPanelController == null)
                matchFoundPanelController = FindFirstObjectByType<MatchFoundPanelController>(FindObjectsInactive.Include);
            if (hostMigrationService == null)
                hostMigrationService = GetComponent<UgsHostMigrationService>() ?? FindFirstObjectByType<UgsHostMigrationService>();
            if (matchmakingBridge == null)
                matchmakingBridge = GetComponent<GameManagerMatchmakingBridge>() ?? FindFirstObjectByType<GameManagerMatchmakingBridge>();
            if (networkGameService == null)
                networkGameService = GetComponent<UgsNetworkGameService>() ?? FindFirstObjectByType<UgsNetworkGameService>();
        }

        private void SubscribeUiEvents()
        {
            if (lobbyRoomListPresenter != null)
            {
                lobbyRoomListPresenter.RoomSelected -= HandleRoomSelected;
                lobbyRoomListPresenter.RoomSelected += HandleRoomSelected;
            }

            if (matchmakingPanelController != null)
            {
                matchmakingPanelController.QueueSearchRequested -= HandleQueueSearchRequested;
                matchmakingPanelController.QueueSearchRequested += HandleQueueSearchRequested;
                matchmakingPanelController.QueueCancelRequested -= HandleQueueCancelRequested;
                matchmakingPanelController.QueueCancelRequested += HandleQueueCancelRequested;
            }

            if (matchFoundPanelController != null)
            {
                matchFoundPanelController.Accepted -= HandleMatchAccepted;
                matchFoundPanelController.Accepted += HandleMatchAccepted;
                matchFoundPanelController.Declined -= HandleMatchDeclined;
                matchFoundPanelController.Declined += HandleMatchDeclined;
                matchFoundPanelController.TimerExpired -= HandleMatchDeclined;
                matchFoundPanelController.TimerExpired += HandleMatchDeclined;
            }
        }

        private void UnsubscribeUiEvents()
        {
            if (lobbyRoomListPresenter != null)
                lobbyRoomListPresenter.RoomSelected -= HandleRoomSelected;

            if (matchmakingPanelController != null)
            {
                matchmakingPanelController.QueueSearchRequested -= HandleQueueSearchRequested;
                matchmakingPanelController.QueueCancelRequested -= HandleQueueCancelRequested;
            }

            if (matchFoundPanelController != null)
            {
                matchFoundPanelController.Accepted -= HandleMatchAccepted;
                matchFoundPanelController.Declined -= HandleMatchDeclined;
                matchFoundPanelController.TimerExpired -= HandleMatchDeclined;
            }
        }

        private int _roomListGeneration;

        public async Task RefreshRoomListAsync(UgsSessionBrowserFilter filter = null)
        {
            if (lobbyRoomListPresenter == null)
                return;

            int generation = ++_roomListGeneration;
            UgsSessionBrowserResult result = await _browserService.QuerySessionsAsync(filter);
            if (this == null || lobbyRoomListPresenter == null || generation != _roomListGeneration) return;
            if (result == null || !result.Success)
            {
                Debug.LogWarning($"[UgsLobbyFlowCoordinator] Room list refresh failed: {result?.Error}");
                lobbyRoomListPresenter.SetEmptyStateMessage("Não consegui consultar as salas. Tente atualizar.");
                lobbyRoomListPresenter.SetRooms(Array.Empty<UgsSessionBrowserRoomDto>());
                return;
            }

            var dtos = new List<UgsSessionBrowserRoomDto>(result.Sessions.Count);
            for (int i = 0; i < result.Sessions.Count; i++)
            {
                UgsSessionBrowserEntryDto s = result.Sessions[i];
                dtos.Add(new UgsSessionBrowserRoomDto
                {
                    SessionId = s.SessionId,
                    RoomName = s.Name,
                    Mode = s.Mode,
                    Map = s.Map,
                    CurrentPlayers = s.CurrentPlayers,
                    MaxPlayers = s.MaxPlayers,
                    IsPrivate = s.IsPrivate,
                    HasPassword = s.HasPassword,
                    PingMs = 0,
                    Region = "auto"
                });
            }

            lobbyRoomListPresenter.SetEmptyStateMessage(result.Partial
                ? "Busca parcial. Tente atualizar ou entre pelo código da sala."
                : "Nenhuma sala encontrada.");
            lobbyRoomListPresenter.SetRooms(dtos);
        }

        private void HandleRoomSelected(UgsSessionBrowserRoomDto room)
        {
            if (room == null) return;

            if (room.IsLocked && joinRoomPanelController != null)
            {
                joinRoomPanelController.gameObject.SetActive(true);
                return;
            }

            _ = JoinPublicRoomAsync(room);
        }

        private async Task JoinPublicRoomAsync(UgsSessionBrowserRoomDto room)
        {
            UgsSessionJoinResult result = await _joinService.JoinBySessionIdAsync(room.SessionId);
            if (result != null && result.Success)
            {
#if UNITY_SERVICES_MULTIPLAYER
                if (result.Session != null && hostMigrationService != null)
                    hostMigrationService.BindSession(result.Session);
#endif
                Debug.Log($"[UgsLobbyFlowCoordinator] Joined room '{room.RoomName}' ({result.SessionCode}).");
            }
            else
            {
                Debug.LogWarning($"[UgsLobbyFlowCoordinator] Failed to join room '{room.RoomName}': {result?.Error}");
            }
        }

        private void HandleQueueSearchRequested(string queueId)
        {
            _ = StartMatchmakingAsync(queueId);
        }

        private void HandleQueueCancelRequested(string queueId)
        {
            _ = CancelMatchmakingAsync();
        }

        public async Task StartMatchmakingAsync(string queueId)
        {
            CancelPolling();
            _activeQueueId = string.IsNullOrWhiteSpace(queueId) ? UgsQueueIds.Competitive5v5 : queueId.Trim();

            if (!UgsBootstrap.IsInitialized)
                await UgsBootstrap.InitializeAsync();
            if (!_authService.IsSignedIn)
                await _authService.SignInAnonymouslyAsync();

            if (!_authService.IsSignedIn)
            {
                matchmakingPanelController?.SetFailed("Authentication required before matchmaking.");
                return;
            }

            int maxPing = matchmakingPanelController != null ? matchmakingPanelController.MaxPing : 80;
            var attributes = new Dictionary<string, object> { ["maxPingMs"] = maxPing };

            matchmakingBridge?.StartMatchmaking("CT", "mirage");
            UgsMatchmakerTicketResult ticket = await _matchmakerService.CreateTicketAsync(_activeQueueId, _authService.PlayerId, attributes);
            if (ticket == null || !ticket.Success)
            {
                matchmakingPanelController?.SetFailed(ticket?.Error ?? "Failed to create matchmaking ticket.");
                matchmakingBridge?.CancelMatchmaking(ticket?.Error);
                return;
            }

            _pollCts = new CancellationTokenSource();
            _ = PollTicketLoopAsync(ticket.TicketId, _pollCts.Token);
        }

        public async Task CancelMatchmakingAsync()
        {
            CancelPolling();
            if (_matchmakerService.HasActiveTicket)
                await _matchmakerService.CancelTicketAsync();

            matchmakingBridge?.CancelMatchmaking("Cancelled by player.");
        }

        private async Task PollTicketLoopAsync(string ticketId, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(2000, ct);
                if (ct.IsCancellationRequested) return;

                UgsMatchmakerTicketStatusResult status = await _matchmakerService.GetTicketStatusAsync(ticketId);
                if (status == null || !status.Success)
                    continue;

                if (status.Status == UgsMatchmakerTicketStatus.Found && status.Assignment != null)
                {
                    _pendingAssignment = status.Assignment;
                    matchmakingPanelController?.SetMatchFound("Match found! Accept to join.");
                    if (matchFoundPanelController != null)
                    {
                        matchFoundPanelController.gameObject.SetActive(true);
                        matchFoundPanelController.Show(1, 2, 10f);
                    }
                    else
                    {
                        HandleMatchAccepted();
                    }
                    return;
                }

                if (status.Status == UgsMatchmakerTicketStatus.Failed || status.Status == UgsMatchmakerTicketStatus.Timeout)
                {
                    matchmakingPanelController?.SetFailed($"Matchmaking {status.Status}.");
                    matchmakingBridge?.CancelMatchmaking(status.Status.ToString());
                    return;
                }
            }
        }

        private void HandleMatchAccepted()
        {
            if (_pendingAssignment == null) return;

            var foundData = new MatchFoundData
            {
                MatchId = _pendingAssignment.MatchId,
                Team = "CT",
                MapId = "mirage"
            };

            matchmakingBridge?.NotifyMatchFound(foundData);
            _pendingAssignment = null;
        }

        private void HandleMatchDeclined()
        {
            _pendingAssignment = null;
            _ = CancelMatchmakingAsync();
        }

        private void CancelPolling()
        {
            if (_pollCts != null)
            {
                _pollCts.Cancel();
                _pollCts.Dispose();
                _pollCts = null;
            }
        }
    }
}
