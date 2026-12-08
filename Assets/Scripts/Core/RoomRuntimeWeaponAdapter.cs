using System;
using System.Reflection;
using CS2Prototype.Weapons;

namespace CS2Prototype.Core
{
    /// <summary>
    /// Narrow compatibility shim for the existing non-partial WeaponController.
    /// Reads its actual equipped definition, and reconciles its presentation ammo.
    /// The host never trusts these local values. Replace with typed hooks when that
    /// controller's owner can add them; missing metadata fails closed for network shots.
    /// </summary>
    internal static class RoomRuntimeWeaponAdapter
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo Slots = typeof(WeaponController).GetField("_slots", Private);
        private static readonly FieldInfo Active = typeof(WeaponController).GetField("_activeSlot", Private);
        private static readonly MethodInfo Equip = typeof(WeaponController).GetMethod("EquipSlot", Private);
        private static object Instance(WeaponController controller)
        {
            if (controller == null || Slots == null || Active == null) return null;
            var slots = Slots.GetValue(controller) as Array;
            int index = (int)Active.GetValue(controller);
            return slots != null && index >= 0 && index < slots.Length ? slots.GetValue(index) : null;
        }
        internal static bool TryActive(WeaponController controller, out WeaponId id)
        {
            id = WeaponId.Glock;
            var instance = Instance(controller);
            var definition = instance?.GetType().GetField("def")?.GetValue(instance) as WeaponDefinition;
            if (definition == null) return false;
            id = definition.id; return true;
        }
        internal static void Apply(WeaponController controller, RoomActorSnapshot state, bool newLoadout)
        {
            if (controller == null || Slots == null || Active == null || Equip == null) return;
            if (newLoadout)
            {
                controller.ResetToPistolOnly();
                for (int i = 1; i <= (int)WeaponId.LMG; i++)
                    if (i != (int)WeaponId.Knife && (state.ownedMask & (1 << i)) != 0)
                        controller.GiveWeapon((WeaponId)i, false);
            }
            var slots = Slots.GetValue(controller) as Array;
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
            {
                object instance = slots.GetValue(i);
                if (instance == null) continue;
                Type type = instance.GetType();
                var def = type.GetField("def")?.GetValue(instance) as WeaponDefinition;
                if (def == null || (int)def.id != state.weapon) continue;
                type.GetField("magAmmo")?.SetValue(instance, state.magazine);
                type.GetField("reserveAmmo")?.SetValue(instance, state.reserve);
                // Don't reset draw/reload on every pose. Only an actual confirmed equip changes slot.
                if ((int)Active.GetValue(controller) != i) Equip.Invoke(controller, new object[] { i });
                break;
            }
        }
    }
}
