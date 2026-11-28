using UnityEngine;

namespace CS2Prototype.Combat
{
    public class Hitbox : MonoBehaviour
    {
        public HealthSystem targetHealth;
        public bool isHead;
        public float damageMultiplier = 1f;

        private void Reset()
        {
            targetHealth = GetComponentInParent<HealthSystem>();
        }

        public void ApplyHit(float baseDamage, string attackerName, string weaponName, float armorPenetration = 0.70f)
        {
            if (targetHealth == null)
            {
                targetHealth = GetComponentInParent<HealthSystem>();
            }
            if (targetHealth == null) return;

            float multiplied = baseDamage * damageMultiplier;
            targetHealth.TakeDamage(multiplied, attackerName, weaponName, isHead, armorPenetration);
        }
    }
}
