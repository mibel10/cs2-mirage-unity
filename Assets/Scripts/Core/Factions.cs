namespace CS2Prototype.Core
{
    public enum Faction
    {
        Vanguard = 0,
        Insurgency = 1
    }

    public enum TeamSide
    {
        CounterTerrorists = 0,
        Terrorists = 1
    }

    public static class FactionInfo
    {
        public static string GetDisplayName(Faction f) => f == Faction.Vanguard ? "Vanguard" : "Insurgency";
        public static TeamSide GetSide(Faction f) => f == Faction.Vanguard ? TeamSide.CounterTerrorists : TeamSide.Terrorists;
    }

    public class Subunit
    {
        public string name;
        public Faction faction;
        public string theme;
    }
}