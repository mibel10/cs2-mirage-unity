using UnityEngine;
using CS2Prototype.Audio;
using CS2Prototype.Combat;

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
        internal Vector3 LastNetworkPosition => _targetPos;
        private float _targetYaw;
        private bool _targetCrouch;
        internal float SmokeShotPoseYaw => _targetYaw;
        internal bool SmokeShotPoseCrouched => _targetCrouch;
        private GameObject _visualRoot;
        private Transform _upperBody, _heldProp;
        private Vector3 _propRest;
        private float _propKick;
        private readonly Transform[] _thighs = new Transform[2];
        private readonly Transform[] _shins = new Transform[2];
        private readonly Transform[] _boots = new Transform[2];
        private readonly Vector3[] _plantWorld = new Vector3[2];
        private readonly Vector3[] _shownFoot = new Vector3[2];
        private readonly bool[] _wasSwinging = new bool[2];
        private Vector3 _planarMotion;
        private float _stridePhase;
        private bool _hadPose;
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

            _upperBody = new GameObject("UpperBodyPose").transform;
            _upperBody.SetParent(_visualRoot.transform,false);
            _upperBody.localPosition = new Vector3(0f,.95f,0f);
            MakePart(PrimitiveType.Capsule,"Torso",_upperBody,new Vector3(0f,.17f,0f),new Vector3(.43f,.29f,.27f),matShirt,HitboxRegion.UpperChest);
            MakePart(PrimitiveType.Cube,"Vest",_upperBody,new Vector3(0f,.20f,.02f),new Vector3(.44f,.40f,.30f),matVest,HitboxRegion.UpperChest);
            for (int i=0;i<2;i++)
            {
                float side = i==0 ? -1f : 1f;
                var legRegion = i == 0 ? HitboxRegion.LeftLeg : HitboxRegion.RightLeg;
                var armRegion = i == 0 ? HitboxRegion.LeftArm : HitboxRegion.RightArm;
                _thighs[i]=MakePart(PrimitiveType.Capsule,"Thigh"+i,_visualRoot.transform,Vector3.zero,new Vector3(.17f,.20f,.18f),matPants,legRegion);
                _shins[i]=MakePart(PrimitiveType.Capsule,"Shin"+i,_visualRoot.transform,Vector3.zero,new Vector3(.14f,.20f,.16f),matPants,legRegion);
                _boots[i]=MakePart(PrimitiveType.Sphere,"Boot"+i,_visualRoot.transform,Vector3.zero,new Vector3(.16f,.12f,.25f),matVest,legRegion);
                var arm=MakePart(PrimitiveType.Capsule,"Sleeve"+i,_upperBody,new Vector3(side*.23f,.15f,.14f),
                    new Vector3(.135f,.18f,.14f),matShirt,armRegion);
                arm.localRotation=Quaternion.Euler(65,0,side*25);
                MakePart(PrimitiveType.Sphere,"Grip"+i,_upperBody,new Vector3(side*.16f,.19f,.30f),
                    new Vector3(.105f,.10f,.105f),matVest,armRegion);
            }
            _propRest = new Vector3(.17f,.23f,.42f);
            _heldProp = MakePart(PrimitiveType.Cube,"Gun",_upperBody,_propRest,new Vector3(.078f,.094f,.57f),matVest);

            // Head Hitbox (4x)
            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "RemoteHeadHitbox";
            head.transform.SetParent(_upperBody, false);
            head.transform.localPosition = new Vector3(0f, .63f, 0f);
            head.transform.localScale = new Vector3(0.30f, 0.33f, 0.30f);
            head.GetComponent<Renderer>().sharedMaterial = matHead;
            AttachRegion(head, HitboxRegion.Head);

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

        private Transform MakePart(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale,
            Material mat, HitboxRegion? region = null)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (region.HasValue) AttachRegion(go, region.Value);
            else if (go.TryGetComponent<Collider>(out var collider))
            {
                collider.enabled = false;
                Destroy(collider);
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go.transform;
        }

        private void AttachRegion(GameObject part, HitboxRegion region)
        {
            RemoteHitbox hit = part.AddComponent<RemoteHitbox>();
            hit.ownerAvatar = this;
            hit.isHead = region == HitboxRegion.Head;
            hit.damageMultiplier = HitboxMultipliers.GetMultiplier(region);
        }

        internal void PlayShotPose(SoundType sound)
        {
            if (!isAlive) return;
            float strength = sound switch
            {
                SoundType.GlockShot => .43f, SoundType.DeagleShot => .66f,
                SoundType.M4a4Shot => .52f, SoundType.Ak47Shot => .62f,
                SoundType.ScoutShot => .69f, SoundType.AwpShot => .85f, _ => 0f
            };
            _propKick = Mathf.Max(_propKick, strength);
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
            float dt = Time.deltaTime;
            if (dt < .0001f) return;
            Vector3 before = transform.position;
            bool snapped = (_targetPos-before).sqrMagnitude > 16f;
            transform.position = snapped ? _targetPos : Vector3.Lerp(before,_targetPos,1f-Mathf.Exp(-16f*dt));
            Quaternion targetRot = Quaternion.Euler(0f,_targetYaw,0f);
            transform.rotation = snapped ? targetRot : Quaternion.Slerp(transform.rotation,targetRot,1f-Mathf.Exp(-16f*dt));
            if (_visualRoot == null || !isAlive) { _hadPose=false; _planarMotion=Vector3.zero; _propKick=0f; return; }

            float y = Mathf.Lerp(_visualRoot.transform.localScale.y,_targetCrouch?.70f:1f,1f-Mathf.Exp(-12f*dt));
            _visualRoot.transform.localScale = new Vector3(1f,y,1f);
            if (snapped) { _hadPose=false; _planarMotion=Vector3.zero; }
            Vector3 moved = transform.position-before;
            moved.y=0f;
            Vector3 measured = snapped ? Vector3.zero : Vector3.ClampMagnitude(moved/dt,9f);
            _planarMotion = Vector3.Lerp(_planarMotion,measured,1f-Mathf.Exp(-10f*dt));
            AnimateStance(dt);
        }

        private void AnimateStance(float dt)
        {
            var rig = _visualRoot.transform;
            Vector3 local = transform.InverseTransformDirection(_planarMotion);
            float speed = local.magnitude;
            bool striding = speed > .32f;
            if (striding)
                _stridePhase = Mathf.Repeat(_stridePhase + dt*Mathf.Clamp(speed*0.29f,.78f,2.65f),1f);
            Vector3 heading = striding ? local/speed : Vector3.zero;
            float extension = Mathf.Lerp(.12f,.30f,Mathf.Clamp01(speed/6f));
            float blend = 1f-Mathf.Exp(-24f*dt);
            for (int i=0;i<2;i++)
            {
                float side = i==0 ? -1f : 1f;
                Vector3 neutral = new Vector3(side*.13f,.072f,0f);
                if (!_hadPose) { _plantWorld[i]=rig.TransformPoint(neutral); _shownFoot[i]=neutral; _wasSwinging[i]=false; }
                float phase = Mathf.Repeat(_stridePhase+i*.5f,1f);
                bool swing = striding && phase<.43f;
                Vector3 foot;
                if (swing)
                {
                    float arc = phase/.43f;
                    var planted = rig.InverseTransformPoint(_plantWorld[i]);
                    var next = neutral + heading*extension;
                    foot=Vector3.Lerp(planted,next,Mathf.SmoothStep(0f,1f,arc));
                    foot.y=neutral.y+Mathf.Sin(arc*Mathf.PI)*(_targetCrouch?.075f:.135f);
                }
                else if (striding)
                {
                    if (_wasSwinging[i]) _plantWorld[i]=rig.TransformPoint(_shownFoot[i]);
                    var offset=rig.InverseTransformPoint(_plantWorld[i])-neutral;
                    offset.y=0f;
                    if (offset.sqrMagnitude>.15f)
                    {
                        offset=Vector3.ClampMagnitude(offset,.36f);
                        _plantWorld[i]=rig.TransformPoint(neutral+offset);
                    }
                    foot=neutral+offset;
                }
                else
                {
                    foot=neutral;
                    _plantWorld[i]=rig.TransformPoint(neutral);
                }
                _shownFoot[i]=Vector3.Lerp(_shownFoot[i],foot,blend);
                _wasSwinging[i]=swing;

                Vector3 hip=new Vector3(side*.128f,.88f,0f);
                Vector3 ankle=_shownFoot[i]+Vector3.up*.03f;
                Vector3 knee=(hip+ankle)*.5f+Vector3.forward*(.09f+(_targetCrouch?.05f:0f));
                Bone(_thighs[i],hip,knee);
                Bone(_shins[i],knee,ankle);
                if (_boots[i]!=null)
                {
                    _boots[i].localPosition=_shownFoot[i]+Vector3.forward*.029f;
                    _boots[i].localRotation=Quaternion.Euler(swing?-9f:0f,heading.x*16f,0f);
                }
            }
            _hadPose=true;
            if (_heldProp != null)
            {
                _heldProp.localPosition = _propRest + new Vector3(0f, .012f*_propKick, -.06f*_propKick);
                _heldProp.localRotation = Quaternion.Euler(-9f*_propKick, 0f, 2f*_propKick);
            }
            _propKick *= Mathf.Exp(-16f * dt);
            if (_upperBody != null)
            {
                Quaternion lean=Quaternion.Euler(Mathf.Clamp(local.z*1.2f,-8f,8f),0f,Mathf.Clamp(-local.x*1.85f,-11f,11f));
                _upperBody.localRotation=Quaternion.Slerp(_upperBody.localRotation,lean,blend);
            }
        }

        private static void Bone(Transform bone,Vector3 a,Vector3 b)
        {
            if (bone==null) return;
            Vector3 d=b-a;
            bone.localPosition=(a+b)*.5f;
            bone.localRotation=Quaternion.FromToRotation(Vector3.up,d.normalized);
            var size=bone.localScale;
            size.y=d.magnitude*.57f;
            bone.localScale=size;
        }
    }
}
