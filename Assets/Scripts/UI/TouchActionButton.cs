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
    /// Mobile touch action button with polished press feedback, aim-while-holding-fire drag,
    /// and HUD edit-mode drag support. Visual behavior is code-driven so it works without prefab changes.
    /// </summary>
    public class TouchActionButton : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IPointerCancelHandler
    {
        public TouchButtonAction action;
        public bool allowDragLook;

        private static readonly Color ActiveToggleColor = new Color(0.98f, 0.72f, 0.22f, 1f);
        private static readonly Color PressedTint = new Color(0.82f, 0.90f, 1f, 1f);

        private RectTransform _rect;
        private Image _bgImage;
        private Color _baseColor = Color.white;
        private Vector3 _baseScale = Vector3.one;
        private int? _activePointerId;
        private bool _ownsFire;
        private bool _ownsInteract;
        private bool _pressedVisual;
        private static int _fireHolders;
        private static int _interactHolders;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetHolders()
        {
            _fireHolders = 0;
            _interactHolders = 0;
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
        }

        private void Update()
        {
            bool editMode = MobileHudCustomizer.IsEditMode;
            float dt = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);

            Vector3 targetScale = _baseScale;
            if (_pressedVisual && !editMode)
                targetScale = _baseScale * 0.9f;
            else if (editMode && _activePointerId.HasValue)
                targetScale = _baseScale * 1.04f;

            transform.localScale = Vector3.Lerp(transform.localScale, targetScale, dt);

            if (_bgImage == null) return;

            Color targetColor = _baseColor;
            if (action == TouchButtonAction.CrouchToggle && CrossPlatformInput.TouchCrouchToggled)
            {
                targetColor = Color.Lerp(_baseColor, ActiveToggleColor, 0.72f);
                targetColor.a = _baseColor.a;
            }
            if (_pressedVisual && !editMode)
            {
                float a = targetColor.a;
                targetColor = Color.Lerp(targetColor, PressedTint, 0.28f);
                targetColor.a = a;
            }

            _bgImage.color = Color.Lerp(_bgImage.color, targetColor, dt);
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
                _pressedVisual = true;
                MobileHudCustomizer.Instance?.ToggleEditMode();
                return;
            }

            if (MobileHudCustomizer.IsEditMode)
            {
                MobileHudCustomizer.Instance?.SelectControl(_rect);
                _pressedVisual = true;
                return;
            }

            _pressedVisual = true;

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
            if (!_activePointerId.HasValue || eventData.pointerId != _activePointerId.Value) return;

            if (MobileHudCustomizer.IsEditMode)
            {
                if (action != TouchButtonAction.EditHud)
                    MobileHudCustomizer.Instance?.DragSelected(eventData.delta);
                return;
            }

            if (allowDragLook)
                CrossPlatformInput.TouchLookDelta += eventData.delta;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_activePointerId.HasValue || eventData.pointerId != _activePointerId.Value) return;
            ResetButton();
        }

        public void OnPointerCancel(PointerEventData eventData)
        {
            if (!_activePointerId.HasValue || eventData.pointerId != _activePointerId.Value) return;
            ResetButton();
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
            _pressedVisual = false;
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
    }
}
