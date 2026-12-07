using UnityEngine;

namespace CS2Prototype.Combat
{
    public class Hitbox : MonoBehaviour
    {
        public HealthSystem targetHealth;
        public bool isHead;
        public float damageMultiplier = 1f;

        // Upgrade the original procedural bot prefab at runtime as well as in
        // new scenes. Do not alter authored boxes whose model is not this rig.
        private void Start()
        {
            if (isHead && name == "Head" && transform.parent != null && transform.parent.Find("Torso_Shirt") != null &&
                TryGetComponent<SphereCollider>(out var head))
            {
                head.radius = .5f; // match the built-in visual sphere
                damageMultiplier = HitboxMultipliers.GetMultiplier(HitboxRegion.Head);
                return;
            }
            var rig = transform.parent;
            if (name != "Body" || rig == null || rig.Find("Torso_Shirt") == null ||
                rig.Find("TacticalVest") == null || !TryGetComponent<BoxCollider>(out var legacy)) return;
            if (targetHealth == null) targetHealth = GetComponentInParent<HealthSystem>();
            if (targetHealth == null) return;

            BindPart(rig, "Torso_Shirt", HitboxRegion.UpperChest);
            BindPart(rig, "TacticalVest", HitboxRegion.UpperChest);
            BindPart(rig, "Belt", HitboxRegion.Abdomen);
            BindPart(rig, "Leg_L", HitboxRegion.LeftLeg);
            BindPart(rig, "Leg_R", HitboxRegion.RightLeg);
            BindPart(rig, "Boot_L", HitboxRegion.LeftLeg);
            BindPart(rig, "Boot_R", HitboxRegion.RightLeg);
            BindPart(rig, "Arm_L", HitboxRegion.LeftArm);
            BindPart(rig, "Arm_R", HitboxRegion.RightArm);
            BindPart(rig, "Glove_L", HitboxRegion.LeftArm);
            BindPart(rig, "Glove_R", HitboxRegion.RightArm);
            legacy.enabled = false;
        }

        private void BindPart(Transform rig, string partName, HitboxRegion region)
        {
            Transform part = rig.Find(partName);
            if (part == null || part.GetComponent<Hitbox>() != null) return;
            if (part.GetComponent<Collider>() == null) part.gameObject.AddComponent<BoxCollider>();
            var hit = part.gameObject.AddComponent<Hitbox>();
            hit.targetHealth = targetHealth;
            hit.damageMultiplier = HitboxMultipliers.GetMultiplier(region);
            hit.isHead = region == HitboxRegion.Head;
        }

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
