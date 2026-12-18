using UnityEngine;

namespace CS2Prototype.UI
{
    /// <summary>
    /// Radial buy/drop layout helper. Keeps deterministic slot math for radial menus.
    /// </summary>
    public class BuyMenuRadial : MonoBehaviour
    {
        [Header("Layout")]
        [Min(1f)] public float radius = 120f;
        [Min(1)] public int slotCount = 8;

        [Header("Behavior")]
        public bool directDropToAlly = false;

        public Vector2 GetSlotPosition(int index)
        {
            if (slotCount <= 0)
                return Vector2.zero;

            int normalized = ((index % slotCount) + slotCount) % slotCount;
            float angle = (360f / slotCount) * normalized * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        public void BuyAndDropToFeet(string itemId, Vector3 allyPosition)
        {
            // Intentionally not implemented: radial buy/drop requires a server-authoritative
            // purchase + physical drop flow. Callers must not treat this as a successful action.
            Debug.LogWarning($"[BuyMenuRadial] BuyAndDropToFeet not wired (itemId='{itemId}', ally={allyPosition}).", this);
        }
    }
}
