using UnityEngine;
using UnityEngine.UI;
using CS2Prototype.Core;
using CS2Prototype.Weapons;

namespace CS2Prototype.UI
{
    /// <summary>
    /// Drives the Mobile Touch UI visibility, saved custom layout loading, and per-frame one-shot reset.
    /// </summary>
    public class MobileTouchControls : MonoBehaviour
    {
        public GameObject touchRoot;

        private Text _autoFireLabel;
        private Text _scopeScaleLabel;
        private Text _gyroLabel;
        private WeaponController _weapon;

        private void Start()
        {
            GameSettingsManager.OnSettingsChanged += RefreshVisibility;
            EnsureScopeButtons();
            RefreshVisibility();
        }

        private void OnDestroy()
        {
            GameSettingsManager.OnSettingsChanged -= RefreshVisibility;
        }

        private void LateUpdate()
        {
            CrossPlatformInput.ConsumeTouchOneShots();
        }

        public void RefreshVisibility()
        {
            if (touchRoot != null)
            {
                touchRoot.SetActive(CrossPlatformInput.IsTouchUIActive);
            }
            RefreshScopeButtons();
        }

        // In-game toggles for the scoped-weapon accessibility settings, created
        // in code with the same button helper as the settings screen and placed
        // under the COMPRAR touch button. The settings themselves apply on any
        // platform (mouse/gamepad/touch all feed CrossPlatformInput.GetFireHeld);
        // the buttons are visible wherever the touch UI is shown, including
        // desktop with Touch UI forced ON.
        private void EnsureScopeButtons()
        {
            if (touchRoot == null || touchRoot.transform.Find("Touch_AutoFireScope") != null) return;
            Font font = touchRoot.GetComponentInChildren<Text>(true)?.font;
            _autoFireLabel = MirageHudSettings.Button(touchRoot.transform, "Touch_AutoFireScope", font,
                new Vector2(-95f, -150f), new Vector2(176f, 44f), ToggleAutoFire, new Vector2(1f, 1f));
            _scopeScaleLabel = MirageHudSettings.Button(touchRoot.transform, "Touch_ScopeScale", font,
                new Vector2(-95f, -202f), new Vector2(176f, 44f), CycleScopeScale, new Vector2(1f, 1f));
            _gyroLabel = MirageHudSettings.Button(touchRoot.transform, "Touch_GyroLook", font,
                new Vector2(-95f, -254f), new Vector2(176f, 44f), ToggleGyro, new Vector2(1f, 1f));
            MirageHudSettings.Button(touchRoot.transform, "Touch_GyroCalibrate", font,
                new Vector2(-95f, -306f), new Vector2(176f, 44f), RecalibrateGyro, new Vector2(1f, 1f)).text = "CALIBRAR GIRO";
        }

        private void ToggleGyro()
        {
            CrossPlatformInput.SetGyroEnabled(!CrossPlatformInput.GyroEnabled);
            RefreshScopeButtons();
        }

        private void RecalibrateGyro()
        {
            CrossPlatformInput.RecalibrateGyro();
            RefreshScopeButtons();
        }

        private void ToggleAutoFire()
        {
            WeaponController weapon = ResolveWeapon();
            bool current = weapon != null ? weapon.AutoFireEnabled : WeaponController.LoadAutoFireEnabled();
            if (weapon != null) weapon.SetAutoFireEnabled(!current);
            else WeaponController.SaveAutoFireEnabled(!current);
            RefreshScopeButtons();
        }

        private void CycleScopeScale()
        {
            WeaponController weapon = ResolveWeapon();
            if (weapon != null) weapon.CycleScopeScale();
            else WeaponController.SaveScopeScale(
                WeaponController.CycleScopeScaleValue(WeaponController.LoadScopeScale()));
            RefreshScopeButtons();
        }

        private void RefreshScopeButtons()
        {
            if (_autoFireLabel == null && _scopeScaleLabel == null) return;
            WeaponController weapon = ResolveWeapon();
            bool autoFire = weapon != null ? weapon.AutoFireEnabled : WeaponController.LoadAutoFireEnabled();
            float scale = weapon != null ? weapon.ScopeScale : WeaponController.LoadScopeScale();
            if (_autoFireLabel != null) _autoFireLabel.text = autoFire ? "AUTO-MIRA AWP: SIM" : "AUTO-MIRA AWP: NÃO";
            if (_scopeScaleLabel != null) _scopeScaleLabel.text = "MIRA ×" + scale.ToString("0.##");
            if (_gyroLabel != null) _gyroLabel.text = CrossPlatformInput.GyroEnabled ? "GIRO: SIM" : "GIRO: NÃO";
        }

        private WeaponController ResolveWeapon()
        {
            if (_weapon == null) _weapon = FindFirstObjectByType<WeaponController>();
            return _weapon;
        }
    }
}
