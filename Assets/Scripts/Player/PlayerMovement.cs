using UnityEngine;
using CS2Prototype.Audio;
using CS2Prototype.Core;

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

        [Header("Air-Strafing & Bhopping")]
        public float airAccelerate = 85f;
        public float airWishSpeedCap = 1.15f;
        public float maxBhopSpeed = 10.8f;     // ~435 u/s bhop cap
        public float jumpForce = 6.1f;
        public float gravity = -19.8f;
        public float jumpBufferWindow = 0.14f;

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

        public float CurrentHorizontalSpeed => _currentPlanarSpeed;
        public float SourceUnitsSpeed => CurrentHorizontalSpeed * (250f / Mathf.Max(0.01f, runSpeed));
        public bool IsPhysicallyGrounded => _cc != null && _cc.isGrounded && _verticalVelocity <= 0f;
        public bool IsGrounded => IsPhysicallyGrounded || (_verticalVelocity <= 0f && _groundedGraceTimer > 0f);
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

        public float MovementInaccuracyFactor
        {
            get
            {
                if (!IsPhysicallyGrounded) return 1.5f;
                // CS2 counter-strafe sweet spot: below 34% of weapon max speed (~85 u/s) = 100% accurate!
                float maxWepSpeed = runSpeed * _weaponSpeedMultiplier;
                float accurateThreshold = maxWepSpeed * 0.34f;
                if (CurrentHorizontalSpeed <= accurateThreshold) return 0f;
                float normalized = Mathf.InverseLerp(accurateThreshold, maxWepSpeed, CurrentHorizontalSpeed);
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

        private void Update()
        {
            if (!_inputEnabled)
            {
                ApplyPassivePhysics();
                return;
            }

            HandleMouseLook();
            HandleMovement();
            HandleCrouchVisuals();
        }

        public void SetCursorLocked(bool locked)
        {
            bool shouldLock = locked && !CrossPlatformInput.IsTouchUIActive;
            Cursor.lockState = shouldLock ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !shouldLock;
        }

        public void SetInputEnabled(bool enabled)
        {
            _inputEnabled = enabled;
            SetCursorLocked(enabled);
        }

        public void SetSensitivityMultiplier(float mult)
        {
            _sensitivityMultiplier = Mathf.Clamp(mult, 0.1f, 2f);
        }

        public void SetWeaponSpeedMultiplier(float mult)
        {
            _weaponSpeedMultiplier = Mathf.Clamp(mult, 0.6f, 1.35f);
        }

        public void SetMovementFrozen(bool frozen)
        {
            _movementFrozen = frozen;
            if (frozen) _horizontalVelocity = Vector3.zero;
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
            _tagElapsed = _tagDuration = 0f;
            _tagStartMultiplier = 1f;
            _strideDistance = 0f;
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
            if (_movementFrozen)
            {
                ApplyPassivePhysics();
                return;
            }

            IsCrouching = CrossPlatformInput.GetCrouchHeld() || !CanStand();
            IsWalking = CrossPlatformInput.GetWalkHeld() && !IsCrouching;
            if (CrossPlatformInput.GetJumpDown()) _jumpBufferTimer = Mathf.Max(PhysicsSlice, jumpBufferWindow);

            Vector2 move = CrossPlatformInput.GetMoveAxis();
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

        private void Step(Vector3 direction, float inputStrength, float groundSpeed, float dt)
        {
            _tagElapsed = Mathf.Min(_tagDuration, _tagElapsed + dt);
            bool grounded = IsPhysicallyGrounded;
            if (grounded) _groundedGraceTimer = 0.09f;

            bool jumped = _jumpBufferTimer > 0f && _verticalVelocity <= 0f &&
                (grounded || _groundedGraceTimer > 0f);
            if (jumped)
            {
                _jumpBufferTimer = _groundedGraceTimer = 0f;
                _verticalVelocity = jumpForce;
                AirAccelerate(direction, airWishSpeedCap * inputStrength, airAccelerate * 0.5f, dt);
            }
            else if (grounded)
            {
                _verticalVelocity = -2f;
                ApplyGroundFriction(dt);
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
            float planarDistance = MoveCapsule(dt);

            if (grounded && !jumped && IsPhysicallyGrounded && !IsWalking && !IsCrouching &&
                CurrentHorizontalSpeed > 0.65f)
            {
                _strideDistance += planarDistance;
                if (_strideDistance >= 1.75f)
                {
                    _audio?.PlayFootstep(_currentSurface, transform.position, 0.35f, local: true);
                    _strideDistance -= 1.75f;
                }
            }
            else _strideDistance = 0f;
        }

        private float MoveCapsule(float dt)
        {
            Vector3 before = transform.position;
            float dy = _verticalVelocity * dt + gravity * 0.5f * dt * dt;
            _verticalVelocity += gravity * dt;
            CollisionFlags collisions = _cc.Move(_horizontalVelocity * dt + Vector3.up * dy);
            if ((collisions & CollisionFlags.Above) != 0 && _verticalVelocity > 0f)
                _verticalVelocity = 0f;
            if ((collisions & CollisionFlags.Below) != 0 && _verticalVelocity < 0f)
                _verticalVelocity = -2f;
            Vector3 moved = transform.position - before;
            moved.y = 0f;
            float distance = moved.magnitude;
            _currentPlanarSpeed = distance / dt;
            return distance;
        }

        private void ApplyGroundFriction(float dt)
        {
            float speed = _horizontalVelocity.magnitude;
            if (speed < 0.05f)
            {
                _horizontalVelocity = Vector3.zero;
                return;
            }

            float control = speed < stopSpeed ? stopSpeed : speed;
            float drop = control * groundFriction * _surfaceFrictionMultiplier * dt;
            float newSpeed = Mathf.Max(0f, speed - drop);
            _horizontalVelocity *= (newSpeed / speed);
        }

        private void GroundAccelerate(Vector3 wishDir, float wishSpeed, float accel, float dt)
        {
            if (wishDir.sqrMagnitude < 0.001f) return;

            float currentSpeed = Vector3.Dot(_horizontalVelocity, wishDir);
            float addSpeed = wishSpeed - currentSpeed;
            if (addSpeed <= 0f) return;

            // Extra counter-strafe responsiveness when reversing direction
            float accelMult = Vector3.Dot(_horizontalVelocity.normalized, wishDir) < -0.25f ? 1.85f : 1.0f;
            float accelSpeed = Mathf.Min(accel * accelMult * dt * wishSpeed, addSpeed);
            _horizontalVelocity += wishDir * accelSpeed;
        }

        private void AirAccelerate(Vector3 wishDir, float wishSpeedCap, float accel, float dt)
        {
            if (wishDir.sqrMagnitude < 0.001f) return;

            float currentSpeed = Vector3.Dot(_horizontalVelocity, wishDir);
            float addSpeed = wishSpeedCap - currentSpeed;
            if (addSpeed <= 0f) return;

            float accelSpeed = Mathf.Min(accel * wishSpeedCap * dt, addSpeed);
            _horizontalVelocity += wishDir * accelSpeed;
        }

        private void ApplyPassivePhysics()
        {
            float dt = Mathf.Clamp(Time.deltaTime, 0f, PhysicsSlice * MaxPhysicsSlices);
            _tagElapsed = Mathf.Min(_tagDuration, _tagElapsed + dt);
            if (dt <= 0f) return;
            ApplyGroundFriction(dt);
            if (IsPhysicallyGrounded) _verticalVelocity = -2f;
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
                Vector3 camPos = cameraTransform.localPosition;
                camPos.y = Mathf.Lerp(camPos.y, targetCamY, blend);
                cameraTransform.localPosition = camPos;
            }
        }
    }
}
