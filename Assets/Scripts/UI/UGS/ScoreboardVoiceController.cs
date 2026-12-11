using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.UI.UGS
{
    /// <summary>
    /// Manages per-player voice mute and volume controls for the scoreboard.
    /// Stores runtime voice state keyed by player identifier and raises events when state changes.
    /// </summary>
    [DisallowMultipleComponent]
    public class ScoreboardVoiceController : MonoBehaviour
    {
        [Serializable]
        public sealed class PlayerVoiceState
        {
            [SerializeField] private string playerId = string.Empty;
            [SerializeField] private bool isMuted;
            [SerializeField, Range(0f, 1f)] private float volume = 1f;

            public string PlayerId
            {
                get => playerId;
                internal set => playerId = value ?? string.Empty;
            }

            public bool IsMuted
            {
                get => isMuted;
                internal set => isMuted = value;
            }

            public float Volume
            {
                get => volume;
                internal set => volume = Mathf.Clamp01(value);
            }

            public PlayerVoiceState()
            {
            }

            public PlayerVoiceState(string playerId, bool isMuted = false, float volume = 1f)
            {
                PlayerId = playerId;
                IsMuted = isMuted;
                Volume = volume;
            }

            public PlayerVoiceState Clone()
            {
                return new PlayerVoiceState(PlayerId, IsMuted, Volume);
            }
        }

        public readonly struct PlayerVoiceChangedEventArgs
        {
            public PlayerVoiceChangedEventArgs(string playerId, bool isMuted, float volume)
            {
                PlayerId = playerId ?? string.Empty;
                IsMuted = isMuted;
                Volume = Mathf.Clamp01(volume);
            }

            public string PlayerId { get; }
            public bool IsMuted { get; }
            public float Volume { get; }
        }

        [Header("Defaults")]
        [SerializeField, Range(0f, 1f)] private float defaultVolume = 1f;
        [SerializeField] private bool defaultMuted;

        private readonly Dictionary<string, PlayerVoiceState> _statesByPlayerId = new Dictionary<string, PlayerVoiceState>(StringComparer.Ordinal);

        /// <summary>Raised whenever a player's mute or volume state changes.</summary>
        public event Action<PlayerVoiceChangedEventArgs> PlayerVoiceChanged;

        /// <summary>Raised when a player voice state is created/registered.</summary>
        public event Action<string> PlayerRegistered;

        /// <summary>Raised when a player voice state is removed/unregistered.</summary>
        public event Action<string> PlayerUnregistered;

        public float DefaultVolume
        {
            get => Mathf.Clamp01(defaultVolume);
            set => defaultVolume = Mathf.Clamp01(value);
        }

        public bool DefaultMuted
        {
            get => defaultMuted;
            set => defaultMuted = value;
        }

        public int PlayerCount => _statesByPlayerId.Count;

        /// <summary>
        /// Ensures a player has a voice state entry. Creates one using defaults when missing.
        /// </summary>
        public PlayerVoiceState RegisterPlayer(string playerId)
        {
            if (!TryNormalizePlayerId(playerId, out string normalizedPlayerId))
            {
                Debug.LogWarning("[ScoreboardVoiceController] Cannot register player: playerId is null or empty.");
                return null;
            }

            if (_statesByPlayerId.TryGetValue(normalizedPlayerId, out PlayerVoiceState existingState))
            {
                return existingState.Clone();
            }

            PlayerVoiceState state = new PlayerVoiceState(normalizedPlayerId, DefaultMuted, DefaultVolume);
            _statesByPlayerId.Add(normalizedPlayerId, state);
            PlayerRegistered?.Invoke(normalizedPlayerId);
            RaiseVoiceChanged(state);
            return state.Clone();
        }

        /// <summary>
        /// Removes a player's voice state entry.
        /// </summary>
        public bool UnregisterPlayer(string playerId)
        {
            if (!TryNormalizePlayerId(playerId, out string normalizedPlayerId))
            {
                return false;
            }

            if (!_statesByPlayerId.Remove(normalizedPlayerId))
            {
                return false;
            }

            PlayerUnregistered?.Invoke(normalizedPlayerId);
            return true;
        }

        /// <summary>
        /// Returns true when the player has a tracked voice state.
        /// </summary>
        public bool HasPlayer(string playerId)
        {
            return TryNormalizePlayerId(playerId, out string normalizedPlayerId) &&
                   _statesByPlayerId.ContainsKey(normalizedPlayerId);
        }

        /// <summary>
        /// Gets a copy of the player's current voice state.
        /// </summary>
        public bool TryGetPlayerState(string playerId, out PlayerVoiceState state)
        {
            state = null;
            if (!TryGetStateInternal(playerId, out PlayerVoiceState existingState))
            {
                return false;
            }

            state = existingState.Clone();
            return true;
        }

        /// <summary>
        /// Returns true when the player is muted. Unknown players are treated as default-muted.
        /// </summary>
        public bool IsPlayerMuted(string playerId)
        {
            return TryGetStateInternal(playerId, out PlayerVoiceState state) ? state.IsMuted : DefaultMuted;
        }

        /// <summary>
        /// Returns the player's volume in [0,1]. Unknown players return the default volume.
        /// </summary>
        public float GetPlayerVolume(string playerId)
        {
            return TryGetStateInternal(playerId, out PlayerVoiceState state) ? state.Volume : DefaultVolume;
        }

        /// <summary>
        /// Sets the mute state for a player, creating a state entry if needed.
        /// </summary>
        public void SetPlayerMuted(string playerId, bool muted)
        {
            PlayerVoiceState state = GetOrCreateState(playerId);
            if (state == null || state.IsMuted == muted)
            {
                return;
            }

            state.IsMuted = muted;
            RaiseVoiceChanged(state);
        }

        /// <summary>
        /// Toggles the mute state for a player, creating a state entry if needed.
        /// </summary>
        public bool TogglePlayerMuted(string playerId)
        {
            PlayerVoiceState state = GetOrCreateState(playerId);
            if (state == null)
            {
                return DefaultMuted;
            }

            state.IsMuted = !state.IsMuted;
            RaiseVoiceChanged(state);
            return state.IsMuted;
        }

        /// <summary>
        /// Sets the player volume in [0,1], creating a state entry if needed.
        /// </summary>
        public void SetPlayerVolume(string playerId, float volume)
        {
            PlayerVoiceState state = GetOrCreateState(playerId);
            if (state == null)
            {
                return;
            }

            float clampedVolume = Mathf.Clamp01(volume);
            if (Mathf.Approximately(state.Volume, clampedVolume))
            {
                state.Volume = clampedVolume;
                return;
            }

            state.Volume = clampedVolume;
            RaiseVoiceChanged(state);
        }

        /// <summary>
        /// Sets mute and volume together, creating a state entry if needed.
        /// </summary>
        public void SetPlayerVoiceState(string playerId, bool muted, float volume)
        {
            PlayerVoiceState state = GetOrCreateState(playerId);
            if (state == null)
            {
                return;
            }

            float clampedVolume = Mathf.Clamp01(volume);
            bool changed = state.IsMuted != muted || !Mathf.Approximately(state.Volume, clampedVolume);
            if (!changed)
            {
                state.Volume = clampedVolume;
                return;
            }

            state.IsMuted = muted;
            state.Volume = clampedVolume;
            RaiseVoiceChanged(state);
        }

        /// <summary>
        /// Resets a player to default voice settings. Creates the state if needed.
        /// </summary>
        public void ResetPlayerToDefaults(string playerId)
        {
            SetPlayerVoiceState(playerId, DefaultMuted, DefaultVolume);
        }

        /// <summary>
        /// Copies all known player IDs into the provided buffer. The buffer is cleared first.
        /// </summary>
        public void GetPlayerIds(List<string> results)
        {
            if (results == null)
            {
                return;
            }

            results.Clear();
            foreach (KeyValuePair<string, PlayerVoiceState> pair in _statesByPlayerId)
            {
                results.Add(pair.Key);
            }
        }

        /// <summary>
        /// Returns a snapshot copy of all tracked player voice states.
        /// </summary>
        public List<PlayerVoiceState> GetAllPlayerStates()
        {
            List<PlayerVoiceState> states = new List<PlayerVoiceState>(_statesByPlayerId.Count);
            foreach (KeyValuePair<string, PlayerVoiceState> pair in _statesByPlayerId)
            {
                if (pair.Value != null)
                {
                    states.Add(pair.Value.Clone());
                }
            }

            return states;
        }

        /// <summary>
        /// Re-raises <see cref="PlayerVoiceChanged"/> for one tracked player, if any.
        /// Callers that (re)enter a voice channel should invoke this for each member
        /// present so mute/volume changes made before the channel was active are applied.
        /// </summary>
        public void ReplayPlayerVoiceState(string playerId)
        {
            if (TryGetStateInternal(playerId, out PlayerVoiceState state))
            {
                RaiseVoiceChanged(state);
            }
        }

        /// <summary>
        /// Re-raises <see cref="PlayerVoiceChanged"/> for every tracked player.
        /// The voice coordinator should call this after entering/switching a channel
        /// (and for members already present) to replay mute/volume state that was
        /// set while no channel was active and therefore discarded by consumers.
        /// </summary>
        public void ReplayAllPlayerVoiceStates()
        {
            // Snapshot first: handlers may register new players while replaying.
            List<PlayerVoiceState> states = GetAllPlayerStates();
            for (int i = 0; i < states.Count; i++)
            {
                RaiseVoiceChanged(states[i]);
            }
        }

        /// <summary>
        /// Removes all tracked player voice states.
        /// </summary>
        public void ClearAllPlayers()
        {
            if (_statesByPlayerId.Count == 0)
            {
                return;
            }

            if (PlayerUnregistered != null)
            {
                List<string> playerIds = new List<string>(_statesByPlayerId.Keys);
                _statesByPlayerId.Clear();
                for (int i = 0; i < playerIds.Count; i++)
                {
                    PlayerUnregistered.Invoke(playerIds[i]);
                }

                return;
            }

            _statesByPlayerId.Clear();
        }

        private PlayerVoiceState GetOrCreateState(string playerId)
        {
            if (!TryNormalizePlayerId(playerId, out string normalizedPlayerId))
            {
                Debug.LogWarning("[ScoreboardVoiceController] Cannot access player voice state: playerId is null or empty.");
                return null;
            }

            if (_statesByPlayerId.TryGetValue(normalizedPlayerId, out PlayerVoiceState state))
            {
                return state;
            }

            state = new PlayerVoiceState(normalizedPlayerId, DefaultMuted, DefaultVolume);
            _statesByPlayerId.Add(normalizedPlayerId, state);
            PlayerRegistered?.Invoke(normalizedPlayerId);
            RaiseVoiceChanged(state);
            return state;
        }

        private bool TryGetStateInternal(string playerId, out PlayerVoiceState state)
        {
            state = null;
            if (!TryNormalizePlayerId(playerId, out string normalizedPlayerId))
            {
                return false;
            }

            return _statesByPlayerId.TryGetValue(normalizedPlayerId, out state) && state != null;
        }

        private static bool TryNormalizePlayerId(string playerId, out string normalizedPlayerId)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                normalizedPlayerId = string.Empty;
                return false;
            }

            normalizedPlayerId = playerId.Trim();
            return normalizedPlayerId.Length > 0;
        }

        private void RaiseVoiceChanged(PlayerVoiceState state)
        {
            if (state == null)
            {
                return;
            }

            PlayerVoiceChanged?.Invoke(new PlayerVoiceChangedEventArgs(state.PlayerId, state.IsMuted, state.Volume));
        }
    }
}
