using UnityEngine;

namespace CS2Prototype.Combat
{
    public class ArmorSystem
    {
        public float HelmetArmor { get; private set; }
        public float BodyArmor { get; private set; }
        public bool HasHelmet { get; private set; }
        public bool HasBodyArmor { get; private set; }

        public const int BodyArmorPrice = 650;
        public const int HelmetPrice = 350;
        public const int HelmetUpgradePrice = 1000;

        internal ArmorSystem CopyForPurchase() => (ArmorSystem)MemberwiseClone();

        public void BuyBodyArmor() { HasBodyArmor = true; BodyArmor = 100f; }
        public void BuyHelmet() { HasHelmet = true; HelmetArmor = 100f; }
        public void BuyFullArmor() { BuyBodyArmor(); BuyHelmet(); }

        public void ApplyDamage(float amount, bool isHeadshot, out float healthDamage, out float armorDamage)
        {
            healthDamage = amount;
            armorDamage = 0f;
            if (isHeadshot && HasHelmet && HelmetArmor > 0f)
            {
                float absorb = Mathf.Min(HelmetArmor, amount * 0.5f);
                HelmetArmor -= absorb;
                armorDamage += absorb;
                healthDamage = amount - absorb;
                if (HelmetArmor <= 0f) HasHelmet = false;
            }
            else if (HasBodyArmor && BodyArmor > 0f && !isHeadshot)
            {
                float absorb = Mathf.Min(BodyArmor, amount * 0.7f);
                BodyArmor -= absorb;
                armorDamage += absorb;
                healthDamage = amount - absorb;
                if (BodyArmor <= 0f) HasBodyArmor = false;
            }
        }

        public float TotalArmor => BodyArmor + HelmetArmor;
    }
}