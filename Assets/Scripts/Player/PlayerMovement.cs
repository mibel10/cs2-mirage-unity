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
        private float _taggingTimer;
        public float lastHitCaliberPower = 1.0f;        private float _stepTimer;
        private SurfaceType _currentSurface = SurfaceType.Concrete;
        private float _surfaceFrictionMultiplier = 1f;
        private ProceduralAudio _audio;

        public float CurrentHorizontalSpeed => _horizontalVelocity.magnitude;
        public float SourceUnitsSpeed => CurrentHorizontalSpeed * (250f / runSpeed);
        public bool IsGrounded => (_cc != null && _cc.isGrounded) || _groundedGraceTimer > 0f;
        public bool IsCrouching { get; private set; }
        public bool IsWalking { get; private set; }

        public float MovementInaccuracyFactor
        {
            get
            {
                if (!IsGrounded) return 1.5f;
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

        public void ApplyTagging(float slowRatio = 0.55f)
        {
            _horizontalVelocity *= Mathf.Clamp(slowRatio, 0.35f, 0.9f);
            _taggingTimer = 0.22f;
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
            _verticalVelocity = 0f;
            _cameraPitch = 0f;
            _recoilPitch = 0f;
            _recoilYaw = 0f;
            _jumpBufferTimer = 0f;
            _groundedGraceTimer = 0.1f;
            _taggingTimer = 0f;
            if (_cc != null) _cc.enabled = true;
        }

        private void HandleMouseLook()
        {
            Vector2 look = CrossPlatformInput.GetLookDelta(mouseSensitivity, _sensitivityMultiplier);
            float mouseX = look.x;
            float mouseY = look.y;

            // Pulling mouse down while spraying actively compensates CS2 view-punch recoil
            if (mouseY < 0f && _recoilPitch > 0f)
            {
                float comp = Mathf.Min(_recoilPitch, -mouseY * 0.65f);
                _recoilPitch -= comp;
                mouseY += comp * 0.4f;
            }

            float recover = 11.5f * Time.deltaTime;
            _recoilPitch = Mathf.Lerp(_recoilPitch, 0f, recover);
            _recoilYaw = Mathf.Lerp(_recoilYaw, 0f, recover);

            transform.Rotate(Vector3.up * mouseX);

            _cameraPitch = Mathf.Clamp(_cameraPitch - mouseY, -maxLookAngle, maxLookAngle);
            if (cameraTransform != null)
            {
                float totalPitch = Mathf.Clamp(_cameraPitch - _recoilPitch, -maxLookAngle, maxLookAngle);
                // Clean CS2 view-punch yaw & roll feel without permanently drifting player facing
                cameraTransform.localRotation = Quaternion.Euler(totalPitch, _recoilYaw * 0.55f, -_recoilYaw * 0.18f);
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

            if (CrossPlatformInput.GetJumpDown())
            {
                _jumpBufferTimer = jumpBufferWindow;
            }
            else if (_jumpBufferTimer > 0f)
            {
                _jumpBufferTimer -= Time.deltaTime;
            }

            if (_taggingTimer > 0f) _taggingTimer -= Time.deltaTime;

            float maxGroundSpeed = runSpeed * _weaponSpeedMultiplier;
            if (IsCrouching) maxGroundSpeed = crouchSpeed;
            else if (IsWalking) maxGroundSpeed = runSpeed * _weaponSpeedMultiplier * 0.55f;
            if (_taggingTimer > 0f) maxGroundSpeed *= 0.62f;

            Vector2 moveInput = CrossPlatformInput.GetMoveAxis();
            Vector3 wishDir = transform.right * moveInput.x + transform.forward * moveInput.y;
            wishDir.y = 0f;
            if (wishDir.sqrMagnitude > 1f) wishDir.Normalize();

            if (_cc.isGrounded)
            {
                _groundedGraceTimer = 0.09f;
                if (_verticalVelocity < 0f) _verticalVelocity = -2f;

                // Execute buffered bhop BEFORE applying ground friction to preserve momentum!
                if (_jumpBufferTimer > 0f)
                {
                    _jumpBufferTimer = 0f;
                    _groundedGraceTimer = 0f;
                    _verticalVelocity = jumpForce;
                    // Small CS2-style bhop momentum nudge when strafing
                    AirAccelerate(wishDir, airWishSpeedCap, airAccelerate * 0.5f);
                }
                else
                {
                    ApplyGroundFriction(Time.deltaTime);
                    GroundAccelerate(wishDir, maxGroundSpeed, groundAccelerate);
                }

                // Audible footsteps only when running on ground
                if (!IsWalking && !IsCrouching && _horizontalVelocity.magnitude > 3.6f && _verticalVelocity <= 0f)
                {
                    _stepTimer -= Time.deltaTime;
                    if (_stepTimer <= 0f)
                    {
                        _audio?.PlaySound(SoundType.Footstep, 0.35f);
                        _stepTimer = 0.34f;
                    }
                }
            }
            else
            {
                if (_groundedGraceTimer > 0f) _groundedGraceTimer -= Time.deltaTime;
                // True Source-engine Air-Strafing!
                AirAccelerate(wishDir, airWishSpeedCap, airAccelerate);
            }

            // Soft speed cap for bhopping
            if (_horizontalVelocity.magnitude > maxBhopSpeed)
            {
                _horizontalVelocity = _horizontalVelocity.normalized * maxBhopSpeed;
            }

            _verticalVelocity += gravity * Time.deltaTime;
            _cc.Move((_horizontalVelocity + Vector3.up * _verticalVelocity) * Time.deltaTime);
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

        private void GroundAccelerate(Vector3 wishDir, float wishSpeed, float accel)
        {
            if (wishDir.sqrMagnitude < 0.001f) return;

            float currentSpeed = Vector3.Dot(_horizontalVelocity, wishDir);
            float addSpeed = wishSpeed - currentSpeed;
            if (addSpeed <= 0f) return;

            // Extra counter-strafe responsiveness when reversing direction
            float accelMult = Vector3.Dot(_horizontalVelocity.normalized, wishDir) < -0.25f ? 1.85f : 1.0f;
            float accelSpeed = Mathf.Min(accel * accelMult * Time.deltaTime * wishSpeed, addSpeed);
            _horizontalVelocity += wishDir * accelSpeed;
        }

        private void AirAccelerate(Vector3 wishDir, float wishSpeedCap, float accel)
        {
            if (wishDir.sqrMagnitude < 0.001f) return;

            float currentSpeed = Vector3.Dot(_horizontalVelocity, wishDir);
            float addSpeed = wishSpeedCap - currentSpeed;
            if (addSpeed <= 0f) return;

            float accelSpeed = Mathf.Min(accel * wishSpeedCap * Time.deltaTime, addSpeed);
            _horizontalVelocity += wishDir * accelSpeed;
        }

        private void ApplyPassivePhysics()
        {
            ApplyGroundFriction(Time.deltaTime);
            if (_cc.isGrounded && _verticalVelocity < 0f) _verticalVelocity = -2f;
            _verticalVelocity += gravity * Time.deltaTime;
            _cc.Move((_horizontalVelocity + Vector3.up * _verticalVelocity) * Time.deltaTime);
        }

        private readonly Collider[] _standHits = new Collider[24];

        private bool CanStand()
        {
            if (!IsCrouching || _cc == null) return true;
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
            _cc.height = Mathf.Lerp(_cc.height, targetHeight, crouchLerpSpeed * Time.deltaTime);
            _cc.center = new Vector3(0f, _cc.height * 0.5f, 0f);

            if (cameraTransform != null)
            {
                float targetCamY = IsCrouching ? crouchCamY : standingCamY;
                Vector3 camPos = cameraTransform.localPosition;
                camPos.y = Mathf.Lerp(camPos.y, targetCamY, crouchLerpSpeed * Time.deltaTime);
                cameraTransform.localPosition = camPos;
            }
        }
    }
}
