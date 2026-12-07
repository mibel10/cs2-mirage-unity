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
        private CS2Prototype.Player.MirageOperatorModel _operatorModel;
        private Vector3 _planarMotion;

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
            _visualRoot = new GameObject("Visuals");
            _visualRoot.transform.SetParent(transform, false);
            _operatorModel = _visualRoot.AddComponent<CS2Prototype.Player.MirageOperatorModel>();
            _operatorModel.Build(isCt, AttachRegion);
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
            _operatorModel?.PulseShot(strength);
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
            if (_visualRoot == null || !isAlive) { _planarMotion=Vector3.zero; return; }

            float y = Mathf.Lerp(_visualRoot.transform.localScale.y,_targetCrouch?.70f:1f,1f-Mathf.Exp(-12f*dt));
            _visualRoot.transform.localScale = new Vector3(1f,y,1f);
            if (snapped) _planarMotion=Vector3.zero;
            Vector3 moved = transform.position-before;
            moved.y=0f;
            Vector3 measured = snapped ? Vector3.zero : Vector3.ClampMagnitude(moved/dt,9f);
            _planarMotion = Vector3.Lerp(_planarMotion,measured,1f-Mathf.Exp(-10f*dt));
            _operatorModel?.SetMotion(_planarMotion);
        }
    }
}
