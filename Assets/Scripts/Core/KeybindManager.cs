using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.Core
{
    public enum GameAction
    {
        Jump,
        Crouch,
        Walk,
        Reload,
        BuyMenu,
        QuickSwitch,
        Inspect,
        Slot1,
        Slot2,
        Slot3
    }

    public static class KeybindManager
    {
        private static readonly Dictionary<GameAction, KeyCode> Defaults = new Dictionary<GameAction, KeyCode>
        {
            { GameAction.Jump, KeyCode.Space },
            { GameAction.Crouch, KeyCode.LeftControl },
            { GameAction.Walk, KeyCode.LeftShift },
            { GameAction.Reload, KeyCode.R },
            { GameAction.BuyMenu, KeyCode.B },
            { GameAction.QuickSwitch, KeyCode.Q },
            { GameAction.Inspect, KeyCode.F },
            { GameAction.Slot1, KeyCode.Alpha1 },
            { GameAction.Slot2, KeyCode.Alpha2 },
            { GameAction.Slot3, KeyCode.Alpha3 }
        };

        private static readonly Dictionary<GameAction, KeyCode> Current = new Dictionary<GameAction, KeyCode>();
        private static bool _initialized;

        public static bool ScrollWheelJump { get; set; } = true;

        private static void EnsureInit()
        {
            if (_initialized) return;
            _initialized = true;

            foreach (var kv in Defaults)
            {
                string prefKey = "CS2_KB_" + kv.Key;
                int saved = PlayerPrefs.GetInt(prefKey, (int)kv.Value);
                Current[kv.Key] = Enum.IsDefined(typeof(KeyCode), saved) && saved != (int)KeyCode.None
                    ? (KeyCode)saved : kv.Value;
            }
            ScrollWheelJump = PlayerPrefs.GetInt("CS2_KB_ScrollJump", 1) == 1;
        }

        public static KeyCode GetKey(GameAction action)
        {
            EnsureInit();
            return Current.TryGetValue(action, out KeyCode k) ? k : Defaults[action];
        }

        public static void SetKey(GameAction action, KeyCode key)
        {
            EnsureInit();
            if (key == KeyCode.None || !Enum.IsDefined(typeof(KeyCode), key)) return;
            Current[action] = key;
            PlayerPrefs.SetInt("CS2_KB_" + action, (int)key);
            PlayerPrefs.Save();
        }

        public static void SetScrollWheelJump(bool enabled)
        {
            EnsureInit();
            ScrollWheelJump = enabled;
            PlayerPrefs.SetInt("CS2_KB_ScrollJump", enabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void ResetToDefaults()
        {
            EnsureInit();
            foreach (var kv in Defaults)
            {
                Current[kv.Key] = kv.Value;
                PlayerPrefs.SetInt("CS2_KB_" + kv.Key, (int)kv.Value);
            }
            ScrollWheelJump = true;
            PlayerPrefs.SetInt("CS2_KB_ScrollJump", 1);
            PlayerPrefs.Save();
        }

        public static bool GetKeyDown(GameAction action)
        {
            EnsureInit();
            return Input.GetKeyDown(GetKey(action));
        }

        public static bool GetKeyHeld(GameAction action)
        {
            EnsureInit();
            return Input.GetKey(GetKey(action));
        }
    }
}
