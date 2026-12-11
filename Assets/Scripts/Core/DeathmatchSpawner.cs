using UnityEngine;

namespace CS2Prototype.Core
{
    public class DeathmatchSpawner : MonoBehaviour
    {
        public float spawnProtectionSeconds = 3f;
        public float minDistanceFromEnemy = 20f;

        public Vector3 PickSpawn(Vector3[] candidates, Vector3 enemyPosition)
        {
            if (candidates == null || candidates.Length == 0) return transform.position;
            Vector3 best = candidates[0];
            float bestDist = -1f;
            foreach (var c in candidates)
            {
                float d = Vector3.Distance(c, enemyPosition);
                if (d > bestDist) { bestDist = d; best = c; }
            }
            return best;
        }
    }
}