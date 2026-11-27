using UnityEngine;
using UnityEngine.EventSystems;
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
        Pause
    }

    public class TouchActionButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public TouchButtonAction action;

        public void OnPointerDown(PointerEventData eventData)
        {
            switch (action)
            {
                case TouchButtonAction.Fire:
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
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (action == TouchButtonAction.Fire) CrossPlatformInput.TouchFireHeld = false;
            else if (action == TouchButtonAction.Interact) CrossPlatformInput.TouchInteractHeld = false;
        }
    }
}
