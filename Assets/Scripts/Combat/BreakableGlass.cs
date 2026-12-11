using System;
using UnityEngine;

namespace CS2Prototype.Combat
{
    public class BreakableGlass : MonoBehaviour
    {
        public float health = 30f;
        public GameObject shatteredPrefab;
        public AudioClip shatterSound;
        public float noiseRadius = 25f;

        public static event Action<Vector3, float> OnGlassShattered;

        private bool shattered;
        public bool IsShattered => shattered;

        public bool Shatter(float damage)
        {
            // Destroy() is deferred to end of frame: repeated hits in the
            // same frame must not shatter (or notify) more than once, and
            // non-positive/non-finite damage never heals or corrupts health.
            if (shattered || float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0f) return false;
            health -= damage;
            if (health <= 0f)
            {
                shattered = true;
                if (shatteredPrefab != null) Instantiate(shatteredPrefab, transform.position, transform.rotation);
                Destroy(gameObject);
                return true;
            }
            return false;
        }

        public bool OnHit(float damage, Vector3 hitPoint)
        {
            if (!Shatter(damage))
            {
                return false;
            }

            if (shatterSound != null)
            {
                AudioSource.PlayClipAtPoint(shatterSound, hitPoint);
            }

            Collider[] nearby = Physics.OverlapSphere(hitPoint, noiseRadius);
            if (nearby != null)
            {
                for (int i = 0; i < nearby.Length; i++)
                {
                    if (nearby[i] != null)
                    {
                        Debug.Log("BreakableGlass shattered; notifying nearby object '" + nearby[i].name + "'.");
                    }
                }
            }

            OnGlassShattered?.Invoke(hitPoint, noiseRadius);
            return true;
        }

        public float GetNoiseRadius() => noiseRadius;
    }
}