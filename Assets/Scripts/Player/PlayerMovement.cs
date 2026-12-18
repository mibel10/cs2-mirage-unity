using UnityEngine;
using CS2Prototype.Audio;
using CS2Prototype.Core;
using CS2Prototype.UI;

namespace CS2Prototype.Player
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMovement : MonoBehaviour
    {
        [Header("References")]
        public Transform cameraTransform;

        [Header("CS2 / Source Tactical Movement & Bhop")]
        public float runSpeed = 6.2f;          // ~250 u/s in CS2
        public float walkSpeed = 3.25f;
        public float crouchSpeed = 2.4f;
        public float groundFriction = 5.6f;
        public float groundAccelerate = 8.5f;
        public float stopSpeed = 2.0f;
        [Range(1f, 3f)] public float releaseBraking = 1.65f;
        [Range(1f, 3f)] public float counterAcceleration = 1.85f;

        [Header("Air-Strafing & Bhopping")]
        public float airAccelerate = 85f;
        public float airWishSpeedCap = 1.15f;
        [Range(45f, 540f)] public float airTurnDegreesPerSecond = 270f;
        public float maxBhopSpeed = 10.8f;     // ~435 u/s bhop cap
        public float jumpForce = 6.1f;
        public float gravity = -19.8f;
        public float jumpBufferWindow = 0.14f;

        [Header("Edgebug (landing exactly on a box/platform edge)")]
        public const float DefaultEdgeBugMinFallSpeed = 7f;
        public const float DefaultEdgeBugMaxSupportRatio = 0.5f;
        public const float DefaultEdgeBugEdgeMargin = 0.2f;
        public float edgeBugMinFallSpeed = DefaultEdgeBugMinFallSpeed;
        public float edgeBugMaxSupportRatio = DefaultEdgeBugMaxSupportRatio;
        public float edgeBugEdgeMargin = DefaultEdgeBugEdgeMargin;

        [Header("Crouch Settings")]
        public float standingHeight = 1.8f;
        public float crouchHeight = 1.15f;
        public float standingCamY = 1.58f;
        public float crouchCamY = 0.95f;
        public float crouchLerpSpeed = 14f;

        [Header("Mouse Look")]
        public float mouseSensitivity = 2.0f;
        public float maxLookAngle = 88f;

        private CharacterController _cc;
        private Vector3 _horizontalVelocity;
        private float _currentPlanarSpeed;
        private float _verticalVelocity;
        private float _cameraPitch;
        private float _recoilPitch;
        private float _recoilYaw;
        private float _sensitivityMultiplier = 1f;
        private float _weaponSpeedMultiplier = 1f;
        private bool _inputEnabled = true;
        private bool _movementFrozen;
        private bool _objectiveInteraction;
        private bool _cursorLockRequested;
        private int _movementSampleFrame = -1;
        private float _landingDip;
        private bool _resolvingMove;
        private Vector3 _wallClippedVelocity;
        private TrainingLadder _trainingLadder;
        private GameManager _ladderGame;
        private bool _climbingLadder, _mountFromFloor, _mountFromDeck, _ladderExitTop, _ladderStartedAtTop;
        private float _ladderRungTravel, _ladderRemountAt;
        internal string TrainingLadderHint
        {
            get
            {
                if (_climbingLadder) return _ladderStartedAtTop
                    ? "ESCADA · Frente desce • Trás sobe • Salto solta"
                    : "ESCADA · Frente sobe • Trás desce • Salto solta";
                if (!LadderAvailable) return null;
                return TrainingLadder.Entry(_trainingLadder.Frame.InverseTransformPoint(transform.position),
                    _trainingLadder.Frame.InverseTransformDirection(transform.forward).z) != 0
                    ? "ESCADA · Olhe para a escada e avance" : null;
            }
        }
        private float _jumpBufferTimer;
        private float _groundedGraceTimer;
        private float _tagElapsed, _tagDuration, _strideDistance, _capsuleFootOffset;
        private float _tagStartMultiplier = 1f;
        private const float PhysicsSlice = 1f / 60f;
        private const int MaxPhysicsSlices = 12;
        public float lastHitCaliberPower = 1.0f;
        private SurfaceType _currentSurface = SurfaceType.Concrete;
        private float _surfaceFrictionMultiplier = 1f;
        private ProceduralAudio _audio;
        private HUDController _hud;

        public float CurrentHorizontalSpeed => _currentPlanarSpeed;
        public float SourceUnitsSpeed => CurrentHorizontalSpeed * (250f / Mathf.Max(0.01f, runSpeed));
        public bool IsPhysicallyGrounded => _cc != null && _cc.isGrounded && _verticalVelocity <= 0f;
        public bool IsGrounded => IsPhysicallyGrounded || (_verticalVelocity <= 0f && _groundedGraceTimer > 0f);
        public Vector3 Velocity => new Vector3(_horizontalVelocity.x, _verticalVelocity, _horizontalVelocity.z);
        public float VerticalVelocity => _verticalVelocity;
        public bool LastLandingWasEdgeBug { get; private set; }
        public Quaternion AimRotation => (cameraTransform != null && cameraTransform.parent != null
            ? cameraTransform.parent.rotation : transform.rotation) * Quaternion.Euler(_cameraPitch, 0f, 0f);
        public Vector2 VisualRecoil => new Vector2(_recoilPitch, _recoilYaw);
        public float TagMovementMultiplier
        {
            get
            {
                if (_tagDuration <= 0f) return 1f;
                float t = Mathf.Clamp01(_tagElapsed / _tagDuration);
                return Mathf.Lerp(_tagStartMultiplier, 1f, t * t * (3f - 2f * t));
            }
        }
        public bool IsCrouching { get; private set; }
        public bool IsWalking { get; private set; }
        public float PracticeViewPitch => _cameraPitch;
        public float AccuracySpeedLimit => AccuracySpeedThreshold(runSpeed * _weaponSpeedMultiplier);

        // Only the offline practice owner can restore a saved view/capsule pose.
        public bool RestorePracticePose(GameManager context, Vector3 feet, float yaw, float pitch, bool crouched)
        {
            if (context == null || !context.CanUsePracticeTools || _cc == null || !PracticeSessionRules.Bounded(feet) ||
                !PracticeSessionRules.Finite(yaw) || !PracticeSessionRules.Finite(pitch)) return false;
            TeleportTo(feet, Quaternion.Euler(0f, yaw, 0f));
            IsCrouching = crouched;
            IsWalking = false;
            _cameraPitch = Mathf.Clamp(pitch, -maxLookAngle, maxLookAngle);
            _cc.height = crouched ? crouchHeight : standingHeight;
            _cc.center = new Vector3(_cc.center.x, _capsuleFootOffset + _cc.height * .5f, _cc.center.z);
            if (cameraTransform != null)
            {
                var p = cameraTransform.localPosition;
                p.y = crouched ? crouchCamY : standingCamY;
                cameraTransform.localPosition = p;
                cameraTransform.localRotation = Quaternion.Euler(_cameraPitch, 0f, 0f);
            }
            return true;
        }

        public float MovementInaccuracyFactor
        {
            get
            {
                if (!IsPhysicallyGrounded) return 1.5f;
                // CS2 counter-strafe sweet spot: below 34% of weapon max speed (~85 u/s) = 100% accurate!
                float maxWepSpeed = runSpeed * _weaponSpeedMultiplier;
                float accurateThreshold = AccuracySpeedThreshold(maxWepSpeed);
                // Use the motor sampled after character collision resolution, not
                // the frame's displacement (which can include contact correction).
                float simulationSpeed = _horizontalVelocity.magnitude;
                if (simulationSpeed <= accurateThreshold) return 0f;
                float normalized = Mathf.InverseLerp(accurateThreshold, maxWepSpeed, simulationSpeed);
                if (IsCrouching) normalized *= 0.25f;
                return normalized;
            }
        }

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _capsuleFootOffset = _cc.center.y - _cc.height * 0.5f;
            _audio = FindFirstObjectByType<ProceduralAudio>();
            if (cameraTransform == null)
            {
                Camera cam = GetComponentInChildren<Camera>();
                if (cam != null) cameraTransform = cam.transform;
            }
        }

        private void Start()
        {
            SetCursorLocked(_inputEnabled);
        }

        private void Update() => PrepareForWeaponSample();

        public void PrepareForWeaponSample()
        {
            // Whether movement or the weapon component Updates first, a shot sees
            // the same frame's actual position, speed and view angle, only once.
            if (_movementSampleFrame == Time.frameCount || _cc == null || !_cc.enabled) return;
            _movementSampleFrame = Time.frameCount;
            if (!_inputEnabled || !CrossPlatformInput.HasGameplayFocus)
            {
                _jumpBufferTimer = 0f;
                if (_climbingLadder && LadderAvailable) return;
                ApplyPassivePhysics();
                return;
            }

            HandleMouseLook();
            HandleMovement();
            HandleCrouchVisuals();
        }

        private void OnApplicationFocus(bool focused)
        {
            CrossPlatformInput.ResetOnFocusChange();
            _jumpBufferTimer = 0f;
            ApplyCursorState();
        }

        public void SetCursorLocked(bool locked)
        {
            _cursorLockRequested = locked;
            ApplyCursorState();
        }

        private void ApplyCursorState()
        {
            bool shouldLock = _cursorLockRequested && _inputEnabled && Application.isFocused &&
                !CrossPlatformInput.IsTouchUIActive && isActiveAndEnabled;
            Cursor.lockState = shouldLock ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !shouldLock;
        }

        public bool IsInputEnabled => _inputEnabled;

        public void SetInputEnabled(bool enabled)
        {
            _inputEnabled = enabled;
            SetCursorLocked(enabled);
        }

        public void SetSensitivityMultiplier(float mult)
        {
            _sensitivityMultiplier = float.IsNaN(mult) || float.IsInfinity(mult) ? 1f : Mathf.Clamp(mult, 0.1f, 2f);
        }

        public void SetWeaponSpeedMultiplier(float mult)
        {
            _weaponSpeedMultiplier = float.IsNaN(mult) || float.IsInfinity(mult) ? 1f : Mathf.Clamp(mult, 0.6f, 1.35f);
        }

        public void SetMovementFrozen(bool frozen)
        {
            _movementFrozen = frozen;
            if (frozen)
            {
                _horizontalVelocity = Vector3.zero;
                _currentPlanarSpeed = 0f;
                _jumpBufferTimer = 0f;
                LeaveLadder();
            }
        }

        public void SetObjectiveInteraction(bool active)
        {
            _objectiveInteraction=active;
            if(active){_horizontalVelocity=Vector3.zero;_currentPlanarSpeed=0;_jumpBufferTimer=0;LeaveLadder();}
        }

        public void AddRecoilKick(float pitchKick, float yawKick)
        {
            _recoilPitch = Mathf.Clamp(_recoilPitch + pitchKick, 0f, 12f);
            _recoilYaw = Mathf.Clamp(_recoilYaw + yawKick, -6f, 6f);
        }

        public void SetSurfaceType(SurfaceType surface)
        {
            _currentSurface = surface;
            _surfaceFrictionMultiplier = SurfaceFriction.GetFrictionMultiplier(surface);
        }

        public SurfaceType CurrentSurface => _currentSurface;
        public float SurfaceFrictionMultiplier => _surfaceFrictionMultiplier;

        public void ApplyTagging(float slowRatio = 0.55f, float recoverySeconds = 0.28f)
        {
            if (float.IsNaN(slowRatio) || float.IsInfinity(slowRatio) ||
                float.IsNaN(recoverySeconds) || float.IsInfinity(recoverySeconds)) return;
            float oldMultiplier = TagMovementMultiplier;
            float nextMultiplier = Mathf.Min(oldMultiplier, Mathf.Clamp(slowRatio, 0.45f, 0.95f));
            _horizontalVelocity *= nextMultiplier / oldMultiplier;
            _tagStartMultiplier = nextMultiplier;
            _tagDuration = Mathf.Max(_tagDuration - _tagElapsed, Mathf.Clamp(recoverySeconds, 0.08f, 0.50f));
            _tagElapsed = 0f;
        }

        public void ApplyTaggingFromCaliber(float caliberPower)
        {
            lastHitCaliberPower = caliberPower;
            TaggingSystem.ApplyTag(this, caliberPower);
        }

        public void ApplyTagging(float caliberPower, bool fromCaliber)
        {
            if (fromCaliber)
            {
                lastHitCaliberPower = caliberPower;
                TaggingSystem.ApplyTag(this, caliberPower);
            }
            else
            {
                ApplyTagging(caliberPower);
            }
        }

        internal void ApplyRoomPositionCorrection(Vector3 position)
        {
            if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z)) return;
            Vector3 delta = position - transform.position;
            if (delta.sqrMagnitude <= .01f) return;
            bool controllerEnabled = _cc != null && _cc.enabled;
            if (controllerEnabled) _cc.enabled = false;
            transform.position = position;
            if (controllerEnabled) _cc.enabled = true;

            Vector3 horizontal = new Vector3(delta.x, 0, delta.z);
            if (horizontal.sqrMagnitude > .01f)
            {
                Vector3 outward = horizontal.normalized;
                float intoOldPosition = Vector3.Dot(_horizontalVelocity, outward);
                if (intoOldPosition < 0f) _horizontalVelocity -= outward * intoOldPosition;
                _currentPlanarSpeed = _horizontalVelocity.magnitude;
            }
            if (Mathf.Abs(delta.y) > .5f) { _verticalVelocity = 0f; _jumpBufferTimer = 0f; LeaveLadder(); }
        }

        public void TeleportTo(Vector3 position, Quaternion rotation)
        {
            if (_cc != null) _cc.enabled = false;
            transform.position = position;
            transform.rotation = rotation;
            _horizontalVelocity = Vector3.zero;
            _currentPlanarSpeed = 0f;
            _verticalVelocity = 0f;
            _cameraPitch = 0f;
            _recoilPitch = 0f;
            _recoilYaw = 0f;
            _jumpBufferTimer = 0f;
            _groundedGraceTimer = 0.1f;
            LeaveLadder();
            _tagElapsed = _tagDuration = 0f;
            _tagStartMultiplier = 1f;
            _strideDistance = 0f;
            _landingDip = 0f;
            LastLandingWasEdgeBug = false;
            IsCrouching = IsWalking = false;
            lastHitCaliberPower = 1f;
            _currentSurface = SurfaceType.Concrete;
            _surfaceFrictionMultiplier = 1f;
            if (_cc != null)
            {
                if (Mathf.Abs(_cc.height - standingHeight) > .001f)
                {
                    _cc.height = standingHeight;
                    Vector3 center = _cc.center;
                    center.y = _capsuleFootOffset + _cc.height * .5f;
                    _cc.center = center;
                }
            }
            if (cameraTransform != null)
            {
                Vector3 camPos = cameraTransform.localPosition;
                camPos.y = standingCamY;
                cameraTransform.localPosition = camPos;
                cameraTransform.localRotation = Quaternion.identity;
            }
            if (_cc != null) _cc.enabled = true;
        }

        private void HandleMouseLook()
        {
            Vector2 look = CrossPlatformInput.GetLookDelta(mouseSensitivity, _sensitivityMultiplier);
            float mouseX = look.x;
            float mouseY = look.y;

            // View punch is rendered only; input remains 1:1 and shots use AimRotation.
            float recover = 1f - Mathf.Exp(-11.5f * Time.deltaTime);
            _recoilPitch = Mathf.Lerp(_recoilPitch, 0f, recover);
            _recoilYaw = Mathf.Lerp(_recoilYaw, 0f, recover);

            transform.Rotate(Vector3.up * mouseX);

            _cameraPitch = Mathf.Clamp(_cameraPitch - mouseY, -maxLookAngle, maxLookAngle);
            if (cameraTransform != null)
            {
                cameraTransform.localRotation = Quaternion.Euler(_cameraPitch, 0f, 0f);
            }
        }

        private void HandleMovement()
        {
            if (_movementFrozen || _objectiveInteraction)
            {
                ApplyPassivePhysics();
                return;
            }

            IsCrouching = CrossPlatformInput.GetCrouchHeld() || !CanStand();
            bool walking = CrossPlatformInput.GetWalkHeld() && !IsCrouching;
            if (walking != IsWalking) _strideDistance = 0f;
            IsWalking = walking;
            bool jump = CrossPlatformInput.GetJumpDown();
            Vector2 move = ApplyGamepadMoveCurve(CrossPlatformInput.GetMoveAxis());
            if (MoveOnLadder(move, jump)) return;
            // Tolerant bhop: a fresh press/scroll tick arms the buffer, and
            // holding jump while falling at speed keeps it armed, so landing
            // immediately re-jumps (Step's jumped branch skips ground friction
            // and the ground-speed clamp, preserving speed up to maxBhopSpeed).
            if (jump || (CrossPlatformInput.GetJumpHeld() && _verticalVelocity <= 0f &&
                         _currentPlanarSpeed > 0.5f))
                _jumpBufferTimer = Mathf.Max(PhysicsSlice, jumpBufferWindow);
            Vector3 wish = transform.right * move.x + transform.forward * move.y;
            wish.y = 0f;
            float strength = Mathf.Clamp01(wish.magnitude);
            Vector3 direction = strength > 0.001f ? wish.normalized : Vector3.zero;
            float maxSpeed = runSpeed;
            if (IsCrouching) maxSpeed = Mathf.Min(runSpeed, crouchSpeed);
            else if (IsWalking) maxSpeed = Mathf.Min(runSpeed, walkSpeed);
            maxSpeed = Mathf.Max(0f, maxSpeed) * _weaponSpeedMultiplier;

            float dt = Mathf.Clamp(Time.deltaTime, 0f, PhysicsSlice * MaxPhysicsSlices);
            int slices = Mathf.CeilToInt(dt / PhysicsSlice);
            if (slices == 0) return;
            dt /= slices;
            for (int i = 0; i < slices; i++) Step(direction, strength, maxSpeed, dt);
        }

        private bool LadderAvailable => _trainingLadder != null && _trainingLadder.isActiveAndEnabled &&
            _ladderGame != null && _ladderGame.IsOfflinePractice;

        internal void SetTrainingLadder(TrainingLadder ladder, GameManager mode)
        {
            if (_trainingLadder == ladder && _ladderGame == mode) return;
            LeaveLadder();
            _trainingLadder = ladder;
            _ladderGame = mode;
        }

        private void LeaveLadder()
        {
            if (_climbingLadder) _ladderRemountAt = Time.time + .25f;
            _climbingLadder = _mountFromFloor = _mountFromDeck = _ladderExitTop = _ladderStartedAtTop = false;
            _ladderRungTravel = 0f;
        }

        private static Vector2 ApplyGamepadMoveCurve(Vector2 move)
        {
            // Keep keyboard/mouse-like digital input responsive, but soften analog stick
            // starts for cleaner counter-strafes and smoother diagonal movement on gamepads.
            float mag = move.magnitude;
            if (mag <= 0.001f) return Vector2.zero;
            if (mag > 1.05f) return move.normalized; // already digital/normalized
            float deadzone = 0.16f;
            if (mag < deadzone) return Vector2.zero;
            float normalized = Mathf.InverseLerp(deadzone, 1f, mag);
            float curved = Mathf.Pow(normalized, 1.35f);
            return move.normalized * Mathf.Clamp01(curved);
        }

        private bool MoveOnLadder(Vector2 axes, bool jump)
        {
            if (!LadderAvailable)
            {
                LeaveLadder();
                return false;
            }
            Transform frame = _trainingLadder.Frame;
            Vector3 local = frame.InverseTransformPoint(transform.position);
            if (!_climbingLadder)
            {
                if (jump || IsCrouching || axes.y < .35f || Time.time < _ladderRemountAt) return false;
                int entry = TrainingLadder.Entry(local, frame.InverseTransformDirection(transform.forward).z);
                if (entry == 0) return false;
                _climbingLadder = true;
                _mountFromFloor = entry == 1;
                _mountFromDeck = _ladderStartedAtTop = entry == 2;
                _ladderRungTravel = 0f;
                _horizontalVelocity = Vector3.zero;
            }

            float dt = Mathf.Clamp(Time.deltaTime, 0f, .06f);
            if (dt <= 0f) return true;
            bool wantsDrop = CrossPlatformInput.GetCrouchHeld() && !_mountFromFloor && !_mountFromDeck && !_ladderExitTop;
            if (jump || wantsDrop || Mathf.Abs(axes.x) > .78f)
            {
                _horizontalVelocity = jump ? -frame.forward * 2.2f : wantsDrop ? -frame.forward * 1.2f : frame.right * Mathf.Sign(axes.x) * 2f;
                _verticalVelocity = jump ? 2.4f : 0f;
                LeaveLadder();
                return true;
            }
            _jumpBufferTimer = _groundedGraceTimer = _strideDistance = 0f;
            _verticalVelocity = 0f;
            _currentPlanarSpeed = 0f;
            const float laneZ = -.48f;
            Vector3 target;
            if (_mountFromFloor)
            {
                target = new Vector3(0f, .04f, laneZ);
            }
            else if (_mountFromDeck)
            {
                target = new Vector3(0f, TrainingLadder.Height, laneZ);
            }
            else if (_ladderExitTop)
            {
                target = new Vector3(0f, TrainingLadder.Height, .78f);
            }
            else
            {
                // W descends when mounting while looking outward from the deck.
                float vertical = axes.y * (_ladderStartedAtTop ? -1f : 1f);
                float h = TrainingLadder.ClimbHeight(local.y, vertical, dt * TagMovementMultiplier);
                target = new Vector3(0f, h, laneZ);
                bool nearTop = local.y >= TrainingLadder.Height - .05f;
                bool nearBottom = h <= .06f;
                if (nearTop && vertical > .14f)
                    _ladderExitTop = true;
                else if (nearTop && _ladderStartedAtTop && axes.y < -.35f)
                    _ladderExitTop = true; // S at top (mounted from deck) steps onto platform
                else if (nearBottom && vertical < -.14f)
                {
                    LeaveLadder();
                    return true;
                }
            }

            // Crossing the upper lip remains a CharacterController move. Failed
            // clearance leaves the player at the last valid pose, never clips.
            Vector3 delta = frame.TransformPoint(target) - transform.position;
            Vector3 before = transform.position;
            _cc.Move(Vector3.ClampMagnitude(delta, 3.4f * dt));
            Vector3 moved = transform.position - before;
            bool transition = _mountFromFloor || _mountFromDeck || _ladderExitTop;
            if (Vector3.Distance(transform.position, frame.TransformPoint(target)) < .055f)
            {
                if (_mountFromFloor) _mountFromFloor = false;
                else if (_mountFromDeck) _mountFromDeck = false;
                else if (_ladderExitTop && target.z > 0f) LeaveLadder();
            }
            if (!transition)
            {
                _ladderRungTravel += Mathf.Abs(moved.y);
                if (_ladderRungTravel >= TrainingLadder.RungSpacing)
                {
                    _ladderRungTravel -= TrainingLadder.RungSpacing;
                    _audio?.PlayFootstep(SurfaceType.Metal, transform.position, .42f, local: true, pace: FootstepPace.Ladder);
                }
            }
            return true;
        }

        private void Step(Vector3 direction, float inputStrength, float groundSpeed, float dt)
        {
            _tagElapsed = Mathf.Min(_tagDuration, _tagElapsed + dt);
            bool grounded = IsPhysicallyGrounded;
            if (grounded) _groundedGraceTimer = 0.09f;

            bool jumped = _jumpBufferTimer > 0f && _verticalVelocity <= 0f &&
                (grounded || _groundedGraceTimer > 0f);
            if (jumped)
            {
                LastLandingWasEdgeBug = false;
                _jumpBufferTimer = _groundedGraceTimer = 0f;
                _verticalVelocity = jumpForce;
                AirAccelerate(direction, airWishSpeedCap * inputStrength, airAccelerate * 0.5f, dt);
            }
            else if (grounded)
            {
                _verticalVelocity = -2f;
                ApplyGroundFriction(dt, inputStrength < 0.001f ? releaseBraking : 1f);
                float limit = groundSpeed * TagMovementMultiplier;
                GroundAccelerate(direction, limit * inputStrength, groundAccelerate, dt);
                if (_horizontalVelocity.sqrMagnitude > limit * limit)
                    _horizontalVelocity = Vector3.ClampMagnitude(_horizontalVelocity, limit);
            }
            else
            {
                _groundedGraceTimer = Mathf.Max(0f, _groundedGraceTimer - dt);
                AirAccelerate(direction, airWishSpeedCap * inputStrength * TagMovementMultiplier, airAccelerate, dt);
            }

            _jumpBufferTimer = Mathf.Max(0f, _jumpBufferTimer - dt);
            _horizontalVelocity = Vector3.ClampMagnitude(_horizontalVelocity, Mathf.Max(0f, maxBhopSpeed));
            float landingSpeed = -(_verticalVelocity + gravity * dt);
            float planarDistance = MoveCapsule(dt);
            if (!grounded && !jumped && IsPhysicallyGrounded)
                Land(landingSpeed);

            if (grounded && !jumped && IsPhysicallyGrounded && !IsCrouching &&
                CurrentHorizontalSpeed > 0.65f)
            {
                float stride = IsWalking ? 1.25f : 1.75f;
                _strideDistance += planarDistance;
                if (_strideDistance >= stride)
                {
                    _audio?.PlayFootstep(_currentSurface, transform.position,
                        IsWalking ? .12f : .35f, local: true, pace: IsWalking ? FootstepPace.Walk : FootstepPace.Run);
                    _strideDistance -= stride;
                }
            }
            else _strideDistance = 0f;
        }

        private float MoveCapsule(float dt)
        {
            Vector3 before = transform.position;
            float dy = _verticalVelocity * dt + gravity * 0.5f * dt * dt;
            _verticalVelocity += gravity * dt;
            _wallClippedVelocity = _horizontalVelocity;
            _resolvingMove = true;
            CollisionFlags collisions;
            try { collisions = _cc.Move(_horizontalVelocity * dt + Vector3.up * dy); }
            finally { _resolvingMove = false; }
            if ((collisions & CollisionFlags.Above) != 0 && _verticalVelocity > 0f)
                _verticalVelocity = 0f;
            if ((collisions & CollisionFlags.Below) != 0 && _verticalVelocity < 0f)
                _verticalVelocity = -2f;
            Vector3 moved = transform.position - before;
            moved.y = 0f;
            float distance = moved.magnitude;
            if ((collisions & CollisionFlags.Sides) != 0 && distance < _horizontalVelocity.magnitude * dt * .98f)
                _horizontalVelocity = _wallClippedVelocity;
            _currentPlanarSpeed = distance / dt;
            return distance;
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (_resolvingMove) _wallClippedVelocity = ClipWallVelocity(_wallClippedVelocity, hit.normal);
        }

        internal static Vector3 ClipWallVelocity(Vector3 velocity, Vector3 contactNormal)
        {
            if (Mathf.Abs(contactNormal.y) >= .59f) return velocity;
            Vector3 normal = new(contactNormal.x, 0f, contactNormal.z);
            if (normal.sqrMagnitude < .001f) return velocity;
            normal.Normalize();
            float into = Vector3.Dot(velocity, normal);
            return into < 0f ? velocity - normal * into : velocity;
        }

        private void Land(float speed)
        {
            // Edgebug: no landing dip/thud, just a click. This game has no
            // landing fall-damage path for PlayerMovement to waive (fall
            // damage exists only as the Killzone trigger), so the landing
            // audio/dip is the penalty being suppressed; LastLandingWasEdgeBug
            // exposes the outcome to any future fall-damage consumer.
            LastLandingWasEdgeBug = TryEdgeBug(speed);
            if (LastLandingWasEdgeBug)
            {
                _strideDistance = 0f;
                _audio?.PlaySound(SoundType.ScopeClick, 0.55f);
                var hud = _hud ?? (_hud = FindFirstObjectByType<HUDController>());
                hud?.ShowWarningToast("EDGEBUG!", new Color(0.45f, 0.95f, 1f));
                return;
            }
            float strength = LandingStrength(speed);
            if (strength <= 0f) return;
            _landingDip = Mathf.Max(_landingDip, .11f * strength);
            _audio?.PlayFootstep(_currentSurface, transform.position, .17f + .37f * strength,
                local: true, pace: FootstepPace.Landing);
            _strideDistance = 0f;
        }

        // Conservative by construction: purely cosmetic (no velocity, grace
        // or jump change), one-shot per landing, and it requires a fast fall
        // onto genuinely partial support right at a collider edge, so it
        // cannot be chained into flight or reused as a floor.
        private bool TryEdgeBug(float fallSpeed)
        {
            if (!float.IsFinite(fallSpeed) || fallSpeed < edgeBugMinFallSpeed) return false;
            SampleEdgeSupport(out float supportRatio, out float edgeDistance);
            return IsEdgeBugLanding(fallSpeed, supportRatio, edgeDistance,
                edgeBugMinFallSpeed, edgeBugMaxSupportRatio, edgeBugEdgeMargin);
        }

        internal static bool IsEdgeBugLanding(float fallSpeed, float supportRatio, float edgeDistance,
            float minFallSpeed, float maxSupportRatio, float edgeMargin)
        {
            return float.IsFinite(fallSpeed) && float.IsFinite(supportRatio) &&
                float.IsFinite(edgeDistance) && float.IsFinite(minFallSpeed) &&
                float.IsFinite(maxSupportRatio) && float.IsFinite(edgeMargin) &&
                fallSpeed >= minFallSpeed &&
                supportRatio > 0f && supportRatio <= maxSupportRatio &&
                edgeDistance >= 0f && edgeDistance <= edgeMargin;
        }

        internal static bool IsEdgeBugLanding(float fallSpeed, float supportRatio, float edgeDistance) =>
            IsEdgeBugLanding(fallSpeed, supportRatio, edgeDistance,
                DefaultEdgeBugMinFallSpeed, DefaultEdgeBugMaxSupportRatio, DefaultEdgeBugEdgeMargin);

        private readonly RaycastHit[] _edgeHits = new RaycastHit[16];

        // Samples the capsule footprint (center + 8 ring points at 85% radius)
        // straight down: supportRatio is the supported fraction, and
        // edgeDistance is how close the nearest supported point lies to its
        // collider's bounds edge in XZ (nearest of the four faces).
        private void SampleEdgeSupport(out float supportRatio, out float edgeDistance)
        {
            supportRatio = 0f;
            edgeDistance = float.PositiveInfinity;
            if (_cc == null) return;
            float scale = Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z));
            float radius = Mathf.Max(.01f, (_cc.radius - _cc.skinWidth * .25f) * scale) * .85f;
            Vector3 feet = transform.TransformPoint(_cc.center - Vector3.up * (_cc.height * .5f));
            int supported = 0;
            const int samples = 9;
            for (int i = 0; i < samples; i++)
            {
                Vector3 point = feet;
                if (i > 0)
                {
                    float a = (i - 1) * Mathf.PI * .25f;
                    point += (transform.right * Mathf.Cos(a) + transform.forward * Mathf.Sin(a)) * radius;
                }
                if (CastDownForEdge(point, out RaycastHit hit))
                {
                    supported++;
                    edgeDistance = Mathf.Min(edgeDistance, EdgeDistanceInBounds(hit));
                }
            }
            supportRatio = supported / (float)samples;
        }

        private bool CastDownForEdge(Vector3 feet, out RaycastHit hit)
        {
            hit = default;
            int count = Physics.RaycastNonAlloc(feet + Vector3.up * .25f, Vector3.down, _edgeHits, .6f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit candidate = _edgeHits[i];
                if (candidate.collider == null || candidate.collider == _cc ||
                    candidate.collider.transform.IsChildOf(transform) || candidate.normal.y < .55f)
                    continue;
                if (!found || candidate.distance < hit.distance)
                {
                    hit = candidate;
                    found = true;
                }
            }
            // Ground within ~0.2m below the feet (ray starts 0.25m above them).
            return found && hit.distance <= .45f;
        }

        private static float EdgeDistanceInBounds(RaycastHit hit)
        {
            Bounds b = hit.collider.bounds;
            Vector3 p = hit.point;
            return Mathf.Min(Mathf.Min(p.x - b.min.x, b.max.x - p.x),
                Mathf.Min(p.z - b.min.z, b.max.z - p.z));
        }

        internal static float LandingStrength(float speed) => Mathf.InverseLerp(3.2f, 11f, speed);

        internal static float AccuracySpeedThreshold(float weaponTopSpeed) => Mathf.Max(0f, weaponTopSpeed) * .34f;

        internal static float BrakedSpeed(float speed, float stop, float friction, float dt)
        {
            if (speed < .05f) return 0f;
            friction = Mathf.Max(0f, friction);
            dt = Mathf.Max(0f, dt);
            stop = Mathf.Max(.01f, stop);
            if (friction <= 0f) return speed;
            // Integrate the exponential section, then the linear low-speed ramp.
            float toStop = speed > stop ? Mathf.Log(speed / stop) / friction : 0f;
            float value = dt < toStop ? speed * Mathf.Exp(-friction * dt)
                : Mathf.Max(0f, Mathf.Min(stop, speed) - stop * friction * (dt - toStop));
            return value < .05f ? 0f : value;
        }

        private void ApplyGroundFriction(float dt, float response)
        {
            float speed = _horizontalVelocity.magnitude;
            float next = BrakedSpeed(speed, stopSpeed, groundFriction * _surfaceFrictionMultiplier * response, dt);
            _horizontalVelocity = next > 0f ? _horizontalVelocity * (next / speed) : Vector3.zero;
        }

        private void GroundAccelerate(Vector3 wishDir, float wishSpeed, float accel, float dt)
        {
            if (wishDir.sqrMagnitude < 0.001f) return;

            float currentSpeed = Vector3.Dot(_horizontalVelocity, wishDir);
            float addSpeed = wishSpeed - currentSpeed;
            if (addSpeed <= 0f) return;

            // Stronger braking proportional to the component that actually opposes input.
            float accelMult = CounterAccelerationScale(currentSpeed, _horizontalVelocity.magnitude, counterAcceleration);
            float accelSpeed = Mathf.Min(accel * accelMult * dt * wishSpeed, addSpeed);
            _horizontalVelocity += wishDir * accelSpeed;
        }

        internal static float CounterAccelerationScale(float projectedSpeed, float currentSpeed, float maximum)
        {
            float opposition = Mathf.Clamp01(-projectedSpeed / Mathf.Max(.01f, currentSpeed));
            return Mathf.Lerp(1f, Mathf.Max(1f, maximum), opposition);
        }

        private void AirAccelerate(Vector3 wishDir, float wishSpeedCap, float accel, float dt)
        {
            if (wishDir.sqrMagnitude < 0.001f) return;

            float currentSpeed = Vector3.Dot(_horizontalVelocity, wishDir);
            float addSpeed = wishSpeedCap - currentSpeed;
            if (addSpeed <= 0f) return;

            float accelSpeed = Mathf.Min(accel * wishSpeedCap * dt, addSpeed);
            _horizontalVelocity = AirTurn(_horizontalVelocity, wishDir, accelSpeed,
                Mathf.Clamp(airTurnDegreesPerSecond, 45f, 540f) * Mathf.Deg2Rad * dt);
        }

        internal static Vector3 AirTurn(Vector3 velocity, Vector3 wishDir, float impulse, float maxRadians)
        {
            float speed = velocity.magnitude;
            if (speed <= .10f) return velocity + wishDir * impulse;
            Vector3 bearing = velocity / speed;
            float opposing = -Vector3.Dot(bearing, wishDir);
            // Opposite input uses its first impulse to brake to zero instead of
            // jumping through zero into a 180-degree velocity change.
            if (opposing > 0f) impulse = Mathf.Min(impulse, speed / opposing);
            Vector3 next = velocity + wishDir * impulse;
            float nextSpeed = next.magnitude;
            if (nextSpeed <= .001f) return Vector3.zero;
            Vector3 nextBearing = next / nextSpeed;
            float cosAngle = Mathf.Clamp(Vector3.Dot(bearing, nextBearing), -1f, 1f);
            float cosLimit = Mathf.Cos(maxRadians);
            if (cosAngle >= cosLimit) return next;
            Vector3 lateral = (nextBearing - bearing * cosAngle).normalized;
            return (bearing * cosLimit + lateral * Mathf.Sin(maxRadians)) * Mathf.Min(speed, nextSpeed);
        }

        private void ApplyPassivePhysics()
        {
            float dt = Mathf.Clamp(Time.deltaTime, 0f, PhysicsSlice * MaxPhysicsSlices);
            _tagElapsed = Mathf.Min(_tagDuration, _tagElapsed + dt);
            if (dt <= 0f) return;
            if (IsPhysicallyGrounded)
            {
                ApplyGroundFriction(dt, releaseBraking);
                _verticalVelocity = -2f;
            }
            MoveCapsule(dt);
        }

        private readonly Collider[] _standHits = new Collider[24];

        private bool CanStand()
        {
            if (_cc == null || _cc.height >= standingHeight - 0.01f) return true;
            float scale = Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z));
            float vertical = Mathf.Abs(transform.lossyScale.y);
            float radius = Mathf.Max(.01f, (_cc.radius - _cc.skinWidth * .25f) * scale);
            // Check the space swept by the head of the capsule, not the floor.
            Vector3 feet = transform.TransformPoint(_cc.center - Vector3.up * (_cc.height * .5f));
            Vector3 from = feet + transform.up * Mathf.Max(radius, _cc.height * vertical - radius);
            Vector3 to = feet + transform.up * Mathf.Max(radius, standingHeight * vertical - radius);
            int count = Physics.OverlapCapsuleNonAlloc(from, to, radius, _standHits,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == _standHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                Collider hit = _standHits[i];
                if (hit != null && hit != _cc && !hit.transform.IsChildOf(transform)) return false;
            }
            return true;
        }

        private void HandleCrouchVisuals()
        {
            // Movement may have carried the capsule under a low ceiling since
            // input sampling. Revalidate before expanding at the new position.
            if (!IsCrouching && !CanStand())
            {
                IsCrouching = true;
                IsWalking = false;
            }
            float targetHeight = IsCrouching ? crouchHeight : standingHeight;
            float blend = 1f - Mathf.Exp(-Mathf.Max(0f, crouchLerpSpeed) * Time.deltaTime);
            float nextHeight = Mathf.Max(_cc.radius * 2f, Mathf.Lerp(_cc.height, targetHeight, blend));
            if (Mathf.Abs(targetHeight - nextHeight) < 0.002f) nextHeight = Mathf.Max(_cc.radius * 2f, targetHeight);
            if (!Mathf.Approximately(_cc.height, nextHeight))
            {
                _cc.height = nextHeight;
                Vector3 center = _cc.center;
                center.y = _capsuleFootOffset + _cc.height * 0.5f;
                _cc.center = center;
            }

            if (cameraTransform != null)
            {
                float targetCamY = IsCrouching ? crouchCamY : standingCamY;
                _landingDip = Mathf.MoveTowards(_landingDip, 0f, .64f * Time.deltaTime);
                Vector3 camPos = cameraTransform.localPosition;
                camPos.y = Mathf.Lerp(camPos.y, targetCamY - _landingDip, blend);
                cameraTransform.localPosition = camPos;
            }
        }
    }
}
