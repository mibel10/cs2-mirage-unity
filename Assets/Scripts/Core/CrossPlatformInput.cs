using UnityEngine;

namespace CS2Prototype.Core
{
    /// <summary>
    /// Unified input layer combining PC Keyboard/Mouse, Xbox One Controller, and Mobile Touch Controls.
    /// </summary>
    public static class CrossPlatformInput
    {
        // Mobile Touch Virtual State (updated by MobileTouchControls)
        public static Vector2 TouchMoveAxis;
        public static Vector2 TouchLookDelta;
        public static bool TouchFireHeld;
        public static bool TouchFireDown;
        public static bool TouchAltFireDown;
        public static bool TouchJumpDown;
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
            TouchFireHeld = TouchInteractHeld = TouchWalkHeld = TouchScoreboardHeld = false;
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

            bool scrollJump = KeybindManager.ScrollWheelJump && Input.GetAxis("Mouse ScrollWheel") < -0.01f;
            bool rawDown = KeybindManager.GetKeyDown(GameAction.Jump) ||
                           scrollJump ||
                           Input.GetKeyDown(KeyCode.JoystickButton0) || // Xbox A
                           TouchJumpDown;

            float now = Time.unscaledTime;
            if (rawDown)
                _jumpPressedAt = now;

            bool buffered = ReflexPipeline.ProcessClick(_jumpPressedAt, now);
            if (buffered)
                _jumpPressedAt = float.NegativeInfinity;

            _jumpBufferFrame = Time.frameCount;
            _jumpBufferedDown = buffered;
            return _jumpBufferedDown;
        }

        public static bool GetCrouchHeld()
        {
            return KeybindManager.GetKeyHeld(GameAction.Crouch) ||
                   Input.GetKey(KeyCode.C) ||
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

        private static float ApplyDeadzone(float val, float dz)
        {
            return Mathf.Abs(val) < dz ? 0f : val;
        }

        private static float GetAxisSafe(string axisName)
        {
            try { return Input.GetAxisRaw(axisName); }
            catch { return 0f; }
        }
    }
}
