using System.Security.Cryptography;
using System.Text;
using CS2Prototype.Core;

namespace CS2Prototype.Network.UGS.Vivox
{
    /// <summary>
    /// Defines Vivox channel naming conventions and policy helpers for team and shared communication.
    /// The parameterless names below are legacy global names without a room/match scope:
    /// different matches in the same Vivox environment would share them. Prefer the
    /// room-scoped overloads, which hash the room like the Coordinator's voice channel.
    /// Invalid/unknown factions or sides return <see cref="string.Empty"/> (no channel),
    /// never the shared channel by default.
    /// </summary>
    public static class VivoxChannelPolicy
    {
        /// <summary>
        /// Naming convention prefix for team channels.
        /// </summary>
        public const string TeamChannelPrefix = "team-";

        /// <summary>
        /// Naming convention prefix for shared/global channels.
        /// </summary>
        public const string SharedChannelPrefix = "shared-";

        /// <summary>
        /// Team channel name for Vanguard (CT-side faction).
        /// </summary>
        public const string TeamVanguardChannelName = "team-vanguard";

        /// <summary>
        /// Team channel name for Insurgency (T-side faction).
        /// </summary>
        public const string TeamInsurgencyChannelName = "team-insurgency";

        /// <summary>
        /// Shared channel name used during halftime, endgame, and deathmatch contexts.
        /// </summary>
        public const string SharedHalftimeEndgameDeathmatchChannelName = "shared-match";

        /// <summary>
        /// Backward-compatible alias for the shared halftime/endgame/deathmatch channel.
        /// </summary>
        public const string SharedChannelName = SharedHalftimeEndgameDeathmatchChannelName;

        /// <summary>
        /// Gets the team channel name for the specified faction.
        /// </summary>
        /// <param name="faction">The player's faction.</param>
        /// <returns>The team channel name following naming conventions.</returns>
        public static string GetTeamChannelName(Faction faction)
        {
            switch (faction)
            {
                case Faction.Vanguard:
                    return TeamVanguardChannelName;
                case Faction.Insurgency:
                    return TeamInsurgencyChannelName;
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// Room-scoped team channel name following the Coordinator/VivoxTextChatService
        /// convention: <c>mirage_open_&lt;hash24&gt;_(t|ct)</c>. Returns empty for a blank
        /// room or unknown faction.
        /// </summary>
        public static string GetTeamChannelName(Faction faction, string roomId)
        {
            string suffix;
            switch (faction)
            {
                case Faction.Vanguard:
                    suffix = "ct";
                    break;
                case Faction.Insurgency:
                    suffix = "t";
                    break;
                default:
                    return string.Empty;
            }

            return BuildRoomChannelName(roomId, suffix);
        }

        /// <summary>
        /// Room-scoped team channel name for a side. Returns empty for an unknown side
        /// or blank room (never the shared channel).
        /// </summary>
        public static string GetTeamChannelName(TeamSide side, string roomId)
        {
            string suffix;
            switch (side)
            {
                case TeamSide.CounterTerrorists:
                    suffix = "ct";
                    break;
                case TeamSide.Terrorists:
                    suffix = "t";
                    break;
                default:
                    return string.Empty;
            }

            return BuildRoomChannelName(roomId, suffix);
        }

        private static string BuildRoomChannelName(string roomId, string suffix)
        {
            if (string.IsNullOrWhiteSpace(roomId) || string.IsNullOrWhiteSpace(suffix))
                return string.Empty;

            using var sha = SHA256.Create();
            string hash = System.BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(roomId.Trim().ToUpperInvariant()))).Replace("-", "");
            return $"mirage_open_{hash.Substring(0, 24)}_{suffix.Trim().ToLowerInvariant()}";
        }

        /// <summary>
        /// Gets the team channel name for the specified team side.
        /// </summary>
        /// <param name="side">The team side.</param>
        /// <returns>The team channel name following naming conventions.</returns>
        public static string GetTeamChannelName(TeamSide side)
        {
            switch (side)
            {
                case TeamSide.CounterTerrorists:
                    return TeamVanguardChannelName;
                case TeamSide.Terrorists:
                    return TeamInsurgencyChannelName;
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// Returns true when communication should use the shared channel for the given game mode context.
        /// Deathmatch always uses shared communication.
        /// </summary>
        /// <param name="isDeathmatch">True when the current game mode is Deathmatch.</param>
        /// <returns>True if shared channel should be used.</returns>
        public static bool ShouldUseSharedChannel(bool isDeathmatch)
        {
            return isDeathmatch;
        }

        /// <summary>
        /// Returns true when communication should use the shared channel for the given match phase.
        /// Halftime and endgame (match over) use shared communication.
        /// </summary>
        /// <param name="phase">Current match phase.</param>
        /// <returns>True if shared channel should be used.</returns>
        public static bool ShouldUseSharedChannel(MatchPhase phase)
        {
            switch (phase)
            {
                case MatchPhase.Halftime:
                case MatchPhase.MatchEnd:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Gets the shared channel name used for halftime, endgame, or deathmatch communication.
        /// </summary>
        /// <returns>The shared channel name.</returns>
        public static string GetSharedChannelName()
        {
            return SharedChannelName;
        }

        /// <summary>
        /// Room-scoped shared channel name (<c>mirage_open_&lt;hash24&gt;_all</c>), matching
        /// the /all naming used by the text service. Returns empty for a blank room.
        /// </summary>
        public static string GetSharedChannelName(string roomId)
        {
            return BuildRoomChannelName(roomId, "all");
        }
    }
}
