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
            float angle = (360f / slotCount) * index * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        public void BuyAndDropToFeet(string itemId, Vector3 allyPosition)
        {
            // Hooked by GameManager economy; placeholder for radial shortcut.
            directDropToAlly = true;
        }
    }
}