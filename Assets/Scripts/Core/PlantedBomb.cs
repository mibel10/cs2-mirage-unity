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
        private bool _pausedForReconnect;
        private double _fuseDeadline, _pausedAt;
        internal bool IsPausedForReconnect
        {
            get => _pausedForReconnect;
            set
            {
                if (value == _pausedForReconnect) return;
                double now = Time.timeAsDouble;
                if (value) _pausedAt = now;
                else _fuseDeadline += Math.Max(0d, now - _pausedAt);
                _pausedForReconnect = value;
            }
        }

        public event Action OnExploded;
        public event Action OnDefused;

        private ProceduralAudio _audio;
        private Renderer _ledRenderer;
        private Material _bodyMat;
        private Material _ledMat;
        private C4BipController _bipController;
        private float _ledFlashTimer;
        private bool _defuseStartedSoundPlayed;
        private int _defuserToken;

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
            led.transform.localScale = Vector3.one * 0.032f;

            PlantedBomb bomb = root.AddComponent<PlantedBomb>();
            bomb.siteName = site;
            bomb.isAuthoritative = authoritative;
            if (initialRemaining >= 0f && float.IsFinite(initialRemaining))
                bomb.TimeRemaining = Mathf.Clamp(initialRemaining, 0f, bomb.fuseDuration);
            bomb._fuseDeadline = Time.timeAsDouble + bomb.TimeRemaining;
            bomb._bodyMat = bodyMat;
            bomb._ledRenderer = led.GetComponent<Renderer>();
            bomb._ledMat = new Material(shader);
            bomb._ledMat.color = Color.red;
            bomb._ledRenderer.sharedMaterial = bomb._ledMat;
            bomb.BuildDeviceDetails(root.transform,bodyMat,bomb._ledMat);
            return bomb;
        }

        private void BuildDeviceDetails(Transform root,Material body,Material indicator)
        {
            Detail("Keypad backing",new Vector3(.065f,.158f,0),new Vector3(.12f,.018f,.16f),body);
            for(int row=0;row<4;row++)
                for(int column=0;column<3;column++)
                    Detail("Key "+(row*3+column),new Vector3(.033f+column*.025f,.172f,-.048f+row*.030f),new Vector3(.017f,.008f,.019f),indicator);
            Detail("Device display",new Vector3(-.08f,.16f,.015f),new Vector3(.11f,.012f,.065f),indicator);
            for(int i=0;i<3;i++)
                Detail("Arming conduit",new Vector3(-.08f+i*.04f,.145f,-.093f),new Vector3(.012f,.022f,.04f),body);
            void Detail(string label,Vector3 position,Vector3 size,Material material)
            {
                var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=label;g.transform.SetParent(root,false);
                g.transform.localPosition=position;g.transform.localScale=size;g.GetComponent<Renderer>().sharedMaterial=material;
                var collider=g.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
            }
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
            _fuseDeadline = Time.timeAsDouble + TimeRemaining;
            _bipController = new C4BipController { isLastTenSeconds = true };
        }

        private void Update()
        {
            if (IsFinished || IsPausedForReconnect) return;

            TimeRemaining = isAuthoritative
                ? (float)Math.Max(0d, _fuseDeadline - Time.timeAsDouble)
                : Mathf.Max(0f, TimeRemaining - Time.deltaTime);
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
                float beep = _bipController.UpdateBeep(TimeRemaining, Time.deltaTime, fuseDuration);
                if (beep > 0f)
                {
                    _ledFlashTimer = 0.08f;
                    _audio?.PlaySoundAtPoint(SoundType.BombBeep, transform.position, 0.85f);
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

        public void UpdateDefuse(bool holdingDefuseKey, float dt, int defuserToken = 0)
        {
            if (IsFinished || !isAuthoritative || IsPausedForReconnect || Time.timeAsDouble >= _fuseDeadline ||
                !BombInteractionRules.Finite(dt) || dt < 0) return;
            if(IsDefusing && _defuserToken != defuserToken)return;
            if(holdingDefuseKey)_defuserToken=defuserToken;

            if (holdingDefuseKey)
            {
                IsDefusing = true;
                if (!_defuseStartedSoundPlayed)
                {
                    _defuseStartedSoundPlayed = true;
                    _audio?.PlaySound(SoundType.BombDefuseStart, 0.85f);
                    HandleDefuseAudioCue(started: true);
                }

                DefuseProgress = BombInteractionRules.Advance(DefuseProgress,true,dt,defuseDuration);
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

        internal void SetAuthoritativeDefuse(float progress,bool holding)
        {
            if (!isAuthoritative || IsFinished || IsPausedForReconnect || Time.timeAsDouble >= _fuseDeadline) return;
            ApplyDefusePresentation(progress,holding);
            if(holding&&DefuseProgress>=1)
            {
                IsFinished=true;IsDefusing=false;
                _audio?.PlaySound(SoundType.BuySuccess,.9f);
                OnDefused?.Invoke();
            }
        }

        internal void ApplyDefusePresentation(float progress,bool holding)
        {
            if(IsFinished||!BombInteractionRules.Finite(progress))return;
            if(holding&&!IsDefusing){_audio?.PlaySoundAtPoint(SoundType.BombDefuseStart,transform.position,.85f);}
            else if(!holding&&IsDefusing)HandleDefuseAudioCue(false);
            IsDefusing=holding;DefuseProgress=holding?Mathf.Clamp01(progress):0;
        }

        internal void ApplyHostClock(float remaining)
        {
            if (isAuthoritative || !float.IsFinite(remaining) || remaining < 0 || remaining > fuseDuration) return;
            TimeRemaining = remaining;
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
