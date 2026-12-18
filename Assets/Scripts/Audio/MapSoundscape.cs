using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Audio;

namespace CS2Prototype.Audio
{
    /// <summary>One low-priority local ambience voice, independent of combat voices and network events.</summary>
    public sealed class MapSoundscape : MonoBehaviour
    {
        private const float BedVolume = .105f;
        private MapSoundscapeProfile.Palette _requested, _rendering, _playing, _failed;
        private Task<float[]> _render;
        private AudioSource _voice;
        private AudioLowPassFilter _filter;
        private float _cueUntil, _fade;
        private float _duck = 1f;
        private float _externalDuck = 1f, _externalDuckTarget = 1f;

        internal void SetMixer(AudioMixerGroup group)
        {
            if (_voice != null) _voice.outputAudioMixerGroup = group;
        }

        private void Awake()
        {
            _voice = gameObject.AddComponent<AudioSource>();
            _voice.playOnAwake = false;
            _voice.loop = true;
            _voice.volume = 0f;
            _voice.spatialBlend = 0f;
            _voice.dopplerLevel = 0f;
            _voice.reverbZoneMix = 0f;
            _voice.priority = 250;
            _filter = gameObject.AddComponent<AudioLowPassFilter>();
            _filter.cutoffFrequency = 16000f;
            _filter.lowpassResonanceQ = 1f;
        }

        internal void Select(string mapId)
        {
            var palette = MapSoundscapeProfile.ForMap(mapId);
            // A previously failed palette may be retried on the next Select (match
            // start/map sync); only skip when it is requested and not failed.
            if (_requested == palette && _failed != palette) return;
            _requested = palette;
            _failed = MapSoundscapeProfile.Palette.None;
            if (_requested != MapSoundscapeProfile.Palette.None) QueueRender();
        }

        internal void DuckForCue()
        {
            _cueUntil = Time.unscaledTime + .28f;
            _duck = Mathf.Min(_duck, .18f);
            if (_voice != null) _voice.volume = BedVolume * _fade * _duck * _externalDuck;
        }

        /// <summary>Sustained duck owned by RoundTensionMusic; smoothed in Update.</summary>
        internal void SetExternalDuck(float duck)
        {
            _externalDuckTarget = Mathf.Clamp(duck, .08f, 1f);
        }

        private void QueueRender()
        {
            if (_render != null || _requested == _playing || _requested == _failed || _requested == _rendering ||
                _requested == MapSoundscapeProfile.Palette.None) return;
            var next = _rendering = _requested;
            // Unity objects are only accessed on the main thread in Update.
            _render = Task.Run(() => MapSoundscapeProfile.Render(next));
        }

        private void Update()
        {
            if (_voice == null) return;
            float dt = Time.unscaledDeltaTime;
            float duckTarget = Time.unscaledTime < _cueUntil ? .18f : 1f;
            // Duck down fast for cues, recover smoothly so ambience doesn't "pump".
            float duckSpeed = _duck > duckTarget ? 10f : 1.6f;
            _duck = Mathf.MoveTowards(_duck, duckTarget, dt * duckSpeed);
            _fade = Mathf.MoveTowards(_fade, _playing == _requested && _voice.clip != null ? 1f : 0f,
                dt * (_playing == _requested ? 1.65f : 5f));
            _externalDuck = Mathf.MoveTowards(_externalDuck, _externalDuckTarget, dt * 2.5f);
            float targetVol = BedVolume * _fade * _duck * _externalDuck;
            _voice.volume = targetVol;
            if (_filter != null)
            {
                // When heavily ducked/tensioned, darken ambience a bit for clarity.
                float clarity = Mathf.Clamp01(_duck * _externalDuck);
                _filter.cutoffFrequency = Mathf.Lerp(2400f, 16000f, Mathf.SmoothStep(0f, 1f, clarity));
            }
            if (_playing != _requested && _fade <= 0f) StopVoice();

            if (_render == null || !_render.IsCompleted)
            {
                QueueRender();
                return;
            }
            if (!_render.IsCompletedSuccessfully)
            {
                Debug.LogWarning("Não foi possível gerar o ambiente do mapa: " + _render.Exception?.GetBaseException().Message);
                if (_rendering == _requested) _failed = _rendering;
                _render = null;
                QueueRender();
                return;
            }
            if (_rendering != _requested || _playing == _requested)
            {
                _render = null;
                QueueRender();
                return;
            }
            if (_voice.clip != null) return; // Let the previous map fade out before swapping.

            var pcm = _render.Result;
            _render = null;
            var clip = AudioClip.Create("Mirage ambience " + _rendering, pcm.Length, 1,
                MapSoundscapeProfile.SampleRate, false);
            if (!clip.SetData(pcm, 0))
            {
                Destroy(clip);
                _failed = _rendering;
                return;
            }
            _playing = _rendering;
            _voice.clip = clip;
            _voice.Play();
        }

        private void StopVoice()
        {
            _playing = MapSoundscapeProfile.Palette.None;
            _fade = 0f;
            // External duck is owned by RoundTensionMusic (restored to 1 on its
            // stop/disable/destroy); do not stomp its state on a palette swap.
            if (_voice == null || _voice.clip == null) return;
            _voice.Stop();
            _voice.volume = 0f;
            var clip = _voice.clip;
            _voice.clip = null;
            Destroy(clip);
        }

        private void OnDisable() => StopVoice();

        private void OnDestroy()
        {
            StopVoice();
            // Observe faults even if the scene disappears while pure PCM work is in flight.
            if (_render != null) _ = _render.ContinueWith(task => { _ = task.Exception; },
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
            if (_voice != null) Destroy(_voice);
        }
    }
}
