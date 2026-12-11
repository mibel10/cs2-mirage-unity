using System.Collections.Generic;
using UnityEngine;
using CS2Prototype.Multiplayer;
using CS2Prototype.UI;

namespace CS2Prototype.Player
{
    /// <summary>
    /// Competitive Spectator Mode (1st-person & smooth 3rd-person camera) with strict team-only target filtering
    /// to prevent leaking enemy positions or HP in competitive matches.
    /// </summary>
    public class SpectatorController : MonoBehaviour
    {
        public Camera spectatorCamera;
        public bool IsSpectating { get; private set; }
        public bool IsThirdPerson { get; private set; } = true;
        public string ObservedPlayerName { get; private set; } = "";
        public float ObservedPlayerHealth { get; private set; }

        private readonly List<RemotePlayerAvatar> _eligibleTargets = new List<RemotePlayerAvatar>(8);
        private int _targetIndex;
        private string _allowedTeam = "CT";
        private HUDController _hud;
        private RemotePlayerAvatar _lastTarget;
        private float _shade;
        private string _lastPrompt;
        private readonly RaycastHit[] _obstructions=new RaycastHit[16];

        private void Awake()
        {
            _hud = FindFirstObjectByType<HUDController>(FindObjectsInactive.Include);
            if (spectatorCamera == null)
            {
                spectatorCamera = GetComponentInChildren<Camera>();
            }
        }

        public void BeginSpectating(string allowedTeam)
        {
            if (allowedTeam != "CT" && allowedTeam != "T") { StopSpectating(); return; }
            _allowedTeam = allowedTeam;
            IsSpectating = true;
            _targetIndex = 0;
            _lastTarget = null;
            _lastPrompt = null;
            _shade = 1;
            _hud?.SetSpectatorShade(1);
            RefreshEligibleTargets();
            UpdateSpectatorHud();
        }

        public void StopSpectating()
        {
            if (!IsSpectating) return;
            IsSpectating = false;
            ObservedPlayerName = "";
            ObservedPlayerHealth = 0f;
            _lastTarget = null;
            _lastPrompt = null;
            _shade=0;
            _hud?.SetSpectatorShade(0);
            _hud?.SetInteractionPrompt("");
        }

        private void LateUpdate()
        {
            if (!IsSpectating) return;
            if (spectatorCamera == null)
            {
                _hud?.SetSpectatorShade(1f);
                return;
            }

            RefreshEligibleTargets();

            // Cycle teammate targets with Mouse0 / Mouse1
            if (_eligibleTargets.Count > 1)
            {
                if (Input.GetMouseButtonDown(0))
                {
                    _targetIndex = (_targetIndex + 1) % _eligibleTargets.Count;
                }
                else if (Input.GetMouseButtonDown(1))
                {
                    _targetIndex = (_targetIndex - 1 + _eligibleTargets.Count) % _eligibleTargets.Count;
                }
            }

            // Toggle 1st-person / 3rd-person with Space
            if (Input.GetKeyDown(KeyCode.Space))
            {
                IsThirdPerson = !IsThirdPerson;
            }

            if (_eligibleTargets.Count == 0)
            {
                _lastTarget = null;
                _shade=1f;
                _hud?.SetSpectatorShade(1f);
                ObservedPlayerName = "";
                ObservedPlayerHealth = 0f;
                UpdateSpectatorHud();
                return;
            }

            _targetIndex = Mathf.Clamp(_targetIndex, 0, _eligibleTargets.Count - 1);
            RemotePlayerAvatar target = _eligibleTargets[_targetIndex];
            if (target == null) return;

            bool switched = _lastTarget != target;
            _lastTarget=target;
            ObservedPlayerName = MirageHudExtras.Plain(target.playerName,25);
            ObservedPlayerHealth = target.health;

            Transform t = target.transform;
            Vector3 eyePos = t.position + Vector3.up * (target.SmokeShotPoseCrouched ? 1.1f : 1.58f);
            Quaternion lookRot = Quaternion.Euler(8f, t.eulerAngles.y, 0f);

            Vector3 desiredPos;
            if (IsThirdPerson)
            {
                desiredPos = eyePos - (t.forward * 3.4f) + Vector3.up * .65f;
                Vector3 dir = desiredPos - eyePos;
                float dist = dir.magnitude;
                if (dist > .1f)
                    desiredPos = eyePos + dir.normalized * ClampCameraDistance(eyePos, dir.normalized, dist, t);
                Vector3 forward=eyePos+t.forward*4f-desiredPos;
                if (forward.sqrMagnitude > .001f) lookRot=Quaternion.LookRotation(forward);
            }
            else desiredPos = eyePos + t.forward * ClampCameraDistance(eyePos, t.forward, .25f, t);

            if (switched || (spectatorCamera.transform.position - desiredPos).sqrMagnitude > 16f)
            {
                // Never fly across the level (and through unrelated rooms) when changing teammate.
                _shade = 1f;
                spectatorCamera.transform.SetPositionAndRotation(desiredPos,lookRot);
            }
            else
            {
                float smooth=1f-Mathf.Exp(-(IsThirdPerson?15f:21f)*Time.unscaledDeltaTime);
                spectatorCamera.transform.position=Vector3.Lerp(spectatorCamera.transform.position,desiredPos,smooth);
                spectatorCamera.transform.rotation=Quaternion.Slerp(spectatorCamera.transform.rotation,lookRot,smooth);
            }
            _shade=Mathf.MoveTowards(_shade,0f,4.6f*Time.unscaledDeltaTime);
            _hud?.SetSpectatorShade(_shade);

            UpdateSpectatorHud();
        }

        // A saturated NonAlloc buffer can omit the wall collider, so fall back to an exact cast
        // (same pattern as BotAI.TryNearestOtherHit) instead of trusting the unblocked distance.
        private float ClampCameraDistance(Vector3 eyePos, Vector3 direction, float maxDistance, Transform target)
        {
            if (maxDistance <= .1f) return maxDistance;
            int hits = Physics.SphereCastNonAlloc(eyePos, .22f, direction, _obstructions, maxDistance, ~0, QueryTriggerInteraction.Ignore);
            float nearest = maxDistance;
            bool blocked = false;
            if (hits == _obstructions.Length)
            {
                RaycastHit[] all = Physics.SphereCastAll(eyePos, .22f, direction, maxDistance, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i].collider == null || all[i].collider.transform.IsChildOf(target)) continue;
                    nearest = Mathf.Min(nearest, all[i].distance);
                    blocked = true;
                }
                return blocked ? Mathf.Max(.04f, nearest - .16f) : Mathf.Min(maxDistance, .4f);
            }
            for (int i = 0; i < hits; i++)
            {
                var hit = _obstructions[i];
                if (hit.collider == null || hit.collider.transform.IsChildOf(target)) continue;
                nearest = Mathf.Min(nearest, hit.distance);
                blocked = true;
            }
            return blocked ? Mathf.Max(.04f, nearest - .16f) : maxDistance;
        }

        private void RefreshEligibleTargets()
        {
            _eligibleTargets.Clear();
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net == null || !net.IsOnlineActive) return;

            // Competitive anti-leak rule: ONLY allow spectating alive players on your own team!
            foreach (var kv in net.RemotePlayers)
            {
                RemotePlayerAvatar av = kv.Value;
                if (av != null && av.isAlive && av.team == _allowedTeam)
                {
                    _eligibleTargets.Add(av);
                }
            }
            _eligibleTargets.Sort((a,b) => a.peerId.CompareTo(b.peerId));
        }

        private void OnDisable() => StopSpectating();

        private void UpdateSpectatorHud()
        {
            if (_hud == null) return;
            string camMode = IsThirdPerson ? "3ª PESSOA" : "1ª PESSOA";
            string prompt = _eligibleTargets.Count > 0 && _lastTarget != null
                ? $"ESPECTANDO: {ObservedPlayerName}  ({Mathf.CeilToInt(ObservedPlayerHealth)} HP)  |  [{camMode} — ESPAÇO]  |  [CLIQUE] Trocar"
                : "ESPECTADOR  /  AGUARDANDO A PRÓXIMA RODADA";
            if (_lastPrompt == prompt) return;
            _lastPrompt=prompt;
            _hud.SetInteractionPrompt(prompt);
        }
    }
}
