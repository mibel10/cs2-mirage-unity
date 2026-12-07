using System;
using UnityEngine;
using CS2Prototype.Audio;

namespace CS2Prototype.Core
{
    /// <summary>
    /// Planted C4 Bomb with accelerating CS2 beeps, pulsing red LED, and Hold [E] defuse support.
    /// </summary>
    public class PlantedBomb : MonoBehaviour
    {
        public float fuseDuration = 40f;
        public float defuseDuration = 5f;
        public string siteName = "A";
        public bool isAuthoritative = true;

        public float TimeRemaining { get; private set; }
        public float DefuseProgress { get; private set; }
        public bool IsDefusing { get; private set; }
        public bool IsFinished { get; private set; }
        internal bool IsPausedForReconnect { get; set; }

        public event Action OnExploded;
        public event Action OnDefused;

        private ProceduralAudio _audio;
        private Renderer _ledRenderer;
        private Material _bodyMat;
        private Material _ledMat;
        private C4BipController _bipController;
        private float _ledFlashTimer;
        private bool _defuseStartedSoundPlayed;

        public static PlantedBomb Spawn(Vector3 position, string site, float initialRemaining = -1f, bool authoritative = true)
        {
            GameObject root = new GameObject("PlantedC4");
            // The map or validated host coordinates already select the correct floor.
            root.transform.position = position;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = Vector3.up * .08f;
            body.transform.localScale = new Vector3(0.36f, 0.14f, 0.24f);
            Material bodyMat = new Material(shader);
            bodyMat.color = new Color(0.28f, 0.30f, 0.24f);
            body.GetComponent<Renderer>().sharedMaterial = bodyMat;

            GameObject led = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(led.GetComponent<Collider>());
            led.transform.SetParent(root.transform, false);
            led.transform.localPosition = new Vector3(0f, 0.17f, 0f);
            led.transform.localScale = Vector3.one * 0.09f;

            PlantedBomb bomb = root.AddComponent<PlantedBomb>();
            bomb.siteName = site;
            bomb.isAuthoritative = authoritative;
            if (initialRemaining > 0f) bomb.TimeRemaining = initialRemaining;
            bomb._bodyMat = bodyMat;
            bomb._ledRenderer = led.GetComponent<Renderer>();
            bomb._ledMat = new Material(shader);
            bomb._ledMat.color = Color.red;
            bomb._ledRenderer.sharedMaterial = bomb._ledMat;
            return bomb;
        }

        private void OnDestroy()
        {
            if (_bodyMat != null) Destroy(_bodyMat);
            if (_ledMat != null) Destroy(_ledMat);
        }

        private void Awake()
        {
            _audio = FindFirstObjectByType<ProceduralAudio>();
            TimeRemaining = fuseDuration;
            _bipController = new C4BipController { isLastTenSeconds = true };
        }

        private void Update()
        {
            if (IsFinished || IsPausedForReconnect) return;

            TimeRemaining = Mathf.Max(0f, TimeRemaining - Time.deltaTime);
            if (TimeRemaining <= 0f)
            {
                if (isAuthoritative)
                {
                    IsFinished = true;
                    _audio?.PlaySound(SoundType.BombExplode, 1.0f);
                    OnExploded?.Invoke();
                }
                return;
            }

            // Accelerating CS2 C4 beep interval driven by C4BipController
            if (_bipController != null)
            {
                float beep = _bipController.UpdateBeep(TimeRemaining, Time.deltaTime);
                if (beep > 0f)
                {
                    _ledFlashTimer = 0.08f;
                    _audio?.PlaySoundAtPoint(SoundType.BombBeep, transform.position, 0.85f);
                    _audio?.PlaySound(SoundType.BombBeep, 0.35f);
                }
            }

            if (_ledMat != null)
            {
                if (_ledFlashTimer > 0f)
                {
                    _ledFlashTimer -= Time.deltaTime;
                    _ledMat.color = new Color(1f, 0.15f, 0.10f);
                }
                else
                {
                    _ledMat.color = new Color(0.22f, 0.02f, 0.02f);
                }
            }
        }

        public void UpdateDefuse(bool holdingDefuseKey, float dt)
        {
            if (IsFinished) return;

            if (holdingDefuseKey)
            {
                IsDefusing = true;
                if (!_defuseStartedSoundPlayed)
                {
                    _defuseStartedSoundPlayed = true;
                    _audio?.PlaySound(SoundType.BombDefuseStart, 0.85f);
                    HandleDefuseAudioCue(started: true);
                }

                DefuseProgress += dt / defuseDuration;
                if (DefuseProgress >= 1f)
                {
                    DefuseProgress = 1f;
                    IsFinished = true;
                    IsDefusing = false;
                    _audio?.PlaySound(SoundType.BuySuccess, 0.9f);
                    OnDefused?.Invoke();
                }
            }
            else
            {
                if (IsDefusing)
                {
                    HandleDefuseAudioCue(started: false);
                }

                IsDefusing = false;
                DefuseProgress = 0f;
                _defuseStartedSoundPlayed = false;
            }
        }

        private void HandleDefuseAudioCue(bool started)
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            float distance = Vector3.Distance(cam.transform.position, transform.position);
            if (!FakeDefuseAudio.IsAudible(distance)) return;

            // Distinctive spatial cue when defuse starts/stops in audible range.
            _audio?.PlaySoundAtPoint(SoundType.BombDefuseStart, transform.position, started ? 0.9f : 0.7f);
        }
    }
}
