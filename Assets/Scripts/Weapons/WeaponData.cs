using UnityEngine;
using CS2Prototype.Audio;

namespace CS2Prototype.Weapons
{
    public enum WeaponId
    {
        Glock,
        Deagle,
        M4A4,
        AK47,
        Scout,
        AWP,
        Knife,
        AutoPistol,
        Tec9 = AutoPistol,
        CZ75 = AutoPistol,
        Revolver,
        R8Revolver = Revolver,
        SilencedPistol,
        USP = SilencedPistol,
        USPS = SilencedPistol,
        SilencedSMG,
        MP5SD = SilencedSMG,
        MP7 = SilencedSMG,
        Shotgun,
        Nova = Shotgun,
        LMG,
        Negev = LMG
    }

    public enum WeaponSlot
    {
        Primary = 0,
        Secondary = 1,
        Melee = 2
    }

    public enum WeaponFireMode
    {
        SemiAuto = 0,
        Automatic = 1,
        Burst = 2,
        Fanning = 3
    }

    [System.Serializable]
    public class WeaponDefinition
    {
        public WeaponId id;
        public string displayName;
        public WeaponSlot slot;
        public int price;
        public int killReward = 300;
        public bool isAutomatic;
        public bool hasScope;
        // Scoped bolt-action weapons (AWP / SSG 08) eligible for the optional
        // hold-to-repeat accessibility auto-fire; a user setting, not per-weapon state.
        public bool supportsHeldAutoFire;
        public bool isMelee;
        public float moveSpeedMultiplier = 1.0f;
        public float baseDamage;
        public float armorPenetration = 0.70f;     // CS2 armor penetration ratio (0..1)
        public float damageFalloffPer50m = 0.08f;  // CS2 range damage dropoff per 50m
        public float fireRate;                     // shots per second
        public int magazineSize;
        public int maxReserveAmmo;
        public float reloadTime;
        public float equipTime = 0.40f;            // Realistic weapon draw time
        public float weight = 3.0f;                // Kilograms, drives draw time & movement speed
        public float caliberPower = 1.0f;         // Stopping power for tagging
        public bool hasSuppressor = false;
        public int pelletCount = 1;               // Shotgun pellets
        public bool isSilenced = false;
        public float drawTimeMultiplier = 1.0f;
        public WeaponFireMode fireMode = WeaponFireMode.SemiAuto;
        public float range = 160f;

        [Header("CS2 Accuracy & Spread (Degrees)")]
        public float standingSpread;
        public float unscopedSpread;
        public float moveSpreadPenalty;
        public float airSpreadPenalty = 5.5f;
        public float crouchSpreadMultiplier = 0.65f;

        [Header("CS2 Recoil & Spray")]
        public float recoilPitch;
        public float recoilYawVariance;
        public float recoilBloomPerShot = 0.30f;
        public float maxRecoilBloom = 3.6f;
        public float recoilRecoverySpeed = 9f;
        public float sprayResetDelay = 0.28f;
        public Vector2[] sprayPattern; // (yaw, pitch) per shot in degrees

        public SoundType fireSound;
    }

    public static class WeaponDatabase
    {
        public static WeaponDefinition GetDefinition(WeaponId id)
        {
            switch (id)
            {
                case WeaponId.Glock:
                    return new WeaponDefinition
                    {
                        id = WeaponId.Glock,
                        displayName = "Glock-18",
                        slot = WeaponSlot.Secondary,
                        price = 0,
                        killReward = 300,
                        isAutomatic = false,
                        hasScope = false,
                        moveSpeedMultiplier = 0.98f,
                        baseDamage = 30f,
                        armorPenetration = 0.47f,
                        damageFalloffPer50m = 0.20f,
                        fireRate = 6.67f,
                        magazineSize = 20,
                        maxReserveAmmo = 120,
                        reloadTime = 1.6f,
                        equipTime = 0.32f,
                        standingSpread = 0.22f,
                        unscopedSpread = 0.22f,
                        moveSpreadPenalty = 0.95f,
                        airSpreadPenalty = 3.8f,
                        recoilPitch = 0.95f,
                        recoilYawVariance = 0.32f,
                        recoilBloomPerShot = 0.28f,
                        maxRecoilBloom = 2.6f,
                        recoilRecoverySpeed = 11.5f,
                        sprayResetDelay = 0.22f,
                        fireSound = SoundType.GlockShot
                    };

                case WeaponId.Deagle:
                    return new WeaponDefinition
                    {
                        id = WeaponId.Deagle,
                        displayName = "Desert Eagle",
                        slot = WeaponSlot.Secondary,
                        price = 700,
                        killReward = 300,
                        isAutomatic = false,
                        hasScope = false,
                        moveSpeedMultiplier = 0.94f,
                        baseDamage = 58f,
                        armorPenetration = 0.93f, // 1-tap helmet headshot like real CS2
                        damageFalloffPer50m = 0.16f,
                        fireRate = 4.0f,
                        magazineSize = 7,
                        maxReserveAmmo = 35,
                        reloadTime = 1.85f,
                        equipTime = 0.42f,
                        standingSpread = 0.10f,
                        unscopedSpread = 0.10f,
                        moveSpreadPenalty = 2.9f,
                        airSpreadPenalty = 7.5f,
                        recoilPitch = 3.4f,
                        recoilYawVariance = 0.55f,
                        recoilBloomPerShot = 1.45f, // Punishes spamming, rewards deliberate taps
                        maxRecoilBloom = 5.0f,
                        recoilRecoverySpeed = 4.6f,
                        sprayResetDelay = 0.42f,
                        fireSound = SoundType.DeagleShot
                    };

                case WeaponId.M4A4:
                    return new WeaponDefinition
                    {
                        id = WeaponId.M4A4,
                        displayName = "M4A4",
                        slot = WeaponSlot.Primary,
                        price = 3100,
                        killReward = 300,
                        isAutomatic = true,
                        hasScope = false,
                        moveSpeedMultiplier = 0.91f,
                        baseDamage = 33f,
                        armorPenetration = 0.70f, // Classic CS2 ~92 dmg helmet dink
                        damageFalloffPer50m = 0.06f,
                        fireRate = 11.1f, // 666 RPM
                        magazineSize = 30,
                        maxReserveAmmo = 90,
                        reloadTime = 2.0f,
                        equipTime = 0.45f,
                        standingSpread = 0.12f,
                        unscopedSpread = 0.12f,
                        moveSpreadPenalty = 2.5f,
                        airSpreadPenalty = 6.2f,
                        recoilPitch = 1.05f,
                        recoilYawVariance = 0.20f,
                        recoilBloomPerShot = 0.24f,
                        maxRecoilBloom = 3.0f,
                        recoilRecoverySpeed = 10.2f,
                        sprayResetDelay = 0.26f,
                        sprayPattern = BuildM4a4SprayPattern(),
                        fireSound = SoundType.M4a4Shot
                    };

                case WeaponId.AK47:
                    return new WeaponDefinition
                    {
                        id = WeaponId.AK47,
                        displayName = "AK-47",
                        slot = WeaponSlot.Primary,
                        price = 2700,
                        killReward = 300,
                        isAutomatic = true,
                        hasScope = false,
                        moveSpeedMultiplier = 0.89f,
                        baseDamage = 36f,
                        armorPenetration = 0.775f, // Classic CS2 1-tap headshot through helmet (111+ dmg)
                        damageFalloffPer50m = 0.05f,
                        fireRate = 10.0f, // 600 RPM
                        magazineSize = 30,
                        maxReserveAmmo = 90,
                        reloadTime = 2.15f,
                        equipTime = 0.48f,
                        standingSpread = 0.15f,
                        unscopedSpread = 0.15f,
                        moveSpreadPenalty = 3.1f,
                        airSpreadPenalty = 6.8f,
                        recoilPitch = 1.42f,
                        recoilYawVariance = 0.26f,
                        recoilBloomPerShot = 0.30f,
                        maxRecoilBloom = 3.8f,
                        recoilRecoverySpeed = 8.8f,
                        sprayResetDelay = 0.30f,
                        sprayPattern = BuildAk47SprayPattern(),
                        fireSound = SoundType.Ak47Shot
                    };

                case WeaponId.Scout:
                    return new WeaponDefinition
                    {
                        id = WeaponId.Scout,
                        displayName = "SSG 08 (Scout)",
                        slot = WeaponSlot.Primary,
                        price = 1700,
                        killReward = 300,
                        isAutomatic = false,
                        hasScope = true,
                        supportsHeldAutoFire = true,
                        moveSpeedMultiplier = 0.96f,
                        baseDamage = 65f, // 2 body shots to kill (130 dmg), 1-shot headshot
                        armorPenetration = 0.85f,
                        damageFalloffPer50m = 0.03f,
                        fireRate = 1.02f,
                        magazineSize = 10,
                        maxReserveAmmo = 90,
                        reloadTime = 2.2f,
                        equipTime = 0.45f,
                        standingSpread = 0.015f,
                        unscopedSpread = 2.5f,
                        moveSpreadPenalty = 1.6f,
                        airSpreadPenalty = 0.45f, // Iconic CS2 Scout jump-shot accuracy!
                        recoilPitch = 2.4f,
                        recoilYawVariance = 0.18f,
                        recoilBloomPerShot = 0.65f,
                        maxRecoilBloom = 2.2f,
                        recoilRecoverySpeed = 9.0f,
                        sprayResetDelay = 0.35f,
                        fireSound = SoundType.ScoutShot
                    };

                case WeaponId.AWP:
                    return new WeaponDefinition
                    {
                        id = WeaponId.AWP,
                        displayName = "AWP",
                        slot = WeaponSlot.Primary,
                        price = 4750,
                        killReward = 100,
                        isAutomatic = false,
                        hasScope = true,
                        supportsHeldAutoFire = true,
                        moveSpeedMultiplier = 0.82f,
                        baseDamage = 115f, // 1-shot torso/head kill
                        armorPenetration = 0.975f,
                        damageFalloffPer50m = 0.02f,
                        fireRate = 0.68f, // ~1.47s bolt cycle
                        magazineSize = 5,
                        maxReserveAmmo = 30,
                        reloadTime = 2.8f,
                        equipTime = 0.58f,
                        standingSpread = 0.01f,
                        unscopedSpread = 5.4f,
                        moveSpreadPenalty = 4.2f,
                        airSpreadPenalty = 9.0f,
                        recoilPitch = 4.0f,
                        recoilYawVariance = 0.30f,
                        recoilBloomPerShot = 1.1f,
                        maxRecoilBloom = 3.5f,
                        recoilRecoverySpeed = 6.5f,
                        sprayResetDelay = 0.45f,
                        fireSound = SoundType.AwpShot
                    };

                case WeaponId.Knife:
                    return new WeaponDefinition
                    {
                        id = WeaponId.Knife,
                        displayName = "Karambit",
                        slot = WeaponSlot.Melee,
                        price = 0,
                        killReward = 1500,
                        isAutomatic = false,
                        hasScope = false,
                        isMelee = true,
                        moveSpeedMultiplier = 1.14f,
                        baseDamage = 45f,
                        armorPenetration = 0.85f,
                        damageFalloffPer50m = 0f,
                        fireRate = 2.2f,
                        magazineSize = 1,
                        maxReserveAmmo = 0,
                        reloadTime = 0.1f,
                        equipTime = 0.25f,
                        range = 2.6f,
                        standingSpread = 0f,
                        unscopedSpread = 0f,
                        moveSpreadPenalty = 0f,
                        airSpreadPenalty = 0f,
                        recoilPitch = 0.3f,
                        recoilYawVariance = 0.1f,
                        recoilBloomPerShot = 0f,
                        maxRecoilBloom = 0f,
                        recoilRecoverySpeed = 12f,
                        sprayResetDelay = 0.15f,
                        fireSound = SoundType.KnifeSlash
                    };

                case WeaponId.AutoPistol:
                    return new WeaponDefinition
                    {
                        id = WeaponId.AutoPistol,
                        displayName = "Tec-9",
                        slot = WeaponSlot.Secondary,
                        price = 500,
                        killReward = 300,
                        isAutomatic = true,
                        fireMode = WeaponFireMode.Automatic,
                        moveSpeedMultiplier = 0.96f,
                        baseDamage = 28f,
                        armorPenetration = 0.47f,
                        damageFalloffPer50m = 0.18f,
                        fireRate = 16.0f,
                        magazineSize = 24,
                        maxReserveAmmo = 120,
                        reloadTime = 1.6f,
                        equipTime = 0.30f,
                        weight = 1.3f,
                        caliberPower = 0.6f,
                        standingSpread = 0.35f,
                        unscopedSpread = 0.35f,
                        moveSpreadPenalty = 1.2f,
                        airSpreadPenalty = 4.5f,
                        recoilPitch = 0.8f,
                        recoilYawVariance = 0.45f,
                        recoilBloomPerShot = 0.35f,
                        maxRecoilBloom = 4.0f,
                        recoilRecoverySpeed = 9f,
                        sprayResetDelay = 0.20f,
                        fireSound = SoundType.GlockShot
                    };

                case WeaponId.Revolver:
                    return new WeaponDefinition
                    {
                        id = WeaponId.Revolver,
                        displayName = "R8 Revolver",
                        slot = WeaponSlot.Secondary,
                        price = 600,
                        killReward = 300,
                        isAutomatic = false,
                        fireMode = WeaponFireMode.Fanning,
                        moveSpeedMultiplier = 0.93f,
                        baseDamage = 86f,
                        armorPenetration = 0.93f,
                        damageFalloffPer50m = 0.10f,
                        fireRate = 1.2f,
                        magazineSize = 8,
                        maxReserveAmmo = 24,
                        reloadTime = 2.2f,
                        equipTime = 0.55f,
                        weight = 1.6f,
                        caliberPower = 1.4f,
                        standingSpread = 0.04f,
                        unscopedSpread = 0.04f,
                        moveSpreadPenalty = 3.2f,
                        airSpreadPenalty = 8.0f,
                        recoilPitch = 4.2f,
                        recoilYawVariance = 0.6f,
                        recoilBloomPerShot = 1.8f,
                        maxRecoilBloom = 6.0f,
                        recoilRecoverySpeed = 4.0f,
                        sprayResetDelay = 0.5f,
                        fireSound = SoundType.DeagleShot
                    };

                case WeaponId.SilencedPistol:
                    return new WeaponDefinition
                    {
                        id = WeaponId.SilencedPistol,
                        displayName = "USP-S",
                        slot = WeaponSlot.Secondary,
                        price = 200,
                        killReward = 300,
                        isAutomatic = false,
                        fireMode = WeaponFireMode.SemiAuto,
                        isSilenced = true,
                        hasSuppressor = true,
                        moveSpeedMultiplier = 0.97f,
                        baseDamage = 35f,
                        armorPenetration = 0.50f,
                        damageFalloffPer50m = 0.12f,
                        fireRate = 5.0f,
                        magazineSize = 12,
                        maxReserveAmmo = 60,
                        reloadTime = 1.6f,
                        equipTime = 0.35f,
                        weight = 1.2f,
                        caliberPower = 0.5f,
                        standingSpread = 0.08f,
                        unscopedSpread = 0.08f,
                        moveSpreadPenalty = 1.8f,
                        airSpreadPenalty = 4.0f,
                        recoilPitch = 1.2f,
                        recoilYawVariance = 0.25f,
                        recoilBloomPerShot = 0.4f,
                        maxRecoilBloom = 2.2f,
                        recoilRecoverySpeed = 10f,
                        sprayResetDelay = 0.25f,
                        fireSound = SoundType.GlockShot
                    };

                case WeaponId.SilencedSMG:
                    return new WeaponDefinition
                    {
                        id = WeaponId.SilencedSMG,
                        displayName = "MP5-SD",
                        slot = WeaponSlot.Primary,
                        price = 1500,
                        killReward = 600,
                        isAutomatic = true,
                        fireMode = WeaponFireMode.Automatic,
                        isSilenced = true,
                        hasSuppressor = true,
                        moveSpeedMultiplier = 0.98f,
                        baseDamage = 28f,
                        armorPenetration = 0.60f,
                        damageFalloffPer50m = 0.08f,
                        fireRate = 13.0f,
                        magazineSize = 30,
                        maxReserveAmmo = 120,
                        reloadTime = 1.8f,
                        equipTime = 0.32f,
                        weight = 2.5f,
                        caliberPower = 0.45f,
                        standingSpread = 0.16f,
                        unscopedSpread = 0.16f,
                        moveSpreadPenalty = 0.6f,
                        airSpreadPenalty = 3.0f,
                        recoilPitch = 0.7f,
                        recoilYawVariance = 0.18f,
                        recoilBloomPerShot = 0.18f,
                        maxRecoilBloom = 1.8f,
                        recoilRecoverySpeed = 12f,
                        sprayResetDelay = 0.22f,
                        fireSound = SoundType.M4a4Shot
                    };

                case WeaponId.Shotgun:
                    return new WeaponDefinition
                    {
                        id = WeaponId.Shotgun,
                        displayName = "Nova",
                        slot = WeaponSlot.Primary,
                        price = 1050,
                        killReward = 900,
                        isAutomatic = false,
                        fireMode = WeaponFireMode.SemiAuto,
                        moveSpeedMultiplier = 0.92f,
                        baseDamage = 26f,
                        armorPenetration = 0.60f,
                        damageFalloffPer50m = 0.35f,
                        fireRate = 1.1f,
                        magazineSize = 8,
                        maxReserveAmmo = 32,
                        reloadTime = 2.0f,
                        equipTime = 0.40f,
                        weight = 3.2f,
                        caliberPower = 0.9f,
                        pelletCount = 9,
                        standingSpread = 2.5f,
                        unscopedSpread = 2.5f,
                        moveSpreadPenalty = 3.0f,
                        airSpreadPenalty = 6.0f,
                        recoilPitch = 4.0f,
                        recoilYawVariance = 1.2f,
                        recoilBloomPerShot = 1.0f,
                        maxRecoilBloom = 3.0f,
                        recoilRecoverySpeed = 6f,
                        sprayResetDelay = 0.4f,
                        fireSound = SoundType.DeagleShot
                    };

                case WeaponId.LMG:
                    return new WeaponDefinition
                    {
                        id = WeaponId.LMG,
                        displayName = "Negev",
                        slot = WeaponSlot.Primary,
                        price = 1700,
                        killReward = 300,
                        isAutomatic = true,
                        fireMode = WeaponFireMode.Automatic,
                        moveSpeedMultiplier = 0.80f,
                        baseDamage = 35f,
                        armorPenetration = 0.75f,
                        damageFalloffPer50m = 0.04f,
                        fireRate = 13.3f,
                        magazineSize = 100,
                        maxReserveAmmo = 200,
                        reloadTime = 4.5f,
                        equipTime = 0.95f,
                        weight = 7.5f,
                        caliberPower = 1.1f,
                        standingSpread = 0.2f,
                        unscopedSpread = 0.2f,
                        moveSpreadPenalty = 4.0f,
                        airSpreadPenalty = 8.0f,
                        recoilPitch = 1.1f,
                        recoilYawVariance = 0.35f,
                        recoilBloomPerShot = 0.15f,
                        maxRecoilBloom = 4.5f,
                        recoilRecoverySpeed = 7f,
                        sprayResetDelay = 0.35f,
                        fireSound = SoundType.M4a4Shot
                    };

                default:
                    // Undefined/cast-corrupted id: surface it instead of silently
                    // handing the caller a Glock; the Glock fallback itself stays
                    // for call sites that assume a non-null definition.
                    Debug.LogWarning($"WeaponDatabase: unknown WeaponId {(int)id}, falling back to Glock.");
                    return GetDefinition(WeaponId.Glock);
            }
        }

        // Only true for the scoped bolt-action pair (AWP / SSG 08): the held-fire
        // accessibility toggle never turns semi-auto rifles/pistols automatic.
        public static bool IsHeldAutoFireWeapon(WeaponDefinition def) =>
            def != null && def.supportsHeldAutoFire && def.hasScope;

        private static Vector2[] BuildAk47SprayPattern()
        {
            // Authentic CS2 AK-47 "7 / T" spray: crisp 1st shot, vertical climb (2-8), right sweep, long left sweep, right finish
            return new Vector2[]
            {
                new Vector2( 0.00f, 0.00f),
                new Vector2( 0.06f, 0.52f),
                new Vector2(-0.08f, 1.10f),
                new Vector2( 0.14f, 1.72f),
                new Vector2(-0.12f, 2.35f),
                new Vector2( 0.24f, 2.90f),
                new Vector2( 0.65f, 3.35f),
                new Vector2( 1.15f, 3.65f),
                new Vector2( 0.90f, 3.80f),
                new Vector2(-0.25f, 3.88f),
                new Vector2(-1.20f, 3.92f),
                new Vector2(-1.95f, 3.95f),
                new Vector2(-2.25f, 3.98f),
                new Vector2(-1.65f, 4.00f),
                new Vector2(-0.70f, 4.02f),
                new Vector2( 0.35f, 4.05f),
                new Vector2( 1.30f, 4.08f),
                new Vector2( 2.05f, 4.10f),
                new Vector2( 2.20f, 4.10f),
                new Vector2( 1.45f, 4.08f),
                new Vector2( 0.40f, 4.06f),
                new Vector2(-0.65f, 4.06f),
                new Vector2(-1.55f, 4.05f),
                new Vector2(-1.90f, 4.05f),
                new Vector2(-1.10f, 4.05f),
                new Vector2(-0.15f, 4.05f),
                new Vector2( 0.85f, 4.05f),
                new Vector2( 1.55f, 4.05f),
                new Vector2( 1.10f, 4.05f),
                new Vector2( 0.25f, 4.05f)
            };
        }

        private static Vector2[] BuildM4a4SprayPattern()
        {
            // Authentic CS2 M4A4 spray: tighter vertical climb, gentler horizontal T-sweep than AK-47
            return new Vector2[]
            {
                new Vector2( 0.00f, 0.00f),
                new Vector2( 0.04f, 0.38f),
                new Vector2(-0.05f, 0.82f),
                new Vector2( 0.09f, 1.30f),
                new Vector2(-0.08f, 1.78f),
                new Vector2( 0.16f, 2.22f),
                new Vector2( 0.42f, 2.58f),
                new Vector2( 0.72f, 2.82f),
                new Vector2( 0.55f, 2.95f),
                new Vector2(-0.15f, 3.02f),
                new Vector2(-0.88f, 3.06f),
                new Vector2(-1.42f, 3.10f),
                new Vector2(-1.58f, 3.12f),
                new Vector2(-1.10f, 3.14f),
                new Vector2(-0.42f, 3.15f),
                new Vector2( 0.30f, 3.16f),
                new Vector2( 0.98f, 3.18f),
                new Vector2( 1.48f, 3.20f),
                new Vector2( 1.55f, 3.20f),
                new Vector2( 1.00f, 3.18f),
                new Vector2( 0.28f, 3.16f),
                new Vector2(-0.45f, 3.16f),
                new Vector2(-1.12f, 3.15f),
                new Vector2(-1.35f, 3.15f),
                new Vector2(-0.75f, 3.15f),
                new Vector2(-0.10f, 3.15f),
                new Vector2( 0.62f, 3.15f),
                new Vector2( 1.10f, 3.15f),
                new Vector2( 0.78f, 3.15f),
                new Vector2( 0.18f, 3.15f)
            };
        }
    }
}
