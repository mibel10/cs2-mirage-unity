using System.Collections.Generic;

namespace CS2Prototype.Core
{
    public class RefundSystem
    {
        private readonly Dictionary<string, int> _purchases = new Dictionary<string, int>();
        public bool IsFreezeTime { get; set; } = true;

        public void RecordPurchase(string itemId, int cost) => _purchases[itemId] = cost;

        public bool TryRefund(string itemId, out int refunded)
        {
            refunded = 0;
            if (!IsFreezeTime) return false;
            if (_purchases.TryGetValue(itemId, out int cost))
            {
                refunded = cost;
                _purchases.Remove(itemId);
                return true;
            }
            return false;
        }

        public void Clear() => _purchases.Clear();
    }
}