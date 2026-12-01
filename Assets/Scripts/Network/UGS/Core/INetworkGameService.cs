using System;
using System.Collections.Generic;
using UnityEngine;
using CS2Prototype.Audio;
using CS2Prototype.Multiplayer;

namespace CS2Prototype.Network.UGS.Core
{
    /// <summary>
    /// Abstraction over the network backend used by GameManager.
    /// Implementations can wrap the legacy OnlineMultiplayerManager or a UGS-based service.
    /// </summary>
    public interface INetworkGameService
    {
        // Connection / session state
        bool IsOnlineActive { get; }
        bool IsHost { get; }
        bool IsClient { get; }
        bool IsJoined { get; }
        bool IsConnecting { get; }
        int LocalPeerId { get; }
        string LocalPlayerName { get; }
        string LocalTeam { get; }
        string CurrentMapId { get; set; }
        string RoomCode { get; }
        string InviteCode { get; }
        string StatusMessage { get; }

        int LocalOnlineKills { get; }
        int LocalOnlineDeaths { get; }

        Dictionary<int, RemotePlayerAvatar> RemotePlayers { get; }

        // Connection lifecycle events
        event Action<string> OnHostReady;
        event Action OnClientJoined;
        event Action<string> OnConnectionFailed;
        event Action<string> OnStatusChanged;
        event Action<int, string, string> OnPeerJoined;
        event Action<int> OnPeerLeft;

        // Round / match events
        event Action<int, int, int, float, float, int, bool> OnRoundStartReceived;
        event Action<int, int, int, float, bool, bool, int, bool, Vector3, string, float> OnRoundSyncReceived;
        event Action<bool, int, int, string> OnRoundEndReceived;

        // Bomb / objective events
        event Action<Vector3, string, int> OnBombPlantedReceived;
        event Action<int, string> OnBombDefuseRequested;
        event Action<Vector3> OnBombExplodedReceived;

        // Host / join / disconnect
        void StartHostAsync(string playerName, string team, string mapId = "mirage");
        void JoinByCodeAsync(string inviteCode, string playerName, string team);
        void Disconnect();

        // Gameplay / state send
        void SendHitToRemote(int targetPeerId, float damage, string weaponName, bool isHeadshot);
        void SendShootSound(Vector3 origin, SoundType soundType);

        // Round / objective messaging
        void BroadcastRoundStart(int roundNum, int ctScore, int tScore, float freezeSecs, float roundSecs, int bombCarrierPeerId, bool isWarmup);
        void SendRoundSyncToPeer(int targetPeerId, int roundNum, int ctScore, int tScore, float timeRem, bool isFreeze, bool isWarmup, int bombCarrierPeerId, bool bombPlanted, Vector3 bombPos, string bombSite, float bombTimeRem);
        void BroadcastRoundEnd(bool ctWon, int ctScore, int tScore, string bannerMsg);
        void SendBombPlanted(Vector3 pos, string siteName);
        void SendBombDefused();
        void BroadcastBombExploded(Vector3 pos);
    }
}
