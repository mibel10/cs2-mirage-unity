using System.Collections.Generic;
using UnityEngine;
using CS2Prototype.Player;

namespace CS2Prototype.Audio
{
    public enum SoundType
    {
        GlockShot,
        DeagleShot,
        Ak47Shot,
        M4a4Shot,
        ScoutShot,
        AwpShot,
        // Extra weapon categories (additive; safe for future use)
        SmgShot,
        ShotgunShot,
        KnifeSlash,
        BotShot,
        HeadshotDink,
        BodyHit,
        DryFire,
        BulletWhiz,
        LowAmmoClick,
        Reload,
        BuySuccess,
        ScopeClick,
        Footstep,
        KillChime,
        BombBeep,
        BombExplode,
        BombDefuseStart,
        WeaponDropPickup,
        StepMetal,
        StepWood,
        StepSand,
        StepMud,
        WeaponDrop,
        WeaponPickup,
        WeaponEquip,
        ReloadSeat,
        ShotMechanism,
        ObservatoryWarning,
        ObservatoryDrive,
        TideWarning,
        TideSluice,
        PrismArm,
        PrismShift,
        TrainWarning,
        TrainRoll,
        UtilitySmoke,
        UtilityFlash,
        UtilityIgnite,
        LadderStep,
        LandStep,
        TensionPulse,
        TensionTick,
        TensionDrone,
        // Additive cues (kept at end to preserve existing numeric values)
        BuyError,
        MenuClick,
        BombPlant,
        BombDefuseTick,
        ReloadBolt,
        EquipLight,
        EquipHeavy,
        EmptyClick
    }

    public enum WeaponSoundCategory
    {
        Generic,
        Pistol,
        Rifle,
        Smg,
        Shotgun,
        Sniper,
        Awp,
        Knife
    }

    /// <summary>
    /// Generates and caches procedural AudioClips at runtime via AudioClip.Create.
    /// Zero external audio assets required.
    /// </summary>
    public enum FootstepPace { Run, Walk, Ladder, Landing }

    public class ProceduralAudio : MonoBehaviour
    {
        private const int SampleRate = 44100;
        private const int SpatialCapacity = 16;
        private const int LocalCapacity = 8;
        private const int MaxConcurrentLoudShots = 4; // prevents gunfire pileups from clipping/masking everything
        private const float LoudShotWindow = 0.11f;
        private const float MasterFxGain = 0.92f; // headroom for stacked procedural sources
        private readonly AudioSource[] _spatial = new AudioSource[SpatialCapacity];
        private readonly AudioSource[] _local = new AudioSource[LocalCapacity];
        private readonly AudioLowPassFilter[] _lowPass = new AudioLowPassFilter[SpatialCapacity];
        private readonly AudioReverbFilter[] _tails = new AudioReverbFilter[SpatialCapacity + LocalCapacity];
        private AudioListener _listener;
        private float _nextListenerProbe;
        private bool _listenerCovered;
        public static event System.Action<Vector3, float> LocalNoise;
        private int _nextVoice;
        private int _nextLocalVoice;
        private uint _stepSequence;
        private readonly Dictionary<SoundType, AudioClip> _clips = new Dictionary<SoundType, AudioClip>();
        private AudioSource _globalSource;
        internal MapSoundscape MapAmbience { private get; set; }
        internal UnityEngine.Audio.AudioMixerGroup EffectsMixer => _globalSource != null ? _globalSource.outputAudioMixerGroup : null;
        private readonly float[] _recentLoudShotTimes = new float[MaxConcurrentLoudShots];
        private float _nextDryFireAt;
        private float _nextUiAt;
        private int _loudShotCursor;
        private float _lastBombBeepAt;
        private float _bombBeepUrgency01;

        // Shared tension clips stay owned (and destroyed) here via _clips;
        // RoundTensionMusic only borrows them, like every other voice.
        internal AudioClip TensionPulseClip => GetClip(SoundType.TensionPulse);
        internal AudioClip TensionTickClip => GetClip(SoundType.TensionTick);
        internal AudioClip TensionDroneClip => GetClip(SoundType.TensionDrone);

        internal void DuckAmbienceForTension(float duck01) => MapAmbience?.SetExternalDuck(duck01);
        private readonly Dictionary<SoundType, AudioClip> _distantShots = new Dictionary<SoundType, AudioClip>();

        private void Awake()
        {
            _globalSource = GetComponent<AudioSource>();
            if (_globalSource == null)
            {
                _globalSource = gameObject.AddComponent<AudioSource>();
            }
            _globalSource.playOnAwake = false;
            _globalSource.spatialBlend = 0f;

            _local[0] = _globalSource;
            _tails[SpatialCapacity] = GetComponent<AudioReverbFilter>();
            if (_tails[SpatialCapacity] == null) _tails[SpatialCapacity] = gameObject.AddComponent<AudioReverbFilter>();
            _tails[SpatialCapacity].reverbPreset = AudioReverbPreset.Room;
            _tails[SpatialCapacity].enabled = false;
            // Tension music lives on this same object (GameManager carries both
            // in the built scene); ensure it exists without touching GameManager.
            var tension = GetComponent<RoundTensionMusic>();
            if (tension == null)
            {
                var existing = FindObjectsByType<RoundTensionMusic>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                if (existing.Length > 0) tension = existing[0];
            }
            if (tension == null) tension = gameObject.AddComponent<RoundTensionMusic>();
            tension.SetMixer(_globalSource.outputAudioMixerGroup);
            StartCoroutine(PrewarmClips());
        }

        private static readonly SoundType[] ClipTypes = (SoundType[])System.Enum.GetValues(typeof(SoundType));

        private System.Collections.IEnumerator PrewarmClips()
        {
            foreach (SoundType sound in ClipTypes)
            {
                yield return null;
                if (!_clips.ContainsKey(sound)) GetClip(sound);
                if (IsGunfire(sound))
                {
                    yield return null;
                    GetDistantShot(sound);
                }
            }
        }

        private AudioClip GetClip(SoundType type)
        {
            if (_clips.TryGetValue(type, out AudioClip existing)) return existing;
            AudioClip clip = type switch
            {
                // Pistols: short, snappy crack with less body than rifles.
                SoundType.GlockShot => CreateGunshotClip("SFX_Glock", 0.13f, 360f, 120f, 0.42f, 0.40f, 0.14f, 0.08f),
                SoundType.DeagleShot => CreateGunshotClip("SFX_Deagle", 0.30f, 165f, 40f, 0.90f, 0.68f, 0.30f, 0.22f),
                // Rifles: fuller body and longer pressure tail.
                SoundType.Ak47Shot => CreateGunshotClip("SFX_AK47", 0.24f, 145f, 42f, 0.82f, 0.60f, 0.34f, 0.20f),
                SoundType.M4a4Shot => CreateGunshotClip("SFX_M4A4", 0.18f, 235f, 72f, 0.62f, 0.52f, 0.22f, 0.14f),
                // Snipers: heavy crack + body.
                SoundType.ScoutShot => CreateGunshotClip("SFX_Scout", 0.36f, 185f, 44f, 0.86f, 0.68f, 0.26f, 0.24f),
                SoundType.AwpShot => CreateGunshotClip("SFX_AWP", 0.60f, 110f, 24f, 0.98f, 0.82f, 0.40f, 0.34f),
                // Additive categories.
                SoundType.SmgShot => CreateGunshotClip("SFX_SMG", 0.11f, 300f, 115f, 0.40f, 0.42f, 0.12f, 0.07f),
                SoundType.ShotgunShot => CreateShotgunClip("SFX_Shotgun"),
                SoundType.KnifeSlash => CreateToneClip("SFX_Knife", 0.11f, 720f, 180f, 0.28f, true),
                SoundType.BotShot => CreateGunshotClip("SFX_BotShot", 0.18f, 175f, 58f, 0.50f, 0.44f, 0.20f, 0.12f),
                SoundType.HeadshotDink => CreateDinkClip("SFX_HeadshotDink"),
                SoundType.BodyHit => CreateBodyHitClip("SFX_BodyHit"),
                SoundType.DryFire => CreateDryFireClip("SFX_DryFire"),
                SoundType.BulletWhiz => CreateToneClip("SFX_BulletWhiz", 0.10f, 2600f, 820f, 0.34f, true),
                SoundType.LowAmmoClick => CreateToneClip("SFX_LowAmmo", 0.035f, 1500f, 900f, 0.16f, true),
                SoundType.Reload => CreateReloadClip("SFX_Reload"),
                SoundType.BuySuccess => CreateUiChirpClip("SFX_Buy", 587.33f, 880f, 0.24f),
                SoundType.ScopeClick => CreateToneClip("SFX_Scope", 0.035f, 1300f, 900f, 0.16f, false),
                SoundType.Footstep => CreateStepClip("SFX_StepConcrete", .085f, 128f, .70f, .28f),
                SoundType.StepMetal => CreateStepClip("SFX_StepMetal", .11f, 620f, .58f, .62f),
                SoundType.StepWood => CreateStepClip("SFX_StepWood", .10f, 240f, .42f, .46f),
                SoundType.StepSand => CreateStepClip("SFX_StepSand", .13f, 78f, .30f, .10f),
                SoundType.StepMud => CreateStepClip("SFX_StepMud", .12f, 98f, .24f, .16f),
                SoundType.WeaponDrop => CreateStepClip("SFX_EquipmentDrop", .21f, 460f, .79f, .37f),
                SoundType.WeaponPickup => CreateStepClip("SFX_EquipmentPickup", .065f, 780f, .45f, .24f),
                SoundType.WeaponEquip => CreateEquipClip("SFX_EquipmentEquip", false),
                SoundType.ReloadSeat => CreateReloadSeatClip("SFX_ReloadSeat"),
                SoundType.KillChime => CreateToneClip("SFX_KillChime", 0.14f, 880f, 1320f, 0.22f, false),
                SoundType.UtilitySmoke => CreateStepClip("SFX_UtilitySmoke", .24f, 92f, .88f, .15f),
                SoundType.UtilityFlash => CreateToneClip("SFX_UtilityFlash", .085f, 2650f, 1450f, .23f, false),
                SoundType.UtilityIgnite => CreateStepClip("SFX_UtilityIgnite", .15f, 82f, .94f, .13f),
                SoundType.LadderStep => CreateStepClip("SFX_StepLadder", .10f, 760f, .52f, .56f),
                SoundType.LandStep => CreateStepClip("SFX_StepLanding", .16f, 74f, .72f, .30f),
                SoundType.BombBeep => CreateBombBeepClip("SFX_BombBeep"),
                SoundType.BombExplode => CreateExplosionClip("SFX_BombExplode"),
                SoundType.BombDefuseStart => CreateDefuseStartClip("SFX_DefuseStart"),
                SoundType.ShotMechanism => CreateMechanismClip("SFX_MechanicalShot"),
                SoundType.ObservatoryWarning => CreateArenaClip("SFX_ObservatoryWarning", .44f, 660f, .58f, .12f, 2),
                SoundType.ObservatoryDrive => CreateArenaClip("SFX_ObservatoryDrive", .73f, 91f, .24f, .46f, 1),
                SoundType.TideWarning => CreateArenaClip("SFX_TideWarning", .89f, 355f, 1.64f, .07f, 1),
                SoundType.TideSluice => CreateArenaClip("SFX_TideSluice", 1.06f, 61f, .70f, .82f, 1),
                SoundType.PrismArm => CreateArenaClip("SFX_PrismArm", .47f, 850f, 1.63f, .03f, 3),
                SoundType.PrismShift => CreateArenaClip("SFX_PrismShift", .68f, 265f, .51f, .27f, 2),
                SoundType.TrainWarning => CreateArenaClip("SFX_TrainBell", .82f, 980f, .98f, .05f, 2),
                SoundType.TrainRoll => CreateArenaClip("SFX_TrainRoll", 1.34f, 78f, 1.40f, .72f, 4),
                SoundType.WeaponDropPickup => CreateToneClip("SFX_DropPickup", 0.08f, 340f, 460f, 0.22f, true),
                SoundType.TensionPulse => CreateTensionClip("SFX_TensionPulse", .24f, 68f, 42f, .25f, .9f, .18f),
                SoundType.TensionTick => CreateTensionClip("SFX_TensionTick", .12f, 980f, 700f, .45f, .38f, .06f),
                SoundType.TensionDrone => CreateTensionDroneClip("SFX_TensionDrone"),
                SoundType.BuyError => CreateUiErrorClip("SFX_BuyError"),
                SoundType.MenuClick => CreateUiClickClip("SFX_MenuClick"),
                SoundType.BombPlant => CreateBombPlantClip("SFX_BombPlant"),
                SoundType.BombDefuseTick => CreateDefuseTickClip("SFX_DefuseTick"),
                SoundType.ReloadBolt => CreateBoltClip("SFX_ReloadBolt"),
                SoundType.EquipLight => CreateEquipClip("SFX_EquipLight", false),
                SoundType.EquipHeavy => CreateEquipClip("SFX_EquipHeavy", true),
                SoundType.EmptyClick => CreateEmptyClickClip("SFX_EmptyClick"),
                _ => null
            };
            if (clip != null) _clips[type] = clip;
            return clip;
        }

        public void PlaySound(SoundType type, float volume = 1f, float pitch = 1f)
        {
            if (!CanPlay(volume)) return;
            RefreshListener();
            if (_listener != null && IsGunfire(type))
                LocalNoise?.Invoke(_listener.transform.position, IsAwpLike(type) ? 38f : 30f);
            PlayVoice(type, Vector3.zero, volume, false, FootstepPace.Run, pitch);
            // The short hand/receiver detail exists only at the local first-person camera.
            if (IsGunfire(type) && type != SoundType.BotShot)
                PlayVoice(SoundType.ShotMechanism, Vector3.zero, volume * (IsAwpLike(type) ? .16f : .20f), false);
        }

        private static bool IsAwpLike(SoundType type) => type == SoundType.AwpShot || type == SoundType.ScoutShot || type == SoundType.ShotgunShot;

        public void PlayFootstep(SurfaceType surface, Vector3 position, float volume, bool local = false,
            FootstepPace pace = FootstepPace.Run)
        {
            PlayFootstep(surface, position, volume, local, pace, -1f);
        }

        /// <summary>
        /// Footstep with optional movement speed (units/sec) for extra variation/quieting.
        /// Speed &lt; 0 keeps legacy behavior.
        /// </summary>
        public void PlayFootstep(SurfaceType surface, Vector3 position, float volume, bool local, FootstepPace pace, float movementSpeed)
        {
            if (!isActiveAndEnabled || !float.IsFinite(volume) || volume <= 0f) return;
            if (AudioListener.pause) return;
            bool silentWalk = pace == FootstepPace.Walk;
            if (silentWalk && !local) return;

            // Quieter when walking; speed also modulates run loudness when provided.
            float gaitGain = silentWalk ? .22f : 1f;
            float speed01 = movementSpeed >= 0f ? Mathf.Clamp01(movementSpeed / 7.0f) : (silentWalk ? 0.30f : 0.85f);
            if (!silentWalk && movementSpeed >= 0f)
                gaitGain *= Mathf.Lerp(0.62f, 1.0f, speed01);
            else if (silentWalk && movementSpeed >= 0f)
                gaitGain *= Mathf.Lerp(0.70f, 1.0f, Mathf.Clamp01(movementSpeed / 3.2f));

            surface = ResolveSurface(surface, position);
            float surfaceLoudness = surface switch
            {
                SurfaceType.Metal => 1.06f,
                SurfaceType.Wood => 0.96f,
                SurfaceType.Sand => 0.78f,
                SurfaceType.Mud => 0.82f,
                SurfaceType.Oil => 0.84f,
                _ => 1.0f
            };
            float noiseBase = Mathf.Clamp01(volume * gaitGain * surfaceLoudness);

            SoundType clip = pace == FootstepPace.Ladder ? SoundType.LadderStep :
                pace == FootstepPace.Landing ? SoundType.LandStep : surface switch
            {
                SurfaceType.Metal => SoundType.StepMetal,
                SurfaceType.Wood => SoundType.StepWood,
                SurfaceType.Sand => SoundType.StepSand,
                SurfaceType.Mud or SurfaceType.Oil => SoundType.StepMud,
                _ => SoundType.Footstep
            };
            float finalVolume = volume * gaitGain;
            // Extra surface attenuation: soft surfaces read quieter than concrete/metal.
            if (pace == FootstepPace.Run || pace == FootstepPace.Walk)
            {
                finalVolume *= surface switch
                {
                    SurfaceType.Sand => 0.82f,
                    SurfaceType.Mud => 0.86f,
                    SurfaceType.Oil => 0.88f,
                    SurfaceType.Wood => 0.94f,
                    SurfaceType.Metal => 1.02f,
                    _ => 1.0f
                };
            }
            if (!CanPlay(finalVolume)) return;
            if (local && !silentWalk)
                LocalNoise?.Invoke(position + Vector3.up * .75f, noiseBase * 20f);
            else if (local && silentWalk)
                LocalNoise?.Invoke(position + Vector3.up * .75f, noiseBase * 3.5f);
            RefreshListener();

            // Pitch follows pace+speed slightly so slow walk feels softer than a run.
            float pitch = pace switch
            {
                FootstepPace.Walk => Mathf.Lerp(0.86f, 0.97f, speed01),
                FootstepPace.Landing => Mathf.Lerp(0.84f, 0.94f, speed01),
                FootstepPace.Ladder => Mathf.Lerp(0.94f, 1.06f, speed01),
                _ => Mathf.Lerp(0.95f, 1.09f, speed01)
            };

            // Landing is heavier/lower than a normal step.
            if (pace == FootstepPace.Landing)
            {
                finalVolume *= Mathf.Lerp(1.08f, 1.30f, speed01);
                pitch *= 0.96f;
            }

            PlayVoice(clip, position + Vector3.up * .25f, finalVolume, !local, pace, pitch);
        }

        /// <summary>Additive convenience for explicit land/jump-land calls.</summary>
        public void PlayLand(Vector3 position, float impactSpeed, bool local = false, SurfaceType surface = SurfaceType.Concrete)
        {
            float volume = Mathf.Clamp01(Mathf.InverseLerp(1.5f, 9f, impactSpeed));
            if (volume <= 0f) return;
            PlayFootstep(surface, position, Mathf.Lerp(0.45f, 1.0f, volume), local, FootstepPace.Landing, impactSpeed);
        }

        internal static SurfaceType ClassifySurface(string name, SurfaceType fallback)
        {
            if (string.IsNullOrEmpty(name)) return fallback;
            if (Has(name, "metal") || Has(name, "steel") || Has(name, "grate")) return SurfaceType.Metal;
            if (Has(name, "wood") || Has(name, "plank") || Has(name, "crate")) return SurfaceType.Wood;
            if (Has(name, "sand") || Has(name, "dirt") || Has(name, "gravel")) return SurfaceType.Sand;
            if (Has(name, "oil")) return SurfaceType.Oil;
            if (Has(name, "mud")) return SurfaceType.Mud;
            return fallback;
        }

        private static bool Has(string value, string marker) =>
            value.IndexOf(marker, System.StringComparison.OrdinalIgnoreCase) >= 0;

        private static SurfaceType ResolveSurface(SurfaceType fallback, Vector3 position)
        {
            if (fallback != SurfaceType.Concrete) return fallback;
            if (!Physics.Raycast(position + Vector3.up * .15f, Vector3.down, out var floor, .75f,
                    ~0, QueryTriggerInteraction.Ignore)) return fallback;
            var renderer = floor.collider.GetComponent<Renderer>();
            var material = renderer != null ? renderer.sharedMaterial : null;
            return ClassifySurface(material != null ? material.name : null,
                ClassifySurface(floor.collider.name, fallback));
        }

        public void PlaySoundAtPoint(SoundType type, Vector3 position, float volume = 0.7f)
        {
            if (!CanPlay(volume)) return;
            RefreshListener();
            PlayVoice(type, position, volume, true);
        }

        private bool CanPlay(float volume) =>
            isActiveAndEnabled && !AudioListener.pause && float.IsFinite(volume) && volume > 0;

        // Per-sound gain keeps procedural clips from clipping when layered.
        private static float SoundGain(SoundType type)
        {
            if (IsGunfire(type)) return type switch
            {
                SoundType.AwpShot => 0.90f,
                SoundType.ScoutShot => 0.86f,
                SoundType.ShotgunShot => 0.88f,
                SoundType.DeagleShot => 0.86f,
                SoundType.Ak47Shot => 0.84f,
                SoundType.M4a4Shot => 0.80f,
                SoundType.SmgShot => 0.74f,
                SoundType.GlockShot => 0.72f,
                SoundType.BotShot => 0.72f,
                _ => 0.80f
            };

            return type switch
            {
                SoundType.BombExplode => 0.95f,
                SoundType.BombBeep => 0.72f,
                SoundType.BombPlant => 0.78f,
                SoundType.BombDefuseStart => 0.62f,
                SoundType.BombDefuseTick => 0.45f,
                SoundType.Reload => 0.62f,
                SoundType.ReloadSeat => 0.58f,
                SoundType.ReloadBolt => 0.56f,
                SoundType.WeaponEquip => 0.56f,
                SoundType.EquipLight => 0.48f,
                SoundType.EquipHeavy => 0.58f,
                SoundType.WeaponPickup => 0.50f,
                SoundType.WeaponDrop => 0.62f,
                SoundType.WeaponDropPickup => 0.52f,
                SoundType.DryFire => 0.42f,
                SoundType.EmptyClick => 0.40f,
                SoundType.LowAmmoClick => 0.34f,
                SoundType.ScopeClick => 0.34f,
                SoundType.ShotMechanism => 0.38f,
                SoundType.HeadshotDink => 0.60f,
                SoundType.BodyHit => 0.58f,
                SoundType.BulletWhiz => 0.52f,
                SoundType.KillChime => 0.48f,
                SoundType.BuySuccess => 0.52f,
                SoundType.BuyError => 0.48f,
                SoundType.MenuClick => 0.38f,
                SoundType.Footstep => 0.62f,
                SoundType.StepMetal => 0.60f,
                SoundType.StepWood => 0.58f,
                SoundType.StepSand => 0.52f,
                SoundType.StepMud => 0.54f,
                SoundType.LadderStep => 0.56f,
                SoundType.LandStep => 0.72f,
                SoundType.UtilitySmoke => 0.70f,
                SoundType.UtilityFlash => 0.55f,
                SoundType.UtilityIgnite => 0.60f,
                SoundType.TensionPulse => 0.55f,
                SoundType.TensionTick => 0.45f,
                SoundType.TensionDrone => 0.40f,
                _ => 0.60f
            };
        }

        private void RefreshListener()
        {
            if (Time.unscaledTime < _nextListenerProbe) return;
            _nextListenerProbe = Time.unscaledTime + .25f;
            if (_listener == null || !_listener.isActiveAndEnabled)
                _listener = FindFirstObjectByType<AudioListener>();
            _listenerCovered = _listener != null && _listener.isActiveAndEnabled &&
                Physics.Raycast(_listener.transform.position, Vector3.up, 9f, ~0, QueryTriggerInteraction.Ignore);
        }

        private void PlayVoice(SoundType type, Vector3 position, float volume, bool spatial,
            FootstepPace pace = FootstepPace.Run, float pitchOverride = 1f)
        {
            var voices = spatial ? _spatial : _local;
            int next = spatial ? _nextVoice : _nextLocalVoice;
            int priority = SpatialPriority(type);
            int slot = -1, candidate = -1, weakest = -1;
            for (int i = 0; i < voices.Length; i++)
            {
                int index = (next + i) % voices.Length;
                var source = voices[index];
                if (source == null || !source.isPlaying) { slot = index; break; }
                if (source.priority > weakest) { weakest = source.priority; candidate = index; }
            }
            if (slot < 0)
            {
                if (candidate < 0 || priority > weakest) return;
                slot = candidate;
            }
            bool gunshot = IsGunfire(type);
            float sourceDistance = spatial && _listener != null
                ? Vector3.Distance(position, _listener.transform.position) : 0f;

            // Mix guard: cap concurrent loud shots so stacked firefights don't clip/erase everything.
            if (gunshot)
            {
                float now = Time.unscaledTime;
                int activeLoud = 0;
                int oldest = 0;
                float oldestTime = float.MaxValue;
                for (int i = 0; i < _recentLoudShotTimes.Length; i++)
                {
                    if (now - _recentLoudShotTimes[i] <= LoudShotWindow) activeLoud++;
                    if (_recentLoudShotTimes[i] < oldestTime) { oldestTime = _recentLoudShotTimes[i]; oldest = i; }
                }
                if (activeLoud >= MaxConcurrentLoudShots)
                {
                    // Keep important local/near shots audible but tuck them under the mix instead of hard-dropping.
                    if (spatial && sourceDistance > 10f) return;
                    volume *= 0.72f;
                }
                _recentLoudShotTimes[oldest] = now;
                _loudShotCursor = (oldest + 1) % _recentLoudShotTimes.Length;
            }

            AudioClip clip = spatial && gunshot && sourceDistance >= 18f
                ? GetDistantShot(type) : GetClip(type);
            if (clip == null) return;

            int filter = spatial ? slot : SpatialCapacity + slot;
            AudioSource voice = voices[slot];
            if (voice == null)
            {
                var speaker = new GameObject(spatial ? "Mirage spatial voice" : "Mirage local voice");
                speaker.transform.SetParent(transform, false);
                voice = speaker.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = spatial ? 1f : 0f;
                voice.dopplerLevel = 0f;
                voice.rolloffMode = AudioRolloffMode.Logarithmic;
                voice.minDistance = 1.6f;
                voice.maxDistance = 60f;
                voice.spread = 35f;
                if (_globalSource != null) voice.outputAudioMixerGroup = _globalSource.outputAudioMixerGroup;
                if (spatial) _lowPass[slot] = speaker.AddComponent<AudioLowPassFilter>();
                var reverb = speaker.AddComponent<AudioReverbFilter>();
                reverb.reverbPreset = AudioReverbPreset.Room;
                _tails[filter] = reverb;
                voices[slot] = voice;
            }

            if (spatial) _nextVoice = (slot + 1) % voices.Length;
            else _nextLocalVoice = (slot + 1) % voices.Length;
            voice.Stop();
            bool occluded = false;
            float distanceToListener = sourceDistance;
            if (spatial)
            {
                voice.transform.position = position;
                ConfigureSpatialVoice(voice, type, sourceDistance);
                var low = _lowPass[slot];
                Vector3 toSource = _listener != null ? position - _listener.transform.position : Vector3.zero;
                distanceToListener = toSource.magnitude;
                occluded = distanceToListener > 1.25f && _listener != null &&
                    Physics.Raycast(_listener.transform.position, toSource / distanceToListener,
                        distanceToListener - .45f, ~0, QueryTriggerInteraction.Ignore);

                // Air absorption (distance) + occlusion = "reverb/filter feel" without extra assets.
                float dist01 = Mathf.InverseLerp(4f, 55f, distanceToListener);
                float airCutoff = Mathf.Lerp(22000f, 1700f, dist01 * dist01);
                if (gunshot)
                {
                    // Gunshots keep some punch but lose crack at range.
                    airCutoff = Mathf.Lerp(22000f, 1400f, Mathf.InverseLerp(6f, 50f, distanceToListener));
                    volume *= Mathf.Lerp(1f, 0.78f, Mathf.InverseLerp(14f, 60f, distanceToListener));
                }
                else if (IsStep(type))
                {
                    airCutoff = Mathf.Lerp(18000f, 2200f, Mathf.InverseLerp(2f, 20f, distanceToListener));
                    volume *= Mathf.Lerp(1f, 0.70f, Mathf.InverseLerp(6f, 22f, distanceToListener));
                }
                else if (type == SoundType.BulletWhiz)
                {
                    airCutoff = Mathf.Lerp(16000f, 5200f, dist01);
                }

                if (occluded)
                {
                    float occCutoff = Mathf.Abs(toSource.y) >= 2.9f ? 900f : 2200f;
                    // Multi-floor / behind-wall occlusion: darker and quieter.
                    low.enabled = true;
                    low.cutoffFrequency = Mathf.Min(airCutoff, occCutoff);
                    float occAtten = gunshot ? 0.46f : (IsStep(type) ? 0.42f : 0.56f);
                    // Extra vertical separation dampens a bit more (floor-to-floor feel).
                    if (Mathf.Abs(toSource.y) >= 2.9f) occAtten *= 0.88f;
                    volume *= occAtten;
                }
                else
                {
                    low.enabled = airCutoff < 19500f;
                    if (low.enabled) low.cutoffFrequency = airCutoff;
                }
            }
            var tail = _tails[filter];
            if (tail != null)
            {
                bool indoor = _listenerCovered;
                bool tailWorthy = spatial || IsGunfire(type) || type == SoundType.BombExplode || type == SoundType.BombPlant;
                tail.enabled = tailWorthy && (indoor || (spatial && (occluded || distanceToListener > 18f)));
                if (tail.enabled)
                {
                    // Subtle "space" cue: covered/occluded spaces feel wetter.
                    if (occluded && indoor) tail.reverbPreset = AudioReverbPreset.StoneCorridor;
                    else if (occluded) tail.reverbPreset = AudioReverbPreset.Room;
                    else if (indoor) tail.reverbPreset = AudioReverbPreset.Quarry;
                    else tail.reverbPreset = AudioReverbPreset.Plain;
                    tail.dryLevel = 0f;
                    tail.room = indoor ? -850f : -1200f;
                    tail.reverbLevel = indoor ? -450f : -900f;
                    tail.decayTime = indoor ? 1.2f : 0.7f;
                }
            }
            voice.clip = clip;
            float pitch = Mathf.Clamp(pitchOverride, 0.5f, 2f);
            if (type == SoundType.BombBeep)
            {
                // Infer urgency from beep cadence (PlantedBomb beeps faster near detonation).
                float now = Time.unscaledTime;
                float dt = now - _lastBombBeepAt;
                if (_lastBombBeepAt > 0f && dt < 4f)
                {
                    float urgencyFromCadence = 1f - Mathf.Clamp01((dt - 0.18f) / 1.2f);
                    _bombBeepUrgency01 = Mathf.Clamp01(Mathf.Lerp(_bombBeepUrgency01, urgencyFromCadence, 0.45f));
                }
                else
                {
                    _bombBeepUrgency01 = 0f;
                }
                _lastBombBeepAt = now;
                // Only auto-apply when caller didn't specify a custom pitch.
                if (Mathf.Approximately(pitchOverride, 1f))
                    pitch = Mathf.Lerp(0.94f, 1.38f, _bombBeepUrgency01);
                volume *= Mathf.Lerp(0.90f, 1.0f, _bombBeepUrgency01);
                priority = 18;
            }
            if (IsStep(type))
            {
                // Narrow timbre variations preserve material and distance cues.
                // Do not advance Unity's global random stream from audio playback.
                uint step = unchecked(++_stepSequence * 1664525u + 1013904223u);
                float t = (step >> 16 & 255u) / 255f;
                float center = pace == FootstepPace.Landing ? .90f : pace == FootstepPace.Walk ? .96f : 1f;
                // More variation by surface/speed while staying believable.
                float spread = pace == FootstepPace.Walk ? .040f : pace == FootstepPace.Landing ? .030f : .068f;
                pitch = Mathf.Clamp(pitch * (center + (t - .5f) * spread), 0.72f, 1.35f);
                volume *= Mathf.Lerp(.93f, 1.07f, (step >> 24) / 255f);
                if (pace == FootstepPace.Walk) volume *= 0.78f; // walking should be meaningfully quieter
            }
            else if (gunshot)
            {
                // Slight per-shot variation avoids machine-gun sameness without changing weapon identity.
                uint n = unchecked(++_stepSequence * 1664525u + 1013904223u);
                float t = (n >> 16 & 255u) / 255f;
                pitch = Mathf.Clamp(pitch * Mathf.Lerp(0.985f, 1.015f, t), 0.7f, 1.5f);
            }
            voice.pitch = pitch;
            float finalVolume = Mathf.Clamp01(volume * SoundGain(type) * MasterFxGain);
            voice.volume = finalVolume;
            voice.priority = priority;
            if (MapAmbience != null && (IsStep(type) && pace != FootstepPace.Walk && sourceDistance <= 28f ||
                priority == 20 || priority == 35 || gunshot))
                MapAmbience.DuckForCue();

            // Prevent gunshot pileups from clipping the whole mix: briefly duck quieter active voices.
            if (gunshot)
            {
                float duck = spatial ? 0.84f : 0.74f;
                DuckActiveVoices(voice, duck);
            }
            // Loud one-shots (explosions) also need a little sidechain room.
            else if (type == SoundType.BombExplode)
            {
                DuckActiveVoices(voice, 0.68f);
            }
            voice.Play();
        }

        private void DuckActiveVoices(AudioSource except, float factor)
        {
            for (int i = 0; i < _spatial.Length; i++)
            {
                var s = _spatial[i];
                if (s == null || s == except || !s.isPlaying) continue;
                if (s.priority >= 120) s.volume = Mathf.Max(0.12f, s.volume * factor); // duck foley/less-critical layers, keep alarms/bomb
            }
            for (int i = 0; i < _local.Length; i++)
            {
                var s = _local[i];
                if (s == null || s == except || !s.isPlaying) continue;
                if (s.priority >= 120) s.volume = Mathf.Max(0.12f, s.volume * factor);
            }
        }

        private static void ConfigureSpatialVoice(AudioSource voice, SoundType type, float distance)
        {
            // Per-category attenuation model: loud shots carry far, foley stays local.
            if (IsGunfire(type))
            {
                var cat = CategoryFor(type);
                voice.minDistance = cat == WeaponSoundCategory.Pistol ? 1.8f : cat == WeaponSoundCategory.Smg ? 1.9f : 2.2f;
                voice.maxDistance = cat switch
                {
                    WeaponSoundCategory.Awp => 95f,
                    WeaponSoundCategory.Sniper => 85f,
                    WeaponSoundCategory.Shotgun => 70f,
                    WeaponSoundCategory.Rifle => 78f,
                    WeaponSoundCategory.Smg => 68f,
                    WeaponSoundCategory.Pistol => 58f,
                    _ => 65f
                };
                // Near = tighter/punchier; far = wider environmental tail.
                voice.spread = Mathf.Lerp(18f, 58f, Mathf.InverseLerp(8f, 40f, distance));
                voice.rolloffMode = AudioRolloffMode.Logarithmic;
            }
            else if (IsStep(type))
            {
                // Material affects perceived carry: metal/wood read farther than sand/mud.
                float matCarry = type switch
                {
                    SoundType.StepMetal => 24f,
                    SoundType.StepWood => 22f,
                    SoundType.LadderStep => 20f,
                    SoundType.LandStep => 26f,
                    SoundType.StepSand => 14f,
                    SoundType.StepMud => 15f,
                    _ => 20f
                };
                voice.minDistance = 1.0f;
                voice.maxDistance = matCarry;
                voice.spread = 16f;
                voice.rolloffMode = AudioRolloffMode.Logarithmic;
            }
            else if (type is SoundType.BombExplode)
            {
                voice.minDistance = 3.0f;
                voice.maxDistance = 140f;
                voice.spread = 35f;
            }
            else if (type is SoundType.BombBeep or SoundType.BombDefuseStart or SoundType.BombDefuseTick or SoundType.BombPlant)
            {
                voice.minDistance = 1.2f;
                voice.maxDistance = type == SoundType.BombBeep ? 34f : 24f;
                voice.spread = 10f;
            }
            else if (type is SoundType.BulletWhiz)
            {
                voice.minDistance = 0.8f;
                voice.maxDistance = 18f;
                voice.spread = 70f;
            }
            else if (type is SoundType.WeaponDrop or SoundType.WeaponPickup or SoundType.WeaponDropPickup or SoundType.Reload or SoundType.ReloadSeat or SoundType.ReloadBolt or SoundType.WeaponEquip or SoundType.EquipLight or SoundType.EquipHeavy)
            {
                voice.minDistance = 1.0f;
                voice.maxDistance = 20f;
                voice.spread = 12f;
            }
            else if (type is SoundType.HeadshotDink or SoundType.BodyHit or SoundType.KillChime)
            {
                // Confirmation cues: mostly local but still spatializable if called at point.
                voice.minDistance = 1.5f;
                voice.maxDistance = 18f;
                voice.spread = 8f;
            }
            else if (type is SoundType.UtilitySmoke or SoundType.UtilityFlash or SoundType.UtilityIgnite)
            {
                voice.minDistance = 1.6f;
                voice.maxDistance = 55f;
                voice.spread = 35f;
            }
            else
            {
                voice.minDistance = 1.4f;
                voice.maxDistance = 45f;
                voice.spread = 25f;
            }
        }

        private static bool IsGunfire(SoundType type) => type == SoundType.BotShot ||
            ((int)type >= (int)SoundType.GlockShot && (int)type <= (int)SoundType.AwpShot) ||
            type == SoundType.SmgShot || type == SoundType.ShotgunShot;

        private static bool IsStep(SoundType type) =>
            type is SoundType.Footstep or SoundType.StepMetal or SoundType.StepWood or SoundType.StepSand or SoundType.StepMud
                or SoundType.LadderStep or SoundType.LandStep;

        internal static int SpatialPriority(SoundType type) => type switch
        {
            SoundType.BombBeep or SoundType.BombExplode or SoundType.BombDefuseStart or SoundType.BombPlant => 20,
            SoundType.ObservatoryWarning or SoundType.TideWarning or SoundType.TrainWarning or SoundType.PrismArm => 35,
            SoundType.ObservatoryDrive or SoundType.TideSluice or SoundType.TrainRoll or SoundType.PrismShift => 80,
            SoundType.ShotMechanism or SoundType.ReloadBolt => 135,
            SoundType.Footstep or SoundType.StepMetal or SoundType.StepWood or SoundType.StepSand or SoundType.StepMud
                or SoundType.LadderStep or SoundType.LandStep => 40,
            SoundType.Reload or SoundType.ReloadSeat or SoundType.WeaponEquip or SoundType.WeaponPickup or SoundType.WeaponDrop
                or SoundType.EquipLight or SoundType.EquipHeavy => 90,
            SoundType.BuyError or SoundType.MenuClick or SoundType.EmptyClick or SoundType.DryFire or SoundType.LowAmmoClick => 110,
            // Tension layers are music voices owned by RoundTensionMusic; priority
            // only matters through PlaySound fallback, below gameplay cues.
            SoundType.TensionPulse or SoundType.TensionTick or SoundType.TensionDrone => 115,
            _ => 125
        };

        public static WeaponSoundCategory CategoryFor(SoundType type) => type switch
        {
            SoundType.GlockShot or SoundType.DeagleShot => WeaponSoundCategory.Pistol,
            SoundType.Ak47Shot or SoundType.M4a4Shot => WeaponSoundCategory.Rifle,
            SoundType.SmgShot => WeaponSoundCategory.Smg,
            SoundType.ShotgunShot => WeaponSoundCategory.Shotgun,
            SoundType.ScoutShot => WeaponSoundCategory.Sniper,
            SoundType.AwpShot => WeaponSoundCategory.Awp,
            SoundType.KnifeSlash => WeaponSoundCategory.Knife,
            SoundType.BotShot => WeaponSoundCategory.Rifle,
            _ => WeaponSoundCategory.Generic
        };

        public static SoundType WeaponShotForCategory(WeaponSoundCategory category) => category switch
        {
            WeaponSoundCategory.Pistol => SoundType.GlockShot,
            WeaponSoundCategory.Rifle => SoundType.Ak47Shot,
            WeaponSoundCategory.Smg => SoundType.SmgShot,
            WeaponSoundCategory.Shotgun => SoundType.ShotgunShot,
            WeaponSoundCategory.Sniper => SoundType.ScoutShot,
            WeaponSoundCategory.Awp => SoundType.AwpShot,
            WeaponSoundCategory.Knife => SoundType.KnifeSlash,
            _ => SoundType.BotShot
        };

        public void PlayWeaponShot(WeaponSoundCategory category, float volume = 1f, Vector3? worldPosition = null)
        {
            var type = WeaponShotForCategory(category);
            float categoryVolume = volume * category switch
            {
                WeaponSoundCategory.Pistol => 0.96f,
                WeaponSoundCategory.Smg => 0.92f,
                WeaponSoundCategory.Rifle => 1.0f,
                WeaponSoundCategory.Shotgun => 1.04f,
                WeaponSoundCategory.Sniper => 1.02f,
                WeaponSoundCategory.Awp => 1.08f,
                WeaponSoundCategory.Knife => 0.72f,
                _ => 0.95f
            };
            float basePitch = category switch
            {
                WeaponSoundCategory.Pistol => 1.02f,
                WeaponSoundCategory.Smg => 1.04f,
                WeaponSoundCategory.Rifle => 0.99f,
                WeaponSoundCategory.Shotgun => 0.96f,
                WeaponSoundCategory.Sniper => 0.97f,
                WeaponSoundCategory.Awp => 0.94f,
                WeaponSoundCategory.Knife => 1.0f,
                _ => 1.0f
            };
            // Tiny deterministic per-shot variation prevents machine-gun sameness.
            uint n = unchecked(++_stepSequence * 1664525u + 1013904223u);
            float t = (n >> 16 & 255u) / 255f;
            float pitch = Mathf.Clamp(basePitch * Mathf.Lerp(0.985f, 1.018f, t), 0.75f, 1.4f);
            float microGain = Mathf.Lerp(0.97f, 1.03f, (n >> 24) / 255f);
            categoryVolume *= microGain;

            if (worldPosition.HasValue)
            {
                if (!CanPlay(categoryVolume)) return;
                RefreshListener();
                PlayVoice(type, worldPosition.Value, categoryVolume, true, FootstepPace.Run, pitch);
                // Distant/third-person shots get a subtle mech layer only when close enough to matter.
                if (IsGunfire(type) && type != SoundType.BotShot && _listener != null)
                {
                    float d = Vector3.Distance(_listener.transform.position, worldPosition.Value);
                    if (d < 18f)
                        PlayVoice(SoundType.ShotMechanism, worldPosition.Value, categoryVolume * (IsAwpLike(type) ? 0.08f : 0.10f) * Mathf.Lerp(1f, 0.2f, d / 18f), true, FootstepPace.Run, 1f);
                }
            }
            else
            {
                if (!CanPlay(categoryVolume)) return;
                RefreshListener();
                if (_listener != null && IsGunfire(type))
                    LocalNoise?.Invoke(_listener.transform.position, IsAwpLike(type) ? 38f : 30f);
                PlayVoice(type, Vector3.zero, categoryVolume, false, FootstepPace.Run, pitch);
                if (IsGunfire(type) && type != SoundType.BotShot)
                    PlayVoice(SoundType.ShotMechanism, Vector3.zero, categoryVolume * (IsAwpLike(type) ? .15f : .18f), false, FootstepPace.Run, Mathf.Lerp(0.98f, 1.02f, t));
                // Heavy categories get a subtle local low-body confirmation (kept quiet to avoid clipping).
                if (category is WeaponSoundCategory.Awp or WeaponSoundCategory.Shotgun)
                    PlayVoice(SoundType.LandStep, Vector3.zero, categoryVolume * 0.06f, false, FootstepPace.Run, 0.72f);
            }
        }

        public void PlayReloadForCategory(WeaponSoundCategory category, float volume = 0.65f)
        {
            PlaySound(SoundType.Reload, volume);
            // Category-flavored tail: heavier bolt on rifles/AWP/shotgun, lighter on pistols/SMGs.
            float boltVolume = category switch
            {
                WeaponSoundCategory.Awp or WeaponSoundCategory.Sniper => volume * 0.72f,
                WeaponSoundCategory.Shotgun => volume * 0.68f,
                WeaponSoundCategory.Rifle => volume * 0.58f,
                WeaponSoundCategory.Smg => volume * 0.48f,
                WeaponSoundCategory.Pistol => volume * 0.42f,
                _ => volume * 0.50f
            };
            PlaySound(SoundType.ReloadBolt, boltVolume);
        }

        public void PlayEquipForCategory(WeaponSoundCategory category, float volume = 0.5f)
        {
            SoundType type = category switch
            {
                WeaponSoundCategory.Awp or WeaponSoundCategory.Sniper or WeaponSoundCategory.Shotgun or WeaponSoundCategory.Rifle => SoundType.EquipHeavy,
                WeaponSoundCategory.Pistol or WeaponSoundCategory.Smg or WeaponSoundCategory.Knife => SoundType.EquipLight,
                _ => SoundType.WeaponEquip
            };
            PlaySound(type, volume);
        }

        public void PlayEmptyClick(float volume = 0.6f)
        {
            if (Time.unscaledTime < _nextDryFireAt) return;
            _nextDryFireAt = Time.unscaledTime + 0.08f; // avoids click spam when holding trigger
            PlaySound(SoundType.EmptyClick, volume);
        }

        public void PlayUiCue(SoundType type, float volume = 0.7f)
        {
            // Small UI rate limit to avoid harsh stacking when scrolling/clicking fast.
            if (Time.unscaledTime < _nextUiAt) return;
            _nextUiAt = Time.unscaledTime + 0.03f;
            // Route common UI intents to distinct cues so callers using generic types still feel crisp.
            SoundType resolved = type switch
            {
                SoundType.ScopeClick => SoundType.MenuClick,
                _ => type
            };
            PlaySound(resolved, volume);
        }

        /// <summary>Additive UI helper: explicit success/error/click cues.</summary>
        public void PlayUiConfirm(bool success, float volume = 0.7f)
        {
            PlayUiCue(success ? SoundType.BuySuccess : SoundType.BuyError, volume);
        }

        /// <summary>
        /// Layered hit confirmation. Keeps existing BodyHit/HeadshotDink usable on their own,
        /// but gives a meatier/clearer read when called directly.
        /// </summary>
        public void PlayHitConfirmation(bool headshot, bool localPlayerSource = true, float volume = 1f)
        {
            if (!CanPlay(volume)) return;
            RefreshListener();
            if (headshot)
            {
                PlayVoice(SoundType.HeadshotDink, Vector3.zero, volume * 0.95f, false, FootstepPace.Run, 1f);
                // Subtle low thump under the dink for "weight" without clipping.
                PlayVoice(SoundType.BodyHit, Vector3.zero, volume * 0.28f, false, FootstepPace.Run, 0.82f);
                if (localPlayerSource) PlayVoice(SoundType.KillChime, Vector3.zero, volume * 0.12f, false, FootstepPace.Run, 1.9f);
            }
            else
            {
                PlayVoice(SoundType.BodyHit, Vector3.zero, volume * 0.88f, false, FootstepPace.Run, 1f);
            }
        }

        /// <summary>Kill confirmation layer (additive). Safe to call on top of existing chime.</summary>
        public void PlayKillConfirmation(bool headshot, float volume = 0.8f)
        {
            if (!CanPlay(volume)) return;
            RefreshListener();
            PlayVoice(SoundType.KillChime, Vector3.zero, headshot ? volume * 0.95f : volume * 0.78f, false, FootstepPace.Run, headshot ? 1.08f : 1.0f);
            if (headshot)
                PlayVoice(SoundType.HeadshotDink, Vector3.zero, volume * 0.35f, false, FootstepPace.Run, 1.25f);
        }

        /// <summary>
        /// Bomb beep with urgency mapping (remaining seconds). Higher urgency = higher pitch/level.
        /// Keeps existing PlaySoundAtPoint(SoundType.BombBeep,...) working.
        /// </summary>
        public void PlayBombBeep(Vector3 position, float remainingSeconds, float fuseDuration = 40f)
        {
            if (!CanPlay(0.01f)) return;
            float urgency = 1f - Mathf.Clamp01(remainingSeconds / Mathf.Max(1f, fuseDuration));
            _bombBeepUrgency01 = Mathf.Clamp01(urgency);
            float volume = Mathf.Lerp(0.58f, 0.98f, urgency);
            float pitch = Mathf.Lerp(0.90f, 1.45f, urgency * urgency);
            PlayVoice(SoundType.BombBeep, position, volume, true, FootstepPace.Run, pitch);
        }

        public void PlayBombPlant(Vector3 position, float volume = 0.9f)
        {
            // Layered plant: body thunk + electronic confirm + subtle seat.
            PlaySoundAtPoint(SoundType.BombPlant, position, volume);
            PlaySoundAtPoint(SoundType.ReloadSeat, position + Vector3.up * 0.05f, volume * 0.22f);
            PlaySoundAtPoint(SoundType.MenuClick, position + Vector3.up * 0.08f, volume * 0.18f);
        }

        public void PlayBombDefuseTick(Vector3 position, float progress01)
        {
            float p = Mathf.Clamp01(progress01);
            // Ticks get slightly brighter/tighter near completion for tactile feedback.
            float volume = Mathf.Lerp(0.16f, 0.42f, p);
            float pitch = Mathf.Lerp(0.96f, 1.14f, p);
            if (!CanPlay(volume)) return;
            RefreshListener();
            PlayVoice(SoundType.BombDefuseTick, position, volume, true, FootstepPace.Run, pitch);
            if (p > 0.75f)
                PlayVoice(SoundType.MenuClick, position, volume * 0.12f, true, FootstepPace.Run, 1.2f);
        }

        public void PlayBombDefuseComplete(Vector3 position, float volume = 0.9f)
        {
            if (!CanPlay(volume)) return;
            RefreshListener();
            // Distinct confirmation: defuse chirp + success chord + soft mechanical release.
            PlayVoice(SoundType.BombDefuseStart, position, volume * 0.55f, true, FootstepPace.Run, 1.25f);
            PlayVoice(SoundType.BuySuccess, position + Vector3.up * 0.1f, volume * 0.78f, true, FootstepPace.Run, 1.0f);
            PlayVoice(SoundType.ReloadSeat, position, volume * 0.18f, true, FootstepPace.Run, 1.1f);
        }

        private void OnDisable()
        {
            foreach (var source in _spatial) if (source != null) source.Stop();
            foreach (var source in _local) if (source != null) source.Stop();
        }

        private void OnDestroy()
        {
            foreach (var source in _spatial) if (source != null) Destroy(source.gameObject);
            foreach (var source in _local) if (source != null && source != _globalSource) Destroy(source.gameObject);
            foreach (var clip in _clips.Values) if (clip != null) Destroy(clip);
            _clips.Clear();
            foreach (var clip in _distantShots.Values) if (clip != null) Destroy(clip);
            _distantShots.Clear();
        }

        private AudioClip GetDistantShot(SoundType type)
        {
            if (_distantShots.TryGetValue(type, out var cached)) return cached;
            var source = GetClip(type);
            if (source == null) return null;
            var original = new float[source.samples];
            if (!source.GetData(original, 0)) return source;
            int echoA = SampleRate * 44 / 1000, echoB = SampleRate * 102 / 1000;
            var data = new float[original.Length + echoB];
            float filtered = 0, tail = 0;
            for (int i = 0; i < data.Length; i++)
            {
                filtered = Mathf.Lerp(filtered, i < original.Length ? original[i] : 0, .13f);
                int a = i - echoA, b = i - echoB;
                float reflection = (a >= 0 && a < original.Length ? original[a] * .32f : 0f) -
                    (b >= 0 && b < original.Length ? original[b] * .14f : 0f);
                tail = Mathf.Lerp(tail, reflection, .07f);
                data[i] = Mathf.Clamp(filtered * .92f + tail, -1f, 1f);
            }
            var clip = AudioClip.Create("SFX_Distant_" + type, data.Length, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return source; }
            _distantShots.Add(type, clip);
            return clip;
        }

        // Deterministic synthetic arena cues. Each has its own timing and spectral profile:
        // bell harmonics, a rising warning, or a slower gritty mechanical movement.
        private AudioClip CreateArenaClip(string name, float duration, float frequency, float endRatio, float grit, int beats)
        {
            int n = Mathf.CeilToInt(SampleRate * duration);
            var data = new float[n];
            var random = new System.Random(Mathf.RoundToInt(frequency));
            float phase = 0f, filtered = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float progress = t / duration;
                float pulse = progress * beats;
                float within = pulse - Mathf.Floor(pulse);
                float gate = Mathf.Min(1f, within * 27f) * Mathf.Exp(-within * (grit > .4f ? 2.6f : 4.8f));
                float tail = Mathf.Min(1f, (1f - progress) * 12f);
                phase += 2f * Mathf.PI * frequency * Mathf.Lerp(1f, endRatio, progress) / SampleRate;
                filtered = Mathf.Lerp(filtered, (float)(random.NextDouble() * 2 - 1), .17f);
                float tone = Mathf.Sin(phase) + .27f * Mathf.Sin(phase * 2.57f) + .15f * Mathf.Sin(phase * 4.09f);
                data[i] = Mathf.Clamp((tone * (.52f - grit * .32f) + filtered * grit) * gate * tail, -.85f, .85f);
            }
            var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateStepClip(string name, float duration, float tone, float grit, float ring)
        {
            int count = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[count];
            var random = new System.Random(Mathf.RoundToInt(tone * 10f));
            float filtered = 0f;
            float low = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float envelope = Mathf.Min(1f, t * 700f) * Mathf.Exp(-t * (5.4f / duration));
                float noise = (float)(random.NextDouble() * 2.0 - 1.0);
                filtered = Mathf.Lerp(filtered, noise, .22f);
                low = Mathf.Lerp(low, noise, 0.05f);
                float resonance = (Mathf.Sin(2f * Mathf.PI * tone * t) +
                    .28f * Mathf.Sin(2f * Mathf.PI * tone * 2.61f * t) +
                    .10f * Mathf.Sin(2f * Mathf.PI * tone * 4.1f * t)) * ring;
                float sole = Mathf.Sin(2f * Mathf.PI * 72f * t) * .34f + low * 0.10f;
                float sample = (sole + resonance + filtered * grit) * envelope;
                data[i] = Mathf.Clamp((float)System.Math.Tanh(sample * 1.05f), -1f, 1f);
            }
            var result = AudioClip.Create(name, count, 1, SampleRate, false);
            if (!result.SetData(data, 0)) { Destroy(result); return null; }
            return result;
        }

        private AudioClip CreateGunshotClip(
            string clipName,
            float duration,
            float startFreq,
            float endFreq,
            float punchAmp,
            float noiseAmp,
            float bodyAmp = 0.20f,
            float tailAmp = 0.12f)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[sampleCount];
            System.Random rng = new System.Random(clipName.GetHashCode());

            float phase = 0f;
            float bodyPhase = 0f;
            float lpState = 0f;
            float tailState = 0f;
            float hpState = 0f;
            float prevWhite = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                float normT = (float)i / sampleCount;

                // Exponential pitch drop for punch/crack.
                float freq = Mathf.Lerp(startFreq, endFreq, Mathf.Pow(normT, 0.35f));
                phase += (2f * Mathf.PI * freq) / SampleRate;
                float punchEnv = Mathf.Exp(-t * 24f);
                float punch = Mathf.Sin(phase) * punchEnv * punchAmp;

                // Low body gives category identity (pistol snap vs rifle thump vs AWP boom).
                float bodyFreq = Mathf.Lerp(Mathf.Max(45f, endFreq * 0.55f), 36f, normT);
                bodyPhase += (2f * Mathf.PI * bodyFreq) / SampleRate;
                float bodyEnv = Mathf.Exp(-t * (7.2f / Mathf.Max(0.12f, duration)));
                float body = (Mathf.Sin(bodyPhase) + 0.35f * Mathf.Sin(bodyPhase * 2.02f)) * bodyEnv * bodyAmp;

                // Filtered white noise burst (muzzle crack).
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lpState = Mathf.Lerp(lpState, white, 0.34f);
                float hp = white - prevWhite;
                prevWhite = white;
                hpState = Mathf.Lerp(hpState, hp, 0.55f);
                float noiseEnv = Mathf.Exp(-t * (11.5f / Mathf.Max(0.15f, duration)));
                float crack = (lpState * 0.85f + hpState * 0.15f) * noiseEnv * noiseAmp;

                // Short pressure tail / room thump so distant shots feel less like clicks.
                tailState = Mathf.Lerp(tailState, white, 0.035f);
                float tailEnv = Mathf.Exp(-t * (4.6f / Mathf.Max(0.15f, duration)));
                float tail = tailState * tailEnv * tailAmp;

                // Soft clip saturation.
                float sample = punch + body + crack + tail;
                data[i] = Mathf.Clamp((float)System.Math.Tanh(sample * 1.20f), -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateShotgunClip(string clipName)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.44f);
            float[] data = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            float lp = 0f, bodyPhase = 0f, tail = 0f, snap = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, white, 0.26f);
                snap = Mathf.Lerp(snap, white, 0.60f);
                float crack = (lp * 0.75f + snap * 0.25f) * Mathf.Exp(-t * 20f) * 0.72f;
                bodyPhase += 2f * Mathf.PI * Mathf.Lerp(90f, 42f, t / 0.44f) / SampleRate;
                float body = (Mathf.Sin(bodyPhase) + 0.25f * Mathf.Sin(bodyPhase * 1.9f)) * Mathf.Exp(-t * 7.8f) * 0.78f;
                tail = Mathf.Lerp(tail, white, 0.03f);
                float tailEnv = tail * Mathf.Exp(-t * 3.8f) * 0.20f;
                data[i] = Mathf.Clamp((float)System.Math.Tanh((crack + body + tailEnv) * 1.15f), -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateDryFireClip(string clipName)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.06f);
            float[] data = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            float lp = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                float click = Mathf.Sin(2f * Mathf.PI * 1180f * t) * Mathf.Exp(-t * 110f) * 0.18f;
                float thud = Mathf.Sin(2f * Mathf.PI * 180f * t) * Mathf.Exp(-t * 55f) * 0.08f;
                lp = Mathf.Lerp(lp, (float)(rng.NextDouble() * 2.0 - 1.0), 0.42f);
                float mech = lp * Mathf.Exp(-t * 85f) * 0.14f;
                data[i] = Mathf.Clamp(click + thud + mech, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateEmptyClickClip(string clipName)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.04f);
            float[] data = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            float lp = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                lp = Mathf.Lerp(lp, (float)(rng.NextDouble() * 2.0 - 1.0), 0.60f);
                float tick = Mathf.Sin(2f * Mathf.PI * 2100f * t) * Mathf.Exp(-t * 190f) * 0.14f;
                float body = Mathf.Sin(2f * Mathf.PI * 900f * t) * Mathf.Exp(-t * 120f) * 0.05f;
                data[i] = Mathf.Clamp(tick + body + lp * Mathf.Exp(-t * 150f) * 0.12f, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateReloadClip(string clipName)
        {
            // Two-stage foley: mag out / mag in hint + subtle metallic scrape.
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.30f);
            float[] data = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            float lp = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                lp = Mathf.Lerp(lp, (float)(rng.NextDouble() * 2.0 - 1.0), 0.16f);
                float outTap = Mathf.Exp(-Mathf.Abs(t - 0.035f) * 95f) * (Mathf.Sin(2f * Mathf.PI * 380f * t) * 0.38f + lp * 0.18f);
                float slide = lp * Mathf.Exp(-Mathf.Abs(t - 0.11f) * 28f) * 0.06f;
                float inTap = Mathf.Exp(-Mathf.Abs(t - 0.185f) * 78f) * (Mathf.Sin(2f * Mathf.PI * 620f * t) * 0.34f + lp * 0.16f);
                float scrape = lp * Mathf.Exp(-t * 9f) * 0.04f;
                data[i] = Mathf.Clamp(outTap + slide + inTap + scrape, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateReloadSeatClip(string clipName)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.11f);
            float[] data = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            float lp = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                lp = Mathf.Lerp(lp, (float)(rng.NextDouble() * 2.0 - 1.0), 0.32f);
                float thump = Mathf.Sin(2f * Mathf.PI * 210f * t) * Mathf.Exp(-t * 58f) * 0.30f;
                float click = Mathf.Sin(2f * Mathf.PI * 1550f * t) * Mathf.Exp(-t * 95f) * 0.16f;
                data[i] = Mathf.Clamp(thump + click + lp * Mathf.Exp(-t * 65f) * 0.10f, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateBoltClip(string clipName)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.17f);
            float[] data = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            float lp = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                lp = Mathf.Lerp(lp, (float)(rng.NextDouble() * 2.0 - 1.0), 0.24f);
                float back = Mathf.Exp(-Mathf.Abs(t - 0.03f) * 105f) * (Mathf.Sin(2f * Mathf.PI * 720f * t) * 0.24f + lp * 0.16f);
                float forward = Mathf.Exp(-Mathf.Abs(t - 0.10f) * 88f) * (Mathf.Sin(2f * Mathf.PI * 1040f * t) * 0.24f + lp * 0.14f);
                float body = Mathf.Sin(2f * Mathf.PI * 180f * t) * Mathf.Exp(-t * 30f) * 0.05f;
                data[i] = Mathf.Clamp(back + forward + body, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateEquipClip(string clipName, bool heavy)
        {
            float duration = heavy ? 0.18f : 0.10f;
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            float lp = 0f;
            float baseFreq = heavy ? 460f : 1050f;
            float bodyFreq = heavy ? 110f : 240f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                lp = Mathf.Lerp(lp, (float)(rng.NextDouble() * 2.0 - 1.0), heavy ? 0.22f : 0.30f);
                float clack = Mathf.Sin(2f * Mathf.PI * baseFreq * t) * Mathf.Exp(-t * (heavy ? 34f : 72f)) * (heavy ? 0.20f : 0.14f);
                float body = Mathf.Sin(2f * Mathf.PI * bodyFreq * t) * Mathf.Exp(-t * (heavy ? 22f : 40f)) * (heavy ? 0.24f : 0.07f);
                float rustle = lp * Mathf.Exp(-t * (heavy ? 18f : 42f)) * (heavy ? 0.10f : 0.06f);
                data[i] = Mathf.Clamp(clack + body + rustle, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateMechanismClip(string clipName)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.045f);
            float[] data = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            float lp = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                lp = Mathf.Lerp(lp, (float)(rng.NextDouble() * 2.0 - 1.0), 0.50f);
                float click = Mathf.Sin(2f * Mathf.PI * 1650f * t) * Mathf.Exp(-t * 160f) * 0.16f;
                data[i] = Mathf.Clamp(click + lp * Mathf.Exp(-t * 120f) * 0.10f, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateBombBeepClip(string clipName)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.085f);
            float[] data = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Min(1f, t * 1200f) * Mathf.Exp(-t * 38f);
                float tone = Mathf.Sin(2f * Mathf.PI * 2850f * t) * 0.78f
                    + Mathf.Sin(2f * Mathf.PI * 5700f * t) * 0.10f
                    + Mathf.Sin(2f * Mathf.PI * 1425f * t) * 0.06f;
                data[i] = Mathf.Clamp(tone * env * 0.30f, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateBombPlantClip(string clipName)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.34f);
            float[] data = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            float lp = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                lp = Mathf.Lerp(lp, (float)(rng.NextDouble() * 2.0 - 1.0), 0.16f);
                float thunk = Mathf.Sin(2f * Mathf.PI * 135f * t) * Mathf.Exp(-t * 16f) * 0.32f;
                float clack = Mathf.Exp(-Mathf.Abs(t - 0.045f) * 90f) * Mathf.Sin(2f * Mathf.PI * 820f * t) * 0.10f;
                float beep = Mathf.Exp(-Mathf.Abs(t - 0.20f) * 45f) * (Mathf.Sin(2f * Mathf.PI * 1900f * t) * 0.16f + Mathf.Sin(2f * Mathf.PI * 3800f * t) * 0.04f);
                data[i] = Mathf.Clamp(thunk + clack + beep + lp * Mathf.Exp(-t * 18f) * 0.06f, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateDefuseStartClip(string clipName)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.24f);
            float[] data = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            float lp = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                lp = Mathf.Lerp(lp, (float)(rng.NextDouble() * 2.0 - 1.0), 0.10f);
                float sweep = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(420f, 980f, t / 0.24f) * t) * Mathf.Exp(-t * 6.5f) * 0.16f;
                float click = Mathf.Exp(-t * 85f) * Mathf.Sin(2f * Mathf.PI * 1350f * t) * 0.07f;
                float hum = Mathf.Sin(2f * Mathf.PI * 220f * t) * Mathf.Exp(-t * 10f) * 0.04f;
                data[i] = Mathf.Clamp(sweep + click + hum + lp * Mathf.Exp(-t * 18f) * 0.03f, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateDefuseTickClip(string clipName)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.055f);
            float[] data = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 85f);
                float tone = Mathf.Sin(2f * Mathf.PI * 1550f * t) * 0.72f
                    + Mathf.Sin(2f * Mathf.PI * 775f * t) * 0.18f
                    + Mathf.Sin(2f * Mathf.PI * 3100f * t) * 0.06f;
                data[i] = Mathf.Clamp(tone * env * 0.20f, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateExplosionClip(string clipName)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 1.35f);
            float[] data = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            float lp = 0f, bodyPhase = 0f, tail = 0f, air = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, white, 0.16f);
                air = Mathf.Lerp(air, white, 0.05f);
                bodyPhase += 2f * Mathf.PI * Mathf.Lerp(78f, 26f, t / 1.35f) / SampleRate;
                float body = (Mathf.Sin(bodyPhase) + 0.35f * Mathf.Sin(bodyPhase * 1.7f)) * Mathf.Exp(-t * 3.8f) * 0.82f;
                float crack = lp * Mathf.Exp(-t * 8.5f) * 0.42f;
                tail = Mathf.Lerp(tail, white, 0.018f);
                float rumble = tail * Mathf.Exp(-t * 2.1f) * 0.34f;
                float pressure = air * Mathf.Exp(-t * 1.2f) * 0.18f;
                data[i] = Mathf.Clamp((float)System.Math.Tanh((body + crack + rumble + pressure) * 1.02f), -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateUiChirpClip(string clipName, float startFreq, float endFreq, float amp)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.13f);
            float[] data = new float[sampleCount];
            float phase = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                float n = (float)i / sampleCount;
                phase += 2f * Mathf.PI * Mathf.Lerp(startFreq, endFreq, Mathf.SmoothStep(0f, 1f, n)) / SampleRate;
                float env = Mathf.Min(1f, t * 260f) * Mathf.Exp(-t * 16f);
                float tone = Mathf.Sin(phase) * 0.88f + Mathf.Sin(phase * 2f) * 0.12f + Mathf.Sin(phase * 3f) * 0.04f;
                data[i] = Mathf.Clamp(tone * env * amp, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateUiErrorClip(string clipName)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.17f);
            float[] data = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                float n = (float)i / sampleCount;
                float freq = Mathf.Lerp(240f, 110f, n);
                float env = Mathf.Min(1f, t * 180f) * Mathf.Exp(-t * 13f);
                float wave = Mathf.Sin(2f * Mathf.PI * freq * t);
                float buzz = wave * 0.75f + Mathf.Sign(wave) * 0.18f + Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.10f;
                data[i] = Mathf.Clamp(buzz * env * 0.16f, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateUiClickClip(string clipName)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.035f);
            float[] data = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            float lp = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                lp = Mathf.Lerp(lp, (float)(rng.NextDouble() * 2.0 - 1.0), 0.55f);
                float env = Mathf.Exp(-t * 150f);
                float click = Mathf.Sin(2f * Mathf.PI * 1800f * t) * 0.20f + Mathf.Sin(2f * Mathf.PI * 900f * t) * 0.08f;
                data[i] = Mathf.Clamp((click + lp * 0.25f) * env * 0.8f, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateBodyHitClip(string clipName)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * 0.09f);
            float[] data = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            float lp = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                lp = Mathf.Lerp(lp, (float)(rng.NextDouble() * 2.0 - 1.0), 0.22f);
                float thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(140f, 62f, t / 0.09f) * t) * Mathf.Exp(-t * 34f) * 0.55f;
                float smack = lp * Mathf.Exp(-t * 55f) * 0.28f;
                float tick = Mathf.Sin(2f * Mathf.PI * 920f * t) * Mathf.Exp(-t * 90f) * 0.06f;
                data[i] = Mathf.Clamp((thump + smack + tick) * 0.85f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateDinkClip(string clipName)
        {
            float duration = 0.17f;
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            float lp = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 26f);
                float attack = Mathf.Exp(-t * 140f);
                lp = Mathf.Lerp(lp, (float)(rng.NextDouble() * 2.0 - 1.0), 0.45f);
                // Metallic helmet dink: bright partials + tiny transient click.
                float f1 = Mathf.Sin(2f * Mathf.PI * 1850f * t);
                float f2 = Mathf.Sin(2f * Mathf.PI * 2780f * t) * 0.62f;
                float f3 = Mathf.Sin(2f * Mathf.PI * 4120f * t) * 0.18f;
                float body = Mathf.Sin(2f * Mathf.PI * 240f * t) * Mathf.Exp(-t * 22f) * 0.12f;
                float click = lp * attack * 0.10f;
                data[i] = Mathf.Clamp((f1 + f2 + f3 + body + click) * env * 0.42f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        // Tension pulse/tick: falling fundamental with inharmonic partials and a
        // short filtered-noise attack. Pitch/cadence variation is playback-side
        // (RoundTensionMusic), so one clip per layer serves the whole window.
        private AudioClip CreateTensionClip(string clipName, float duration, float startFreq,
            float endFreq, float amp, float partialAmp, float noiseAmp)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[sampleCount];
            System.Random rng = new System.Random(clipName.GetHashCode());
            float phase = 0f, partialPhase = 0f, filtered = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                float normT = (float)i / sampleCount;
                float freq = Mathf.Lerp(startFreq, endFreq, normT);
                phase += 2f * Mathf.PI * freq / SampleRate;
                partialPhase += 2f * Mathf.PI * freq * 2.57f / SampleRate;
                float env = Mathf.Min(1f, t * 900f) * Mathf.Exp(-t * (5.5f / duration));
                filtered = Mathf.Lerp(filtered, (float)(rng.NextDouble() * 2.0 - 1.0), .35f);
                float val = (Mathf.Sin(phase) + partialAmp * Mathf.Sin(partialPhase)
                    + filtered * noiseAmp) * env * amp;
                data[i] = Mathf.Clamp(val, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        // Seamless 2s drone bed: integer cycles of 110Hz (x220) and harmonics,
        // constant amplitude, so the loop wraps without a click.
        private AudioClip CreateTensionDroneClip(string clipName)
        {
            const float baseFreq = 110f;
            const float duration = 2f;
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                float val = Mathf.Sin(2f * Mathf.PI * baseFreq * t)
                    + .35f * Mathf.Sin(2f * Mathf.PI * baseFreq * 2f * t)
                    + .12f * Mathf.Sin(2f * Mathf.PI * baseFreq * 3f * t);
                data[i] = Mathf.Clamp(val * .42f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateToneClip(
            string clipName,
            float duration,
            float startFreq,
            float endFreq,
            float amp,
            bool addNoise)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[sampleCount];
            System.Random rng = new System.Random(clipName.GetHashCode());
            float phase = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                float normT = (float)i / sampleCount;
                float freq = Mathf.Lerp(startFreq, endFreq, normT);
                phase += (2f * Mathf.PI * freq) / SampleRate;
                float env = Mathf.Exp(-t * (5f / duration));
                float val = Mathf.Sin(phase) * env * amp;
                if (addNoise)
                {
                    val += (float)(rng.NextDouble() * 2.0 - 1.0) * env * (amp * 0.4f);
                }
                data[i] = Mathf.Clamp(val, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }
    }
}
