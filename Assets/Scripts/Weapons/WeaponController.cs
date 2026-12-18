using UnityEngine;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using CS2Prototype.Multiplayer;
using CS2Prototype.Player;
using CS2Prototype.UI;

namespace CS2Prototype.Weapons
{
    public class WeaponController : MonoBehaviour
    {
        [Header("References")]
        public Camera playerCamera;
        public Transform weaponHolder;
        public LayerMask hitMask = ~0;

        [Header("Scope Settings (AWP)")]
        public float defaultFov = 75f;
        public float scopeFov1 = 38f;
        public float scopeFov2 = 14f;

        // Accessibility toggles persisted with the same PlayerPrefs keys/pattern
        // as GameSettingsManager (CS2_Set_*), owned here because the scope and
        // held-fire behavior live in this controller.
        public const string AutoFirePrefKey = "CS2_Set_AwpAutoFire";
        public const string ScopeScalePrefKey = "CS2_Set_ScopeScale";
        public static readonly float[] ScopeScaleSteps = { 1f, 1.25f, 1.5f, 2f, 0.8f };
        private bool _scopedAutoFireEnabled;
        // True only after a shot fired from a settled scope with auto-fire on:
        // holding FIRE may then re-enter that scope to repeat. Manual unscope,
        // reload, weapon switch or disabling the toggle clears it, so a plain
        // hip-fire tap is never auto-scoped.
        private bool _scopedAutoFireArmed;
        private float _scopeScale = 1f;
        private int _lastScopeLevel;

        private class WeaponInstance
        {
            public WeaponDefinition def;
            public int magAmmo;
            public int reserveAmmo;
            public int stamp;
            public bool used;
            public float nextFireTime;
            public float bloomAfterShot;
            public float lastShotAt = float.NegativeInfinity;
            public int shotSequence;
            public WeaponFireMode lastFireMode;
            public GameObject viewModel;
        }

        private readonly WeaponInstance[] _slots = new WeaponInstance[3]; // 0 = Primary, 1 = Secondary, 2 = Melee
        private int _activeSlot = 1;
        private int _lastSlot = 2;
        private float _nextFireTime;
        private float _equipReadyTime, _equipStartedTime;
        private int _instanceStamp, _burstRemaining;
        private bool _burstPreferred;
        private WeaponInstance _reloadOwner;
        private float _reloadStarted, _reloadCommitAt, _reloadEnd;
        private bool _reloadCommitted;
        private int _sprayIndex;
        private float _recoilBloom;
        private Vector2 _viewKick;
        private float _scopeStart, _scopeFromFov, _scopeToFov, _scopeDuration;
        private Material _muzzleMaterial;
        private Mesh _knifeBladeMesh;
        private bool _isReloading;
        private int _scopeLevel;
        private bool _canShoot = true;
        private bool _canShootBeforeUtility = true;
        private const float InspectDuration = 1.25f;
        // Fallback wall thickness (m) for non-BoxCollider walls; see MeasureWallThickness.
        private const float NominalWallThicknessMeters = 1f;
        private float _inspectUntil;
        private GameManager _presentationGame;
        private string _presentationTeam;
        private float _nextPresentationLookup;
        private GameObject _visualModel;
        private ViewModelReloadRig _reloadRig;
        private Material _matCuff, _matStitch, _matGrip;
        private float _objectivePose;
        private bool _objectiveActive;
        private bool _utilityEquipped;

        private PlayerMovement _movement;
        private HUDController _hud;
        private ProceduralAudio _audio;
        private Vector3 _holderBasePos, authoredPosition, authoredScale;
        private Quaternion _holderBaseRot;
        private float _bobTimer;
        private Vector3 _swayPos;
        private Vector2 _swayAngles;
        private Vector2 _lastLook;
        private GameObject _muzzleFlashObj;
        private Light _muzzleLight;
        private float _muzzleFlashHideTime;
        private float _impactPulse;
        private bool _modelTimelineWasActive;

        private Material _matSteel;
        private Material _matChrome;
        private Material _matPolymer;
        private Material _matWood;
        private Material _matBakelite;
        private Material _matAwpGreen;
        private Material _matSleeve;
        private Material _matGlove;
        private Material _matLens;
        private Material _matTracer;

        private WeaponInstance ActiveWeapon => _slots[_activeSlot];
        public string ActiveWeaponDisplayName => ActiveWeapon != null ?
            (ActiveWeapon.def.isMelee ? KnifeLoadout.Name(KnifeLoadout.Selected) : ActiveWeapon.def.displayName) : "Glock-18";
        public bool FirstShotReady => _canShoot && ActiveWeapon != null && !ActiveWeapon.def.isMelee &&
            !_isReloading && _burstRemaining == 0 && ActiveWeapon.magAmmo > 0 &&
            Time.time >= _equipReadyTime && Time.time >= _nextFireTime &&
            _sprayIndex == 0 && _recoilBloom <= 0.015f &&
            (_movement == null || (_movement.IsPhysicallyGrounded && _movement.MovementInaccuracyFactor <= 0.01f)) &&
            (!ActiveWeapon.def.hasScope || ScopeSettled);
        private bool ScopeSettled => _scopeLevel > 0 && Time.time >= _scopeStart + _scopeDuration;
        public bool AutoFireEnabled => _scopedAutoFireEnabled;
        public float ScopeScale => _scopeScale;
        public int ScopeLevel => _scopeLevel;

        public static bool LoadAutoFireEnabled() => PlayerPrefs.GetInt(AutoFirePrefKey, 0) == 1;

        public static void SaveAutoFireEnabled(bool enabled)
        {
            PlayerPrefs.SetInt(AutoFirePrefKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static float LoadScopeScale()
        {
            float value = PlayerPrefs.GetFloat(ScopeScalePrefKey, 1f);
            return float.IsNaN(value) || float.IsInfinity(value) ? 1f : Mathf.Clamp(value, 0.8f, 2f);
        }

        public static void SaveScopeScale(float scale)
        {
            PlayerPrefs.SetFloat(ScopeScalePrefKey, Mathf.Clamp(scale, 0.8f, 2f));
            PlayerPrefs.Save();
        }

        public static float CycleScopeScaleValue(float current)
        {
            for (int i = 0; i < ScopeScaleSteps.Length; i++)
                if (ScopeScaleSteps[i] > current + 0.01f) return ScopeScaleSteps[i];
            return ScopeScaleSteps[0];
        }

        public void SetAutoFireEnabled(bool enabled)
        {
            _scopedAutoFireEnabled = enabled;
            if (!enabled) _scopedAutoFireArmed = false;
            SaveAutoFireEnabled(enabled);
        }

        // Magnification multiplier for small screens: effective scope FOV is the
        // base FOV divided by this scale (>1 = tighter/larger scope image).
        public void SetScopeScale(float scale)
        {
            _scopeScale = Mathf.Clamp(scale, 0.8f, 2f);
            SaveScopeScale(_scopeScale);
            if (_scopeLevel > 0 && playerCamera != null)
            {
                _scopeFromFov = playerCamera.fieldOfView;
                _scopeToFov = EffectiveScopeFov(_scopeLevel);
                _scopeStart = Time.time;
                _scopeDuration = .13f;
            }
        }

        public void CycleScopeScale() => SetScopeScale(CycleScopeScaleValue(_scopeScale));

        private float EffectiveScopeFov(int level)
        {
            if (level <= 0) return defaultFov;
            float baseFov = level == 1 ? scopeFov1 : scopeFov2;
            return Mathf.Clamp(baseFov / Mathf.Max(0.1f, _scopeScale), 5f, Mathf.Max(6f, defaultFov - 1f));
        }

        public WeaponFireMode CurrentFireMode => ActiveWeapon != null
            ? ResolveFireMode(ActiveWeapon.def) : WeaponFireMode.SemiAuto;
        public float EquipProgress => ActiveWeapon == null ? 0f :
            Mathf.InverseLerp(_equipStartedTime, _equipReadyTime, Time.time);
        public float ReloadProgress => _isReloading ?
            Mathf.InverseLerp(_reloadStarted, _reloadEnd, Time.time) : 0f;

        private WeaponFireMode ResolveFireMode(WeaponDefinition weapon)
        {
            if (weapon.id == WeaponId.Glock) return _burstPreferred ? WeaponFireMode.Burst : WeaponFireMode.SemiAuto;
            return weapon.fireMode == WeaponFireMode.SemiAuto && weapon.isAutomatic
                ? WeaponFireMode.Automatic : weapon.fireMode;
        }

        public bool HasWeaponInSlot(WeaponSlot slot) =>
            (int)slot >= 0 && (int)slot < _slots.Length && _slots[(int)slot] != null;

        public bool HasWeapon(WeaponId id)
        {
            WeaponDefinition def = WeaponDatabase.GetDefinition(id);
            if (def == null) return false;
            int slot = (int)def.slot;
            return slot >= 0 && slot < _slots.Length && _slots[slot] != null && _slots[slot].def.id == id;
        }

        public int PurchaseStampIfUnused(WeaponId id)
        {
            var def = WeaponDatabase.GetDefinition(id);
            if (def == null || def.id != id) return 0;
            int slot = (int)def.slot;
            if (slot < 0 || slot >= _slots.Length) return 0;
            WeaponInstance inst = _slots[slot];
            return inst != null && inst.def.id == id && !inst.used ? inst.stamp : 0;
        }

        public bool TryReturnUnused(WeaponId id, int stamp)
        {
            var def = WeaponDatabase.GetDefinition(id);
            if (def == null || def.id != id) return false;
            if (stamp == 0 || PurchaseStampIfUnused(id) != stamp) return false;
            WeaponSlot slot = def.slot;
            ClearSlot(slot);
            if (_activeSlot == (int)slot)
                EquipSlot(_slots[0] != null ? 0 : _slots[1] != null ? 1 : 2);
            UpdateHUD();
            return true;
        }

        private void Awake()
        {
            _scopedAutoFireEnabled = LoadAutoFireEnabled();
            _scopeScale = LoadScopeScale();
            _movement = GetComponent<PlayerMovement>();
            _audio = FindFirstObjectByType<ProceduralAudio>();
            _hud = FindFirstObjectByType<HUDController>();

            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();
            if (weaponHolder != null)
            {
                _holderBasePos = authoredPosition = weaponHolder.localPosition;
                authoredScale = weaponHolder.localScale;
                _holderBaseRot = weaponHolder.localRotation;
            }
        }

        private void Start()
        {
            WeaponSkinManager.LoadSavedSkin();
            WeaponSkinManager.OnSkinChanged += HandleSkinChanged;
            KnifeLoadout.Changed += HandleKnifeChanged;
            GameSettingsManager.OnSettingsChanged += ApplyViewModelHand;
            if (playerCamera != null) defaultFov = playerCamera.fieldOfView;
            ApplyViewModelHand();
            EnsureDefaultLoadout();
            PrewarmShotPresentation();
            UpdateHUD();
        }

        private void OnDisable()
        {
            CancelReload();
            _burstRemaining = 0;
            SetScopeLevel(0);
            _scopeDuration = 0f;
            if (playerCamera != null) playerCamera.fieldOfView = defaultFov;
        }

        private void OnDestroy()
        {
            _impactPulse = 0f;
            if (_muzzleMaterial != null) Destroy(_muzzleMaterial);
            if (_knifeBladeMesh != null) Destroy(_knifeBladeMesh);
            if (_matSteel != null) Destroy(_matSteel);
            if (_matChrome != null) Destroy(_matChrome);
            if (_matPolymer != null) Destroy(_matPolymer);
            if (_matWood != null) Destroy(_matWood);
            if (_matBakelite != null) Destroy(_matBakelite);
            if (_matAwpGreen != null) Destroy(_matAwpGreen);
            if (_matSleeve != null) Destroy(_matSleeve);
            if (_matGlove != null) Destroy(_matGlove);
            if (_matLens != null) Destroy(_matLens);
            if (_matTracer != null) Destroy(_matTracer);
            if (_matCuff != null) Destroy(_matCuff);
            if (_matStitch != null) Destroy(_matStitch);
            if (_matGrip != null) Destroy(_matGrip);
            WeaponSkinManager.OnSkinChanged -= HandleSkinChanged;
            KnifeLoadout.Changed -= HandleKnifeChanged;
            GameSettingsManager.OnSettingsChanged -= ApplyViewModelHand;
        }

        private void ApplyViewModelHand()
        {
            if (weaponHolder == null) return;
            var old = _holderBasePos;
            _holderBasePos = authoredPosition + GameSettingsManager.ModelOffset;
            float absX = Mathf.Abs(_holderBasePos.x);
            _holderBasePos.x = GameSettingsManager.LeftHandedViewmodel ? -absX : absX;
            weaponHolder.localPosition += _holderBasePos - old;
            Vector3 s = authoredScale * GameSettingsManager.ModelScale;
            s.x = GameSettingsManager.LeftHandedViewmodel ? -Mathf.Abs(s.x) : Mathf.Abs(s.x);
            weaponHolder.localScale = s;
        }

        internal void RenderPreview(Camera camera)
        {
            if (ActiveWeapon?.viewModel == null || weaponHolder == null) return;
            var model = Instantiate(ActiveWeapon.viewModel, camera.transform, false);
            model.transform.localPosition = _holderBasePos;
            model.transform.localRotation = _holderBaseRot;
            model.transform.localScale = weaponHolder.localScale;
            model.SetActive(true);
            var previewKnife = model.GetComponentInChildren<MirageKnifeView>();
            previewKnife?.DetachOwnedMeshes();
            camera.Render();
            model.SetActive(false);
            Destroy(model);
        }

        private void HandleSkinChanged(WeaponSkinId newSkin)
        {
            // Rebuild all equipped viewmodels with the newly selected skin
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i] == null) continue;
                if (_slots[i].viewModel != null) Destroy(_slots[i].viewModel);
                _slots[i].viewModel = CreateProceduralViewModel(_slots[i].def);
                if (_slots[i].viewModel != null) _slots[i].viewModel.SetActive(i == _activeSlot && !_utilityEquipped && _scopeLevel == 0);
            }
            UpdateHUD();
        }

        private void HandleKnifeChanged(KnifeModelId model)
        {
            var knife = _slots[(int)WeaponSlot.Melee];
            if (knife == null) return;
            if (knife.viewModel != null) Destroy(knife.viewModel);
            knife.viewModel = CreateProceduralViewModel(knife.def);
            if (knife.viewModel != null) knife.viewModel.SetActive(_activeSlot == (int)WeaponSlot.Melee && !_utilityEquipped && _scopeLevel == 0);
            UpdateHUD();
        }

        private void Update()
        {
            RecoverRecoil();
            UpdateScopeTransition();
            UpdateTracerPool();

            if (_muzzleFlashObj != null && _muzzleFlashObj.activeSelf && Time.time >= _muzzleFlashHideTime)
            {
                if (_muzzleLight != null) _muzzleLight.enabled = false;
                _muzzleFlashObj.SetActive(false);
            }

            if (!_canShoot) return;
            if (!CrossPlatformInput.HasGameplayFocus)
            {
                _burstRemaining = 0;
                _inspectUntil = _impactPulse = 0f;
                AdvanceReload();
                return;
            }

            _movement?.PrepareForWeaponSample();
            HandleWeaponSwitching();
            bool controllerInteract = Input.GetKeyDown(KeyCode.JoystickButton2);
            bool objectiveOwnsButton = _presentationGame != null && _presentationGame.HasObjectiveInteraction;
            bool pickedUp = HandleDropAndPickup(!objectiveOwnsButton);
            AdvanceReload();
            HandleInspectInput();
            HandleScope();
            if (_scopeLevel > 0 || CrossPlatformInput.GetFireDown() || CrossPlatformInput.GetFireHeld() || CrossPlatformInput.GetAltFireDown()) _inspectUntil = 0f;
            HandleReloadInput(!controllerInteract || (!objectiveOwnsButton && !pickedUp));
            HandleFiring();
            UpdateDynamicCrosshair();
        }

        private void LateUpdate()
        {
            SyncSleeveTeam();
            AnimateViewModel();
        }

        public bool CanShoot => _canShoot;

        public void SetCanShoot(bool allowed)
        {
            if (_canShoot == allowed) return;
            _canShoot = allowed;
            if (!allowed)
            {
                _burstRemaining = 0;
                _inspectUntil = 0f;
                CancelReload();
                if (_scopeLevel > 0) SetScopeLevel(0);
            }
        }

        // Usado pelo sistema de granadas/C4 para "equipar" utilitário como item real.
        // Usado pelo sistema de granadas/C4 para equipar utilitário como item real.
        public void SetUtilityEquipped(bool equipped)
        {
            _utilityEquipped = equipped;
            if (ActiveWeapon != null && ActiveWeapon.viewModel != null)
                ActiveWeapon.viewModel.SetActive(!equipped && _scopeLevel == 0);
            if (equipped)
            {
                _canShootBeforeUtility = _canShoot;
                _inspectUntil = 0f;
                _burstRemaining = 0;
                CancelReload();
                if (_scopeLevel > 0) SetScopeLevel(0);
                SetCanShoot(false);
            }
            else
            {
                var gm = FindFirstObjectByType<CS2Prototype.Core.GameManager>();
                SetCanShoot(_canShootBeforeUtility && (gm == null || gm.CanPlayerFire));
            }
        }

        public void ShowActiveViewModel(bool show)
        {
            if (ActiveWeapon != null && ActiveWeapon.viewModel != null)
                ActiveWeapon.viewModel.SetActive(show && _scopeLevel == 0);
        }

        public void SetObjectivePose(bool active,float progress)
        {
            _objectiveActive=active;
            _objectivePose=active?Mathf.Clamp01(progress):0;
        }

        public void EnsureDefaultLoadout()
        {
            if (_slots[(int)WeaponSlot.Melee] == null) GiveWeapon(WeaponId.Knife, false);
            if (_slots[(int)WeaponSlot.Secondary] == null) GiveWeapon(WeaponId.Glock, true);
        }

        public void ResetToPistolOnly()
        {
            ClearSlot(WeaponSlot.Primary);
            ClearSlot(WeaponSlot.Secondary);
            if (_slots[(int)WeaponSlot.Melee] == null) GiveWeapon(WeaponId.Knife, false);
            GiveWeapon(WeaponId.Glock, true);
        }

        public void RefillAllAmmo()
        {
            CancelReload();
            foreach (var inst in _slots)
            {
                if (inst == null || inst.def.isMelee) continue;
                inst.magAmmo = inst.def.magazineSize;
                inst.reserveAmmo = inst.def.maxReserveAmmo;
            }
            UpdateHUD();
        }

        public void GiveWeapon(WeaponId id, bool equipNow = true)
        {
            WeaponDefinition def = WeaponDatabase.GetDefinition(id);
            int slotIdx = (int)def.slot;

            ClearSlot(def.slot);

            WeaponInstance inst = new WeaponInstance
            {
                def = def,
                magAmmo = def.magazineSize,
                reserveAmmo = def.maxReserveAmmo,
                stamp = ++_instanceStamp,
                viewModel = CreateProceduralViewModel(def)
            };

            _slots[slotIdx] = inst;

            if (equipNow)
            {
                EquipSlot(slotIdx);
            }
            else if (inst.viewModel != null)
            {
                inst.viewModel.SetActive(false);
            }

            UpdateHUD();
        }

        private void ClearSlot(WeaponSlot slot)
        {
            int idx = (int)slot;
            if (_reloadOwner != null && ReferenceEquals(_reloadOwner, _slots[idx])) CancelReload();
            if (_slots[idx] != null && _slots[idx].viewModel != null)
            {
                Destroy(_slots[idx].viewModel);
            }
            _slots[idx] = null;
        }

        private void EquipSlot(int slotIdx)
        {
            if (slotIdx < 0 || slotIdx >= _slots.Length || _slots[slotIdx] == null) return;

            if (_activeSlot != slotIdx) _lastSlot = _activeSlot;

            _impactPulse = 0f;
            CancelReload();
            _burstRemaining = 0;
            _viewKick = Vector2.zero;
            _inspectUntil = 0f;
            _scopedAutoFireArmed = false;
            SetScopeLevel(0);

            _activeSlot = slotIdx;
            _equipStartedTime = Time.time;
            _equipReadyTime = _equipStartedTime + DrawTimeCalculator.Calculate(ActiveWeapon.def);
            _nextFireTime = ActiveWeapon.nextFireTime;
            RecoverRecoil();
            _audio?.PlaySound(SoundType.WeaponEquip, 0.50f);
            if (weaponHolder != null)
            {
                weaponHolder.localPosition = _holderBasePos + new Vector3(0f, -0.18f, -0.04f);
            }
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i] != null && _slots[i].viewModel != null)
                {
                    _slots[i].viewModel.SetActive(!_utilityEquipped && i == _activeSlot);
                }
            }

            // Signature Karambit equip twirl!
            if (ActiveWeapon.def.id == WeaponId.Knife)
            {
                _inspectUntil = 0f;
            }

            _movement?.SetWeaponSpeedMultiplier(ActiveWeapon.def.moveSpeedMultiplier);
            UpdateHUD();
        }

        private void HandleWeaponSwitching()
        {
            if (KeybindManager.GetKeyDown(GameAction.Slot1) && _activeSlot != 0 && _slots[0] != null) EquipSlot(0);
            if (KeybindManager.GetKeyDown(GameAction.Slot2) && _activeSlot != 1 && _slots[1] != null) EquipSlot(1);
            if (KeybindManager.GetKeyDown(GameAction.Slot3) && _activeSlot != 2 && _slots[2] != null) EquipSlot(2);

            if (CrossPlatformInput.GetQuickSwitchDown())
            {
                if (_slots[_lastSlot] != null && _lastSlot != _activeSlot)
                {
                    EquipSlot(_lastSlot);
                }
                else
                {
                    // Cycle to next available slot (handy for Mobile Swap / Xbox Y)
                    for (int step = 1; step <= _slots.Length; step++)
                    {
                        int cand = (_activeSlot + step) % _slots.Length;
                        if (cand != _activeSlot && _slots[cand] != null) { EquipSlot(cand); break; }
                    }
                }
            }

            // Only use scroll wheel for weapon switching if ScrollWheelJump (bhop) is disabled
            if (!KeybindManager.ScrollWheelJump)
            {
                float scroll = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    int dir = scroll > 0f ? -1 : 1;
                    for (int step = 1; step <= _slots.Length; step++)
                    {
                        int candidate = (_activeSlot + dir * step + _slots.Length * 2) % _slots.Length;
                        if (candidate != _activeSlot && _slots[candidate] != null)
                        {
                            EquipSlot(candidate);
                            break;
                        }
                    }
                }
            }
        }

        private void HandleInspectInput()
        {
            bool sprinting = _movement != null && _movement.IsGrounded && !_movement.IsCrouching &&
                _movement.CurrentHorizontalSpeed > _movement.runSpeed * 0.72f;
            if (CrossPlatformInput.GetInspectDown() && ActiveWeapon != null && !_isReloading && _scopeLevel == 0 &&
                Time.time >= _equipReadyTime && !CrossPlatformInput.GetFireHeld() && !CrossPlatformInput.GetFireDown() && !sprinting)
            {
                _inspectUntil = Time.time + InspectDuration;
            }
        }

        private bool HandleDropAndPickup(bool allowInteract)
        {
            // Drop active Primary or Secondary with [G] / Xbox R3 / Mobile Drop
            if (CrossPlatformInput.GetDropDown() && ActiveWeapon != null && !ActiveWeapon.def.isMelee)
            {
                DropActiveWeapon();
                return false;
            }

            // Detect nearest dropped weapon on the floor
            DroppedWeapon nearest = FindNearestDroppedWeapon(3.0f);
            if (nearest != null)
            {
                WeaponDefinition def = WeaponDatabase.GetDefinition(nearest.weaponId);
                bool autoPickup = (def.slot == WeaponSlot.Primary && _slots[0] == null && Vector3.Distance(transform.position, nearest.transform.position) < 1.6f);

                if (autoPickup || (allowInteract && CrossPlatformInput.GetInteractDown()))
                {
                    PickupDroppedWeapon(nearest);
                    return true;
                }
            }
            return false;
        }

        public DroppedWeapon FindNearestDroppedWeapon(float maxDist)
        {
            var all = DroppedWeapon.ActiveWeapons;
            DroppedWeapon best = null;
            float bestDistSqr = maxDist * maxDist;
            Vector3 myPos = transform.position;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                DroppedWeapon dw = all[i];
                if (dw == null)
                {
                    all.RemoveAt(i);
                    continue;
                }
                float dSqr = (myPos - dw.transform.position).sqrMagnitude;
                if (dSqr < bestDistSqr)
                {
                    bestDistSqr = dSqr;
                    best = dw;
                }
            }
            return best;
        }

        private void DropActiveWeapon()
        {
            if (ActiveWeapon == null || ActiveWeapon.def.isMelee) return;

            WeaponDefinition def = ActiveWeapon.def;
            Vector3 dropOrigin = playerCamera != null
                ? playerCamera.transform.position + playerCamera.transform.forward * 0.75f
                : transform.position + Vector3.up * 1.2f + transform.forward * 0.75f;
            Vector3 throwVel = (playerCamera != null ? playerCamera.transform.forward : transform.forward) * 5.2f + Vector3.up * 1.6f;

            DroppedWeapon.Spawn(def.id, ActiveWeapon.magAmmo, ActiveWeapon.reserveAmmo, dropOrigin, throwVel);
            _audio?.PlaySound(SoundType.WeaponDrop, 0.8f);
            _hud?.ShowWarningToast($"DROPPED {def.displayName.ToUpper()}", new Color(0.95f, 0.75f, 0.25f));

            ClearSlot(def.slot);

            // Equip next available weapon (Primary -> Secondary -> Karambit)
            if (_slots[0] != null) EquipSlot(0);
            else if (_slots[1] != null) EquipSlot(1);
            else EquipSlot(2);
        }

        private void PickupDroppedWeapon(DroppedWeapon dropped)
        {
            if (dropped == null) return;
            WeaponDefinition def = WeaponDatabase.GetDefinition(dropped.weaponId);
            int targetSlot = (int)def.slot;

            // If we already hold a weapon in that slot, drop it first
            if (_slots[targetSlot] != null)
            {
                WeaponInstance old = _slots[targetSlot];
                DroppedWeapon.Spawn(old.def.id, old.magAmmo, old.reserveAmmo,
                    transform.position + Vector3.up * 1.0f + transform.forward * 0.6f,
                    transform.forward * 3.5f + Vector3.up * 1.2f);
            }

            GiveWeapon(dropped.weaponId, true);
            if (_slots[targetSlot] != null)
            {
                _slots[targetSlot].used = true;
                _slots[targetSlot].magAmmo = Mathf.Clamp(dropped.magAmmo, 0, def.magazineSize);
                _slots[targetSlot].reserveAmmo = Mathf.Clamp(dropped.reserveAmmo, 0, def.maxReserveAmmo);
            }

            _audio?.PlaySound(SoundType.WeaponPickup, 0.9f);
            _hud?.ShowWarningToast($"PICKED UP {def.displayName.ToUpper()}", new Color(0.35f, 0.95f, 0.55f));
            Destroy(dropped.gameObject);
            UpdateHUD();
        }

        private void HandleScope()
        {
            if (ActiveWeapon == null || _isReloading || Time.time < _equipReadyTime) return;
            if (ActiveWeapon.def.id == WeaponId.Glock)
            {
                if (_burstRemaining == 0 && CrossPlatformInput.GetAltFireDown())
                {
                    _burstPreferred = !_burstPreferred;
                    _hud?.ShowWarningToast(_burstPreferred ? "RAJADA DE 3" : "TIRO ÚNICO", Color.white);
                }
                return;
            }
            if (!ActiveWeapon.def.hasScope) return;

            if (CrossPlatformInput.GetAltFireDown())
            {
                _inspectUntil = 0f;
                int nextLevel = (_scopeLevel + 1) % 3;
                SetScopeLevel(nextLevel);
                if (nextLevel == 0) _scopedAutoFireArmed = false;
                _audio?.PlaySound(SoundType.ScopeClick, 0.7f);
            }
        }

        private void SetScopeLevel(int level)
        {
            if (_scopeLevel != level)
            {
                _scopeLevel = level;
                if (level > 0) _lastScopeLevel = level;
                if (playerCamera != null)
                {
                    _scopeFromFov = playerCamera.fieldOfView;
                    _scopeToFov = EffectiveScopeFov(level);
                    _scopeStart = Time.time;
                    _scopeDuration = level == 0 ? .10f : .13f;
                }
            }

            if (_movement != null)
            {
                _movement.SetSensitivityMultiplier(level == 0 ? 1f : (level == 1 ? 0.55f : 0.3f));
            }

            if (ActiveWeapon != null && ActiveWeapon.viewModel != null)
            {
                ActiveWeapon.viewModel.SetActive(level == 0);
            }

            _hud?.SetScopeOverlay(level > 0);
        }

        private void UpdateScopeTransition()
        {
            if (playerCamera == null || _scopeDuration <= 0f) return;
            float progress = (Time.time - _scopeStart) / _scopeDuration;
            playerCamera.fieldOfView = ShotPresentation.ScopeEase(_scopeFromFov, _scopeToFov, progress);
            if (progress >= 1f) _scopeDuration = 0f;
        }

        private void HandleReloadInput(bool includeController)
        {
            if (Time.time >= _equipReadyTime && CrossPlatformInput.GetReloadDown(includeController)) BeginReload();
        }

        private void BeginReload()
        {
            var inst = ActiveWeapon;
            if (inst == null || _isReloading || inst.def.isMelee ||
                inst.magAmmo >= inst.def.magazineSize || inst.reserveAmmo <= 0) return;

            _reloadOwner = inst;
            _reloadCommitted = false;
            inst.used = true;
            _burstRemaining = 0;
            _inspectUntil = 0f;
            _isReloading = true;
            _reloadStarted = Time.time;
            float duration = Mathf.Max(0.10f, inst.def.reloadTime);
            _reloadCommitAt = _reloadStarted + duration * (inst.def.hasScope ? 0.78f : inst.def.slot == WeaponSlot.Secondary ? 0.68f : 0.73f);
            _reloadEnd = _reloadStarted + duration;
            _scopedAutoFireArmed = false;
            SetScopeLevel(0);
            _audio?.PlaySound(SoundType.Reload, 0.65f);
            _hud?.SetReloading(true);
        }

        private void AdvanceReload()
        {
            if (!_isReloading) return;
            var inst = _reloadOwner;
            if (inst == null || !ReferenceEquals(ActiveWeapon, inst))
            {
                CancelReload();
                return;
            }

            if (!_reloadCommitted && Time.time >= _reloadCommitAt)
            {
                _reloadCommitted = true;
                int transfer = Mathf.Clamp(inst.def.magazineSize - inst.magAmmo, 0, Mathf.Max(0, inst.reserveAmmo));
                inst.magAmmo += transfer;
                inst.reserveAmmo -= transfer;
                _audio?.PlaySound(SoundType.ReloadSeat, 0.75f);
                UpdateHUD();
            }

            if (Time.time >= _reloadEnd) CancelReload();
        }

        private void CancelReload()
        {
            if (_reloadRig != null) _reloadRig.Apply(0f,0f,false,false);
            // A reload canceled after its ammo transfer committed (68-78% mark in
            // AdvanceReload) must still finish the latch/draw tail: SetCanShoot
            // (plant/defuse, menus, freeze) would otherwise allow firing the seated
            // magazine in the same frame the reload is canceled. Before the commit
            // nothing was transferred and EquipSlot's draw time already gates firing.
            if (_isReloading && _reloadCommitted)
            {
                _equipReadyTime = Mathf.Max(_equipReadyTime, _reloadEnd);
                _nextFireTime = Mathf.Max(_nextFireTime, _reloadEnd);
                if (_reloadOwner != null)
                    _reloadOwner.nextFireTime = Mathf.Max(_reloadOwner.nextFireTime, _reloadEnd);
            }
            _reloadOwner = null;
            _reloadCommitted = false;
            if (!_isReloading) return;
            _isReloading = false;
            _hud?.SetReloading(false);
        }

        private void HandleFiring()
        {
            if (ActiveWeapon == null || playerCamera == null || _isReloading || Time.time < _equipReadyTime) return;

            if (ActiveWeapon.def.isMelee)
            {
                bool lightSlash = CrossPlatformInput.GetFireDown();
                bool heavyStab = CrossPlatformInput.GetAltFireDown();
                if ((lightSlash || heavyStab) && Time.time >= _nextFireTime) FireMelee(heavyStab);
                return;
            }

            if (Time.time < _nextFireTime) return;
            WeaponFireMode mode = CurrentFireMode;
            // Optional accessibility auto-fire (AWP / SSG 08 only, default OFF):
            // holding FIRE repeats at weapon cadence, but only from a settled
            // scope. Firing unscopes (vanilla), so while still held this
            // re-enters the last scope level and waits for it to settle; the
            // _nextFireTime gate above keeps the bolt cadence exact.
            bool scopedAutoFire = _scopedAutoFireEnabled && WeaponDatabase.IsHeldAutoFireWeapon(ActiveWeapon.def);
            if (!CrossPlatformInput.GetFireHeld()) _scopedAutoFireArmed = false;
            bool trigger;
            if (scopedAutoFire && CrossPlatformInput.GetFireHeld() && (_scopeLevel > 0 || _scopedAutoFireArmed))
            {
                if (_scopeLevel == 0)
                {
                    SetScopeLevel(_lastScopeLevel > 0 ? _lastScopeLevel : 1);
                    return;
                }
                trigger = ScopeSettled;
            }
            else
            {
                trigger = mode == WeaponFireMode.Automatic || mode == WeaponFireMode.Fanning
                    ? CrossPlatformInput.GetFireHeld() : CrossPlatformInput.GetFireDown();
            }
            if (mode == WeaponFireMode.Burst)
            {
                if (trigger && _burstRemaining == 0) _burstRemaining = 3;
                trigger = _burstRemaining > 0;
            }
            if (!trigger) return;

            if (ActiveWeapon.magAmmo <= 0)
            {
                _burstRemaining = 0;
                _nextFireTime = ActiveWeapon.nextFireTime = Time.time + 0.25f;
                _audio?.PlaySound(SoundType.DryFire, 0.6f);
                BeginReload();
                return;
            }

            if (mode == WeaponFireMode.Burst) _burstRemaining--;
            FireWeapon(mode);
            if (ActiveWeapon.magAmmo == 0) _burstRemaining = 0;
        }

        private void FireMelee(bool heavyStab)
        {
            WeaponDefinition def = ActiveWeapon.def;
            _inspectUntil = 0f;
            ActiveWeapon.used = true;
            _nextFireTime = ActiveWeapon.nextFireTime = Time.time + (heavyStab ? 0.85f : 0.42f);
            _audio?.PlaySound(SoundType.KnifeSlash, 0.85f);

            if (weaponHolder != null)
            {
                weaponHolder.localPosition = _holderBasePos + new Vector3(-0.08f, -0.02f, 0.16f);
            }

            if (OnlineMultiplayerManager.Instance is { HasRoomRuntime: true } room)
            {
                room.SubmitRoomMeleeIntent(heavyStab);
                return;
            }
            Ray ray = new Ray(playerCamera.transform.position, AimRotation * Vector3.forward);
            if (TryHitscanRaycast(ray, def.range, out RaycastHit hit, out Hitbox hitbox, out RemoteHitbox remoteHitbox))
            {
                if (hitbox != null)
                {
                    float dmg = heavyStab ? 100f : def.baseDamage;
                    KillFlags hitFlags = hitbox.isHead ? KillFlags.Headshot : KillFlags.None;
                    if (IsPointInsideSmoke(hit.point, ray.direction)) hitFlags |= KillFlags.ThroughSmoke;
                    ConfirmLocalImpact(hitbox, hit, dmg, def, hitFlags, def.armorPenetration, .85f);
                }
                else if (remoteHitbox != null && remoteHitbox.ownerAvatar != null)
                {
                    OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
                    if (net != null && remoteHitbox.ownerAvatar.team != net.LocalTeam)
                    {
                        float dmg = (heavyStab ? 100f : def.baseDamage) * remoteHitbox.damageMultiplier;
                        KillFlags hitFlags = remoteHitbox.isHead ? KillFlags.Headshot : KillFlags.None;
                        if (IsPointInsideSmoke(hit.point, ray.direction)) hitFlags |= KillFlags.ThroughSmoke;
                        _hud?.ArmPendingKillFlags(remoteHitbox.ownerAvatar.playerName, hitFlags, 2f);
                        net.SendHitToRemote(remoteHitbox.ownerAvatar.peerId, dmg, def.displayName, remoteHitbox.isHead);
                        BulletImpact.Spawn(hit.point, hit.normal, true);
                        _audio?.PlaySound(remoteHitbox.isHead ? SoundType.HeadshotDink : SoundType.BodyHit, 0.85f);
                        _hud?.TriggerHitMarker(remoteHitbox.isHead);
                    }
                }
                else
                {
                    BulletImpact.Spawn(hit.point, hit.normal, false, hit.collider);
                }
            }
        }

        private Quaternion AimRotation => _movement != null ? _movement.AimRotation : playerCamera.transform.rotation;

        private void FireWeapon(WeaponFireMode mode)
        {
            WeaponDefinition def = ActiveWeapon.def;
            _inspectUntil = 0f;
            ActiveWeapon.magAmmo--;
            ActiveWeapon.used = true;
            float cadence = 1f / Mathf.Max(0.1f, def.fireRate);
            if (mode == WeaponFireMode.Burst) cadence *= _burstRemaining > 0 ? 0.44f : 2.2f;
            _nextFireTime = ActiveWeapon.nextFireTime = Time.time + cadence;
            ActiveWeapon.lastShotAt = Time.time;
            ActiveWeapon.lastFireMode = mode;
            // Kill classification for the killfeed, captured before firing
            // unscopes: "no-scope" = scoped weapon fired without a settled scope
            // (unscoped or still transitioning). Headshot/wallbang/smoke are
            // added per pellet at the actual hit below.
            KillFlags shotFlags = KillFlags.None;
            if (def.hasScope && !ScopeSettled) shotFlags |= KillFlags.NoScope;
            bool firedFromSettledScope = ScopeSettled && _scopedAutoFireEnabled &&
                WeaponDatabase.IsHeldAutoFireWeapon(def);

            _audio?.PlaySound(def.fireSound, 0.85f);
            if (OnlineMultiplayerManager.Instance != null && OnlineMultiplayerManager.Instance.IsOnlineActive)
            {
                OnlineMultiplayerManager.Instance.SendShootSound(transform.position + Vector3.up * 1.4f, def.fireSound);
            }

            float moveFactor = _movement != null ? _movement.MovementInaccuracyFactor : 0f;
            float totalSpreadDeg = ShotPresentation.Spread(def, ScopeSettled,
                _movement == null || _movement.IsPhysicallyGrounded, _movement != null && _movement.IsCrouching,
                moveFactor, _recoilBloom);
            int shotIndex = _sprayIndex;
            Vector2 sprayAngle = ShotPresentation.Pattern(def, shotIndex);
            ActiveWeapon.shotSequence = _sprayIndex = Mathf.Min(256, shotIndex + 1);

            Vector3 tracerStart = weaponHolder != null
                ? weaponHolder.TransformPoint(new Vector3(0f, 0.03f, 0.45f))
                : playerCamera.transform.position + playerCamera.transform.forward * 0.5f;

            // One trigger consumes one magazine round (decremented above) but fires
            // def.pelletCount projectiles (9 for the Nova shotgun, 1 otherwise), each
            // with its own spread/falloff/damage resolution around the same spray
            // offset. Smoke displacement and the tracer stay on the first pellet
            // only: the network smoke-shot proof binds one accepted shot per round
            // (OnlineMultiplayerManager.SmokeShots), and one tracer avoids draining
            // the 12-slot tracer pool per trigger. Cadence and recoil below remain
            // once per trigger.
            int pelletCount = Mathf.Max(1, def.pelletCount);
            bool roomAuthoritative = OnlineMultiplayerManager.Instance?.HasRoomRuntime == true;
            for (int pellet = 0; pellet < pelletCount; pellet++)
            {
                Vector3 shotDir = CalculateSpreadDirection(AimRotation, totalSpreadDeg, sprayAngle);
                Ray ray = new Ray(playerCamera.transform.position, shotDir);
                if (pellet == 0)
                {
                    if (pelletCount == 1 && PracticeSprayObserver.Armed)
                        PracticeSprayObserver.Observe((int)def.id, def.displayName, ray.direction, Time.timeAsDouble);
                    var smokeNetwork = OnlineMultiplayerManager.Instance;
                    if (smokeNetwork != null && smokeNetwork.IsOnlineActive)
                    {
                        if (GrenadeSmoke.HasActive)
                        {
                            if (_presentationGame == null) _presentationGame = FindFirstObjectByType<GameManager>();
                            smokeNetwork.SubmitSmokeShot(_presentationGame, ray.origin, ray.direction, def.range);
                        }
                    }
                    else
                        GrenadeSmoke.DisplaceShot(ray.origin, ray.direction, def.range);
                }
                PlayNearMissCue(ray, def.range);
                Vector3 tracerEnd = ray.origin + ray.direction * 70f;

                if (TryHitscanRaycast(ray, def.range, out RaycastHit hit, out Hitbox hitbox, out RemoteHitbox remoteHitbox))
                {
                    tracerEnd = hit.point;
                    // CS2 distance damage falloff
                    float falloffMult = Mathf.Clamp(1f - (hit.distance / 50f) * def.damageFalloffPer50m, 0.55f, 1.0f);
                    float effectiveBaseDmg = def.baseDamage * falloffMult;

                    bool wallHit = hit.collider != null && hit.collider.CompareTag("Wall");
                    // Real entry->exit thickness (m) when measurable; Ballistics'
                    // capacity is the max meters this penetration ratio can punch
                    // through (PenetrationCostPerMeter per meter), so gate on it.
                    float wallThicknessMeters = !roomAuthoritative && wallHit ? MeasureWallThickness(ray, hit) : 0f;

                    if (!roomAuthoritative && wallHit && Ballistics.PenetrationCapacityMeters(def.armorPenetration) > wallThicknessMeters)
                    {
                        tracerEnd = ApplyWallbang(def, ray, hit, wallThicknessMeters, effectiveBaseDmg, shotFlags);
                    }
                    else if (!roomAuthoritative && hitbox != null)
                    {
                        KillFlags hitFlags = shotFlags | (hitbox.isHead ? KillFlags.Headshot : KillFlags.None);
                        if (IsPointInsideSmoke(hit.point, ray.direction)) hitFlags |= KillFlags.ThroughSmoke;
                        ConfirmLocalImpact(hitbox, hit, effectiveBaseDmg, def, hitFlags, def.armorPenetration, .8f);
                    }
                    else if (!roomAuthoritative && remoteHitbox != null && remoteHitbox.ownerAvatar != null)
                    {
                        OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
                        if (net != null && remoteHitbox.ownerAvatar.team != net.LocalTeam)
                        {
                            float dmg = effectiveBaseDmg * remoteHitbox.damageMultiplier;
                            KillFlags hitFlags = shotFlags | (remoteHitbox.isHead ? KillFlags.Headshot : KillFlags.None);
                            if (IsPointInsideSmoke(hit.point, ray.direction)) hitFlags |= KillFlags.ThroughSmoke;
                            // Kill confirmation arrives with the network KILL
                            // message, so keep this context alive longer; the
                            // kill hitmarker itself stays headshot-based here
                            // because lethality is only known on the victim/host.
                            _hud?.ArmPendingKillFlags(remoteHitbox.ownerAvatar.playerName, hitFlags, 2f);
                            net.SendHitToRemote(remoteHitbox.ownerAvatar.peerId, dmg, def.displayName, remoteHitbox.isHead);
                            BulletImpact.Spawn(hit.point, hit.normal, true);
                            _audio?.PlaySound(remoteHitbox.isHead ? SoundType.HeadshotDink : SoundType.BodyHit, 0.8f);
                            _hud?.TriggerHitMarker(remoteHitbox.isHead);
                        }
                    }
                    else if (hitbox == null && remoteHitbox == null)
                    {
                        BreakableGlass glass = hit.collider != null ? hit.collider.GetComponent<BreakableGlass>() : null;
                        if (glass == null && hit.collider != null) glass = hit.collider.GetComponentInParent<BreakableGlass>();
                        if (glass != null)
                        {
                            glass.OnHit(effectiveBaseDmg, hit.point);
                            BulletImpact.Spawn(hit.point, hit.normal, false, hit.collider);
                            _audio?.PlaySound(SoundType.BodyHit, 0.5f);
                        }
                        else
                        {
                            BulletImpact.Spawn(hit.point, hit.normal, false, hit.collider);
                        }
                    }
                }

                if (pellet == 0) SpawnBulletTracer(tracerStart, tracerEnd);
            }

            float yawKick = sprayAngle.x * .14f + Random.Range(-def.recoilYawVariance, def.recoilYawVariance) * .28f;
            _movement?.AddRecoilKick(def.recoilPitch * .68f, yawKick);
            _viewKick.x = Mathf.Min(6f, _viewKick.x + def.recoilPitch * .76f);
            _viewKick.y = Mathf.Clamp(_viewKick.y + yawKick * 1.25f, -3f, 3f);
            ActiveWeapon.bloomAfterShot = _recoilBloom = Mathf.Min(_recoilBloom +
                ShotPresentation.AddedBloom(def, shotIndex, mode), def.maxRecoilBloom);

            if (weaponHolder != null)
            {
                float flashZ = GetMuzzleForwardOffset(def);
                TriggerMuzzleFlash(flashZ);
            }

            if (def.hasScope && _scopeLevel > 0)
            {
                if (firedFromSettledScope) _scopedAutoFireArmed = true;
                SetScopeLevel(0);
            }

            if (ActiveWeapon.magAmmo > 0 && ActiveWeapon.magAmmo <= Mathf.Max(3, Mathf.CeilToInt(ActiveWeapon.def.magazineSize * 0.2f)))
            {
                _audio?.PlaySound(SoundType.LowAmmoClick, 0.35f);
                _hud?.ShowWarningToast($"LOW AMMO {ActiveWeapon.magAmmo}/{ActiveWeapon.def.magazineSize}", new Color(1f, 0.78f, 0.28f));
            }

            UpdateHUD();
        }

        private RaycastHit[] _hitscanHits = new RaycastHit[32];
        private bool TryHitscanRaycast(Ray ray, float range, out RaycastHit bestHit, out Hitbox bestHitbox, out RemoteHitbox bestRemoteHitbox)
        {
            bestHit = default;
            bestHitbox = null;
            bestRemoteHitbox = null;

            RaycastHit[] hits = _hitscanHits;
            int count = Physics.RaycastNonAlloc(ray, hits, range, hitMask, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                // Grow buffer and retry NonAlloc to avoid per-shot GC allocations.
                _hitscanHits = new RaycastHit[Mathf.Min(hits.Length * 2, 256)];
                hits = _hitscanHits;
                count = Physics.RaycastNonAlloc(ray, hits, range, hitMask, QueryTriggerInteraction.Ignore);
            }
            if (count == 0) return false;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var candidate = hits[i];
                Collider col = candidate.collider;
                if (col == null || candidate.distance >= nearest ||
                    col.transform.IsChildOf(transform) || col is CharacterController) continue;
                Hitbox local = col.GetComponent<Hitbox>();
                RemoteHitbox remote = col.GetComponent<RemoteHitbox>();
                if (local != null && local.targetHealth != null && local.targetHealth.IsDead) continue;
                if (remote != null && (remote.ownerAvatar == null || !remote.ownerAvatar.isAlive)) continue;
                bestHit = candidate;
                bestHitbox = local;
                bestRemoteHitbox = remote;
                nearest = candidate.distance;
            }
            // Never look beyond the nearest solid surface, and never consider
            // stale entries outside the actual NonAlloc result count.
            return !float.IsPositiveInfinity(nearest);
        }

        // "Target inside smoke" for the killfeed: probes a short segment through
        // the hit point perpendicular to the shot. GrenadeSmoke exposes no
        // point-in-volume query (Occupies is private, BlocksSight is the public
        // sight test); the perpendicular segment crosses the smoke volume when
        // the victim stands inside it, and avoids the shot's own tunnel hole
        // (DisplaceShot opens a hole along the ray before the hit resolves),
        // which would mask an along-ray probe.
        private static bool IsPointInsideSmoke(Vector3 point, Vector3 direction)
        {
            if (!GrenadeSmoke.HasActive) return false;
            Vector3 perp = Vector3.Cross(direction, Vector3.up);
            if (perp.sqrMagnitude < 0.001f) perp = Vector3.Cross(direction, Vector3.right);
            if (perp.sqrMagnitude < 0.001f || float.IsNaN(perp.sqrMagnitude)) return false;
            perp.Normalize();
            return GrenadeSmoke.BlocksSight(point + perp * 1.1f, point - perp * 1.1f);
        }

        // Wall thickness in real meters (entry -> exit face along the shot ray) for
        // Ballistics' per-meter model: PenetrationCostPerMeter (0.25 ratio/m) is
        // consumed per meter, so PenetrationCapacityMeters(pen) = pen / 0.25 is the
        // max thickness a weapon can punch through. A single RaycastHit reports only
        // the entry face, so BoxCollider walls (the map's wall colliders) are measured
        // by slab-testing the ray against the collider's local box (the ray parameter
        // t is identical in world and local space, hence world dir unit => meters).
        // For generic colliders we probe the exit face with a reverse raycast and use
        // the real entry->exit distance. This keeps Ballistics meter-based and makes
        // thin props/walls penetrable when the weapon has enough penetration capacity.
        private static float MeasureWallThickness(Ray ray, RaycastHit hit)
        {
            if (hit.collider is BoxCollider box)
            {
                Matrix4x4 toLocal = box.transform.worldToLocalMatrix;
                Vector3 origin = toLocal.MultiplyPoint(ray.origin);
                Vector3 direction = toLocal.MultiplyVector(ray.direction);
                Vector3 min = box.center - box.size * 0.5f;
                Vector3 max = box.center + box.size * 0.5f;
                float tNear = float.NegativeInfinity, tFar = float.PositiveInfinity;
                for (int axis = 0; axis < 3; axis++)
                {
                    float lo = min[axis], hi = max[axis], o = origin[axis], d = direction[axis];
                    if (Mathf.Abs(d) < 1e-8f)
                    {
                        if (o < lo || o > hi) return NominalWallThicknessMeters;
                        continue;
                    }
                    float t1 = (lo - o) / d, t2 = (hi - o) / d;
                    if (t1 > t2) (t1, t2) = (t2, t1);
                    tNear = Mathf.Max(tNear, t1);
                    tFar = Mathf.Min(tFar, t2);
                    if (tNear > tFar) return NominalWallThicknessMeters;
                }
                float thickness = tFar - hit.distance;
                if (thickness > 0f && float.IsFinite(thickness)) return thickness;
            }

            // Generic fallback: find exit face of the same collider.
            if (hit.collider != null)
            {
                float probe = Mathf.Max(0.25f, hit.distance + 2.5f);
                Vector3 backOrigin = ray.origin + ray.direction * probe;
                Ray backRay = new Ray(backOrigin, -ray.direction);
                RaycastHit[] hits = Physics.RaycastAll(backRay, probe, ~0, QueryTriggerInteraction.Ignore);
                float best = float.PositiveInfinity;
                for (int i = 0; i < hits.Length; i++)
                {
                    if (hits[i].collider != hit.collider) continue;
                    float exitDistance = probe - hits[i].distance;
                    float thickness = exitDistance - hit.distance;
                    if (thickness > 0.001f && thickness < best) best = thickness;
                }
                if (float.IsFinite(best)) return Mathf.Clamp(best, 0.01f, 3.5f);
            }

            return NominalWallThicknessMeters;
        }

        private void PlayNearMissCue(Ray ray, float maxDistance)
        {
            if (_audio == null || playerCamera == null) return;
            Vector3 ear = playerCamera.transform.position;
            Vector3 toEar = ear - ray.origin;
            float t = Mathf.Clamp(Vector3.Dot(toEar, ray.direction), 0f, maxDistance);
            if (t < 2f) return;
            Vector3 closest = ray.origin + ray.direction * t;
            float dist = Vector3.Distance(ear, closest);
            if (dist < 1.4f)
            {
                float vol = Mathf.Lerp(0.75f, 0.2f, dist / 1.4f);
                _audio.PlaySound(SoundType.BulletWhiz, vol);
            }
        }

        private Vector3 ApplyWallbang(WeaponDefinition def, Ray ray, RaycastHit wallHit, float wallThicknessMeters, float baseDamage, KillFlags shotFlags)
        {
            BulletImpact.Spawn(wallHit.point, wallHit.normal, false, wallHit.collider);

            if (!Ballistics.CanWallbang(def.armorPenetration, wallThicknessMeters))
            {
                return wallHit.point;
            }

            float reducedDamage = Ballistics.DamageAfterPenetration(baseDamage, def.armorPenetration, wallThicknessMeters);
            float remainingRange = Mathf.Max(0f, def.range - wallHit.distance - 0.1f);
            Ray secondRay = new Ray(wallHit.point + ray.direction * 0.1f, ray.direction);

            if (TryHitscanRaycast(secondRay, remainingRange, out RaycastHit hit2, out Hitbox hitbox2, out RemoteHitbox remoteHitbox2))
            {
                if (hitbox2 != null)
                {
                    KillFlags hitFlags = shotFlags | KillFlags.Wallbang | (hitbox2.isHead ? KillFlags.Headshot : KillFlags.None);
                    if (IsPointInsideSmoke(hit2.point, ray.direction)) hitFlags |= KillFlags.ThroughSmoke;
                    ConfirmLocalImpact(hitbox2, hit2, reducedDamage, def, hitFlags, def.armorPenetration, .8f);
                }
                else if (remoteHitbox2 != null && remoteHitbox2.ownerAvatar != null)
                {
                    OnlineMultiplayerManager net = OnlineMultiplayerManager.Instance;
                    if (net != null && remoteHitbox2.ownerAvatar.team != net.LocalTeam)
                    {
                        float dmg = reducedDamage * remoteHitbox2.damageMultiplier;
                        KillFlags hitFlags = shotFlags | KillFlags.Wallbang | (remoteHitbox2.isHead ? KillFlags.Headshot : KillFlags.None);
                        if (IsPointInsideSmoke(hit2.point, ray.direction)) hitFlags |= KillFlags.ThroughSmoke;
                        _hud?.ArmPendingKillFlags(remoteHitbox2.ownerAvatar.playerName, hitFlags, 2f);
                        net.SendHitToRemote(remoteHitbox2.ownerAvatar.peerId, dmg, def.displayName, remoteHitbox2.isHead);
                        BulletImpact.Spawn(hit2.point, hit2.normal, true);
                        _audio?.PlaySound(remoteHitbox2.isHead ? SoundType.HeadshotDink : SoundType.BodyHit, 0.8f);
                        _hud?.TriggerHitMarker(remoteHitbox2.isHead);
                    }
                }
                else
                {
                    BreakableGlass glass = hit2.collider != null ? hit2.collider.GetComponent<BreakableGlass>() : null;
                    if (glass == null && hit2.collider != null) glass = hit2.collider.GetComponentInParent<BreakableGlass>();
                    if (glass != null)
                    {
                        glass.OnHit(reducedDamage, hit2.point);
                        BulletImpact.Spawn(hit2.point, hit2.normal, false, hit2.collider);
                        _audio?.PlaySound(SoundType.BodyHit, 0.5f);
                    }
                    else
                    {
                        BulletImpact.Spawn(hit2.point, hit2.normal, false, hit2.collider);
                    }
                }

                return hit2.point;
            }

            return wallHit.point + ray.direction * remainingRange;
        }

        private readonly LineRenderer[] _tracerPool = new LineRenderer[12];
        private readonly float[] _tracerHideTimes = new float[12];
        private int _tracerCursor;

        public void PrewarmShotPresentation()
        {
            EnsureViewModelMaterials();
            for (int i = 0; i < _tracerPool.Length; i++) EnsureTracer(i);
            EnsureMuzzleFlash();
            BulletImpact.Prewarm();
        }

        private LineRenderer EnsureTracer(int idx)
        {
            var existing = _tracerPool[idx];
            if (existing != null) return existing;
            var node = new GameObject("PooledBulletTracer_" + idx);
            node.transform.SetParent(transform, false);
            var line = node.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.startWidth = 0.018f;
            line.endWidth = 0.008f;
            line.sharedMaterial = _matTracer;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.enabled = false;
            return _tracerPool[idx] = line;
        }

        private void SpawnBulletTracer(Vector3 start, Vector3 end)
        {
            EnsureViewModelMaterials();
            int idx = _tracerCursor;
            _tracerCursor = (_tracerCursor + 1) % _tracerPool.Length;
            LineRenderer lr = EnsureTracer(idx);
            if (ActiveWeapon != null)
            {
                bool heavy = ActiveWeapon.def.id == WeaponId.AWP || ActiveWeapon.def.id == WeaponId.Scout || ActiveWeapon.def.id == WeaponId.Negev;
                float width = heavy ? 0.028f : 0.018f;
                lr.startWidth = width;
                lr.endWidth = width * 0.35f;
                Color c = heavy ? new Color(1f, 0.92f, 0.55f, 0.95f) : new Color(1f, 0.86f, 0.42f, 0.85f);
                if (_matTracer != null) _matTracer.color = c;
            }
            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
            lr.enabled = true;
            _tracerHideTimes[idx] = Time.time + 0.055f;
        }

        private void UpdateTracerPool()
        {
            float now = Time.time;
            for (int i = 0; i < _tracerPool.Length; i++)
            {
                if (_tracerPool[i] != null && _tracerPool[i].enabled && now >= _tracerHideTimes[i])
                {
                    _tracerPool[i].enabled = false;
                }
            }
        }

        private static Vector3 CalculateSpreadDirection(Quaternion aim, float spreadDeg, Vector2 sprayOffsetDeg)
        {
            // CS2-style circular Gaussian-weighted spread cone (instead of uniform square)
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float radius = spreadDeg * (Random.value + Random.value) * 0.5f;
            float yaw = Mathf.Cos(angle) * radius + sprayOffsetDeg.x;
            float pitch = Mathf.Sin(angle) * radius - sprayOffsetDeg.y;

            return (aim * Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward).normalized;
        }

        private void RecoverRecoil()
        {
            if (ActiveWeapon == null) return;
            var weapon = ActiveWeapon;
            float elapsed = Time.time - weapon.lastShotAt;
            float cadence = 1f / Mathf.Max(.1f, weapon.def.fireRate);
            _sprayIndex = ShotPresentation.RecoveredSequence(elapsed, weapon.def.sprayResetDelay, cadence,
                weapon.shotSequence, weapon.lastFireMode);
            _recoilBloom = ShotPresentation.RecoveredBloom(weapon.bloomAfterShot, elapsed,
                weapon.def.recoilRecoverySpeed, cadence);
        }

        private void AnimateViewModel()
        {
            if (weaponHolder == null) return;
            // EquipProgress is 0 when ActiveWeapon is null, which would take the
            // draw branch below and dereference ActiveWeapon.def (e.g. EquipSlot
            // early-returning on an empty fallback slot in TryReturnUnused).
            if (ActiveWeapon == null) return;
            float equip = EquipProgress;
            float inspect = _inspectUntil > Time.time ? 1f - Mathf.Clamp01((_inspectUntil - Time.time) / InspectDuration) : -1f;
            bool modelTimelineActive = _isReloading || equip < 1f || inspect >= 0f || _objectiveActive;
            bool sprinting = false;
            float speedRatio = 0f;
            float strafe = CrossPlatformInput.GetMoveAxis().x;
            if (_movement != null)
            {
                speedRatio = Mathf.Clamp01(_movement.CurrentHorizontalSpeed / Mathf.Max(0.1f, _movement.runSpeed));
                bool fireIntent = CrossPlatformInput.GetFireHeld() || CrossPlatformInput.GetFireDown();
                sprinting = !_isReloading && inspect < 0f && equip >= 1f && _movement.IsGrounded && !_movement.IsCrouching &&
                    speedRatio > 0.72f && !fireIntent && _scopeLevel == 0;
            }

            Vector3 bobOffset = Vector3.zero;
            if (!_isReloading && _movement != null && _movement.IsGrounded && _movement.CurrentHorizontalSpeed > 0.5f)
            {
                float bobSpeed = sprinting ? (8.5f + speedRatio * 6.5f) : (7f + speedRatio * 5f);
                _bobTimer += Time.deltaTime * bobSpeed;
                float amp = sprinting ? 0.014f : 0.009f;
                float ampY = sprinting ? 0.012f : 0.008f;
                bobOffset = new Vector3(
                    Mathf.Cos(_bobTimer * 0.5f) * amp * speedRatio,
                    Mathf.Sin(_bobTimer) * ampY * speedRatio,
                    Mathf.Sin(_bobTimer * 0.5f) * 0.0035f * speedRatio
                );
            }

            // Graphics 6: viewmodel inertia/sway (look lag + strafe tilt + landing dip).
            Vector2 look = CrossPlatformInput.GetLookDelta(1f, 1f);
            Vector2 lookDelta = look - _lastLook;
            _lastLook = Vector2.Lerp(_lastLook, look, Time.deltaTime * 8f);
            float swayMax = _scopeLevel > 0 ? 1.0f : sprinting ? 4.2f : 3.5f;
            float swayLerp = 1f - Mathf.Exp(-10f * Time.deltaTime);
            _swayAngles.x = Mathf.Lerp(_swayAngles.x, Mathf.Clamp(-lookDelta.y * (sprinting ? 0.95f : 0.8f), -swayMax, swayMax), swayLerp);
            _swayAngles.y = Mathf.Lerp(_swayAngles.y, Mathf.Clamp(-lookDelta.x * (sprinting ? 0.95f : 0.8f), -swayMax, swayMax), swayLerp);
            float strafeTilt = Mathf.Clamp(-strafe * (sprinting ? 3.2f : 2.2f), -4.5f, 4.5f);
            Vector3 inertiaPos = new Vector3(-_swayAngles.y * 0.0012f, -_swayAngles.x * 0.0008f, 0f);
            if (_movement != null && !_movement.IsGrounded) inertiaPos += new Vector3(0f, -0.012f, -0.014f);

            // Subtle idle breathing keeps the weapon alive when standing still.
            float idle = (!_isReloading && inspect < 0f && equip >= 1f && !sprinting && (_movement == null || _movement.CurrentHorizontalSpeed < 0.5f)) ? 1f : 0f;
            float breathe = Time.time;
            Vector3 idleOffset = new Vector3(Mathf.Sin(breathe * 1.2f) * 0.0012f, Mathf.Sin(breathe * 1.8f) * 0.0014f, 0f) * idle;
            Quaternion idleRot = Quaternion.Euler(Mathf.Sin(breathe * 1.6f) * 0.35f * idle, Mathf.Sin(breathe * 0.9f) * 0.25f * idle, Mathf.Sin(breathe * 1.1f) * 0.2f * idle);

            Vector3 targetPos = _holderBasePos + bobOffset + inertiaPos + idleOffset;
            Quaternion targetRot = _holderBaseRot * idleRot * Quaternion.Euler(_swayAngles.x, _swayAngles.y, strafeTilt);

            if (sprinting)
            {
                bool pistolOrKnife = ActiveWeapon.def.slot != WeaponSlot.Primary;
                targetPos += pistolOrKnife
                    ? new Vector3(0.06f, -0.035f, -0.02f)
                    : new Vector3(0.11f, -0.055f, -0.03f);
                targetRot *= pistolOrKnife
                    ? Quaternion.Euler(22f, -28f, 10f)
                    : Quaternion.Euler(28f, -42f, 14f);
            }

            if (_isReloading && _reloadOwner != null)
            {
                float progress = ReloadProgress;
                float seat = Mathf.InverseLerp(_reloadStarted, _reloadEnd, _reloadCommitAt);
                float dip = PoseEnvelope(progress, 0f, 0.24f, seat, 1f);
                float latch = PoseEnvelope(progress, seat, Mathf.Lerp(seat, 1f, 0.38f), Mathf.Lerp(seat, 1f, 0.53f), 1f);
                bool pistol = _reloadOwner.def.slot == WeaponSlot.Secondary;
                bool scoped = _reloadOwner.def.hasScope;
                targetPos += new Vector3((pistol ? -0.04f : 0.025f) * dip,
                    -(pistol ? 0.115f : scoped ? 0.235f : 0.195f) * dip, (scoped ? -0.055f : 0.05f) * dip);
                targetRot *= Quaternion.Euler((pistol ? 31f : scoped ? 11f : 17f) * dip + latch * 5f,
                    (scoped ? 19f : -14f) * dip, (pistol ? 28f : scoped ? -17f : -9f) * dip);
            }
            else if (equip < 1f)
            {
                // Draw: lift from below with a slight roll/turn, then settle.
                float dip = 1f - Mathf.SmoothStep(0f, 1f, equip);
                float settle = Mathf.SmoothStep(0.65f, 1f, equip);
                bool compact = ActiveWeapon.def.slot != WeaponSlot.Primary;
                targetPos += new Vector3((compact ? -.050f : .030f) * dip, (compact ? -.145f : -.235f) * dip,
                    (compact ? -.030f : -.075f) * dip);
                targetRot *= Quaternion.Euler((compact ? 28f : 20f) * dip - 2f * settle, (compact ? -10f : 6f) * dip,
                    (compact ? 20f : -12f) * dip);
            }

            if (!_isReloading)
            {
                float recoilScale = sprinting ? 0.45f : 1f;
                targetPos.z -= _viewKick.x * .014f * recoilScale;
                targetPos.y += _viewKick.x * .0025f * recoilScale;
                targetPos.x += _viewKick.y * .0012f * recoilScale;
                targetRot *= Quaternion.Euler(-_viewKick.x * 1.65f * recoilScale, _viewKick.y * .72f * recoilScale, -_viewKick.y * .28f * recoilScale);
            }
            _viewKick *= Mathf.Exp(-Time.deltaTime * 16f);
            targetPos.z -= .006f * _impactPulse;
            _impactPulse *= Mathf.Exp(-Time.deltaTime * 24f);
            if (_objectiveActive)
            {
                targetPos += new Vector3(-.025f, -.23f, -.06f);
                targetRot *= Quaternion.Euler(24, 0, -12 + Mathf.Sin(_objectivePose * Mathf.PI * 14) * 2);
            }
            if (inspect >= 0f)
            {
                float shape = PoseEnvelope(inspect, 0f, 0.19f, 0.64f, 1f);
                bool knife = ActiveWeapon.def.isMelee;
                bool pistol = ActiveWeapon.def.slot == WeaponSlot.Secondary;
                Vector3 inspectPos = knife
                    ? new Vector3(-0.074f, 0.045f, 0.027f)
                    : pistol
                        ? new Vector3(-0.058f, 0.040f, 0.022f)
                        : new Vector3(-0.082f, 0.052f, 0.034f);
                Vector3 inspectAngles = knife
                    ? new Vector3(-11f, -32f, 62f)
                    : pistol
                        ? new Vector3(-8f, -38f, 34f)
                        : new Vector3(-13f, -46f, 22f);
                targetPos += inspectPos * shape;
                targetRot *= Quaternion.Euler(inspectAngles * shape);
            }

            var current = ActiveWeapon;
            if (current != null && current.viewModel != null)
            {
                var knifeRig = current.viewModel.GetComponent<MirageKnifeView>();
                if (knifeRig != null) knifeRig.ApplyPose(equip, inspect);
                if (_visualModel != current.viewModel)
                {
                    _visualModel = current.viewModel;
                    _reloadRig = _visualModel.GetComponent<ViewModelReloadRig>();
                }
                if (_reloadRig != null)
                {
                    float seat = _isReloading ? Mathf.InverseLerp(_reloadStarted, _reloadEnd, _reloadCommitAt) : 0f;
                    _reloadRig.Apply(_isReloading ? ReloadProgress : 0f, seat, current.def.slot == WeaponSlot.Secondary, current.def.hasScope);
                }
            }
            if (modelTimelineActive || _modelTimelineWasActive)
            {
                // Do not make idle filtering delay the visible end of an action.
                weaponHolder.localPosition = targetPos;
                weaponHolder.localRotation = targetRot;
            }
            else
            {
                float posLerp = 1f - Mathf.Exp(-(sprinting ? 10f : 16f) * Time.deltaTime);
                float rotLerp = 1f - Mathf.Exp(-(sprinting ? 12f : 18f) * Time.deltaTime);
                weaponHolder.localPosition = Vector3.Lerp(weaponHolder.localPosition, targetPos, posLerp);
                weaponHolder.localRotation = Quaternion.Slerp(weaponHolder.localRotation, targetRot, rotLerp);
            }
            _modelTimelineWasActive = modelTimelineActive;
        }

        private static float PoseEnvelope(float x, float start, float up, float down, float end) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, up, x)) *
            (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(down, end, x)));

        private void EnsureMuzzleFlash()
        {
            if (_muzzleFlashObj != null || weaponHolder == null) return;
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ??
                Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            if (shader == null) return;
            _muzzleFlashObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _muzzleFlashObj.name = "MuzzleFlash";
            var collider = _muzzleFlashObj.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }
            _muzzleFlashObj.transform.SetParent(weaponHolder, false);
            _muzzleFlashObj.transform.localScale = new Vector3(.11f, .11f, .16f);
            _muzzleMaterial = new Material(shader) { color = new Color(1f, .78f, .25f) };
            _muzzleFlashObj.GetComponent<Renderer>().sharedMaterial = _muzzleMaterial;
            _muzzleLight = _muzzleFlashObj.AddComponent<Light>();
            _muzzleLight.type = LightType.Point;
            _muzzleLight.range = 3.2f;
            _muzzleLight.intensity = 0f;
            _muzzleLight.color = new Color(1f, 0.78f, 0.35f);
            _muzzleLight.shadows = LightShadows.None;
            _muzzleLight.enabled = false;
            _muzzleFlashObj.SetActive(false);
        }

        private static float GetMuzzleForwardOffset(WeaponDefinition def)
        {
            switch (def.id)
            {
                case WeaponId.AWP: return 0.90f;
                case WeaponId.Scout: return 0.80f;
                case WeaponId.AK47: return 0.76f;
                case WeaponId.M4A4: return 0.72f;
                case WeaponId.Shotgun: return 0.78f;
                case WeaponId.Negev: return 0.82f;
                case WeaponId.SilencedSMG: return 0.68f;
                case WeaponId.SilencedPistol: return 0.52f;
                case WeaponId.AutoPistol: return 0.42f;
                case WeaponId.Revolver: return 0.42f;
                case WeaponId.Deagle: return 0.38f;
                case WeaponId.Glock: return 0.28f;
                default: return 0.35f;
            }
        }

        private void TriggerMuzzleFlash(float forwardOffset)
        {
            EnsureMuzzleFlash();
            if (_muzzleFlashObj == null) return;
            float y = 0.03f;
            if (ActiveWeapon != null)
            {
                switch (ActiveWeapon.def.id)
                {
                    case WeaponId.AWP:
                    case WeaponId.Scout:
                        y = 0.022f;
                        break;
                    case WeaponId.Shotgun:
                    case WeaponId.Negev:
                        y = 0.024f;
                        break;
                    case WeaponId.AK47:
                    case WeaponId.M4A4:
                    case WeaponId.SilencedSMG:
                        y = 0.018f;
                        break;
                }
            }
            _muzzleFlashObj.transform.localPosition = new Vector3(0f, y, forwardOffset);
            _muzzleFlashObj.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            float scale = ActiveWeapon != null && (ActiveWeapon.def.id == WeaponId.AWP || ActiveWeapon.def.id == WeaponId.Scout) ? 1.35f :
                (ActiveWeapon != null && (ActiveWeapon.def.id == WeaponId.Shotgun || ActiveWeapon.def.id == WeaponId.Negev) ? 1.2f : 1f);
            _muzzleFlashObj.transform.localScale = new Vector3(.11f, .11f, .16f) * scale;
            _muzzleFlashObj.SetActive(true);
            _muzzleFlashHideTime = Time.time + .045f;
            if (_muzzleLight != null)
            {
                int q = QualitySettings.GetQualityLevel();
                _muzzleLight.enabled = q > 0;
                _muzzleLight.intensity = q >= 3 ? 2.2f * scale : 1.2f * scale;
                _muzzleLight.range = q >= 3 ? 3.6f : 2.2f;
            }
        }

        private void ConfirmLocalImpact(Hitbox box, RaycastHit hit, float damage, WeaponDefinition def,
            KillFlags flags, float penetration, float volume)
        {
            var target = box.targetHealth != null ? box.targetHealth : box.GetComponentInParent<HealthSystem>();
            if (target == null || target.IsDead) return;
            float beforeHealth = target.CurrentHealth, beforeArmor = target.CurrentArmor;
            string victimName = target.gameObject.name;
            _hud?.ArmPendingKillFlags(victimName, flags);
            box.ApplyHit(damage, "Você", def.displayName, penetration);
            bool killed = target.IsDead;
            if (!killed) _hud?.ClearPendingKillFlags(victimName);
            float removed = Mathf.Max(0f, beforeHealth - target.CurrentHealth) +
                Mathf.Max(0f, beforeArmor - target.CurrentArmor);
            if (!(removed > 0f)) return;
            BulletImpact.Spawn(hit.point, hit.normal, true);
            _audio?.PlaySound(box.isHead ? SoundType.HeadshotDink : SoundType.BodyHit, volume);
            _hud?.TriggerHitMarker(box.isHead, killed);
            _impactPulse = Mathf.Max(_impactPulse, Mathf.Clamp01(removed / 35f));
        }

        private void UpdateDynamicCrosshair()
        {
            if (_hud == null || ActiveWeapon == null) return;
            float moveFactor = _movement != null ? _movement.MovementInaccuracyFactor : 0f;
            float gap = ActiveWeapon.def.isMelee ? 4f : FirstShotReady ? 4.5f
                : 6f + moveFactor * 22f + _recoilBloom * 6f + (1f - EquipProgress) * 9f;
            _hud.SetCrosshairGap(gap, !ActiveWeapon.def.hasScope || _scopeLevel == 0);
        }

        private void UpdateHUD()
        {
            if (_hud == null || ActiveWeapon == null) return;
            _hud.UpdateWeaponInfo(ActiveWeaponDisplayName, ActiveWeapon.magAmmo, ActiveWeapon.reserveAmmo, ActiveWeapon.def.isMelee);
            string pName = _slots[0] != null ? _slots[0].def.displayName : "";
            string sName = _slots[1] != null ? _slots[1].def.displayName : "";
            _hud.UpdateWeaponSlots(pName, sName, _activeSlot);
        }

        private void EnsureViewModelMaterials()
        {
            if (_matSteel != null) return;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            _matSteel = MakeMat(shader, new Color(0.15f, 0.16f, 0.18f), 0.65f);
            _matChrome = MakeMat(shader, new Color(0.76f, 0.78f, 0.82f), 0.88f);
            _matPolymer = MakeMat(shader, new Color(0.10f, 0.10f, 0.11f), 0.25f);
            _matWood = MakeMat(shader, new Color(0.52f, 0.28f, 0.12f), 0.25f);
            _matBakelite = MakeMat(shader, new Color(0.58f, 0.24f, 0.10f), 0.35f);
            _matAwpGreen = MakeMat(shader, new Color(0.22f, 0.31f, 0.20f), 0.25f);
            _matSleeve = MakeMat(shader, new Color(0.15f, 0.20f, 0.29f), 0.10f);
            _matGlove = MakeMat(shader, new Color(0.12f, 0.12f, 0.13f), 0.15f);
            _matLens = MakeMat(shader, new Color(0.08f, 0.22f, 0.42f), 0.95f);

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = Shader.Find("Unlit/Color");
            if (unlit == null) unlit = shader;
            _matTracer = new Material(unlit);
            _matTracer.color = new Color(1f, 0.88f, 0.42f, 0.85f);
        }

        private Material MakeMat(Shader shader, Color color, float smoothness)
        {
            Material m = new Material(shader);
            m.color = color;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            return m;
        }

        private GameObject CreateVMPart(PrimitiveType type, string partName, Transform parent, Vector3 localPos, Vector3 localScale, Quaternion localRot, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = partName;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.transform.localRotation = localRot;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private void SyncSleeveTeam()
        {
            if (_matSleeve == null) return;
            if (_presentationGame == null && Time.unscaledTime >= _nextPresentationLookup)
            {
                _nextPresentationLookup = Time.unscaledTime + 1f;
                _presentationGame = FindFirstObjectByType<GameManager>();
            }
            var net = OnlineMultiplayerManager.Instance;
            string team = net != null && net.IsOnlineActive ? net.LocalTeam : (_presentationGame != null ? _presentationGame.LocalPlayerTeam : "CT");
            if (_presentationTeam == team) return;
            _presentationTeam = team;
            bool isT = team == "T";
            _matSleeve.color = isT ? new Color(.36f,.26f,.16f) : new Color(.15f,.20f,.29f);
            _matGlove.color = isT ? new Color(.18f,.13f,.09f) : new Color(.10f,.12f,.15f);
            if (_matCuff != null) _matCuff.color = isT ? new Color(.24f,.18f,.13f) : new Color(.09f,.14f,.20f);
            if (_matStitch != null) _matStitch.color = isT ? new Color(.76f,.60f,.38f) : new Color(.42f,.59f,.73f);
        }

        private void EnsureHandDetailMaterials()
        {
            if (_matCuff != null) return;
            Shader shader = _matSleeve.shader;
            _matCuff = MakeMat(shader, new Color(.09f,.14f,.20f), .08f);
            _matStitch = MakeMat(shader, new Color(.42f,.59f,.73f), .08f);
            _matGrip = MakeMat(shader, new Color(.23f,.24f,.26f), .25f);
            _presentationTeam = null;
        }

        private void CreateLayeredSleeve(Transform root, string side, Vector3 p, Vector3 size, Quaternion rot)
        {
            var sleeve = CreateVMPart(PrimitiveType.Capsule,"MirageSleeve"+side,root,p,
                new Vector3(size.x,size.z*.52f,size.y),rot * Quaternion.Euler(90,0,0),_matSleeve);
            CreateVMPart(PrimitiveType.Cylinder,"RibbedCuff",sleeve.transform,new Vector3(0,.71f,0),
                new Vector3(1.04f,.095f,1.04f),Quaternion.identity,_matCuff);
            for (int i=0; i<4; ++i)
                CreateVMPart(PrimitiveType.Sphere,"CuffThread",sleeve.transform,new Vector3(.45f,.57f+i*.10f,.17f),
                    new Vector3(.07f,.043f,.055f),Quaternion.identity,_matStitch);
        }

        private void CreateGripGlove(Transform root, string side, Vector3 p, Vector3 size, Quaternion rot)
        {
            var grip = new GameObject("MirageHand"+side).transform;
            grip.SetParent(root,false);
            grip.localPosition = p;
            grip.localRotation = rot;
            CreateVMPart(PrimitiveType.Sphere,"PaddedPalm",grip,Vector3.zero,size,Quaternion.identity,_matGlove);
            CreateVMPart(PrimitiveType.Sphere,"Thumb",grip,new Vector3(-.025f,.004f,.013f),
                new Vector3(.021f,.032f,.038f),Quaternion.Euler(0,0,-24),_matGlove);
            for(int i=0;i<4;++i)
            {
                float x = -.021f + i*.014f;
                CreateVMPart(PrimitiveType.Capsule,"CurledFinger",grip,new Vector3(x,-.007f,.032f),
                    new Vector3(.013f,.018f,.016f),Quaternion.Euler(41,0,0),_matGlove);
                CreateVMPart(PrimitiveType.Sphere,"KnucklePad",grip,new Vector3(x,.019f,.017f),
                    new Vector3(.012f,.009f,.015f),Quaternion.identity,_matGrip);
            }
        }

        private GameObject CreateProceduralViewModel(WeaponDefinition def)
        {
            if (weaponHolder == null) return null;
            EnsureViewModelMaterials();
            EnsureHandDetailMaterials();

            Material skinMat = WeaponSkinManager.GetSkinMaterial(WeaponSkinManager.ActiveSkin);
            Material glockSlideMat = skinMat != null ? skinMat : _matSteel;
            Material deagleBodyMat = skinMat != null ? skinMat : _matChrome;
            Material m4BodyMat = skinMat != null ? skinMat : _matPolymer;
            Material akBodyMat = skinMat != null ? skinMat : _matSteel;
            Material awpChassisMat = skinMat != null ? skinMat : _matAwpGreen;
            Material karambitBladeMat = skinMat != null ? skinMat : _matChrome;

            GameObject root = new GameObject("VM_" + def.id);
            root.transform.SetParent(weaponHolder, false);

            CreateLayeredSleeve(root.transform, "R", new Vector3(0.07f, -0.14f, -0.22f), new Vector3(0.075f, 0.075f, 0.34f), Quaternion.Euler(22f, -16f, 0f));
            CreateGripGlove(root.transform, "R", new Vector3(0.01f, -0.06f, -0.01f), new Vector3(0.065f, 0.065f, 0.09f), Quaternion.Euler(14f, 0f, 0f));

            if (def.id == WeaponId.Knife)
            {
                // All knife models use the articulated procedural rig for CS2-like inspect/draw animation.
                root.AddComponent<MirageKnifeView>().Build(KnifeLoadout.Selected, karambitBladeMat, _matSteel, _matPolymer);
            }
            else if (def.id == WeaponId.Glock)
            {
                // Glock-style polymer pistol: boxy slide, lower rail, trigger guard, sights
                CreateVMPart(PrimitiveType.Cube, "Frame", root.transform, new Vector3(0f, -0.012f, 0.09f), new Vector3(0.046f, 0.034f, 0.24f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "DustCoverRail", root.transform, new Vector3(0f, -0.018f, 0.16f), new Vector3(0.040f, 0.018f, 0.11f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "Slide", root.transform, new Vector3(0f, 0.022f, 0.09f), new Vector3(0.042f, 0.036f, 0.25f), Quaternion.identity, glockSlideMat);
                CreateVMPart(PrimitiveType.Cube, "SlideTop", root.transform, new Vector3(0f, 0.040f, 0.09f), new Vector3(0.036f, 0.006f, 0.22f), Quaternion.identity, glockSlideMat);
                CreateVMPart(PrimitiveType.Cube, "EjectionPort", root.transform, new Vector3(0.018f, 0.028f, 0.06f), new Vector3(0.008f, 0.012f, 0.055f), Quaternion.identity, _matSteel);
                for (int i = 0; i < 4; i++)
                    CreateVMPart(PrimitiveType.Cube, "SlideSerrationR", root.transform, new Vector3(0.022f, 0.018f, -0.010f + i * 0.014f), new Vector3(0.002f, 0.018f, 0.006f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Grip", root.transform, new Vector3(0f, -0.072f, -0.002f), new Vector3(0.042f, 0.112f, 0.060f), Quaternion.Euler(16f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "GripBackstrap", root.transform, new Vector3(0f, -0.078f, -0.030f), new Vector3(0.038f, 0.10f, 0.018f), Quaternion.Euler(18f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "GripTexture", root.transform, new Vector3(0f, -0.074f, 0.004f), new Vector3(0.044f, 0.072f, 0.040f), Quaternion.Euler(16f, 0f, 0f), _matGrip);
                CreateVMPart(PrimitiveType.Cube, "MagBase", root.transform, new Vector3(0f, -0.128f, -0.018f), new Vector3(0.044f, 0.018f, 0.064f), Quaternion.Euler(16f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "MagRelease", root.transform, new Vector3(-0.024f, -0.042f, 0.024f), new Vector3(0.004f, 0.010f, 0.018f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "TriggerGuard", root.transform, new Vector3(0f, -0.042f, 0.072f), new Vector3(0.012f, 0.010f, 0.075f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "TriggerGuardFront", root.transform, new Vector3(0f, -0.030f, 0.108f), new Vector3(0.012f, 0.028f, 0.010f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "Trigger", root.transform, new Vector3(0f, -0.028f, 0.055f), new Vector3(0.006f, 0.022f, 0.010f), Quaternion.Euler(-12f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "SlideStop", root.transform, new Vector3(-0.024f, -0.004f, 0.036f), new Vector3(0.004f, 0.008f, 0.024f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Barrel", root.transform, new Vector3(0f, 0.018f, 0.23f), new Vector3(0.018f, 0.018f, 0.055f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "FrontSight", root.transform, new Vector3(0f, 0.048f, 0.196f), new Vector3(0.008f, 0.012f, 0.014f), Quaternion.identity, _matChrome);
                CreateVMPart(PrimitiveType.Cube, "RearSightL", root.transform, new Vector3(-0.010f, 0.048f, -0.018f), new Vector3(0.008f, 0.012f, 0.014f), Quaternion.identity, _matChrome);
                CreateVMPart(PrimitiveType.Cube, "RearSightR", root.transform, new Vector3(0.010f, 0.048f, -0.018f), new Vector3(0.008f, 0.012f, 0.014f), Quaternion.identity, _matChrome);
                CreateVMPart(PrimitiveType.Cube, "RearSightBase", root.transform, new Vector3(0f, 0.044f, -0.018f), new Vector3(0.028f, 0.006f, 0.014f), Quaternion.identity, _matSteel);
            }
            else if (def.id == WeaponId.Deagle)
            {
                // Desert Eagle: heavy slide, chunky barrel, muzzle flutes, distinctive sights
                CreateVMPart(PrimitiveType.Cube, "Frame", root.transform, new Vector3(0f, -0.010f, 0.12f), new Vector3(0.050f, 0.034f, 0.29f), Quaternion.identity, deagleBodyMat);
                CreateVMPart(PrimitiveType.Cube, "LowerRail", root.transform, new Vector3(0f, -0.020f, 0.20f), new Vector3(0.040f, 0.014f, 0.14f), Quaternion.identity, deagleBodyMat);
                CreateVMPart(PrimitiveType.Cube, "HeavySlide", root.transform, new Vector3(0f, 0.028f, 0.14f), new Vector3(0.048f, 0.046f, 0.33f), Quaternion.identity, deagleBodyMat);
                CreateVMPart(PrimitiveType.Cube, "SlideRibL", root.transform, new Vector3(-0.020f, 0.034f, 0.14f), new Vector3(0.004f, 0.018f, 0.26f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "SlideRibR", root.transform, new Vector3(0.020f, 0.034f, 0.14f), new Vector3(0.004f, 0.018f, 0.26f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Barrel", root.transform, new Vector3(0f, 0.028f, 0.31f), new Vector3(0.030f, 0.030f, 0.08f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "MuzzleBrake", root.transform, new Vector3(0f, 0.028f, 0.355f), new Vector3(0.036f, 0.036f, 0.028f), Quaternion.identity, _matChrome);
                CreateVMPart(PrimitiveType.Cube, "MuzzlePort", root.transform, new Vector3(0f, 0.036f, 0.352f), new Vector3(0.018f, 0.008f, 0.018f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Grip", root.transform, new Vector3(0f, -0.078f, 0.004f), new Vector3(0.048f, 0.122f, 0.068f), Quaternion.Euler(15f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "GripPanel", root.transform, new Vector3(0f, -0.080f, 0.002f), new Vector3(0.050f, 0.085f, 0.050f), Quaternion.Euler(15f, 0f, 0f), _matGrip);
                CreateVMPart(PrimitiveType.Cube, "MagBase", root.transform, new Vector3(0f, -0.138f, -0.012f), new Vector3(0.048f, 0.020f, 0.070f), Quaternion.Euler(15f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "TriggerGuard", root.transform, new Vector3(0f, -0.046f, 0.095f), new Vector3(0.014f, 0.010f, 0.090f), Quaternion.identity, deagleBodyMat);
                CreateVMPart(PrimitiveType.Cube, "Trigger", root.transform, new Vector3(0f, -0.032f, 0.072f), new Vector3(0.006f, 0.024f, 0.010f), Quaternion.Euler(-10f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Hammer", root.transform, new Vector3(0f, 0.048f, -0.012f), new Vector3(0.012f, 0.020f, 0.016f), Quaternion.Euler(-18f, 0f, 0f), _matChrome);
                CreateVMPart(PrimitiveType.Cube, "FrontSight", root.transform, new Vector3(0f, 0.058f, 0.285f), new Vector3(0.010f, 0.014f, 0.018f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "RearSightL", root.transform, new Vector3(-0.012f, 0.058f, 0.015f), new Vector3(0.008f, 0.014f, 0.018f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "RearSightR", root.transform, new Vector3(0.012f, 0.058f, 0.015f), new Vector3(0.008f, 0.014f, 0.018f), Quaternion.identity, _matSteel);
            }
            else if (def.id == WeaponId.M4A4)
            {
                CreateLayeredSleeve(root.transform, "L", new Vector3(-0.14f, -0.13f, 0.02f), new Vector3(0.072f, 0.072f, 0.32f), Quaternion.Euler(18f, 34f, 0f));
                CreateGripGlove(root.transform, "L", new Vector3(-0.02f, -0.04f, 0.24f), new Vector3(0.068f, 0.062f, 0.09f), Quaternion.identity);

                CreateVMPart(PrimitiveType.Cube, "Receiver", root.transform, new Vector3(0f, 0.008f, 0.08f), new Vector3(0.058f, 0.085f, 0.28f), Quaternion.identity, m4BodyMat);
                CreateVMPart(PrimitiveType.Cube, "UpperReceiver", root.transform, new Vector3(0f, 0.044f, 0.06f), new Vector3(0.052f, 0.030f, 0.24f), Quaternion.identity, m4BodyMat);
                CreateVMPart(PrimitiveType.Cube, "EjectionPort", root.transform, new Vector3(0.026f, 0.040f, 0.05f), new Vector3(0.006f, 0.012f, 0.058f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "ForwardAssist", root.transform, new Vector3(-0.030f, 0.030f, 0.02f), new Vector3(0.008f, 0.012f, 0.018f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "MagCatch", root.transform, new Vector3(0.032f, -0.012f, 0.06f), new Vector3(0.006f, 0.016f, 0.026f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "QuadRail", root.transform, new Vector3(0f, 0.015f, 0.33f), new Vector3(0.054f, 0.060f, 0.24f), Quaternion.identity, m4BodyMat);
                CreateVMPart(PrimitiveType.Cube, "RailSlots", root.transform, new Vector3(0f, 0.046f, 0.33f), new Vector3(0.048f, 0.006f, 0.22f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "HandguardBottom", root.transform, new Vector3(0f, -0.018f, 0.33f), new Vector3(0.050f, 0.012f, 0.22f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "CarryHandle", root.transform, new Vector3(0f, 0.070f, 0.07f), new Vector3(0.034f, 0.036f, 0.20f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "CarryHole", root.transform, new Vector3(0f, 0.066f, 0.07f), new Vector3(0.022f, 0.018f, 0.12f), Quaternion.identity, m4BodyMat);
                CreateVMPart(PrimitiveType.Cube, "ChargingHandle", root.transform, new Vector3(0f, 0.052f, -0.05f), new Vector3(0.030f, 0.010f, 0.030f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Stock", root.transform, new Vector3(0f, 0.002f, -0.17f), new Vector3(0.046f, 0.088f, 0.22f), Quaternion.identity, m4BodyMat);
                CreateVMPart(PrimitiveType.Cube, "StockTube", root.transform, new Vector3(0f, -0.006f, -0.08f), new Vector3(0.030f, 0.030f, 0.10f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "StockPad", root.transform, new Vector3(0f, 0.0f, -0.285f), new Vector3(0.048f, 0.092f, 0.025f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "PistolGrip", root.transform, new Vector3(0f, -0.066f, -0.01f), new Vector3(0.042f, 0.098f, 0.054f), Quaternion.Euler(18f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "TriggerGuard", root.transform, new Vector3(0f, -0.034f, 0.055f), new Vector3(0.012f, 0.008f, 0.070f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "Trigger", root.transform, new Vector3(0f, -0.022f, 0.040f), new Vector3(0.006f, 0.020f, 0.010f), Quaternion.Euler(-10f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "MagWell", root.transform, new Vector3(0f, -0.040f, 0.12f), new Vector3(0.040f, 0.040f, 0.055f), Quaternion.identity, m4BodyMat);
                CreateVMPart(PrimitiveType.Cylinder, "Barrel", root.transform, new Vector3(0f, 0.016f, 0.54f), new Vector3(0.022f, 0.14f, 0.022f), Quaternion.Euler(90f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "GasBlock", root.transform, new Vector3(0f, 0.016f, 0.44f), new Vector3(0.030f, 0.030f, 0.030f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Muzzle", root.transform, new Vector3(0f, 0.016f, 0.69f), new Vector3(0.030f, 0.030f, 0.055f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "FrontSightBase", root.transform, new Vector3(0f, 0.042f, 0.49f), new Vector3(0.026f, 0.018f, 0.020f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "FrontSightTriangle", root.transform, new Vector3(0f, 0.062f, 0.49f), new Vector3(0.010f, 0.040f, 0.018f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "RearSight", root.transform, new Vector3(0f, 0.058f, -0.01f), new Vector3(0.030f, 0.022f, 0.022f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "RearSightAperture", root.transform, new Vector3(0f, 0.062f, -0.01f), new Vector3(0.012f, 0.012f, 0.024f), Quaternion.identity, m4BodyMat);
                CreateVMPart(PrimitiveType.Cube, "Mag", root.transform, new Vector3(0f, -0.105f, 0.13f), new Vector3(0.036f, 0.16f, 0.066f), Quaternion.Euler(8f, 0f, 0f), _matSteel);
            }
            else if (def.id == WeaponId.AK47)
            {
                CreateLayeredSleeve(root.transform, "L", new Vector3(-0.14f, -0.13f, 0.02f), new Vector3(0.072f, 0.072f, 0.32f), Quaternion.Euler(18f, 34f, 0f));
                CreateGripGlove(root.transform, "L", new Vector3(-0.02f, -0.04f, 0.23f), new Vector3(0.068f, 0.062f, 0.09f), Quaternion.identity);

                CreateVMPart(PrimitiveType.Cube, "Receiver", root.transform, new Vector3(0f, 0.005f, 0.08f), new Vector3(0.058f, 0.082f, 0.30f), Quaternion.identity, akBodyMat);
                CreateVMPart(PrimitiveType.Cube, "DustCover", root.transform, new Vector3(0f, 0.052f, 0.07f), new Vector3(0.050f, 0.022f, 0.26f), Quaternion.identity, akBodyMat);
                CreateVMPart(PrimitiveType.Cube, "Selector", root.transform, new Vector3(0.030f, 0.010f, 0.0f), new Vector3(0.004f, 0.030f, 0.010f), Quaternion.Euler(0f, 0f, -12f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "ChargingHandle", root.transform, new Vector3(0.034f, 0.038f, 0.11f), new Vector3(0.014f, 0.012f, 0.034f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "RearSightBlock", root.transform, new Vector3(0f, 0.046f, -0.02f), new Vector3(0.034f, 0.018f, 0.050f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "RearSightLeaf", root.transform, new Vector3(0f, 0.058f, -0.03f), new Vector3(0.010f, 0.020f, 0.030f), Quaternion.Euler(-8f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "WoodStock", root.transform, new Vector3(0f, -0.025f, -0.17f), new Vector3(0.048f, 0.085f, 0.24f), Quaternion.Euler(6f, 0f, 0f), skinMat != null ? skinMat : _matWood);
                CreateVMPart(PrimitiveType.Cube, "StockButt", root.transform, new Vector3(0f, -0.030f, -0.295f), new Vector3(0.050f, 0.095f, 0.025f), Quaternion.Euler(6f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "WoodHandguard", root.transform, new Vector3(0f, 0.002f, 0.33f), new Vector3(0.054f, 0.065f, 0.22f), Quaternion.identity, skinMat != null ? skinMat : _matWood);
                CreateVMPart(PrimitiveType.Cube, "LowerHandguard", root.transform, new Vector3(0f, -0.026f, 0.33f), new Vector3(0.048f, 0.018f, 0.20f), Quaternion.identity, skinMat != null ? skinMat : _matWood);
                CreateVMPart(PrimitiveType.Cylinder, "GasTube", root.transform, new Vector3(0f, 0.042f, 0.34f), new Vector3(0.024f, 0.11f, 0.024f), Quaternion.Euler(90f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "GasBlock", root.transform, new Vector3(0f, 0.028f, 0.47f), new Vector3(0.030f, 0.032f, 0.040f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cylinder, "Barrel", root.transform, new Vector3(0f, 0.015f, 0.56f), new Vector3(0.022f, 0.17f, 0.022f), Quaternion.Euler(90f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "MuzzleBrake", root.transform, new Vector3(0f, 0.015f, 0.74f), new Vector3(0.028f, 0.026f, 0.055f), Quaternion.Euler(0f, 0f, 18f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "FrontSightBase", root.transform, new Vector3(0f, 0.030f, 0.62f), new Vector3(0.024f, 0.018f, 0.020f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "FrontSightPost", root.transform, new Vector3(0f, 0.052f, 0.62f), new Vector3(0.010f, 0.040f, 0.012f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "PistolGrip", root.transform, new Vector3(0f, -0.066f, -0.01f), new Vector3(0.042f, 0.096f, 0.052f), Quaternion.Euler(18f, 0f, 0f), _matWood);
                CreateVMPart(PrimitiveType.Cube, "TriggerGuard", root.transform, new Vector3(0f, -0.038f, 0.05f), new Vector3(0.012f, 0.008f, 0.075f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Trigger", root.transform, new Vector3(0f, -0.024f, 0.035f), new Vector3(0.006f, 0.022f, 0.010f), Quaternion.Euler(-10f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "MagWell", root.transform, new Vector3(0f, -0.035f, 0.12f), new Vector3(0.040f, 0.028f, 0.060f), Quaternion.identity, akBodyMat);
                CreateVMPart(PrimitiveType.Cube, "Mag_Upper", root.transform, new Vector3(0f, -0.092f, 0.13f), new Vector3(0.038f, 0.12f, 0.068f), Quaternion.Euler(14f, 0f, 0f), _matBakelite);
                CreateVMPart(PrimitiveType.Cube, "Mag_Lower", root.transform, new Vector3(0f, -0.182f, 0.162f), new Vector3(0.036f, 0.10f, 0.064f), Quaternion.Euler(28f, 0f, 0f), _matBakelite);
            }
            else if (def.id == WeaponId.Scout)
            {
                // SSG 08 (Scout): lightweight bolt sniper, slim barrel, compact scope, skeletonized stock feel
                Material scoutBodyMat = skinMat != null ? skinMat : _matSteel;
                CreateLayeredSleeve(root.transform, "L", new Vector3(-0.14f, -0.13f, 0.02f), new Vector3(0.072f, 0.072f, 0.32f), Quaternion.Euler(18f, 34f, 0f));
                CreateGripGlove(root.transform, "L", new Vector3(-0.02f, -0.04f, 0.25f), new Vector3(0.068f, 0.062f, 0.09f), Quaternion.identity);

                CreateVMPart(PrimitiveType.Cube, "Chassis", root.transform, new Vector3(0f, 0.004f, 0.14f), new Vector3(0.046f, 0.050f, 0.46f), Quaternion.identity, scoutBodyMat);
                CreateVMPart(PrimitiveType.Cube, "ReceiverTop", root.transform, new Vector3(0f, 0.034f, 0.06f), new Vector3(0.040f, 0.018f, 0.22f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "Stock", root.transform, new Vector3(0f, -0.014f, -0.16f), new Vector3(0.040f, 0.062f, 0.24f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "StockPad", root.transform, new Vector3(0f, -0.016f, -0.285f), new Vector3(0.042f, 0.070f, 0.022f), Quaternion.identity, _matGrip);
                CreateVMPart(PrimitiveType.Cube, "CheekRest", root.transform, new Vector3(0f, 0.030f, -0.14f), new Vector3(0.038f, 0.020f, 0.14f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "PistolGrip", root.transform, new Vector3(0f, -0.060f, -0.02f), new Vector3(0.036f, 0.085f, 0.050f), Quaternion.Euler(18f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "TriggerGuard", root.transform, new Vector3(0f, -0.032f, 0.045f), new Vector3(0.010f, 0.008f, 0.065f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "Trigger", root.transform, new Vector3(0f, -0.020f, 0.032f), new Vector3(0.005f, 0.018f, 0.009f), Quaternion.Euler(-10f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cylinder, "SlimBarrel", root.transform, new Vector3(0f, 0.020f, 0.52f), new Vector3(0.020f, 0.26f, 0.020f), Quaternion.Euler(90f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Muzzle", root.transform, new Vector3(0f, 0.020f, 0.79f), new Vector3(0.026f, 0.026f, 0.040f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Forend", root.transform, new Vector3(0f, -0.006f, 0.34f), new Vector3(0.042f, 0.040f, 0.20f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "Mag", root.transform, new Vector3(0f, -0.046f, 0.10f), new Vector3(0.036f, 0.050f, 0.085f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cylinder, "BoltHandle", root.transform, new Vector3(0.036f, 0.024f, 0.02f), new Vector3(0.012f, 0.032f, 0.012f), Quaternion.Euler(0f, 0f, 90f), _matChrome);
                CreateVMPart(PrimitiveType.Cube, "BoltBody", root.transform, new Vector3(0.014f, 0.026f, 0.02f), new Vector3(0.028f, 0.016f, 0.070f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "ScopeMount_F", root.transform, new Vector3(0f, 0.046f, 0.19f), new Vector3(0.024f, 0.030f, 0.022f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "ScopeMount_R", root.transform, new Vector3(0f, 0.046f, 0.06f), new Vector3(0.024f, 0.030f, 0.022f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cylinder, "ScopeTube", root.transform, new Vector3(0f, 0.076f, 0.13f), new Vector3(0.036f, 0.13f, 0.036f), Quaternion.Euler(90f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cylinder, "ScopeBellFront", root.transform, new Vector3(0f, 0.076f, 0.255f), new Vector3(0.048f, 0.038f, 0.048f), Quaternion.Euler(90f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cylinder, "ScopeBellRear", root.transform, new Vector3(0f, 0.076f, 0.01f), new Vector3(0.042f, 0.028f, 0.042f), Quaternion.Euler(90f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cylinder, "ScopeLensRear", root.transform, new Vector3(0f, 0.076f, -0.005f), new Vector3(0.030f, 0.004f, 0.030f), Quaternion.Euler(90f, 0f, 0f), _matLens);
                CreateVMPart(PrimitiveType.Cylinder, "ScopeLensFront", root.transform, new Vector3(0f, 0.076f, 0.292f), new Vector3(0.034f, 0.004f, 0.034f), Quaternion.Euler(90f, 0f, 0f), _matLens);
            }
            else if (def.id == WeaponId.AWP)
            {
                // AWP: heavy sniper, thick barrel, big scope, bipod, muzzle brake, box mag
                CreateLayeredSleeve(root.transform, "L", new Vector3(-0.14f, -0.13f, 0.02f), new Vector3(0.072f, 0.072f, 0.32f), Quaternion.Euler(18f, 34f, 0f));
                CreateGripGlove(root.transform, "L", new Vector3(-0.02f, -0.04f, 0.26f), new Vector3(0.068f, 0.062f, 0.09f), Quaternion.identity);

                CreateVMPart(PrimitiveType.Cube, "Chassis", root.transform, new Vector3(0f, -0.005f, 0.16f), new Vector3(0.064f, 0.080f, 0.48f), Quaternion.identity, awpChassisMat);
                CreateVMPart(PrimitiveType.Cube, "ReceiverTop", root.transform, new Vector3(0f, 0.042f, 0.08f), new Vector3(0.052f, 0.020f, 0.24f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "Stock", root.transform, new Vector3(0f, -0.020f, -0.19f), new Vector3(0.056f, 0.090f, 0.28f), Quaternion.identity, awpChassisMat);
                CreateVMPart(PrimitiveType.Cube, "StockPad", root.transform, new Vector3(0f, -0.025f, -0.335f), new Vector3(0.058f, 0.098f, 0.030f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "CheekRest", root.transform, new Vector3(0f, 0.036f, -0.18f), new Vector3(0.052f, 0.030f, 0.16f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "PistolGrip", root.transform, new Vector3(0f, -0.076f, -0.02f), new Vector3(0.042f, 0.098f, 0.056f), Quaternion.Euler(18f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "TriggerGuard", root.transform, new Vector3(0f, -0.042f, 0.05f), new Vector3(0.012f, 0.008f, 0.080f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "Trigger", root.transform, new Vector3(0f, -0.028f, 0.035f), new Vector3(0.006f, 0.022f, 0.010f), Quaternion.Euler(-10f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cylinder, "HeavyBarrel", root.transform, new Vector3(0f, 0.022f, 0.58f), new Vector3(0.030f, 0.28f, 0.030f), Quaternion.Euler(90f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "BarrelShroud", root.transform, new Vector3(0f, 0.010f, 0.40f), new Vector3(0.048f, 0.050f, 0.22f), Quaternion.identity, awpChassisMat);
                CreateVMPart(PrimitiveType.Cube, "MuzzleBrake", root.transform, new Vector3(0f, 0.022f, 0.87f), new Vector3(0.038f, 0.038f, 0.065f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "MuzzleVentL", root.transform, new Vector3(-0.020f, 0.022f, 0.86f), new Vector3(0.006f, 0.016f, 0.030f), Quaternion.identity, _matChrome);
                CreateVMPart(PrimitiveType.Cube, "MuzzleVentR", root.transform, new Vector3(0.020f, 0.022f, 0.86f), new Vector3(0.006f, 0.016f, 0.030f), Quaternion.identity, _matChrome);
                CreateVMPart(PrimitiveType.Cube, "Mag", root.transform, new Vector3(0f, -0.058f, 0.12f), new Vector3(0.046f, 0.060f, 0.10f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "MagBase", root.transform, new Vector3(0f, -0.090f, 0.12f), new Vector3(0.048f, 0.012f, 0.104f), Quaternion.identity, _matGrip);
                CreateVMPart(PrimitiveType.Cylinder, "BoltHandle", root.transform, new Vector3(0.044f, 0.028f, 0.03f), new Vector3(0.015f, 0.036f, 0.015f), Quaternion.Euler(0f, 0f, 90f), _matChrome);
                CreateVMPart(PrimitiveType.Sphere, "BoltKnob", root.transform, new Vector3(0.082f, 0.028f, 0.03f), new Vector3(0.028f, 0.028f, 0.028f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "BoltBody", root.transform, new Vector3(0.018f, 0.030f, 0.03f), new Vector3(0.032f, 0.020f, 0.085f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "ScopeMount_F", root.transform, new Vector3(0f, 0.054f, 0.20f), new Vector3(0.028f, 0.036f, 0.026f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "ScopeMount_R", root.transform, new Vector3(0f, 0.054f, 0.06f), new Vector3(0.028f, 0.036f, 0.026f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cylinder, "ScopeTube", root.transform, new Vector3(0f, 0.088f, 0.13f), new Vector3(0.046f, 0.15f, 0.046f), Quaternion.Euler(90f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cylinder, "ScopeBellFront", root.transform, new Vector3(0f, 0.088f, 0.275f), new Vector3(0.060f, 0.048f, 0.060f), Quaternion.Euler(90f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cylinder, "ScopeBellRear", root.transform, new Vector3(0f, 0.088f, -0.01f), new Vector3(0.052f, 0.034f, 0.052f), Quaternion.Euler(90f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cylinder, "ScopeLensRear", root.transform, new Vector3(0f, 0.088f, -0.028f), new Vector3(0.038f, 0.004f, 0.038f), Quaternion.Euler(90f, 0f, 0f), _matLens);
                CreateVMPart(PrimitiveType.Cylinder, "ScopeLensFront", root.transform, new Vector3(0f, 0.088f, 0.322f), new Vector3(0.042f, 0.004f, 0.042f), Quaternion.Euler(90f, 0f, 0f), _matLens);
                CreateVMPart(PrimitiveType.Cube, "ScopeTurretElevation", root.transform, new Vector3(0f, 0.112f, 0.11f), new Vector3(0.014f, 0.012f, 0.014f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "ScopeTurretWindage", root.transform, new Vector3(0.024f, 0.088f, 0.11f), new Vector3(0.012f, 0.012f, 0.014f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "EjectionPort", root.transform, new Vector3(0.028f, 0.028f, 0.09f), new Vector3(0.006f, 0.012f, 0.060f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "BipodMount", root.transform, new Vector3(0f, -0.018f, 0.52f), new Vector3(0.030f, 0.018f, 0.040f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "BipodL", root.transform, new Vector3(-0.024f, -0.055f, 0.56f), new Vector3(0.010f, 0.010f, 0.18f), Quaternion.Euler(18f, -10f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "BipodR", root.transform, new Vector3(0.024f, -0.055f, 0.56f), new Vector3(0.010f, 0.010f, 0.18f), Quaternion.Euler(18f, 10f, 0f), _matSteel);
            }
            else if (def.id == WeaponId.AutoPistol)
            {
                // Tec-9 style: angular polymer auto pistol, tall mag, barrel shroud, aggressive sights
                Material autoMat = skinMat != null ? skinMat : _matPolymer;
                CreateVMPart(PrimitiveType.Cube, "Frame", root.transform, new Vector3(0f, -0.010f, 0.10f), new Vector3(0.048f, 0.036f, 0.26f), Quaternion.identity, autoMat);
                CreateVMPart(PrimitiveType.Cube, "Slide", root.transform, new Vector3(0f, 0.022f, 0.12f), new Vector3(0.044f, 0.034f, 0.28f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "BarrelShroud", root.transform, new Vector3(0f, 0.018f, 0.28f), new Vector3(0.034f, 0.034f, 0.10f), Quaternion.identity, autoMat);
                CreateVMPart(PrimitiveType.Cylinder, "Barrel", root.transform, new Vector3(0f, 0.020f, 0.34f), new Vector3(0.018f, 0.05f, 0.018f), Quaternion.Euler(90f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "MuzzleTip", root.transform, new Vector3(0f, 0.020f, 0.395f), new Vector3(0.024f, 0.024f, 0.020f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Grip", root.transform, new Vector3(0f, -0.074f, 0.00f), new Vector3(0.044f, 0.118f, 0.062f), Quaternion.Euler(15f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "GripTexture", root.transform, new Vector3(0f, -0.078f, -0.002f), new Vector3(0.046f, 0.080f, 0.046f), Quaternion.Euler(15f, 0f, 0f), _matGrip);
                CreateVMPart(PrimitiveType.Cube, "Mag", root.transform, new Vector3(0f, -0.145f, -0.015f), new Vector3(0.040f, 0.11f, 0.056f), Quaternion.Euler(14f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "MagBase", root.transform, new Vector3(0f, -0.200f, -0.032f), new Vector3(0.044f, 0.018f, 0.060f), Quaternion.Euler(14f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "TriggerGuard", root.transform, new Vector3(0f, -0.040f, 0.085f), new Vector3(0.012f, 0.010f, 0.085f), Quaternion.identity, autoMat);
                CreateVMPart(PrimitiveType.Cube, "Trigger", root.transform, new Vector3(0f, -0.028f, 0.062f), new Vector3(0.006f, 0.022f, 0.010f), Quaternion.Euler(-10f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "FrontSight", root.transform, new Vector3(0f, 0.046f, 0.235f), new Vector3(0.008f, 0.016f, 0.012f), Quaternion.identity, _matChrome);
                CreateVMPart(PrimitiveType.Cube, "RearSightL", root.transform, new Vector3(-0.010f, 0.046f, -0.005f), new Vector3(0.008f, 0.014f, 0.014f), Quaternion.identity, _matChrome);
                CreateVMPart(PrimitiveType.Cube, "RearSightR", root.transform, new Vector3(0.010f, 0.046f, -0.005f), new Vector3(0.008f, 0.014f, 0.014f), Quaternion.identity, _matChrome);
            }
            else if (def.id == WeaponId.Revolver)
            {
                // R8 Revolver: heavy frame, fluted cylinder, long barrel, wood grip, hammer
                Material revMat = skinMat != null ? skinMat : _matChrome;
                CreateVMPart(PrimitiveType.Cube, "Frame", root.transform, new Vector3(0f, -0.006f, 0.10f), new Vector3(0.052f, 0.038f, 0.25f), Quaternion.identity, revMat);
                CreateVMPart(PrimitiveType.Cube, "TopStrap", root.transform, new Vector3(0f, 0.034f, 0.12f), new Vector3(0.028f, 0.012f, 0.22f), Quaternion.identity, revMat);
                CreateVMPart(PrimitiveType.Cylinder, "Cylinder", root.transform, new Vector3(0f, 0.016f, 0.07f), new Vector3(0.054f, 0.034f, 0.054f), Quaternion.Euler(0f, 0f, 90f), _matSteel);
                CreateVMPart(PrimitiveType.Cylinder, "CylinderFlute", root.transform, new Vector3(0f, 0.016f, 0.07f), new Vector3(0.056f, 0.010f, 0.056f), Quaternion.Euler(0f, 0f, 90f), _matChrome);
                CreateVMPart(PrimitiveType.Cylinder, "Barrel", root.transform, new Vector3(0f, 0.024f, 0.26f), new Vector3(0.028f, 0.12f, 0.028f), Quaternion.Euler(90f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Underlug", root.transform, new Vector3(0f, 0.006f, 0.24f), new Vector3(0.024f, 0.018f, 0.12f), Quaternion.identity, revMat);
                CreateVMPart(PrimitiveType.Cube, "Muzzle", root.transform, new Vector3(0f, 0.024f, 0.385f), new Vector3(0.032f, 0.032f, 0.025f), Quaternion.identity, _matChrome);
                CreateVMPart(PrimitiveType.Cube, "Grip", root.transform, new Vector3(0f, -0.074f, -0.012f), new Vector3(0.046f, 0.118f, 0.064f), Quaternion.Euler(16f, 0f, 0f), _matWood);
                CreateVMPart(PrimitiveType.Cube, "GripPanel", root.transform, new Vector3(0f, -0.076f, -0.014f), new Vector3(0.048f, 0.082f, 0.046f), Quaternion.Euler(16f, 0f, 0f), _matGrip);
                CreateVMPart(PrimitiveType.Cube, "TriggerGuard", root.transform, new Vector3(0f, -0.038f, 0.075f), new Vector3(0.012f, 0.010f, 0.070f), Quaternion.identity, revMat);
                CreateVMPart(PrimitiveType.Cube, "Trigger", root.transform, new Vector3(0f, -0.024f, 0.058f), new Vector3(0.006f, 0.022f, 0.010f), Quaternion.Euler(-10f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Hammer", root.transform, new Vector3(0f, 0.044f, -0.015f), new Vector3(0.012f, 0.022f, 0.018f), Quaternion.Euler(-22f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "RearSight", root.transform, new Vector3(0f, 0.042f, -0.005f), new Vector3(0.020f, 0.010f, 0.018f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "FrontSight", root.transform, new Vector3(0f, 0.044f, 0.30f), new Vector3(0.008f, 0.012f, 0.014f), Quaternion.identity, _matChrome);
            }
            else if (def.id == WeaponId.SilencedPistol)
            {
                // USP-S: tactical pistol with threaded barrel and suppressor, under-rail, clean sights
                Material uspMat = skinMat != null ? skinMat : _matSteel;
                CreateVMPart(PrimitiveType.Cube, "Frame", root.transform, new Vector3(0f, -0.012f, 0.095f), new Vector3(0.046f, 0.034f, 0.24f), Quaternion.identity, uspMat);
                CreateVMPart(PrimitiveType.Cube, "Rail", root.transform, new Vector3(0f, -0.022f, 0.16f), new Vector3(0.036f, 0.012f, 0.10f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "Slide", root.transform, new Vector3(0f, 0.022f, 0.095f), new Vector3(0.044f, 0.038f, 0.25f), Quaternion.identity, uspMat);
                CreateVMPart(PrimitiveType.Cube, "SlideSerraL", root.transform, new Vector3(-0.022f, 0.022f, -0.01f), new Vector3(0.002f, 0.020f, 0.06f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "SlideSerraR", root.transform, new Vector3(0.022f, 0.022f, -0.01f), new Vector3(0.002f, 0.020f, 0.06f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "Grip", root.transform, new Vector3(0f, -0.072f, -0.002f), new Vector3(0.044f, 0.112f, 0.060f), Quaternion.Euler(15f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "GripTexture", root.transform, new Vector3(0f, -0.076f, -0.004f), new Vector3(0.046f, 0.078f, 0.044f), Quaternion.Euler(15f, 0f, 0f), _matGrip);
                CreateVMPart(PrimitiveType.Cube, "MagBase", root.transform, new Vector3(0f, -0.128f, -0.018f), new Vector3(0.044f, 0.018f, 0.064f), Quaternion.Euler(15f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "TriggerGuard", root.transform, new Vector3(0f, -0.042f, 0.078f), new Vector3(0.012f, 0.010f, 0.078f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "Trigger", root.transform, new Vector3(0f, -0.028f, 0.060f), new Vector3(0.006f, 0.022f, 0.010f), Quaternion.Euler(-10f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cylinder, "Barrel", root.transform, new Vector3(0f, 0.022f, 0.27f), new Vector3(0.020f, 0.060f, 0.020f), Quaternion.Euler(90f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cylinder, "Suppressor", root.transform, new Vector3(0f, 0.022f, 0.40f), new Vector3(0.036f, 0.10f, 0.036f), Quaternion.Euler(90f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cylinder, "SuppressorTip", root.transform, new Vector3(0f, 0.022f, 0.505f), new Vector3(0.032f, 0.012f, 0.032f), Quaternion.Euler(90f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "FrontSight", root.transform, new Vector3(0f, 0.048f, 0.20f), new Vector3(0.008f, 0.012f, 0.012f), Quaternion.identity, _matChrome);
                CreateVMPart(PrimitiveType.Cube, "RearSightL", root.transform, new Vector3(-0.010f, 0.048f, -0.01f), new Vector3(0.008f, 0.012f, 0.014f), Quaternion.identity, _matChrome);
                CreateVMPart(PrimitiveType.Cube, "RearSightR", root.transform, new Vector3(0.010f, 0.048f, -0.01f), new Vector3(0.008f, 0.012f, 0.014f), Quaternion.identity, _matChrome);
            }
            else if (def.id == WeaponId.SilencedSMG)
            {
                // MP5-SD style: integral suppressor, slim receiver, top rail, curved mag
                Material smgMat = skinMat != null ? skinMat : _matPolymer;
                CreateLayeredSleeve(root.transform, "L", new Vector3(-0.13f, -0.12f, 0.04f), new Vector3(0.070f, 0.070f, 0.30f), Quaternion.Euler(18f, 30f, 0f));
                CreateGripGlove(root.transform, "L", new Vector3(-0.02f, -0.04f, 0.22f), new Vector3(0.066f, 0.060f, 0.085f), Quaternion.identity);
                CreateVMPart(PrimitiveType.Cube, "Receiver", root.transform, new Vector3(0f, 0.006f, 0.10f), new Vector3(0.054f, 0.078f, 0.32f), Quaternion.identity, smgMat);
                CreateVMPart(PrimitiveType.Cube, "UpperRail", root.transform, new Vector3(0f, 0.050f, 0.10f), new Vector3(0.040f, 0.010f, 0.24f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Stock", root.transform, new Vector3(0f, -0.006f, -0.14f), new Vector3(0.046f, 0.074f, 0.18f), Quaternion.identity, smgMat);
                CreateVMPart(PrimitiveType.Cube, "StockPad", root.transform, new Vector3(0f, -0.008f, -0.235f), new Vector3(0.048f, 0.080f, 0.020f), Quaternion.identity, _matGrip);
                CreateVMPart(PrimitiveType.Cube, "PistolGrip", root.transform, new Vector3(0f, -0.058f, -0.01f), new Vector3(0.038f, 0.085f, 0.050f), Quaternion.Euler(18f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "TriggerGuard", root.transform, new Vector3(0f, -0.030f, 0.05f), new Vector3(0.010f, 0.008f, 0.060f), Quaternion.identity, smgMat);
                CreateVMPart(PrimitiveType.Cube, "Trigger", root.transform, new Vector3(0f, -0.018f, 0.038f), new Vector3(0.005f, 0.018f, 0.009f), Quaternion.Euler(-10f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Handguard", root.transform, new Vector3(0f, -0.010f, 0.30f), new Vector3(0.046f, 0.050f, 0.18f), Quaternion.identity, smgMat);
                CreateVMPart(PrimitiveType.Cylinder, "Barrel", root.transform, new Vector3(0f, 0.018f, 0.36f), new Vector3(0.022f, 0.11f, 0.022f), Quaternion.Euler(90f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cylinder, "Suppressor", root.transform, new Vector3(0f, 0.018f, 0.52f), new Vector3(0.040f, 0.13f, 0.040f), Quaternion.Euler(90f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cylinder, "SuppressorTip", root.transform, new Vector3(0f, 0.018f, 0.655f), new Vector3(0.036f, 0.012f, 0.036f), Quaternion.Euler(90f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "FrontSight", root.transform, new Vector3(0f, 0.060f, 0.34f), new Vector3(0.010f, 0.020f, 0.012f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "RearSight", root.transform, new Vector3(0f, 0.060f, -0.02f), new Vector3(0.024f, 0.018f, 0.014f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Mag", root.transform, new Vector3(0f, -0.090f, 0.12f), new Vector3(0.034f, 0.15f, 0.058f), Quaternion.Euler(8f, 0f, 0f), _matSteel);
            }
            else if (def.id == WeaponId.Shotgun)
            {
                // Nova-style pump shotgun: long barrel, tube mag, pump, wood stock
                Material shotMat = skinMat != null ? skinMat : _matSteel;
                CreateLayeredSleeve(root.transform, "L", new Vector3(-0.14f, -0.13f, 0.03f), new Vector3(0.072f, 0.072f, 0.32f), Quaternion.Euler(18f, 32f, 0f));
                CreateGripGlove(root.transform, "L", new Vector3(-0.02f, -0.05f, 0.30f), new Vector3(0.068f, 0.062f, 0.10f), Quaternion.identity);
                CreateVMPart(PrimitiveType.Cube, "Receiver", root.transform, new Vector3(0f, 0.006f, 0.10f), new Vector3(0.060f, 0.078f, 0.32f), Quaternion.identity, shotMat);
                CreateVMPart(PrimitiveType.Cube, "ReceiverTop", root.transform, new Vector3(0f, 0.050f, 0.10f), new Vector3(0.052f, 0.014f, 0.28f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "EjectionPort", root.transform, new Vector3(0.028f, 0.018f, 0.10f), new Vector3(0.006f, 0.012f, 0.060f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Stock", root.transform, new Vector3(0f, -0.016f, -0.17f), new Vector3(0.050f, 0.086f, 0.26f), Quaternion.identity, _matWood);
                CreateVMPart(PrimitiveType.Cube, "StockPad", root.transform, new Vector3(0f, -0.018f, -0.305f), new Vector3(0.052f, 0.092f, 0.022f), Quaternion.identity, _matGrip);
                CreateVMPart(PrimitiveType.Cylinder, "Barrel", root.transform, new Vector3(0f, 0.030f, 0.50f), new Vector3(0.030f, 0.26f, 0.030f), Quaternion.Euler(90f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cylinder, "MagTube", root.transform, new Vector3(0f, -0.002f, 0.48f), new Vector3(0.024f, 0.22f, 0.024f), Quaternion.Euler(90f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "Pump", root.transform, new Vector3(0f, -0.018f, 0.36f), new Vector3(0.052f, 0.052f, 0.18f), Quaternion.identity, _matWood);
                CreateVMPart(PrimitiveType.Cube, "PumpRails", root.transform, new Vector3(0f, -0.004f, 0.36f), new Vector3(0.040f, 0.012f, 0.16f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "TriggerGuard", root.transform, new Vector3(0f, -0.038f, 0.06f), new Vector3(0.012f, 0.008f, 0.070f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "Trigger", root.transform, new Vector3(0f, -0.024f, 0.045f), new Vector3(0.006f, 0.020f, 0.010f), Quaternion.Euler(-10f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "ShellGate", root.transform, new Vector3(0.028f, -0.030f, 0.08f), new Vector3(0.010f, 0.024f, 0.070f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "FrontSight", root.transform, new Vector3(0f, 0.050f, 0.72f), new Vector3(0.010f, 0.014f, 0.010f), Quaternion.identity, _matChrome);
                CreateVMPart(PrimitiveType.Cube, "RearSight", root.transform, new Vector3(0f, 0.058f, 0.02f), new Vector3(0.020f, 0.010f, 0.016f), Quaternion.identity, _matSteel);
            }
            else if (def.id == WeaponId.LMG)
            {
                // Negev-style LMG: bulky receiver, long barrel, box mag, bipod, top cover
                Material lmgMat = skinMat != null ? skinMat : _matSteel;
                CreateLayeredSleeve(root.transform, "L", new Vector3(-0.14f, -0.13f, 0.02f), new Vector3(0.072f, 0.072f, 0.32f), Quaternion.Euler(18f, 34f, 0f));
                CreateGripGlove(root.transform, "L", new Vector3(-0.02f, -0.04f, 0.26f), new Vector3(0.068f, 0.062f, 0.09f), Quaternion.identity);
                CreateVMPart(PrimitiveType.Cube, "Receiver", root.transform, new Vector3(0f, 0.010f, 0.10f), new Vector3(0.066f, 0.092f, 0.36f), Quaternion.identity, lmgMat);
                CreateVMPart(PrimitiveType.Cube, "FeedCoverHinge", root.transform, new Vector3(-0.030f, 0.058f, 0.10f), new Vector3(0.010f, 0.014f, 0.20f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "TopCover", root.transform, new Vector3(0f, 0.064f, 0.12f), new Vector3(0.058f, 0.022f, 0.26f), Quaternion.identity, lmgMat);
                CreateVMPart(PrimitiveType.Cube, "Stock", root.transform, new Vector3(0f, 0.000f, -0.19f), new Vector3(0.052f, 0.092f, 0.24f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "StockPad", root.transform, new Vector3(0f, -0.002f, -0.315f), new Vector3(0.054f, 0.096f, 0.024f), Quaternion.identity, _matGrip);
                CreateVMPart(PrimitiveType.Cube, "PistolGrip", root.transform, new Vector3(0f, -0.066f, -0.02f), new Vector3(0.040f, 0.092f, 0.052f), Quaternion.Euler(18f, 0f, 0f), _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "TriggerGuard", root.transform, new Vector3(0f, -0.038f, 0.05f), new Vector3(0.012f, 0.008f, 0.075f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "Trigger", root.transform, new Vector3(0f, -0.024f, 0.035f), new Vector3(0.006f, 0.020f, 0.010f), Quaternion.Euler(-10f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cylinder, "Barrel", root.transform, new Vector3(0f, 0.020f, 0.54f), new Vector3(0.028f, 0.24f, 0.028f), Quaternion.Euler(90f, 0f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "BarrelShroud", root.transform, new Vector3(0f, 0.010f, 0.40f), new Vector3(0.052f, 0.056f, 0.20f), Quaternion.identity, lmgMat);
                CreateVMPart(PrimitiveType.Cube, "Muzzle", root.transform, new Vector3(0f, 0.020f, 0.79f), new Vector3(0.036f, 0.036f, 0.05f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "FrontSight", root.transform, new Vector3(0f, 0.062f, 0.62f), new Vector3(0.012f, 0.030f, 0.016f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "RearSight", root.transform, new Vector3(0f, 0.070f, -0.02f), new Vector3(0.028f, 0.018f, 0.018f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "BoxMag", root.transform, new Vector3(0f, -0.118f, 0.14f), new Vector3(0.090f, 0.15f, 0.12f), Quaternion.identity, _matPolymer);
                CreateVMPart(PrimitiveType.Cube, "BoxMagLid", root.transform, new Vector3(0f, -0.040f, 0.14f), new Vector3(0.092f, 0.012f, 0.122f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "BipodMount", root.transform, new Vector3(0f, -0.020f, 0.52f), new Vector3(0.030f, 0.018f, 0.035f), Quaternion.identity, _matSteel);
                CreateVMPart(PrimitiveType.Cube, "BipodL", root.transform, new Vector3(-0.030f, -0.060f, 0.56f), new Vector3(0.010f, 0.010f, 0.18f), Quaternion.Euler(18f, -12f, 0f), _matSteel);
                CreateVMPart(PrimitiveType.Cube, "BipodR", root.transform, new Vector3(0.030f, -0.060f, 0.56f), new Vector3(0.010f, 0.010f, 0.18f), Quaternion.Euler(18f, 12f, 0f), _matSteel);
            }

            if (!def.isMelee && root.transform.Find("MirageHandL") == null)
                CreateGripGlove(root.transform,"L",new Vector3(-.045f,-.069f,.039f),
                    new Vector3(.055f,.052f,.075f),Quaternion.Euler(13f,24f,-8f));
            if (!def.isMelee) root.AddComponent<ViewModelReloadRig>().Bind();
            return root;
        }

        /// <summary>
        /// Generates a smooth, continuous 3D curved Karambit claw blade mesh with beveled thickness and UVs for skins.
        /// </summary>
        private Mesh BuildKarambitBladeMesh()
        {
            const int segs = 12;
            Mesh mesh = new Mesh { name = "ProceduralKarambitBlade" };
            var verts = new System.Collections.Generic.List<Vector3>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var tris = new System.Collections.Generic.List<int>();

            // Swept arc from handle forward (+Z) then curving sharply downward (-Y) like a real Karambit claw
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float angle = t * 1.48f; // ~85 degree claw sweep
                float rOuter = 0.145f;
                float bladeWidth = Mathf.Lerp(0.036f, 0.002f, Mathf.Pow(t, 1.35f));
                float halfThick = Mathf.Lerp(0.0045f, 0.0008f, t);

                // Arc center is below the blade base so outer spine curves forward & down
                Vector3 spine = new Vector3(0f, -rOuter + Mathf.Cos(angle) * rOuter, Mathf.Sin(angle) * rOuter);
                Vector3 inward = new Vector3(0f, -Mathf.Cos(angle), -Mathf.Sin(angle));
                Vector3 edge = spine + inward * bladeWidth;

                // 4 verts per ring: spine-left, spine-right, edge-left (razor), edge-right (razor)
                verts.Add(spine + new Vector3(-halfThick, 0f, 0f));
                verts.Add(spine + new Vector3( halfThick, 0f, 0f));
                verts.Add(edge  + new Vector3(-halfThick * 0.25f, 0f, 0f));
                verts.Add(edge  + new Vector3( halfThick * 0.25f, 0f, 0f));

                uvs.Add(new Vector2(t, 1f));
                uvs.Add(new Vector2(t, 1f));
                uvs.Add(new Vector2(t, 0f));
                uvs.Add(new Vector2(t, 0f));
            }

            for (int i = 0; i < segs; i++)
            {
                int b = i * 4;
                int n = (i + 1) * 4;

                // Left face (spineL -> edgeL)
                tris.Add(b + 0); tris.Add(n + 0); tris.Add(n + 2);
                tris.Add(b + 0); tris.Add(n + 2); tris.Add(b + 2);

                // Right face (spineR -> edgeR)
                tris.Add(b + 1); tris.Add(n + 3); tris.Add(n + 1);
                tris.Add(b + 1); tris.Add(b + 3); tris.Add(n + 3);

                // Top spine (spineL -> spineR)
                tris.Add(b + 0); tris.Add(b + 1); tris.Add(n + 1);
                tris.Add(b + 0); tris.Add(n + 1); tris.Add(n + 0);

                // Inner razor edge (edgeL -> edgeR)
                tris.Add(b + 2); tris.Add(n + 2); tris.Add(n + 3);
                tris.Add(b + 2); tris.Add(n + 3); tris.Add(b + 3);
            }

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
