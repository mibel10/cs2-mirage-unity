using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using CS2Prototype.Core;

namespace CS2Prototype.UI
{
    /// <summary>
    /// Dynamic/fixed floating joystick for mobile movement. Supports drag-to-reposition in edit mode,
    /// smooth visual feedback, and walk/run threshold based on push magnitude.
    /// </summary>
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IPointerCancelHandler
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
        public float opacityMultiplier = 1f;

        private RectTransform _zoneRect;
        private Vector2 _homeAnchoredPos;
        private bool _homeInitialized;
        private int _activePointerId = -1;
        private Vector2 _dragOriginLocal;
        private bool _isDragging;
        private Vector3 _handleBaseScale = Vector3.one;
        private Vector3 _backgroundBaseScale = Vector3.one;

        private void Awake()
        {
            _zoneRect = GetComponent<RectTransform>();
            if (handle != null) _handleBaseScale = handle.localScale;
            if (background != null) _backgroundBaseScale = background.localScale;
            CaptureHomePosition();
        }

        private void CaptureHomePosition()
        {
            if (_homeInitialized || background == null) return;
            _homeAnchoredPos = background.anchoredPosition;
            _homeInitialized = true;
        }

        public void SetHomePosition(Vector2 anchoredPos)
        {
            _homeAnchoredPos = anchoredPos;
            _homeInitialized = true;
            if (!_isDragging && background != null)
                background.anchoredPosition = _homeAnchoredPos;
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

        private void Update()
        {
            bool editMode = MobileHudCustomizer.IsEditMode;
            float dt = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);

            if (visualGroup != null && !editMode)
            {
                float targetAlpha = (_isDragging ? activeAlpha : idleAlpha) * Mathf.Clamp(opacityMultiplier, 0.25f, 1f);
                visualGroup.alpha = Mathf.Lerp(visualGroup.alpha, targetAlpha, dt);
            }

            if (background != null && !editMode)
            {
                Vector3 targetScale = _backgroundBaseScale * (_isDragging ? 1.03f : 1f);
                background.localScale = Vector3.Lerp(background.localScale, targetScale, dt);

                if (!_isDragging && _homeInitialized)
                    background.anchoredPosition = Vector2.Lerp(background.anchoredPosition, _homeAnchoredPos, 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime));
            }

            if (handle != null && !editMode)
            {
                Vector3 targetHandle = _handleBaseScale * (_isDragging ? 1.06f : 1f);
                handle.localScale = Vector3.Lerp(handle.localScale, targetHandle, dt);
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
            float scaledMax = maxRadius * (background != null ? Mathf.Max(0.01f, background.localScale.x) : 1f);
            float dist = delta.magnitude;

            if (dynamicMode && dist > scaledMax && background != null)
            {
                Vector2 excess = delta.normalized * (dist - scaledMax);
                _dragOriginLocal += excess;
                background.anchoredPosition = _dragOriginLocal;
                delta = localPt - _dragOriginLocal;
                dist = delta.magnitude;
            }

            Vector2 clamped = dist > scaledMax ? delta / dist * scaledMax : delta;
            if (handle != null)
            {
                float invScale = background != null && Mathf.Abs(background.localScale.x) > 0.01f ? (1f / background.localScale.x) : 1f;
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
                CrossPlatformInput.TouchMoveAxis = normalized.sqrMagnitude > 0.0001f ? normalized.normalized * remapped : Vector2.zero;
                CrossPlatformInput.TouchWalkHeld = remapped < walkThreshold;
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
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
            if (handle != null)
            {
                handle.anchoredPosition = Vector2.zero;
                handle.localScale = _handleBaseScale;
            }
            if (background != null)
                background.localScale = _backgroundBaseScale;
            CrossPlatformInput.TouchMoveAxis = Vector2.zero;
            CrossPlatformInput.TouchWalkHeld = false;
        }

    }
}

