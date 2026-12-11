using System.Collections.Generic;

namespace CS2Prototype.Core
{
    public class RefundSystem
    {
        private readonly Dictionary<string, List<int>> _purchases = new Dictionary<string, List<int>>();
        public bool IsFreezeTime { get; set; } = true;

        public void RecordPurchase(string itemId, int cost)
        {
            if (string.IsNullOrWhiteSpace(itemId) || cost <= 0) return;
            if (!_purchases.TryGetValue(itemId, out var purchases))
            {
                purchases = new List<int>();
                _purchases[itemId] = purchases;
            }
            purchases.Add(cost);
        }

        public bool TryRefund(string itemId, out int refunded)
        {
            refunded = 0;
            if (!IsFreezeTime || string.IsNullOrWhiteSpace(itemId)) return false;
            if (_purchases.TryGetValue(itemId, out var purchases) && purchases.Count > 0)
            {
                int last = purchases.Count - 1;
                refunded = purchases[last];
                purchases.RemoveAt(last);
                if (purchases.Count == 0) _purchases.Remove(itemId);
                return true;
            }
            return false;
        }

        public void Clear() => _purchases.Clear();
    }
}
