using System;
using System.Collections.Generic;

namespace CS2Prototype.Core
{
    public enum UtilityType
    {
        Smoke = 0,
        Flash = 1,
        HE = 2,
        Incendiary = 3,
        Decoy = 4,
        Molotov = 5
    }

    public class UtilityInventory
    {
        public const int MaxTotal = 4;
        private static readonly Dictionary<UtilityType, int> MaxPerType = new Dictionary<UtilityType, int>
        {
            { UtilityType.Smoke, 1 },
            { UtilityType.Flash, 2 },
            { UtilityType.HE, 1 },
            { UtilityType.Incendiary, 1 },
            { UtilityType.Decoy, 1 },
            { UtilityType.Molotov, 1 }
        };

        private readonly List<UtilityType> _slots = new List<UtilityType>();

        public event Action OnInventoryChanged;

        public int Count => _slots.Count;
        public IReadOnlyList<UtilityType> Slots => _slots.ToArray();

        public bool CanAdd(UtilityType type)
        {
            if (!Enum.IsDefined(typeof(UtilityType), type)) return false;
            if (_slots.Count >= MaxTotal) return false;
            int current = 0;
            foreach (var t in _slots) if (t == type) current++;
            if (MaxPerType.TryGetValue(type, out int max) && current >= max) return false;
            return true;
        }

        public bool Add(UtilityType type)
        {
            if (!CanAdd(type)) return false;
            _slots.Add(type);
            OnInventoryChanged?.Invoke();
            return true;
        }

        public bool Remove(UtilityType type)
        {
            bool removed = _slots.Remove(type);
            if (removed) OnInventoryChanged?.Invoke();
            return removed;
        }

        public bool Use(UtilityType type)
        {
            int index = _slots.IndexOf(type);
            if (index < 0) return false;
            _slots.RemoveAt(index);
            OnInventoryChanged?.Invoke();
            return true;
        }

        public int GetCount()
        {
            return _slots.Count;
        }

        public int GetCount(UtilityType type)
        {
            int current = 0;
            foreach (var t in _slots) if (t == type) current++;
            return current;
        }

        public bool MaxReached()
        {
            return _slots.Count >= MaxTotal;
        }

        public bool MaxReached(UtilityType type)
        {
            int current = GetCount(type);
            if (MaxPerType.TryGetValue(type, out int max) && current >= max) return true;
            return _slots.Count >= MaxTotal;
        }

        public void Clear()
        {
            if (_slots.Count == 0) return;
            _slots.Clear();
            OnInventoryChanged?.Invoke();
        }
    }
}