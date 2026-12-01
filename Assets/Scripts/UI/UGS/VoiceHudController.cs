using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI.UGS
{
    public class VoiceHudController : MonoBehaviour
    {
        [Header("Local Voice")]
        [SerializeField] private GameObject localSpeakingIcon;
        [SerializeField] private Image localSpeakingImage;
        [SerializeField] private Color speakingColor = new Color(0.3f, 1f, 0.4f, 1f);
        [SerializeField] private Color mutedColor = new Color(0.8f, 0.2f, 0.2f, 1f);

        [Header("Remote Speakers")]
        [SerializeField] private Transform speakerListRoot;
        [SerializeField] private GameObject speakerEntryPrefab;
        [SerializeField] private int maxVisibleSpeakers = 8;

        private readonly Dictionary<string, GameObject> _speakerEntries = new Dictionary<string, GameObject>();
        private bool _localSpeaking;
        private bool _localMuted;

        public bool IsLocalSpeaking => _localSpeaking;
        public bool IsLocalMuted => _localMuted;

        private void Awake()
        {
            SetLocalSpeaking(false);
        }

        public void SetLocalSpeaking(bool speaking)
        {
            _localSpeaking = speaking;

            if (localSpeakingIcon != null)
            {
                localSpeakingIcon.SetActive(speaking || _localMuted);
            }

            if (localSpeakingImage != null)
            {
                localSpeakingImage.color = _localMuted ? mutedColor : speakingColor;
            }
        }

        public void SetLocalMuted(bool muted)
        {
            _localMuted = muted;
            SetLocalSpeaking(_localSpeaking);
        }

        public void SetSpeakerActive(string speakerId, string displayName, bool active)
        {
            if (string.IsNullOrEmpty(speakerId))
            {
                return;
            }

            if (!active)
            {
                RemoveSpeaker(speakerId);
                return;
            }

            if (_speakerEntries.TryGetValue(speakerId, out GameObject existing))
            {
                if (existing != null)
                {
                    existing.SetActive(true);
                    UpdateSpeakerLabel(existing, displayName);
                }

                return;
            }

            if (speakerListRoot == null || speakerEntryPrefab == null)
            {
                return;
            }

            if (_speakerEntries.Count >= maxVisibleSpeakers)
            {
                return;
            }

            GameObject entry = Instantiate(speakerEntryPrefab, speakerListRoot);
            entry.name = "VoiceSpeaker_" + speakerId;
            UpdateSpeakerLabel(entry, displayName);
            entry.SetActive(true);
            _speakerEntries[speakerId] = entry;
        }

        public void RemoveSpeaker(string speakerId)
        {
            if (string.IsNullOrEmpty(speakerId))
            {
                return;
            }

            if (_speakerEntries.TryGetValue(speakerId, out GameObject entry))
            {
                _speakerEntries.Remove(speakerId);
                if (entry != null)
                {
                    Destroy(entry);
                }
            }
        }

        public void ClearAllSpeakers()
        {
            foreach (KeyValuePair<string, GameObject> kvp in _speakerEntries)
            {
                if (kvp.Value != null)
                {
                    Destroy(kvp.Value);
                }
            }

            _speakerEntries.Clear();
        }

        private void OnDisable()
        {
            ClearAllSpeakers();
            SetLocalSpeaking(false);
        }

        private static void UpdateSpeakerLabel(GameObject entry, string displayName)
        {
            if (entry == null)
            {
                return;
            }

            Text label = entry.GetComponentInChildren<Text>(true);
            if (label != null && !string.IsNullOrEmpty(displayName))
            {
                label.text = displayName;
            }
        }
    }
}
