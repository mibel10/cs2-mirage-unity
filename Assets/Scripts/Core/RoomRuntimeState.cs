using System;
using System.Collections.Generic;
using UnityEngine;
using CS2Prototype.Combat;
using CS2Prototype.Weapons;

namespace CS2Prototype.Core
{
    [Serializable]
    public sealed class RoomActorSnapshot
    {
        public int peer, slot, revision, round, money, kills, deaths, weapon, magazine, reserve, ownedMask;
        public string name, team;
        public bool connected, loaded, ready, crouched;
        public float health, bodyArmor, helmetArmor, yaw;
        public Vector3 position;
        public bool Alive => connected && loaded && health > 0;
        public RoomActorSnapshot Copy() => (RoomActorSnapshot)MemberwiseClone();
        public bool IsValid(RoomRules rules) => rules != null && peer > 0 && slot >= 0 && slot < rules.teamSize &&
            (team == "CT" || team == "T") && name != null && name.Length <= 48 && revision >= 0 &&
            round >= 0 && round <= 10000 && BombInteractionRules.Finite(position) && float.IsFinite(yaw) &&
            float.IsFinite(health) && health >= 0 && health <= 100 && money >= 0 && money <= rules.moneyCap &&
            float.IsFinite(bodyArmor) && bodyArmor >= 0 && bodyArmor <= 100 &&
            float.IsFinite(helmetArmor) && helmetArmor >= 0 && helmetArmor <= 100 &&
            kills >= 0 && deaths >= 0 && weapon >= 0 && weapon <= (int)WeaponId.LMG && magazine >= 0 && reserve >= 0;
    }

    [Serializable]
    public sealed class RoomMatchSnapshot
    {
        public string session, map, rulesHash;
        public int revision, rulesRevision, round, ctScore, tScore, carrier = -1, defuser;
        public RoomMatchPhase phase;
        public int pausesUsed;
        public string pauseTeam;
        public float pauseRemaining, liftHeight;
        public bool liftUp;
        public bool bombPlanted, bombLoose, sidesSwapped;
        public Vector3 bombPosition;
        public string bombSite = "A";
        public float roundRemaining, freezeRemaining, buyRemaining, bombRemaining, defuseProgress, postRemaining;
        public RoomMatchSnapshot Copy() => (RoomMatchSnapshot)MemberwiseClone();
    }

    /// <summary>Monotonic displacement budget, not a new tolerance on every packet.</summary>
    public sealed class RoomMovementBudget
    {
        private double last;
        private float horizontal, vertical;
        public void Reset(double now) { last = now; horizontal = .6f; vertical = .6f; }
        public bool TryMove(Vector3 before, Vector3 after, double now, bool frozen)
        {
            if (!BombInteractionRules.Finite(before) || !BombInteractionRules.Finite(after) ||
                double.IsNaN(now) || double.IsInfinity(now) || now < last) return false;
            float elapsed = (float)Math.Min(.25, now - last);
            last = now;
            horizontal = Mathf.Min(2f, horizontal + elapsed * 12f);
            vertical = Mathf.Min(4f, vertical + elapsed * 28f);
            Vector3 delta = after - before;
            float planar = new Vector2(delta.x, delta.z).magnitude;
            float height = Mathf.Abs(delta.y);
            if ((frozen && planar > .015f) || planar > horizontal || height > vertical) return false;
            horizontal -= planar;
            vertical -= height;
            return true;
        }
    }

    /// <summary>Host-only mutable ledger. No client HP, balance, kill or ammo value enters it.</summary>
    internal sealed class RoomAuthorityActor
    {
        internal readonly RoomMovementBudget Movement = new RoomMovementBudget();
        internal readonly Dictionary<WeaponId, (int magazine, int reserve)> Weapons = new Dictionary<WeaponId, (int, int)>();
        internal readonly HashSet<string> Awards = new HashSet<string>(StringComparer.Ordinal);
        internal UtilityTotals Utilities = new UtilityTotals();
        internal RoomActorSnapshot State = new RoomActorSnapshot();
        internal double NextShot, ReloadEnds, EquipEnds, LastPose, NextRequest;
        internal int LastShot, LastCommand;
        internal int LastPoseSequence;
        internal float Bloom;
        internal double LastShotAt;
        internal float DamageDealt, DamageReceived;
        internal WeaponId ReloadWeapon;

        internal void Spawn(Vector3 position, int round, RoomRules rules, double now, bool resetEquipment)
        {
            State.round = round; State.health = 100; State.position = position; State.crouched = false;
            if (resetEquipment || Weapons.Count == 0)
            {
                Weapons.Clear();
                Weapons[WeaponId.Glock] = (20, 120);
                Weapons[WeaponId.Knife] = (1, 0);
                State.weapon = (int)WeaponId.Glock;
                State.bodyArmor = State.helmetArmor = 0;
            }
            else
            {
                foreach (var id in new List<WeaponId>(Weapons.Keys))
                {
                    var def = WeaponDatabase.GetDefinition(id);
                    Weapons[id] = (def.magazineSize, def.maxReserveAmmo);
                }
            }
            ReloadEnds = NextShot = EquipEnds = 0;
            Movement.Reset(now); LastPose = now;
            CopyAmmo(); ++State.revision;
        }

        internal void CopyAmmo()
        {
            State.ownedMask = 0;
            foreach (var id in Weapons.Keys) State.ownedMask |= 1 << (int)id;
            if (Weapons.TryGetValue((WeaponId)State.weapon, out var ammo))
            { State.magazine = ammo.magazine; State.reserve = ammo.reserve; }
        }

        internal bool Award(string key, int amount, int cap)
        {
            if (Awards.Count >= 4096 || !Awards.Add(key)) return false;
            State.money = Mathf.Clamp(State.money + amount, 0, cap); ++State.revision;
            return true;
        }

        internal float Damage(float raw, bool head, float penetration)
        {
            if (State.health <= 0 || !float.IsFinite(raw) || raw <= 0 || !float.IsFinite(penetration) ||
                !float.IsFinite(State.health) || !float.IsFinite(State.bodyArmor) || !float.IsFinite(State.helmetArmor)) return 0;
            float armor = head ? State.helmetArmor : State.bodyArmor;
            float absorbed = Mathf.Min(armor, raw * (1 - Mathf.Clamp(penetration, .35f, 1)) * .5f);
            if (head) State.helmetArmor -= absorbed; else State.bodyArmor -= absorbed;
            float removed = Mathf.Min(State.health, raw - 2 * absorbed);
            State.health -= removed; ++State.revision;
            return removed;
        }
    }

    /// <summary>Receipt from gameplay authority, not an EAC attestation or ranked result.</summary>
    [Serializable]
    public sealed class RoomConfirmedCombat
    {
        public string session, map, weapon, sourceName, targetName, pedigree;
        public int eventId, round, sourcePeer, targetPeer;
        public float healthRemoved, armorRemoved;
        public bool lethal, headshot;
        public RoomConfirmedCombat Copy() => (RoomConfirmedCombat)MemberwiseClone();
    }
}
