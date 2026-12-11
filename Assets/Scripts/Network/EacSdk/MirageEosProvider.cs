#if MIRAGE_EOS_EAC && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX)
using System;
using System.Collections.Generic;
using System.IO;
using CS2Prototype.Multiplayer;
using Epic.OnlineServices;
using Epic.OnlineServices.AntiCheatCommon;
using UnityEngine;
using Auth = Epic.OnlineServices.Auth;
using Client = Epic.OnlineServices.AntiCheatClient;
using Connect = Epic.OnlineServices.Connect;
using Platform = Epic.OnlineServices.Platform;
using Server = Epic.OnlineServices.AntiCheatServer;

namespace CS2Prototype.Network.EacSdk
{
    // Presence of this component is not attestation. Only the dedicated server's
    // RemoteAuthComplete notification can mark a registered connection protected.
    internal sealed partial class MirageEosProvider : MonoBehaviour, IMirageEacProvider
    {
        private const int MaxProofLength = 4096;
        private static readonly int MaxClientMessageLength = Math.Min(
            Client.AntiCheatClientInterface.ONMESSAGETOSERVERCALLBACK_MAX_MESSAGE_SIZE, MirageEacOrderedMessages.MaxMessageBytes);
        private static readonly int MaxServerMessageLength = Math.Min(
            Server.AntiCheatServerInterface.ONMESSAGETOCLIENTCALLBACK_MAX_MESSAGE_SIZE, MirageEacOrderedMessages.MaxMessageBytes);
        private const int MaxPendingPeers = 32;
        private const int MaxBufferedMessages = 8;
        private const uint RegisterTimeoutSeconds = 60;
        // Own deadlines so a Connect/VerifyIdToken callback that never arrives
        // cannot wedge the client start or occupy a pending-peer slot forever.
        private const double ConnectTimeoutSeconds = 120;
        private const double VerifyIdTokenTimeoutSeconds = 60;

        [Serializable]
        private sealed class Configuration
        {
            public string productId;
            public string sandboxId;
            public string deploymentId;
            public string clientId;
            public string clientSecret;
            public string expectedPlayerClientId;

            public bool IsValid(bool server) =>
                !string.IsNullOrWhiteSpace(productId) && !string.IsNullOrWhiteSpace(sandboxId) &&
                !string.IsNullOrWhiteSpace(deploymentId) && !string.IsNullOrWhiteSpace(clientId) &&
                !string.IsNullOrWhiteSpace(clientSecret) &&
                (!server || (!string.IsNullOrWhiteSpace(expectedPlayerClientId) &&
                    !string.Equals(expectedPlayerClientId, clientId, StringComparison.Ordinal)));
        }

        private sealed class Peer
        {
            public string ConnectionId;
            public string ProductUserId;
            public IntPtr Handle;
            public bool Registered;
            public bool Verified;
            // Realtime start of the current pending phase (VerifyIdToken, then
            // registration/auth after Registered); swept in Update when expired.
            public double PendingSince;
            public readonly List<byte[]> Buffered = new List<byte[]>();
        }

        private readonly Dictionary<string, Peer> _byConnection = new Dictionary<string, Peer>(StringComparer.Ordinal);
        private readonly Dictionary<IntPtr, Peer> _byHandle = new Dictionary<IntPtr, Peer>();
        private Platform.PlatformInterface _platform;
        private Auth.AuthInterface _auth;
        private Connect.ConnectInterface _connect;
        private Client.AntiCheatClientInterface _client;
        private Server.AntiCheatServerInterface _server;
        private Configuration _configuration;
        private EpicAccountId _epicAccount;
        private ProductUserId _productUser;
        private ulong _sendServerId, _sendClientId, _integrityId, _clientStatusId, _clientActionId, _expiryId, _connectStatusId;
        private int _attempt;
        private long _nextHandle;
        private bool _ownsInitialization, _serverPlatform, _clientStarting, _clientActive, _clientInvalid, _serverActive, _faulted;
        private bool _stopClientAfterTick;
        private bool _refreshInFlight;
        private double _refreshDeadline;
        private const double RefreshTimeoutSeconds = 35;
        private const double AccountSignInTimeoutSeconds = 120;
        private bool _launcherSignIn, _accountInFlight, _restoreBackground, _previousRunInBackground;
        private int _accountSequence;
        private double _accountDeadline;
        // Covers Connect.Login (+ optional CreateUser) of a client start; the
        // Auth phase keeps its own _accountDeadline. 0 = no start in flight.
        private double _connectDeadline;

        public bool ClientReady => _clientActive && !_clientInvalid && !_faulted;
        public string ClientFailureMessage { get; private set; }
        public bool ServerReady => _serverActive && !_faulted;
        public string ClientProductUserId => ClientReady ? _productUser.ToString() : null;

        public string ClientIdentityToken
        {
            get
            {
                if (!ClientReady) return null;
                var options = new Connect.CopyIdTokenOptions { LocalUserId = _productUser };
                return _connect.CopyIdToken(ref options, out Connect.IdToken? token) == Result.Success
                    && token.HasValue ? (string)token.Value.JsonWebToken : null;
            }
        }

        public event Action<string, byte[]> ServerMessageToPeer;
        public event Action<byte[]> ClientMessageToServer;
        public event Action<string, bool> PeerProtectionChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            // No SDK startup on Android, Xbox, the Editor, or unsupported architectures.
            if (Application.isEditor || IntPtr.Size != 8 || MirageEacRuntime.Provider != null) return;
            var node = new GameObject("Mirage EOS Anti-Cheat");
            DontDestroyOnLoad(node);
            MirageEacRuntime.Provider = node.AddComponent<MirageEosProvider>();
        }

        private void Start()
        {
            _launcherSignIn = Application.platform == RuntimePlatform.WindowsPlayer && !IsDedicated() &&
                MirageMatchPoolSelection.Current == MirageMatchPool.Protected &&
                (Array.Exists(Environment.GetCommandLineArgs(), a => a == "--epic-login-on-launch") ||
                 Environment.GetEnvironmentVariable("MIRAGE_EPIC_LOGIN_ON_LAUNCH") == "1");
            if (!_launcherSignIn) return;
            MirageEacRuntime.EpicSignIn = MirageEpicSignIn.Waiting;
            if (!EnsurePlatform(false) || (_auth = _platform.GetAuthInterface()) == null)
            {
                MirageEacRuntime.EpicSignIn = MirageEpicSignIn.Failed;
                return;
            }
            BeginAccountLogin(true);
        }

        private static bool IsDedicated() =>
            Array.Exists(Environment.GetCommandLineArgs(), a => string.Equals(a, "-dedicated", StringComparison.OrdinalIgnoreCase));

        private bool EnsurePlatform(bool server)
        {
            if (_faulted) return false;
            // Only the explicit value "1" engages the null-client kill-switch;
            // any other value (including "0") leaves the provider enabled.
            if (string.Equals(Environment.GetEnvironmentVariable("EOS_USE_ANTICHEATCLIENTNULL"), "1", StringComparison.Ordinal))
                return false;
            if (_platform != null)
            {
                if (server != _serverPlatform)
                    Debug.LogWarning("EOS/EAC: modo pedido difere da plataforma já criada (server=" + server + ").");
                return server == _serverPlatform;
            }

            try
            {
                _configuration = server
                    ? new Configuration
                    {
                        productId = Environment.GetEnvironmentVariable("MIRAGE_EOS_PRODUCT_ID"),
                        sandboxId = Environment.GetEnvironmentVariable("MIRAGE_EOS_SANDBOX_ID"),
                        deploymentId = Environment.GetEnvironmentVariable("MIRAGE_EOS_DEPLOYMENT_ID"),
                        clientId = Environment.GetEnvironmentVariable("MIRAGE_EOS_SERVER_CLIENT_ID"),
                        clientSecret = Environment.GetEnvironmentVariable("MIRAGE_EOS_SERVER_CLIENT_SECRET"),
                        expectedPlayerClientId = Environment.GetEnvironmentVariable("MIRAGE_EOS_PLAYER_CLIENT_ID")
                    }
                    : LoadPlayerConfiguration();
                if (_configuration == null || !_configuration.IsValid(server))
                {
                    Debug.LogWarning("EOS/EAC: configuração deste executável ausente ou incompleta.");
                    return false;
                }

                if (!_ownsInitialization)
                {
                    var init = new Platform.InitializeOptions
                    {
                        ProductName = "Mirage Tactical",
                        ProductVersion = string.IsNullOrWhiteSpace(Application.version) ? "1" : Application.version
                    };
                    var result = Platform.PlatformInterface.Initialize(ref init);
                    if (result != Result.Success)
                    {
                        Debug.LogWarning("EOS/EAC: inicialização recusada: " + result);
                        return false;
                    }
                    _ownsInitialization = true;
                }

                var options = new Platform.Options
                {
                    ProductId = _configuration.productId,
                    SandboxId = _configuration.sandboxId,
                    DeploymentId = _configuration.deploymentId,
                    ClientCredentials = new Platform.ClientCredentials
                    {
                        ClientId = _configuration.clientId,
                        ClientSecret = _configuration.clientSecret
                    },
                    IsServer = server,
                    Flags = server ? Platform.PlatformFlags.DisableOverlay : 0,
                    TickBudgetInMilliseconds = 4
                };
                _platform = Platform.PlatformInterface.Create(ref options);
                if (_platform == null) return false;
                _serverPlatform = server;
                _connect = _platform.GetConnectInterface();
                if (_connect != null) return true;
                _faulted = true;
                return false;
            }
            catch (Exception e)
            {
                // Never log SDK credentials, player tokens or configuration contents.
                _faulted = true;
                Debug.LogWarning("EOS/EAC indisponível: " + e.GetType().Name);
                return false;
            }
        }

        private static Configuration LoadPlayerConfiguration()
        {
            var path = Path.Combine(Application.streamingAssetsPath, "mirage-eos-client.json");
            return File.Exists(path) && new FileInfo(path).Length <= 16384
                ? JsonUtility.FromJson<Configuration>(File.ReadAllText(path))
                : null;
        }

        public bool StartClient() => StartClient(false);

        internal bool StartPeerClient() => StartClient(true);

        private bool StartClient(bool peerMode)
        {
            if (ClientReady || _clientStarting) return _peerMode == peerMode;
            if (_stopClientAfterTick) StopClient();
            _peerMode = peerMode;
            ClientFailureMessage = null;
            if (Application.platform != RuntimePlatform.WindowsPlayer || IsDedicated())
            {
                ClientFailureMessage = "A fila protegida requer o cliente oficial para Windows.";
                return false;
            }
            if (!EnsurePlatform(false))
            {
                ClientFailureMessage = "Não foi possível inicializar o EOS. Confira a instalação do modo protegido.";
                return false;
            }
            _client = _platform.GetAntiCheatClientInterface();
            _auth = _platform.GetAuthInterface();
            if (_client == null || _auth == null)
            {
                ClientFailureMessage = "Não foi possível carregar o Easy Anti-Cheat. Abra o modo protegido pelo launcher.";
                Debug.LogWarning("EOS/EAC: inicie pelo bootstrapper oficial do EAC.");
                return false;
            }

            _clientInvalid = false;
            _clientStarting = true;
            int attempt = ++_attempt;
            if (_epicAccount != null && _auth.GetLoginStatus(_epicAccount) == LoginStatus.LoggedIn)
            {
                LoginConnect(attempt, false);
                return _clientStarting || ClientReady;
            }

            if (_launcherSignIn)
            {
                if (_accountInFlight) return true;
                MirageEacRuntime.EpicSignIn = MirageEpicSignIn.Failed;
                ClientFailed("login Epic", Result.InvalidUser);
                return false;
            }

            if (!_accountInFlight) BeginAccountLogin(false);
            return true;
        }

        // The launcher's button requests the flow; the supported EOS client handles the browser
        // and persistent session. No passwords or tokens travel in arguments, env or files we own.
        private void BeginAccountLogin(bool tryPersistent)
        {
            _accountInFlight = true;
            // Keep EOS callbacks ticking while the Epic browser is in front of Unity.
            _previousRunInBackground = Application.runInBackground;
            _restoreBackground = true;
            Application.runInBackground = true;
            int sequence = ++_accountSequence;
            _accountDeadline = Time.realtimeSinceStartupAsDouble + AccountSignInTimeoutSeconds;
            DispatchAccountLogin(sequence, tryPersistent);
        }

        private void DispatchAccountLogin(int sequence, bool persistent)
        {
            var options = new Auth.LoginOptions
            {
                Credentials = new Auth.Credentials
                {
                    Type = persistent ? Auth.LoginCredentialType.PersistentAuth : Auth.LoginCredentialType.AccountPortal
                },
                ScopeFlags = Auth.AuthScopeFlags.BasicProfile
            };
            _auth.Login(ref options, null, (ref Auth.LoginCallbackInfo data) =>
            {
                if (!_accountInFlight || sequence != _accountSequence) return;
                if (persistent && data.ResultCode != Result.Success)
                {
                    DispatchAccountLogin(sequence, false);
                    return;
                }
                if (data.ResultCode != Result.Success || data.LocalUserId == null)
                {
                    FinishAccountLoginFailure(data.ResultCode);
                    return;
                }
                _accountInFlight = false;
                RestoreBackground();
                _epicAccount = data.LocalUserId;
                if (_launcherSignIn) MirageEacRuntime.EpicSignIn = MirageEpicSignIn.SignedIn;
                if (_clientStarting) LoginConnect(_attempt, false);
            });
        }

        private void RestoreBackground()
        {
            if (!_restoreBackground) return;
            _restoreBackground = false;
            Application.runInBackground = _previousRunInBackground;
        }

        private void FinishAccountLoginFailure(Result result)
        {
            _accountInFlight = false;
            RestoreBackground();
            ++_accountSequence;
            if (_launcherSignIn) MirageEacRuntime.EpicSignIn = MirageEpicSignIn.Failed;
            if (_clientStarting) ClientFailed("login Epic", result);
            else Debug.LogWarning("EOS: login Epic não concluído (" + result + ").");
        }

        private void LoginConnect(int attempt, bool refresh)
        {
            if (!refresh)
                _connectDeadline = Time.realtimeSinceStartupAsDouble + ConnectTimeoutSeconds;
            var copy = new Auth.CopyIdTokenOptions { AccountId = _epicAccount };
            var result = _auth.CopyIdToken(ref copy, out Auth.IdToken? token);
            if (result != Result.Success || !token.HasValue)
            {
                ClientFailed("token Epic", result);
                return;
            }
            var options = new Connect.LoginOptions
            {
                Credentials = new Connect.Credentials
                {
                    Type = ExternalCredentialType.EpicIdToken,
                    Token = token.Value.JsonWebToken
                }
            };
            _connect.Login(ref options, null, (ref Connect.LoginCallbackInfo data) =>
            {
                if (attempt != _attempt) return;
                if (refresh)
                    _refreshInFlight = false;
                if (data.ResultCode == Result.InvalidUser && !refresh && data.ContinuanceToken != null)
                {
                    var create = new Connect.CreateUserOptions { ContinuanceToken = data.ContinuanceToken };
                    _connect.CreateUser(ref create, null, (ref Connect.CreateUserCallbackInfo created) =>
                    {
                        if (attempt != _attempt) return;
                        if (created.ResultCode == Result.Success) BeginClientSession(created.LocalUserId);
                        else ClientFailed("cadastro EOS Connect", created.ResultCode);
                    });
                }
                else if (data.ResultCode != Result.Success) ClientFailed("login EOS Connect", data.ResultCode);
                else if (!refresh) BeginClientSession(data.LocalUserId);
                else if (!string.Equals(_productUser?.ToString(), data.LocalUserId?.ToString(), StringComparison.Ordinal))
                    ClientFailed("renovação alterou a identidade", Result.InvalidUser);
            });
        }

        private void BeginClientSession(ProductUserId user)
        {
            if (user == null || !user.IsValid())
            {
                ClientFailed("EOS sem identidade válida", Result.InvalidUser);
                return;
            }

            // Idempotent for the same identity: a second bind without Stop must
            // neither re-register notify callbacks (duplicated events) nor call
            // BeginSession again on an already active session.
            if (_clientActive && string.Equals(_productUser?.ToString(), user.ToString(), StringComparison.Ordinal))
                return;

            RemoveClientNotifyRegistrations();
            _productUser = user;
            if (_peerMode)
            {
                if (!BindPeerNotifications())
                {
                    ClientFailed("callbacks do EAC Peer-to-Peer", Result.UnexpectedError);
                    return;
                }
            }
            else
            {
                var send = new Client.AddNotifyMessageToServerOptions();
                _sendServerId = _client.AddNotifyMessageToServer(ref send, null, (ref Client.OnMessageToServerCallbackInfo message) =>
            {
                if (_clientActive && !_clientInvalid && TryCopyMessage(message.MessageData, MaxClientMessageLength, out var payload))
                    ClientMessageToServer?.Invoke(payload);
                });
            }
            var invalid = new Client.AddNotifyClientIntegrityViolatedOptions();
            _integrityId = _client.AddNotifyClientIntegrityViolated(ref invalid, null, (ref Client.OnClientIntegrityViolatedCallbackInfo violation) =>
            {
                // A Epic fornece uma mensagem localizada para mostrar ao jogador.
                string message = violation.ViolationMessage;
                ClientFailureMessage = string.IsNullOrWhiteSpace(message)
                    ? "O Easy Anti-Cheat interrompeu a sessão. Reinicie pelo modo protegido."
                    : message;
                _clientInvalid = true;
                _stopClientAfterTick = true;
            });
            var expiration = new Connect.AddNotifyAuthExpirationOptions();
            _expiryId = _connect.AddNotifyAuthExpiration(ref expiration, null, (ref Connect.AuthExpirationCallbackInfo expires) =>
            {
                if (!ClientReady || _refreshInFlight ||
                    !string.Equals(_productUser.ToString(), expires.LocalUserId?.ToString(), StringComparison.Ordinal))
                    return;
                _refreshInFlight = true;
                _refreshDeadline = Time.realtimeSinceStartupAsDouble + RefreshTimeoutSeconds;
                LoginConnect(_attempt, true);
            });
            var status = new Connect.AddNotifyLoginStatusChangedOptions();
            _connectStatusId = _connect.AddNotifyLoginStatusChanged(ref status, null, (ref Connect.LoginStatusChangedCallbackInfo change) =>
            {
                if (ClientReady && change.CurrentStatus != LoginStatus.LoggedIn &&
                    string.Equals(_productUser.ToString(), change.LocalUserId?.ToString(), StringComparison.Ordinal))
                    ClientFailed("conexão da conta EOS", Result.InvalidUser);
            });
            if ((!_peerMode && _sendServerId == 0) || _integrityId == 0 || _expiryId == 0 || _connectStatusId == 0)
            {
                ClientFailed("callbacks do cliente EAC", Result.UnexpectedError);
                return;
            }

            var options = new Client.BeginSessionOptions { LocalUserId = user, Mode = _peerMode ? Client.AntiCheatClientMode.PeerToPeer : Client.AntiCheatClientMode.ClientServer };
            var result = _client.BeginSession(ref options);
            if (result != Result.Success)
            {
                ClientFailed("sessão do cliente EAC", result);
                return;
            }
            _clientStarting = false;
            _clientActive = true;
            _connectDeadline = 0;
        }

        // Removes this session's client/connect notify registrations (if any) and
        // zeroes their ids, so BeginClientSession can re-bind without leaking the
        // previous registrations. Peer notify ids are removed by BindPeerNotifications
        // / ClearClientPeers (partial class).
        private void RemoveClientNotifyRegistrations()
        {
            if (_client != null)
            {
                if (_sendServerId != 0) _client.RemoveNotifyMessageToServer(_sendServerId);
                if (_integrityId != 0) _client.RemoveNotifyClientIntegrityViolated(_integrityId);
            }
            if (_connect != null)
            {
                if (_expiryId != 0) _connect.RemoveNotifyAuthExpiration(_expiryId);
                if (_connectStatusId != 0) _connect.RemoveNotifyLoginStatusChanged(_connectStatusId);
            }
            _sendServerId = _integrityId = _expiryId = _connectStatusId = 0;
        }

        private void ClientFailed(string operation, Result error)
        {
            ClientFailureMessage = operation == "login Epic"
                ? (MirageEacRuntime.AccountStatusText ?? "Não foi possível autenticar sua conta Epic. Confira a conexão e tente entrar novamente.")
                : "O Easy Anti-Cheat não pôde validar a sessão. Reinicie pelo modo protegido.";
            _clientInvalid = true;
            _clientStarting = false;
            _connectDeadline = 0;
            _stopClientAfterTick = true;
            Debug.LogWarning("EOS/EAC: " + operation + " falhou (" + error + ").");
        }

        public void StopClient()
        {
            ++_attempt;
            _clientStarting = false;
            _clientInvalid = true;
            _stopClientAfterTick = false;
            _refreshInFlight = false;
            _connectDeadline = 0;
            bool active = _clientActive;
            _clientActive = false;
            if (_client != null)
            {
                ClearClientPeers(active);
                if (active)
                {
                    var options = new Client.EndSessionOptions();
                    _client.EndSession(ref options);
                }
                if (_sendServerId != 0) _client.RemoveNotifyMessageToServer(_sendServerId);
                if (_integrityId != 0) _client.RemoveNotifyClientIntegrityViolated(_integrityId);
            }
            if (_connect != null)
            {
                if (_expiryId != 0) _connect.RemoveNotifyAuthExpiration(_expiryId);
                if (_connectStatusId != 0) _connect.RemoveNotifyLoginStatusChanged(_connectStatusId);
            }
            _sendServerId = _integrityId = _expiryId = _connectStatusId = 0;
            _productUser = null;
        }

        public void ReceiveFromServer(byte[] data)
        {
            if (!ClientReady || _peerMode || !ValidMessage(data, MaxServerMessageLength)) return;
            var options = new Client.ReceiveMessageFromServerOptions { Data = new ArraySegment<byte>(data) };
            var result = _client.ReceiveMessageFromServer(ref options);
            if (result != Result.Success)
                // Per-message failure (e.g. stale/late datagram): drop it instead of
                // killing the whole EAC session. Fatal session loss still surfaces
                // via the integrity/auth-expiration/status notifications above.
                Debug.LogWarning("EOS/EAC: mensagem do servidor EAC descartada (" + result + ").");
        }

        public bool StartServer()
        {
            if (!IsDedicated() || !EnsurePlatform(true)) return false;
            if (ServerReady) return true;
            _server = _platform.GetAntiCheatServerInterface();
            if (_server == null) return false;

            var send = new Server.AddNotifyMessageToClientOptions();
            _sendClientId = _server.AddNotifyMessageToClient(ref send, null, (ref OnMessageToClientCallbackInfo data) =>
            {
                if (ServerReady && _byHandle.TryGetValue(data.ClientHandle, out var peer)
                    && TryCopyMessage(data.MessageData, MaxServerMessageLength, out var payload))
                    ServerMessageToPeer?.Invoke(peer.ConnectionId, payload);
            });
            var status = new Server.AddNotifyClientAuthStatusChangedOptions();
            _clientStatusId = _server.AddNotifyClientAuthStatusChanged(ref status, null, (ref OnClientAuthStatusChangedCallbackInfo data) =>
            {
                if (!ServerReady || !_byHandle.TryGetValue(data.ClientHandle, out var peer) || !peer.Registered) return;
                if (data.ClientAuthStatus == AntiCheatCommonClientAuthStatus.RemoteAuthComplete)
                {
                    if (!peer.Verified)
                    {
                        peer.Verified = true;
                        PeerProtectionChanged?.Invoke(peer.ConnectionId, true);
                    }
                }
                else if (peer.Verified || data.ClientAuthStatus == AntiCheatCommonClientAuthStatus.Invalid)
                    Revoke(peer);
            });
            var action = new Server.AddNotifyClientActionRequiredOptions();
            _clientActionId = _server.AddNotifyClientActionRequired(ref action, null, (ref OnClientActionRequiredCallbackInfo data) =>
            {
                if (data.ClientAction == AntiCheatCommonClientAction.RemovePlayer &&
                    _byHandle.TryGetValue(data.ClientHandle, out var peer))
                    Revoke(peer);
            });
            if (_sendClientId == 0 || _clientStatusId == 0 || _clientActionId == 0)
            {
                StopServer();
                return false;
            }

            var options = new Server.BeginSessionOptions { ServerName = "Mirage Tactical", RegisterTimeoutSeconds = RegisterTimeoutSeconds };
            var result = _server.BeginSession(ref options);
            if (result != Result.Success)
            {
                Debug.LogWarning("EOS/EAC: sessão dedicada recusada: " + result);
                StopServer();
                return false;
            }
            _serverActive = true;
            return true;
        }

        public bool RegisterPeer(string connectionId, string productUserId, string identityToken)
        {
            if (!ServerReady || string.IsNullOrEmpty(connectionId) || !ValidProductId(productUserId) ||
                !ValidToken(identityToken) || _byConnection.Count >= MaxPendingPeers ||
                _byConnection.ContainsKey(connectionId)) return false;

            foreach (var known in _byConnection.Values)
                if (string.Equals(known.ProductUserId, productUserId, StringComparison.OrdinalIgnoreCase))
                    return false;

            var user = ProductUserId.FromString(productUserId);
            if (user == null || !user.IsValid()) return false;
            var peer = new Peer { ConnectionId = connectionId, ProductUserId = productUserId, Handle = new IntPtr(++_nextHandle), PendingSince = Time.realtimeSinceStartupAsDouble };
            _byConnection.Add(connectionId, peer);
            _byHandle.Add(peer.Handle, peer);
            var options = new Connect.VerifyIdTokenOptions
            {
                IdToken = new Connect.IdToken { ProductUserId = user, JsonWebToken = identityToken }
            };
            _connect.VerifyIdToken(ref options, null, (ref Connect.VerifyIdTokenCallbackInfo data) =>
            {
                if (!ServerReady || !_byHandle.ContainsKey(peer.Handle)) return;
                if (data.ResultCode != Result.Success || !data.IsAccountInfoPresent ||
                    data.AccountIdType != ExternalAccountType.Epic ||
                    !SameId(data.ProductUserId?.ToString(), peer.ProductUserId) ||
                    !SameId(data.ProductId, _configuration.productId) ||
                    !SameId(data.SandboxId, _configuration.sandboxId) ||
                    !SameId(data.DeploymentId, _configuration.deploymentId) ||
                    !SameId(data.ClientId, _configuration.expectedPlayerClientId))
                {
                    Revoke(peer);
                    return;
                }

                var registration = new Server.RegisterClientOptions
                {
                    ClientHandle = peer.Handle,
                    UserId = data.ProductUserId,
                    ClientPlatform = AntiCheatCommonClientPlatform.Windows,
                    ClientType = AntiCheatCommonClientType.ProtectedClient
                };
                if (_server.RegisterClient(ref registration) != Result.Success)
                {
                    Revoke(peer);
                    return;
                }
                peer.Registered = true;
                // New pending phase (remote auth); Update sweeps it if it never completes.
                peer.PendingSince = Time.realtimeSinceStartupAsDouble;
                var waiting = peer.Buffered.ToArray();
                peer.Buffered.Clear();
                foreach (var payload in waiting) ReceiveFromPeer(peer.ConnectionId, payload);
            });
            return true;
        }

        public void ReceiveFromPeer(string connectionId, byte[] data)
        {
            if (!ServerReady || !ValidMessage(data, MaxClientMessageLength) || !_byConnection.TryGetValue(connectionId, out var peer)) return;
            if (!peer.Registered)
            {
                if (peer.Buffered.Count >= MaxBufferedMessages)
                {
                    // Only an expired pending verification is rejected outright; a
                    // merely slow one drops the excess message and keeps its slot.
                    if (Time.realtimeSinceStartupAsDouble - peer.PendingSince >= VerifyIdTokenTimeoutSeconds)
                        Revoke(peer);
                }
                else peer.Buffered.Add((byte[])data.Clone());
                return;
            }

            var options = new Server.ReceiveMessageFromClientOptions { ClientHandle = peer.Handle, Data = new ArraySegment<byte>(data) };
            if (_server.ReceiveMessageFromClient(ref options) != Result.Success)
                Revoke(peer);
        }

        public void UnregisterPeer(string connectionId)
        {
            if (connectionId == null || !_byConnection.TryGetValue(connectionId, out var peer)) return;
            _byConnection.Remove(connectionId);
            _byHandle.Remove(peer.Handle);
            peer.Buffered.Clear();
            if (_server != null && peer.Registered)
            {
                peer.Registered = false;
                var options = new Server.UnregisterClientOptions { ClientHandle = peer.Handle };
                _server.UnregisterClient(ref options);
            }
        }

        private void Revoke(Peer peer)
        {
            // Remove first: a stale callback cannot re-admit a disconnected connection.
            UnregisterPeer(peer.ConnectionId);
            PeerProtectionChanged?.Invoke(peer.ConnectionId, false);
        }

        public void StopServer()
        {
            bool active = _serverActive;
            _serverActive = false;
            var peers = new List<Peer>(_byConnection.Values);
            // Snapshot verified peers first: UnregisterPeer is silent, so without
            // this subscribers would keep a stale verified=true after stop.
            var verified = new List<string>();
            foreach (var peer in peers)
                if (peer.Verified) verified.Add(peer.ConnectionId);
            foreach (var peer in peers) UnregisterPeer(peer.ConnectionId);
            foreach (string connectionId in verified) PeerProtectionChanged?.Invoke(connectionId, false);
            if (_server != null)
            {
                if (active)
                {
                    var options = new Server.EndSessionOptions();
                    _server.EndSession(ref options);
                }
                if (_sendClientId != 0) _server.RemoveNotifyMessageToClient(_sendClientId);
                if (_clientStatusId != 0) _server.RemoveNotifyClientAuthStatusChanged(_clientStatusId);
                if (_clientActionId != 0) _server.RemoveNotifyClientActionRequired(_clientActionId);
            }
            _sendClientId = _clientStatusId = _clientActionId = 0;
        }

        private void Update()
        {
            if (_platform == null || _faulted) return;
            try { _platform.Tick(); }
            catch (Exception error)
            {
                _faulted = true;
                if (!_serverPlatform)
                    ClientFailureMessage = "O serviço do Easy Anti-Cheat parou de responder. Reinicie o jogo.";
                Debug.LogWarning("EOS/EAC: callback interrompido: " + error.GetType().Name);
                if (_accountInFlight) FinishAccountLoginFailure(Result.UnexpectedError);
                // StopServer/StopClient notify false for verified peers themselves.
                StopServer();
                StopClient();
            }
            if (_accountInFlight && Time.realtimeSinceStartupAsDouble >= _accountDeadline)
                FinishAccountLoginFailure(Result.TimedOut);
            if (_clientStarting && !_refreshInFlight && _connectDeadline > 0 &&
                Time.realtimeSinceStartupAsDouble >= _connectDeadline)
                ClientFailed("tempo limite da sessão EOS", Result.TimedOut);
            if (_refreshInFlight && Time.realtimeSinceStartupAsDouble >= _refreshDeadline)
                ClientFailed("tempo limite da renovação EOS", Result.TimedOut);
            SweepExpiredPeers();
            if (_stopClientAfterTick) StopClient();
        }

        private void OnDestroy()
        {
            _accountInFlight = false;
            RestoreBackground();
            ++_accountSequence;
            if (ReferenceEquals(MirageEacRuntime.Provider, this))
            {
                MirageEacRuntime.Provider = null;
                MirageEacRuntime.EpicSignIn = MirageEpicSignIn.NotRequested;
            }
            StopServer();
            StopClient();
            if (_platform != null) _platform.Release();
            _platform = null;
            if (_ownsInitialization) Platform.PlatformInterface.Shutdown();
        }

        private static bool ValidMessage(byte[] data, int maxLength) => data != null && data.Length > 0 && data.Length <= maxLength;
        private static bool TryCopyMessage(ArraySegment<byte> data, int maxLength, out byte[] copy)
        {
            copy = null;
            if (data.Array == null || data.Count < 1 || data.Count > maxLength) return false;
            copy = new byte[data.Count];
            Buffer.BlockCopy(data.Array, data.Offset, copy, 0, data.Count);
            return true;
        }

        private static bool ValidProductId(string value)
        {
            if (value == null || value.Length != 32) return false;
            foreach (char c in value)
                if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f') && !(c >= 'A' && c <= 'F')) return false;
            return true;
        }

        private static bool ValidToken(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > MaxProofLength) return false;
            int dots = 0;
            foreach (char c in value)
            {
                if (c == '.') dots++;
                else if (!(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') &&
                    !(c >= '0' && c <= '9') && c != '-' && c != '_') return false;
            }
            return dots == 2;
        }

        private static bool SameId(string left, string right) => !string.IsNullOrEmpty(left) &&
            string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }
}
#endif
