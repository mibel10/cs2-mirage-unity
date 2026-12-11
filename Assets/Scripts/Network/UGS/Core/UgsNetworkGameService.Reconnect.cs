using System;
#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
using UnityEngine;
#endif

namespace CS2Prototype.Network.UGS.Core
{
    public partial class UgsNetworkGameService
    {
        private string _expectedRelayProductUser, _claimedRelayProductUser;
        private bool _retryableRelayDisconnect;
        internal string VerifiedRelayProductUser { get; private set; }
        internal event Action ProtectedGuestSuspended;
        internal event Action ProtectedTransportInterrupted;

        // Called only from the native-verified callback; an unverified HELLO does not qualify.
        private bool AcceptRevalidatedPeer()
        {
            if (string.IsNullOrEmpty(_claimedRelayProductUser)) return false;
            if (_expectedRelayProductUser != null &&
                !string.Equals(_expectedRelayProductUser, _claimedRelayProductUser, StringComparison.Ordinal))
                return false;
            VerifiedRelayProductUser = _claimedRelayProductUser;
            return true;
        }

        private bool TrySuspendProtectedGuest(ulong id)
        {
#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
            if (!IsHost || _eacRemote != id || _relayEac?.ClientReady != true || _relayEac.ClientFailureMessage != null)
                return false;
            if (_expectedRelayProductUser != null)
            {
                // Another interrupted candidate must not extend or replace the existing reservation.
                ResetProtectedRemote(id);
                return true;
            }
            if (!IsJoined || _eacFailure != null || string.IsNullOrEmpty(VerifiedRelayProductUser)) return false;
            _expectedRelayProductUser = VerifiedRelayProductUser;
            // Keep the host's Unity Relay allocation and its local EOS session alive.
            ResetProtectedRemote(id);
            SafeInvoke(() => ProtectedGuestSuspended?.Invoke(), "ProtectedGuestSuspended");
            return true;
#else
            return false;
#endif
        }

        private bool TryRejectProtectedRejoinCandidate()
        {
#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
            if (!IsHost || _expectedRelayProductUser == null || !_eacRemote.HasValue ||
                _relayEac?.ClientReady != true || _relayEac.ClientFailureMessage != null) return false;
            ulong remote = _eacRemote.Value;
            ResetProtectedRemote(remote);
            networkManager.DisconnectClient(remote);
            SetStatus("Novo candidato recusado. Aguardando a conta protegida original.");
            return true;
#else
            return false;
#endif
        }

        internal void CompleteHostRejoinReservation(bool admitted)
        {
#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
            if (!admitted && _expectedRelayProductUser != null && _eacRemote.HasValue)
            {
                ulong remote = _eacRemote.Value;
                ResetProtectedRemote(remote);
                networkManager.DisconnectClient(remote);
            }
            _expectedRelayProductUser = null;
#endif
        }

#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
        private void ResetProtectedRemote(ulong remote)
        {
            // Clear before unregistering so late callbacks cannot promote this NGO connection.
            _eacRemote = null;
            IsJoined = false;
            _eacHello = _eacVerified = _eacRemoteReady = _eacMapReceived = false;
            _eacDeadline = 0;
            _eacFailure = _pendingProtectedHello = null;
            _pendingProtectedCapability=false;
            VerifiedRelayProductUser = _claimedRelayProductUser = null;
            if (_clientIdToPeerId.TryGetValue(remote, out int peer))
            {
                _clientIdToPeerId.Remove(remote);
                _peerIdToClientId.Remove(peer);
                _remotePlayers.Remove(peer);
            }
            _relayEac?.RemoveRelayPeer(EacConnectionKey);
        }
#endif

        private bool IsHealthyProtectedTransportLoss()
        {
#if MIRAGE_EOS_EAC && UNITY_STANDALONE_WIN
            return !IsHost && IsJoined && _eacFailure == null &&
                _relayEac?.ClientReady == true && _relayEac.ClientFailureMessage == null;
#else
            return false;
#endif
        }

        private void ClearProtectionReconnectState()
        {
            VerifiedRelayProductUser = _expectedRelayProductUser = _claimedRelayProductUser = null;
            _retryableRelayDisconnect = false;
        }
    }
}
