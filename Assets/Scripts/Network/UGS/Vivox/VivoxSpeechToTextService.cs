using System;
using System.Threading.Tasks;
using UnityEngine;

#if VIVOX && UNITY_SERVICES_VIVOX
using Unity.Services.Vivox;
#endif

namespace CS2Prototype.Network.UGS.Vivox
{
    /// <summary>
    /// Represents a speech-to-text transcription result produced by the Vivox bridge.
    /// </summary>
    public sealed class VivoxSpeechToTextResult
    {
        public bool Success { get; set; }
        public string Error { get; set; }
        public string Text { get; set; }
        public string ParticipantId { get; set; }
        public string ChannelName { get; set; }
        public bool IsFinal { get; set; }
        public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;

        public static VivoxSpeechToTextResult Failed(string error, string participantId = null, string channelName = null)
        {
            return new VivoxSpeechToTextResult
            {
                Success = false,
                Error = string.IsNullOrWhiteSpace(error) ? "Unknown speech-to-text error." : error,
                ParticipantId = participantId,
                ChannelName = channelName,
                Text = string.Empty,
                IsFinal = true,
                TimestampUtc = DateTime.UtcNow
            };
        }
    }

    /// <summary>
    /// Compile-safe bridge for Vivox speech-to-text functionality.
    /// The service is optional and gated by a feature flag; when Vivox STT APIs are unavailable,
    /// all operations behave as safe no-op stubs.
    /// </summary>
    public sealed class VivoxSpeechToTextService
    {
        public const string VivoxDefine = "VIVOX && UNITY_SERVICES_VIVOX";

        private bool _isEnabled;
        private bool _isTranscribing;

        /// <summary>Raised when a transcription result is produced.</summary>
        public event Action<VivoxSpeechToTextResult> TranscriptionReceived;

        /// <summary>Raised when transcription state changes.</summary>
        public event Action<bool> TranscriptionStateChanged;

        /// <summary>Raised when a speech-to-text operation fails.</summary>
        public event Action<string> SpeechToTextFailed;

        /// <summary>
        /// Feature flag. When false, the bridge remains inert and reports unavailable behavior.
        /// </summary>
        public bool IsEnabled
        {
            get => _isEnabled;
            set
            {
                if (_isEnabled == value)
                    return;

                _isEnabled = value;
                if (!_isEnabled && _isTranscribing)
                {
                    SetTranscribing(false);
                }
            }
        }

        /// <summary>
        /// Whether a real speech-to-text bridge is wired in this build. Always false
        /// today: Initialize/Start below are stubs even with the Vivox package present,
        /// so reporting availability from IsEnabled would lie to callers/UI.
        /// </summary>
        public bool IsAvailable => false;

        /// <summary>Whether transcription is currently active.</summary>
        public bool IsTranscribing => _isTranscribing;

        public VivoxSpeechToTextService(bool enabled = false)
        {
            _isEnabled = enabled;
        }

        /// <summary>
        /// Initializes the speech-to-text bridge. Safe to call when disabled or unavailable.
        /// </summary>
        public Task<bool> InitializeAsync()
        {
            if (!IsEnabled)
            {
                Debug.Log("[VivoxSpeechToTextService] Speech-to-text bridge is disabled by feature flag.");
                return Task.FromResult(false);
            }

#if VIVOX && UNITY_SERVICES_VIVOX
            try
            {
                // Vivox STT API wiring is intentionally isolated behind compile-time availability.
                // If a concrete STT API is added, initialize it here.
                Debug.LogWarning("[VivoxSpeechToTextService] Vivox package is present, but no speech-to-text API bridge is configured; using stub behavior.");
                SpeechToTextFailed?.Invoke("Vivox speech-to-text API is not available in this build.");
                return Task.FromResult(false);
            }
            catch (Exception ex)
            {
                string message = $"Vivox speech-to-text initialization failed: {ex.Message}";
                Debug.LogError($"[VivoxSpeechToTextService] {message}");
                SpeechToTextFailed?.Invoke(message);
                return Task.FromResult(false);
            }
#else
            const string unavailable = "Unity Vivox package is not available (Vivox defines not set). Speech-to-text bridge is stubbed.";
            Debug.LogWarning($"[VivoxSpeechToTextService] {unavailable}");
            SpeechToTextFailed?.Invoke(unavailable);
            return Task.FromResult(false);
#endif
        }

        /// <summary>
        /// Starts transcription for the specified channel/participant context.
        /// Returns false when the feature is disabled or the API is unavailable.
        /// </summary>
        public Task<bool> StartTranscriptionAsync(string channelName = null, string participantId = null)
        {
            if (!IsEnabled)
            {
                Debug.Log("[VivoxSpeechToTextService] StartTranscription ignored: feature flag is disabled.");
                return Task.FromResult(false);
            }

            if (_isTranscribing)
            {
                Debug.Log("[VivoxSpeechToTextService] Transcription is already active.");
                return Task.FromResult(true);
            }

#if VIVOX && UNITY_SERVICES_VIVOX
            try
            {
                // Stub bridge point: wire real Vivox STT start call when available.
                string message = "Vivox speech-to-text start requested, but no STT API bridge is configured.";
                Debug.LogWarning($"[VivoxSpeechToTextService] {message} channel='{channelName ?? string.Empty}', participant='{participantId ?? string.Empty}'.");
                SpeechToTextFailed?.Invoke(message);
                return Task.FromResult(false);
            }
            catch (Exception ex)
            {
                string message = $"Failed to start Vivox speech-to-text: {ex.Message}";
                Debug.LogError($"[VivoxSpeechToTextService] {message}");
                SpeechToTextFailed?.Invoke(message);
                return Task.FromResult(false);
            }
#else
            string unavailable = "Cannot start speech-to-text: Unity Vivox package is not available.";
            Debug.LogWarning($"[VivoxSpeechToTextService] {unavailable}");
            SpeechToTextFailed?.Invoke(unavailable);
            return Task.FromResult(false);
#endif
        }

        /// <summary>
        /// Stops active transcription. Safe no-op when not transcribing or unavailable.
        /// </summary>
        public Task<bool> StopTranscriptionAsync()
        {
            if (!_isTranscribing)
            {
                return Task.FromResult(true);
            }

#if VIVOX && UNITY_SERVICES_VIVOX
            try
            {
                // Stub bridge point: wire real Vivox STT stop call when available.
                SetTranscribing(false);
                return Task.FromResult(true);
            }
            catch (Exception ex)
            {
                string message = $"Failed to stop Vivox speech-to-text: {ex.Message}";
                Debug.LogError($"[VivoxSpeechToTextService] {message}");
                SpeechToTextFailed?.Invoke(message);
                return Task.FromResult(false);
            }
#else
            SetTranscribing(false);
            return Task.FromResult(true);
#endif
        }

        /// <summary>
        /// Clears local transcription state. Intended for shutdown/reset paths.
        /// </summary>
        public void Reset()
        {
            if (_isTranscribing)
            {
                SetTranscribing(false);
            }
        }

        private void SetTranscribing(bool value)
        {
            if (_isTranscribing == value)
                return;

            _isTranscribing = value;
            TranscriptionStateChanged?.Invoke(_isTranscribing);
        }
    }
}