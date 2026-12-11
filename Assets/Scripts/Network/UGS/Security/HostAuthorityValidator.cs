using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using CS2Prototype.Network.UGS.Core;

namespace CS2Prototype.Network.UGS.Security
{
    /// <summary>
    /// Categories validated by <see cref="HostAuthorityValidator"/>.
    /// </summary>
    public enum ValidationCategory
    {
        Unknown = 0,
        Purchase = 1,
        Hit = 2,
        RoundAction = 3,
        Movement = 4
    }

    /// <summary>
    /// Result verdict for a host-authority validation check.
    /// </summary>
    public enum ValidationVerdict
    {
        Accepted = 0,
        Rejected = 1,
        Suspicious = 2
    }

    /// <summary>
    /// Immutable validation result returned by the host authority validator.
    /// </summary>
    [Serializable]
    public readonly struct ValidationResult
    {
        public ValidationResult(ValidationCategory category, ValidationVerdict verdict, string reason, int peerId = -1, string subject = null)
        {
            Category = category;
            Verdict = verdict;
            Reason = reason ?? string.Empty;
            PeerId = peerId;
            Subject = subject ?? string.Empty;
            TimestampUtc = DateTime.UtcNow;
        }

        public ValidationCategory Category { get; }
        public ValidationVerdict Verdict { get; }
        public string Reason { get; }
        public int PeerId { get; }
        public string Subject { get; }
        public DateTime TimestampUtc { get; }

        public bool IsAccepted => Verdict == ValidationVerdict.Accepted;

        public override string ToString()
        {
            return $"[{Category}] {Verdict} peer={PeerId} subject='{Subject}' reason='{Reason}'";
        }
    }

    /// <summary>
    /// Purchase validation input. The host should populate fields from authoritative game state.
    /// </summary>
    [Serializable]
    public struct PurchaseValidationRequest
    {
        public int PeerId;
        public string ItemId;
        public int Price;
        public int PlayerMoney;
        public bool IsInBuyZone;
        public bool IsBuyPhase;
        public bool IsAlive;
        public float RoundTimeRemaining;
        public int OwnedItemCount;
        public int MaxOwnedItemCount;
        public float ServerTime;

        public static PurchaseValidationRequest CreateDefault(int peerId, string itemId, int price, int playerMoney)
        {
            // Fail-closed: authoritative zone/phase/alive/ownership state is unknown here and must be
            // populated by the host; the defaults below make ValidatePurchase reject until then.
            return new PurchaseValidationRequest
            {
                PeerId = peerId,
                ItemId = itemId,
                Price = price,
                PlayerMoney = playerMoney,
                IsInBuyZone = false,
                IsBuyPhase = false,
                IsAlive = false,
                RoundTimeRemaining = 0f,
                OwnedItemCount = 0,
                MaxOwnedItemCount = 0,
                ServerTime = Time.realtimeSinceStartup
            };
        }
    }

    /// <summary>
    /// Hit validation input. Damage/weapon/range values should come from server-observed state where possible.
    /// </summary>
    [Serializable]
    public struct HitValidationRequest
    {
        public int AttackerPeerId;
        public int TargetPeerId;
        public float Damage;
        public string WeaponName;
        public bool IsHeadshot;
        public float Distance;
        public float ServerTime;
        public bool AttackerAlive;
        public bool TargetAlive;
        public bool SameTeam;
        public float WeaponFireRate;
        public float MaxWeaponDamage;
        public float MaxDistance;
        public bool HasLineOfSight;

        public static HitValidationRequest CreateDefault(int attackerPeerId, int targetPeerId, float damage, string weaponName)
        {
            // Fail-closed: alive/team/LOS/weapon-table state is not known here and must be populated
            // from authoritative host state; the defaults below make ValidateHit reject until then.
            return new HitValidationRequest
            {
                AttackerPeerId = attackerPeerId,
                TargetPeerId = targetPeerId,
                Damage = damage,
                WeaponName = weaponName,
                IsHeadshot = false,
                Distance = 0f,
                ServerTime = Time.realtimeSinceStartup,
                AttackerAlive = false,
                TargetAlive = false,
                SameTeam = true,
                WeaponFireRate = 0f,
                MaxWeaponDamage = 0f,
                MaxDistance = 0f,
                HasLineOfSight = false
            };
        }
    }

    /// <summary>
    /// Round action validation input. ActionType is intentionally string-based for compile-safe integration.
    /// </summary>
    [Serializable]
    public struct RoundActionValidationRequest
    {
        public int PeerId;
        public string ActionType;
        public string ActionDetail;
        public int RoundNumber;
        public bool IsRoundActive;
        public bool IsFreezeTime;
        public bool IsAlive;
        public bool IsHostOrServer;
        public float ServerTime;
        public float ActionCooldownSeconds;

        public static RoundActionValidationRequest CreateDefault(int peerId, string actionType, int roundNumber)
        {
            // Fail-closed: round phase/alive state is not known here and must be populated by the host.
            return new RoundActionValidationRequest
            {
                PeerId = peerId,
                ActionType = actionType,
                ActionDetail = string.Empty,
                RoundNumber = roundNumber,
                IsRoundActive = false,
                IsFreezeTime = true,
                IsAlive = false,
                IsHostOrServer = false,
                ServerTime = Time.realtimeSinceStartup,
                ActionCooldownSeconds = 0f
            };
        }
    }

    /// <summary>
    /// Movement sanity validation input. Positions/velocities are in Unity world units.
    /// </summary>
    [Serializable]
    public struct MovementValidationRequest
    {
        public int PeerId;
        public Vector3 PreviousPosition;
        public Vector3 CurrentPosition;
        public Vector3 ReportedVelocity;
        public float DeltaTime;
        public bool IsGrounded;
        public bool IsCrouching;
        public float MaxHorizontalSpeed;
        public float MaxVerticalSpeed;
        public float MaxTeleportDistance;
        public float ServerTime;

        public static MovementValidationRequest CreateDefault(int peerId, Vector3 previousPosition, Vector3 currentPosition, float deltaTime)
        {
            return new MovementValidationRequest
            {
                PeerId = peerId,
                PreviousPosition = previousPosition,
                CurrentPosition = currentPosition,
                ReportedVelocity = deltaTime > 0.0001f ? (currentPosition - previousPosition) / deltaTime : Vector3.zero,
                DeltaTime = deltaTime,
                IsGrounded = true,
                IsCrouching = false,
                MaxHorizontalSpeed = 12f,
                MaxVerticalSpeed = 20f,
                MaxTeleportDistance = 5f,
                ServerTime = Time.realtimeSinceStartup
            };
        }
    }

    /// <summary>
    /// Event published when a validation check completes.
    /// Can be observed through <see cref="HostAuthorityValidator.ValidationEvaluated"/> or UGS EventBus.
    /// </summary>
    public readonly struct HostValidationEvent
    {
        public HostValidationEvent(ValidationResult result)
        {
            Result = result;
        }

        public ValidationResult Result { get; }
    }

    /// <summary>
    /// Event published when a validation is rejected or marked suspicious.
    /// </summary>
    public readonly struct HostValidationViolationEvent
    {
        public HostValidationViolationEvent(ValidationResult result, int violationCount)
        {
            Result = result;
            ViolationCount = violationCount;
        }

        public ValidationResult Result { get; }
        public int ViolationCount { get; }
    }

    /// <summary>
    /// Host-authoritative validation for purchases, hits, round actions, and movement sanity.
    /// Designed to be compile-safe and to integrate via UGS EventBus and reflection where possible.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HostAuthorityValidator : MonoBehaviour
    {
        private const string LogPrefix = "[HostAuthorityValidator]";

        [Header("Authority")]
        [SerializeField] private bool requireHostAuthority = true;
        [SerializeField] private bool autoResolveHostAuthority = true;
        // Fail-closed: unresolved authority must not grant host rights. Existing prefab instances
        // serialized with =1 keep that value until resaved; SetHostAuthority is the explicit signal.
        [SerializeField] private bool treatNoNetworkAsHost = false;

        [Header("Purchase Limits")]
        [SerializeField] private int maxPurchasePrice = 16000;
        [SerializeField] private float minPurchaseIntervalSeconds = 0.05f;
        [SerializeField] private int maxPurchasesPerWindow = 12;
        [SerializeField] private float purchaseWindowSeconds = 5f;

        [Header("Hit Limits")]
        [SerializeField] private float maxDamagePerHit = 500f;
        [SerializeField] private float maxHitDistance = 500f;
        [SerializeField] private float minHitIntervalSeconds = 0.03f;
        [SerializeField] private int maxHitsPerWindow = 30;
        [SerializeField] private float hitWindowSeconds = 2f;

        [Header("Round Action Limits")]
        [SerializeField] private float minRoundActionIntervalSeconds = 0.1f;
        [SerializeField] private int maxRoundActionsPerWindow = 10;
        [SerializeField] private float roundActionWindowSeconds = 3f;

        [Header("Movement Sanity")]
        [SerializeField] private float defaultMaxHorizontalSpeed = 12f;
        [SerializeField] private float defaultMaxVerticalSpeed = 20f;
        [SerializeField] private float defaultMaxTeleportDistance = 5f;
        [SerializeField] private float movementSpeedTolerance = 1.35f;
        [SerializeField] private float movementTeleportTolerance = 1.1f;
        [SerializeField] private int maxMovementViolationsBeforeReject = 3;

        [Header("Diagnostics")]
        [SerializeField] private bool verboseLogging = false;

        private readonly object _lock = new object();
        private readonly Dictionary<int, RateWindow> _purchaseWindows = new Dictionary<int, RateWindow>();
        private readonly Dictionary<int, RateWindow> _hitWindows = new Dictionary<int, RateWindow>();
        private readonly Dictionary<int, RateWindow> _roundActionWindows = new Dictionary<int, RateWindow>();
        private readonly Dictionary<int, MovementState> _movementStates = new Dictionary<int, MovementState>();
        private readonly Dictionary<int, int> _violationCounts = new Dictionary<int, int>();
        private readonly List<IDisposable> _eventSubscriptions = new List<IDisposable>();
        private readonly List<IDisposable> _eventBusSubscriptions = new List<IDisposable>();

        private UgsEventBus _eventBus;
        private bool _hostAuthorityResolved;
        private bool _isHostAuthority;
        private float _lastAuthorityResolveTime = -10f;
        private bool _authorityFallbackLogged;
        private bool _peerLeftHooked;

        public static HostAuthorityValidator Instance { get; private set; }

        /// <summary>
        /// Raised after every validation. Invoked on the calling thread.
        /// </summary>
        public event Action<ValidationResult> ValidationEvaluated;

        /// <summary>
        /// Raised when a validation is rejected or marked suspicious.
        /// </summary>
        public event Action<ValidationResult> ValidationViolation;

        public bool RequireHostAuthority
        {
            get => requireHostAuthority;
            set => requireHostAuthority = value;
        }

        public bool IsHostAuthority
        {
            get
            {
                if (!requireHostAuthority)
                    return true;

                if (autoResolveHostAuthority)
                    ResolveHostAuthority();

                return _isHostAuthority;
            }
        }

        public int TotalViolations
        {
            get
            {
                lock (_lock)
                {
                    int total = 0;
                    foreach (KeyValuePair<int, int> pair in _violationCounts)
                        total += pair.Value;
                    return total;
                }
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            ResolveHostAuthority();
            TryAttachEventBus();
            TryHookReflectionIntegrations();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _eventBusSubscriptions.Count; i++)
            {
                try { _eventBusSubscriptions[i]?.Dispose(); }
                catch { /* ignore */ }
            }
            _eventBusSubscriptions.Clear();
            for (int i = 0; i < _eventSubscriptions.Count; i++)
            {
                try { _eventSubscriptions[i]?.Dispose(); }
                catch { /* ignore */ }
            }
            _eventSubscriptions.Clear();

            if (Instance == this)
                Instance = null;
        }

        /// <summary>
        /// Assigns the UGS event bus used for validation event publishing/subscriptions.
        /// </summary>
        public void SetEventBus(UgsEventBus eventBus)
        {
            if (ReferenceEquals(_eventBus, eventBus))
                return;

            for (int i = 0; i < _eventBusSubscriptions.Count; i++)
            {
                try { _eventBusSubscriptions[i]?.Dispose(); }
                catch { /* ignore */ }
            }
            _eventBusSubscriptions.Clear();

            _eventBus = eventBus;
            TryAttachEventBus();
        }

        /// <summary>
        /// Forces host-authority state. Privileged API, internal to the network bootstrap:
        /// the network layer resolves authority explicitly (host start / client join).
        /// </summary>
        internal void SetHostAuthority(bool isHost)
        {
            _isHostAuthority = isHost;
            _hostAuthorityResolved = true;
            _lastAuthorityResolveTime = Time.realtimeSinceStartup;
        }

        /// <summary>
        /// Clears cached host authority resolution so the next check re-resolves via reflection.
        /// </summary>
        public void InvalidateHostAuthority()
        {
            _hostAuthorityResolved = false;
            _lastAuthorityResolveTime = -10f;
        }

        /// <summary>
        /// Validates a purchase request against host-authoritative rules.
        /// </summary>
        public ValidationResult ValidatePurchase(PurchaseValidationRequest request)
        {
            if (!HasAuthority(out ValidationResult authFail, ValidationCategory.Purchase, request.PeerId, request.ItemId))
                return Finalize(authFail);

            string itemId = request.ItemId ?? string.Empty;
            if (request.PeerId < 0 || request.OwnedItemCount < 0 || !IsFinite(request.ServerTime))
                return Finalize(Reject(ValidationCategory.Purchase, request.PeerId, itemId, "Invalid purchase identity, count or timestamp."));
            if (string.IsNullOrWhiteSpace(itemId))
                return Finalize(Reject(ValidationCategory.Purchase, request.PeerId, itemId, "Purchase item id is missing."));

            if (request.Price < 0)
                return Finalize(Reject(ValidationCategory.Purchase, request.PeerId, itemId, "Purchase price cannot be negative."));

            if (request.Price > maxPurchasePrice)
                return Finalize(Reject(ValidationCategory.Purchase, request.PeerId, itemId, $"Purchase price {request.Price} exceeds max {maxPurchasePrice}."));

            if (request.PlayerMoney < request.Price)
                return Finalize(Reject(ValidationCategory.Purchase, request.PeerId, itemId, "Insufficient funds for purchase."));

            if (!request.IsAlive)
                return Finalize(Reject(ValidationCategory.Purchase, request.PeerId, itemId, "Dead players cannot purchase."));

            if (!request.IsBuyPhase)
                return Finalize(Reject(ValidationCategory.Purchase, request.PeerId, itemId, "Purchase rejected outside buy phase."));

            if (!request.IsInBuyZone)
                return Finalize(Reject(ValidationCategory.Purchase, request.PeerId, itemId, "Purchase rejected outside buy zone."));

            if (request.MaxOwnedItemCount >= 0 && request.OwnedItemCount >= request.MaxOwnedItemCount)
                return Finalize(Reject(ValidationCategory.Purchase, request.PeerId, itemId, "Purchase rejected: ownership limit reached."));

            float now = ResolveServerTime(request.ServerTime);
            RateCheck rate = CheckRate(_purchaseWindows, request.PeerId, now, minPurchaseIntervalSeconds, maxPurchasesPerWindow, purchaseWindowSeconds);
            if (!rate.Allowed)
                return Finalize(Reject(ValidationCategory.Purchase, request.PeerId, itemId, rate.Reason));

            return Finalize(Accept(ValidationCategory.Purchase, request.PeerId, itemId, "Purchase accepted."));
        }

        /// <summary>
        /// Validates a hit report against host-authoritative sanity checks.
        /// </summary>
        public ValidationResult ValidateHit(HitValidationRequest request)
        {
            if (!HasAuthority(out ValidationResult authFail, ValidationCategory.Hit, request.AttackerPeerId, request.WeaponName))
                return Finalize(authFail);

            string weapon = request.WeaponName ?? string.Empty;
            if (!IsFinite(request.Damage) || !IsFinite(request.Distance) || !IsFinite(request.ServerTime)
                || !IsFinite(request.MaxWeaponDamage) || !IsFinite(request.MaxDistance) || !IsFinite(request.WeaponFireRate))
                return Finalize(Reject(ValidationCategory.Hit, request.AttackerPeerId, weapon, "Hit sample contains non-finite values."));
            if (request.AttackerPeerId < 0)
                return Finalize(Reject(ValidationCategory.Hit, request.AttackerPeerId, weapon, "Invalid attacker peer id."));

            if (request.TargetPeerId < 0)
                return Finalize(Reject(ValidationCategory.Hit, request.AttackerPeerId, weapon, "Invalid target peer id."));

            if (request.AttackerPeerId == request.TargetPeerId)
                return Finalize(Reject(ValidationCategory.Hit, request.AttackerPeerId, weapon, "Attacker and target cannot be the same peer."));

            if (!request.AttackerAlive)
                return Finalize(Reject(ValidationCategory.Hit, request.AttackerPeerId, weapon, "Dead attacker cannot register hits."));

            if (!request.TargetAlive)
                return Finalize(Reject(ValidationCategory.Hit, request.AttackerPeerId, weapon, "Target is not alive."));

            if (request.SameTeam)
                return Finalize(Reject(ValidationCategory.Hit, request.AttackerPeerId, weapon, "Friendly fire hit rejected by authority."));

            if (request.Damage <= 0f)
                return Finalize(Reject(ValidationCategory.Hit, request.AttackerPeerId, weapon, "Hit damage must be positive."));

            float maxDamage = request.MaxWeaponDamage > 0f ? request.MaxWeaponDamage : maxDamagePerHit;
            if (request.Damage > maxDamage + 0.01f)
                return Finalize(Reject(ValidationCategory.Hit, request.AttackerPeerId, weapon, $"Damage {request.Damage:F2} exceeds max {maxDamage:F2}."));

            if (request.Distance < 0f)
                return Finalize(Suspicious(ValidationCategory.Hit, request.AttackerPeerId, weapon, "Negative hit distance reported."));

            float maxDistance = request.MaxDistance > 0f ? request.MaxDistance : maxHitDistance;
            if (request.Distance > maxDistance)
                return Finalize(Reject(ValidationCategory.Hit, request.AttackerPeerId, weapon, $"Hit distance {request.Distance:F2} exceeds max {maxDistance:F2}."));

            if (!request.HasLineOfSight)
                return Finalize(Suspicious(ValidationCategory.Hit, request.AttackerPeerId, weapon, "Hit reported without line of sight."));

            float now = ResolveServerTime(request.ServerTime);
            float minInterval = request.WeaponFireRate > 0f ? Mathf.Max(minHitIntervalSeconds, request.WeaponFireRate * 0.8f) : minHitIntervalSeconds;
            RateCheck rate = CheckRate(_hitWindows, request.AttackerPeerId, now, minInterval, maxHitsPerWindow, hitWindowSeconds);
            if (!rate.Allowed)
                return Finalize(Reject(ValidationCategory.Hit, request.AttackerPeerId, weapon, rate.Reason));

            return Finalize(Accept(ValidationCategory.Hit, request.AttackerPeerId, weapon, "Hit accepted."));
        }

        /// <summary>
        /// Validates a round action request (plant/defuse/buy vote/timeout/surrender/etc.).
        /// </summary>
        public ValidationResult ValidateRoundAction(RoundActionValidationRequest request)
        {
            if (!HasAuthority(out ValidationResult authFail, ValidationCategory.RoundAction, request.PeerId, request.ActionType))
                return Finalize(authFail);

            string actionType = request.ActionType ?? string.Empty;
            if (request.PeerId < 0 || !IsFinite(request.ServerTime) || !IsFinite(request.ActionCooldownSeconds))
                return Finalize(Reject(ValidationCategory.RoundAction, request.PeerId, actionType, "Invalid round action identity or time."));
            if (string.IsNullOrWhiteSpace(actionType))
                return Finalize(Reject(ValidationCategory.RoundAction, request.PeerId, actionType, "Round action type is missing."));

            if (request.RoundNumber < 0)
                return Finalize(Reject(ValidationCategory.RoundAction, request.PeerId, actionType, "Round number cannot be negative."));

            if (!request.IsRoundActive && !IsRoundSetupAction(actionType))
                return Finalize(Reject(ValidationCategory.RoundAction, request.PeerId, actionType, "Round action rejected: round is not active."));

            if (request.IsFreezeTime && !IsFreezeTimeAllowedAction(actionType))
                return Finalize(Reject(ValidationCategory.RoundAction, request.PeerId, actionType, "Round action rejected during freeze time."));

            if (!request.IsAlive && RequiresAlive(actionType))
                return Finalize(Reject(ValidationCategory.RoundAction, request.PeerId, actionType, "Dead player cannot perform this round action."));

            if (RequiresHost(actionType) && !request.IsHostOrServer)
                return Finalize(Reject(ValidationCategory.RoundAction, request.PeerId, actionType, "Round action requires host/server authority."));

            float now = ResolveServerTime(request.ServerTime);
            float minInterval = Mathf.Max(minRoundActionIntervalSeconds, request.ActionCooldownSeconds);
            RateCheck rate = CheckRate(_roundActionWindows, request.PeerId, now, minInterval, maxRoundActionsPerWindow, roundActionWindowSeconds);
            if (!rate.Allowed)
                return Finalize(Reject(ValidationCategory.RoundAction, request.PeerId, actionType, rate.Reason));

            return Finalize(Accept(ValidationCategory.RoundAction, request.PeerId, actionType, "Round action accepted."));
        }

        /// <summary>
        /// Validates movement sanity for a peer. Maintains lightweight per-peer movement history.
        /// </summary>
        public ValidationResult ValidateMovement(MovementValidationRequest request)
        {
            if (!HasAuthority(out ValidationResult authFail, ValidationCategory.Movement, request.PeerId, "movement"))
                return Finalize(authFail);

            if (request.PeerId < 0)
                return Finalize(Reject(ValidationCategory.Movement, request.PeerId, "movement", "Invalid peer id for movement sample."));

            if (!IsFinite(request.DeltaTime) || request.DeltaTime <= 0f)
                return Finalize(Suspicious(ValidationCategory.Movement, request.PeerId, "movement", "Movement deltaTime must be positive."));

            if (!IsFinite(request.PreviousPosition) || !IsFinite(request.CurrentPosition) || !IsFinite(request.ReportedVelocity)
                || !IsFinite(request.ServerTime) || !IsFinite(request.MaxHorizontalSpeed)
                || !IsFinite(request.MaxVerticalSpeed) || !IsFinite(request.MaxTeleportDistance))
                return Finalize(Reject(ValidationCategory.Movement, request.PeerId, "movement", "Movement sample contains non-finite values."));

            // Prefer the last server-side sample over the caller-reported previous position/time:
            // trusting the payload would let a peer declare prev≈current and bypass speed checks.
            Vector3 previousPosition = request.PreviousPosition;
            float deltaTime = request.DeltaTime;
            lock (_lock)
            {
                if (_movementStates.TryGetValue(request.PeerId, out MovementState remembered) && remembered.HasSample)
                {
                    previousPosition = remembered.LastPosition;
                    float rememberedDt = ResolveServerTime(request.ServerTime) - remembered.LastServerTime;
                    if (rememberedDt > 0.0001f && rememberedDt < 5f)
                        deltaTime = rememberedDt;
                }
            }

            Vector3 delta = request.CurrentPosition - previousPosition;
            float horizontalDistance = new Vector2(delta.x, delta.z).magnitude;
            float verticalDistance = Mathf.Abs(delta.y);
            float horizontalSpeed = horizontalDistance / Mathf.Max(deltaTime, 0.0001f);
            float verticalSpeed = verticalDistance / Mathf.Max(deltaTime, 0.0001f);

            float maxHorizontalSpeed = (request.MaxHorizontalSpeed > 0f ? request.MaxHorizontalSpeed : defaultMaxHorizontalSpeed) * movementSpeedTolerance;
            float maxVerticalSpeed = (request.MaxVerticalSpeed > 0f ? request.MaxVerticalSpeed : defaultMaxVerticalSpeed) * movementSpeedTolerance;
            float maxTeleportDistance = (request.MaxTeleportDistance > 0f ? request.MaxTeleportDistance : defaultMaxTeleportDistance) * movementTeleportTolerance;

            if (horizontalDistance > maxTeleportDistance || verticalDistance > maxTeleportDistance * 2f)
            {
                RegisterMovementViolation(request.PeerId);
                return Finalize(Reject(ValidationCategory.Movement, request.PeerId, "movement",
                    $"Teleport detected: horizontal={horizontalDistance:F2}, vertical={verticalDistance:F2}, max={maxTeleportDistance:F2}."));
            }

            if (horizontalSpeed > maxHorizontalSpeed)
            {
                int violations = RegisterMovementViolation(request.PeerId);
                ValidationVerdict verdict = violations >= maxMovementViolationsBeforeReject ? ValidationVerdict.Rejected : ValidationVerdict.Suspicious;
                return Finalize(new ValidationResult(ValidationCategory.Movement, verdict,
                    $"Horizontal speed {horizontalSpeed:F2} exceeds max {maxHorizontalSpeed:F2}.", request.PeerId, "movement"));
            }

            if (verticalSpeed > maxVerticalSpeed && !request.IsGrounded)
            {
                int violations = RegisterMovementViolation(request.PeerId);
                ValidationVerdict verdict = violations >= maxMovementViolationsBeforeReject ? ValidationVerdict.Rejected : ValidationVerdict.Suspicious;
                return Finalize(new ValidationResult(ValidationCategory.Movement, verdict,
                    $"Vertical speed {verticalSpeed:F2} exceeds max {maxVerticalSpeed:F2}.", request.PeerId, "movement"));
            }

            float reportedHorizontalSpeed = new Vector2(request.ReportedVelocity.x, request.ReportedVelocity.z).magnitude;
            if (reportedHorizontalSpeed > maxHorizontalSpeed * 1.5f)
            {
                RegisterMovementViolation(request.PeerId);
                return Finalize(Suspicious(ValidationCategory.Movement, request.PeerId, "movement",
                    $"Reported velocity {reportedHorizontalSpeed:F2} exceeds sane bound {maxHorizontalSpeed * 1.5f:F2}."));
            }

            ResetMovementViolations(request.PeerId);
            RememberMovementSample(request.PeerId, request.CurrentPosition, ResolveServerTime(request.ServerTime));
            return Finalize(Accept(ValidationCategory.Movement, request.PeerId, "movement", "Movement accepted."));
        }

        /// <summary>
        /// Clears rate-limit and movement history for a peer (e.g., on disconnect).
        /// </summary>
        public void ClearPeerState(int peerId)
        {
            lock (_lock)
            {
                _purchaseWindows.Remove(peerId);
                _hitWindows.Remove(peerId);
                _roundActionWindows.Remove(peerId);
                _movementStates.Remove(peerId);
                _violationCounts.Remove(peerId);
            }
        }

        /// <summary>
        /// Clears all cached validation state.
        /// </summary>
        public void ClearAllState()
        {
            lock (_lock)
            {
                _purchaseWindows.Clear();
                _hitWindows.Clear();
                _roundActionWindows.Clear();
                _movementStates.Clear();
                _violationCounts.Clear();
            }
        }

        /// <summary>
        /// Gets the current violation count for a peer.
        /// </summary>
        public int GetViolationCount(int peerId)
        {
            lock (_lock)
            {
                return _violationCounts.TryGetValue(peerId, out int count) ? count : 0;
            }
        }

        private bool HasAuthority(out ValidationResult failResult, ValidationCategory category, int peerId, string subject)
        {
            // Lazy retry: the Awake hook may have run before GameManager/the service existed.
            if (!_peerLeftHooked)
                TryHookNetworkService();

            if (IsHostAuthority)
            {
                failResult = default;
                return true;
            }

            failResult = Reject(category, peerId, subject, "Host authority required for validation.");
            return false;
        }

        private ValidationResult Finalize(ValidationResult result)
        {
            if (result.Verdict != ValidationVerdict.Accepted)
                IncrementViolation(result.PeerId);

            if (verboseLogging || result.Verdict != ValidationVerdict.Accepted)
                Debug.Log($"{LogPrefix} {result}");

            InvokeSafely(ValidationEvaluated, result);

            if (result.Verdict != ValidationVerdict.Accepted)
                InvokeSafely(ValidationViolation, result);

            PublishEventBus(result);
            return result;
        }

        private static void InvokeSafely(Action<ValidationResult> handlers, ValidationResult result)
        {
            if (handlers == null)
                return;
            foreach (Action<ValidationResult> handler in handlers.GetInvocationList())
            {
                try { handler(result); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }

        private void PublishEventBus(ValidationResult result)
        {
            UgsEventBus bus = _eventBus;
            if (bus == null)
                return;

            try
            {
                bus.Publish(new HostValidationEvent(result));
                if (result.Verdict != ValidationVerdict.Accepted)
                    bus.Publish(new HostValidationViolationEvent(result, GetViolationCount(result.PeerId)));
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        private void TryAttachEventBus()
        {
            if (_eventBus == null)
                _eventBus = FindEventBusByReflection();

            UgsEventBus bus = _eventBus;
            if (bus == null)
                return;

            // Optional integration: if other systems publish these request events on the shared bus,
            // the validator can evaluate them. The validator itself does not require them.
            TrySubscribeRequestEvent(bus, "CS2Prototype.Network.UGS.Security.PurchaseValidationRequestedEvent");
            TrySubscribeRequestEvent(bus, "CS2Prototype.Network.UGS.Security.HitValidationRequestedEvent");
            TrySubscribeRequestEvent(bus, "CS2Prototype.Network.UGS.Security.RoundActionValidationRequestedEvent");
            TrySubscribeRequestEvent(bus, "CS2Prototype.Network.UGS.Security.MovementValidationRequestedEvent");
        }

        private void TrySubscribeRequestEvent(UgsEventBus bus, string typeName)
        {
            try
            {
                Type eventType = FindType(typeName);
                if (eventType == null)
                    return;

                MethodInfo openHandler = typeof(HostAuthorityValidator).GetMethod(nameof(HandleReflectedRequest), BindingFlags.Instance | BindingFlags.NonPublic);
                if (openHandler == null)
                    return;

                MethodInfo closedHandler = openHandler.MakeGenericMethod(eventType);
                MethodInfo subscribeGeneric = FindGenericMethod(bus.GetType(), "Subscribe", 1, 1);
                if (subscribeGeneric == null)
                    return;

                MethodInfo subscribe = subscribeGeneric.MakeGenericMethod(eventType);
                Type actionType = typeof(Action<>).MakeGenericType(eventType);
                Delegate del = Delegate.CreateDelegate(actionType, this, closedHandler, false);
                if (del == null)
                    return;

                object token = subscribe.Invoke(bus, new object[] { del });
                if (token is IDisposable disposable)
                    _eventBusSubscriptions.Add(disposable);

                if (verboseLogging)
                    Debug.Log($"{LogPrefix} Subscribed reflected request handler for {typeName}.");
            }
            catch
            {
                // Optional integration path; ignore failures to keep compile/runtime safe.
            }
        }

        private void HandleReflectedRequest<T>(T evt)
        {
            if (evt == null)
                return;

            if (TryReadStructField(evt, "Request", out object requestObj))
            {
                DispatchRequestObject(requestObj);
                return;
            }

            DispatchRequestObject(evt);
        }

        private void DispatchRequestObject(object requestObj)
        {
            switch (requestObj)
            {
                case PurchaseValidationRequest purchase:
                    ValidatePurchase(purchase);
                    break;
                case HitValidationRequest hit:
                    ValidateHit(hit);
                    break;
                case RoundActionValidationRequest roundAction:
                    ValidateRoundAction(roundAction);
                    break;
                case MovementValidationRequest movement:
                    ValidateMovement(movement);
                    break;
            }
        }

        private void TryHookReflectionIntegrations()
        {
            // Best-effort integration. These systems may expose C# events with compatible signatures.
            // We do not hard-depend on them to keep this validator compile-safe and self-contained.
            TryHookNetworkService();
            TryHookGameManager();
        }

        private void TryHookNetworkService()
        {
            if (_peerLeftHooked)
                return;

            object service = FindNetworkServiceInstance();
            if (service == null)
                return;

            _peerLeftHooked = TrySubscribeEvent(service, "OnPeerLeft", nameof(OnPeerLeftReflection));
        }

        private void TryHookGameManager()
        {
            object gm = FindSingletonInstance("CS2Prototype.Core.GameManager") ?? FindSingletonInstance("GameManager");
            if (gm == null)
                return;

            TrySubscribeEvent(gm, "OnRoundStart", nameof(OnRoundBoundaryReflection));
            TrySubscribeEvent(gm, "OnRoundEnded", nameof(OnRoundBoundaryReflection));
        }

        private void OnPeerLeftReflection(int peerId)
        {
            ClearPeerState(peerId);
        }

        private void OnRoundBoundaryReflection()
        {
            lock (_lock)
            {
                _purchaseWindows.Clear();
                _hitWindows.Clear();
                _roundActionWindows.Clear();
                // Keep movement state/violations across round boundary; clear rate windows only.
            }
        }

        private bool TrySubscribeEvent(object target, string eventName, string handlerMethodName)
        {
            try
            {
                EventInfo evt = target.GetType().GetEvent(eventName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (evt == null || evt.EventHandlerType == null)
                    return false;

                MethodInfo handlerMethod = typeof(HostAuthorityValidator).GetMethod(handlerMethodName, BindingFlags.Instance | BindingFlags.NonPublic);
                if (handlerMethod == null)
                    return false;

                Delegate handler = Delegate.CreateDelegate(evt.EventHandlerType, this, handlerMethod, false);
                if (handler == null)
                    return false;

                evt.AddEventHandler(target, handler);
                _eventSubscriptions.Add(new DelegateSubscription(target, evt, handler));
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void ResolveHostAuthority()
        {
            if (_hostAuthorityResolved && !autoResolveHostAuthority)
                return;

            // Throttle reflection re-resolution (the auto-resolve path runs on every validation).
            float now = Time.realtimeSinceStartup;
            if (_hostAuthorityResolved && now - _lastAuthorityResolveTime < 0.5f)
                return;
            _lastAuthorityResolveTime = now;

            bool resolved;
            bool isHost = ResolveHostAuthorityByReflection(out resolved);
            if (resolved)
            {
                _isHostAuthority = isHost;
                _hostAuthorityResolved = true;
                return;
            }

            if (!_hostAuthorityResolved)
            {
                _isHostAuthority = treatNoNetworkAsHost;
                _hostAuthorityResolved = true;
                if (!_authorityFallbackLogged)
                {
                    _authorityFallbackLogged = true;
                    Debug.LogWarning($"{LogPrefix} Host authority could not be resolved; falling back to treatNoNetworkAsHost={treatNoNetworkAsHost}.");
                }
            }
        }

        private bool ResolveHostAuthorityByReflection(out bool resolved)
        {
            resolved = false;

            object networkService = FindNetworkServiceInstance();
            if (networkService != null)
            {
                if (TryReadBoolMember(networkService, "IsHost", out bool isHost))
                {
                    resolved = true;
                    return isHost;
                }

                if (TryReadBoolMember(networkService, "IsServer", out bool isServer))
                {
                    resolved = true;
                    return isServer;
                }

                if (TryReadBoolMember(networkService, "IsOnlineActive", out bool isOnlineActive) && !isOnlineActive)
                {
                    resolved = true;
                    return treatNoNetworkAsHost;
                }
            }

            object netManager = FindSingletonInstance("Unity.Netcode.NetworkManager") ?? FindSingletonInstance("NetworkManager");
            if (netManager != null)
            {
                if (TryReadBoolMember(netManager, "IsHost", out bool nmIsHost))
                {
                    resolved = true;
                    return nmIsHost;
                }
                if (TryReadBoolMember(netManager, "IsServer", out bool nmIsServer))
                {
                    resolved = true;
                    return nmIsServer;
                }
            }

            object gameManager = FindSingletonInstance("CS2Prototype.Core.GameManager") ?? FindSingletonInstance("GameManager");
            if (gameManager != null)
            {
                if (TryReadBoolMember(gameManager, "IsHost", out bool gmIsHost))
                {
                    resolved = true;
                    return gmIsHost;
                }

                if (TryReadBoolMember(gameManager, "IsServer", out bool gmIsServer))
                {
                    resolved = true;
                    return gmIsServer;
                }
            }

            return false;
        }

        private object FindNetworkServiceInstance()
        {
            object gm = FindSingletonInstance("CS2Prototype.Core.GameManager") ?? FindSingletonInstance("GameManager");
            if (gm == null)
                return null;

            if (TryReadMember(gm, "NetworkService", out object svc) && svc != null)
                return svc;

            if (TryReadMember(gm, "networkService", out object svcField) && svcField != null)
                return svcField;

            return null;
        }

        private static UgsEventBus FindEventBusByReflection()
        {
            // Common patterns: static Instance/Current/EventBus, or singleton services exposing EventBus property.
            Type[] candidates =
            {
                FindType("CS2Prototype.Network.UGS.Core.UgsEventBusService"),
                FindType("CS2Prototype.Network.UGS.Core.UgsRuntime"),
                FindType("CS2Prototype.Network.UGS.Core.UgsBootstrap"),
                FindType("CS2Prototype.Network.UGS.Core.NetworkServiceSelector")
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                Type type = candidates[i];
                if (type == null) continue;

                object instance = ReadStaticMember(type, "Instance") ?? ReadStaticMember(type, "Current") ?? ReadStaticMember(type, "Singleton");
                if (instance != null && TryReadMember(instance, "EventBus", out object busObj) && busObj is UgsEventBus instBus)
                    return instBus;

                object staticBus = ReadStaticMember(type, "EventBus") ?? ReadStaticMember(type, "Bus");
                if (staticBus is UgsEventBus sBus)
                    return sBus;
            }

            return null;
        }

        private static bool IsRoundSetupAction(string actionType)
        {
            return ContainsIgnoreCase(actionType, "join")
                || ContainsIgnoreCase(actionType, "ready")
                || ContainsIgnoreCase(actionType, "load")
                || ContainsIgnoreCase(actionType, "warmup")
                || ContainsIgnoreCase(actionType, "vote");
        }

        private static bool IsFreezeTimeAllowedAction(string actionType)
        {
            return ContainsIgnoreCase(actionType, "buy")
                || ContainsIgnoreCase(actionType, "purchase")
                || ContainsIgnoreCase(actionType, "pickup")
                || ContainsIgnoreCase(actionType, "drop")
                || ContainsIgnoreCase(actionType, "switch")
                || ContainsIgnoreCase(actionType, "vote")
                || ContainsIgnoreCase(actionType, "timeout")
                || ContainsIgnoreCase(actionType, "ready");
        }

        private static bool RequiresAlive(string actionType)
        {
            if (ContainsIgnoreCase(actionType, "chat") || ContainsIgnoreCase(actionType, "vote") ||
                ContainsIgnoreCase(actionType, "timeout") || ContainsIgnoreCase(actionType, "surrender") ||
                ContainsIgnoreCase(actionType, "spectate"))
                return false;

            return ContainsIgnoreCase(actionType, "shoot")
                || ContainsIgnoreCase(actionType, "fire")
                || ContainsIgnoreCase(actionType, "plant")
                || ContainsIgnoreCase(actionType, "defuse")
                || ContainsIgnoreCase(actionType, "throw")
                || ContainsIgnoreCase(actionType, "reload")
                || ContainsIgnoreCase(actionType, "drop")
                || ContainsIgnoreCase(actionType, "pickup")
                || ContainsIgnoreCase(actionType, "use")
                || ContainsIgnoreCase(actionType, "move")
                || ContainsIgnoreCase(actionType, "buy")
                || ContainsIgnoreCase(actionType, "purchase");
        }

        private static bool RequiresHost(string actionType)
        {
            return ContainsIgnoreCase(actionType, "forcerestart")
                || ContainsIgnoreCase(actionType, "force_restart")
                || ContainsIgnoreCase(actionType, "setphase")
                || ContainsIgnoreCase(actionType, "skipwarmup")
                || ContainsIgnoreCase(actionType, "admin");
        }

        private static bool ContainsIgnoreCase(string source, string value)
        {
            return !string.IsNullOrEmpty(source) && source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static float ResolveServerTime(float providedTime)
        {
            if (providedTime > 0f)
                return providedTime;
            return Time.realtimeSinceStartup;
        }

        private static ValidationResult Accept(ValidationCategory category, int peerId, string subject, string reason)
        {
            return new ValidationResult(category, ValidationVerdict.Accepted, reason, peerId, subject);
        }

        private static ValidationResult Reject(ValidationCategory category, int peerId, string subject, string reason)
        {
            return new ValidationResult(category, ValidationVerdict.Rejected, reason, peerId, subject);
        }

        private static ValidationResult Suspicious(ValidationCategory category, int peerId, string subject, string reason)
        {
            return new ValidationResult(category, ValidationVerdict.Suspicious, reason, peerId, subject);
        }

        private RateCheck CheckRate(Dictionary<int, RateWindow> windows, int peerId, float now, float minInterval, int maxInWindow, float windowSeconds)
        {
            lock (_lock)
            {
                if (!windows.TryGetValue(peerId, out RateWindow window))
                {
                    window = new RateWindow();
                    windows[peerId] = window;
                }

                if (minInterval > 0f && window.HasLastTime && now - window.LastTime < minInterval)
                    return RateCheck.Deny($"Rate limit: interval {now - window.LastTime:F3}s < min {minInterval:F3}s.");

                if (windowSeconds > 0f && maxInWindow > 0)
                {
                    window.Prune(now, windowSeconds);
                    if (window.Count >= maxInWindow)
                        return RateCheck.Deny($"Rate limit: {window.Count} actions in {windowSeconds:F2}s window (max {maxInWindow}).");
                    window.Record(now);
                }
                else
                {
                    window.Clear();
                }

                window.LastTime = now;
                window.HasLastTime = true;
                return RateCheck.Allow();
            }
        }

        private void IncrementViolation(int peerId)
        {
            if (peerId < 0)
                return;

            lock (_lock)
            {
                _violationCounts.TryGetValue(peerId, out int count);
                _violationCounts[peerId] = count < int.MaxValue ? count + 1 : count;
            }
        }

        private int RegisterMovementViolation(int peerId)
        {
            lock (_lock)
            {
                if (!_movementStates.TryGetValue(peerId, out MovementState state))
                {
                    state = new MovementState();
                    _movementStates[peerId] = state;
                }
                if (state.ConsecutiveViolations < int.MaxValue) state.ConsecutiveViolations++;
                return state.ConsecutiveViolations;
            }
        }

        private void ResetMovementViolations(int peerId)
        {
            lock (_lock)
            {
                if (_movementStates.TryGetValue(peerId, out MovementState state))
                    state.ConsecutiveViolations = 0;
            }
        }

        private void RememberMovementSample(int peerId, Vector3 position, float serverTime)
        {
            lock (_lock)
            {
                if (!_movementStates.TryGetValue(peerId, out MovementState state))
                {
                    state = new MovementState();
                    _movementStates[peerId] = state;
                }

                state.LastPosition = position;
                state.LastServerTime = serverTime;
                state.HasSample = true;
            }
        }

        private static bool IsFinite(Vector3 v)
        {
            return !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
                     float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static bool TryReadBoolMember(object obj, string name, out bool value)
        {
            value = false;
            if (!TryReadMember(obj, name, out object raw) || raw == null)
                return false;
            if (raw is bool b)
            {
                value = b;
                return true;
            }
            return false;
        }

        private static bool TryReadMember(object obj, string name, out object value)
        {
            value = null;
            if (obj == null || string.IsNullOrEmpty(name))
                return false;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.IgnoreCase;
            Type type = obj.GetType();
            try
            {
                PropertyInfo prop = type.GetProperty(name, flags);
                if (prop != null && prop.CanRead && prop.GetIndexParameters().Length == 0)
                {
                    value = prop.GetValue(obj);
                    return true;
                }

                FieldInfo field = type.GetField(name, flags);
                if (field != null)
                {
                    value = field.GetValue(obj);
                    return true;
                }
            }
            catch
            {
                // Reflection access can fail on some targets; treat as unavailable.
            }

            return false;
        }

        private static bool TryReadStructField(object obj, string name, out object value)
        {
            value = null;
            if (obj == null) return false;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.IgnoreCase;
            Type type = obj.GetType();
            try
            {
                FieldInfo field = type.GetField(name, flags);
                if (field != null)
                {
                    value = field.GetValue(obj);
                    return true;
                }

                PropertyInfo prop = type.GetProperty(name, flags);
                if (prop != null && prop.CanRead)
                {
                    value = prop.GetValue(obj);
                    return true;
                }
            }
            catch
            {
                // ignore
            }

            return false;
        }

        private static object ReadStaticMember(Type type, string name)
        {
            if (type == null || string.IsNullOrEmpty(name))
                return null;

            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.IgnoreCase;
            try
            {
                PropertyInfo prop = type.GetProperty(name, flags);
                if (prop != null && prop.CanRead && prop.GetIndexParameters().Length == 0)
                    return prop.GetValue(null);

                FieldInfo field = type.GetField(name, flags);
                if (field != null)
                    return field.GetValue(null);
            }
            catch
            {
                // ignore
            }

            return null;
        }

        private static MethodInfo FindGenericMethod(Type type, string name, int genericArgCount, int parameterCount)
        {
            if (type == null) return null;
            MethodInfo[] methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo m = methods[i];
                if (!string.Equals(m.Name, name, StringComparison.Ordinal))
                    continue;
                if (!m.IsGenericMethodDefinition || m.GetGenericArguments().Length != genericArgCount)
                    continue;
                if (m.GetParameters().Length != parameterCount)
                    continue;
                return m;
            }
            return null;
        }

        private static object FindSingletonInstance(string typeName)
        {
            Type type = FindType(typeName);
            if (type == null)
                return null;

            object instance = ReadStaticMember(type, "Instance") ?? ReadStaticMember(type, "Current") ?? ReadStaticMember(type, "Singleton");
            if (instance != null)
                return instance;

            // Unity singleton fallback: FindObjectOfType via reflection to avoid hard dependency.
            try
            {
                MethodInfo findMethod = null;
                MethodInfo[] methods = typeof(UnityEngine.Object).GetMethods(BindingFlags.Public | BindingFlags.Static);
                for (int i = 0; i < methods.Length; i++)
                {
                    MethodInfo m = methods[i];
                    if (m.Name != "FindObjectOfType" || !m.IsGenericMethodDefinition) continue;
                    if (m.GetParameters().Length != 0) continue;
                    findMethod = m;
                    break;
                }

                if (findMethod != null)
                {
                    object found = findMethod.MakeGenericMethod(type).Invoke(null, null);
                    if (found != null)
                        return found;
                }
            }
            catch
            {
                // ignore
            }

            return null;
        }

        private static Type FindType(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;

            Type type = Type.GetType(name);
            if (type != null)
                return type;

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Assembly assembly = assemblies[i];
                try
                {
                    type = assembly.GetType(name);
                    if (type != null)
                        return type;
                }
                catch
                {
                    // Ignore assembly inspection failures.
                }
            }

            // Try by simple name
            for (int i = 0; i < assemblies.Length; i++)
            {
                Assembly assembly = assemblies[i];
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch { continue; }

                for (int j = 0; j < types.Length; j++)
                {
                    Type t = types[j];
                    if (t == null) continue;
                    if (string.Equals(t.FullName, name, StringComparison.Ordinal) ||
                        string.Equals(t.Name, name, StringComparison.Ordinal))
                        return t;
                }
            }

            return null;
        }

        private readonly struct RateCheck
        {
            private RateCheck(bool allowed, string reason)
            {
                Allowed = allowed;
                Reason = reason ?? string.Empty;
            }

            public bool Allowed { get; }
            public string Reason { get; }

            public static RateCheck Allow() => new RateCheck(true, string.Empty);
            public static RateCheck Deny(string reason) => new RateCheck(false, reason);
        }

        private sealed class RateWindow
        {
            private readonly List<float> _timestamps = new List<float>(16);
            public float LastTime;
            public bool HasLastTime;

            public int Count => _timestamps.Count;

            public void Record(float time)
            {
                _timestamps.Add(time);
            }

            public void Clear() => _timestamps.Clear();

            public void Prune(float now, float windowSeconds)
            {
                float minTime = now - windowSeconds;
                int removeCount = 0;
                for (int i = 0; i < _timestamps.Count; i++)
                {
                    if (_timestamps[i] >= minTime)
                        break;
                    removeCount++;
                }

                if (removeCount > 0)
                    _timestamps.RemoveRange(0, removeCount);
            }
        }

        private sealed class MovementState
        {
            public bool HasSample;
            public Vector3 LastPosition;
            public float LastServerTime;
            public int ConsecutiveViolations;
        }

        private sealed class DelegateSubscription : IDisposable
        {
            private object _target;
            private EventInfo _eventInfo;
            private Delegate _handler;

            public DelegateSubscription(object target, EventInfo eventInfo, Delegate handler)
            {
                _target = target;
                _eventInfo = eventInfo;
                _handler = handler;
            }

            public void Dispose()
            {
                object target = _target;
                EventInfo evt = _eventInfo;
                Delegate handler = _handler;
                _target = null;
                _eventInfo = null;
                _handler = null;

                if (target == null || evt == null || handler == null)
                    return;

                try { evt.RemoveEventHandler(target, handler); }
                catch { /* ignore */ }
            }
        }
    }
}
