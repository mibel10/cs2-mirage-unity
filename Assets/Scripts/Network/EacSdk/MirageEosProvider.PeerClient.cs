#if MIRAGE_EOS_EAC && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX)
using System;
using System.Collections.Generic;
using Epic.OnlineServices;
using Epic.OnlineServices.AntiCheatCommon;
using UnityEngine;
using Client = Epic.OnlineServices.AntiCheatClient;
using Connect = Epic.OnlineServices.Connect;

namespace CS2Prototype.Network.EacSdk
{
    internal sealed partial class MirageEosProvider
    {
        private bool _peerMode;
        private ulong _peerSendId, _peerAuthId, _peerActionId;
        private readonly Dictionary<IntPtr, Peer> _clientPeers = new Dictionary<IntPtr, Peer>();
        private readonly Dictionary<string, IntPtr> _clientHandles = new Dictionary<string, IntPtr>(StringComparer.Ordinal);
        internal event Action<string, byte[]> PeerMessage;
        internal event Action<string, bool> PeerVerified;

        private bool BindPeerNotifications()
        {
            // Idempotent: drop any previous registrations first so a re-bind
            // without Stop cannot leak ids or duplicate every callback.
            RemovePeerNotifyRegistrations();
            var send = new Client.AddNotifyMessageToPeerOptions();
            _peerSendId = _client.AddNotifyMessageToPeer(ref send, null, (ref OnMessageToClientCallbackInfo message) =>
            {
                if (ClientReady && _clientPeers.TryGetValue(message.ClientHandle, out var peer)
                    && TryCopyMessage(message.MessageData, Client.AntiCheatClientInterface.ONMESSAGETOPEERCALLBACK_MAX_MESSAGE_SIZE, out var payload))
                    PeerMessage?.Invoke(peer.ConnectionId, payload);
            });
            var auth = new Client.AddNotifyPeerAuthStatusChangedOptions();
            _peerAuthId = _client.AddNotifyPeerAuthStatusChanged(ref auth, null, (ref OnClientAuthStatusChangedCallbackInfo message) =>
            {
                if (!ClientReady || !_clientPeers.TryGetValue(message.ClientHandle, out var peer)) return;
                if (message.ClientAuthStatus == AntiCheatCommonClientAuthStatus.RemoteAuthComplete)
                {
                    if (!peer.Verified)
                    {
                        peer.Verified = true;
                        PeerVerified?.Invoke(peer.ConnectionId, true);
                    }
                }
                else if (peer.Verified || message.ClientAuthStatus == AntiCheatCommonClientAuthStatus.Invalid)
                    RejectRelayPeer(peer.ConnectionId);
            });
            var action = new Client.AddNotifyPeerActionRequiredOptions();
            _peerActionId = _client.AddNotifyPeerActionRequired(ref action, null, (ref OnClientActionRequiredCallbackInfo message) =>
            {
                if (ClientReady && message.ClientAction == AntiCheatCommonClientAction.RemovePlayer
                    && _clientPeers.TryGetValue(message.ClientHandle, out var peer))
                    RejectRelayPeer(peer.ConnectionId);
            });
            return _peerSendId != 0 && _peerAuthId != 0 && _peerActionId != 0;
        }

        internal bool RegisterRelayPeer(string connectionId, string productUserId, string token)
        {
            if (!ClientReady || !_peerMode || string.IsNullOrEmpty(connectionId)
                || !ValidProductId(productUserId) || !ValidToken(token)
                || SameId(productUserId, ClientProductUserId) || _clientPeers.Count >= MaxPendingPeers
                || _clientHandles.ContainsKey(connectionId))
                return false;

            foreach (var known in _clientPeers.Values)
                if (SameId(known.ProductUserId, productUserId)) return false;

            var user = ProductUserId.FromString(productUserId);
            if (user == null || !user.IsValid()) return false;
            var handle = new IntPtr(++_nextHandle);
            var pending = new Peer { ConnectionId = connectionId, ProductUserId = productUserId, Handle = handle, PendingSince = Time.realtimeSinceStartupAsDouble };
            _clientHandles.Add(connectionId, handle);
            _clientPeers.Add(handle, pending);
            var options = new Connect.VerifyIdTokenOptions
            {
                IdToken = new Connect.IdToken { ProductUserId = user, JsonWebToken = token }
            };
            _connect.VerifyIdToken(ref options, null, (ref Connect.VerifyIdTokenCallbackInfo data) =>
            {
                if (!ClientReady || !_peerMode || !_clientPeers.ContainsKey(handle)) return;
                if (data.ResultCode != Result.Success || !data.IsAccountInfoPresent || data.AccountIdType != ExternalAccountType.Epic
                    || !SameId(data.ProductUserId?.ToString(), pending.ProductUserId)
                    || !SameId(data.ProductId, _configuration.productId)
                    || !SameId(data.SandboxId, _configuration.sandboxId)
                    || !SameId(data.DeploymentId, _configuration.deploymentId)
                    || !SameId(data.ClientId, _configuration.clientId))
                {
                    RejectRelayPeer(connectionId);
                    return;
                }
                var registration = new Client.RegisterPeerOptions
                {
                    PeerHandle = handle,
                    PeerProductUserId = data.ProductUserId,
                    ClientType = AntiCheatCommonClientType.ProtectedClient,
                    ClientPlatform = AntiCheatCommonClientPlatform.Windows,
                    AuthenticationTimeout = RegisterTimeoutSeconds
                };
                if (_client.RegisterPeer(ref registration) != Result.Success)
                {
                    RejectRelayPeer(connectionId);
                    return;
                }
                pending.Registered = true;
                // New pending phase (peer remote auth); Update sweeps it if stuck.
                pending.PendingSince = Time.realtimeSinceStartupAsDouble;
                foreach (var payload in pending.Buffered)
                {
                    if (!_clientPeers.ContainsKey(handle) || !SubmitPeerPayload(handle, payload)) return;
                }
                pending.Buffered.Clear();
            });
            return true;
        }

        internal bool ReceiveRelayPeer(string connectionId, byte[] data)
        {
            if (!ClientReady || !_peerMode || string.IsNullOrEmpty(connectionId)
                || !ValidMessage(data, Client.AntiCheatClientInterface.ONMESSAGETOPEERCALLBACK_MAX_MESSAGE_SIZE)
                || !_clientHandles.TryGetValue(connectionId, out var handle)
                || !_clientPeers.TryGetValue(handle, out var peer))
                return false;
            if (peer.Registered) return SubmitPeerPayload(handle, data);
            if (peer.Buffered.Count >= MaxBufferedMessages)
            {
                // Reject only an expired pending verification; a merely slow one
                // drops the excess message instead of losing the whole peer.
                if (Time.realtimeSinceStartupAsDouble - peer.PendingSince >= VerifyIdTokenTimeoutSeconds)
                    RejectRelayPeer(connectionId);
                return false;
            }
            peer.Buffered.Add((byte[])data.Clone());
            return true;
        }

        private bool SubmitPeerPayload(IntPtr handle, byte[] data)
        {
            var options = new Client.ReceiveMessageFromPeerOptions { PeerHandle = handle, Data = new ArraySegment<byte>(data) };
            if (_client.ReceiveMessageFromPeer(ref options) == Result.Success) return true;
            if (_clientPeers.TryGetValue(handle, out var peer)) RejectRelayPeer(peer.ConnectionId);
            return false;
        }

        private void RejectRelayPeer(string connectionId)
        {
            // Removal is the single notification point (see RemoveRelayPeer):
            // verified peers get PeerVerified(false) exactly once, never-verified
            // or unknown peers get no spurious false.
            RemoveRelayPeer(connectionId);
        }

        internal void RemoveRelayPeer(string connectionId)
        {
            if (string.IsNullOrEmpty(connectionId) || !_clientHandles.TryGetValue(connectionId, out var handle)) return;
            _clientHandles.Remove(connectionId);
            if (!_clientPeers.TryGetValue(handle, out var peer)) return;
            _clientPeers.Remove(handle);
            bool wasVerified = peer.Verified;
            if (peer.Registered)
            {
                var options = new Client.UnregisterPeerOptions { PeerHandle = handle };
                _client.UnregisterPeer(ref options);
            }
            if (wasVerified) PeerVerified?.Invoke(connectionId, false);
        }

        private void ClearClientPeers(bool active)
        {
            var verified = new List<string>();
            foreach (var peer in _clientPeers.Values)
                if (peer.Verified) verified.Add(peer.ConnectionId);

            if (active)
                foreach (var entry in new List<KeyValuePair<IntPtr, Peer>>(_clientPeers))
                    if (entry.Value.Registered)
                    {
                        var options = new Client.UnregisterPeerOptions { PeerHandle = entry.Key };
                        _client.UnregisterPeer(ref options);
                    }
            _clientPeers.Clear();
            _clientHandles.Clear();
            RemovePeerNotifyRegistrations();
            foreach (string connectionId in verified) PeerVerified?.Invoke(connectionId, false);
        }

        private void RemovePeerNotifyRegistrations()
        {
            if (_client == null)
            {
                _peerSendId = _peerAuthId = _peerActionId = 0;
                return;
            }
            if (_peerSendId != 0) _client.RemoveNotifyMessageToPeer(_peerSendId);
            if (_peerAuthId != 0) _client.RemoveNotifyPeerAuthStatusChanged(_peerAuthId);
            if (_peerActionId != 0) _client.RemoveNotifyPeerActionRequired(_peerActionId);
            _peerSendId = _peerAuthId = _peerActionId = 0;
        }

        // Expires pending peers (server VerifyIdToken/remote-auth and client
        // relay VerifyIdToken/peer-auth) whose callback never completed, freeing
        // their slots/keys. Never-verified peers expire silently; a peer that was
        // verified cannot be pending, so no verified notification is owed here.
        private void SweepExpiredPeers()
        {
            double now = Time.realtimeSinceStartupAsDouble;

            if (_byConnection.Count > 0)
            {
                var expired = new List<string>();
                foreach (var peer in _byConnection.Values)
                    if (!peer.Verified && peer.PendingSince > 0 &&
                        now - peer.PendingSince >= VerifyIdTokenTimeoutSeconds)
                        expired.Add(peer.ConnectionId);
                foreach (string connectionId in expired) UnregisterPeer(connectionId);
            }

            if (_clientPeers.Count > 0)
            {
                var expired = new List<string>();
                foreach (var peer in _clientPeers.Values)
                    if (!peer.Verified && peer.PendingSince > 0 &&
                        now - peer.PendingSince >= VerifyIdTokenTimeoutSeconds)
                        expired.Add(peer.ConnectionId);
                foreach (string connectionId in expired) RemoveRelayPeer(connectionId);
            }
        }
    }
}
#endif
