using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Multiplayer;
using CS2Prototype.Player;
using CS2Prototype.UI;
using CS2Prototype.Weapons;

namespace CS2Prototype.Core
{
    // Combat / ballistics aliases
    public class LocalizedDamage { public DamageResult Calculate(float b, HitboxRegion r, float a, float p, bool h) => DamageCalculator.Calculate(b, r, a, p, h); }
    public class HitboxDamage : LocalizedDamage { }
    public class DamageZones : LocalizedDamage { }
    public class Tagging { public float Apply(PlayerMovement m, float c) => TaggingSystem.ApplyTag(m, c); }
    public class TagSystem : Tagging { }
    public class DrawTime { public float Calculate(WeaponDefinition d) => DrawTimeCalculator.Calculate(d); }
    public class EquipTimeCalculator : DrawTime { }
    public class BreakableGlassSystem : BreakableGlass { }
    public class SurfaceSystem { public float GetFriction(SurfaceType t) => SurfaceFriction.GetFrictionMultiplier(t); }
    public class FrictionSystem : SurfaceSystem { }

    // Grenades aliases
    public class SmokeSystem : VolumetricSmoke { }
    public class IncendiarySystem : IncendiaryGrenade { }
    public class FlashSystem : Flashbang { }
    public class FragSystem : FragGrenade { }

    // Economy aliases
    public class Economy { public int Clamp(int m) => EconomyManager.ClampMoney(m); }
    public class MoneySystem : Economy { }
    public class LossBonus : LossBonusTracker { }
    public class Refund { public RefundSystem System = new RefundSystem(); }
    public class FriendlyFire { public int Penalty(int d) => FriendlyFirePenalty.CalculatePenalty(d); }

    // Modes aliases
    public class GameModeSystem : GameModeRules { }
    public class PremierVeto : MapVeto { }
    public class DeathmatchSystem : DeathmatchSpawner { }

    // Audio aliases
    public class AudioOcclusionSystem { public float Cutoff(FloorRelation r) => AudioOcclusion.GetLowPassCutoff(r); }
    public class C4Bip : C4BipController { }
    public class FakeDefuse { public bool Audible(float d) => FakeDefuseAudio.IsAudible(d); }
    public class RadioCalloutSystem { public string Get(UtilityType t) => RadioCallouts.GetCallout(t); }

    // HUD aliases
    public class HudSystem : ModularHudSystem { }
    public class PingSystemAlias { public PingType Resolve(bool e, bool b, bool w, bool t) => PingContextResolver.Resolve(e, b, w, t); }

    // Network aliases
    public class ReconnectSystem : ReconnectSnapshot { }
    public class InputLatencySystem : ReflexPipeline { }

    // Factions aliases
    public class FactionSystem { public string Name(Faction f) => FactionInfo.GetDisplayName(f); }
}
