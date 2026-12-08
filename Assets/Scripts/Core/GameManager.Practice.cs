using CS2Prototype.Combat;
using CS2Prototype.Multiplayer;
using CS2Prototype.UI;
using CS2Prototype.Weapons;
using UnityEngine;

namespace CS2Prototype.Core
{
    public partial class GameManager
    {
        private PracticeTrainingController _practiceTraining;
        public PracticeTrainingController PracticeTraining => _practiceTraining;
        public TrainingArenaController ClassicPractice => IsOfflinePractice ? _trainingArena : null;

        // A stale training flag must never unlock tools on a live transport.
        public bool IsOfflinePractice => PracticeSessionRules.Allowed(IsTrainingMode, IsOnlineMatch,
            (OnlineMultiplayerManager.Instance != null && (OnlineMultiplayerManager.Instance.IsOnlineActive ||
                OnlineMultiplayerManager.Instance.IsConnecting)) ||
            (_ugsNetworkService != null && (_ugsNetworkService.IsOnlineActive || _ugsNetworkService.IsConnecting)));
        public bool CanUsePracticeTools => PracticeSessionRules.ToolsAllowed(IsOfflinePractice, Application.isFocused,
            Time.timeScale > 0f, _menuInput != null && _menuInput.IsInMenuOrPaused, _buyInput != null && _buyInput.IsOpen);
        public bool PracticePanelOpen => IsOfflinePractice && _practiceTraining != null && _practiceTraining.PanelOpen;
        public bool CanSamplePractice => CanUsePracticeTools && !PracticePanelOpen;

        private void InstallPracticeTraining()
        {
            if (_practiceTraining == null)
                _practiceTraining = GetComponent<PracticeTrainingController>() ?? gameObject.AddComponent<PracticeTrainingController>();
            _practiceTraining.Bind(this, _playerMovement, _playerHealth,
                _playerMovement != null ? _playerMovement.GetComponent<GrenadeThrowController>() : null);
        }

        private void EndPracticeTraining()
        {
            _practiceTraining?.Exit();
        }

        public void SetPracticeInputBlocked(bool blocked)
        {
            if (!IsOfflinePractice) return;
            bool dead = _playerHealth != null && _playerHealth.IsDead;
            _playerMovement?.SetMovementFrozen(blocked || dead);
            _playerMovement?.SetInputEnabled(!blocked && !dead && CanUsePracticeTools);
            _weaponController?.SetCanShoot(!blocked && !dead && CanUsePracticeTools);
            CrossPlatformInput.ResetOnFocusChange();
        }

        public bool TryChangePracticeMap(string mapId)
        {
            if (!CanUsePracticeTools || maps == null) return false;
            MapDefinition selected = null;
            foreach (var map in maps)
                if (map != null && map.mapId == mapId) { selected = map; break; }
            if (selected == null) return false;
            _trainingArena?.StopTraining();
            ClearRoundEntities();
            _practiceTraining?.BeforeMapChange();
            SelectMapById(mapId);
            Physics.SyncTransforms();
            bool reset = TryResetPracticePlayer();
            _practiceTraining?.MapChanged();
            return reset;
        }

        public bool TryCapturePracticePose(out PracticePose pose)
        {
            pose = default;
            if (!IsOfflinePractice || ActiveMap == null || _playerMovement == null) return false;
            pose = new PracticePose
            {
                feet = ActiveMap.transform.InverseTransformPoint(_playerMovement.transform.position),
                yaw = Mathf.DeltaAngle(ActiveMap.transform.eulerAngles.y, _playerMovement.transform.eulerAngles.y),
                pitch = _playerMovement.PracticeViewPitch,
                crouched = _playerMovement.IsCrouching
            };
            return pose.IsValid;
        }

        public bool TryResetPracticePlayer()
        {
            if (!CanUsePracticeTools || ActiveMap == null || playerSpawnPoint == null) return false;
            var pose = new PracticePose
            {
                feet = ActiveMap.transform.InverseTransformPoint(playerSpawnPoint.position),
                yaw = Mathf.DeltaAngle(ActiveMap.transform.eulerAngles.y, playerSpawnPoint.eulerAngles.y)
            };
            return TryRestorePracticePose(pose);
        }

        public bool TryRestorePracticePose(PracticePose pose)
        {
            if (!CanUsePracticeTools || !pose.IsValid || ActiveMap == null || _playerMovement == null) return false;
            Vector3 feet = ActiveMap.transform.TransformPoint(pose.feet);
            Physics.SyncTransforms();
            if (!PracticePoseIsClear(feet, pose.crouched)) return false;
            ClearRoundEntities();
            _playerMovement.SetObjectiveInteraction(false);
            if (!_playerMovement.RestorePracticePose(this, feet, ActiveMap.transform.eulerAngles.y + pose.yaw, pose.pitch, pose.crouched)) return false;
            _playerHealth?.ResetWithEquippedArmor(false, equipFull: true);
            _spectator?.StopSpectating();
            PlayerMoney = 16000;
            _hud?.UpdateMoney(PlayerMoney);
            // Reset is a practice action, not a weapon-stat/physics modification.
            _weaponController?.GiveWeapon(WeaponId.AK47, true);
            _hud?.ShowRoundBanner("", Color.white);
            SetPracticeInputBlocked(PracticePanelOpen);
            return true;
        }

        public bool IsPracticePoseSupported(PracticePose pose)
        {
            return IsOfflinePractice && ActiveMap != null && _playerMovement != null && pose.IsValid &&
                PracticePoseIsClear(ActiveMap.transform.TransformPoint(pose.feet), pose.crouched);
        }

        public bool TryRefreshPracticeWeapon()
        {
            if (!CanUsePracticeTools || _playerHealth == null || _playerHealth.IsDead || _weaponController == null) return false;
            _weaponController.GiveWeapon(WeaponId.AK47, true);
            return true;
        }

        public void ClearPracticeUtilities()
        {
            if (!CanUsePracticeTools) return;
            FireArea.ClearRound();
            GrenadeBehavior.ClearRound();
            GrenadeSmoke.ClearRound();
        }

        private bool PracticePoseIsClear(Vector3 feet, bool crouched)
        {
            if (!PracticeSessionRules.Bounded(feet)) return false;
            Rect bounds = ActiveMap.RadarWorldBounds;
            if (!bounds.Contains(new Vector2(feet.x, feet.z))) return false;
            if (!Physics.Raycast(feet + Vector3.up * .3f, Vector3.down, out var ground, 1.1f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || ground.normal.y < .55f ||
                ground.distance > .55f || ground.collider.GetComponentInParent<HealthSystem>() != null) return false;
            var capsule = _playerMovement.GetComponent<CharacterController>();
            float radius = capsule != null ? Mathf.Max(.05f, capsule.radius - capsule.skinWidth * .5f) : .3f;
            float height = crouched ? _playerMovement.crouchHeight : _playerMovement.standingHeight;
            foreach (var hit in Physics.OverlapCapsule(feet + Vector3.up * (radius + .10f),
                feet + Vector3.up * Mathf.Max(radius + .10f, height - radius), radius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit != null && hit != capsule && hit != ground.collider &&
                    !hit.transform.IsChildOf(_playerMovement.transform)) return false;
            return true;
        }

        public bool TryStartClassicPractice(TrainingChallengeType challenge, int difficulty)
        {
            if (!CanUsePracticeTools) return false;
            if (ActiveMap == null || ActiveMap.mapId != "training")
                if (!TryChangePracticeMap("training")) return false;
            if (_trainingArena == null) _trainingArena = FindFirstObjectByType<TrainingArenaController>();
            if (_trainingArena == null) return false;
            _trainingArena.BeginTraining(challenge, difficulty);
            return _trainingArena.IsTrainingActive;
        }

        public void StopClassicPractice()
        {
            if (IsOfflinePractice) _trainingArena?.StopTraining();
        }
    }
}
