using System;
using UnityEngine;

namespace CS2Prototype.Combat
{
    public class HealthSystem : MonoBehaviour
    {
        [Header("Health & Armor")]
        public float maxHealth = 100f;
        public float maxArmor = 100f;

        public float CurrentHealth { get; private set; }
        private float _genericArmor;
        internal ArmorSystem EquippedArmor { get; private set; }
        public float CurrentArmor => EquippedArmor?.TotalArmor ?? _genericArmor;
        internal float ArmorCapacity => EquippedArmor != null ? 200f : maxArmor;
        public bool IsDead { get; private set; }

        public event Action<float, float> OnHealthChanged;
        public event Action<HealthSystem, string, string, bool> OnDied;
        public event Action<DamageResult> OnDamageTaken;
        public event Action OnHealthReset;

        // Actual local health/armor removed; never reports raw shot damage as a confirmed hit.
        public string LastDamageKind { get; private set; }
        public static event Action<HealthSystem, string, float, float> DamageApplied;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDamageObservers() => DamageApplied = null;

        private void Awake()
        {
            ResetHealth(0f);
        }

        public void ResetHealth(float startingArmor = 0f)
        {
            if (EquippedArmor != null)
            {
                EquippedArmor = new ArmorSystem();
                EquippedArmor.SetBodyDurability(startingArmor);
            }
            _genericArmor = Mathf.Clamp(startingArmor, 0f, maxArmor);
            ResetVitality();
        }

        internal void ResetWithEquippedArmor(bool preserve, bool equipFull = false)
        {
            if (!preserve || EquippedArmor == null) EquippedArmor = new ArmorSystem();
            if (equipFull) EquippedArmor.BuyFullArmor();
            ResetVitality();
        }

        private void ResetVitality()
        {
            CurrentHealth = maxHealth;
            IsDead = false;
            OnHealthReset?.Invoke();
            OnHealthChanged?.Invoke(CurrentHealth, CurrentArmor);
        }

        public void GiveArmor(float amount)
        {
            if (EquippedArmor == null) _genericArmor = Mathf.Clamp(amount, 0f, maxArmor);
            else EquippedArmor.SetBodyDurability(amount);
            OnHealthChanged?.Invoke(CurrentHealth, CurrentArmor);
        }

        internal void EquipArmor(ArmorSystem armor)
        {
            EquippedArmor = armor ?? new ArmorSystem();
            OnHealthChanged?.Invoke(CurrentHealth, CurrentArmor);
        }

        private void DrainArmor(float amount, bool headshot)
        {
            if (EquippedArmor == null) _genericArmor = Mathf.Max(0f, _genericArmor - amount);
            else EquippedArmor.DrainDurability(amount, headshot);
        }

        public void TakeDamage(float rawDamage, string attackerName, string weaponName, bool isHeadshot, float armorPenetration = 0.70f)
        {
            if (IsDead || float.IsNaN(rawDamage) || float.IsInfinity(rawDamage) || rawDamage <= 0f) return;
            float healthBefore = CurrentHealth, armorBefore = CurrentArmor;

            float finalDamage = rawDamage;
            float available = EquippedArmor?.DurabilityForHit(isHeadshot) ?? CurrentArmor;
            float armorLoss = 0f;
            if (available > 0f)
            {
                // CS2-style Kevlar + Helmet armor penetration (AK/Deagle/Scout/AWP 1-tap helmet; M4A4 ~92 dmg dink).
                // Shared canonical formula (no silent penetration floor: the
                // caller-chosen penetration, e.g. fire at 0.1, is honored).
                finalDamage = DamageCalculator.ApplyArmor(rawDamage, available, armorPenetration, out armorLoss);
                DrainArmor(armorLoss, isHeadshot);
            }

            CurrentHealth = Mathf.Max(0f, CurrentHealth - finalDamage);
            LastDamageKind = weaponName;
            DamageApplied?.Invoke(this, attackerName, healthBefore - CurrentHealth, armorBefore - CurrentArmor);
            OnHealthChanged?.Invoke(CurrentHealth, CurrentArmor);
            OnDamageTaken?.Invoke(new DamageResult
            {
                rawDamage = rawDamage,
                finalDamage = finalDamage,
                isHeadshot = isHeadshot,
                region = isHeadshot ? HitboxRegion.Head : HitboxRegion.UpperChest,
                armorAbsorbed = armorLoss > 0f,
                armorDamage = armorLoss
            });

            if (CurrentHealth <= 0f)
            {
                IsDead = true;
                OnDied?.Invoke(this, attackerName, weaponName, isHeadshot);
            }
        }

        public void TakeDamageRegion(float rawDamage, string attacker, string weapon, HitboxRegion region, float armor, float armorPenetration)
        {
            if (IsDead || float.IsNaN(rawDamage) || float.IsInfinity(rawDamage) || rawDamage <= 0f) return;
            float healthBefore = CurrentHealth, armorBefore = CurrentArmor;

            bool headshot = region == HitboxRegion.Head || region == HitboxRegion.Neck;
            float available = EquippedArmor?.DurabilityForHit(headshot) ?? Mathf.Clamp(armor, 0f, CurrentArmor);
            DamageResult result = DamageCalculator.Calculate(rawDamage, region, available, armorPenetration, available > 0f);

            DrainArmor(result.armorDamage, headshot);
            CurrentHealth = Mathf.Max(0f, CurrentHealth - result.finalDamage);
            LastDamageKind = weapon;
            DamageApplied?.Invoke(this, attacker, healthBefore - CurrentHealth, armorBefore - CurrentArmor);
            OnHealthChanged?.Invoke(CurrentHealth, CurrentArmor);
            OnDamageTaken?.Invoke(result);

            if (CurrentHealth <= 0f)
            {
                IsDead = true;
                OnDied?.Invoke(this, attacker, weapon, result.isHeadshot);
            }
        }
    }
}
