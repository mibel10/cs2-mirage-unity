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

        public enum LocalRoundPhase { Idle, Warmup, BuyFreeze, Live, PostRound, MatchOver, ProtectedHold }
        public LocalRoundPhase CurrentRoundPhase
        {
            get
            {
                if (!_matchSessionRunning) return LocalRoundPhase.Idle;
                if (HoldForProtectedReconnect) return LocalRoundPhase.ProtectedHold;
                if (CustomRoomOwnsMatch)
                    return CustomRoomPhase switch
                    {
                        RoomMatchPhase.Freeze => LocalRoundPhase.BuyFreeze,
                        RoomMatchPhase.Live => LocalRoundPhase.Live,
                        RoomMatchPhase.PostRound => LocalRoundPhase.PostRound,
                        RoomMatchPhase.MatchOver => LocalRoundPhase.MatchOver,
                        _ => LocalRoundPhase.Idle
                    };
                if (IsTrainingMode || (IsOnlineMatch && _onlineIsWarmup && _roundActive)) return LocalRoundPhase.Warmup;
                if (IsOnlineMatch)
                {
                    if (_onlineRoundEnded) return LocalRoundPhase.PostRound;
                    if (_onlineIsFreeze) return LocalRoundPhase.BuyFreeze;
                    return _roundActive ? LocalRoundPhase.Live : LocalRoundPhase.Idle;
                }
                if (CurrentGameMode == GameMode.Deathmatch)
                    return _roundActive ? LocalRoundPhase.Live :
                        RoundNumber > 0 ? LocalRoundPhase.MatchOver : LocalRoundPhase.Idle;
                return MatchRules.Phase switch
                {
                    MatchPhase.FreezeTime or MatchPhase.OvertimeFreeze => LocalRoundPhase.BuyFreeze,
                    MatchPhase.Live or MatchPhase.BombPlanted => LocalRoundPhase.Live,
                    MatchPhase.RoundEnd or MatchPhase.Halftime => LocalRoundPhase.PostRound,
                    MatchPhase.MatchEnd => LocalRoundPhase.MatchOver,
                    _ => LocalRoundPhase.Idle
                };
            }
        }

        private PurchaseReceipt _lastPurchase;
        private bool _purchaseInProgress;
        private int _lastPurchaseFrame = -1;
        private float _freezeRemaining;

        private bool BeginPurchase()
        {
            if (_purchaseInProgress || _lastPurchaseFrame == Time.frameCount) return false;
            _purchaseInProgress = true;
            return true;
        }

        private void FinishPurchase(bool completed)
        {
            if (completed) _lastPurchaseFrame = Time.frameCount;
            _purchaseInProgress = false;
        }

        [Header("Zona de compra")]
        [SerializeField, Range(3f, 18f)] private float buyZoneRadius = 8f;
        internal static bool WithinBuyZone(Vector3 position, Vector3 center, float radius)
        {
            Vector3 offset = position - center;
            return Mathf.Abs(offset.y) <= 2.8f && offset.x * offset.x + offset.z * offset.z <= radius * radius;
        }

        public bool InBuyZone
        {
            get
            {
                if (IsFreeBuyMode) return true;
                var spawn = _playerTeam == "T" && tSpawnPoint != null ? tSpawnPoint : playerSpawnPoint;
                if (spawn == null || _playerMovement == null) return true; // fail-open: sem spawn ref nÃ£o bloqueia
                // Offline: janela de compra jÃ¡ Ã© a restriÃ§Ã£o principal; nÃ£o travar por zona mal posicionada.
                if (!IsOnlineMatch) return true;
                return WithinBuyZone(_playerMovement.transform.position, spawn.position, buyZoneRadius);
            }
        }

        // Exposto para UI mostrar motivo amigÃ¡vel.
        public bool IsFreeBuyModeSafe => IsFreeBuyMode;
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
                if (net?.HasRoomRuntime == true) return false;
                return net != null && net.IsOnlineActive && net.SupportsHostGameplaySync && net.IsHost;
            }
        }

        public bool CanPlayerFire => Alive && !_objectiveBusy &&
            (!IsTrainingMode || (IsOfflinePractice && !PracticePanelOpen)) &&
            (CurrentRoundPhase is LocalRoundPhase.Warmup or LocalRoundPhase.Live);
        public float BuySecondsRemaining => !Alive || HoldForProtectedReconnect || (IsOnlineMatch && _onlineRoundEnded) ? 0f :
            IsFreeBuyMode ? float.PositiveInfinity : Mathf.Max(0f, _buyEndsAt - Time.time);
        public bool CanBuyEquipment => BuySecondsRemaining > 0f && InBuyZone;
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
            _freezeRemaining = 0f;
            _lastPurchase = null;
        }

        private void ResumeWeaponInputAfterFreeze()
        {
            var menu = FindFirstObjectByType<CS2Prototype.UI.BuyMenuController>();
            _weaponController?.SetCanShoot(CanPlayerFire && (menu == null || !menu.IsOpen));
        }

        private void SeedLocalUtilities(bool clearExisting = true)
        {
            // Granadas não spawnam por padrão: o jogador compra no menu (estilo CS2).
            var thrower = _playerMovement != null ? _playerMovement.GetComponent<GrenadeThrowController>() : null;
            if (thrower == null) return;
            thrower.inventory ??= new UtilityInventory();
            if (clearExisting)
                thrower.inventory.Clear();
        }

        private IEnumerator RunBuyFreezeCountdown(float seconds)
        {
            _freezeRemaining = Mathf.Clamp(seconds, 0f, 30f);
            int last = -1;
            while (_freezeRemaining > 0f)
            {
                if (HoldForProtectedReconnect)
                {
                    yield return null;
                    continue;
                }
                if (localPause > 0 && !IsOnlineMatch)
                {
                    localPause = Mathf.Max(0, localPause - Time.deltaTime);
                    _buyEndsAt += Time.deltaTime;
                    yield return null;
                    continue;
                }
                int visible = Mathf.CeilToInt(_freezeRemaining);
                if (visible != last)
                {
                    RefreshScoreboards(visible, false);
                    _hud?.ShowRoundBanner($"COMPRA â€¢ INÃCIO EM {visible}s", new Color(.95f, .72f, .22f));
                    _audio?.PlaySound(SoundType.ScopeClick, .5f);
                    last = visible;
                }
                yield return null;
                if (!HoldForProtectedReconnect) _freezeRemaining -= Time.deltaTime;
            }
            _freezeRemaining = 0f;
        }

        public bool TryBuyWeapon(WeaponId id)
        {
            if (!BeginPurchase()) return false;
            bool completed = false;
            try { return completed = PurchaseWeapon(id); }
            finally { FinishPurchase(completed); }
        }

        // Legacy online has no authoritative guest wallet: refusing the local
        // paid purchase for a non-host guest until the network layer gains an
        // authoritative BUY_REQ. Host-local, free-buy (warmup) and offline stay local.
        private bool LegacyOnlinePurchaseBlocked(OnlineMultiplayerManager net)
        {
            if (!IsOnlineMatch || net?.HasRoomRuntime == true) return false;
            if (IsFreeBuyMode) return false;
            if (net != null && net.IsHost) return false;
            return true;
        }

        private bool PurchaseWeapon(WeaponId id)
        {
            if (!CanBuyEquipment || _weaponController == null) return false;
            var net = OnlineMultiplayerManager.Instance;
            if (IsOnlineMatch && net?.HasRoomRuntime == true) return net.RequestRoomPurchase(id);
            if (LegacyOnlinePurchaseBlocked(net)) return false;
            WeaponDefinition def = WeaponDatabase.GetDefinition(id);
            if (def == null || def.isMelee || def.price <= 0) return false;
            // Re-buying the weapon already in the slot would charge full price
            // again for a replacement with no refund receipt. Free-buy modes
            // (training/warmup) keep the refill-by-rebuy convenience.
            if (!IsFreeBuyMode && _weaponController.HasWeapon(id)) return false;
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
            if (!BeginPurchase()) return false;
            bool completed = false;
            try { return completed = PurchaseArmor(body, helmet); }
            finally { FinishPurchase(completed); }
        }

        private bool PurchaseArmor(bool body, bool helmet)
        {
            if (!CanBuyEquipment) return false;
            var net = OnlineMultiplayerManager.Instance;
            if (IsOnlineMatch && net?.HasRoomRuntime == true) return net.RequestRoomArmor(body, helmet);
            if (LegacyOnlinePurchaseBlocked(net)) return false;
            var current = PlayerArmor ?? new ArmorSystem();
            bool buyBody = body && current.NeedsBodyArmor;
            bool buyHelmet = helmet && current.NeedsHelmet;
            if (!buyBody && !buyHelmet) return false;
            int price = (buyBody ? ArmorSystem.BodyArmorPrice : 0) + (buyHelmet ? ArmorSystem.HelmetPrice : 0);
            if (!SpendMoney(price)) return false;

            var previous = current;
            var equipped = current.CopyForPurchase();
            var health = _playerHealth;
            float oldHealth = health.CurrentHealth;
            if (buyBody) equipped.BuyBodyArmor();
            if (buyHelmet) equipped.BuyHelmet();
            health.EquipArmor(equipped);
            float bodyAfter = equipped.BodyArmor, helmetAfter = equipped.HelmetArmor;

            if (CanUseLocalRefundLedger && !IsFreeBuyMode)
                _lastPurchase = new PurchaseReceipt
                {
                    Price = price,
                    Eligible = () => PlayerArmor == equipped && health != null &&
                        equipped.BodyArmor == bodyAfter && equipped.HelmetArmor == helmetAfter && health.CurrentHealth == oldHealth,
                    Undo = () =>
                    {
                        health.EquipArmor(previous);
                        return true;
                    }
                };
            return true;
        }

        public bool TryRefundLastPurchase(out int amount)
        {
            amount = 0;
            if (!BeginPurchase()) return false;
            bool completed = false;
            try { return completed = RefundPurchase(out amount); }
            finally { FinishPurchase(completed); }
        }

        private bool RefundPurchase(out int amount)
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

        public static int UtilityPrice(UtilityType type) => type switch
        {
            UtilityType.Smoke => 300,
            UtilityType.Flash => 200,
            UtilityType.HE => 300,
            UtilityType.Molotov => 400,
            UtilityType.Incendiary => 500,
            UtilityType.Decoy => 50,
            _ => 300
        };

        public bool TryBuyUtility(UtilityType type)
        {
            if (!BeginPurchase()) return false;
            bool completed = false;
            try { return completed = PurchaseUtility(type); }
            finally { FinishPurchase(completed); }
        }

        private bool PurchaseUtility(UtilityType type)
        {
            if (!CanBuyEquipment) return false;
            var net = OnlineMultiplayerManager.Instance;
            if (IsOnlineMatch && net?.HasRoomRuntime == true) return false; // room runtime: sem comando de utilitário por enquanto
            if (LegacyOnlinePurchaseBlocked(net)) return false;
            var thrower = _playerMovement != null ? _playerMovement.GetComponent<CS2Prototype.Combat.GrenadeThrowController>() : FindFirstObjectByType<CS2Prototype.Combat.GrenadeThrowController>();
            if (thrower == null) return false;
            thrower.inventory ??= new UtilityInventory();
            if (!thrower.inventory.CanAdd(type)) return false;
            int price = UtilityPrice(type);
            if (!SpendMoney(price)) return false;
            if (!thrower.inventory.Add(type))
            {
                AddMoney(price);
                return false;
            }
            return true;
        }
    }
}
