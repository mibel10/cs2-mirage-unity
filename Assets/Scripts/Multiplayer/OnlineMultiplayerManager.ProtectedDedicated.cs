using CS2Prototype.Core;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        /// <summary>Explicit dedicated protected entry. It never accepts an open/Relay code or falls back.</summary>
        public void JoinProtectedDedicated(string playerName, string team, string mapId)
        {
            if (MirageMatchPoolSelection.Current != MirageMatchPool.Protected || IsConnecting || IsOnlineActive || IsDedicatedServer)
                return;
            Disconnect();
            _sessionPool = MirageMatchPool.Protected;
            if (!StartProtectedSession(false)) return;
            LocalPlayerName = string.IsNullOrWhiteSpace(playerName) ? "Jogador" : Sanitize(playerName.Trim());
            if (LocalPlayerName.Length > 48) LocalPlayerName = LocalPlayerName.Substring(0, 48);
            LocalTeam = team == "T" ? "T" : "CT";
            CurrentMapId = RoomRules.ValidMapId(mapId) ? mapId : "mirage";
            RoomCode = "EAC";
            IsClient = false; IsHost = false; IsJoined = false; IsConnecting = true;
            _running = true; Telemetry.Reset(); _eacDeadline = NowMs() + EacClientStartupTimeoutMs;
        }
    }
}
