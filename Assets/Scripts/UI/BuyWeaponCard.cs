using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CS2Prototype.UI
{
    public sealed class BuyWeaponCard : MonoBehaviour, IPointerEnterHandler, ISelectHandler
    {
        private Action preview;
        public void Bind(Action action) => preview = action;
        public void OnPointerEnter(PointerEventData data) => preview?.Invoke();
        public void OnSelect(BaseEventData data) => preview?.Invoke();
    }
}
