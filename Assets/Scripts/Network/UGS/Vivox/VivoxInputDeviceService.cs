using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

#if VIVOX && UNITY_SERVICES_VIVOX
using Unity.Services.Vivox;
#endif

namespace CS2Prototype.Network.UGS.Vivox
{
    /// <summary>
    /// Describes a local Vivox input device in a compile-safe shape.
    /// </summary>
    public readonly struct VivoxInputDeviceInfo
    {
        public string DeviceId { get; }
        public string DeviceName { get; }

        public VivoxInputDeviceInfo(string deviceId, string deviceName)
        {
            DeviceId = deviceId ?? string.Empty;
            DeviceName = deviceName ?? string.Empty;
        }

        public override string ToString()
        {
            return string.IsNullOrEmpty(DeviceName) ? DeviceId : DeviceName;
        }
    }

    /// <summary>
    /// Input mode for voice transmission.
    /// </summary>
    public enum VivoxInputMode
    {
        OpenMic = 0,
        PushToTalk = 1
    }

    /// <summary>
    /// Manages Vivox input devices, mute state, push-to-talk/open-mic transmission,
    /// and a lightweight microphone test flow.
    /// </summary>
    public class VivoxInputDeviceService
    {
        private const string MicTestChannelName = "cs2_mic_test";

        /// <summary>Raised when the active input device changes.</summary>
        public event Action<VivoxInputDeviceInfo> ActiveInputDeviceChanged;

        /// <summary>Raised when the available input device list changes.</summary>
        public event Action<IReadOnlyList<VivoxInputDeviceInfo>> AvailableInputDevicesChanged;

        /// <summary>Raised when local mute state changes.</summary>
        public event Action<bool> MuteStateChanged;

        /// <summary>Raised when input mode changes.</summary>
        public event Action<VivoxInputMode> InputModeChanged;

        /// <summary>Raised when mic test state changes.</summary>
        public event Action<bool> MicTestStateChanged;

#if VIVOX && UNITY_SERVICES_VIVOX
        private readonly List<VivoxInputDeviceInfo> _availableDevices = new List<VivoxInputDeviceInfo>();
        private bool _eventsSubscribed;
        private bool _micTestActive;
        private VivoxInputMode _inputMode = VivoxInputMode.OpenMic;
        private string _pttChannelName;

        /// <summary>Whether the local input device is muted.</summary>
        public bool IsMuted
        {
            get
            {
                try
                {
                    return VivoxService.Instance != null && VivoxService.Instance.IsInputDeviceMuted;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[VivoxInputDeviceService] Failed to read IsMuted: {ex.Message}");
                    // Fail closed: unknown mute state is reported as muted so the UI
                    // never shows "unmuted" (and the mic is never assumed live).
                    return true;
                }
            }
        }

        /// <summary>Current voice input mode.</summary>
        public VivoxInputMode InputMode => _inputMode;

        /// <summary>Whether push-to-talk is currently enabled.</summary>
        public bool IsPushToTalkEnabled => _inputMode == VivoxInputMode.PushToTalk;

        /// <summary>Whether the mic test echo channel is active.</summary>
        public bool IsMicTestActive => _micTestActive;

        /// <summary>Currently active input device, if available.</summary>
        public VivoxInputDeviceInfo ActiveInputDevice => GetActiveInputDeviceInfo();

        /// <summary>Snapshot of currently available input devices.</summary>
        public IReadOnlyList<VivoxInputDeviceInfo> AvailableInputDevices => _availableDevices.ToArray();

        /// <summary>
        /// Subscribes to Vivox input-device events and caches the current device state.
        /// Call after Vivox is initialized/logged in as appropriate for your flow.
        /// </summary>
        public void Initialize()
        {
            SubscribeToEvents();
            RefreshAvailableInputDevices();
        }

        /// <summary>
        /// Unsubscribes from Vivox events. Call when disposing or shutting down voice.
        /// </summary>
        public void Shutdown()
        {
            UnsubscribeFromEvents();
            _availableDevices.Clear();
            if (_micTestActive)
            {
                _micTestActive = false;
                MicTestStateChanged?.Invoke(false);
                _ = StopMicTestBestEffortAsync();
            }
        }

        private async Task StopMicTestBestEffortAsync()
        {
            try
            {
                IVivoxService vivox = VivoxService.Instance;
                if (vivox != null)
                    await vivox.LeaveChannelAsync(MicTestChannelName);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[VivoxInputDeviceService] Failed to leave mic test echo channel on shutdown: {ex.Message}");
            }
        }

        /// <summary>
        /// Refreshes the cached available input device list from Vivox.
        /// </summary>
        public IReadOnlyList<VivoxInputDeviceInfo> RefreshAvailableInputDevices()
        {
            _availableDevices.Clear();

            try
            {
                IVivoxService vivox = VivoxService.Instance;
                if (vivox?.AvailableInputDevices == null)
                {
                    return _availableDevices.ToArray();
                }

                foreach (VivoxInputDevice device in vivox.AvailableInputDevices)
                {
                    if (device == null)
                        continue;

                    _availableDevices.Add(new VivoxInputDeviceInfo(device.DeviceID, device.DeviceName));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[VivoxInputDeviceService] Failed to refresh input devices: {ex.Message}");
            }

            return _availableDevices.ToArray();
        }

        /// <summary>
        /// Sets the active input device by device ID.
        /// </summary>
        public async Task<bool> SetActiveInputDeviceAsync(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                Debug.LogWarning("[VivoxInputDeviceService] Cannot set active input device: deviceId is empty.");
                return false;
            }

            try
            {
                IVivoxService vivox = VivoxService.Instance;
                if (vivox?.AvailableInputDevices == null)
                {
                    Debug.LogWarning("[VivoxInputDeviceService] Cannot set active input device: Vivox service is unavailable.");
                    return false;
                }

                VivoxInputDevice target = null;
                foreach (VivoxInputDevice device in vivox.AvailableInputDevices)
                {
                    if (device != null && string.Equals(device.DeviceID, deviceId, StringComparison.Ordinal))
                    {
                        target = device;
                        break;
                    }
                }

                if (target == null)
                {
                    Debug.LogWarning($"[VivoxInputDeviceService] Input device not found: {deviceId}");
                    return false;
                }

                await vivox.SetActiveInputDeviceAsync(target);
                VivoxInputDeviceInfo info = new VivoxInputDeviceInfo(target.DeviceID, target.DeviceName);
                ActiveInputDeviceChanged?.Invoke(info);
                Debug.Log($"[VivoxInputDeviceService] Active input device set: {info}");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[VivoxInputDeviceService] Failed to set active input device '{deviceId}': {ex}");
                return false;
            }
        }

        /// <summary>
        /// Mutes local microphone input.
        /// </summary>
        public void MuteSelf()
        {
            SetMuted(true);
        }

        /// <summary>
        /// Unmutes local microphone input.
        /// </summary>
        public void UnmuteSelf()
        {
            SetMuted(false);
        }

        /// <summary>
        /// Sets local microphone mute state.
        /// </summary>
        public void SetMuted(bool muted)
        {
            try
            {
                IVivoxService vivox = VivoxService.Instance;
                if (vivox == null)
                {
                    Debug.LogWarning("[VivoxInputDeviceService] Cannot set mute state: Vivox service is unavailable.");
                    return;
                }

                if (muted)
                {
                    vivox.MuteInputDevice();
                }
                else
                {
                    vivox.UnmuteInputDevice();
                }

                MuteStateChanged?.Invoke(vivox.IsInputDeviceMuted);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[VivoxInputDeviceService] Failed to set mute state: {ex}");
            }
        }

        /// <summary>
        /// Switches between open mic and push-to-talk modes.
        /// For PTT, transmission is disabled until <see cref="SetPushToTalkPressedAsync"/> is called with true.
        /// </summary>
        public async Task<bool> SetInputModeAsync(VivoxInputMode mode, string channelName = null)
        {
            try
            {
                IVivoxService vivox = VivoxService.Instance;
                if (vivox == null)
                {
                    Debug.LogWarning("[VivoxInputDeviceService] Cannot set input mode: Vivox service is unavailable.");
                    return false;
                }

                string targetChannel = string.IsNullOrWhiteSpace(channelName) ? _pttChannelName : channelName;

                if (mode == VivoxInputMode.OpenMic)
                {
                    if (!string.IsNullOrWhiteSpace(targetChannel))
                    {
                        await vivox.SetChannelTransmissionModeAsync(TransmissionMode.Single, targetChannel);
                    }
                    else
                    {
                        await vivox.SetChannelTransmissionModeAsync(TransmissionMode.All);
                    }
                }
                else
                {
                    await vivox.SetChannelTransmissionModeAsync(TransmissionMode.None);
                }

                // Commit local state only after the SDK accepted the change, so
                // InputMode never claims a transmission the SDK did not apply.
                _inputMode = mode;
                _pttChannelName = targetChannel;
                InputModeChanged?.Invoke(_inputMode);
                Debug.Log($"[VivoxInputDeviceService] Input mode set: {_inputMode}");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[VivoxInputDeviceService] Failed to set input mode {mode}: {ex}");
                return false;
            }
        }

        /// <summary>
        /// Updates push-to-talk transmit state. Has effect only while in PushToTalk mode.
        /// </summary>
        public async Task<bool> SetPushToTalkPressedAsync(bool pressed, string channelName = null)
        {
            if (_inputMode != VivoxInputMode.PushToTalk)
            {
                return false;
            }

            try
            {
                IVivoxService vivox = VivoxService.Instance;
                if (vivox == null)
                {
                    Debug.LogWarning("[VivoxInputDeviceService] Cannot update PTT state: Vivox service is unavailable.");
                    return false;
                }

                string targetChannel = string.IsNullOrWhiteSpace(channelName) ? _pttChannelName : channelName;

                if (pressed)
                {
                    if (!string.IsNullOrWhiteSpace(targetChannel))
                    {
                        await vivox.SetChannelTransmissionModeAsync(TransmissionMode.Single, targetChannel);
                    }
                    else
                    {
                        await vivox.SetChannelTransmissionModeAsync(TransmissionMode.All);
                    }
                }
                else
                {
                    await vivox.SetChannelTransmissionModeAsync(TransmissionMode.None);
                }

                _pttChannelName = targetChannel;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[VivoxInputDeviceService] Failed to update PTT state: {ex}");
                return false;
            }
        }

        /// <summary>
        /// Starts a local microphone test by joining a Vivox echo channel.
        /// Requires the user to be logged in to Vivox.
        /// </summary>
        public async Task<bool> StartMicTestAsync()
        {
            if (_micTestActive)
            {
                return true;
            }

            try
            {
                IVivoxService vivox = VivoxService.Instance;
                if (vivox == null)
                {
                    Debug.LogWarning("[VivoxInputDeviceService] Cannot start mic test: Vivox service is unavailable.");
                    return false;
                }

                if (!vivox.IsLoggedIn)
                {
                    Debug.LogWarning("[VivoxInputDeviceService] Cannot start mic test: user is not logged in.");
                    return false;
                }

                await vivox.JoinEchoChannelAsync(MicTestChannelName, ChatCapability.AudioOnly);
                _micTestActive = true;
                MicTestStateChanged?.Invoke(true);
                Debug.Log("[VivoxInputDeviceService] Mic test started.");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[VivoxInputDeviceService] Failed to start mic test: {ex}");
                return false;
            }
        }

        /// <summary>
        /// Stops the microphone test by leaving the echo channel.
        /// </summary>
        public async Task<bool> StopMicTestAsync()
        {
            if (!_micTestActive)
            {
                return true;
            }

            try
            {
                IVivoxService vivox = VivoxService.Instance;
                if (vivox == null)
                {
                    Debug.LogWarning("[VivoxInputDeviceService] Cannot stop mic test: Vivox service is unavailable.");
                    return false;
                }

                await vivox.LeaveChannelAsync(MicTestChannelName);
                _micTestActive = false;
                MicTestStateChanged?.Invoke(false);
                Debug.Log("[VivoxInputDeviceService] Mic test stopped.");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[VivoxInputDeviceService] Failed to stop mic test: {ex}");
                return false;
            }
        }

        private void SubscribeToEvents()
        {
            if (_eventsSubscribed)
                return;

            IVivoxService vivox = VivoxService.Instance;
            if (vivox == null)
                return;

            vivox.AvailableInputDevicesChanged += OnAvailableInputDevicesChanged;
            vivox.EffectiveInputDeviceChanged += OnEffectiveInputDeviceChanged;
            _eventsSubscribed = true;
        }

        private void UnsubscribeFromEvents()
        {
            if (!_eventsSubscribed)
                return;

            IVivoxService vivox = VivoxService.Instance;
            if (vivox != null)
            {
                vivox.AvailableInputDevicesChanged -= OnAvailableInputDevicesChanged;
                vivox.EffectiveInputDeviceChanged -= OnEffectiveInputDeviceChanged;
            }

            _eventsSubscribed = false;
        }

        private void OnAvailableInputDevicesChanged()
        {
            RefreshAvailableInputDevices();
            AvailableInputDevicesChanged?.Invoke(_availableDevices.ToArray());
        }

        private void OnEffectiveInputDeviceChanged()
        {
            ActiveInputDeviceChanged?.Invoke(GetActiveInputDeviceInfo());
            // A device switch can reset the SDK transmission/mute state: reapply both
            // so open-mic/PTT does not silently die on the new device.
            _ = ReapplyTransmissionAfterDeviceChangeAsync();
        }

        private async Task ReapplyTransmissionAfterDeviceChangeAsync()
        {
            try
            {
                await SetInputModeAsync(_inputMode, _pttChannelName);
                IVivoxService vivox = VivoxService.Instance;
                if (vivox != null)
                    MuteStateChanged?.Invoke(vivox.IsInputDeviceMuted);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[VivoxInputDeviceService] Failed to reapply transmission after device change: {ex.Message}");
            }
        }

        private VivoxInputDeviceInfo GetActiveInputDeviceInfo()
        {
            try
            {
                VivoxInputDevice device = VivoxService.Instance?.ActiveInputDevice;
                if (device == null)
                {
                    return default;
                }

                return new VivoxInputDeviceInfo(device.DeviceID, device.DeviceName);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[VivoxInputDeviceService] Failed to read active input device: {ex.Message}");
                return default;
            }
        }
#else
        private readonly List<VivoxInputDeviceInfo> _availableDevices = new List<VivoxInputDeviceInfo>();
        private VivoxInputMode _inputMode = VivoxInputMode.OpenMic;
        private bool _muted;
        private bool _micTestActive;

        /// <summary>Whether the local input device is muted.</summary>
        public bool IsMuted => _muted;

        /// <summary>Current voice input mode.</summary>
        public VivoxInputMode InputMode => _inputMode;

        /// <summary>Whether push-to-talk is currently enabled.</summary>
        public bool IsPushToTalkEnabled => _inputMode == VivoxInputMode.PushToTalk;

        /// <summary>Whether the mic test echo channel is active.</summary>
        public bool IsMicTestActive => _micTestActive;

        /// <summary>Currently active input device, if available.</summary>
        public VivoxInputDeviceInfo ActiveInputDevice => default;

        /// <summary>Snapshot of currently available input devices.</summary>
        public IReadOnlyList<VivoxInputDeviceInfo> AvailableInputDevices => _availableDevices.ToArray();

        /// <summary>
        /// Subscribes to Vivox input-device events and caches the current device state.
        /// </summary>
        public void Initialize()
        {
            Debug.LogWarning("[VivoxInputDeviceService] Vivox defines are not set; input device service is in stub mode.");
        }

        /// <summary>
        /// Unsubscribes from Vivox events.
        /// </summary>
        public void Shutdown()
        {
            _availableDevices.Clear();
            _micTestActive = false;
        }

        /// <summary>
        /// Refreshes the cached available input device list from Vivox.
        /// </summary>
        public IReadOnlyList<VivoxInputDeviceInfo> RefreshAvailableInputDevices()
        {
            _availableDevices.Clear();
            return _availableDevices.ToArray();
        }

        /// <summary>
        /// Sets the active input device by device ID.
        /// </summary>
        public Task<bool> SetActiveInputDeviceAsync(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                Debug.LogWarning("[VivoxInputDeviceService] Cannot set active input device: deviceId is empty.");
                return Task.FromResult(false);
            }

            Debug.LogWarning("[VivoxInputDeviceService] Cannot set active input device: Vivox defines are not set.");
            return Task.FromResult(false);
        }

        /// <summary>
        /// Mutes local microphone input.
        /// </summary>
        public void MuteSelf()
        {
            SetMuted(true);
        }

        /// <summary>
        /// Unmutes local microphone input.
        /// </summary>
        public void UnmuteSelf()
        {
            SetMuted(false);
        }

        /// <summary>
        /// Sets local microphone mute state.
        /// </summary>
        public void SetMuted(bool muted)
        {
            _muted = muted;
            // Match the real branch, which always raises the event after applying.
            MuteStateChanged?.Invoke(_muted);
        }

        /// <summary>
        /// Switches between open mic and push-to-talk modes.
        /// </summary>
        public Task<bool> SetInputModeAsync(VivoxInputMode mode, string channelName = null)
        {
            _inputMode = mode;
            InputModeChanged?.Invoke(_inputMode);
            Debug.LogWarning("[VivoxInputDeviceService] Input mode updated in stub mode; Vivox transmission was not changed.");
            // Match the real success path (state + event + true) for local tracking;
            // the warning above is the honest signal that no SDK transmission changed.
            return Task.FromResult(true);
        }

        /// <summary>
        /// Updates push-to-talk transmit state. Has effect only while in PushToTalk mode.
        /// </summary>
        public Task<bool> SetPushToTalkPressedAsync(bool pressed, string channelName = null)
        {
            if (_inputMode != VivoxInputMode.PushToTalk)
            {
                return Task.FromResult(false);
            }

            Debug.LogWarning("[VivoxInputDeviceService] PTT state updated in stub mode; Vivox transmission was not changed.");
            return Task.FromResult(false);
        }

        /// <summary>
        /// Starts a local microphone test.
        /// </summary>
        public Task<bool> StartMicTestAsync()
        {
            if (_micTestActive)
                return Task.FromResult(true);

            // Match the real branch: only mark active after the echo join succeeds.
            // In stub mode no join happens, so stay inactive and report failure.
            Debug.LogWarning("[VivoxInputDeviceService] Mic test unavailable in stub mode; no echo channel was joined.");
            return Task.FromResult(false);
        }

        /// <summary>
        /// Stops the microphone test.
        /// </summary>
        public Task<bool> StopMicTestAsync()
        {
            if (!_micTestActive)
            {
                return Task.FromResult(true);
            }

            _micTestActive = false;
            MicTestStateChanged?.Invoke(false);
            return Task.FromResult(true);
        }
#endif
    }
}
