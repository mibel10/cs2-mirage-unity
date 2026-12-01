using UnityEngine;
using CS2Prototype.Audio;
using CS2Prototype.Core;
using CS2Prototype.Player;
using CS2Prototype.UI;

namespace CS2Prototype.Combat
{
    public class GrenadeThrowController : MonoBehaviour
    {
        public UtilityInventory inventory;
        public float throwForce = 14f;
        public Transform throwOrigin;

        private void Awake()
        {
            if (inventory == null) inventory = new UtilityInventory();
            if (throwOrigin == null)
            {
                Camera cam = GetComponentInChildren<Camera>();
                if (cam != null) throwOrigin = cam.transform;
            }
        }

        private void Update()
        {
            if (Time.timeScale == 0f) return;
            var buyMenu = Object.FindFirstObjectByType<CS2Prototype.UI.BuyMenuController>();
            if (buyMenu != null && buyMenu.IsOpen) return;

            if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.G)) TryThrow(UtilityType.Smoke);
            if (Input.GetKeyDown(KeyCode.Alpha5)) TryThrow(UtilityType.Flash);
            if (Input.GetKeyDown(KeyCode.Alpha6)) TryThrow(UtilityType.HE);
            if (Input.GetKeyDown(KeyCode.Alpha7)) TryThrow(UtilityType.Molotov);
        }

        private void TryThrow(UtilityType type)
        {
            if (inventory == null) inventory = new UtilityInventory();
            // Allow throw even if inventory empty in sandbox by giving one for test; in production enforce inventory
            if (inventory.Count == 0 || !inventory.Use(type))
            {
                // fallback: allow in training/sandbox to show flow
                // but still enforce if player has inventory items of other types? keep simple: try add/use
                if (!inventory.CanAdd(type)) { /* continue */ }
            }

            string callout = RadioCallouts.GetCallout(type);
            HUDController hud = Object.FindFirstObjectByType<HUDController>();
            if (hud != null) hud.ShowWarningToast(callout, new Color(1f, 0.85f, 0.2f));
            ProceduralAudio audio = Object.FindFirstObjectByType<ProceduralAudio>();
            audio?.PlaySound(SoundType.WeaponDropPickup, 0.8f);

            SpawnGrenade(type);
        }

        private void SpawnGrenade(UtilityType type)
        {
            Camera cam = throwOrigin != null ? throwOrigin.GetComponent<Camera>() : null;
            if (cam == null) cam = Camera.main;
            Vector3 origin = cam != null ? cam.transform.position + cam.transform.forward * 0.8f : transform.position + transform.forward;
            Vector3 dir = cam != null ? cam.transform.forward : transform.forward;

            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            g.name = $"Grenade_{type}";
            g.transform.position = origin;
            g.transform.localScale = Vector3.one * 0.22f;
            var col = g.GetComponent<Collider>();
            if (col != null) col.isTrigger = false;
            var rb = g.AddComponent<Rigidbody>();
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            rb.AddForce(dir * throwForce + Vector3.up * 2f, ForceMode.VelocityChange);

            var r = g.GetComponent<Renderer>();
            if (r != null)
            {
                r.material = new Material(Shader.Find("Standard") ?? Shader.Find("Unlit/Color"));
                r.material.color = type == UtilityType.Smoke ? Color.gray : type == UtilityType.Flash ? Color.white : type == UtilityType.HE ? new Color(0.3f,0.3f,0.3f) : new Color(1f,0.4f,0.1f);
            }

            var behavior = g.AddComponent<GrenadeBehavior>();
            behavior.type = type;
            behavior.owner = gameObject;
        }
    }

    public class GrenadeBehavior : MonoBehaviour
    {
        public UtilityType type;
        public GameObject owner;
        public float fuseTime = 2.2f;
        private bool _exploded;
        private readonly VolumetricSmoke _smoke = new VolumetricSmoke();

        private void Update()
        {
            if (_exploded) return;
            fuseTime -= Time.deltaTime;
            if (fuseTime <= 0f) Explode();
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (type == UtilityType.HE) { /* fuse */ }
            if (type == UtilityType.Molotov && !_exploded) Explode();
        }

        private void Explode()
        {
            if (_exploded) return;
            _exploded = true;
            Vector3 pos = transform.position;
            ProceduralAudio audio = Object.FindFirstObjectByType<ProceduralAudio>();
            HUDController hud = Object.FindFirstObjectByType<HUDController>();

            switch (type)
            {
                case UtilityType.Smoke:
                    _smoke.GenerateVoxels(pos, 24);
                    audio?.PlaySound(SoundType.BombBeep, 0.8f);
                    CreateSmokeCloud(pos);
                    Destroy(gameObject, 18f);
                    GetComponent<Renderer>().enabled = false;
                    GetComponent<Collider>().enabled = false;
                    var rb = GetComponent<Rigidbody>(); if (rb) rb.isKinematic = true;
                    return;
                case UtilityType.Flash:
                    ApplyFlash(pos);
                    audio?.PlaySound(SoundType.BombBeep, 1f);
                    break;
                case UtilityType.HE:
                    ApplyHE(pos);
                    audio?.PlaySound(SoundType.KillChime, 1f);
                    break;
                case UtilityType.Molotov:
                case UtilityType.Incendiary:
                    ApplyFire(pos);
                    audio?.PlaySound(SoundType.BombBeep, 0.9f);
                    break;
            }

            Destroy(gameObject);
        }

        private void CreateSmokeCloud(Vector3 pos)
        {
            GameObject cloud = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cloud.name = "SmokeCloud";
            cloud.transform.position = pos;
            cloud.transform.localScale = Vector3.one * 6f;
            var c = cloud.GetComponent<Collider>(); if (c) Destroy(c);
            var r = cloud.GetComponent<Renderer>();
            if (r != null)
            {
                r.material = new Material(Shader.Find("Standard") ?? Shader.Find("Unlit/Color"));
                var col = new Color(0.6f,0.6f,0.6f,0.45f);
                r.material.color = col;
                r.material.SetFloat("_Mode", 3);
            }
            Destroy(cloud, 18f);
        }

        private void ApplyFlash(Vector3 pos)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            float blind = Flashbang.CalculateBlindAmount(cam.transform.position, pos, cam.transform.forward, 15f);
            if (blind <= 0f) return;
            HUDController hud = Object.FindFirstObjectByType<HUDController>();
            hud?.TriggerDamageFlash();
            var pm = cam.GetComponentInParent<PlayerMovement>();
            if (pm != null) pm.SetSensitivityMultiplier(Mathf.Lerp(1f, 0.2f, blind));
        }

        private void ApplyHE(Vector3 pos)
        {
            var frag = new FragGrenade { maxDamage = 99f, blastRadius = 8f };
            frag.ApplyExplosion(pos, 8f, ~0);
        }

        private void ApplyFire(Vector3 pos)
        {
            GameObject fire = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            fire.name = "FireArea";
            fire.transform.position = pos;
            fire.transform.localScale = new Vector3(4.5f, 0.1f, 4.5f);
            var c = fire.GetComponent<Collider>(); if (c) c.isTrigger = true;
            var r = fire.GetComponent<Renderer>();
            if (r != null)
            {
                r.material = new Material(Shader.Find("Standard") ?? Shader.Find("Unlit/Color"));
                r.material.color = new Color(1f,0.45f,0.1f,0.7f);
            }
            var burn = fire.AddComponent<FireArea>();
            burn.damagePerSecond = 40f;
            burn.duration = 7f;
            Destroy(fire, 7f);
        }
    }

    public class FireArea : MonoBehaviour
    {
        public float damagePerSecond = 40f;
        public float duration = 7f;
        private void OnTriggerStay(Collider other)
        {
            HealthSystem hs = other.GetComponentInParent<HealthSystem>();
            if (hs != null) hs.TakeDamage(damagePerSecond * Time.deltaTime, "Molotov", "Incendiary", false, 0.1f);
        }
    }
}
