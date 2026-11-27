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
        AWP,
        Knife
    }

    public enum WeaponSlot
    {
        Primary = 0,
        Secondary = 1,
        Melee = 2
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
        public bool isMelee;
        public float moveSpeedMultiplier = 1.0f;
        public float baseDamage;
        public float fireRate; // shots per second
        public int magazineSize;
        public int maxReserveAmmo;
        public float reloadTime;
        public float range = 160f;

        [Header("Accuracy & Spread (Degrees)")]
        public float standingSpread;
        public float unscopedSpread; // used for AWP hipfire
        public float moveSpreadPenalty;
        public float airSpreadPenalty = 5.5f;
        public float crouchSpreadMultiplier = 0.6f;

        [Header("Recoil")]
        public float recoilPitch;
        public float recoilYawVariance;
        public float recoilRecoverySpeed = 9f;
        public Vector2[] sprayPattern; // (yaw, pitch) per shot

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
                        baseDamage = 28f,
                        fireRate = 6.5f,
                        magazineSize = 20,
                        maxReserveAmmo = 120,
                        reloadTime = 1.6f,
                        standingSpread = 0.25f,
                        unscopedSpread = 0.25f,
                        moveSpreadPenalty = 1.15f,
                        airSpreadPenalty = 4.2f,
                        recoilPitch = 1.1f,
                        recoilYawVariance = 0.45f,
                        recoilRecoverySpeed = 11f,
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
                        baseDamage = 58f,
                        fireRate = 4.2f,
                        magazineSize = 7,
                        maxReserveAmmo = 35,
                        reloadTime = 1.8f,
                        standingSpread = 0.12f,
                        unscopedSpread = 0.12f,
                        moveSpreadPenalty = 2.6f,
                        airSpreadPenalty = 7.0f,
                        recoilPitch = 3.2f,
                        recoilYawVariance = 0.8f,
                        recoilRecoverySpeed = 6.5f,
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
                        moveSpeedMultiplier = 0.94f,
                        baseDamage = 33f,
                        fireRate = 11.1f,
                        magazineSize = 30,
                        maxReserveAmmo = 90,
                        reloadTime = 2.0f,
                        standingSpread = 0.14f,
                        unscopedSpread = 0.14f,
                        moveSpreadPenalty = 2.3f,
                        airSpreadPenalty = 6.0f,
                        recoilPitch = 1.25f,
                        recoilYawVariance = 0.28f,
                        recoilRecoverySpeed = 9.5f,
                        sprayPattern = BuildAk47SprayPattern(),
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
                        moveSpeedMultiplier = 0.92f,
                        baseDamage = 36f,
                        fireRate = 10.0f,
                        magazineSize = 30,
                        maxReserveAmmo = 90,
                        reloadTime = 2.1f,
                        standingSpread = 0.18f,
                        unscopedSpread = 0.18f,
                        moveSpreadPenalty = 2.8f,
                        airSpreadPenalty = 6.5f,
                        recoilPitch = 1.55f,
                        recoilYawVariance = 0.35f,
                        recoilRecoverySpeed = 8.5f,
                        sprayPattern = BuildAk47SprayPattern(),
                        fireSound = SoundType.Ak47Shot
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
                        moveSpeedMultiplier = 0.84f,
                        baseDamage = 115f,
                        fireRate = 0.72f,
                        magazineSize = 5,
                        maxReserveAmmo = 30,
                        reloadTime = 2.7f,
                        standingSpread = 0.02f,
                        unscopedSpread = 4.8f,
                        moveSpreadPenalty = 3.6f,
                        airSpreadPenalty = 8.5f,
                        recoilPitch = 4.2f,
                        recoilYawVariance = 0.4f,
                        recoilRecoverySpeed = 6f,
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
                        moveSpeedMultiplier = 1.18f,
                        baseDamage = 45f,
                        fireRate = 2.2f,
                        magazineSize = 1,
                        maxReserveAmmo = 0,
                        reloadTime = 0.1f,
                        range = 2.6f,
                        standingSpread = 0f,
                        unscopedSpread = 0f,
                        moveSpreadPenalty = 0f,
                        airSpreadPenalty = 0f,
                        recoilPitch = 0.3f,
                        recoilYawVariance = 0.1f,
                        recoilRecoverySpeed = 12f,
                        fireSound = SoundType.KnifeSlash
                    };

                default:
                    return GetDefinition(WeaponId.Glock);
            }
        }

        private static Vector2[] BuildAk47SprayPattern()
        {
            // Classic CS-style T-shaped recoil: climbs vertically first, then sweeps left and right
            return new Vector2[]
            {
                new Vector2( 0.00f, 0.45f),
                new Vector2( 0.05f, 0.85f),
                new Vector2(-0.08f, 1.25f),
                new Vector2( 0.12f, 1.65f),
                new Vector2(-0.15f, 2.05f),
                new Vector2( 0.18f, 2.35f),
                new Vector2( 0.30f, 2.55f),
                new Vector2( 0.45f, 2.65f),
                new Vector2(-0.40f, 2.75f),
                new Vector2(-0.95f, 2.80f),
                new Vector2(-1.45f, 2.82f),
                new Vector2(-1.75f, 2.85f),
                new Vector2(-1.35f, 2.88f),
                new Vector2(-0.65f, 2.90f),
                new Vector2( 0.25f, 2.92f),
                new Vector2( 1.05f, 2.94f),
                new Vector2( 1.65f, 2.95f),
                new Vector2( 1.85f, 2.95f),
                new Vector2( 1.35f, 2.96f),
                new Vector2( 0.55f, 2.96f),
                new Vector2(-0.35f, 2.97f),
                new Vector2(-1.15f, 2.97f),
                new Vector2(-1.55f, 2.98f),
                new Vector2(-1.05f, 2.98f),
                new Vector2(-0.20f, 2.99f),
                new Vector2( 0.70f, 2.99f),
                new Vector2( 1.35f, 3.00f),
                new Vector2( 1.15f, 3.00f),
                new Vector2( 0.35f, 3.00f),
                new Vector2(-0.45f, 3.00f)
            };
        }
    }
}
