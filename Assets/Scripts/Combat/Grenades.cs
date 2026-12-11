using UnityEngine;
using System.Collections.Generic;
using CS2Prototype.Player;
using CS2Prototype.UI;
using CS2Prototype.Audio;

namespace CS2Prototype.Combat
{
    public class SmokeGrenade : MonoBehaviour
    {
        public float radius = 6f;
        public float duration = 18f;
        public float density = 1f;

        public bool BlocksLineOfSight(Vector3 from, Vector3 to)
        {
            Vector3 travel = to - from;
            float length = travel.magnitude;
            return length > .001f && GrenadeSmoke.ClipSphere(from, travel / length, length,
                transform.position, radius, out float near, out float far) && far - near >= .48f;
        }
    }

    public class VolumetricSmoke
    {
        public float Radius = 6f;
        public List<Vector3> VoxelCenters = new List<Vector3>();
        public Vector3 Origin;

        public void GenerateVoxels(Vector3 origin, int count)
        {
            Origin = origin;
            VoxelCenters.Clear();
            for (int i = 0; i < count; i++)
            {
                Vector3 offset = Random.insideUnitSphere * Radius;
                VoxelCenters.Add(origin + offset);
            }
        }

        public void ApplyAirDisplacement(Vector3 blastOrigin, float force)
        {
            for (int i = 0; i < VoxelCenters.Count; i++)
            {
                Vector3 dir = (VoxelCenters[i] - blastOrigin).normalized;
                VoxelCenters[i] += dir * force * 0.1f;
            }
        }

        public void UpdateFog(float dt)
        {
            if (dt <= 0f || VoxelCenters.Count == 0) return;

            Vector3 center = ComputeCentroid();
            for (int i = 0; i < VoxelCenters.Count; i++)
            {
                VoxelCenters[i] += Vector3.up * (dt * 0.35f);
                Vector3 toCenter = VoxelCenters[i] - center;
                if (toCenter.sqrMagnitude > Radius * Radius)
                {
                    VoxelCenters[i] = center + toCenter.normalized * Radius;
                }
            }
        }

        public bool IsLineOfSightBlocked(Vector3 a, Vector3 b)
        {
            Vector3 center = VoxelCenters.Count > 0 ? ComputeCentroid() : Origin;
            float radius = Radius;
            if (VoxelCenters.Count > 0)
            {
                float maxDist = 0f;
                for (int i = 0; i < VoxelCenters.Count; i++)
                {
                    float d = Vector3.Distance(VoxelCenters[i], center);
                    if (d > maxDist) maxDist = d;
                }
                if (maxDist > radius) radius = maxDist;
            }

            Vector3 dvec = b - a;
            float len2 = dvec.sqrMagnitude;
            if (len2 <= 0f)
            {
                return (a - center).sqrMagnitude <= radius * radius;
            }

            float t = Vector3.Dot(center - a, dvec) / len2;
            t = Mathf.Clamp01(t);
            Vector3 closest = a + dvec * t;
            return (closest - center).sqrMagnitude <= radius * radius;
        }

        public void ApplyShotDisplacement(Vector3 origin, Vector3 direction)
        {
            Vector3 dir = direction.sqrMagnitude > 0f ? direction.normalized : Vector3.forward;
            for (int i = 0; i < VoxelCenters.Count; i++)
            {
                Vector3 toVoxel = VoxelCenters[i] - origin;
                float along = Vector3.Dot(toVoxel, dir);
                if (along < 0f) continue;

                Vector3 closest = origin + dir * along;
                Vector3 radial = VoxelCenters[i] - closest;
                float dist = radial.magnitude;
                float influence = Radius;
                if (dist <= influence)
                {
                    float strength = (1f - dist / (influence + 0.0001f)) * 1.5f;
                    if (dist > 0.0001f)
                    {
                        VoxelCenters[i] += radial.normalized * strength;
                    }
                    else
                    {
                        VoxelCenters[i] += Vector3.Cross(dir, Vector3.up).normalized * strength;
                    }
                }
            }
        }

        private Vector3 ComputeCentroid()
        {
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < VoxelCenters.Count; i++)
            {
                sum += VoxelCenters[i];
            }
            return VoxelCenters.Count > 0 ? sum / VoxelCenters.Count : Origin;
        }
    }

    public class IncendiaryGrenade : MonoBehaviour
    {
        public float radius = 4.5f;
        public float duration = 7f;
        public float damagePerSecond = 40f;
        public Vector3 origin = Vector3.zero;
        public Vector3 groundNormal = Vector3.up;
        public System.Collections.Generic.List<Vector3> FirePoints = new System.Collections.Generic.List<Vector3>();

        public bool IsPointInFire(Vector3 point, Vector3 origin, Vector3 groundNormal)
        {
            Vector3 flat = point - origin;
            flat.y = 0f;
            return flat.magnitude <= radius;
        }

        public void Propagate(Vector3 propagationOrigin, Vector3 terrainNormal, float slopeAngle)
        {
            origin = propagationOrigin;
            groundNormal = terrainNormal.sqrMagnitude > 1e-6f ? terrainNormal.normalized : Vector3.up;

            // Avoid propagating on walls (near-vertical surfaces).
            if (Vector3.Angle(groundNormal, Vector3.up) > 75f)
                return;

            var fp = new FirePropagation();
            fp.spreadSpeed = 0.5f;
            fp.radius = radius;
            fp.Propagate(propagationOrigin, terrainNormal, slopeAngle);
            FirePoints.Clear();
            FirePoints.AddRange(fp.FirePoints);
        }

        public bool IsBurning(Vector3 point)
        {
            if (IsPointInFire(point, origin, groundNormal))
                return true;
            for (int i = 0; i < FirePoints.Count; i++)
            {
                if (Vector3.Distance(point, FirePoints[i]) <= radius)
                    return true;
            }
            return false;
        }
    }

    public class FirePropagation
    {
        public float spreadSpeed = 0.5f;
        public float radius = 4.5f;
        public Vector3 Origin = Vector3.zero;
        public Vector3 TerrainNormal = Vector3.up;
        public float SlopeAngle = 0f;
        public System.Collections.Generic.List<Vector3> FirePoints = new System.Collections.Generic.List<Vector3>();

        public void Spread(Vector3 origin, Vector3 slopeDirection)
        {
            FirePoints.Add(origin + slopeDirection * spreadSpeed);
        }

        public void Propagate(Vector3 origin, Vector3 terrainNormal, float slopeAngle)
        {
            Vector3 normal = terrainNormal.sqrMagnitude > 1e-6f ? terrainNormal.normalized : Vector3.up;

            // Avoid propagating on walls (near-vertical surfaces).
            if (Vector3.Angle(normal, Vector3.up) > 75f)
                return;

            Origin = origin;
            TerrainNormal = normal;
            SlopeAngle = slopeAngle;

            // Direction of steepest descent along the ground plane.
            Vector3 descent = Vector3.ProjectOnPlane(Vector3.down, normal);
            if (descent.sqrMagnitude < 1e-6f)
            {
                descent = Vector3.ProjectOnPlane(Vector3.forward, normal);
                if (descent.sqrMagnitude < 1e-6f)
                    descent = Vector3.right;
            }
            descent.Normalize();

            // Steeper slopes spread a bit faster.
            float angleRad = slopeAngle * Mathf.Deg2Rad;
            float step = spreadSpeed * (1f + Mathf.Clamp(Mathf.Sin(angleRad), 0f, 1f) * 0.5f);
            Vector3 candidate = origin + descent * step;

            FirePoints.Add(candidate);
        }

        public bool IsBurning(Vector3 point)
        {
            if (FirePoints.Count == 0)
            {
                return Vector3.Distance(point, Origin) <= radius;
            }
            for (int i = 0; i < FirePoints.Count; i++)
            {
                if (Vector3.Distance(point, FirePoints[i]) <= radius)
                    return true;
            }
            return Vector3.Distance(point, Origin) <= radius;
        }
    }

    public class Flashbang : MonoBehaviour
    {
        public float maxRadius = 15f;
        public float blindDuration = 4f;

        public float CalculateBlindAmount(Vector3 playerPos, Vector3 detonationPos, Vector3 lookDir)
        {
            return CalculateBlindAmount(playerPos, detonationPos, lookDir, maxRadius);
        }

        public static float CalculateBlindAmount(Vector3 playerPos, Vector3 detonationPos, Vector3 lookDir, float maxRadius = 15f)
        {
            if (float.IsNaN(maxRadius) || float.IsInfinity(maxRadius) || maxRadius <= 0f) return 0f;
            float dist = Vector3.Distance(playerPos, detonationPos);
            if (float.IsNaN(dist) || float.IsInfinity(dist) || dist > maxRadius) return 0f;
            // A degenerate look direction carries no angular information:
            // keep the distance factor instead of inventing a full blind.
            float angleFactor = 1f;
            if (lookDir.sqrMagnitude > .0001f)
            {
                Vector3 toFlash = (detonationPos - playerPos).normalized;
                float angle = Vector3.Angle(lookDir, toFlash);
                angleFactor = 1f - Mathf.Clamp01(angle / 180f);
            }
            float distFactor = 1f - Mathf.Clamp01(dist / maxRadius);
            return Mathf.Clamp01(angleFactor * distFactor);
        }

        public float CalculateTinnitusVolume(float distance)
        {
            return CalculateTinnitusVolume(distance, maxRadius);
        }

        public static float CalculateTinnitusVolume(float distance, float maxRadius = 15f)
        {
            if (float.IsNaN(maxRadius) || float.IsInfinity(maxRadius) || maxRadius <= 0f ||
                float.IsNaN(distance) || float.IsInfinity(distance)) return 0f;
            return 1f - Mathf.Clamp01(Mathf.Max(0f, distance) / maxRadius);
        }

        public float GetTinnitusVolume(float distance)
        {
            return GetTinnitusVolume(distance, maxRadius);
        }

        public static float GetTinnitusVolume(float distance, float maxRadius = 15f) =>
            CalculateTinnitusVolume(distance, maxRadius);

        public float ApplyBlind(PlayerMovement player, float amount)
        {
            amount = Mathf.Clamp01(amount);
            return ApplyToPlayer(player, amount);
        }

        public static float ApplyBlind(PlayerMovement player, float amount, bool _static = true)
        {
            amount = Mathf.Clamp01(amount);
            return ApplyToPlayer(player, amount, _static);
        }

        public float ApplyToPlayer(PlayerMovement player, float blindAmount)
        {
            return ApplyToPlayer(player, blindAmount, false);
        }

        public static float ApplyToPlayer(PlayerMovement player, float blindAmount, bool _static = true)
        {
            blindAmount = Mathf.Clamp01(blindAmount);

            if (player != null)
            {
                player.SetSensitivityMultiplier(Mathf.Lerp(1f, 0.25f, blindAmount));
            }

            if (blindAmount > 0f)
            {
                HUDController hud = UnityEngine.Object.FindFirstObjectByType<HUDController>();
                if (hud != null) hud.TriggerDamageFlash();

                ProceduralAudio audio = UnityEngine.Object.FindFirstObjectByType<ProceduralAudio>();
                if (audio != null) audio.PlaySound(SoundType.UtilityFlash, Mathf.Lerp(0.25f, 1f, blindAmount));
            }

            return blindAmount;
        }

        public float ApplyToPlayer(PlayerMovement player, Vector3 playerPos, Vector3 detonationPos, Vector3 lookDir)
        {
            return ApplyToPlayer(player, playerPos, detonationPos, lookDir, maxRadius);
        }

        public static float ApplyToPlayer(PlayerMovement player, Vector3 playerPos, Vector3 detonationPos, Vector3 lookDir, float maxRadius = 15f)
        {
            float blindAmount = CalculateBlindAmount(playerPos, detonationPos, lookDir, maxRadius);
            float tinnitusVolume = CalculateTinnitusVolume(Vector3.Distance(playerPos, detonationPos), maxRadius);

            float applied = ApplyToPlayer(player, blindAmount);

            if (tinnitusVolume > 0f)
            {
                ProceduralAudio audio = UnityEngine.Object.FindFirstObjectByType<ProceduralAudio>();
                if (audio != null) audio.PlaySound(SoundType.UtilityFlash, tinnitusVolume);
            }

            return applied;
        }
    }

    public class FragGrenade : MonoBehaviour
    {
        public float blastRadius = 8f;
        public int shrapnelCount = 40;
        public float maxDamage = 99f;

        public float CalculateDamage(float distance, bool blockedByCover)
        {
            if (blockedByCover || float.IsNaN(distance) || float.IsInfinity(distance) ||
                float.IsNaN(blastRadius) || float.IsInfinity(blastRadius) || blastRadius <= 0f ||
                float.IsNaN(maxDamage) || float.IsInfinity(maxDamage) || maxDamage <= 0f) return 0f;
            float clamped = Mathf.Clamp(distance, 0f, blastRadius);
            if (clamped >= blastRadius) return 0f;
            return Mathf.Clamp(maxDamage * (1f - clamped / blastRadius), 0f, maxDamage);
        }

        public void ApplyExplosion(Vector3 origin, float radius, LayerMask mask)
        {
            Collider[] hits = Physics.OverlapSphere(origin, radius, mask);
            if (hits == null || hits.Length == 0) return;

            System.Collections.Generic.HashSet<HealthSystem> damaged = new System.Collections.Generic.HashSet<HealthSystem>();
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i];
                if (col == null) continue;

                HealthSystem health = col.GetComponent<HealthSystem>();
                if (health == null) health = col.GetComponentInParent<HealthSystem>();
                if (health == null) health = col.GetComponentInChildren<HealthSystem>();
                if (health == null) continue;
                if (!damaged.Add(health)) continue;

                Vector3 targetPos = col.bounds.center;
                float distance = Vector3.Distance(origin, targetPos);

                bool blockedByCover = false;
                if (distance > Mathf.Epsilon)
                {
                    Vector3 direction = (targetPos - origin).normalized;
                    if (Physics.Raycast(origin, direction, out RaycastHit hit, distance, mask))
                    {
                        HealthSystem hitHealth = hit.collider != null ? hit.collider.GetComponentInParent<HealthSystem>() : null;
                        if (hitHealth != health) blockedByCover = true;
                    }
                }

                float damage = CalculateDamage(distance, blockedByCover);
                if (damage > 0f)
                {
                    health.TakeDamage(damage, "Frag Grenade", "Frag Grenade", false);
                }
            }
        }
    }
}
