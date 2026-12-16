using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using CS2Prototype.Network.UGS.Auth;
using CS2Prototype.Network.UGS.Core;
using CS2Prototype.Network.UGS.Matchmaking;
using CS2Prototype.UI.UGS;
using CS2Prototype.Multiplayer;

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
        private bool _pollLoopRunning;
        private bool _ticketCreationRunning;
        private int _joinGeneration;
        private readonly Dictionary<string, string> _sessionCodesById = new Dictionary<string, string>(StringComparer.Ordinal);
        private UgsMatchmakerAssignment _pendingAssignment;
        private int _searchEpoch;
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
            _ = CancelTicketIfAnyAsync();
        }

        private async Task CancelTicketIfAnyAsync()
        {
            string ticketId = _matchmakerService.CurrentTicketId;
            if (string.IsNullOrWhiteSpace(ticketId))
                return;

            try
            {
                await _matchmakerService.CancelTicketAsync(ticketId);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsLobbyFlowCoordinator] Ticket cancel on disable failed: {ex.Message}");
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            CancelPolling();
            _authService.UnsubscribeFromAuthEvents();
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

            _sessionCodesById.Clear();
            var dtos = new List<UgsSessionBrowserRoomDto>(result.Sessions.Count);
            for (int i = 0; i < result.Sessions.Count; i++)
            {
                UgsSessionBrowserEntryDto s = result.Sessions[i];
                if (!string.IsNullOrWhiteSpace(s.SessionId) && !string.IsNullOrWhiteSpace(s.Code))
                    _sessionCodesById[s.SessionId] = s.Code;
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
                    PingMs = -1,
                    Region = string.Empty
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
                joinRoomPanelController.Open();
                if (!string.IsNullOrWhiteSpace(room.SessionId) &&
                    _sessionCodesById.TryGetValue(room.SessionId, out string code) &&
                    !string.IsNullOrWhiteSpace(code))
                {
                    joinRoomPanelController.SetJoinCode(code);
                }
                return;
            }

            _ = JoinPublicRoomAsync(room);
        }

        private async Task JoinPublicRoomAsync(UgsSessionBrowserRoomDto room)
        {
            int generation = ++_joinGeneration;
            UgsSessionJoinResult result = await _joinService.JoinBySessionIdAsync(room.SessionId);
            if (generation != _joinGeneration)
            {
                // A newer room selection superseded this join; leave the orphaned session.
#if UNITY_SERVICES_MULTIPLAYER
                if (result != null && result.Success && result.Session != null)
                {
                    try { await result.Session.LeaveAsync(); }
                    catch (Exception ex) { Debug.LogWarning($"[UgsLobbyFlowCoordinator] Failed to leave superseded session: {ex.Message}"); }
                }
#endif
                return;
            }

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
            if (MirageMatchPoolSelection.Current == MirageMatchPool.Protected)
            {
                matchmakingPanelController?.SetFailed("No modo EAC, use uma sala protegida por código Relay.");
                return;
            }
            if (_pollCts != null || _pollLoopRunning || _pendingAssignment != null || _matchmakerService.HasActiveTicket) return;
            if (_ticketCreationRunning)
            {
                matchmakingPanelController?.SetFailed("Encerrando a tentativa anterior. Tente novamente em instantes.");
                return;
            }
            if (!UgsQueueCatalog.TryGet(string.IsNullOrWhiteSpace(queueId) ? UgsQueueIds.Competitive5v5 : queueId, out var queue))
            {
                matchmakingPanelController?.SetFailed("Esta fila não está disponível.");
                return;
            }
            int epoch = ++_searchEpoch;
            _pollCts = new CancellationTokenSource();
            var token = _pollCts.Token;
            _activeQueueId = queue.QueueId;

            if (!UgsBootstrap.IsInitialized)
                await UgsBootstrap.InitializeAsync();
            if (epoch != _searchEpoch) return;
            if (!_authService.IsSignedIn)
                await _authService.SignInAnonymouslyAsync();
            if (epoch != _searchEpoch) return;
            if (!_authService.IsSignedIn)
            {
                matchmakingPanelController?.SetFailed("Não foi possível autenticar na Unity. Confira a conexão e tente novamente.");
                CancelPolling();
                return;
            }

            int maxPing = matchmakingPanelController != null ? matchmakingPanelController.MaxPing : 80;
            var attributes = new Dictionary<string, object> { ["maxPingMs"] = maxPing };

            _qosService.SetMaxPingFilter(maxPing);
            var quality = await _qosService.MeasureAsync();
            if (epoch != _searchEpoch) return;
            var best = quality?.Success == true ? quality.Regions.Find(x => x.RegionId == quality.SelectedRegionId) : null;
            if (maxPing >= 0 && quality?.Success == true && quality.Regions.Exists(x => x.AverageLatencyMs >= 0) && best == null)
            {
                matchmakingPanelController?.SetFailed($"Nenhuma região medida atende ao limite de {maxPing} ms.");
                CancelPolling();
                return;
            }
            matchmakingPanelController?.SetStatusMessage($"Enviando pedido para {queue.DisplayName}…");
            _ticketCreationRunning = true;
            UgsMatchmakerTicketResult ticket;
            try
            {
                ticket = await _matchmakerService.CreateTicketAsync(queue.QueueId, _authService.PlayerId, attributes);
                if (epoch != _searchEpoch)
                {
                    if (ticket?.Success == true) await _matchmakerService.CancelTicketAsync(ticket.TicketId);
                    return;
                }
            }
            finally { _ticketCreationRunning = false; }
            if (ticket == null || !ticket.Success)
            {
                const string error = "Não foi possível iniciar a busca. Confira a conexão e a disponibilidade da fila.";
                matchmakingPanelController?.SetFailed(error);
                CancelPolling();
                return;
            }
            string qualityLabel = best != null ? $"QoS: {best.RegionId}, {best.AverageLatencyMs} ms medidos" : "latência de região indisponível";
            matchmakingPanelController?.SetSearching($"{queue.DisplayName} • na fila • {qualityLabel}");
            matchmakingBridge?.StartMatchmaking("CT", queue.MapPool.Count > 0 ? queue.MapPool[0] : "mirage");
            _ = PollTicketLoopAsync(ticket.TicketId, token);
        }

        public async Task CancelMatchmakingAsync()
        {
            CancelPolling();
            _pendingAssignment = null;
            matchFoundPanelController?.Hide();
            // Cancel by ticket id even in Found state (HasActiveTicket is false there):
            // declining a found match must still delete the remote ticket.
            string ticketId = _matchmakerService.CurrentTicketId;
            if (!string.IsNullOrWhiteSpace(ticketId))
                await _matchmakerService.CancelTicketAsync(ticketId);
            else if (_matchmakerService.HasActiveTicket)
                await _matchmakerService.CancelTicketAsync();

            matchmakingBridge?.CancelMatchmaking("Cancelled by player.");
        }

        private async Task PollTicketLoopAsync(string ticketId, CancellationToken ct)
        {
            _pollLoopRunning = true;
            int consecutiveFailures = 0;
            int delayMs = 2000;
            while (!ct.IsCancellationRequested)
            {
                try { await Task.Delay(delayMs, ct); }
                catch (OperationCanceledException) { break; }

                UgsMatchmakerTicketStatusResult status = await _matchmakerService.GetTicketStatusAsync(ticketId);
                if (ct.IsCancellationRequested) break;
                if (status == null || !status.Success)
                {
                    consecutiveFailures++;
                    if (consecutiveFailures >= 5)
                    {
                        const string message = "A busca perdeu a conexão com a fila. Tente novamente.";
                        matchmakingPanelController?.SetFailed(message);
                        matchmakingBridge?.CancelMatchmaking(message);
                        CancelPolling();
                        await _matchmakerService.CancelTicketAsync(ticketId);
                        break;
                    }

                    delayMs = Math.Min(15000, 2000 * (1 << consecutiveFailures));
                    continue;
                }

                consecutiveFailures = 0;
                delayMs = 2000;

                if (status.Status == UgsMatchmakerTicketStatus.Found && status.Assignment != null)
                {
                    // Polling stops, but _pollCts stays alive for the accept countdown;
                    // _pendingAssignment blocks a new search until accept/decline.
                    _pollLoopRunning = false;
                    _pendingAssignment = status.Assignment;
                    if (matchFoundPanelController != null)
                    {
                        matchmakingPanelController?.SetMatchFound("Partida encontrada. Confirme sua entrada.");
                        matchFoundPanelController.gameObject.SetActive(true);
                        matchFoundPanelController.Show(0, 1, 10f);
                    }
                    else
                    {
                        await CancelMatchmakingAsync();
                        matchmakingPanelController?.SetFailed("Confirmação indisponível nesta tela. Nenhuma entrada automática.");
                    }
                    return;
                }

                if (status.Status == UgsMatchmakerTicketStatus.Failed ||
                    status.Status == UgsMatchmakerTicketStatus.Timeout ||
                    status.Status == UgsMatchmakerTicketStatus.Lost)
                {
                    string message = status.Status == UgsMatchmakerTicketStatus.Timeout
                        ? "A busca expirou sem encontrar uma partida."
                        : status.Status == UgsMatchmakerTicketStatus.Lost
                            ? "A busca foi perdida. Tente novamente."
                            : "A fila não pôde concluir a busca.";
                    matchmakingPanelController?.SetFailed(message);
                    matchmakingBridge?.CancelMatchmaking(message);
                    CancelPolling();
                    break;
                }
            }

            _pollLoopRunning = false;
        }

        private async void HandleMatchAccepted()
        {
            var assignment = _pendingAssignment;
            if (assignment == null || _pollCts == null) return;
            _pendingAssignment = null;
            var ct = _pollCts.Token;
            try
            {
                for (int remaining = 3; remaining > 0; --remaining)
                {
                    matchFoundPanelController?.SetStatus($"Entrada confirmada • conectando em {remaining}…");
                    await Task.Delay(1000, ct);
                }
                if (ct.IsCancellationRequested) return;
                matchFoundPanelController?.Hide();

                // This Unity client speaks the legacy invite protocol. Do not start a
                // local match or report success for an unsupported Multiplay endpoint.
                var manager = OnlineMultiplayerManager.Instance;
                if (manager == null || string.IsNullOrWhiteSpace(assignment.ConnectionString) ||
                    !OnlineMultiplayerManager.TryParseInviteCode(assignment.ConnectionString, out _, out _))
                {
                    await CancelMatchmakingAsync();
                    matchmakingPanelController?.SetFailed("A fila não entregou um convite compatível. Nenhuma partida foi iniciada.");
                    return;
                }
                matchmakingPanelController?.SetConnecting("Conectando ao anfitrião...");
                manager.JoinByCodeAsync(assignment.ConnectionString, _authService.DisplayName,
                    matchmakingBridge?.LastMatchmakingTeam ?? "CT");
                await CancelMatchmakingAsync();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UgsLobbyFlowCoordinator] Match accept failed: {ex.Message}");
                _pendingAssignment = null;
                matchFoundPanelController?.Hide();
                await CancelMatchmakingAsync();
                matchmakingPanelController?.SetFailed("Não foi possível confirmar a entrada. Tente uma nova busca.");
            }
        }

        private void HandleMatchDeclined()
        {
            _pendingAssignment = null;
            _ = CancelMatchmakingAsync();
        }

        private void CancelPolling()
        {
            _searchEpoch++;
            if (_pollCts != null)
            {
                _pollCts.Cancel();
                _pollCts.Dispose();
                _pollCts = null;
            }
        }
    }
}
