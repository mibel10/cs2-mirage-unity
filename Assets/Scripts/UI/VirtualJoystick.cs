using UnityEngine;
using UnityEngine.EventSystems;
using CS2Prototype.Core;

namespace CS2Prototype.UI
{
    /// <summary>
    /// Pro Mobile Dynamic Floating Joystick (Standoff 2 / COD Mobile style):
    /// - Snaps to wherever your left thumb touches inside the left touch zone
    /// - Follows thumb smoothly if dragged beyond maxRadius (dynamic follow)
    /// - Analog Walk vs Run threshold (light push = silent walk, full push = run)
    /// - Multi-touch pointer isolation & HUD customizer support (Dynamic / Fixed mode)
    /// </summary>
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public RectTransform background;
        public RectTransform handle;
        public CanvasGroup visualGroup;
        public float maxRadius = 72f;
        public float deadzone = 0.12f;
        public float walkThreshold = 0.44f;
        public bool dynamicMode = true;
        public float idleAlpha = 0.42f;
        public float activeAlpha = 0.92f;

        private RectTransform _zoneRect;
        private Vector2 _homeAnchoredPos;
        private bool _homeInitialized;
        private int _activePointerId = -1;
        private Vector2 _dragOriginLocal;
        private bool _isDragging;

        private void Awake()
        {
            _zoneRect = GetComponent<RectTransform>();
            CaptureHomePosition();
        }

        private void CaptureHomePosition()
        {
            if (!_homeInitialized && background != null)
            {
                _homeAnchoredPos = background.anchoredPosition;
                _homeInitialized = true;
            }
        }

        public void SetHomePosition(Vector2 anchoredPos)
        {
            _homeAnchoredPos = anchoredPos;
            _homeInitialized = true;
            if (!_isDragging && background != null)
            {
                background.anchoredPosition = _homeAnchoredPos;
            }
        }

        public Vector2 GetHomePosition()
        {
            CaptureHomePosition();
            return _homeAnchoredPos;
        }

        private void OnDisable()
        {
            ResetJoystick();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) ResetJoystick();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) ResetJoystick();
        }

        public float opacityMultiplier = 1f;

        private void Update()
        {
            if (visualGroup != null && !MobileHudCustomizer.IsEditMode)
            {
                float targetAlpha = (_isDragging ? activeAlpha : idleAlpha) * opacityMultiplier;
                visualGroup.alpha = Mathf.Lerp(visualGroup.alpha, targetAlpha, 14f * Time.unscaledDeltaTime);
            }
            if (!_isDragging && background != null && _homeInitialized && !MobileHudCustomizer.IsEditMode)
            {
                background.anchoredPosition = Vector2.Lerp(background.anchoredPosition, _homeAnchoredPos, 16f * Time.unscaledDeltaTime);
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (MobileHudCustomizer.IsEditMode)
            {
                MobileHudCustomizer.Instance?.SelectControl(background);
                return;
            }
            if (_activePointerId != -1) return;

            CaptureHomePosition();
            _activePointerId = eventData.pointerId;
            _isDragging = true;

            if (dynamicMode && background != null && _zoneRect != null)
            {
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_zoneRect, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
                {
                    background.anchoredPosition = localPt;
                    _dragOriginLocal = localPt;
                }
            }
            else if (background != null)
            {
                _dragOriginLocal = background.anchoredPosition;
            }

            OnDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (MobileHudCustomizer.IsEditMode)
            {
                MobileHudCustomizer.Instance?.DragSelected(eventData.delta);
                if (background != null) _homeAnchoredPos = background.anchoredPosition;
                return;
            }
            if (eventData.pointerId != _activePointerId || _zoneRect == null) return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_zoneRect, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
                return;

            Vector2 delta = localPt - _dragOriginLocal;
            float scaledMax = maxRadius * (background != null ? background.localScale.x : 1f);
            float dist = delta.magnitude;

            // Dynamic follow: if thumb slides past maxRadius, gently pull base along!
            if (dynamicMode && dist > scaledMax && background != null)
            {
                Vector2 excess = delta.normalized * (dist - scaledMax);
                _dragOriginLocal += excess;
                background.anchoredPosition = _dragOriginLocal;
                delta = localPt - _dragOriginLocal;
            }

            Vector2 clamped = Vector2.ClampMagnitude(delta, scaledMax);
            if (handle != null)
            {
                float invScale = background != null && background.localScale.x > 0.01f ? (1f / background.localScale.x) : 1f;
                handle.anchoredPosition = clamped * invScale;
            }

            Vector2 normalized = scaledMax > 0.01f ? (clamped / scaledMax) : Vector2.zero;
            float mag = normalized.magnitude;

            if (mag < deadzone)
            {
                CrossPlatformInput.TouchMoveAxis = Vector2.zero;
                CrossPlatformInput.TouchWalkHeld = false;
            }
            else
            {
                float remapped = Mathf.InverseLerp(deadzone, 1f, mag);
                CrossPlatformInput.TouchMoveAxis = normalized.normalized * remapped;
                CrossPlatformInput.TouchWalkHeld = remapped < walkThreshold;
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            // uGUI also calls this for canceled touches. An owned pointer
            // must release even if the HUD entered edit mode during its hold.
            if (eventData.pointerId != _activePointerId) return;
            ResetJoystick();
        }

        public void OnPointerCancel(PointerEventData eventData)
        {
            if (eventData.pointerId != _activePointerId) return;
            ResetJoystick();
        }

        public void ResetJoystick()
        {
            _activePointerId = -1;
            _isDragging = false;
            if (handle != null) handle.anchoredPosition = Vector2.zero;
            CrossPlatformInput.TouchMoveAxis = Vector2.zero;
            CrossPlatformInput.TouchWalkHeld = false;
        }
    }
}
