using UnityEngine;

namespace CS2Prototype.Core
{
    public enum PingType { Terrain, Enemy, Bomb, Weapon, Generic, Route, Support }
    public enum PingIntent { Context, Route, Support }

    /// <summary>A sampled observation, never a tracked target/Transform. Consumers cannot mutate it.</summary>
    public sealed class ContextPing
    {
        public string Session { get; }
        public string Map { get; }
        public string Team { get; }
        public string Author { get; }
        public string Callout { get; }
        public int AuthorPeer { get; }
        public int Revision { get; }
        public int Round { get; }
        public int RulesRevision { get; }
        public PingType Type { get; }
        public Vector3 Position { get; }
        public double ExpiresAt { get; }
        public float Remaining(double now) => (float)System.Math.Max(0, ExpiresAt - now);
        internal ContextPing(ContextPingWire wire, double now)
        {
            Session = wire.session; Map = wire.map; Team = wire.team; Author = wire.author; Callout = wire.callout;
            AuthorPeer = wire.peer; Revision = wire.revision; Round = wire.round; RulesRevision = wire.rulesRevision;
            Type = wire.type; Position = wire.position; ExpiresAt = now + wire.ttl;
        }
    }

    [System.Serializable]
    internal sealed class ContextPingWire
    {
        public string session, map, team, author, callout;
        public int peer, revision, round, rulesRevision;
        public PingType type;
        public Vector3 position;
        public float ttl = 4;
    }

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
