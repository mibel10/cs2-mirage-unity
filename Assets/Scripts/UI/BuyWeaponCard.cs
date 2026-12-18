using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CS2Prototype.UI
{
    /// <summary>
    /// Lightweight hover/select relay for buy-menu catalog cards.
    /// Keeps preview binding decoupled from button click wiring.
    /// </summary>
    public sealed class BuyWeaponCard : MonoBehaviour, IPointerEnterHandler, ISelectHandler
    {
        private Action _preview;

        public void Bind(Action action)
        {
            _preview = action;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _preview?.Invoke();
        }

        public void OnSelect(BaseEventData eventData)
        {
            _preview?.Invoke();
        }
    }
}
