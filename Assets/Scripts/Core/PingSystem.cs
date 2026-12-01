using UnityEngine;

namespace CS2Prototype.Core
{
    public enum PingType { Terrain, Enemy, Bomb, Weapon, Generic }

    public class PingMarker
    {
        public Vector3 position;
        public PingType type;
        public float createdAt;
        public float duration = 4f;

        public bool IsExpired(float now) => now - createdAt > duration;
    }

    public static class PingContextResolver
    {
        public static PingType Resolve(bool hitEnemy, bool hitBomb, bool hitWeapon, bool hitTerrain)
        {
            if (hitEnemy) return PingType.Enemy;
            if (hitBomb) return PingType.Bomb;
            if (hitWeapon) return PingType.Weapon;
            if (hitTerrain) return PingType.Terrain;
            return PingType.Generic;
        }
    }
}