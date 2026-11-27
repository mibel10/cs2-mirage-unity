using UnityEngine;
using UnityEngine.EventSystems;
using CS2Prototype.Core;

namespace CS2Prototype.UI
{
    public class TouchLookPad : MonoBehaviour, IDragHandler
    {
        public void OnDrag(PointerEventData eventData)
        {
            CrossPlatformInput.TouchLookDelta += eventData.delta;
        }
    }
}
