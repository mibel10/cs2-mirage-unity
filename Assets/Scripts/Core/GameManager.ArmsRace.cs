using UnityEngine;
using CS2Prototype.Weapons;

namespace CS2Prototype.Core
{
    public partial class GameManager
    {
        private int _armsRaceLevel;

        private static readonly WeaponId[] ArmsRaceSequence =
        {
            WeaponId.Glock,
            WeaponId.Deagle,
            WeaponId.AutoPistol,
            WeaponId.SilencedPistol,
            WeaponId.Shotgun,
            WeaponId.SilencedSMG,
            WeaponId.MP7,
            WeaponId.M4A4,
            WeaponId.AK47,
            WeaponId.Scout,
            WeaponId.AWP,
            WeaponId.LMG,
            WeaponId.Knife
        };

        public void StartArmsRace()
        {
            IsTrainingMode = false;
            IsOnlineMatch = false;
            CurrentGameMode = GameMode.ArmsRace;
            ActiveModeRules = GameModeRules.ForMode(GameMode.ArmsRace);
            _armsRaceLevel = 0;
            _roundActive = true;
            CurrentRoundPhase = LocalRoundPhase.Live;
            _matchSessionRunning = true;
            _playerTeam = "CT";
            _hud?.ShowWarningToast("ARMS RACE: progrida a cada kill", new Color(1f, 0.78f, 0.28f), 3f);
            if (_weaponController != null)
            {
                _weaponController.ResetToPistolOnly();
                GiveArmsRaceWeapon();
            }
            if (_playerMovement != null) _playerMovement.SetInputEnabled(true);
        }

        private void GiveArmsRaceWeapon()
        {
            if (_weaponController == null) return;
            WeaponId id = ArmsRaceSequence[Mathf.Clamp(_armsRaceLevel, 0, ArmsRaceSequence.Length - 1)];
            _weaponController.ResetToPistolOnly();
            if (id != WeaponId.Glock && id != WeaponId.Knife)
                _weaponController.GiveWeapon(id, true);
            else if (id == WeaponId.Knife)
                _weaponController.GiveWeapon(WeaponId.Knife, true);
            _weaponController.RefillAllAmmo();
            _hud?.UpdateWeaponInfo(_weaponController.ActiveWeaponDisplayName, 0, 0, id == WeaponId.Knife);
            _hud?.ShowWarningToast($"ARMS RACE {Mathf.Min(_armsRaceLevel + 1, ArmsRaceSequence.Length)}/{ArmsRaceSequence.Length}: {_weaponController.ActiveWeaponDisplayName}", new Color(0.45f, 0.95f, 1f), 2.2f);
        }

        private void AdvanceArmsRaceWeapon()
        {
            if (CurrentGameMode != GameMode.ArmsRace) return;
            _armsRaceLevel++;
            if (_armsRaceLevel >= ArmsRaceSequence.Length)
            {
                _hud?.ShowWarningToast("ARMS RACE VENCIDA!", new Color(0.35f, 1f, 0.55f), 4f);
                _armsRaceLevel = ArmsRaceSequence.Length - 1;
                return;
            }
            GiveArmsRaceWeapon();
        }
    }
}
