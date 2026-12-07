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
        public float CurrentArmor { get; private set; }
        public bool IsDead { get; private set; }

        public event Action<float, float> OnHealthChanged;
        public event Action<HealthSystem, string, string, bool> OnDied;
        public event Action<DamageResult> OnDamageTaken;
        public event Action OnHealthReset;

        // Actual local health/armor removed; never reports raw shot damage as a confirmed hit.
        public static event Action<HealthSystem, string, float, float> DamageApplied;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDamageObservers() => DamageApplied = null;

        private void Awake()
        {
            ResetHealth(0f);
        }

        public void ResetHealth(float startingArmor = 0f)
        {
            CurrentHealth = maxHealth;
            CurrentArmor = Mathf.Clamp(startingArmor, 0f, maxArmor);
            IsDead = false;
            OnHealthReset?.Invoke();
            OnHealthChanged?.Invoke(CurrentHealth, CurrentArmor);
        }

        public void GiveArmor(float amount)
        {
            CurrentArmor = Mathf.Clamp(amount, 0f, maxArmor);
            OnHealthChanged?.Invoke(CurrentHealth, CurrentArmor);
        }

        public void TakeDamage(float rawDamage, string attackerName, string weaponName, bool isHeadshot, float armorPenetration = 0.70f)
        {
            if (IsDead || float.IsNaN(rawDamage) || float.IsInfinity(rawDamage) || rawDamage <= 0f) return;
            float healthBefore = CurrentHealth, armorBefore = CurrentArmor;

            float finalDamage = rawDamage;
            if (CurrentArmor > 0f)
            {
                // CS2-style Kevlar + Helmet armor penetration (AK/Deagle/Scout/AWP 1-tap helmet; M4A4 ~92 dmg dink)
                float pen = Mathf.Clamp(armorPenetration, 0.35f, 1.0f);
                finalDamage = rawDamage * pen;
                float armorLoss = Mathf.Min(CurrentArmor, (rawDamage - finalDamage) * 0.5f);
                CurrentArmor = Mathf.Max(0f, CurrentArmor - armorLoss);
            }

            CurrentHealth = Mathf.Max(0f, CurrentHealth - finalDamage);
            DamageApplied?.Invoke(this, attackerName, healthBefore - CurrentHealth, armorBefore - CurrentArmor);
            OnHealthChanged?.Invoke(CurrentHealth, CurrentArmor);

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

            bool helmet = armor > 0f;
            DamageResult result = DamageCalculator.Calculate(rawDamage, region, armor, armorPenetration, helmet);

            CurrentArmor = Mathf.Max(0f, CurrentArmor - result.armorDamage);
            CurrentHealth = Mathf.Max(0f, CurrentHealth - result.finalDamage);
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
