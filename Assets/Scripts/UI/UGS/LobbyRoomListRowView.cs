using System;
using UnityEngine;
using UnityEngine.UI;
using CS2Prototype.Network.UGS.Sessions;

namespace CS2Prototype.UI.UGS
{
    /// <summary>
    /// uGUI row view for a single session browser room entry.
    /// Intended to be used as a template by <see cref="LobbyRoomListPresenter"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LobbyRoomListRowView : MonoBehaviour
    {
        [Header("Labels")]
        [SerializeField] private Text roomNameText;
        [SerializeField] private Text modeText;
        [SerializeField] private Text mapText;
        [SerializeField] private Text playersText;
        [SerializeField] private Text pingRegionText;

        [Header("Private/Lock")]
        [SerializeField] private GameObject lockIconRoot;
        [SerializeField] private Image lockIconImage;
        [SerializeField] private Text lockStateText;

        [Header("Interaction")]
        [SerializeField] private Button selectButton;

        private UgsSessionBrowserRoomDto _dto;
        private Action<UgsSessionBrowserRoomDto> _onSelected;

        private void Awake()
        {
            if (selectButton != null)
            {
                selectButton.onClick.RemoveListener(HandleClick);
                selectButton.onClick.AddListener(HandleClick);
            }
        }

        private void OnDestroy()
        {
            if (selectButton != null)
            {
                selectButton.onClick.RemoveListener(HandleClick);
            }
        }

        public void Bind(UgsSessionBrowserRoomDto dto, Action<UgsSessionBrowserRoomDto> onSelected)
        {
            _dto = dto;
            _onSelected = onSelected;
            Render(dto);
        }

        public void Unbind()
        {
            _dto = null;
            _onSelected = null;
        }

        private void HandleClick()
        {
            if (_dto != null)
            {
                _onSelected?.Invoke(_dto);
            }
        }

        private void Render(UgsSessionBrowserRoomDto dto)
        {
            if (dto == null)
            {
                SetText(roomNameText, string.Empty);
                SetText(modeText, string.Empty);
                SetText(mapText, string.Empty);
                SetText(playersText, string.Empty);
                SetText(pingRegionText, string.Empty);
                SetLockState(false, false);
                return;
            }

            SetText(roomNameText, Fallback(dto.RoomName, "Unnamed Room"));
            SetText(modeText, Fallback(dto.Mode, "-"));
            SetText(mapText, Fallback(dto.Map, "-"));
            SetText(playersText, FormatPlayers(dto.CurrentPlayers, dto.MaxPlayers));
            SetText(pingRegionText, FormatPingRegion(dto.PingMs, dto.Region));
            SetLockState(dto.IsPrivate, dto.HasPassword);
        }

        private static void SetText(Text label, string value)
        {
            if (label != null)
            {
                label.text = value ?? string.Empty;
            }
        }

        private static string Fallback(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value;
        }

        private static string FormatPlayers(int current, int max)
        {
            int safeCurrent = Mathf.Max(0, current);
            int safeMax = Mathf.Max(0, max);
            if (safeMax > 0)
            {
                safeCurrent = Mathf.Clamp(safeCurrent, 0, safeMax);
                return safeCurrent + "/" + safeMax;
            }

            return safeCurrent.ToString();
        }

        private static string FormatPingRegion(int pingMs, string region)
        {
            string regionLabel = string.IsNullOrWhiteSpace(region) ? "Região não informada" : region.Trim();
            string pingLabel = pingMs >= 0 ? pingMs + " ms" : "Ping não medido";
            return regionLabel + " | " + pingLabel;
        }

        private void SetLockState(bool isPrivate, bool hasPassword)
        {
            bool locked = isPrivate || hasPassword;

            if (lockIconRoot != null)
            {
                lockIconRoot.SetActive(locked);
            }

            if (lockIconImage != null)
            {
                lockIconImage.enabled = locked;
            }

            if (lockStateText != null)
            {
                lockStateText.text = locked ? "PRIVATE" : "PUBLIC";
                lockStateText.gameObject.SetActive(locked);
            }
        }
    }
}
