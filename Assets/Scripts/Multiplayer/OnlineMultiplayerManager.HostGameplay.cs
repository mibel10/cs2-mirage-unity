using System;
using System.Globalization;
using System.Net;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        private bool _relayGameplayPeerCapable;
        private int _hostGameplayReportId, _lastGameplayReportId;
        internal int HostGameplayGeneration => _sessionGeneration;
        public bool SupportsHostGameplaySync => _matchRelay?.IsJoined == true && IsOnlineActive &&
            (_sessionPool == MirageMatchPool.Protected ? _relayGameplayPeerCapable : _matchRelay.IsOpenMatchBridge);

        private void ResetHostGameplaySync()
        {
            _relayGameplayPeerCapable = false;
            _hostGameplayReportId = _lastGameplayReportId = 0;
            ResetSmokeShots();
        }

        // Open sessions are isolated by a Unity Relay channel. Protected sessions also require the
        // native EAC admission handshake; capability negotiation never substitutes for it.
        private bool ReadHostGameplayPacket(IPEndPoint sender, string[] p, string command)
        {
            if (command == "SYNC_CAPS")
            {
                if (_matchRelay?.IsJoined == true && sender.Equals(RelayRemoteEndpoint) &&
                    !IsJoined && p.Length == 2 && p[1] == "1")
                    _relayGameplayPeerCapable = true;
                return true;
            }
            if (ReadSmokeShotPacket(sender, p, command)) return true;
            if (command != "UTIL_REQ" && command != "UTIL_FX" && command != "UTIL_IMPACT" &&
                command != "UTIL_LAUNCH" && command != "ARENA_STATE" && command != "HP_APPLIED") return false;
            if (!SupportsHostGameplaySync ||
                (_sessionPool == MirageMatchPool.Protected ? !sender.Equals(RelayRemoteEndpoint) :
                    (IsHost ? GetPeerIdByEndpoint(sender) <= 1 : !sender.Equals(_hostEndPoint))))
                return true;
            if (command == "ARENA_STATE")
            {
                if (!IsHost && IsClient && sender.Equals(_hostEndPoint))
                    MirageArenaMechanism.ReadSnapshot(this,p);
                return true;
            }
            if (!Int(p,1,0,100,out int round)) return true;
            switch (command)
            {
                case "UTIL_REQ":
                    if (IsHost && p.Length == 8 && GetPeerIdByEndpoint(sender) is int peer && peer > 1 &&
                        _roomRate.TryConsume(peer.ToString(CultureInfo.InvariantCulture), "util").Allowed &&
                        Int(p,2,1,int.MaxValue,out int request) && UtilType(p,3,out int type) &&
                        Int(p,4,0,2,out int strength) && Vec(p,5,1.001f,out var aim) &&
                        aim.sqrMagnitude >= .92f && aim.sqrMagnitude <= 1.02f)
                        GrenadeThrowController.ReceiveOnlineUtilityRequest(peer,round,request,type,strength,aim.normalized);
                    break;
                case "UTIL_FX":
                    if (!IsHost && p.Length == 7 && Int(p,2,1,int.MaxValue,out int fx) &&
                        UtilType(p,3,out int fxType) && Vec(p,4,1024,out var pos))
                        GrenadeThrowController.ReceiveOnlineUtilityEffect(round,fx,fxType,pos);
                    break;
                case "UTIL_IMPACT":
                    if (!IsHost && p.Length == 6 && Int(p,2,1,int.MaxValue,out int impact) &&
                        Int(p,3,1,int.MaxValue,out int owner) && Int(p,4,0,2,out int mode) &&
                        Number(p,5,0,99,out float amount) && amount > 0)
                        GrenadeThrowController.ReceiveOnlineUtilityImpact(round,impact,owner,mode,amount);
                    break;
                case "UTIL_LAUNCH":
                    if (!IsHost && p.Length == 11 && Int(p,2,1,int.MaxValue,out int launch) &&
                        Int(p,3,1,int.MaxValue,out int launchOwner) && UtilType(p,4,out int launchType) &&
                        Vec(p,5,1024,out var origin) && Vec(p,8,160,out var velocity))
                        GrenadeThrowController.ReceiveOnlineUtilityLaunch(round,launch,launchOwner,launchType,origin,velocity);
                    break;
                case "HP_APPLIED":
                    if (!IsHost && p.Length == 4 && Int(p,2,1,int.MaxValue,out int id) &&
                        id > _lastGameplayReportId && Number(p,3,.01f,100f,out float health))
                    {
                        _lastGameplayReportId=id;
                        MirageOnlineDamageRecap.Report(health,round);
                    }
                    break;
            }
            return true;
        }

        public bool RequestOnlineUtility(int round,int request,int type,int strength,Vector3 aim)
        {
            if (!SupportsHostGameplaySync || IsHost || !IsClient || _hostEndPoint == null) return false;
            SendReliableToEndpoint(_hostEndPoint, FormattableString.Invariant(
                $"UTIL_REQ|{round}|{request}|{type}|{strength}|{aim.x:F4}|{aim.y:F4}|{aim.z:F4}"));
            return true;
        }

        public void BroadcastOnlineUtilityEffect(int round,int throwId,int type,Vector3 pos)
        {
            if (SupportsHostGameplaySync && IsHost)
                BroadcastReliableFromHost(FormattableString.Invariant($"UTIL_FX|{round}|{throwId}|{type}|{pos.x:F2}|{pos.y:F2}|{pos.z:F2}"));
        }

        public void SendOnlineUtilityImpact(int round,int throwId,int targetPeerId,int ownerPeerId,int mode,float amount)
        {
            if (SupportsHostGameplaySync && IsHost)
                SendHostGameplayToPeer(targetPeerId,FormattableString.Invariant($"UTIL_IMPACT|{round}|{throwId}|{ownerPeerId}|{mode}|{amount:F2}"));
        }

        public void BroadcastOnlineUtilityLaunch(int round,int throwId,int ownerPeerId,int type,Vector3 origin,Vector3 velocity)
        {
            if (SupportsHostGameplaySync && IsHost)
                BroadcastReliableFromHost(FormattableString.Invariant(
                    $"UTIL_LAUNCH|{round}|{throwId}|{ownerPeerId}|{type}|{origin.x:F2}|{origin.y:F2}|{origin.z:F2}|{velocity.x:F2}|{velocity.y:F2}|{velocity.z:F2}"));
        }

        internal void SendArenaSnapshot(string packet)
        {
            if (SupportsHostGameplaySync && IsHost) BroadcastUnreliableFromHost(packet);
        }

        internal void ReportHealthAppliedByHost(int peerId,float health)
        {
            if (!IsHost || !SupportsHostGameplaySync || peerId <= 1 || !(health >= .01f && health <= 100f)) return;
            var gm = FindFirstObjectByType<GameManager>();
            if (gm == null || !gm.IsOnlineMatch) return;
            SendHostGameplayToPeer(peerId,FormattableString.Invariant($"HP_APPLIED|{gm.RoundNumber}|{++_hostGameplayReportId}|{health:F2}"));
        }

        private void SendHostGameplayToPeer(int peerId,string packet)
        {
            IPEndPoint endpoint = null;
            lock (_netLock) if (_hostPeers.TryGetValue(peerId,out PeerInfo peer)) endpoint = peer.endPoint;
            if (endpoint != null) SendReliableToEndpoint(endpoint,packet);
        }

        private static bool UtilType(string[] p,int i,out int type) =>
            Int(p,i,0,5,out type);

        private static bool Int(string[] p,int i,int min,int max,out int result)
        {
            result=0;
            return i < p.Length && p[i].Length <= 10 &&
                int.TryParse(p[i],NumberStyles.None,CultureInfo.InvariantCulture,out result) &&
                result >= min && result <= max;
        }

        internal static bool Number(string[] p,int i,float min,float max,out float value)
        {
            value=0;
            return i < p.Length && p[i].Length <= 16 &&
                float.TryParse(p[i],NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value) &&
                value >= min && value <= max;
        }

        private static bool Vec(string[] p,int i,float bound,out Vector3 v)
        {
            v=default;
            if (!Number(p,i,-bound,bound,out float x) || !Number(p,i+1,-bound,bound,out float y) ||
                !Number(p,i+2,-bound,bound,out float z)) return false;
            v=new Vector3(x,y,z);
            return true;
        }
    }
}
