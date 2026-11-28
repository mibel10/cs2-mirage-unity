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

        private void Awake()
        {
            _hud = FindFirstObjectByType<HUDController>();
            if (spectatorCamera == null)
            {
                spectatorCamera = GetComponentInChildren<Camera>();
            }
        }

        public void BeginSpectating(string allowedTeam)
        {
            _allowedTeam = allowedTeam == "T" ? "T" : "CT";
            IsSpectating = true;
            _targetIndex = 0;
            RefreshEligibleTargets();
            UpdateSpectatorHud();
        }

        public void StopSpectating()
        {
            if (!IsSpectating) return;
            IsSpectating = false;
            ObservedPlayerName = "";
            ObservedPlayerHealth = 0f;
            _hud?.SetInteractionPrompt("");
        }

        private void LateUpdate()
        {
            if (!IsSpectating || spectatorCamera == null) return;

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
                ObservedPlayerName = "Câmera Tática";
                ObservedPlayerHealth = 0f;
                UpdateSpectatorHud();
                return;
            }

            _targetIndex = Mathf.Clamp(_targetIndex, 0, _eligibleTargets.Count - 1);
            RemotePlayerAvatar target = _eligibleTargets[_targetIndex];
            if (target == null) return;

            ObservedPlayerName = target.playerName;
            ObservedPlayerHealth = target.health;

            Transform t = target.transform;
            Vector3 eyePos = t.position + Vector3.up * 1.58f;
            Quaternion lookRot = Quaternion.Euler(8f, t.eulerAngles.y, 0f);

            if (IsThirdPerson)
            {
                Vector3 desiredPos = eyePos - (t.forward * 3.4f) + Vector3.up * 0.65f;
                // Prevent camera clipping through walls
                Vector3 dir = desiredPos - eyePos;
                float dist = dir.magnitude;
                if (dist > 0.1f && Physics.SphereCast(eyePos, 0.22f, dir.normalized, out RaycastHit hit, dist, ~0, QueryTriggerInteraction.Ignore))
                {
                    desiredPos = eyePos + dir.normalized * Mathf.Max(0.5f, hit.distance - 0.15f);
                }

                spectatorCamera.transform.position = Vector3.Lerp(spectatorCamera.transform.position, desiredPos, 12f * Time.deltaTime);
                spectatorCamera.transform.rotation = Quaternion.Slerp(spectatorCamera.transform.rotation, Quaternion.LookRotation((eyePos + t.forward * 4f) - spectatorCamera.transform.position), 12f * Time.deltaTime);
            }
            else
            {
                spectatorCamera.transform.position = Vector3.Lerp(spectatorCamera.transform.position, eyePos + t.forward * 0.25f, 18f * Time.deltaTime);
                spectatorCamera.transform.rotation = Quaternion.Slerp(spectatorCamera.transform.rotation, lookRot, 18f * Time.deltaTime);
            }

            UpdateSpectatorHud();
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
        }

        private void UpdateSpectatorHud()
        {
            if (_hud == null) return;
            string camMode = IsThirdPerson ? "3ª PESSOA" : "1ª PESSOA";
            if (_eligibleTargets.Count > 0)
            {
                _hud.SetInteractionPrompt($"ESPECTANDO: {ObservedPlayerName}  ({Mathf.CeilToInt(ObservedPlayerHealth)} HP)  |  [{camMode} — ESPAÇO]  |  [CLIQUE] Trocar");
            }
            else
            {
                _hud.SetInteractionPrompt("MODO ESPECTADOR — AGUARDANDO PRÓXIMO ROUND...");
            }
        }
    }
}
