namespace CS2Prototype.Core
{
    public enum GameMode
    {
        Competitive = 0,
        Premier = 1,
        Wingman = 2,
        Deathmatch = 3,
        Casual = 4,
        // Offline practice scenario only (see GameManager.TryStartRetakes): it never
        // goes through StartMatch/StartRound, so this preset is declarative data.
        Retakes = 5,
        ArmsRace = 6
    }

    public class GameModeRules
    {
        public GameMode mode = GameMode.Competitive;
        public int playersPerTeam = 5;
        public int roundsToWin = 13;
        public int roundTimeSeconds = 115;
        public bool hasBomb = true;
        public int activeBombsites = 2;
        public bool overtime = true;

        public static GameModeRules ForMode(GameMode mode)
        {
            var r = new GameModeRules { mode = mode };
            switch (mode)
            {
                case GameMode.Competitive:
                    r.playersPerTeam = 5; r.roundsToWin = 13; r.activeBombsites = 2; break;
                case GameMode.Premier:
                    r.playersPerTeam = 5; r.roundsToWin = 13; r.activeBombsites = 2; break;
                case GameMode.Wingman:
                    r.playersPerTeam = 2; r.roundsToWin = 9; r.activeBombsites = 1; r.roundTimeSeconds = 90; break;
                case GameMode.Casual:
                    r.playersPerTeam = 5; r.roundsToWin = 9; r.activeBombsites = 2; break;
                case GameMode.Deathmatch:
                    r.playersPerTeam = 0; r.roundsToWin = 0; r.hasBomb = false; r.overtime = false; r.activeBombsites = 0; r.roundTimeSeconds = 600; break;
                case GameMode.Retakes:
                    // CT side = player + 1 allied bot, vs a configurable T count (default 3).
                    // Endless instant retries: no match score, the scenario keeps its own tally.
                    r.playersPerTeam = 2; r.roundsToWin = 0; r.activeBombsites = 1; r.roundTimeSeconds = 40; r.overtime = false; break;
                case GameMode.ArmsRace:
                    // Fast weapon-progression mode using existing weapon catalog.
                    r.playersPerTeam = 0; r.roundsToWin = 0; r.hasBomb = false; r.overtime = false; r.activeBombsites = 0; r.roundTimeSeconds = 600; break;
            }
            return r;
        }
    }

    public class MapVeto
    {
        private readonly System.Collections.Generic.List<string> _maps = new System.Collections.Generic.List<string>();
        private int _index = 0;
        public void AddMap(string map)
        {
            if (string.IsNullOrWhiteSpace(map) || _maps.Contains(map)) return;
            _maps.Add(map);
        }
        public string VetoNext(string team)
        {
            if (_index >= _maps.Count) return null;
            string m = _maps[_index++];
            return m;
        }
        public System.Collections.Generic.List<string> Remaining
        {
            get
            {
                var rest = new System.Collections.Generic.List<string>();
                for (int i = _index; i < _maps.Count; i++) rest.Add(_maps[i]);
                return rest;
            }
        }
    }
}