using UnityEngine;

namespace CS2Prototype.Core
{
    public static class EconomyManager
    {
        public const int MoneyCap = 16000;
        public const int BodyArmorPrice = 650;
        public const int HelmetPrice = 350;
        public const int HelmetUpgradePrice = 1000;

        public static int ClampMoney(int money) => Mathf.Clamp(money, 0, MoneyCap);

        public static int RewardKill(string weaponName, bool isHeadshot)
        {
            if (weaponName == "Knife") return 1500;
            if (weaponName == "AWP") return 100;
            return 300;
        }

        public static int RewardBombPlant() => 300;
        public static int RewardBombDefuse() => 300;
        public static int RewardRoundWin() => 3250;
    }

    public class LossBonusTracker
    {
        private int _consecutiveLosses = 0;
        private static readonly int[] BonusTable = { 1400, 1900, 2400, 2900, 3400 };

        public int ConsecutiveLosses => _consecutiveLosses;

        public void RecordLoss() => _consecutiveLosses = Mathf.Min(_consecutiveLosses + 1, BonusTable.Length - 1);
        public void RecordWin() => _consecutiveLosses = Mathf.Max(0, _consecutiveLosses - 1);

        public int GetBonus()
        {
            int idx = Mathf.Clamp(_consecutiveLosses - 1, 0, BonusTable.Length - 1);
            if (_consecutiveLosses <= 0) return 1400;
            return BonusTable[idx];
        }

        public void Reset() => _consecutiveLosses = 0;
    }
}