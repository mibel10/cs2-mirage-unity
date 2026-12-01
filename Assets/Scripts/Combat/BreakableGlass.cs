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

        public bool Shatter(float damage)
        {
            health -= damage;
            if (health <= 0f)
            {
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