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
        public bool IsLocked { get => IsPrivate || HasPassword; set { IsPrivate = value; if (!value) HasPassword = false; } }

        public int AvailableSlots => MaxPlayers > 0 ? Mathf.Max(0, MaxPlayers - Mathf.Max(0, CurrentPlayers)) : 0;
    }
}
