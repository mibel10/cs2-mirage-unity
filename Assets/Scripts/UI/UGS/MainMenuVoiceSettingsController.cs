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

        public bool IsVoiceEnabled => voiceEnabledToggle == null || voiceEnabledToggle.isOn;
        public bool IsPushToTalkEnabled => pushToTalkToggle != null && pushToTalkToggle.isOn;
        public bool IsSttEnabled => sttEnabledToggle != null
            ? sttEnabledToggle.isOn
            : PlayerPrefs.GetInt(SttPrefKey, 0) == 1;
        public float VoiceVolume => voiceVolumeSlider != null ? voiceVolumeSlider.value : 1f;
        public float MicSensitivity => micSensitivitySlider != null ? micSensitivitySlider.value : 0.5f;

        private void Awake()
        {
            if (sttEnabledToggle != null)
                sttEnabledToggle.isOn = PlayerPrefs.GetInt(SttPrefKey, 0) == 1;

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
            RefreshStatus();
        }

        private void OnPushToTalkChanged(bool enabled)
        {
            RefreshStatus();
        }

        private void OnSttEnabledChanged(bool enabled)
        {
            PlayerPrefs.SetInt(SttPrefKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            RefreshStatus();
        }

        private void OnVoiceVolumeChanged(float value)
        {
            RefreshStatus();
        }

        private void OnMicSensitivityChanged(float value)
        {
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

            string mode = IsPushToTalkEnabled ? "Push-to-Talk" : "Open Mic";
            string stt = IsSttEnabled ? "STT On" : "STT Off";
            voiceStatusText.text = $"Voice: {mode} | Vol {Mathf.RoundToInt(VoiceVolume * 100f)}% | {stt}";
        }
    }
}
