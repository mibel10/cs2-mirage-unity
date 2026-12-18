using UnityEngine;
using UnityEngine.UI;
using CS2Prototype.Core;
using CS2Prototype.Weapons;

namespace CS2Prototype.UI
{
    /// <summary>
    /// Drives mobile touch UI visibility and runtime quick-access scope/gyro controls.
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
                touchRoot.SetActive(CrossPlatformInput.IsTouchUIActive);
            RefreshScopeButtons();
        }

        private void EnsureScopeButtons()
        {
            if (touchRoot == null || touchRoot.transform.Find("Touch_AutoFireScope") != null) return;

            Font font = touchRoot.GetComponentInChildren<Text>(true) != null
                ? touchRoot.GetComponentInChildren<Text>(true).font
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            const float x = -108f;
            const float width = 190f;
            const float height = 42f;
            const float topY = -156f;
            const float step = 50f;
            Vector2 anchor = new Vector2(1f, 1f);

            _autoFireLabel = CreateCompactButton(font, "Touch_AutoFireScope", new Vector2(x, topY), new Vector2(width, height), anchor, ToggleAutoFire);
            _scopeScaleLabel = CreateCompactButton(font, "Touch_ScopeScale", new Vector2(x, topY - step), new Vector2(width, height), anchor, CycleScopeScale);
            _gyroLabel = CreateCompactButton(font, "Touch_GyroLook", new Vector2(x, topY - (step * 2f)), new Vector2(width, height), anchor, ToggleGyro);
            Text calibrate = CreateCompactButton(font, "Touch_GyroCalibrate", new Vector2(x, topY - (step * 3f)), new Vector2(width, height), anchor, RecalibrateGyro);
            calibrate.text = "CALIBRAR GIRO";

            StyleScopeLabel(_autoFireLabel, new Color(0.20f, 0.62f, 0.36f, 0.92f));
            StyleScopeLabel(_scopeScaleLabel, new Color(0.20f, 0.46f, 0.78f, 0.92f));
            StyleScopeLabel(_gyroLabel, new Color(0.56f, 0.42f, 0.78f, 0.92f));
            StyleScopeLabel(calibrate, new Color(0.45f, 0.45f, 0.48f, 0.92f));
        }

        private Text CreateCompactButton(Font font, string name, Vector2 anchoredPos, Vector2 size, Vector2 anchor, UnityEngine.Events.UnityAction onClick)
        {
            Text label = MirageHudSettings.Button(touchRoot.transform, name, font, anchoredPos, size, onClick, anchor);
            if (label == null) return null;

            label.alignment = TextAnchor.MiddleCenter;
            label.fontSize = 18;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 12;
            label.resizeTextMaxSize = 18;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;

            RectTransform rt = label.rectTransform;
            rt.offsetMin = new Vector2(10f, 6f);
            rt.offsetMax = new Vector2(-10f, -6f);

            return label;
        }

        private static void StyleScopeLabel(Text label, Color tint)
        {
            if (label == null) return;
            Image bg = label.transform.parent != null ? label.transform.parent.GetComponent<Image>() : null;
            if (bg != null)
                bg.color = tint;

            Outline outline = label.GetComponent<Outline>();
            if (outline == null) outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.65f);
            outline.effectDistance = new Vector2(1f, -1f);

            Shadow shadow = label.gameObject.GetComponent<Shadow>();
            if (shadow == null) shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
            shadow.effectDistance = new Vector2(0f, -1f);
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
            if (_autoFireLabel == null && _scopeScaleLabel == null && _gyroLabel == null) return;

            WeaponController weapon = ResolveWeapon();
            bool autoFire = weapon != null ? weapon.AutoFireEnabled : WeaponController.LoadAutoFireEnabled();
            float scale = weapon != null ? weapon.ScopeScale : WeaponController.LoadScopeScale();

            if (_autoFireLabel != null)
                _autoFireLabel.text = autoFire ? "AUTO-MIRA AWP: LIGADO" : "AUTO-MIRA AWP: DESLIGADO";

            if (_scopeScaleLabel != null)
                _scopeScaleLabel.text = "ESCALA DA MIRA: " + scale.ToString("0.##") + "x";

            if (_gyroLabel != null)
                _gyroLabel.text = CrossPlatformInput.GyroEnabled ? "GIROSCOPIO: LIGADO" : "GIROSCOPIO: DESLIGADO";
        }

        private WeaponController ResolveWeapon()
        {
            if (_weapon == null) _weapon = FindFirstObjectByType<WeaponController>();
            return _weapon;
        }
    }
}
