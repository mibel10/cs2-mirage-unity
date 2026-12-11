using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.Network.UGS.Vivox
{
    /// <summary>
    /// Tracks per-player Vivox participant state (speaking, mute-for-me, volume).
    /// Compile-safe when Unity Vivox package/services are unavailable.
    /// </summary>
    public sealed class VivoxParticipantService
    {
        /// <summary>
        /// Snapshot of a tracked participant.
        /// </summary>
        public sealed class ParticipantInfo
        {
            public string PlayerId { get; set; } = string.Empty;
            public string DisplayName { get; set; } = string.Empty;
            public bool IsSpeaking { get; set; }
            public bool IsMutedForMe { get; set; }
            public float Volume { get; set; } = 1f;
        }

        /// <summary>Raised when a participant is tracked/added.</summary>
        public event Action<string> ParticipantJoined;

        /// <summary>Raised when a participant is removed/untracked.</summary>
        public event Action<string> ParticipantLeft;

        /// <summary>Raised when a participant speaking state changes. Args: (playerId, isSpeaking).</summary>
        public event Action<string, bool> ParticipantSpeakingChanged;

        /// <summary>Raised when local mute-for-me state changes for a participant. Args: (playerId, isMutedForMe).</summary>
        public event Action<string, bool> ParticipantMutedForMeChanged;

        /// <summary>Raised when local volume changes for a participant. Args: (playerId, volume01).</summary>
        public event Action<string, float> ParticipantVolumeChanged;

        private readonly Dictionary<string, ParticipantInfo> _participants = new Dictionary<string, ParticipantInfo>(StringComparer.Ordinal);

        /// <summary>Number of tracked participants.</summary>
        public int Count => _participants.Count;

        /// <summary>
        /// Returns true if a participant is tracked for the given player id.
        /// </summary>
        public bool HasParticipant(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                return false;
            }

            return _participants.ContainsKey(playerId);
        }

        /// <summary>
        /// Gets a tracked participant snapshot by player id, or null if not found.
        /// </summary>
        public ParticipantInfo GetParticipant(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                return null;
            }

            // Return a copy so external mutation cannot bypass the change events.
            return _participants.TryGetValue(playerId, out ParticipantInfo info) ? SnapshotOf(info) : null;
        }

        private static ParticipantInfo SnapshotOf(ParticipantInfo info)
        {
            return new ParticipantInfo
            {
                PlayerId = info.PlayerId,
                DisplayName = info.DisplayName,
                IsSpeaking = info.IsSpeaking,
                IsMutedForMe = info.IsMutedForMe,
                Volume = info.Volume
            };
        }

        /// <summary>
        /// Gets all tracked participants.
        /// </summary>
        public IReadOnlyCollection<ParticipantInfo> GetParticipants()
        {
            // Snapshot copy: enumerating the live dictionary while a callback
            // upserts/removes would throw.
            var snapshot = new List<ParticipantInfo>(_participants.Count);
            foreach (ParticipantInfo info in _participants.Values)
                snapshot.Add(SnapshotOf(info));
            return snapshot;
        }

        /// <summary>
        /// Adds or updates a tracked participant entry (local tracking cache).
        /// </summary>
        public void UpsertParticipant(string playerId, string displayName = null, bool isSpeaking = false, bool isMutedForMe = false, float volume = 1f)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                Debug.LogWarning("[VivoxParticipantService] UpsertParticipant ignored: playerId is null/empty.");
                return;
            }

            bool isNew = !_participants.ContainsKey(playerId);
            if (isNew)
            {
                _participants[playerId] = new ParticipantInfo
                {
                    PlayerId = playerId,
                    DisplayName = string.IsNullOrWhiteSpace(displayName) ? playerId : displayName,
                    IsSpeaking = isSpeaking,
                    IsMutedForMe = isMutedForMe,
                    Volume = Mathf.Clamp01(volume)
                };
                ParticipantJoined?.Invoke(playerId);
                return;
            }

            ParticipantInfo existing = _participants[playerId];
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                existing.DisplayName = displayName;
            }

            float clampedVolume = Mathf.Clamp01(volume);
            bool speakingChanged = existing.IsSpeaking != isSpeaking;
            bool mutedChanged = existing.IsMutedForMe != isMutedForMe;
            bool volumeChanged = !Mathf.Approximately(existing.Volume, clampedVolume);

            existing.IsSpeaking = isSpeaking;
            existing.IsMutedForMe = isMutedForMe;
            existing.Volume = clampedVolume;

            // Fire only on actual change so subscribers never miss a transition
            // (previously an upsert silently reset speaking/mute/volume).
            if (speakingChanged)
                ParticipantSpeakingChanged?.Invoke(playerId, isSpeaking);
            if (mutedChanged)
                ParticipantMutedForMeChanged?.Invoke(playerId, isMutedForMe);
            if (volumeChanged)
                ParticipantVolumeChanged?.Invoke(playerId, clampedVolume);
        }

        /// <summary>
        /// Removes a tracked participant.
        /// </summary>
        public bool RemoveParticipant(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                return false;
            }

            if (!_participants.Remove(playerId))
            {
                return false;
            }

            ParticipantLeft?.Invoke(playerId);
            return true;
        }

        /// <summary>
        /// Updates speaking state for a tracked participant.
        /// </summary>
        public void SetSpeaking(string playerId, bool isSpeaking)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                return;
            }

            // Same create-on-demand policy as SetMutedForMe/SetVolume: a speaking
            // callback that arrives before the join tracking still creates the
            // participant (and fires Joined) instead of being silently dropped.
            if (!_participants.TryGetValue(playerId, out ParticipantInfo info))
            {
                info = new ParticipantInfo
                {
                    PlayerId = playerId,
                    DisplayName = playerId,
                    IsSpeaking = isSpeaking
                };
                _participants[playerId] = info;
                ParticipantJoined?.Invoke(playerId);
                ParticipantSpeakingChanged?.Invoke(playerId, isSpeaking);
                return;
            }

            if (info.IsSpeaking == isSpeaking)
            {
                return;
            }

            info.IsSpeaking = isSpeaking;
            ParticipantSpeakingChanged?.Invoke(playerId, isSpeaking);
        }

        /// <summary>
        /// Sets local mute-for-me state for a participant.
        /// </summary>
        public void SetMutedForMe(string playerId, bool muted)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                Debug.LogWarning("[VivoxParticipantService] SetMutedForMe ignored: playerId is null/empty.");
                return;
            }

            if (!_participants.TryGetValue(playerId, out ParticipantInfo info))
            {
                info = new ParticipantInfo
                {
                    PlayerId = playerId,
                    DisplayName = playerId,
                    IsMutedForMe = muted
                };
                _participants[playerId] = info;
                ParticipantJoined?.Invoke(playerId);
                ParticipantMutedForMeChanged?.Invoke(playerId, muted);
                return;
            }

            if (info.IsMutedForMe == muted)
            {
                return;
            }

            info.IsMutedForMe = muted;
            ParticipantMutedForMeChanged?.Invoke(playerId, muted);
        }

        /// <summary>
        /// Sets local volume (0..1) for a participant.
        /// </summary>
        public void SetVolume(string playerId, float volume01)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                Debug.LogWarning("[VivoxParticipantService] SetVolume ignored: playerId is null/empty.");
                return;
            }

            float clamped = Mathf.Clamp01(volume01);

            if (!_participants.TryGetValue(playerId, out ParticipantInfo info))
            {
                info = new ParticipantInfo
                {
                    PlayerId = playerId,
                    DisplayName = playerId,
                    Volume = clamped
                };
                _participants[playerId] = info;
                ParticipantJoined?.Invoke(playerId);
                ParticipantVolumeChanged?.Invoke(playerId, clamped);
                return;
            }

            if (Mathf.Approximately(info.Volume, clamped))
            {
                return;
            }

            info.Volume = clamped;
            ParticipantVolumeChanged?.Invoke(playerId, clamped);
        }

        /// <summary>
        /// Clears all tracked participants.
        /// </summary>
        public void Clear()
        {
            if (_participants.Count == 0)
            {
                return;
            }

            List<string> ids = new List<string>(_participants.Keys);
            _participants.Clear();

            for (int i = 0; i < ids.Count; i++)
            {
                ParticipantLeft?.Invoke(ids[i]);
            }
        }
    }
}