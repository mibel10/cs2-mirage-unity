using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.Core
{
    /// <summary>
    /// Unified input layer combining PC Keyboard/Mouse, Xbox One Controller, and Mobile Touch Controls.
    /// </summary>
    public static class CrossPlatformInput
    {
        private static readonly HashSet<string> _missingAxes = new HashSet<string>();
        // Mobile Touch Virtual State (updated by MobileTouchControls)
        public static Vector2 TouchMoveAxis;
        public static Vector2 TouchLookDelta;
        public static bool TouchFireHeld;
        public static bool TouchFireDown;
        public static bool TouchAltFireDown;
        public static bool TouchJumpDown;
        public static bool TouchJumpHeld;
        public static bool TouchCrouchToggled;
        public static bool TouchWalkHeld;
        public static bool TouchReloadDown;
        public static bool TouchInteractHeld;
        public static bool TouchInteractDown;
        public static bool TouchDropDown;
        public static bool TouchSwapDown;
        public static bool TouchBuyDown;
        public static bool TouchPauseDown;
        public static bool TouchInspectDown;
        public static bool TouchScoreboardHeld;

        // Xbox Trigger Edge Detection
        private static bool _prevRtHeld;
        private static bool _prevLtHeld;
        private static bool _rtDownThisFrame;
        private static bool _ltDownThisFrame;
        private static int _lastTriggerFrame = -1;

        // Reflex / input buffering
        public static readonly ReflexPipeline ReflexPipeline = new CS2Prototype.Core.ReflexPipeline();
        private static float _jumpPressedAt = float.NegativeInfinity;
        private static float _firePressedAt = float.NegativeInfinity;
        private static int _jumpBufferFrame = -1;
        private static int _fireBufferFrame = -1;
        private static bool _jumpBufferedDown;
        private static bool _fireBufferedDown;
        // Mirrors PlayerMovement.jumpBufferWindow: a jump pressed slightly
        // before landing must survive until the landing slice consumes it.
        public const float JumpBufferWindowSeconds = 0.14f;

        // Optional gyroscope look (default OFF, own sensitivity/deadzone).
        // Settings UI wires its toggle/recalibrate button to SetGyroEnabled /
        // RecalibrateGyro below; devices without a gyroscope just yield zero.
        public static bool GyroEnabled { get; private set; } =
            PlayerPrefs.GetInt("CS2_Set_GyroLook", 0) == 1;
        public static float GyroSensitivity { get; private set; } =
            Mathf.Clamp(PlayerPrefs.GetFloat("CS2_Set_GyroSens", 1f), 0.1f, 3f);
        public static float GyroDeadzoneDegPerSec { get; private set; } =
            Mathf.Clamp(PlayerPrefs.GetFloat("CS2_Set_GyroDeadzone", 3f), 0f, 30f);
        public static bool GyroAvailable => SystemInfo.supportsGyroscope &&
            Input.gyro != null && Input.gyro.enabled;
        public static bool GyroCalibrating => _gyroCalibrationSamples > 0;
        private const int GyroCalibrationSampleCount = 20;
        private static Vector3 _gyroBias;
        private static Vector3 _gyroBiasSum;
        private static int _gyroCalibrationSamples;

        private static int _ignoreGameplayThroughFrame = -1;
        private static bool _waitForFireRelease;
        public static bool HasGameplayFocus => Application.isFocused &&
            Time.frameCount > _ignoreGameplayThroughFrame;

        internal static void ResetOnFocusChange()
        {
            _ignoreGameplayThroughFrame = Time.frameCount + 1;
            _jumpPressedAt = _firePressedAt = float.NegativeInfinity;
            _jumpBufferFrame = _fireBufferFrame = -1;
            _jumpBufferedDown = _fireBufferedDown = false;
            _lastTriggerFrame = -1;
            _rtDownThisFrame = _ltDownThisFrame = false;
            _waitForFireRelease = true;
            // A trigger already held while focus changes is not a fresh click.
            _prevRtHeld = _prevLtHeld = true;
            TouchMoveAxis = Vector2.zero;
            TouchFireHeld = TouchJumpHeld = TouchInteractHeld = TouchWalkHeld = TouchScoreboardHeld = false;
            TouchCrouchToggled = false;
            _gyroCalibrationSamples = 0;
            _gyroBiasSum = Vector3.zero;
            ConsumeTouchOneShots();
        }

        public static bool IsTouchUIActive => GameSettingsManager.TouchControlsMode == 1 ||
                                              (GameSettingsManager.TouchControlsMode == 0 && Application.isMobilePlatform);

        private static void UpdateXboxTriggers()
        {
            if (_lastTriggerFrame == Time.frameCount) return;
            _lastTriggerFrame = Time.frameCount;

            bool rtNow = GetAxisSafe("XboxRT") > 0.35f;
            bool ltNow = GetAxisSafe("XboxLT") > 0.35f;

            _rtDownThisFrame = rtNow && !_prevRtHeld;
            _ltDownThisFrame = ltNow && !_prevLtHeld;

            _prevRtHeld = rtNow;
            _prevLtHeld = ltNow;
        }

        public static void ConsumeTouchOneShots()
        {
            TouchLookDelta = Vector2.zero;
            TouchFireDown = false;
            TouchAltFireDown = false;
            TouchJumpDown = false;
            TouchReloadDown = false;
            TouchInteractDown = false;
            TouchDropDown = false;
            TouchSwapDown = false;
            TouchBuyDown = false;
            TouchPauseDown = false;
            TouchInspectDown = false;
        }

        public static Vector2 GetMoveAxis()
        {
            float h = Input.GetAxisRaw("Horizontal") + TouchMoveAxis.x;
            float v = Input.GetAxisRaw("Vertical") + TouchMoveAxis.y;
            Vector2 move = new Vector2(h, v);
            if (move.sqrMagnitude > 1f) move.Normalize();
            return move;
        }

        public static Vector2 GetLookDelta(float mouseSensitivity, float sensMultiplier)
        {
            // PC Mouse (ignored if touch UI is actively dragging to avoid double-input)
            float mx = IsTouchUIActive ? 0f : Input.GetAxisRaw("Mouse X") * mouseSensitivity * sensMultiplier;
            float my = IsTouchUIActive ? 0f : Input.GetAxisRaw("Mouse Y") * mouseSensitivity * sensMultiplier;

            // Xbox One Right Stick (with 0.15 deadzone)
            float rx = ApplyDeadzone(GetAxisSafe("XboxLookX"), 0.15f);
            float ry = ApplyDeadzone(GetAxisSafe("XboxLookY"), 0.15f);
            float stickSpeed = 145f * mouseSensitivity * 0.5f * sensMultiplier * Time.deltaTime;
            mx += rx * stickSpeed;
            my -= ry * stickSpeed; // Standard Y axis inversion on Xbox right stick

            // Mobile Touch Drag
            mx += TouchLookDelta.x * mouseSensitivity * 0.18f * sensMultiplier;
            my += TouchLookDelta.y * mouseSensitivity * 0.18f * sensMultiplier;

            // Optional gyroscope look (independent sens/deadzone, default OFF)
            Vector2 gyro = GetGyroLookDelta();
            mx += gyro.x;
            my += gyro.y;

            return new Vector2(mx, my);
        }

        private static bool FireRearmed()
        {
            if (!_waitForFireRelease) return true;
            bool mouseHeld = !IsTouchUIActive && Input.GetMouseButton(0);
            if (mouseHeld || _prevRtHeld || TouchFireHeld) return false;
            _waitForFireRelease = false;
            return true;
        }

        public static bool GetFireHeld()
        {
            if (!HasGameplayFocus) return false;
            UpdateXboxTriggers();
            if (!FireRearmed()) return false;
            bool mouse = !IsTouchUIActive && Input.GetMouseButton(0);
            return mouse || _prevRtHeld || TouchFireHeld;
        }

        public static bool GetFireDown()
        {
            if (!HasGameplayFocus) return false;
            if (_fireBufferFrame == Time.frameCount)
                return _fireBufferedDown;

            UpdateXboxTriggers();
            if (!FireRearmed()) return false;
            bool mouse = !IsTouchUIActive && Input.GetMouseButtonDown(0);
            bool rawDown = mouse || _rtDownThisFrame || TouchFireDown;

            float now = Time.unscaledTime;
            if (rawDown)
                _firePressedAt = now;

            bool buffered = ReflexPipeline.ProcessClick(_firePressedAt, now);
            if (buffered)
                _firePressedAt = float.NegativeInfinity;

            _fireBufferFrame = Time.frameCount;
            _fireBufferedDown = buffered;
            return _fireBufferedDown;
        }

        public static bool GetAltFireDown()
        {
            if (!HasGameplayFocus) return false;
            UpdateXboxTriggers();
            bool mouse = !IsTouchUIActive && Input.GetMouseButtonDown(1);
            return mouse || _ltDownThisFrame || TouchAltFireDown;
        }

        public static bool GetJumpDown()
        {
            if (!HasGameplayFocus) return false;
            if (_jumpBufferFrame == Time.frameCount)
                return _jumpBufferedDown;

            // Bhop scroll works in both directions (scroll down AND up).
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            bool scrollJump = KeybindManager.ScrollWheelJump && Mathf.Abs(scroll) > 0.01f;
            bool rawDown = KeybindManager.GetKeyDown(GameAction.Jump) ||
                           scrollJump ||
                           Input.GetKeyDown(KeyCode.JoystickButton0) || // Xbox A
                           TouchJumpDown;

            float now = Time.unscaledTime;
            if (rawDown)
                _jumpPressedAt = now;

            // PlayerMovement owns the generous 0.14s landing buffer; gating
            // here to the 24ms Reflex window would drop late-sampled presses.
            bool buffered = rawDown ||
                InputLatency.IsWithinBuffer(now - _jumpPressedAt, JumpBufferWindowSeconds);
            if (buffered)
                _jumpPressedAt = float.NegativeInfinity;

            _jumpBufferFrame = Time.frameCount;
            _jumpBufferedDown = buffered;
            return _jumpBufferedDown;
        }

        public static bool GetJumpHeld()
        {
            if (!HasGameplayFocus) return false;
            return KeybindManager.GetKeyHeld(GameAction.Jump) ||
                   Input.GetKey(KeyCode.JoystickButton0) || // Xbox A
                   TouchJumpHeld;
        }

        public static bool GetCrouchHeld()
        {
            return KeybindManager.GetKeyHeld(GameAction.Crouch) ||
                   Input.GetKey(KeyCode.JoystickButton1) || // Xbox B
                   TouchCrouchToggled;
        }

        public static bool GetWalkHeld()
        {
            return KeybindManager.GetKeyHeld(GameAction.Walk) ||
                   Input.GetKey(KeyCode.JoystickButton4) || // Xbox LB
                   TouchWalkHeld;
        }

        public static bool GetReloadDown(bool includeController = true)
        {
            return KeybindManager.GetKeyDown(GameAction.Reload) ||
                   (includeController && Input.GetKeyDown(KeyCode.JoystickButton2)) || // Xbox X
                   TouchReloadDown;
        }

        public static bool GetInteractHeld()
        {
            return Input.GetKey(KeyCode.E) ||
                   Input.GetKey(KeyCode.JoystickButton2) || // Xbox X (hold to defuse)
                   TouchInteractHeld;
        }

        public static bool GetInteractDown()
        {
            return Input.GetKeyDown(KeyCode.E) ||
                   Input.GetKeyDown(KeyCode.JoystickButton2) || // Xbox X
                   TouchInteractDown;
        }

        public static bool GetDropDown()
        {
            return Input.GetKeyDown(KeyCode.G) ||
                   Input.GetKeyDown(KeyCode.JoystickButton9) || // Xbox R3
                   TouchDropDown;
        }

        public static bool GetQuickSwitchDown()
        {
            return KeybindManager.GetKeyDown(GameAction.QuickSwitch) ||
                   Input.GetKeyDown(KeyCode.JoystickButton3) || // Xbox Y
                   TouchSwapDown;
        }

        public static bool GetInspectDown()
        {
            return KeybindManager.GetKeyDown(GameAction.Inspect) ||
                   Input.GetKeyDown(KeyCode.JoystickButton8) || // Xbox L3
                   TouchInspectDown;
        }

        public static bool GetBuyMenuDown()
        {
            return KeybindManager.GetKeyDown(GameAction.BuyMenu) ||
                   Input.GetKeyDown(KeyCode.JoystickButton5) || // Xbox RB
                   TouchBuyDown;
        }

        public static bool GetScoreboardHeld()
        {
            return Input.GetKey(KeyCode.Tab) ||
                   Input.GetKey(KeyCode.JoystickButton6) || // Xbox View/Back
                   TouchScoreboardHeld;
        }

        public static bool GetPauseDown()
        {
            return Input.GetKeyDown(KeyCode.Escape) ||
                   Input.GetKeyDown(KeyCode.JoystickButton7) || // Xbox Menu/Start
                   TouchPauseDown;
        }

        public static void SetGyroEnabled(bool enabled)
        {
            GyroEnabled = enabled;
            PlayerPrefs.SetInt("CS2_Set_GyroLook", enabled ? 1 : 0);
            PlayerPrefs.Save();
            if (enabled)
            {
                if (EnsureGyroEnabled()) RecalibrateGyro();
            }
            else
            {
                _gyroCalibrationSamples = 0;
                _gyroBiasSum = Vector3.zero;
                if (Input.gyro != null) Input.gyro.enabled = false;
            }
        }

        public static void SetGyroSensitivity(float sensitivity)
        {
            GyroSensitivity = float.IsNaN(sensitivity) || float.IsInfinity(sensitivity)
                ? 1f : Mathf.Clamp(sensitivity, 0.1f, 3f);
            PlayerPrefs.SetFloat("CS2_Set_GyroSens", GyroSensitivity);
            PlayerPrefs.Save();
        }

        public static void SetGyroDeadzone(float deadzoneDegPerSec)
        {
            GyroDeadzoneDegPerSec = float.IsNaN(deadzoneDegPerSec) || float.IsInfinity(deadzoneDegPerSec)
                ? 3f : Mathf.Clamp(deadzoneDegPerSec, 0f, 30f);
            PlayerPrefs.SetFloat("CS2_Set_GyroDeadzone", GyroDeadzoneDegPerSec);
            PlayerPrefs.Save();
        }

        // Settings "recalibrate" button hook: hold the device still; the next
        // GyroCalibrationSampleCount look samples average into the bias that
        // is subtracted from every rate, so a resting device does not drift.
        public static void RecalibrateGyro()
        {
            if (!GyroEnabled || !EnsureGyroEnabled()) return;
            _gyroBiasSum = Vector3.zero;
            _gyroCalibrationSamples = GyroCalibrationSampleCount;
        }

        private static bool EnsureGyroEnabled()
        {
            if (!SystemInfo.supportsGyroscope || Input.gyro == null) return false;
            if (!Input.gyro.enabled) Input.gyro.enabled = true;
            return Input.gyro.enabled;
        }

        private static Vector2 GetGyroLookDelta()
        {
            if (!GyroEnabled || !HasGameplayFocus) return Vector2.zero;
            if (!EnsureGyroEnabled()) return Vector2.zero;
            Vector3 rate = Input.gyro.rotationRateUnbiased;
            if (!IsFinite(rate)) return Vector2.zero;
            if (_gyroCalibrationSamples > 0)
            {
                _gyroBiasSum += rate;
                if (--_gyroCalibrationSamples == 0)
                    _gyroBias = _gyroBiasSum / GyroCalibrationSampleCount;
                return Vector2.zero;
            }
            return GyroLookFromRates(rate, Screen.orientation, GyroSensitivity,
                GyroDeadzoneDegPerSec, _gyroBias, Time.deltaTime);
        }

        // Device-natural axes (+X right, +Y along the top edge, +Z out of the
        // screen toward the viewer) mapped per screen orientation to the
        // world-up (yaw) and player-right (pitch) angular-rate components.
        // A right turn / tilt-up is a negative world-axis rate, matching the
        // mouse convention PlayerMovement applies (positive X = turn right,
        // positive Y = look up), hence both components are negated.
        internal static Vector2 GyroLookFromRates(Vector3 rateRadPerSec, ScreenOrientation orientation,
            float sensitivity, float deadzoneDegPerSec, Vector3 biasRadPerSec, float deltaTime)
        {
            if (deltaTime <= 0f || sensitivity <= 0f || !IsFinite(rateRadPerSec) ||
                !IsFinite(biasRadPerSec) || float.IsNaN(deadzoneDegPerSec) ||
                float.IsInfinity(deadzoneDegPerSec))
                return Vector2.zero;
            Vector3 r = (rateRadPerSec - biasRadPerSec) * Mathf.Rad2Deg;
            Vector2 axisRates = orientation switch
            {
                ScreenOrientation.LandscapeRight => new Vector2(-r.x, r.y),
                ScreenOrientation.LandscapeLeft => new Vector2(r.x, -r.y),
                ScreenOrientation.PortraitUpsideDown => new Vector2(-r.y, -r.x),
                _ => new Vector2(r.y, r.x)
            };
            float yawRate = ApplyDeadzone(axisRates.x, deadzoneDegPerSec);
            float pitchRate = ApplyDeadzone(axisRates.y, deadzoneDegPerSec);
            return new Vector2(-yawRate, -pitchRate) * (sensitivity * deltaTime);
        }

        private static bool IsFinite(Vector3 v) =>
            !(float.IsNaN(v.x) || float.IsInfinity(v.x) ||
              float.IsNaN(v.y) || float.IsInfinity(v.y) ||
              float.IsNaN(v.z) || float.IsInfinity(v.z));

        private static float ApplyDeadzone(float val, float dz)
        {
            return Mathf.Abs(val) < dz ? 0f : val;
        }

        private static float GetAxisSafe(string axisName)
        {
            if (string.IsNullOrEmpty(axisName) || _missingAxes.Contains(axisName)) return 0f;
            try { return Input.GetAxisRaw(axisName); }
            catch
            {
                _missingAxes.Add(axisName);
                return 0f;
            }
        }
    }
}
