using System;
using System.Collections;
using UnityEngine;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Multiplayer;
using CS2Prototype.Weapons;

namespace CS2Prototype.Core
{
    public partial class GameManager
    {
        [Serializable]
        private struct BuyTimingOverride
        {
            public GameMode mode;
            [Range(0f, 30f)] public float freezeSeconds;
            [Range(0f, 90f)] public float buySecondsAfterFreeze;
        }

        [Header("Buy timing per mode (optional overrides)")]
        [SerializeField] private BuyTimingOverride[] buyTimingOverrides;
        private readonly struct BuyTiming
        {
            internal readonly float FreezeSeconds;
            internal readonly float WindowAfterFreeze;
            internal BuyTiming(float freeze, float buy)
            {
                FreezeSeconds = Mathf.Clamp(float.IsNaN(freeze) ? 0f : freeze, 0f, 30f);
                WindowAfterFreeze = Mathf.Clamp(float.IsNaN(buy) ? 0f : buy, 0f, 90f);
            }
        }

        private sealed class PurchaseReceipt
        {
            public int Price;
            public Func<bool> Eligible;
            public Func<bool> Undo;
        }

        private PurchaseReceipt _lastPurchase;
        private float _buyEndsAt = float.NegativeInfinity;
        private bool Alive => _playerHealth != null && !_playerHealth.IsDead;
        private bool IsFreeBuyMode => IsTrainingMode || (_roundActive &&
            (IsOnlineMatch ? _onlineIsWarmup : CurrentGameMode == GameMode.Deathmatch));

        internal bool IsUtilityRoundCurrent(int round) => IsOnlineMatch && _roundActive &&
            !_onlineRoundEnded && RoundNumber == round;
        internal bool IsUtilityRoundLive(int round) => IsUtilityRoundCurrent(round) && !_onlineIsFreeze && !HoldForProtectedReconnect;

        // The current economy is local to the machine. Permit a protected
        // Relay host to refund its own purchases, but never trust a remote
        // balance/receipt as if an authoritative guest wallet already existed.
        private bool CanUseLocalRefundLedger
        {
            get
            {
                if (!IsOnlineMatch) return true;
                var net = OnlineMultiplayerManager.Instance;
                return net != null && net.IsOnlineActive && net.SupportsHostGameplaySync && net.IsHost;
            }
        }

        public bool CanPlayerFire => Alive && !HoldForProtectedReconnect && (IsTrainingMode ||
            (_roundActive && (!IsOnlineMatch || (!_onlineIsFreeze && !_onlineRoundEnded))));
        public float BuySecondsRemaining => !Alive || HoldForProtectedReconnect || (IsOnlineMatch && _onlineRoundEnded) ? 0f :
            IsFreeBuyMode ? float.PositiveInfinity : Mathf.Max(0f, _buyEndsAt - Time.time);
        public bool CanBuyEquipment => BuySecondsRemaining > 0f;
        public bool CanRefundLastPurchase
        {
            get
            {
                var receipt = _lastPurchase;
                return CanUseLocalRefundLedger && !IsFreeBuyMode && CanBuyEquipment && receipt != null &&
                    PlayerMoney <= maxMoney - receipt.Price && receipt.Eligible();
            }
        }

        private BuyTiming ReadBuyTiming()
        {
            // The current multiplayer room flow is defuse. Do not use the
            // player's last offline mode to resolve a network round's timers.
            GameMode mode = IsOnlineMatch ? GameMode.Competitive : CurrentGameMode;
            if (buyTimingOverrides != null)
                foreach (var candidate in buyTimingOverrides)
                    if (candidate.mode == mode) return new BuyTiming(candidate.freezeSeconds, candidate.buySecondsAfterFreeze);
            switch (mode)
            {
                case GameMode.Wingman: return new BuyTiming(5f, 12f);
                case GameMode.Casual: return new BuyTiming(4f, 24f);
                case GameMode.Premier: return new BuyTiming(8f, 17f);
                case GameMode.Deathmatch: return new BuyTiming(0f, 0f);
                default: return new BuyTiming(6f, 15f);
            }
        }

        private void OpenBuyWindow(float freeze)
        {
            _lastPurchase = null;
            _buyEndsAt = Time.time + Mathf.Clamp(freeze, 0f, 30f) + ReadBuyTiming().WindowAfterFreeze;
        }

        private void ResetBuyWindow()
        {
            _buyEndsAt = float.NegativeInfinity;
            _lastPurchase = null;
        }

        private void ResumeWeaponInputAfterFreeze()
        {
            var menu = FindFirstObjectByType<CS2Prototype.UI.BuyMenuController>();
            _weaponController?.SetCanShoot(CanPlayerFire && (menu == null || !menu.IsOpen));
        }

        private void SeedLocalUtilities()
        {
            var thrower = _playerMovement != null ? _playerMovement.GetComponent<GrenadeThrowController>() : null;
            if (thrower == null) return;
            thrower.inventory ??= new UtilityInventory();
            thrower.inventory.Clear();
            thrower.inventory.Add(UtilityType.Smoke);
            thrower.inventory.Add(UtilityType.Flash);
            thrower.inventory.Add(UtilityType.HE);
            thrower.inventory.Add(UtilityType.Molotov);
        }

        private IEnumerator RunBuyFreezeCountdown(float seconds)
        {
            float remaining = Mathf.Clamp(seconds, 0f, 30f);
            int last = -1;
            while (remaining > 0f)
            {
                if (HoldForProtectedReconnect)
                {
                    yield return null;
                    continue;
                }
                int visible = Mathf.CeilToInt(remaining);
                if (visible != last)
                {
                    _hud?.ShowRoundBanner($"COMPRA • INÍCIO EM {visible}s  [B]", new Color(.95f, .72f, .22f));
                    _audio?.PlaySound(SoundType.ScopeClick, .5f);
                    last = visible;
                }
                yield return null;
                if (!HoldForProtectedReconnect) remaining -= Time.deltaTime;
            }
        }

        public bool TryBuyWeapon(WeaponId id)
        {
            if (!CanBuyEquipment || _weaponController == null) return false;
            WeaponDefinition def = WeaponDatabase.GetDefinition(id);
            if (def == null || def.isMelee || def.price <= 0) return false;
            bool empty = !_weaponController.HasWeaponInSlot(def.slot);
            if (!SpendMoney(def.price)) return false;
            _weaponController.GiveWeapon(id, true);
            int stamp = empty ? _weaponController.PurchaseStampIfUnused(id) : 0;
            if (stamp != 0 && CanUseLocalRefundLedger && !IsFreeBuyMode)
            {
                var weapons = _weaponController;
                _lastPurchase = new PurchaseReceipt
                {
                    Price = def.price,
                    Eligible = () => weapons != null && weapons.PurchaseStampIfUnused(id) == stamp,
                    Undo = () => weapons != null && weapons.TryReturnUnused(id, stamp)
                };
            }
            return true;
        }

        private bool TryPurchaseArmor(bool body, bool helmet)
        {
            if (!CanBuyEquipment) return false;
            var current = PlayerArmor ?? new ArmorSystem();
            bool buyBody = body && !current.HasBodyArmor;
            bool buyHelmet = helmet && !current.HasHelmet;
            int price = (buyBody ? ArmorSystem.BodyArmorPrice : 0) + (buyHelmet ? ArmorSystem.HelmetPrice : 0);
            if (!SpendMoney(price)) return false;

            var previous = PlayerArmor;
            var equipped = current.CopyForPurchase();
            var health = _playerHealth;
            float oldArmor = health.CurrentArmor;
            float oldHealth = health.CurrentHealth;
            if (buyBody) equipped.BuyBodyArmor();
            if (buyHelmet) equipped.BuyHelmet();
            PlayerArmor = equipped;
            health.GiveArmor(Mathf.Max(oldArmor, equipped.TotalArmor));
            float armorAfter = health.CurrentArmor;

            if (CanUseLocalRefundLedger && !IsFreeBuyMode)
                _lastPurchase = new PurchaseReceipt
                {
                    Price = price,
                    Eligible = () => PlayerArmor == equipped && health != null &&
                        health.CurrentArmor == armorAfter && health.CurrentHealth == oldHealth &&
                        (!buyBody || (equipped.HasBodyArmor && equipped.BodyArmor == 100f)) &&
                        (!buyHelmet || (equipped.HasHelmet && equipped.HelmetArmor == 100f)),
                    Undo = () =>
                    {
                        PlayerArmor = previous;
                        health.GiveArmor(oldArmor);
                        return true;
                    }
                };
            return true;
        }

        public bool TryRefundLastPurchase(out int amount)
        {
            amount = 0;
            if (!CanRefundLastPurchase) return false;
            var receipt = _lastPurchase;
            // Clear before rollback callbacks can enter the buy code again.
            _lastPurchase = null;
            if (!receipt.Undo()) return false;
            amount = receipt.Price;
            AddMoney(amount);
            return true;
        }
    }
}
