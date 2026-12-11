using System;
using System.Collections.Generic;
using CS2Prototype.Core;

namespace CS2Prototype.Network.UGS.Matchmaking
{
    /// <summary>
    /// Identifies supported UGS matchmaking queues.
    /// </summary>
    public static class UgsQueueIds
    {
        public const string Premier5v5 = "premier-5v5";
        public const string Competitive5v5 = "competitive-5v5";
        public const string Wingman2v2 = "wingman-2v2";
        public const string Deathmatch = "deathmatch-backfill";
        public const string DeathmatchAlias = "deathmatch";
    }

    /// <summary>
    /// Describes how maps are selected for a queue.
    /// </summary>
    public enum UgsMapSelectionMode
    {
        CompetitivePool = 0,
        PremierPickBan = 1,
        WingmanPool = 2,
        DeathmatchRotation = 3
    }

    /// <summary>
    /// Immutable queue definition used by the matchmaking catalog.
    /// </summary>
    [Serializable]
    public sealed class UgsQueueDefinition
    {
        public UgsQueueDefinition(
            string queueId,
            string displayName,
            GameMode gameMode,
            int playersPerTeam,
            int maxPlayers,
            int minPlayersToStart,
            bool allowsBackfill,
            bool hasBomb,
            int activeBombsites,
            int roundsToWin,
            int roundTimeSeconds,
            bool overtimeEnabled,
            UgsMapSelectionMode mapSelectionMode,
            IReadOnlyList<string> mapPool)
        {
            if (string.IsNullOrWhiteSpace(queueId))
                throw new ArgumentException("Queue ID is required.", nameof(queueId));
            if (string.IsNullOrWhiteSpace(displayName))
                throw new ArgumentException("Display name is required.", nameof(displayName));
            if (playersPerTeam < 0)
                throw new ArgumentOutOfRangeException(nameof(playersPerTeam));
            if (maxPlayers <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxPlayers));
            if (minPlayersToStart <= 0 || minPlayersToStart > maxPlayers)
                throw new ArgumentOutOfRangeException(nameof(minPlayersToStart));
            if (activeBombsites < 0)
                throw new ArgumentOutOfRangeException(nameof(activeBombsites));
            if (roundsToWin < 0)
                throw new ArgumentOutOfRangeException(nameof(roundsToWin));
            if (roundTimeSeconds <= 0)
                throw new ArgumentOutOfRangeException(nameof(roundTimeSeconds));

            QueueId = queueId;
            DisplayName = displayName;
            GameMode = gameMode;
            PlayersPerTeam = playersPerTeam;
            MaxPlayers = maxPlayers;
            MinPlayersToStart = minPlayersToStart;
            AllowsBackfill = allowsBackfill;
            HasBomb = hasBomb;
            ActiveBombsites = activeBombsites;
            RoundsToWin = roundsToWin;
            RoundTimeSeconds = roundTimeSeconds;
            OvertimeEnabled = overtimeEnabled;
            MapSelectionMode = mapSelectionMode;
            MapPool = mapPool == null
                ? Array.Empty<string>()
                : Array.AsReadOnly(new List<string>(mapPool).ToArray());
        }

        /// <summary>Stable matchmaking queue identifier used by UGS/backend APIs.</summary>
        public string QueueId { get; }

        /// <summary>User-facing queue name.</summary>
        public string DisplayName { get; }

        /// <summary>Game mode associated with this queue.</summary>
        public GameMode GameMode { get; }

        /// <summary>Players per team; 0 for free-for-all/teamless modes.</summary>
        public int PlayersPerTeam { get; }

        /// <summary>Maximum total players allowed in the match.</summary>
        public int MaxPlayers { get; }

        /// <summary>Minimum connected players required before match start.</summary>
        public int MinPlayersToStart { get; }

        /// <summary>Whether matchmaking may fill open slots after the match starts.</summary>
        public bool AllowsBackfill { get; }

        /// <summary>Whether bomb objective rules are active.</summary>
        public bool HasBomb { get; }

        /// <summary>Number of active bombsites used by the mode.</summary>
        public int ActiveBombsites { get; }

        /// <summary>Rounds required to win; 0 for score/time-based modes.</summary>
        public int RoundsToWin { get; }

        /// <summary>Round or session time limit in seconds.</summary>
        public int RoundTimeSeconds { get; }

        /// <summary>Whether overtime is enabled when applicable.</summary>
        public bool OvertimeEnabled { get; }

        /// <summary>Map selection strategy for this queue.</summary>
        public UgsMapSelectionMode MapSelectionMode { get; }

        /// <summary>Allowed map pool for this queue.</summary>
        public IReadOnlyList<string> MapPool { get; }

        /// <summary>True when the queue uses team-vs-team composition.</summary>
        public bool IsTeamBased => PlayersPerTeam > 0;

        public override string ToString()
        {
            return $"{DisplayName} ({QueueId}, {MaxPlayers} players, backfill={AllowsBackfill})";
        }
    }

    /// <summary>
    /// Catalog of supported matchmaking queues and their mode/map rules.
    /// </summary>
    public static class UgsQueueCatalog
    {
        private static readonly string[] CompetitiveMapPool =
        {
            "de_dust2",
            "de_mirage",
            "de_inferno",
            "de_nuke",
            "de_overpass",
            "de_ancient",
            "de_anubis"
        };

        private static readonly string[] WingmanMapPool =
        {
            "de_inferno_wingman",
            "de_overpass_wingman",
            "de_nuke_wingman",
            "de_vertigo_wingman"
        };

        private static readonly string[] DeathmatchMapPool =
        {
            "de_dust2",
            "de_mirage",
            "de_inferno",
            "de_nuke",
            "de_overpass",
            "de_ancient",
            "de_anubis"
        };

        public static readonly UgsQueueDefinition Premier5v5 = new UgsQueueDefinition(
            queueId: UgsQueueIds.Premier5v5,
            displayName: "Premier 5v5",
            gameMode: GameMode.Premier,
            playersPerTeam: 5,
            maxPlayers: 10,
            minPlayersToStart: 10,
            allowsBackfill: false,
            hasBomb: true,
            activeBombsites: 2,
            roundsToWin: 13,
            roundTimeSeconds: 115,
            overtimeEnabled: true,
            mapSelectionMode: UgsMapSelectionMode.PremierPickBan,
            mapPool: CompetitiveMapPool);

        public static readonly UgsQueueDefinition Competitive5v5 = new UgsQueueDefinition(
            queueId: UgsQueueIds.Competitive5v5,
            displayName: "Competitive 5v5",
            gameMode: GameMode.Competitive,
            playersPerTeam: 5,
            maxPlayers: 10,
            minPlayersToStart: 10,
            allowsBackfill: false,
            hasBomb: true,
            activeBombsites: 2,
            roundsToWin: 13,
            roundTimeSeconds: 115,
            overtimeEnabled: true,
            mapSelectionMode: UgsMapSelectionMode.CompetitivePool,
            mapPool: CompetitiveMapPool);

        public static readonly UgsQueueDefinition Wingman2v2 = new UgsQueueDefinition(
            queueId: UgsQueueIds.Wingman2v2,
            displayName: "Wingman 2v2",
            gameMode: GameMode.Wingman,
            playersPerTeam: 2,
            maxPlayers: 4,
            minPlayersToStart: 4,
            allowsBackfill: false,
            hasBomb: true,
            activeBombsites: 1,
            roundsToWin: 9,
            roundTimeSeconds: 90,
            overtimeEnabled: true,
            mapSelectionMode: UgsMapSelectionMode.WingmanPool,
            mapPool: WingmanMapPool);

        public static readonly UgsQueueDefinition Deathmatch = new UgsQueueDefinition(
            queueId: UgsQueueIds.Deathmatch,
            displayName: "Deathmatch",
            gameMode: GameMode.Deathmatch,
            playersPerTeam: 0,
            maxPlayers: 10,
            minPlayersToStart: 1,
            allowsBackfill: true,
            hasBomb: false,
            activeBombsites: 0,
            roundsToWin: 0,
            roundTimeSeconds: 600,
            overtimeEnabled: false,
            mapSelectionMode: UgsMapSelectionMode.DeathmatchRotation,
            mapPool: DeathmatchMapPool);

        private static readonly UgsQueueDefinition[] AllQueues =
        {
            Premier5v5,
            Competitive5v5,
            Wingman2v2,
            Deathmatch
        };

        private static readonly Dictionary<string, UgsQueueDefinition> QueuesById =
            CreateQueueLookup(AllQueues);

        /// <summary>All queue definitions in catalog order.</summary>
        public static IReadOnlyList<UgsQueueDefinition> All => AllQueues;

        /// <summary>Returns true when the queue ID exists in the catalog.</summary>
        public static bool Contains(string queueId)
        {
            return !string.IsNullOrWhiteSpace(queueId) && QueuesById.ContainsKey(queueId.Trim());
        }

        /// <summary>Gets a queue definition by ID.</summary>
        public static bool TryGet(string queueId, out UgsQueueDefinition definition)
        {
            if (string.IsNullOrWhiteSpace(queueId))
            {
                definition = null;
                return false;
            }

            return QueuesById.TryGetValue(queueId.Trim(), out definition);
        }

        /// <summary>Gets a queue definition by ID or throws when unknown.</summary>
        public static UgsQueueDefinition GetRequired(string queueId)
        {
            if (TryGet(queueId, out UgsQueueDefinition definition))
            {
                return definition;
            }

            throw new KeyNotFoundException($"Unknown UGS matchmaking queue '{queueId}'.");
        }

        private static Dictionary<string, UgsQueueDefinition> CreateQueueLookup(IEnumerable<UgsQueueDefinition> queues)
        {
            var lookup = new Dictionary<string, UgsQueueDefinition>(StringComparer.OrdinalIgnoreCase);
            foreach (UgsQueueDefinition queue in queues)
            {
                if (queue == null || string.IsNullOrWhiteSpace(queue.QueueId))
                {
                    continue;
                }

                lookup[queue.QueueId] = queue;
            }

            // Backward-compatible alias
            if (lookup.TryGetValue(UgsQueueIds.Deathmatch, out var dm))
            {
                lookup[UgsQueueIds.DeathmatchAlias] = dm;
            }

            return lookup;
        }
    }
}
