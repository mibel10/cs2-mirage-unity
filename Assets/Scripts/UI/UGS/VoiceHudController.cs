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
        private readonly Dictionary<string, string> _knownSpeakers = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _pendingSpeakers = new Dictionary<string, string>();
        private bool _localSpeaking;
        private bool _localMuted;

        public bool IsLocalSpeaking => _localSpeaking;
        public bool IsLocalMuted => _localMuted;

        private void Awake()
        {
            SetLocalSpeaking(false);
        }

        private void OnEnable()
        {
            RebuildSpeakerEntries();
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

            _knownSpeakers[speakerId] = displayName ?? string.Empty;

            if (_speakerEntries.TryGetValue(speakerId, out GameObject existing))
            {
                if (existing != null)
                {
                    existing.SetActive(true);
                    UpdateSpeakerLabel(existing, displayName);
                    return;
                }

                // Entry was destroyed externally: drop the stale slot and recreate below.
                _speakerEntries.Remove(speakerId);
            }

            if (speakerListRoot == null || speakerEntryPrefab == null)
            {
                return;
            }

            if (_speakerEntries.Count >= Mathf.Max(0, maxVisibleSpeakers))
            {
                _pendingSpeakers[speakerId] = displayName ?? string.Empty;
                return;
            }

            _pendingSpeakers.Remove(speakerId);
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

            _knownSpeakers.Remove(speakerId);
            _pendingSpeakers.Remove(speakerId);

            if (_speakerEntries.TryGetValue(speakerId, out GameObject entry))
            {
                _speakerEntries.Remove(speakerId);
                if (entry != null)
                {
                    Destroy(entry);
                }
            }

            PromotePendingSpeakers();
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
            _knownSpeakers.Clear();
            _pendingSpeakers.Clear();
        }

        private void PromotePendingSpeakers()
        {
            if (speakerListRoot == null || speakerEntryPrefab == null)
            {
                return;
            }

            while (_pendingSpeakers.Count > 0 && _speakerEntries.Count < Mathf.Max(0, maxVisibleSpeakers))
            {
                string nextId = null;
                string nextName = null;
                foreach (KeyValuePair<string, string> kvp in _pendingSpeakers)
                {
                    nextId = kvp.Key;
                    nextName = kvp.Value;
                    break;
                }

                if (nextId == null)
                {
                    break;
                }

                SetSpeakerActive(nextId, nextName, true);
            }
        }

        private void RebuildSpeakerEntries()
        {
            // Snapshot first: SetSpeakerActive mutates the pending/known dictionaries.
            var snapshot = new List<KeyValuePair<string, string>>(_knownSpeakers);
            _pendingSpeakers.Clear();
            for (int i = 0; i < snapshot.Count; i++)
            {
                SetSpeakerActive(snapshot[i].Key, snapshot[i].Value, true);
            }
        }

        private void OnDisable()
        {
            // Destroy the visible entries but keep known/pending speaker state so
            // OnEnable can rebuild the list (ClearAllSpeakers remains the explicit reset).
            foreach (KeyValuePair<string, GameObject> kvp in _speakerEntries)
            {
                if (kvp.Value != null)
                {
                    Destroy(kvp.Value);
                }
            }

            _speakerEntries.Clear();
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
