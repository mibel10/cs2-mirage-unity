using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CS2Prototype.Core;
using CS2Prototype.Multiplayer;
using CS2Prototype.Network.UGS.Auth;
using CS2Prototype.Network.UGS.Core;
using CS2Prototype.UI;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_SERVICES_MULTIPLAYER
using Unity.Services.Multiplayer;
#endif

namespace CS2Prototype.Network.UGS.Sessions
{
    // UGS only discovers/reserves a room. The game protocol (and on protected
    // builds the native EOS peer check) still decides whether the match admits it.
    [DisallowMultipleComponent]
    public sealed class MirageQuickPlay : MonoBehaviour
    {
        private const float DiscoveryLifetime = 90f;
        private const string InviteProperty = "mirageQuickInvite";
        private const string TeamProperty = "mirageQuickHostTeam";
        private readonly UgsSessionBrowserService _browser = new UgsSessionBrowserService();
        private readonly UgsAuthService _auth = new UgsAuthService();
        private MainMenuController _menu;
        private OnlineMultiplayerManager _net;
        private OnlineMultiplayerManager _subscribedNet;
        private Button _button;
        private Text _label;
        private int _epoch;
        private bool _busy, _hosting, _waitingForMatch;
        private float _expires;
#if UNITY_SERVICES_MULTIPLAYER
        private ISession _directory;
#endif

        internal static string DirectoryMode(MirageMatchPool pool)
            => pool == MirageMatchPool.Protected ? "mirage-quick-r1-eac" : "mirage-quick-r1-open";

        internal static bool CompatibleInvite(MirageMatchPool pool, string raw)
        {
            string code = raw?.Trim() ?? "";
            if (pool == MirageMatchPool.Open)
                return code.Length <= 256 && OnlineMultiplayerManager.TryParseInviteCode(code, out _, out _);
            if (code.Length != 6) return false;
            foreach (char c in code)
                if (!(c >= '0' && c <= '9') && !(c >= 'A' && c <= 'Z') && !(c >= 'a' && c <= 'z')) return false;
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            foreach (var menu in FindObjectsByType<MainMenuController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (menu.onlineTabPanel == null || menu.joinOnlineBtn == null || menu.GetComponent<MirageQuickPlay>() != null) continue;
                menu.gameObject.AddComponent<MirageQuickPlay>().Attach(menu);
            }
        }

        private void Attach(MainMenuController menu)
        {
            _menu = menu;
            var join = menu.joinOnlineBtn;
            _button = Instantiate(join, join.transform.parent, false);
            _button.name = "Btn_MirageQuickPlay";
            _button.onClick = new Button.ButtonClickedEvent();
            _button.onClick.AddListener(Click);
            _button.interactable = true;
            _label = _button.GetComponentInChildren<Text>(true);
            var original = join.transform as RectTransform;
            var quick = _button.transform as RectTransform;
            const float gap = 12f;
            float half = Mathf.Max(80f, (original.sizeDelta.x - gap) * 0.5f);
            var position = original.anchoredPosition;
            float offset = (half + gap) * 0.5f;
            original.sizeDelta = quick.sizeDelta = new Vector2(half, original.sizeDelta.y);
            original.anchoredPosition = position + new Vector2(-offset, 0);
            quick.anchoredPosition = position + new Vector2(offset, 0);
            if (_label != null) _label.resizeTextForBestFit = true;
            RefreshLabel();
        }

        private void Update()
        {
            if (_menu == null || _button == null) return;
            bool eligible = MirageMatchPoolSelection.Current != MirageMatchPool.Protected ||
                MirageEacRuntime.EpicSignIn is MirageEpicSignIn.SignedIn or MirageEpicSignIn.NotRequested;
            bool busyElsewhere = !_busy && OnlineMultiplayerManager.Instance is OnlineMultiplayerManager manager &&
                (manager.IsConnecting || manager.IsOnlineActive);
            _button.interactable = _busy || eligible && !busyElsewhere;
            if ((_hosting || _waitingForMatch) && _expires > 0f && Time.unscaledTime >= _expires)
            {
                if (_hosting && _net != null && _net.IsHost)
                    Cancel(false, "A busca pública expirou. A sala ainda está disponível por código.");
                else Cancel(true, "A partida rápida expirou sem concluir a conexão.");
            }
#if UNITY_SERVICES_MULTIPLAYER
            if (_hosting && _directory != null && (_net == null || !_net.IsHost))
                Cancel(false, null);
#endif
        }

        private void RefreshLabel()
        {
            if (_label != null) _label.text = _busy ? "CANCELAR BUSCA" : "PARTIDA RÁPIDA";
        }

        private void Status(string message)
        {
            if (_menu != null) _menu.SetOnlineStatus(message);
        }

        private void Click()
        {
            if (_busy)
            {
                Cancel(true, "Partida rápida cancelada.");
                return;
            }
            _net = OnlineMultiplayerManager.Instance ?? FindFirstObjectByType<OnlineMultiplayerManager>();
            if (_net == null || _net.IsConnecting || _net.IsOnlineActive) return;
            if (MirageMatchPoolSelection.Current == MirageMatchPool.Protected && MirageEacRuntime.Provider == null)
            {
                Status("Partida rápida EAC requer a build protegida pelo launcher.");
                return;
            }
            AttachNetEvents();
            _busy = true;
            RefreshLabel();
            _ = SearchAsync(++_epoch, MirageMatchPoolSelection.Current);
        }

        private bool Current(int epoch) => this != null && _busy && _epoch == epoch;

        private async Task SearchAsync(int epoch, MirageMatchPool pool)
        {
#if UNITY_SERVICES_MULTIPLAYER
            try
            {
                Status(pool == MirageMatchPool.Protected ? "Buscando sala rápida EAC…" : "Buscando sala rápida aberta…");
                if (!UgsBootstrap.IsInitialized) await UgsBootstrap.InitializeAsync();
                if (!Current(epoch)) return;
                if (!_auth.IsSignedIn) await _auth.SignInAnonymouslyAsync();
                if (!Current(epoch)) return;
                if (!_auth.IsSignedIn) { Cancel(false, "Autenticação Unity indisponível para partida rápida."); return; }
                string mode = DirectoryMode(pool);
                var result = await _browser.QuerySessionsAsync(new UgsSessionBrowserFilter { Mode = mode, HasSlots = true, MaxResults = 16 });
                if (!Current(epoch)) return;
                if (result == null || !result.Success) { Cancel(false, "A busca pública da Unity está indisponível."); return; }
                foreach (var candidate in result.Sessions)
                {
                    if (candidate.IsLocked || candidate.IsPrivate || candidate.HostId == _auth.PlayerId ||
                        DateTime.UtcNow - candidate.Created.ToUniversalTime() > TimeSpan.FromSeconds(DiscoveryLifetime + 10f) ||
                        !CompatibleInvite(pool, candidate.QuickPlayInvite)) continue;
                    ISession reservation;
                    try
                    {
                        reservation = await MultiplayerService.Instance.JoinSessionByIdAsync(candidate.SessionId, new JoinSessionOptions());
                    }
                    catch (SessionException) { if (!Current(epoch)) return; continue; }
                    if (reservation == null) continue;
                    if (!Current(epoch)) { await LeaveQuietly(reservation); return; }

                    _directory = reservation;
                    _waitingForMatch = true;
                    _expires = Time.unscaledTime + DiscoveryLifetime;
                    Status("Sala encontrada. Conectando somente ao modo selecionado…");
                    string guestTeam = candidate.QuickPlayHostTeam == "T" ? "CT" : "T";
                    _net.JoinByCodeWithCountdown(candidate.QuickPlayInvite, _menu.GetOnlinePlayerName(), guestTeam);
                    return;
                }
                if (!Current(epoch)) return;
                if (result.Partial) { Cancel(false, "A busca retornou resultados incompletos. Tente novamente."); return; }

                _hosting = true;
                _expires = Time.unscaledTime + DiscoveryLifetime;
                Status("Nenhuma sala disponível. Abrindo uma sala pública de partida rápida…");
                string map = FindFirstObjectByType<GameManager>()?.ActiveMap?.mapId ?? "mirage";
                _net.StartHostAsync(_menu.GetOnlinePlayerName(), _menu.GetSelectedOnlineTeam(), map);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MirageQuickPlay] Search failed: {ex}");
                if (Current(epoch)) Cancel(true, "Não foi possível concluir a busca de partida rápida.");
            }
#else
            await Task.CompletedTask;
            Cancel(false, "A busca pública não está disponível nesta build.");
#endif
        }

        private async void OnHostReady(string invite)
        {
#if UNITY_SERVICES_MULTIPLAYER
            if (!_busy || !_hosting) return;
            int epoch = _epoch;
            var pool = MirageMatchPoolSelection.Current;
            if (!CompatibleInvite(pool, invite)) { Cancel(false, "A sala abriu, mas não pôde entrar na busca pública."); return; }
            try
            {
                var options = new SessionOptions
                {
                    Name = pool == MirageMatchPool.Protected ? "Mirage | Rápida EAC" : "Mirage | Rápida aberta",
                    IsPrivate = false,
                    MaxPlayers = 2,
                    SessionProperties = new Dictionary<string, SessionProperty>
                    {
                        ["mode"] = new SessionProperty(DirectoryMode(pool), VisibilityPropertyOptions.Public, PropertyIndex.String1),
                        [InviteProperty] = new SessionProperty(invite.Trim(), VisibilityPropertyOptions.Public),
                        [TeamProperty] = new SessionProperty(_net.LocalTeam, VisibilityPropertyOptions.Public)
                    }
                };
                // No network module here: we already own the real Relay/legacy host.
                ISession advertisement = await MultiplayerService.Instance.CreateSessionAsync(options);
                if (!Current(epoch))
                {
                    if (advertisement != null) await LeaveQuietly(advertisement);
                    return;
                }
                if (advertisement == null) { Cancel(false, "A sala abriu por código, mas não entrou na busca pública."); return; }
                _directory = advertisement;
                _expires = Time.unscaledTime + DiscoveryLifetime;
                Status("Sala rápida disponível. Aguardando outro jogador…");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MirageQuickPlay] Directory advertisement failed: {ex}");
                if (Current(epoch)) Cancel(false, "A sala abriu por código, mas não entrou na busca pública.");
            }
#else
            await Task.CompletedTask;
#endif
        }

        private void AttachNetEvents()
        {
            DetachNetEvents();
            if (_net == null) return;
            _subscribedNet = _net;
            _net.OnHostReady += OnHostReady;
            _net.OnClientJoined += OnJoined;
            _net.OnPeerJoined += OnPeerJoined;
            _net.OnConnectionFailed += OnFailure;
        }

        private void DetachNetEvents()
        {
            if (_subscribedNet == null) return;
            _subscribedNet.OnHostReady -= OnHostReady;
            _subscribedNet.OnClientJoined -= OnJoined;
            _subscribedNet.OnPeerJoined -= OnPeerJoined;
            _subscribedNet.OnConnectionFailed -= OnFailure;
            _subscribedNet = null;
        }

        private void OnPeerJoined(int peerId, string name, string team)
        {
            if (_hosting && _net != null && _net.IsHost) Cancel(false, null);
        }

        private void OnJoined() => Cancel(false, null);
        private void OnFailure(string reason) => Cancel(false, reason);

        private void Cancel(bool stopTransport, string message)
        {
            bool ownsTransport = _hosting || _waitingForMatch;
            ++_epoch;
            _busy = _hosting = _waitingForMatch = false;
            _expires = 0;
            DetachNetEvents();
            if (stopTransport && ownsTransport && _net != null)
            {
                bool hosted = _net.IsHost;
                _net.Disconnect();
                if (hosted && _menu != null) _menu.ShowMainMenu();
            }
#if UNITY_SERVICES_MULTIPLAYER
            ISession session = _directory;
            _directory = null;
            if (session != null) _ = LeaveQuietly(session);
#endif
            if (message != null) Status(message);
            RefreshLabel();
        }

#if UNITY_SERVICES_MULTIPLAYER
        private static async Task LeaveQuietly(ISession session)
        {
            try { await session.LeaveAsync(); }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MirageQuickPlay] Failed to leave directory session {session.Id}: {ex.Message}");
            }
        }
#endif

        private void OnDestroy()
        {
            Cancel(false, null);
            _auth.UnsubscribeFromAuthEvents();
        }
    }
}
