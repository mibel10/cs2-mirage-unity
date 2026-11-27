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

        private void Awake()
        {
            ResetHealth(0f);
        }

        public void ResetHealth(float startingArmor = 0f)
        {
            CurrentHealth = maxHealth;
            CurrentArmor = Mathf.Clamp(startingArmor, 0f, maxArmor);
            IsDead = false;
            OnHealthChanged?.Invoke(CurrentHealth, CurrentArmor);
        }

        public void GiveArmor(float amount)
        {
            CurrentArmor = Mathf.Clamp(amount, 0f, maxArmor);
            OnHealthChanged?.Invoke(CurrentHealth, CurrentArmor);
        }

        public void TakeDamage(float rawDamage, string attackerName, string weaponName, bool isHeadshot)
        {
            if (IsDead) return;

            float finalDamage = rawDamage;
            if (CurrentArmor > 0f && !isHeadshot)
            {
                // Kevlar absorbs 35% of body damage
                float absorbed = rawDamage * 0.35f;
                float armorLoss = Mathf.Min(CurrentArmor, absorbed * 0.5f);
                CurrentArmor -= armorLoss;
                finalDamage -= absorbed;
            }

            CurrentHealth = Mathf.Max(0f, CurrentHealth - finalDamage);
            OnHealthChanged?.Invoke(CurrentHealth, CurrentArmor);

            if (CurrentHealth <= 0f)
            {
                IsDead = true;
                OnDied?.Invoke(this, attackerName, weaponName, isHeadshot);
            }
        }
    }
}
