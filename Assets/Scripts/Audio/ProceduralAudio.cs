using System.Collections.Generic;
using UnityEngine;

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
        Reload,
        BuySuccess,
        ScopeClick,
        Footstep,
        KillChime,
        BombBeep,
        BombExplode,
        BombDefuseStart,
        WeaponDropPickup
    }

    /// <summary>
    /// Generates and caches procedural AudioClips at runtime via AudioClip.Create.
    /// Zero external audio assets required.
    /// </summary>
    public class ProceduralAudio : MonoBehaviour
    {
        private const int SampleRate = 44100;
        private const int SpatialCapacity = 16;
        private readonly AudioSource[] _spatial = new AudioSource[SpatialCapacity];
        private int _nextVoice;
        private readonly Dictionary<SoundType, AudioClip> _clips = new Dictionary<SoundType, AudioClip>();
        private AudioSource _globalSource;

        private void Awake()
        {
            _globalSource = GetComponent<AudioSource>();
            if (_globalSource == null)
            {
                _globalSource = gameObject.AddComponent<AudioSource>();
            }
            _globalSource.playOnAwake = false;
            _globalSource.spatialBlend = 0f;

            StartCoroutine(PrewarmClips());
        }

        private static readonly SoundType[] ClipTypes = (SoundType[])System.Enum.GetValues(typeof(SoundType));

        private System.Collections.IEnumerator PrewarmClips()
        {
            foreach (SoundType sound in ClipTypes)
            {
                yield return null;
                if (!_clips.ContainsKey(sound)) GetClip(sound);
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
                SoundType.Reload => CreateToneClip("SFX_Reload", 0.14f, 420f, 640f, 0.22f, false),
                SoundType.BuySuccess => CreateToneClip("SFX_Buy", 0.12f, 587.33f, 880f, 0.25f, false),
                SoundType.ScopeClick => CreateToneClip("SFX_Scope", 0.035f, 1200f, 900f, 0.18f, false),
                SoundType.Footstep => CreateToneClip("SFX_Step", 0.055f, 140f, 65f, 0.18f, true),
                SoundType.KillChime => CreateToneClip("SFX_KillChime", 0.14f, 880f, 1320f, 0.22f, false),
                SoundType.BombBeep => CreateToneClip("SFX_BombBeep", 0.09f, 2950f, 2950f, 0.30f, false),
                SoundType.BombExplode => CreateGunshotClip("SFX_BombExplode", 1.15f, 95f, 22f, 1.0f, 0.95f),
                SoundType.BombDefuseStart => CreateToneClip("SFX_DefuseStart", 0.16f, 660f, 990f, 0.26f, false),
                SoundType.WeaponDropPickup => CreateToneClip("SFX_DropPickup", 0.08f, 340f, 460f, 0.22f, true),
                _ => null
            };
            if (clip != null) _clips[type] = clip;
            return clip;
        }

        public void PlaySound(SoundType type, float volume = 1f)
        {
            if (!isActiveAndEnabled || _globalSource == null) return;
            if (GetClip(type) is AudioClip clip && clip != null)
            {
                _globalSource.PlayOneShot(clip, volume);
            }
        }

        public void PlaySoundAtPoint(SoundType type, Vector3 position, float volume = 0.7f)
        {
            if (!isActiveAndEnabled || AudioListener.pause || !float.IsFinite(volume) || volume <= 0)
                return;
            AudioClip clip = GetClip(type);
            if (clip == null) return;

            int priority = SpatialPriority(type);
            int available = -1, candidate = -1;
            int lowestPriority = -1;
            for (int i = 0; i < SpatialCapacity; i++)
            {
                int index = (_nextVoice + i) % SpatialCapacity;
                AudioSource current = _spatial[index];
                if (current == null || !current.isPlaying)
                {
                    available = index;
                    break;
                }
                int currentPriority = current.priority;
                if (currentPriority > lowestPriority)
                {
                    lowestPriority = currentPriority;
                    candidate = index;
                }
            }

            if (available < 0 && (candidate < 0 || priority > lowestPriority))
                return;

            int slot = available >= 0 ? available : candidate;
            AudioSource source = _spatial[slot];
            if (source == null)
            {
                var speaker = new GameObject("Spatial effect " + slot);
                speaker.transform.SetParent(transform, false);
                source = speaker.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 1f;
                source.dopplerLevel = 0f;
                _spatial[slot] = source;
            }

            _nextVoice = (slot + 1) % SpatialCapacity;
            source.Stop();
            source.transform.position = position;
            source.clip = clip;
            source.volume = Mathf.Clamp01(volume);
            source.priority = priority;
            source.Play();
        }

        internal static int SpatialPriority(SoundType type) => type switch
        {
            SoundType.BombBeep or SoundType.BombExplode or SoundType.BombDefuseStart => 64,
            SoundType.Footstep or SoundType.WeaponDropPickup => 176,
            _ => 128
        };

        private void OnDisable()
        {
            foreach (var source in _spatial)
                if (source != null)
                    source.Stop();
        }

        private void OnDestroy()
        {
            foreach (var source in _spatial)
                if (source != null)
                    Destroy(source.gameObject);
            foreach (var clip in _clips.Values)
                if (clip != null)
                    Destroy(clip);
            _clips.Clear();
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
            clip.SetData(data, 0);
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
            clip.SetData(data, 0);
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
            clip.SetData(data, 0);
            return clip;
        }
    }
}
