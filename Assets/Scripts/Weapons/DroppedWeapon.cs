using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.Weapons
{
    /// <summary>
    /// Represents a weapon lying on the floor that the player can pick up with [E] or walk over.
    /// Maintains a static ActiveWeapons registry to avoid per-frame FindObjectsByType allocations.
    /// </summary>
    public class DroppedWeapon : MonoBehaviour
    {
        public static readonly List<DroppedWeapon> ActiveWeapons = new List<DroppedWeapon>(16);

        private static Material _matAwp;
        private static Material _matDeagle;
        private static Material _matDefault;
        private static Material _matGlow;

        public WeaponId weaponId;
        public int magAmmo;
        public int reserveAmmo;
        public string displayName;

        private void OnEnable()
        {
            if (!ActiveWeapons.Contains(this)) ActiveWeapons.Add(this);
        }

        private void OnDisable()
        {
            ActiveWeapons.Remove(this);
        }

        private static void EnsureMaterials()
        {
            if (_matDefault != null) return;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            _matAwp = new Material(shader) { color = new Color(0.22f, 0.34f, 0.20f) };
            _matDeagle = new Material(shader) { color = new Color(0.75f, 0.77f, 0.80f) };
            _matDefault = new Material(shader) { color = new Color(0.26f, 0.22f, 0.18f) };
            _matGlow = new Material(shader) { color = new Color(0.95f, 0.65f, 0.15f, 0.8f) };
        }

        public static DroppedWeapon Spawn(WeaponId id, int mag, int reserve, Vector3 position, Vector3 throwVelocity)
        {
            EnsureMaterials();
            WeaponDefinition def = WeaponDatabase.GetDefinition(id);
            GameObject root = new GameObject("Dropped_" + def.displayName);
            root.transform.position = position;

            GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mesh.transform.SetParent(root.transform, false);
            bool isPistol = (def.slot == WeaponSlot.Secondary);
            mesh.transform.localScale = isPistol ? new Vector3(0.08f, 0.12f, 0.30f) : new Vector3(0.10f, 0.14f, 0.78f);

            mesh.GetComponent<Renderer>().sharedMaterial = id == WeaponId.AWP
                ? _matAwp
                : (id == WeaponId.Deagle ? _matDeagle : _matDefault);

            GameObject glow = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(glow.GetComponent<Collider>());
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            glow.transform.localScale = new Vector3(0.55f, 0.01f, 0.55f);
            glow.GetComponent<Renderer>().sharedMaterial = _matGlow;

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 2.5f;
            rb.linearVelocity = throwVelocity;
            rb.angularVelocity = new Vector3(Random.Range(-2f, 2f), Random.Range(-3f, 3f), Random.Range(-2f, 2f));

            DroppedWeapon dw = root.AddComponent<DroppedWeapon>();
            dw.weaponId = id;
            dw.magAmmo = Mathf.Clamp(mag, 0, def.magazineSize);
            dw.reserveAmmo = Mathf.Clamp(reserve, 0, def.maxReserveAmmo);
            dw.displayName = def.displayName;
            return dw;
        }
    }
}
