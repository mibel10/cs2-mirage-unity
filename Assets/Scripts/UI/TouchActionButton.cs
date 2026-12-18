using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using CS2Prototype.Core;

namespace CS2Prototype.UI
{
    public enum TouchButtonAction
    {
        Fire,
        AltFire,
        Jump,
        CrouchToggle,
        Reload,
        Interact,
        Drop,
        Swap,
        Buy,
        Pause,
        EditHud,
        Inspect
    }

    /// <summary>
    /// Pro Mobile Touch Action Button with:
    /// - Drag-to-Aim while holding right FIRE button (COD Mobile / Standoff 2 feel)
    /// - Press scale & active-state visual feedback (Crouch highlight)
    /// - Seamless drag-and-drop repositioning in Mobile HUD Edit Mode
    /// </summary>
    public class TouchActionButton : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public TouchButtonAction action;
        public bool allowDragLook; // True on right-side Fire button for aim-while-shooting!

        private RectTransform _rect;
        private Image _bgImage;
        private Color _baseColor = Color.white;
        private Vector3 _baseScale = Vector3.one;
        private int? _activePointerId;
        private bool _ownsFire, _ownsInteract;
        private static int _fireHolders, _interactHolders;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetHolders()
        {
            _fireHolders = _interactHolders = 0;
            CrossPlatformInput.TouchFireHeld = false;
            CrossPlatformInput.TouchInteractHeld = false;
            CrossPlatformInput.TouchCrouchHeld = false;
            CrossPlatformInput.TouchWalkHeld = false;
        }

        private void Awake()
        {
            _rect = GetComponent<RectTransform>();
            _bgImage = GetComponent<Image>();
            if (_bgImage != null) _baseColor = _bgImage.color;
            _baseScale = transform.localScale;
            enabled = action == TouchButtonAction.CrouchToggle;
        }

        private void Update()
        {
            if (action != TouchButtonAction.CrouchToggle || _bgImage == null || MobileHudCustomizer.IsEditMode) return;
            Color target = CrossPlatformInput.TouchCrouchToggled
                ? new Color(0.92f, 0.60f, 0.14f, _baseColor.a)
                : _baseColor;
            if ((_bgImage.color - target).maxColorComponent <= 0.01f)
            {
                if (_bgImage.color != target) _bgImage.color = target;
                return;
            }
            _bgImage.color = Color.Lerp(_bgImage.color, target, 14f * Time.unscaledDeltaTime);
        }

        public void RefreshBaseScale()
        {
            _baseScale = transform.localScale;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_activePointerId.HasValue) return;
            _activePointerId = eventData.pointerId;
            if (action == TouchButtonAction.EditHud)
            {
                MobileHudCustomizer.Instance?.ToggleEditMode();
                return;
            }

            if (MobileHudCustomizer.IsEditMode)
            {
                MobileHudCustomizer.Instance?.SelectControl(_rect);
                return;
            }

            transform.localScale = _baseScale * 0.92f;

            switch (action)
            {
                case TouchButtonAction.Fire:
                    _ownsFire = true;
                    _fireHolders++;
                    CrossPlatformInput.TouchFireHeld = true;
                    CrossPlatformInput.TouchFireDown = true;
                    break;
                case TouchButtonAction.AltFire:
                    CrossPlatformInput.TouchAltFireDown = true;
                    break;
                case TouchButtonAction.Jump:
                    CrossPlatformInput.TouchJumpDown = true;
                    break;
                case TouchButtonAction.CrouchToggle:
                    CrossPlatformInput.TouchCrouchToggled = !CrossPlatformInput.TouchCrouchToggled;
                    break;
                case TouchButtonAction.Reload:
                    CrossPlatformInput.TouchReloadDown = true;
                    break;
                case TouchButtonAction.Interact:
                    _ownsInteract = true;
                    _interactHolders++;
                    CrossPlatformInput.TouchInteractHeld = true;
                    CrossPlatformInput.TouchInteractDown = true;
                    break;
                case TouchButtonAction.Drop:
                    CrossPlatformInput.TouchDropDown = true;
                    break;
                case TouchButtonAction.Swap:
                    CrossPlatformInput.TouchSwapDown = true;
                    break;
                case TouchButtonAction.Buy:
                    CrossPlatformInput.TouchBuyDown = true;
                    break;
                case TouchButtonAction.Pause:
                    CrossPlatformInput.TouchPauseDown = true;
                    break;
                case TouchButtonAction.Inspect:
                    CrossPlatformInput.TouchInspectDown = true;
                    break;
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId != _activePointerId) return;
            if (MobileHudCustomizer.IsEditMode)
            {
                if (action != TouchButtonAction.EditHud)
                    MobileHudCustomizer.Instance?.DragSelected(eventData.delta);
                return;
            }

            if (allowDragLook && eventData.pointerId == _activePointerId)
            {
                CrossPlatformInput.TouchLookDelta += eventData.delta;
            }
        }

        private void OnDisable()
        {
            ResetButton();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) ResetButton();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) ResetButton();
        }

        public void ResetButton()
        {
            _activePointerId = null;
            transform.localScale = _baseScale;
            if (_ownsFire)
            {
                _ownsFire = false;
                _fireHolders = Mathf.Max(0, _fireHolders - 1);
                CrossPlatformInput.TouchFireHeld = _fireHolders > 0;
            }
            if (_ownsInteract)
            {
                _ownsInteract = false;
                _interactHolders = Mathf.Max(0, _interactHolders - 1);
                CrossPlatformInput.TouchInteractHeld = _interactHolders > 0;
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != _activePointerId) return;

            ResetButton();
        }

        public void OnPointerCancel(PointerEventData eventData)
        {
            if (eventData.pointerId != _activePointerId) return;

            ResetButton();
        }
    }
}
