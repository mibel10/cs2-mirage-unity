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

        /// <summary>True only for a host-confirmed friend/custom-room spectator (feature 126).</summary>
        public bool IsFriendSpectating { get; private set; }
        /// <summary>Team currently being observed: "CT", "T" or "ANY" (friend mode only).</summary>
        public string ObservedTeam { get; private set; } = "CT";
        /// <summary>Presentation delay in seconds (0 = live). Clamped to [0, 30].</summary>
        public float PresentationDelaySeconds => _presentationDelay;
        public const float MaxPresentationDelaySeconds = 30f;
        private bool _allowAnyTeam;
        private float _presentationDelay;

        private readonly List<RemotePlayerAvatar> _eligibleTargets = new List<RemotePlayerAvatar>(8);
        private int _targetIndex;
        private string _allowedTeam = "CT";
        private HUDController _hud;
        private RemotePlayerAvatar _lastTarget;
        private float _shade;
        private string _lastPrompt;
        private RaycastHit[] _obstructions=new RaycastHit[16];
        private double _nextSampleAt;

        private sealed class DelayedSample
        {
            public double At;
            public Vector3 Position;
            public float Yaw;
            public bool Crouched;
            public float Health;
            public string Team = "";
            public string Name = "";
        }

        private readonly Dictionary<int, List<DelayedSample>> _delayedSamples = new Dictionary<int, List<DelayedSample>>();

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
            // Post-death competitive spectate: own team only, live (no delay buffer).
            BeginSpectatingInternal(allowedTeam, false, false, 0f);
        }

        /// <summary>
        /// Friend/custom-room spectator (126): the host-confirmed team is "CT", "T" or "ANY".
        /// "ANY" is only honored when the host explicitly granted it (<paramref name="allowAnyTeam"/>);
        /// otherwise it fails closed to "CT" so a buggy/forged state cannot leak the enemy team.
        /// </summary>
        public void BeginFriendSpectating(string preferredTeam, float delaySeconds = 0f, bool allowAnyTeam = false)
        {
            BeginSpectatingInternal(preferredTeam, true, allowAnyTeam, ClampDelay(delaySeconds));
        }

        private void BeginSpectatingInternal(string team, bool friend, bool allowAnyTeam, float delaySeconds)
        {
            if (team != "CT" && team != "T" && team != "ANY") { StopSpectating(); return; }
            if (team == "ANY" && !allowAnyTeam) team = "CT";
            _allowedTeam = team;
            ObservedTeam = team;
            IsFriendSpectating = friend;
            _allowAnyTeam = allowAnyTeam;
            _presentationDelay = friend ? ClampDelay(delaySeconds) : 0f;
            _delayedSamples.Clear();
            _nextSampleAt = 0;
            IsSpectating = true;
            _targetIndex = 0;
            _lastTarget = null;
            _lastPrompt = null;
            _shade = 1;
            _hud?.SetSpectatorShade(1);
            RefreshEligibleTargets();
            UpdateSpectatorHud();
        }

        /// <summary>Sets the presentation delay (0..30s). Live when 0; clears the buffer when disabled.</summary>
        public float SetPresentationDelay(float seconds)
        {
            float clamped = ClampDelay(seconds);
            if (Mathf.Approximately(clamped, _presentationDelay)) return _presentationDelay;
            _presentationDelay = clamped;
            if (clamped <= .01f) { _delayedSamples.Clear(); _nextSampleAt = 0; }
            _lastPrompt = null;
            return clamped;
        }

        /// <summary>Friend mode only: cycles the presentation delay through 0s → 5s → 10s → 30s → 0s.</summary>
        public float CyclePresentationDelayPreset()
        {
            if (!IsFriendSpectating) return _presentationDelay;
            float next = _presentationDelay < 2.5f ? 5f : _presentationDelay < 7.5f ? 10f : _presentationDelay < 20f ? 30f : 0f;
            return SetPresentationDelay(next);
        }

        /// <summary>Friend mode only: restricts observation to one team (or "ANY" when the host granted it).</summary>
        public bool SetObservedTeam(string team)
        {
            if (!IsFriendSpectating) return false;
            if (team != "CT" && team != "T" && team != "ANY") return false;
            if (team == "ANY" && !_allowAnyTeam) team = "CT";
            if (team == ObservedTeam) return true;
            _allowedTeam = team;
            ObservedTeam = team;
            _targetIndex = 0;
            _lastTarget = null;
            _lastPrompt = null;
            _shade = 1f;
            RefreshEligibleTargets();
            UpdateSpectatorHud();
            return true;
        }

        /// <summary>Friend mode only: cycles CT -&gt; T -&gt; ANY (ANY only when granted) -&gt; CT.</summary>
        public bool CycleObservedTeam()
        {
            if (!IsFriendSpectating) return false;
            string next = ObservedTeam == "CT" ? "T" : ObservedTeam == "T" && _allowAnyTeam ? "ANY" : "CT";
            return SetObservedTeam(next);
        }

        private static float ClampDelay(float seconds) =>
            float.IsFinite(seconds) ? Mathf.Clamp(seconds, 0f, MaxPresentationDelaySeconds) : 0f;

        public void StopSpectating()
        {
            if (!IsSpectating) return;
            IsSpectating = false;
            ObservedPlayerName = "";
            ObservedPlayerHealth = 0f;
            _lastTarget = null;
            _lastPrompt = null;
            _shade=0;
            IsFriendSpectating = false;
            _allowAnyTeam = false;
            _presentationDelay = 0f;
            _delayedSamples.Clear();
            _nextSampleAt = 0;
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

            RecordDelayedSamples();
            RefreshEligibleTargets();

            // Friend spectator (126): TAB cycles the observed team (CT/T/ANY when granted).
            // Dead-spectate never cycles: its anti-leak team stays locked.
            if (IsFriendSpectating && Input.GetKeyDown(KeyCode.Tab))
            {
                CycleObservedTeam();
            }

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

            Transform t = target.transform;
            // Presentation delay (126): the camera/HUD follow the buffered sample from
            // (now - delay); target membership/aliveness stays live, so a player who just
            // died leaves the eligible list immediately even inside the delay window.
            DelayedSample sample = default;
            bool useDelay = _presentationDelay > .01f &&
                TryGetDelayedSample(target.peerId, out sample);
            Vector3 targetPos = useDelay ? sample.Position : t.position;
            float targetYaw = useDelay ? sample.Yaw : t.eulerAngles.y;
            bool sampleCrouched = useDelay ? sample.Crouched : target.SmokeShotPoseCrouched;
            Vector3 targetForward = Quaternion.Euler(0f, targetYaw, 0f) * Vector3.forward;

            ObservedPlayerName = MirageHudExtras.Plain(useDelay ? sample.Name : target.playerName,25);
            ObservedPlayerHealth = useDelay ? sample.Health : target.health;

            Vector3 eyePos = targetPos + Vector3.up * (sampleCrouched ? 1.1f : 1.58f);
            Quaternion lookRot = Quaternion.Euler(8f, targetYaw, 0f);

            Vector3 desiredPos;
            if (IsThirdPerson)
            {
                desiredPos = eyePos - (targetForward * 3.4f) + Vector3.up * .65f;
                Vector3 dir = desiredPos - eyePos;
                float dist = dir.magnitude;
                if (dist > .1f)
                    desiredPos = eyePos + dir.normalized * ClampCameraDistance(eyePos, dir.normalized, dist, t);
                Vector3 forward=eyePos+targetForward*4f-desiredPos;
                if (forward.sqrMagnitude > .001f) lookRot=Quaternion.LookRotation(forward);
            }
            else desiredPos = eyePos + targetForward * ClampCameraDistance(eyePos, targetForward, .25f, t);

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
            if (hits == _obstructions.Length && _obstructions.Length < 128)
            {
                _obstructions = new RaycastHit[_obstructions.Length * 2];
                hits = Physics.SphereCastNonAlloc(eyePos, .22f, direction, _obstructions, maxDistance, ~0, QueryTriggerInteraction.Ignore);
            }
            float nearest = maxDistance;
            bool blocked = false;
            for (int i = 0; i < hits; i++)
            {
                var hit = _obstructions[i];
                if (hit.collider == null || hit.collider.transform.IsChildOf(target)) continue;
                nearest = Mathf.Min(nearest, hit.distance);
                blocked = true;
            }
            if (!blocked && hits == _obstructions.Length)
            {
                // Rare saturated case: single raycast fallback (no alloc) to avoid clipping through walls.
                if (Physics.Raycast(eyePos, direction, out RaycastHit wallHit, maxDistance, ~0, QueryTriggerInteraction.Ignore) &&
                    wallHit.collider != null && !wallHit.collider.transform.IsChildOf(target))
                {
                    nearest = Mathf.Min(nearest, wallHit.distance);
                    blocked = true;
                }
            }
            return blocked ? Mathf.Max(.04f, nearest - .16f) : maxDistance;
        }

        // Buffer of remote presentation states sampled at 30 Hz (126). The host clock/network
        // snapshots stay live; only this spectator's presented camera/HUD lag by the delay.
        private void RecordDelayedSamples()
        {
            if (_presentationDelay <= .01f) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < _nextSampleAt) return;
            _nextSampleAt = now + 1d / 30d;
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net == null || !net.IsOnlineActive) return;
            if (_delayedSamples.Count > 32) _delayedSamples.Clear();

            double floor = now - _presentationDelay - 2d;
            foreach (var kv in net.RemotePlayers)
            {
                RemotePlayerAvatar av = kv.Value;
                if (av == null) continue;
                if (!_delayedSamples.TryGetValue(kv.Key, out var list))
                    _delayedSamples[kv.Key] = list = new List<DelayedSample>(128);
                list.Add(new DelayedSample
                {
                    At = now,
                    Position = av.transform.position,
                    Yaw = av.transform.eulerAngles.y,
                    Crouched = av.SmokeShotPoseCrouched,
                    Health = av.health,
                    Team = av.team ?? "",
                    Name = av.playerName ?? ""
                });
                int stale = 0;
                while (stale < list.Count && list[stale].At < floor) stale++;
                if (stale > 0) list.RemoveRange(0, stale);
                while (list.Count > 1500) list.RemoveAt(0);
            }
        }

        private bool TryGetDelayedSample(int peerId, out DelayedSample result)
        {
            result = null;
            if (!_delayedSamples.TryGetValue(peerId, out var list) || list.Count == 0) return false;
            double at = Time.realtimeSinceStartupAsDouble - _presentationDelay;
            if (at <= list[0].At) { result = list[0]; return true; }
            int idx = list.Count - 1;
            while (idx > 0 && list[idx].At > at) idx--;
            if (idx >= list.Count - 1 || list[idx + 1].At <= list[idx].At) { result = list[idx]; return true; }
            DelayedSample a = list[idx], b = list[idx + 1];
            float f = Mathf.Clamp01((float)((at - a.At) / (b.At - a.At)));
            result = new DelayedSample
            {
                At = at,
                Position = Vector3.Lerp(a.Position, b.Position, f),
                Yaw = Mathf.LerpAngle(a.Yaw, b.Yaw, f),
                Crouched = a.Crouched,
                Health = Mathf.Lerp(a.Health, b.Health, f),
                Team = a.Team,
                Name = a.Name
            };
            return true;
        }

        private void RefreshEligibleTargets()
        {
            _eligibleTargets.Clear();
            OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
            if (net == null || !net.IsOnlineActive) return;

            // Competitive anti-leak rule: ONLY allow spectating alive players on your own team!
            // Friend mode (126) may widen to "ANY" only with an explicit host grant (_allowAnyTeam).
            foreach (var kv in net.RemotePlayers)
            {
                RemotePlayerAvatar av = kv.Value;
                bool teamOk = _allowedTeam == "ANY" ? _allowAnyTeam : av != null && av.team == _allowedTeam;
                if (av != null && av.isAlive && teamOk)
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
            string prompt;
            if (IsFriendSpectating)
            {
                string teamLabel = ObservedTeam == "ANY" ? "TODOS" : ObservedTeam;
                prompt = _eligibleTargets.Count > 0 && _lastTarget != null
                    ? $"ESPECTANDO: {ObservedPlayerName}  ({Mathf.CeilToInt(ObservedPlayerHealth)} HP)  |  Time: {teamLabel} [TAB]  |  Atraso: {_presentationDelay:0.#}s  |  [{camMode} — ESPAÇO]  |  [CLIQUE] Trocar"
                    : $"ESPECTADOR DE AMIGO  /  TIME: {teamLabel} [TAB]  /  AGUARDANDO JOGADORES";
            }
            else
            {
                prompt = _eligibleTargets.Count > 0 && _lastTarget != null
                    ? $"ESPECTANDO: {ObservedPlayerName}  ({Mathf.CeilToInt(ObservedPlayerHealth)} HP)  |  [{camMode} — ESPAÇO]  |  [CLIQUE] Trocar"
                    : "ESPECTADOR  /  AGUARDANDO A PRÓXIMA RODADA";
            }
            if (_lastPrompt == prompt) return;
            _lastPrompt=prompt;
            _hud.SetInteractionPrompt(prompt);
        }
    }
}
