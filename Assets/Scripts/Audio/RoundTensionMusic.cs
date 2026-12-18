using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Audio;
using CS2Prototype.Core;

namespace CS2Prototype.Audio
{
    /// <summary>
    /// Round tension music ("relógio sonoro"): procedural pulse/tick/drone layer
    /// over the last 10 seconds of a live round, tightening in cadence, pitch and
    /// volume as the clock runs out, and cutting out immediately at round end
    /// (time expired, elimination, explosion or defuse). With the bomb planted
    /// the clock is the fuse. All clips are borrowed from ProceduralAudio's cache
    /// (generated there, destroyed there) — this component only owns its voices.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoundTensionMusic : MonoBehaviour
    {
        // Same PlayerPrefs convention as the other settings (CS2_Set_* in
        // GameSettingsManager / MainMenuController). No UI here: future/global
        // settings code calls the static setters below.
        public const string EnabledPrefKey = "CS2_Set_TensionMusic";
        public const string VolumePrefKey = "CS2_Set_TensionVol";
        public const float DefaultVolume = .65f;

        private const int VoiceCount = 4;
        private const float PollSeconds = .03f;
        private const float StopFadeSeconds = .07f;
        private const float PulseGain = .9f;
        private const float TickGain = .5f;
        private const float DroneGain = .35f;
        private const float VoicePriority = 180f; // low: gameplay cues win voice contention
        private static readonly float[] Accents = { 1f, .72f, .88f, .72f }; // 4/4 downbeat pattern

        public static bool IsEnabledSetting => PlayerPrefs.GetInt(EnabledPrefKey, 1) == 1;
        public static float VolumeSetting => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumePrefKey, DefaultVolume));

        public static void SetTensionMusicEnabled(bool enabled)
        {
            PlayerPrefs.SetInt(EnabledPrefKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void SetTensionMusicVolume(float volume)
        {
            PlayerPrefs.SetFloat(VolumePrefKey, Mathf.Clamp01(volume));
            PlayerPrefs.Save();
        }

        public bool TensionEnabled => IsEnabledSetting && !_noAudioEnv;
        public float TensionVolume => VolumeSetting;

        private ProceduralAudio _audio;
        private GameManager _game;
        private AudioMixerGroup _mixer;
        private readonly AudioSource[] _voices = new AudioSource[VoiceCount];
        private readonly GameObject[] _holders = new GameObject[VoiceCount];
        private readonly float[] _stopVolumes = new float[VoiceCount];
        private AudioSource _drone;
        private GameObject _droneHolder;
        private int _nextVoice;
        private float _pollTimer;
        private float _remaining = float.NaN;
        private float _beatTimer, _offbeatTimer, _stopElapsed, _stopDroneVolume, _swellElapsed;
        private int _beatIndex;
        private bool _active, _stopping, _noAudioEnv, _accessorsResolved, _missingAudioWarned;
        private float _duckApplied = -1f;

        private FieldInfo _roundTimerField;
        private PropertyInfo _roundTimerProp;

        private void Awake()
        {
            // Parity with the Horizon launcher convention; this project has no
            // env-var audio switch (sounds are gated by AudioListener.pause /
            // isActiveAndEnabled in ProceduralAudio.CanPlay, rechecked below).
            string env = Environment.GetEnvironmentVariable("HORIZON_NO_AUDIO");
            _noAudioEnv = env == "1" || string.Equals(env, "true", StringComparison.OrdinalIgnoreCase);
            _audio = GetComponent<ProceduralAudio>() ?? FindFirstObjectByType<ProceduralAudio>();
            if (_audio == null)
            {
                if (!_missingAudioWarned)
                {
                    _missingAudioWarned = true;
                    Debug.LogWarning("[RoundTensionMusic] ProceduralAudio nao encontrado; tensao desativada ate ele aparecer.");
                }
            }
            else
            {
                _mixer = _audio.EffectsMixer;
            }
        }

        internal void SetMixer(AudioMixerGroup group)
        {
            _mixer = group;
            if (_drone != null) _drone.outputAudioMixerGroup = group;
            foreach (var voice in _voices) if (voice != null) voice.outputAudioMixerGroup = group;
        }

        private void Update()
        {
            // Timer/phase polling is throttled; the stop fade is not, so the cut
            // at round end lands within one frame of the phase change poll.
            if (_pollTimer > 0f) _pollTimer -= Time.unscaledDeltaTime;
            else { _pollTimer = PollSeconds; PollState(); }

            if (_stopping)
            {
                TickStopFade(Time.unscaledDeltaTime);
            }
            else if (_active)
            {
                float dt = Time.deltaTime;
                _swellElapsed += dt;
                UpdateDrone(dt);
                TickSchedule(dt);
            }
        }

        private void PollState()
        {
            ResolveAudio();
            ResolveGame();

            // Volume 0 counts as off: silence the layer AND spare the ambience
            // duck. Master mute is AudioListener.volume (CS2_Set_Volume slider);
            // pause is AudioListener.pause / timeScale 0 (ProceduralAudio.CanPlay).
            bool allowed = _audio != null && _audio.isActiveAndEnabled && !AudioListener.pause
                && Time.timeScale > 0f && AudioListener.volume > .001f
                && !_noAudioEnv && IsEnabledSetting && VolumeSetting > .0001f;

            bool live = false, bombFinished = false;
            float remaining = float.NaN;
            if (_game != null)
            {
                live = _game.CurrentRoundPhase == GameManager.LocalRoundPhase.Live;
                var bomb = _game.ActiveBomb;
                if (bomb != null && !bomb.IsFinished)
                {
                    remaining = bomb.TimeRemaining; // planted: the fuse is the clock
                }
                else if (bomb != null)
                {
                    bombFinished = true; // exploded/defused: cut now, whatever follows
                }
                else
                {
                    remaining = ReadRoundTimer();
                }
            }
            _remaining = remaining;

            if (allowed && live && !bombFinished && RoundTensionCurve.InWindow(remaining))
            {
                if (!_active) BeginActive();
                _stopping = false;
                ApplyDuck(Mathf.Lerp(1f, .45f, RoundTensionCurve.Intensity(remaining)));
            }
            else
            {
                if (_active) BeginStop();
                else if (_duckApplied != 1f) { _duckApplied = -1f; ApplyDuck(1f); }
            }
        }

        // Entry swell is elapsed-based (not remaining-based) so re-entry
        // mid-window — pause resume, mute toggle, late C4 sync — swells in
        // instead of popping at the curve volume for that remaining time.
        private float SwellFactor => Mathf.Clamp01(_swellElapsed / .9f);

        private void BeginActive()
        {
            _active = true;
            _stopping = false;
            _stopElapsed = 0f;
            _swellElapsed = 0f;
            _beatIndex = 0;
            FireBeat(_remaining); // downbeat on entry; swell 0 keeps it silent
            float interval = RoundTensionCurve.IntervalFor(_remaining);
            _beatTimer = interval;
            _offbeatTimer = interval * .5f;
        }

        private void BeginStop()
        {
            _active = false;
            _stopping = true;
            _stopElapsed = 0f;
            for (int i = 0; i < VoiceCount; i++)
                _stopVolumes[i] = _voices[i] != null ? _voices[i].volume : 0f;
            _stopDroneVolume = _drone != null ? _drone.volume : 0f;
            _duckApplied = -1f; // force the restore below even at low duck values
            ApplyDuck(1f);
        }

        private void TickStopFade(float dt)
        {
            _stopElapsed += dt;
            float k = 1f - _stopElapsed / StopFadeSeconds;
            if (k <= 0f)
            {
                StopAllVoices();
                _stopping = false;
                return;
            }
            for (int i = 0; i < VoiceCount; i++)
                if (_voices[i] != null) _voices[i].volume = _stopVolumes[i] * k;
            if (_drone != null) _drone.volume = _stopDroneVolume * k;
        }

        private void TickSchedule(float dt)
        {
            if (dt <= 0f) return;
            float interval = RoundTensionCurve.IntervalFor(_remaining);
            _beatTimer -= dt;
            if (_beatTimer <= 0f)
            {
                FireBeat(_remaining);
                _beatIndex++;
                // Keep a small overshoot (C4BipController pattern): no burst after hitches.
                _beatTimer = Mathf.Max(interval * .5f, _beatTimer + interval);
            }
            if (RoundTensionCurve.TickOffBeat(_remaining))
            {
                _offbeatTimer -= dt;
                if (_offbeatTimer <= 0f)
                {
                    FireTick(_remaining, .8f);
                    _offbeatTimer = Mathf.Max(interval * .25f, _offbeatTimer + interval * .5f);
                }
            }
            else
            {
                _offbeatTimer = interval * .5f;
            }
        }

        private void FireBeat(float remaining)
        {
            if (_audio == null) return;
            float intensity = RoundTensionCurve.Intensity(remaining);
            float baseVolume = RoundTensionCurve.VolumeFor(remaining, VolumeSetting) * SwellFactor;
            float accent = Accents[Mathf.Abs(_beatIndex) % Accents.Length];
            // Final seconds: slightly stronger downbeat for "heartbeat" pressure, still bounded.
            float pulseScale = Mathf.Lerp(1f, 1.12f, intensity);
            PlayPulse(_audio.TensionPulseClip, RoundTensionCurve.PitchFor(remaining, false),
                baseVolume * PulseGain * accent * pulseScale);
            if (RoundTensionCurve.TickOnBeat(remaining)) FireTick(remaining, Mathf.Lerp(0.9f, 1.15f, intensity));
            // Last 2 seconds: add a faint secondary pulse for urgency without clipping.
            if (remaining <= 2.2f)
                PlayPulse(_audio.TensionPulseClip, Mathf.Clamp(RoundTensionCurve.PitchFor(remaining, false) * 1.08f, 0.5f, 2.5f),
                    baseVolume * 0.18f);
        }

        private void FireTick(float remaining, float scale)
        {
            if (_audio == null) return;
            float intensity = RoundTensionCurve.Intensity(remaining);
            PlayPulse(_audio.TensionTickClip, RoundTensionCurve.PitchFor(remaining, true),
                RoundTensionCurve.VolumeFor(remaining, VolumeSetting) * SwellFactor * TickGain * scale * Mathf.Lerp(1f, 1.1f, intensity));
        }

        private void UpdateDrone(float dt)
        {
            if (_audio == null) return;
            var clip = _audio.TensionDroneClip;
            if (clip == null) return;
            EnsureDrone();
            if (_drone == null) return;
            if (_drone.clip != clip) _drone.clip = clip;
            if (!_drone.isPlaying) _drone.Play();
            float pitchTarget = Mathf.Lerp(.9f, 1.32f, RoundTensionCurve.Intensity(_remaining));
            _drone.pitch = Mathf.MoveTowards(_drone.pitch, pitchTarget, dt * 1.5f);
            float volumeTarget = RoundTensionCurve.VolumeFor(_remaining, VolumeSetting) * SwellFactor * DroneGain;
            _drone.volume = Mathf.MoveTowards(_drone.volume, volumeTarget, dt * 2.5f);
        }

        private void PlayPulse(AudioClip clip, float pitch, float volume)
        {
            if (clip == null || volume <= .0001f || _audio == null) return;
            var voice = NextVoice();
            if (voice == null) return;
            voice.Stop();
            voice.clip = clip;
            voice.pitch = Mathf.Clamp(pitch, .5f, 2.5f);
            voice.volume = Mathf.Clamp01(volume);
            voice.Play();
        }

        private AudioSource NextVoice()
        {
            int steal = -1;
            for (int i = 0; i < VoiceCount; i++)
            {
                int slot = (_nextVoice + i) % VoiceCount;
                var voice = _voices[slot];
                if (voice == null || !voice.isPlaying)
                {
                    if (voice == null) voice = CreateVoice(slot);
                    _nextVoice = (slot + 1) % VoiceCount;
                    return voice;
                }
                if (steal < 0) steal = slot;
            }
            _nextVoice = (steal + 1) % VoiceCount;
            return _voices[steal];
        }

        private AudioSource CreateVoice(int slot)
        {
            // Same lazy pooled-holder pattern as ProceduralAudio.PlayVoice.
            var holder = new GameObject("Round tension voice");
            holder.transform.SetParent(transform, false);
            var voice = holder.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.loop = false;
            voice.spatialBlend = 0f;
            voice.dopplerLevel = 0f;
            voice.reverbZoneMix = 0f;
            voice.priority = (int)VoicePriority;
            voice.outputAudioMixerGroup = _mixer;
            _voices[slot] = voice;
            _holders[slot] = holder;
            return voice;
        }

        private void EnsureDrone()
        {
            if (_drone != null) return;
            _droneHolder = new GameObject("Round tension drone");
            _droneHolder.transform.SetParent(transform, false);
            _drone = _droneHolder.AddComponent<AudioSource>();
            _drone.playOnAwake = false;
            _drone.loop = true;
            _drone.spatialBlend = 0f;
            _drone.dopplerLevel = 0f;
            _drone.reverbZoneMix = 0f;
            _drone.priority = (int)(VoicePriority + 10f);
            _drone.pitch = .9f;
            _drone.volume = 0f;
            _drone.outputAudioMixerGroup = _mixer;
        }

        private void ApplyDuck(float duck)
        {
            if (_duckApplied >= 0f && Mathf.Abs(duck - _duckApplied) <= .02f) return;
            _duckApplied = duck;
            if (_audio != null) _audio.DuckAmbienceForTension(duck); // no-op without a soundscape
        }

        private void StopAllVoices()
        {
            foreach (var voice in _voices)
            {
                if (voice == null) continue;
                voice.Stop();
                voice.volume = 0f;
                voice.pitch = 1f;
            }
            if (_drone != null)
            {
                _drone.Stop();
                _drone.volume = 0f;
            }
            _beatTimer = _offbeatTimer = 0f;
        }

        private void ResolveAudio()
        {
            if (_audio == null)
                _audio = GetComponent<ProceduralAudio>() ?? FindFirstObjectByType<ProceduralAudio>();
            // Mixer may be null when ProceduralAudio lives on another GameObject
            // whose Awake has not run yet; pick it up (and retarget live voices)
            // once it appears.
            if (_audio != null && _mixer == null)
            {
                var mixer = _audio.EffectsMixer;
                if (mixer != null) SetMixer(mixer);
            }
        }

        private void ResolveGame()
        {
            if (_game != null) return;
            _game = FindFirstObjectByType<GameManager>();
            if (_game != null && !_accessorsResolved)
            {
                ResolveAccessors();
                _accessorsResolved = true;
            }
        }

        // GameManager has no public round-timer accessor today (_roundTimer is
        // private); CurrentRoundPhase and ActiveBomb are public and used
        // directly. The timer is read defensively by cached reflection — the
        // same member names host-migration already relies on — and any miss
        // yields NaN, i.e. silence, never a fabricated clock.
        private void ResolveAccessors()
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            Type type = typeof(GameManager);
            _roundTimerField = type.GetField("_roundTimer", flags) ?? type.GetField("RoundTimer", flags);
            if (_roundTimerField != null) return;
            foreach (string name in new[] { "RoundTimer", "RoundTimeRemaining", "TimeRemaining" })
            {
                var prop = type.GetProperty(name, flags);
                if (prop != null && prop.CanRead && prop.GetIndexParameters().Length == 0)
                {
                    _roundTimerProp = prop;
                    return;
                }
            }
        }

        private float ReadRoundTimer()
        {
            if (_game == null) return float.NaN;
            try
            {
                object value = _roundTimerField != null
                    ? _roundTimerField.GetValue(_game)
                    : _roundTimerProp?.GetValue(_game, null);
                if (value is float f) return f;
                if (value is int i) return i;
                if (value is double d) return (float)d;
            }
            catch
            {
                return float.NaN; // a renamed member must never break frame updates
            }
            return float.NaN;
        }

        private void OnDisable()
        {
            _active = false;
            _stopping = false;
            StopAllVoices();
            if (_audio != null) _audio.DuckAmbienceForTension(1f);
            _duckApplied = 1f;
        }

        private void OnDestroy()
        {
            if (_audio != null) _audio.DuckAmbienceForTension(1f);
            // Clips are shared/cached by ProceduralAudio: never Destroy them here.
            foreach (var holder in _holders) if (holder != null) Destroy(holder);
            if (_droneHolder != null) Destroy(_droneHolder);
            _drone = null;
        }
    }
}
