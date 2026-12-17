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
        TensionDrone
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
                SoundType.GlockShot => CreateGunshotClip("SFX_Glock", 0.16f, 220f, 65f, 0.55f, 0.45f),
                SoundType.DeagleShot => CreateGunshotClip("SFX_Deagle", 0.28f, 190f, 45f, 0.85f, 0.70f),
                SoundType.Ak47Shot => CreateGunshotClip("SFX_AK47", 0.20f, 175f, 50f, 0.75f, 0.60f),
                SoundType.M4a4Shot => CreateGunshotClip("SFX_M4A4", 0.16f, 210f, 70f, 0.62f, 0.52f),
                SoundType.ScoutShot => CreateGunshotClip("SFX_Scout", 0.34f, 185f, 42f, 0.88f, 0.72f),
                SoundType.AwpShot => CreateGunshotClip("SFX_AWP", 0.55f, 140f, 28f, 1.00f, 0.85f),
                SoundType.KnifeSlash => CreateToneClip("SFX_Knife", 0.11f, 520f, 180f, 0.35f, true),
                SoundType.BotShot => CreateGunshotClip("SFX_BotShot", 0.18f, 165f, 55f, 0.50f, 0.45f),
                SoundType.HeadshotDink => CreateDinkClip("SFX_HeadshotDink"),
                SoundType.BodyHit => CreateToneClip("SFX_BodyHit", 0.08f, 110f, 60f, 0.4f, true),
                SoundType.DryFire => CreateToneClip("SFX_DryFire", 0.04f, 950f, 600f, 0.25f, true),
                SoundType.BulletWhiz => CreateToneClip("SFX_BulletWhiz", 0.09f, 2200f, 900f, 0.35f, true),
                SoundType.LowAmmoClick => CreateToneClip("SFX_LowAmmo", 0.035f, 1400f, 900f, 0.18f, true),
                SoundType.Reload => CreateToneClip("SFX_Reload", 0.14f, 420f, 640f, 0.22f, false),
                SoundType.BuySuccess => CreateToneClip("SFX_Buy", 0.12f, 587.33f, 880f, 0.25f, false),
                SoundType.ScopeClick => CreateToneClip("SFX_Scope", 0.035f, 1200f, 900f, 0.18f, false),
                SoundType.Footstep => CreateStepClip("SFX_StepConcrete", .09f, 125f, .72f, .30f),
                SoundType.StepMetal => CreateStepClip("SFX_StepMetal", .17f, 560f, .92f, .48f),
                SoundType.StepWood => CreateStepClip("SFX_StepWood", .13f, 230f, .39f, .45f),
                SoundType.StepSand => CreateStepClip("SFX_StepSand", .18f, 72f, .28f, .13f),
                SoundType.StepMud => CreateStepClip("SFX_StepMud", .15f, 105f, .23f, .20f),
                SoundType.WeaponDrop => CreateStepClip("SFX_EquipmentDrop", .21f, 460f, .79f, .37f),
                SoundType.WeaponPickup => CreateStepClip("SFX_EquipmentPickup", .065f, 780f, .45f, .24f),
                SoundType.WeaponEquip => CreateStepClip("SFX_EquipmentEquip", .10f, 970f, .59f, .24f),
                SoundType.ReloadSeat => CreateStepClip("SFX_ReloadSeat", .115f, 620f, .71f, .32f),
                SoundType.KillChime => CreateToneClip("SFX_KillChime", 0.14f, 880f, 1320f, 0.22f, false),
                SoundType.UtilitySmoke => CreateStepClip("SFX_UtilitySmoke", .24f, 92f, .88f, .15f),
                SoundType.UtilityFlash => CreateToneClip("SFX_UtilityFlash", .085f, 2650f, 1450f, .23f, false),
                SoundType.UtilityIgnite => CreateStepClip("SFX_UtilityIgnite", .15f, 82f, .94f, .13f),
                SoundType.LadderStep => CreateStepClip("SFX_StepLadder", .15f, 710f, .72f, .48f),
                SoundType.LandStep => CreateStepClip("SFX_StepLanding", .15f, 88f, .68f, .32f),
                SoundType.BombBeep => CreateToneClip("SFX_BombBeep", 0.09f, 2950f, 2950f, 0.30f, false),
                SoundType.BombExplode => CreateGunshotClip("SFX_BombExplode", 1.15f, 95f, 22f, 1.0f, 0.95f),
                SoundType.BombDefuseStart => CreateToneClip("SFX_DefuseStart", 0.16f, 660f, 990f, 0.26f, false),
                SoundType.ShotMechanism => CreateStepClip("SFX_MechanicalShot", .055f, 1280f, .50f, .33f),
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
                _ => null
            };
            if (clip != null) _clips[type] = clip;
            return clip;
        }

        public void PlaySound(SoundType type, float volume = 1f)
        {
            if (!CanPlay(volume)) return;
            RefreshListener();
            if (_listener != null && IsGunfire(type))
                LocalNoise?.Invoke(_listener.transform.position, 30f);
            PlayVoice(type, Vector3.zero, volume, false);
            // The short hand/receiver detail exists only at the local first-person camera.
            if (IsGunfire(type) && type != SoundType.BotShot)
                PlayVoice(SoundType.ShotMechanism, Vector3.zero, volume * .20f, false);
        }

        public void PlayFootstep(SurfaceType surface, Vector3 position, float volume, bool local = false,
            FootstepPace pace = FootstepPace.Run)
        {
            if (!isActiveAndEnabled || !float.IsFinite(volume) || volume <= 0f) return;
            bool silentWalk = pace == FootstepPace.Walk;
            if (silentWalk && !local) return;
            float gaitGain = silentWalk ? .43f : 1f;
            surface = ResolveSurface(surface, position);
            if (local && !silentWalk)
                LocalNoise?.Invoke(position + Vector3.up * .75f, Mathf.Clamp01(volume) * 24f);
            SoundType clip = pace == FootstepPace.Ladder ? SoundType.LadderStep :
                pace == FootstepPace.Landing ? SoundType.LandStep : surface switch
            {
                SurfaceType.Metal => SoundType.StepMetal,
                SurfaceType.Wood => SoundType.StepWood,
                SurfaceType.Sand => SoundType.StepSand,
                SurfaceType.Mud or SurfaceType.Oil => SoundType.StepMud,
                _ => SoundType.Footstep
            };
            if (!CanPlay(volume)) return;
            RefreshListener();
            PlayVoice(clip, position + Vector3.up * .25f, volume * gaitGain, !local, pace);
        }

        internal static SurfaceType ClassifySurface(string name, SurfaceType fallback)
        {
            if (string.IsNullOrEmpty(name)) return fallback;
            if (Has(name, "metal") || Has(name, "steel") || Has(name, "grate")) return SurfaceType.Metal;
            if (Has(name, "wood") || Has(name, "plank") || Has(name, "crate")) return SurfaceType.Wood;
            if (Has(name, "sand") || Has(name, "dirt") || Has(name, "gravel")) return SurfaceType.Sand;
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
            FootstepPace pace = FootstepPace.Run)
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
                voice.minDistance = 1.6f;
                voice.maxDistance = 60f;
                if (_globalSource != null) voice.outputAudioMixerGroup = _globalSource.outputAudioMixerGroup;
                if (spatial) _lowPass[slot] = speaker.AddComponent<AudioLowPassFilter>();
                var tail = speaker.AddComponent<AudioReverbFilter>();
                tail.reverbPreset = AudioReverbPreset.Room;
                _tails[filter] = tail;
                voices[slot] = voice;
            }

            if (spatial) _nextVoice = (slot + 1) % voices.Length;
            else _nextLocalVoice = (slot + 1) % voices.Length;
            voice.Stop();
            if (spatial)
            {
                voice.transform.position = position;
                var low = _lowPass[slot];
                Vector3 toSource = _listener != null ? position - _listener.transform.position : Vector3.zero;
                float distance = toSource.magnitude;
                bool occluded = distance > 1.25f &&
                    Physics.Raycast(_listener.transform.position, toSource / distance,
                        distance - .45f, ~0, QueryTriggerInteraction.Ignore);
                low.enabled = occluded || (gunshot && distance >= 6f);
                if (occluded)
                {
                    low.cutoffFrequency = Mathf.Abs(toSource.y) >= 2.9f ? 1100f : 2350f;
                    volume *= .57f;
                }
                else if (low.enabled)
                {
                    low.cutoffFrequency = Mathf.Lerp(14500f, 2300f, Mathf.InverseLerp(6f, 36f, distance));
                }
            }
            if (_tails[filter] != null)
                _tails[filter].enabled = _listenerCovered && (spatial || IsGunfire(type));
            voice.clip = clip;
            float pitch = 1f;
            if (IsStep(type))
            {
                // Narrow timbre variations preserve material and distance cues.
                // Do not advance Unity's global random stream from audio playback.
                uint step = unchecked(++_stepSequence * 1664525u + 1013904223u);
                float t = (step >> 16 & 255u) / 255f;
                float center = pace == FootstepPace.Landing ? .94f : pace == FootstepPace.Walk ? .98f : 1f;
                pitch = center + (t - .5f) * .056f;
                volume *= Mathf.Lerp(.96f, 1.04f, (step >> 24) / 255f);
            }
            voice.pitch = pitch;
            voice.volume = Mathf.Clamp01(volume);
            voice.priority = priority;
            if (MapAmbience != null && (IsStep(type) && pace != FootstepPace.Walk && sourceDistance <= 28f ||
                priority == 20 || priority == 35))
                MapAmbience.DuckForCue();
            voice.Play();
        }

        private static bool IsGunfire(SoundType type) => type == SoundType.BotShot ||
            ((int)type >= (int)SoundType.GlockShot && (int)type <= (int)SoundType.AwpShot);
        private static bool IsStep(SoundType type) =>
            type is SoundType.Footstep or SoundType.StepMetal or SoundType.StepWood or SoundType.StepSand or SoundType.StepMud
                or SoundType.LadderStep or SoundType.LandStep;
        internal static int SpatialPriority(SoundType type) => type switch
        {
            SoundType.BombBeep or SoundType.BombExplode or SoundType.BombDefuseStart => 20,
            SoundType.ObservatoryWarning or SoundType.TideWarning or SoundType.TrainWarning or SoundType.PrismArm => 35,
            SoundType.ObservatoryDrive or SoundType.TideSluice or SoundType.TrainRoll or SoundType.PrismShift => 80,
            SoundType.ShotMechanism => 135,
            SoundType.Footstep or SoundType.StepMetal or SoundType.StepWood or SoundType.StepSand or SoundType.StepMud
                or SoundType.LadderStep or SoundType.LandStep => 40,
            SoundType.Reload or SoundType.ReloadSeat or SoundType.WeaponEquip or SoundType.WeaponPickup or SoundType.WeaponDrop => 90,
            // Tension layers are music voices owned by RoundTensionMusic; priority
            // only matters through PlaySound fallback, below gameplay cues.
            SoundType.TensionPulse or SoundType.TensionTick or SoundType.TensionDrone => 115,
            _ => 125
        };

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
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float envelope = Mathf.Min(1f, t * 600f) * Mathf.Exp(-t * (5.8f / duration));
                float noise = (float)(random.NextDouble() * 2.0 - 1.0);
                filtered = Mathf.Lerp(filtered, noise, .24f);
                float resonance = (Mathf.Sin(2f * Mathf.PI * tone * t) +
                    .31f * Mathf.Sin(2f * Mathf.PI * tone * 2.61f * t)) * ring;
                float sole = Mathf.Sin(2f * Mathf.PI * 77f * t) * .41f;
                data[i] = Mathf.Clamp((sole + resonance + filtered * grit) * envelope, -1f, 1f);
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
            float noiseAmp)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[sampleCount];
            System.Random rng = new System.Random(clipName.GetHashCode());

            float phase = 0f;
            float lpState = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                float normT = (float)i / sampleCount;

                // Exponential pitch drop for punch
                float freq = Mathf.Lerp(startFreq, endFreq, Mathf.Pow(normT, 0.35f));
                phase += (2f * Mathf.PI * freq) / SampleRate;
                float punchEnv = Mathf.Exp(-t * 22f);
                float punch = Mathf.Sin(phase) * punchEnv * punchAmp;

                // Filtered white noise burst
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lpState = Mathf.Lerp(lpState, white, 0.35f);
                float noiseEnv = Mathf.Exp(-t * (11f / Mathf.Max(0.15f, duration)));
                float crack = lpState * noiseEnv * noiseAmp;

                // Soft clip saturation
                float sample = punch + crack;
                data[i] = Mathf.Clamp((float)System.Math.Tanh(sample * 1.4f), -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            if (!clip.SetData(data, 0)) { Destroy(clip); return null; }
            return clip;
        }

        private AudioClip CreateDinkClip(string clipName)
        {
            float duration = 0.16f;
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 28f);
                float f1 = Mathf.Sin(2f * Mathf.PI * 1850f * t);
                float f2 = Mathf.Sin(2f * Mathf.PI * 2780f * t) * 0.6f;
                data[i] = Mathf.Clamp((f1 + f2) * env * 0.45f, -1f, 1f);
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
