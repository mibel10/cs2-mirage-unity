using UnityEngine;
using UnityEngine.EventSystems;
using CS2Prototype.Core;

namespace CS2Prototype.UI
{
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public RectTransform background;
        public RectTransform handle;
        public float maxRadius = 65f;

        private Vector2 _centerPos;

        public void OnPointerDown(PointerEventData eventData)
        {
            _centerPos = eventData.position;
            OnDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            Vector2 delta = eventData.position - _centerPos;
            Vector2 clamped = Vector2.ClampMagnitude(delta, maxRadius);
            if (handle != null) handle.anchoredPosition = clamped;
            CrossPlatformInput.TouchMoveAxis = clamped / maxRadius;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (handle != null) handle.anchoredPosition = Vector2.zero;
            CrossPlatformInput.TouchMoveAxis = Vector2.zero;
        }
    }
}
