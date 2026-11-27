using UnityEngine;

namespace CS2Prototype.Combat
{
    public class BulletImpact : MonoBehaviour
    {
        private float _lifetime = 8f;

        public static void Spawn(Vector3 position, Vector3 normal, bool isFleshHit)
        {
            GameObject decal = GameObject.CreatePrimitive(PrimitiveType.Quad);
            decal.name = isFleshHit ? "HitSpark" : "BulletHole";

            Collider col = decal.GetComponent<Collider>();
            if (col != null) Destroy(col);

            decal.transform.position = position + normal * 0.015f;
            decal.transform.rotation = Quaternion.LookRotation(-normal);
            decal.transform.localScale = isFleshHit ? Vector3.one * 0.14f : Vector3.one * 0.09f;

            Renderer rend = decal.GetComponent<Renderer>();
            if (rend != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Unlit/Color");
                if (shader == null) shader = Shader.Find("Standard");

                Material mat = new Material(shader);
                mat.color = isFleshHit ? new Color(0.85f, 0.1f, 0.1f) : new Color(0.08f, 0.08f, 0.08f);
                rend.material = mat;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            BulletImpact impact = decal.AddComponent<BulletImpact>();
            impact._lifetime = isFleshHit ? 0.35f : 8f;
        }

        private void Start()
        {
            Destroy(gameObject, _lifetime);
        }
    }
}
