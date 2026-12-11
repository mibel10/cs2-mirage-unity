using UnityEngine;

namespace CS2Prototype.Combat
{
    public class ArmorSystem
    {
        public float HelmetArmor { get; private set; }
        public float BodyArmor { get; private set; }
        public bool HasHelmet => HelmetArmor > 0f;
        public bool HasBodyArmor => BodyArmor > 0f;
        public bool NeedsHelmet => HelmetArmor < 100f;
        public bool NeedsBodyArmor => BodyArmor < 100f;

        public const int BodyArmorPrice = 650;
        public const int HelmetPrice = 350;
        public const int HelmetUpgradePrice = 1000;

        internal ArmorSystem CopyForPurchase() => (ArmorSystem)MemberwiseClone();

        public void BuyBodyArmor() => BodyArmor = 100f;
        public void BuyHelmet() => HelmetArmor = 100f;

        internal void SetBodyDurability(float amount) => BodyArmor = Mathf.Clamp(amount, 0f, 100f);
        internal float DurabilityForHit(bool headshot) => headshot ? HelmetArmor : BodyArmor;
        internal void DrainDurability(float amount, bool headshot)
        {
            if (headshot) HelmetArmor = Mathf.Max(0f, HelmetArmor - amount);
            else BodyArmor = Mathf.Max(0f, BodyArmor - amount);
        }
        public void BuyFullArmor() { BuyBodyArmor(); BuyHelmet(); }

        public void ApplyDamage(float amount, bool isHeadshot, out float healthDamage, out float armorDamage)
        {
            healthDamage = 0f;
            armorDamage = 0f;
            if (float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0f) return;
            healthDamage = amount;
            if (isHeadshot && HasHelmet && HelmetArmor > 0f)
            {
                float absorb = Mathf.Min(HelmetArmor, amount * 0.5f);
                HelmetArmor -= absorb;
                armorDamage += absorb;
                healthDamage = amount - absorb;
            }
            else if (HasBodyArmor && BodyArmor > 0f && !isHeadshot)
            {
                float absorb = Mathf.Min(BodyArmor, amount * 0.7f);
                BodyArmor -= absorb;
                armorDamage += absorb;
                healthDamage = amount - absorb;
            }
        }

        public float TotalArmor => BodyArmor + HelmetArmor;
    }
}