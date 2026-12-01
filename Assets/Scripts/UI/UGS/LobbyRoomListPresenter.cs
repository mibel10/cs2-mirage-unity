using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using CS2Prototype.Network.UGS.Sessions;

namespace CS2Prototype.UI.UGS
{
    /// <summary>
    /// uGUI presenter for session browser results.
    /// Consumes <see cref="UgsSessionBrowserRoomDto"/> data from the UGS session browser service
    /// and renders room rows without owning session/query logic.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LobbyRoomListPresenter : MonoBehaviour
    {
        [Header("List")]
        [SerializeField] private RectTransform contentRoot;
        [SerializeField] private LobbyRoomListRowView rowTemplate;
        [SerializeField] private GameObject emptyStateRoot;
        [SerializeField] private Text emptyStateLabel;
        [SerializeField] private string emptyStateMessage = "No rooms found.";

        [Header("Behavior")]
        [SerializeField] private bool clearOnDisable = false;

        private readonly List<LobbyRoomListRowView> _rows = new List<LobbyRoomListRowView>(16);
        private readonly List<UgsSessionBrowserRoomDto> _visibleRooms = new List<UgsSessionBrowserRoomDto>(16);

        /// <summary>Raised when the user selects a room row.</summary>
        public event Action<UgsSessionBrowserRoomDto> RoomSelected;

        /// <summary>Currently rendered room DTOs.</summary>
        public IReadOnlyList<UgsSessionBrowserRoomDto> VisibleRooms => _visibleRooms;

        private void Awake()
        {
            if (rowTemplate != null)
            {
                rowTemplate.gameObject.SetActive(false);
            }

            ApplyEmptyState(0);
        }

        private void OnDisable()
        {
            if (clearOnDisable)
            {
                Clear();
            }
        }

        /// <summary>
        /// Rebuilds the visible room list from session browser DTOs.
        /// </summary>
        public void SetRooms(IReadOnlyList<UgsSessionBrowserRoomDto> rooms)
        {
            _visibleRooms.Clear();

            if (rooms != null)
            {
                for (int i = 0; i < rooms.Count; i++)
                {
                    UgsSessionBrowserRoomDto room = rooms[i];
                    if (room != null)
                    {
                        _visibleRooms.Add(room);
                    }
                }
            }

            EnsureRowCount(_visibleRooms.Count);

            for (int i = 0; i < _rows.Count; i++)
            {
                LobbyRoomListRowView row = _rows[i];
                bool active = i < _visibleRooms.Count;
                if (row == null)
                {
                    continue;
                }

                row.gameObject.SetActive(active);
                if (!active)
                {
                    row.Unbind();
                    continue;
                }

                UgsSessionBrowserRoomDto dto = _visibleRooms[i];
                row.Bind(dto, HandleRowSelected);
            }

            ApplyEmptyState(_visibleRooms.Count);
        }

        /// <summary>
        /// Clears rendered rows and visible room state.
        /// </summary>
        public void Clear()
        {
            _visibleRooms.Clear();
            for (int i = 0; i < _rows.Count; i++)
            {
                LobbyRoomListRowView row = _rows[i];
                if (row == null) continue;
                row.Unbind();
                row.gameObject.SetActive(false);
            }

            ApplyEmptyState(0);
        }

        /// <summary>
        /// Updates the empty-state message shown when no rooms are available.
        /// </summary>
        public void SetEmptyStateMessage(string message)
        {
            emptyStateMessage = string.IsNullOrWhiteSpace(message) ? "No rooms found." : message;
            if (emptyStateLabel != null)
            {
                emptyStateLabel.text = emptyStateMessage;
            }
        }

        private void HandleRowSelected(UgsSessionBrowserRoomDto room)
        {
            if (room == null) return;
            RoomSelected?.Invoke(room);
        }

        private void EnsureRowCount(int count)
        {
            if (rowTemplate == null || contentRoot == null)
            {
                if (count > 0)
                {
                    Debug.LogWarning("[LobbyRoomListPresenter] Missing rowTemplate or contentRoot; cannot render room list.", this);
                }

                return;
            }

            while (_rows.Count < count)
            {
                LobbyRoomListRowView row = Instantiate(rowTemplate, contentRoot);
                row.gameObject.SetActive(false);
                row.transform.SetAsLastSibling();
                _rows.Add(row);
            }
        }

        private void ApplyEmptyState(int visibleCount)
        {
            bool isEmpty = visibleCount <= 0;
            if (emptyStateRoot != null)
            {
                emptyStateRoot.SetActive(isEmpty);
            }

            if (emptyStateLabel != null)
            {
                emptyStateLabel.text = emptyStateMessage;
            }
        }
    }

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
            string regionLabel = string.IsNullOrWhiteSpace(region) ? "Region --" : region.Trim();
            string pingLabel = pingMs > 0 ? pingMs + " ms" : "-- ms";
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

namespace CS2Prototype.Network.UGS.Sessions
{
    /// <summary>
    /// DTO consumed by <see cref="CS2Prototype.UI.UGS.LobbyRoomListPresenter"/>.
    /// Represents a session browser room entry surfaced to the lobby UI.
    /// </summary>
    [Serializable]
    public sealed class UgsSessionBrowserRoomDto
    {
        public string SessionId;
        public string RoomName;
        public string Mode;
        public string Map;
        public int CurrentPlayers;
        public int MaxPlayers;
        public int PingMs;
        public string Region;
        public bool IsPrivate;
        public bool HasPassword;

        // Common aliases for compatibility with browser/service DTO variants.
        public string Name { get => RoomName; set => RoomName = value; }
        public string GameMode { get => Mode; set => Mode = value; }
        public string MapName { get => Map; set => Map = value; }
        public string MapId { get => Map; set => Map = value; }
        public int PlayerCount { get => CurrentPlayers; set => CurrentPlayers = value; }
        public bool IsLocked { get => IsPrivate || HasPassword; set => IsPrivate = value; }

        public int AvailableSlots => MaxPlayers > 0 ? Mathf.Max(0, MaxPlayers - Mathf.Max(0, CurrentPlayers)) : 0;
    }
}
