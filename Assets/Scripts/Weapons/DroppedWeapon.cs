using UnityEngine;

namespace CS2Prototype.Weapons
{
    /// <summary>
    /// Represents a weapon lying on the floor that the player can pick up with [E] or walk over.
    /// </summary>
    public class DroppedWeapon : MonoBehaviour
    {
        public WeaponId weaponId;
        public int magAmmo;
        public int reserveAmmo;
        public string displayName;

        public static DroppedWeapon Spawn(WeaponId id, int mag, int reserve, Vector3 position, Vector3 throwVelocity)
        {
            WeaponDefinition def = WeaponDatabase.GetDefinition(id);
            GameObject root = new GameObject("Dropped_" + def.displayName);
            root.transform.position = position;

            // Simple visible rifle/pistol body on the floor
            GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mesh.transform.SetParent(root.transform, false);
            bool isPistol = (def.slot == WeaponSlot.Secondary);
            mesh.transform.localScale = isPistol ? new Vector3(0.08f, 0.12f, 0.30f) : new Vector3(0.10f, 0.14f, 0.78f);

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            Material mat = new Material(shader);
            mat.color = id == WeaponId.AWP
                ? new Color(0.22f, 0.34f, 0.20f)
                : (id == WeaponId.Deagle ? new Color(0.75f, 0.77f, 0.80f) : new Color(0.26f, 0.22f, 0.18f));
            mesh.GetComponent<Renderer>().sharedMaterial = mat;

            // Highlight ring underneath so it's easy to spot on Mirage sandstone
            GameObject glow = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(glow.GetComponent<Collider>());
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            glow.transform.localScale = new Vector3(0.55f, 0.01f, 0.55f);
            Material glowMat = new Material(shader);
            glowMat.color = new Color(0.95f, 0.65f, 0.15f, 0.8f);
            glow.GetComponent<Renderer>().sharedMaterial = glowMat;

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 2.5f;
            rb.linearVelocity = throwVelocity;
            rb.angularVelocity = new Vector3(Random.Range(-2f, 2f), Random.Range(-3f, 3f), Random.Range(-2f, 2f));

            DroppedWeapon dw = root.AddComponent<DroppedWeapon>();
            dw.weaponId = id;
            dw.magAmmo = mag;
            dw.reserveAmmo = reserve;
            dw.displayName = def.displayName;
            return dw;
        }
    }
}
