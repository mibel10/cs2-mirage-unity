using System;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI.UGS
{
    public class MainMenuVoiceSettingsController : MonoBehaviour
    {
        [Header("Voice Settings")]
        [SerializeField] private Toggle voiceEnabledToggle;
        [SerializeField] private Toggle pushToTalkToggle;
        [SerializeField] private Toggle sttEnabledToggle;
        [SerializeField] private Slider voiceVolumeSlider;
        [SerializeField] private Slider micSensitivitySlider;
        [SerializeField] private Text voiceStatusText;

        [Header("Optional References")]
        [SerializeField] private GameObject settingsRoot;

        private const string SttPrefKey = "CS2_Vivox_SttOptIn";
        private const string VoicePrefKey = "CS2_Vivox_Enabled";
        private const string PttPrefKey = "CS2_Vivox_Ptt";
        private const string VoiceVolumePrefKey = "CS2_Vivox_Volume";
        private const string MicSensitivityPrefKey = "CS2_Vivox_MicSensitivity";

        /// <summary>Raised when the STT toggle changes, so the voice coordinator can apply it live.</summary>
        public event Action<bool> SttEnabledChanged;

        public static float SavedVoiceVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(VoiceVolumePrefKey, 1f));
        public static float SavedMicSensitivity => Mathf.Clamp01(PlayerPrefs.GetFloat(MicSensitivityPrefKey, 0.5f));

        public static bool SavedVoiceEnabled => PlayerPrefs.GetInt(VoicePrefKey, 0) == 1;
        public static bool SavedPushToTalk => PlayerPrefs.GetInt(PttPrefKey, 1) == 1;
        public static void StoreVoiceEnabled(bool enabled)
        {
            PlayerPrefs.SetInt(VoicePrefKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void SetTeamVoiceEnabled(bool enabled)
        {
            voiceEnabledToggle?.SetIsOnWithoutNotify(enabled);
            StoreVoiceEnabled(enabled);
            RefreshStatus();
        }

        public bool IsVoiceEnabled => voiceEnabledToggle != null ? voiceEnabledToggle.isOn : PlayerPrefs.GetInt(VoicePrefKey, 0) == 1;
        public bool IsPushToTalkEnabled => pushToTalkToggle != null ? pushToTalkToggle.isOn : PlayerPrefs.GetInt(PttPrefKey, 1) == 1;
        public bool IsSttEnabled => sttEnabledToggle != null
            ? sttEnabledToggle.isOn
            : PlayerPrefs.GetInt(SttPrefKey, 0) == 1;
        public float VoiceVolume => voiceVolumeSlider != null ? Mathf.Clamp01(voiceVolumeSlider.value) : SavedVoiceVolume;
        public float MicSensitivity => micSensitivitySlider != null ? Mathf.Clamp01(micSensitivitySlider.value) : SavedMicSensitivity;

        private void Awake()
        {
            voiceEnabledToggle?.SetIsOnWithoutNotify(PlayerPrefs.GetInt(VoicePrefKey, 0) == 1);
            pushToTalkToggle?.SetIsOnWithoutNotify(PlayerPrefs.GetInt(PttPrefKey, 1) == 1);
            sttEnabledToggle?.SetIsOnWithoutNotify(PlayerPrefs.GetInt(SttPrefKey, 0) == 1);
            voiceVolumeSlider?.SetValueWithoutNotify(SavedVoiceVolume);
            micSensitivitySlider?.SetValueWithoutNotify(SavedMicSensitivity);

            BindUiEvents();
            RefreshStatus();
        }

        private void OnDestroy()
        {
            UnbindUiEvents();
        }

        public void Show()
        {
            if (settingsRoot != null)
                settingsRoot.SetActive(true);
            else
                gameObject.SetActive(true);

            RefreshStatus();
        }

        public void Hide()
        {
            if (settingsRoot != null)
                settingsRoot.SetActive(false);
            else
                gameObject.SetActive(false);
        }

        private void BindUiEvents()
        {
            if (voiceEnabledToggle != null)
            {
                voiceEnabledToggle.onValueChanged.RemoveListener(OnVoiceEnabledChanged);
                voiceEnabledToggle.onValueChanged.AddListener(OnVoiceEnabledChanged);
            }

            if (pushToTalkToggle != null)
            {
                pushToTalkToggle.onValueChanged.RemoveListener(OnPushToTalkChanged);
                pushToTalkToggle.onValueChanged.AddListener(OnPushToTalkChanged);
            }

            if (sttEnabledToggle != null)
            {
                sttEnabledToggle.onValueChanged.RemoveListener(OnSttEnabledChanged);
                sttEnabledToggle.onValueChanged.AddListener(OnSttEnabledChanged);
            }

            if (voiceVolumeSlider != null)
            {
                voiceVolumeSlider.onValueChanged.RemoveListener(OnVoiceVolumeChanged);
                voiceVolumeSlider.onValueChanged.AddListener(OnVoiceVolumeChanged);
            }

            if (micSensitivitySlider != null)
            {
                micSensitivitySlider.onValueChanged.RemoveListener(OnMicSensitivityChanged);
                micSensitivitySlider.onValueChanged.AddListener(OnMicSensitivityChanged);
            }
        }

        private void UnbindUiEvents()
        {
            if (voiceEnabledToggle != null)
                voiceEnabledToggle.onValueChanged.RemoveListener(OnVoiceEnabledChanged);
            if (pushToTalkToggle != null)
                pushToTalkToggle.onValueChanged.RemoveListener(OnPushToTalkChanged);
            if (sttEnabledToggle != null)
                sttEnabledToggle.onValueChanged.RemoveListener(OnSttEnabledChanged);
            if (voiceVolumeSlider != null)
                voiceVolumeSlider.onValueChanged.RemoveListener(OnVoiceVolumeChanged);
            if (micSensitivitySlider != null)
                micSensitivitySlider.onValueChanged.RemoveListener(OnMicSensitivityChanged);
        }

        private void OnVoiceEnabledChanged(bool enabled)
        {
            PlayerPrefs.SetInt(VoicePrefKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            RefreshStatus();
        }

        private void OnPushToTalkChanged(bool enabled)
        {
            PlayerPrefs.SetInt(PttPrefKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            RefreshStatus();
        }

        private void OnSttEnabledChanged(bool enabled)
        {
            PlayerPrefs.SetInt(SttPrefKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            RefreshStatus();
            SttEnabledChanged?.Invoke(enabled);
        }

        private void OnVoiceVolumeChanged(float value)
        {
            PlayerPrefs.SetFloat(VoiceVolumePrefKey, Mathf.Clamp01(value));
            PlayerPrefs.Save();
            RefreshStatus();
        }

        private void OnMicSensitivityChanged(float value)
        {
            PlayerPrefs.SetFloat(MicSensitivityPrefKey, Mathf.Clamp01(value));
            PlayerPrefs.Save();
            RefreshStatus();
        }

        private void RefreshStatus()
        {
            if (voiceStatusText == null)
                return;

            if (!IsVoiceEnabled)
            {
                voiceStatusText.text = "Voice: Disabled";
                return;
            }

            string mode = IsPushToTalkEnabled ? "Segure V para falar" : "Microfone aberto";
            string stt = IsSttEnabled ? "STT On" : "STT Off";
            voiceStatusText.text = $"Voice: {mode} | Vol {Mathf.RoundToInt(VoiceVolume * 100f)}% | {stt}";
        }
    }
}
