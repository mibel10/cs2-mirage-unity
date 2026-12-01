using UnityEngine;
using CS2Prototype.Combat;

namespace CS2Prototype.Core
{
    public class Killzone : MonoBehaviour
    {
        public float damage = 9999f;
        private void OnTriggerEnter(Collider other)
        {
            var health = other.GetComponent<HealthSystem>();
            if (health != null) health.TakeDamage(damage, "World", "Fall", false);
        }
    }
}