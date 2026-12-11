using UnityEngine;
using UnityEngine.EventSystems;
using CS2Prototype.Core;

namespace CS2Prototype.UI
{
    /// <summary>
    /// Multi-touch safe right-side camera aim pad (tracks its own pointerId so simultaneous thumb touches never cause view jumps).
    /// </summary>
    public class TouchLookPad : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IPointerCancelHandler
    {
        private int _activePointerId = -1;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (MobileHudCustomizer.IsEditMode) return;
            if (_activePointerId == -1) _activePointerId = eventData.pointerId;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (MobileHudCustomizer.IsEditMode) return;
            if (eventData.pointerId != _activePointerId) return;
            CrossPlatformInput.TouchLookDelta += eventData.delta;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId == _activePointerId) _activePointerId = -1;
        }

        public void OnPointerCancel(PointerEventData eventData)
        {
            if (eventData.pointerId == _activePointerId) _activePointerId = -1;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) _activePointerId = -1;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) _activePointerId = -1;
        }

        private void OnDisable()
        {
            _activePointerId = -1;
        }
    }
}
