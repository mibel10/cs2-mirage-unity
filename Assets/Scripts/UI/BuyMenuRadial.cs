using UnityEngine;

namespace CS2Prototype.UI
{
    public class BuyMenuRadial : MonoBehaviour
    {
        public float radius = 120f;
        public int slotCount = 8;
        public bool directDropToAlly = false;

        public Vector2 GetSlotPosition(int index)
        {
            if (slotCount <= 0) return Vector2.zero;
            int normalized = ((index % slotCount) + slotCount) % slotCount;
            float angle = (360f / slotCount) * normalized * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        public void BuyAndDropToFeet(string itemId, Vector3 allyPosition)
        {
            // Placeholder for radial shortcut: sem compra/drop de fato; NÃO sinaliza sucesso.
            // PENDENTE (integração): implementar via GameManager.TryBuyWeapon + drop real.
        }
    }
}