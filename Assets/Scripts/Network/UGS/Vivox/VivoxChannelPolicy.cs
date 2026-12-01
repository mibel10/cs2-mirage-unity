using CS2Prototype.Core;

namespace CS2Prototype.Network.UGS.Vivox
{
    /// <summary>
    /// Defines Vivox channel naming conventions and policy helpers for team and shared communication.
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
                    return TeamChannelPrefix + faction.ToString().ToLowerInvariant();
            }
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
                    return SharedChannelName;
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
                case MatchPhase.RoundEnd:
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
    }
}
