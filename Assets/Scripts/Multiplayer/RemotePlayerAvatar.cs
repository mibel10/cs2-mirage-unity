using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    /// <summary>
    /// Represents a connected online friend in the 3D Mirage world with smooth interpolation and Head/Body hitboxes.
    /// </summary>
    public class RemotePlayerAvatar : MonoBehaviour
    {
        public int peerId;
        public string playerName = "Friend";
        public string team = "T"; // "CT" or "T"
        public float health = 100f;
        public bool isAlive = true;
        public int kills;
        public int deaths;

        private Vector3 _targetPos;
        private float _targetYaw;
        private bool _targetCrouch;
        private GameObject _visualRoot;
        private readonly System.Collections.Generic.List<Material> _ownedMaterials = new System.Collections.Generic.List<Material>(8);

        private void OnDestroy()
        {
            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null) Destroy(_ownedMaterials[i]);
            }
            _ownedMaterials.Clear();
        }

        public static RemotePlayerAvatar Spawn(int id, string name, string team, Vector3 spawnPos)
        {
            GameObject root = new GameObject($"RemotePlayer_{name}_{id}");
            root.transform.position = spawnPos;

            RemotePlayerAvatar avatar = root.AddComponent<RemotePlayerAvatar>();
            avatar.peerId = id;
            avatar.playerName = name;
            avatar.team = team;
            avatar._targetPos = spawnPos;

            avatar.BuildVisualAndHitboxes(team == "CT");
            return avatar;
        }

        private void BuildVisualAndHitboxes(bool isCt)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            Material matShirt = MakeMat(shader, isCt ? new Color(0.14f, 0.19f, 0.27f) : new Color(0.28f, 0.24f, 0.19f), 0.12f);
            Material matVest = MakeMat(shader, new Color(0.12f, 0.13f, 0.14f), 0.18f);
            Material matPants = MakeMat(shader, isCt ? new Color(0.16f, 0.18f, 0.22f) : new Color(0.24f, 0.23f, 0.18f), 0.10f);
            Material matHead = MakeMat(shader, isCt ? new Color(0.13f, 0.16f, 0.21f) : new Color(0.15f, 0.14f, 0.13f), 0.15f);
            Material matAccent = MakeMat(shader, isCt ? new Color(0.22f, 0.44f, 0.68f) : new Color(0.62f, 0.28f, 0.18f), 0.20f);

            _visualRoot = new GameObject("Visuals");
            _visualRoot.transform.SetParent(transform, false);

            // Body Hitbox (1x)
            GameObject bodyHit = new GameObject("RemoteBodyHitbox");
            bodyHit.transform.SetParent(_visualRoot.transform, false);
            bodyHit.transform.localPosition = new Vector3(0f, 0.70f, 0f);
            BoxCollider bc = bodyHit.AddComponent<BoxCollider>();
            bc.size = new Vector3(0.56f, 1.38f, 0.36f);
            RemoteHitbox bodyRh = bodyHit.AddComponent<RemoteHitbox>();
            bodyRh.ownerAvatar = this;
            bodyRh.isHead = false;
            bodyRh.damageMultiplier = 1f;

            // Torso, Vest, Legs
            MakePart(PrimitiveType.Cube, "Torso", _visualRoot.transform, new Vector3(0f, 1.12f, 0f), new Vector3(0.46f, 0.54f, 0.26f), matShirt);
            MakePart(PrimitiveType.Cube, "Vest", _visualRoot.transform, new Vector3(0f, 1.15f, 0.01f), new Vector3(0.49f, 0.42f, 0.30f), matVest);
            MakePart(PrimitiveType.Cube, "LegL", _visualRoot.transform, new Vector3(-0.13f, 0.45f, 0f), new Vector3(0.18f, 0.78f, 0.20f), matPants);
            MakePart(PrimitiveType.Cube, "LegR", _visualRoot.transform, new Vector3(0.13f, 0.45f, 0f), new Vector3(0.18f, 0.78f, 0.20f), matPants);
            MakePart(PrimitiveType.Cube, "Gun", _visualRoot.transform, new Vector3(0.22f, 1.16f, 0.38f), new Vector3(0.08f, 0.10f, 0.65f), matVest);

            // Head Hitbox (4x)
            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "RemoteHeadHitbox";
            head.transform.SetParent(_visualRoot.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.58f, 0f);
            head.transform.localScale = new Vector3(0.30f, 0.33f, 0.30f);
            head.GetComponent<Renderer>().sharedMaterial = matHead;
            SphereCollider sc = head.GetComponent<SphereCollider>();
            if (sc != null) sc.radius = 0.65f;
            RemoteHitbox headRh = head.AddComponent<RemoteHitbox>();
            headRh.ownerAvatar = this;
            headRh.isHead = true;
            headRh.damageMultiplier = 4f;

            // Team color headband / visor for instant friend/enemy readability
            MakePart(PrimitiveType.Cube, "TeamBand", head.transform, new Vector3(0f, 0.32f, 0.02f), new Vector3(1.06f, 0.24f, 1.06f), matAccent);
        }

        private Material MakeMat(Shader shader, Color c, float smoothness = 0.14f)
        {
            Material m = new Material(shader);
            m.color = c;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            _ownedMaterials.Add(m);
            return m;
        }

        private void MakePart(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        public void ApplyNetworkState(Vector3 pos, float yaw, bool crouch, float hp, bool alive, int k, int d)
        {
            _targetPos = pos;
            _targetYaw = yaw;
            _targetCrouch = crouch;
            health = hp;
            isAlive = alive;
            kills = k;
            deaths = d;

            if (_visualRoot != null)
            {
                _visualRoot.SetActive(alive);
            }
        }

        private void Update()
        {
            transform.position = Vector3.Lerp(transform.position, _targetPos, 16f * Time.deltaTime);
            Quaternion targetRot = Quaternion.Euler(0f, _targetYaw, 0f);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 16f * Time.deltaTime);

            if (_visualRoot != null)
            {
                float targetScaleY = _targetCrouch ? 0.70f : 1.0f;
                Vector3 s = _visualRoot.transform.localScale;
                s.y = Mathf.Lerp(s.y, targetScaleY, 12f * Time.deltaTime);
                _visualRoot.transform.localScale = s;
            }
        }
    }
}
