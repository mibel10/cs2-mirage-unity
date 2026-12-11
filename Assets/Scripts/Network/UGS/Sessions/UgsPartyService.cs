using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace CS2Prototype.Network.UGS.Sessions
{
    /// <summary>
    /// Invite lifecycle status for pre-game party invites.
    /// </summary>
    public enum UgsPartyInviteStatus
    {
        Pending = 0,
        Accepted = 1,
        Declined = 2,
        Cancelled = 3,
        Expired = 4
    }

    /// <summary>
    /// Immutable snapshot of a party member's state.
    /// </summary>
    [Serializable]
    public sealed class UgsPartyMemberInfo
    {
        public string PlayerId = string.Empty;
        public string DisplayName = string.Empty;
        public bool IsLeader;
        public bool IsReady;
        public DateTime JoinedAtUtc;

        public UgsPartyMemberInfo Clone()
        {
            return new UgsPartyMemberInfo
            {
                PlayerId = PlayerId,
                DisplayName = DisplayName,
                IsLeader = IsLeader,
                IsReady = IsReady,
                JoinedAtUtc = JoinedAtUtc
            };
        }
    }

    /// <summary>
    /// Immutable snapshot of a party invite.
    /// </summary>
    [Serializable]
    public sealed class UgsPartyInviteInfo
    {
        public string InviteId = string.Empty;
        public string PartyId = string.Empty;
        public string PartyCode = string.Empty;
        public string InviterId = string.Empty;
        public string InviterName = string.Empty;
        public string TargetPlayerId = string.Empty;
        public UgsPartyInviteStatus Status = UgsPartyInviteStatus.Pending;
        public DateTime CreatedAtUtc;
        public DateTime ExpiresAtUtc;

        public bool IsExpired(DateTime utcNow)
        {
            return ExpiresAtUtc != default && utcNow >= ExpiresAtUtc;
        }

        public UgsPartyInviteInfo Clone()
        {
            return new UgsPartyInviteInfo
            {
                InviteId = InviteId,
                PartyId = PartyId,
                PartyCode = PartyCode,
                InviterId = InviterId,
                InviterName = InviterName,
                TargetPlayerId = TargetPlayerId,
                Status = Status,
                CreatedAtUtc = CreatedAtUtc,
                ExpiresAtUtc = ExpiresAtUtc
            };
        }
    }

    /// <summary>
    /// Read-only snapshot of the current party state.
    /// </summary>
    [Serializable]
    public sealed class UgsPartyState
    {
        public string PartyId = string.Empty;
        public string PartyCode = string.Empty;
        public string LeaderPlayerId = string.Empty;
        public int MaxMembers;
        public List<UgsPartyMemberInfo> Members = new List<UgsPartyMemberInfo>();
        // Captain (130) choices + follow target for the captain's room. Strings keep this
        // service free of a Core/RoomRules dependency; CustomRooms validates them on use.
        public string SelectedMapId = "mirage";
        public string SelectedMode = "Competitive";
        public string FollowRelayCode = string.Empty;
        public string FollowRoomId = string.Empty;
        public string FollowMapId = string.Empty;
        public string FollowMode = string.Empty;

        public UgsPartyState Clone()
        {
            var clone = new UgsPartyState
            {
                PartyId = PartyId,
                PartyCode = PartyCode,
                LeaderPlayerId = LeaderPlayerId,
                MaxMembers = MaxMembers,
                SelectedMapId = SelectedMapId,
                SelectedMode = SelectedMode,
                FollowRelayCode = FollowRelayCode,
                FollowRoomId = FollowRoomId,
                FollowMapId = FollowMapId,
                FollowMode = FollowMode,
                Members = new List<UgsPartyMemberInfo>(Members != null ? Members.Count : 0)
            };

            if (Members != null)
            {
                for (int i = 0; i < Members.Count; i++)
                {
                    UgsPartyMemberInfo member = Members[i];
                    if (member != null)
                        clone.Members.Add(member.Clone());
                }
            }

            return clone;
        }
    }

    /// <summary>
    /// Compile-safe pre-game party service for UGS sessions.
    /// Provides leader management, ready state, invites/join, and member list operations.
    /// The default implementation is in-memory and can be replaced/extended when UGS Lobby integration is wired.
    /// </summary>
    public sealed class UgsPartyService
    {
        public const int DefaultMaxMembers = 5;
        public const int MinMembers = 2;
        // Feature 130: a party is 2-5 players (captain included). The cap is enforced in
        // ClampMaxMembers; PartyHardMaxMembers is the name callers should check against.
        public const int MaxMembersLimit = 5;
        public const int PartyHardMaxMembers = 5;
        private static readonly TimeSpan DefaultInviteTtl = TimeSpan.FromMinutes(5);

        private readonly object _lock = new object();
        private readonly List<UgsPartyMemberInfo> _members = new List<UgsPartyMemberInfo>();
        private readonly List<UgsPartyInviteInfo> _invites = new List<UgsPartyInviteInfo>();

        private string _localPlayerId = string.Empty;
        private string _localDisplayName = string.Empty;
        private string _partyId = string.Empty;
        private string _partyCode = string.Empty;
        private string _leaderPlayerId = string.Empty;
        private int _maxMembers = DefaultMaxMembers;
        private string _selectedMapId = "mirage";
        private string _selectedMode = "Competitive";
        private string _followRelayCode = string.Empty;
        private string _followRoomId = string.Empty;
        private string _followMapId = string.Empty;
        private string _followMode = string.Empty;

        /// <summary>Raised when party state changes (create/join/leave/member/ready/leader).</summary>
        public event Action<UgsPartyState> PartyChanged;

        /// <summary>Raised when a member joins the party.</summary>
        public event Action<UgsPartyMemberInfo> MemberJoined;

        /// <summary>Raised when a member leaves or is removed from the party.</summary>
        public event Action<UgsPartyMemberInfo> MemberLeft;

        /// <summary>Raised when a member's ready state changes.</summary>
        public event Action<UgsPartyMemberInfo> ReadyStateChanged;

        /// <summary>Raised when party leadership changes.</summary>
        public event Action<string> LeaderChanged;

        /// <summary>Raised when an invite is created, received, or updated.</summary>
        public event Action<UgsPartyInviteInfo> InviteUpdated;

        /// <summary>Raised when an operation fails.</summary>
        public event Action<string> Error;

        /// <summary>Raised when the leader changes the party map/mode selection (130).</summary>
        public event Action<UgsPartyState> CaptainSelectionChanged;

        /// <summary>Raised when the leader publishes/clears the room members should follow (130).</summary>
        public event Action<UgsPartyState> FollowTargetChanged;

        public bool HasParty
        {
            get { lock (_lock) { return !string.IsNullOrEmpty(_partyId); } }
        }

        public string PartyId
        {
            get { lock (_lock) { return _partyId; } }
        }

        public string PartyCode
        {
            get { lock (_lock) { return _partyCode; } }
        }

        public string LeaderPlayerId
        {
            get { lock (_lock) { return _leaderPlayerId; } }
        }

        public string LocalPlayerId
        {
            get { lock (_lock) { return _localPlayerId; } }
        }

        public bool IsLeader
        {
            get
            {
                lock (_lock)
                {
                    return HasPartyUnlocked() &&
                           !string.IsNullOrEmpty(_localPlayerId) &&
                           string.Equals(_leaderPlayerId, _localPlayerId, StringComparison.Ordinal);
                }
            }
        }

        public int MaxMembers
        {
            get { lock (_lock) { return _maxMembers; } }
        }

        /// <summary>Current member count (captain included).</summary>
        public int MemberCount
        {
            get { lock (_lock) { return _members.Count; } }
        }

        /// <summary>True when the party has the 2-5 members required to start together (130).</summary>
        public bool HasStartableSize
        {
            get { lock (_lock) { return _members.Count >= MinMembers && _members.Count <= PartyHardMaxMembers; } }
        }

        public string SelectedMapId
        {
            get { lock (_lock) { return _selectedMapId; } }
        }

        public string SelectedMode
        {
            get { lock (_lock) { return _selectedMode; } }
        }

        public string FollowRelayCode
        {
            get { lock (_lock) { return _followRelayCode; } }
        }

        public string FollowRoomId
        {
            get { lock (_lock) { return _followRoomId; } }
        }

        /// <summary>
        /// Sets the local player identity used by party operations.
        /// </summary>
        public void SetLocalPlayer(string playerId, string displayName)
        {
            lock (_lock)
            {
                _localPlayerId = NormalizeId(playerId);
                _localDisplayName = NormalizeName(displayName, _localPlayerId);

                if (HasPartyUnlocked())
                {
                    UgsPartyMemberInfo local = FindMemberUnlocked(_localPlayerId);
                    if (local != null && !string.IsNullOrEmpty(_localDisplayName))
                        local.DisplayName = _localDisplayName;
                }
            }

            PublishPartyChanged();
        }

        /// <summary>
        /// Creates a new pre-game party with the local player as leader.
        /// </summary>
        public Task<bool> CreatePartyAsync(string localPlayerId = null, string displayName = null, int maxMembers = DefaultMaxMembers)
        {
            UgsPartyState snapshot = null;
            string error = null;

            lock (_lock)
            {
                string resolvedPlayerId = ResolveLocalPlayerId(localPlayerId);
                string resolvedDisplayName = ResolveLocalDisplayName(displayName, resolvedPlayerId);

                if (string.IsNullOrEmpty(resolvedPlayerId))
                {
                    error = "Cannot create party: local player ID is required.";
                }
                else if (HasPartyUnlocked())
                {
                    error = "Cannot create party: a party is already active. Leave it before creating a new one.";
                }
                else
                {
                    _localPlayerId = resolvedPlayerId;
                    _localDisplayName = resolvedDisplayName;
                    _maxMembers = ClampMaxMembers(maxMembers);
                    _partyId = Guid.NewGuid().ToString("N");
                    _partyCode = GeneratePartyCode();
                    _leaderPlayerId = _localPlayerId;

                    _members.Clear();
                    _invites.Clear();
                    _selectedMapId = "mirage";
                    _selectedMode = "Competitive";
                    _followRelayCode = string.Empty;
                    _followRoomId = string.Empty;
                    _followMapId = string.Empty;
                    _followMode = string.Empty;
                    _members.Add(new UgsPartyMemberInfo
                    {
                        PlayerId = _localPlayerId,
                        DisplayName = _localDisplayName,
                        IsLeader = true,
                        IsReady = false,
                        JoinedAtUtc = DateTime.UtcNow
                    });

                    snapshot = BuildStateUnlocked();
                    Debug.Log($"[UgsPartyService] Created party {_partyId} leader={_localPlayerId}.");
                }
            }

            if (error != null)
            {
                RaiseError(error);
                return Task.FromResult(false);
            }

            PartyChanged?.Invoke(snapshot);
            return Task.FromResult(true);
        }

        /// <summary>
        /// Joins a party by party code or invite code. For in-memory mode, this joins the current party when codes match.
        /// </summary>
        public Task<bool> JoinByCodeAsync(string code, string localPlayerId = null, string displayName = null)
        {
            string normalizedCode = NormalizeCode(code);
            if (string.IsNullOrEmpty(normalizedCode))
            {
                RaiseError("Cannot join party: code is required.");
                return Task.FromResult(false);
            }

            UgsPartyMemberInfo joinedMember = null;
            UgsPartyInviteInfo acceptedInvite = null;
            UgsPartyState snapshot = null;
            string error = null;
            bool alreadyMember = false;

            lock (_lock)
            {
                string resolvedPlayerId = ResolveLocalPlayerId(localPlayerId);
                string resolvedDisplayName = ResolveLocalDisplayName(displayName, resolvedPlayerId);

                if (string.IsNullOrEmpty(resolvedPlayerId))
                {
                    error = "Cannot join party: local player ID is required.";
                }
                else if (!HasPartyUnlocked())
                {
                    error = "Cannot join party: no active party is available in this service instance.";
                }
                else if (!CodeMatchesUnlocked(normalizedCode))
                {
                    error = "Cannot join party: code is invalid.";
                }
                else
                {
                    _localPlayerId = resolvedPlayerId;
                    _localDisplayName = resolvedDisplayName;

                    UgsPartyMemberInfo existing = FindMemberUnlocked(_localPlayerId);
                    if (existing != null)
                    {
                        alreadyMember = true;
                        snapshot = BuildStateUnlocked();
                    }
                    else if (_members.Count >= _maxMembers)
                    {
                        error = "Cannot join party: party is full.";
                    }
                    else
                    {
                        joinedMember = new UgsPartyMemberInfo
                        {
                            PlayerId = _localPlayerId,
                            DisplayName = _localDisplayName,
                            IsLeader = false,
                            IsReady = false,
                            JoinedAtUtc = DateTime.UtcNow
                        };
                        _members.Add(joinedMember);

                        acceptedInvite = FindPendingInviteByCodeOrTargetUnlocked(normalizedCode, _localPlayerId);
                        if (acceptedInvite != null)
                        {
                            acceptedInvite.Status = UgsPartyInviteStatus.Accepted;
                        }

                        snapshot = BuildStateUnlocked();
                        Debug.Log($"[UgsPartyService] Player {_localPlayerId} joined party {_partyId}.");
                    }
                }
            }

            if (error != null)
            {
                RaiseError(error);
                return Task.FromResult(false);
            }

            if (acceptedInvite != null)
                InviteUpdated?.Invoke(acceptedInvite.Clone());

            if (joinedMember != null)
                MemberJoined?.Invoke(joinedMember.Clone());

            if (snapshot != null)
                PartyChanged?.Invoke(snapshot);

            return Task.FromResult(alreadyMember || joinedMember != null);
        }

        /// <summary>
        /// Leaves the current party. Leadership transfers to another member if the leader leaves.
        /// This service holds no room/transport reference, so leaving a party never
        /// disconnects the local player from a room they already joined (130).
        /// </summary>
        public Task<bool> LeavePartyAsync(string playerId = null)
        {
            UgsPartyMemberInfo removedMember = null;
            UgsPartyMemberInfo newLeader = null;
            UgsPartyState snapshot = null;
            bool partyCleared = false;
            string error = null;

            lock (_lock)
            {
                if (!HasPartyUnlocked())
                {
                    error = "Cannot leave party: no active party.";
                }
                else
                {
                    string resolvedPlayerId = NormalizeId(playerId);
                    if (string.IsNullOrEmpty(resolvedPlayerId))
                        resolvedPlayerId = _localPlayerId;

                    if (string.IsNullOrEmpty(resolvedPlayerId))
                    {
                        error = "Cannot leave party: player ID is required.";
                    }
                    else
                    {
                        int index = FindMemberIndexUnlocked(resolvedPlayerId);
                        if (index < 0)
                        {
                            error = "Cannot leave party: player is not a member.";
                        }
                        else
                        {
                            removedMember = _members[index];
                            _members.RemoveAt(index);

                            if (_members.Count == 0)
                            {
                                ClearPartyUnlocked();
                                partyCleared = true;
                            }
                            else if (string.Equals(_leaderPlayerId, removedMember.PlayerId, StringComparison.Ordinal))
                            {
                                newLeader = _members[0];
                                _leaderPlayerId = newLeader.PlayerId;
                                UpdateLeaderFlagsUnlocked();
                            }

                            if (!partyCleared)
                                snapshot = BuildStateUnlocked();

                            Debug.Log($"[UgsPartyService] Player {removedMember.PlayerId} left party.");
                        }
                    }
                }
            }

            if (error != null)
            {
                RaiseError(error);
                return Task.FromResult(false);
            }

            if (removedMember != null)
                MemberLeft?.Invoke(removedMember.Clone());

            if (newLeader != null)
                LeaderChanged?.Invoke(newLeader.PlayerId);

            PartyChanged?.Invoke(snapshot ?? new UgsPartyState());
            return Task.FromResult(true);
        }

        /// <summary>
        /// Creates an invite for a target player. Only the party leader can invite.
        /// </summary>
        public Task<UgsPartyInviteInfo> InvitePlayerAsync(string targetPlayerId, TimeSpan? ttl = null)
        {
            UgsPartyInviteInfo invite = null;
            string error = null;

            lock (_lock)
            {
                if (!HasPartyUnlocked())
                {
                    error = "Cannot invite: no active party.";
                }
                else if (!IsLeaderUnlocked())
                {
                    error = "Cannot invite: only the party leader can invite players.";
                }
                else
                {
                    string normalizedTarget = NormalizeId(targetPlayerId);
                    if (string.IsNullOrEmpty(normalizedTarget))
                    {
                        error = "Cannot invite: target player ID is required.";
                    }
                    else if (FindMemberUnlocked(normalizedTarget) != null)
                    {
                        error = "Cannot invite: target player is already in the party.";
                    }
                    else if (_members.Count >= _maxMembers)
                    {
                        error = "Cannot invite: party is full.";
                    }
                    else
                    {
                        DateTime utcNow = DateTime.UtcNow;
                        invite = new UgsPartyInviteInfo
                        {
                            InviteId = Guid.NewGuid().ToString("N"),
                            PartyId = _partyId,
                            PartyCode = _partyCode,
                            InviterId = _localPlayerId,
                            InviterName = _localDisplayName,
                            TargetPlayerId = normalizedTarget,
                            Status = UgsPartyInviteStatus.Pending,
                            CreatedAtUtc = utcNow,
                            ExpiresAtUtc = utcNow.Add(ttl ?? DefaultInviteTtl)
                        };
                        _invites.Add(invite);
                        Debug.Log($"[UgsPartyService] Invite {invite.InviteId} created for {normalizedTarget}.");
                    }
                }
            }

            if (error != null)
            {
                RaiseError(error);
                return Task.FromResult<UgsPartyInviteInfo>(null);
            }

            UgsPartyInviteInfo snapshot = invite.Clone();
            InviteUpdated?.Invoke(snapshot.Clone());
            return Task.FromResult(snapshot);
        }

        /// <summary>
        /// Accepts a pending invite by invite ID. The local player joins the party.
        /// </summary>
        public async Task<bool> AcceptInviteAsync(string inviteId, string localPlayerId = null, string displayName = null)
        {
            UgsPartyInviteInfo invite;
            string error = null;

            lock (_lock)
            {
                invite = FindInviteUnlocked(inviteId);
                if (invite == null)
                {
                    error = "Cannot accept invite: invite not found.";
                }
                else
                {
                    RefreshInviteStatusUnlocked(invite, DateTime.UtcNow);
                    string resolvedPlayerId = ResolveLocalPlayerId(localPlayerId);
                    if (!string.IsNullOrEmpty(invite.TargetPlayerId) &&
                        !string.IsNullOrEmpty(resolvedPlayerId) &&
                        !string.Equals(invite.TargetPlayerId, resolvedPlayerId, StringComparison.Ordinal))
                    {
                        error = "Cannot accept invite: invite targets a different player.";
                    }
                    else if (invite.Status != UgsPartyInviteStatus.Pending)
                        error = $"Cannot accept invite: invite status is {invite.Status}.";
                }
            }

            if (error != null)
            {
                RaiseError(error);
                return false;
            }

            bool joined = await JoinByCodeAsync(invite.PartyCode, localPlayerId, displayName).ConfigureAwait(false);
            if (!joined)
                return false;

            bool inviteStateChanged = false;
            lock (_lock)
            {
                UgsPartyInviteInfo current = FindInviteUnlocked(inviteId);
                if (current != null && current.Status == UgsPartyInviteStatus.Pending)
                    current.Status = UgsPartyInviteStatus.Accepted;
                else if (current != null && current.Status != UgsPartyInviteStatus.Accepted)
                {
                    // Invite changed state while joining (expired/cancelled/declined).
                    inviteStateChanged = true;
                }
            }

            if (inviteStateChanged)
            {
                await LeavePartyAsync(localPlayerId).ConfigureAwait(false);
                RaiseError("Cannot accept invite: invite status changed during join.");
                return false;
            }

            UgsPartyInviteInfo updated = GetInvite(inviteId);
            if (updated != null)
                InviteUpdated?.Invoke(updated);

            return true;
        }

        /// <summary>
        /// Declines a pending invite by invite ID.
        /// </summary>
        public Task<bool> DeclineInviteAsync(string inviteId, string localPlayerId = null)
        {
            UgsPartyInviteInfo updated = null;
            string error = null;

            lock (_lock)
            {
                UgsPartyInviteInfo invite = FindInviteUnlocked(inviteId);
                if (invite == null)
                {
                    error = "Cannot decline invite: invite not found.";
                }
                else
                {
                    RefreshInviteStatusUnlocked(invite, DateTime.UtcNow);
                    string resolvedPlayerId = ResolveLocalPlayerId(localPlayerId);
                    if (!string.IsNullOrEmpty(invite.TargetPlayerId) &&
                        !string.IsNullOrEmpty(resolvedPlayerId) &&
                        !string.Equals(invite.TargetPlayerId, resolvedPlayerId, StringComparison.Ordinal))
                    {
                        error = "Cannot decline invite: invite targets a different player.";
                    }
                    else if (invite.Status != UgsPartyInviteStatus.Pending)
                    {
                        error = $"Cannot decline invite: invite status is {invite.Status}.";
                    }
                    else
                    {
                        invite.Status = UgsPartyInviteStatus.Declined;
                        updated = invite.Clone();
                    }
                }
            }

            if (error != null)
            {
                RaiseError(error);
                return Task.FromResult(false);
            }

            InviteUpdated?.Invoke(updated);
            return Task.FromResult(true);
        }

        /// <summary>
        /// Cancels a pending invite. Only the party leader can cancel invites.
        /// </summary>
        public Task<bool> CancelInviteAsync(string inviteId)
        {
            UgsPartyInviteInfo updated = null;
            string error = null;

            lock (_lock)
            {
                UgsPartyInviteInfo invite = FindInviteUnlocked(inviteId);
                if (invite == null)
                {
                    error = "Cannot cancel invite: invite not found.";
                }
                else if (!IsLeaderUnlocked())
                {
                    error = "Cannot cancel invite: only the party leader can cancel invites.";
                }
                else
                {
                    RefreshInviteStatusUnlocked(invite, DateTime.UtcNow);
                    if (invite.Status != UgsPartyInviteStatus.Pending)
                    {
                        error = $"Cannot cancel invite: invite status is {invite.Status}.";
                    }
                    else
                    {
                        invite.Status = UgsPartyInviteStatus.Cancelled;
                        updated = invite.Clone();
                    }
                }
            }

            if (error != null)
            {
                RaiseError(error);
                return Task.FromResult(false);
            }

            InviteUpdated?.Invoke(updated);
            return Task.FromResult(true);
        }

        /// <summary>
        /// Sets the local player's ready state.
        /// </summary>
        public Task<bool> SetReadyAsync(bool isReady, string playerId = null)
        {
            UgsPartyMemberInfo changedMember = null;
            UgsPartyState snapshot = null;
            string error = null;

            lock (_lock)
            {
                if (!HasPartyUnlocked())
                {
                    error = "Cannot set ready state: no active party.";
                }
                else
                {
                    string resolvedPlayerId = NormalizeId(playerId);
                    if (string.IsNullOrEmpty(resolvedPlayerId))
                        resolvedPlayerId = _localPlayerId;

                    UgsPartyMemberInfo member = FindMemberUnlocked(resolvedPlayerId);
                    if (member == null)
                    {
                        error = "Cannot set ready state: player is not a party member.";
                    }
                    else if (member.IsReady != isReady)
                    {
                        member.IsReady = isReady;
                        changedMember = member.Clone();
                        snapshot = BuildStateUnlocked();
                    }
                }
            }

            if (error != null)
            {
                RaiseError(error);
                return Task.FromResult(false);
            }

            if (changedMember != null)
            {
                ReadyStateChanged?.Invoke(changedMember);
                PartyChanged?.Invoke(snapshot);
            }

            return Task.FromResult(true);
        }

        /// <summary>
        /// Promotes a party member to leader. Only the current leader can promote.
        /// </summary>
        public Task<bool> PromoteLeaderAsync(string newLeaderPlayerId)
        {
            string promotedId = null;
            UgsPartyState snapshot = null;
            string error = null;

            lock (_lock)
            {
                if (!HasPartyUnlocked())
                {
                    error = "Cannot promote leader: no active party.";
                }
                else if (!IsLeaderUnlocked())
                {
                    error = "Cannot promote leader: only the current leader can promote members.";
                }
                else
                {
                    string normalizedTarget = NormalizeId(newLeaderPlayerId);
                    UgsPartyMemberInfo member = FindMemberUnlocked(normalizedTarget);
                    if (member == null)
                    {
                        error = "Cannot promote leader: target player is not a party member.";
                    }
                    else if (string.Equals(_leaderPlayerId, normalizedTarget, StringComparison.Ordinal))
                    {
                        promotedId = _leaderPlayerId;
                    }
                    else
                    {
                        _leaderPlayerId = normalizedTarget;
                        UpdateLeaderFlagsUnlocked();
                        promotedId = _leaderPlayerId;
                        snapshot = BuildStateUnlocked();
                        Debug.Log($"[UgsPartyService] Leadership transferred to {promotedId}.");
                    }
                }
            }

            if (error != null)
            {
                RaiseError(error);
                return Task.FromResult(false);
            }

            if (snapshot != null)
            {
                LeaderChanged?.Invoke(promotedId);
                PartyChanged?.Invoke(snapshot);
            }

            return Task.FromResult(true);
        }

        /// <summary>
        /// Leader-only (130): sets the map/mode the captain's room will use. Members only
        /// observe the selection; creating/joining the room itself stays with
        /// OnlineMultiplayerManager.CustomRooms. Map ids mirror RoomRules.ValidMapId
        /// (a-z, 0-9, '-', '_', max 40, never "training"); mode must be a RoomPreset name.
        /// </summary>
        public bool TrySetCaptainSelection(string mapId, string mode)
        {
            UgsPartyState snapshot = null;
            string error = null;

            lock (_lock)
            {
                if (!HasPartyUnlocked())
                    error = "Cannot set captain selection: no active party.";
                else if (!IsLeaderUnlocked())
                    error = "Cannot set captain selection: only the party leader can choose map/mode.";
                else
                {
                    string normalizedMap = NormalizeMapId(mapId);
                    string normalizedMode = NormalizeMode(mode);
                    if (normalizedMap == null)
                        error = "Cannot set captain selection: invalid map id.";
                    else if (normalizedMode == null)
                        error = "Cannot set captain selection: mode must be Competitive, Wingman, Casual or Practice.";
                    else if (!string.Equals(_selectedMapId, normalizedMap, StringComparison.Ordinal) ||
                             !string.Equals(_selectedMode, normalizedMode, StringComparison.Ordinal))
                    {
                        _selectedMapId = normalizedMap;
                        _selectedMode = normalizedMode;
                        snapshot = BuildStateUnlocked();
                    }
                    else
                        snapshot = BuildStateUnlocked();
                }
            }

            if (error != null)
            {
                RaiseError(error);
                return false;
            }

            CaptainSelectionChanged?.Invoke(snapshot);
            PartyChanged?.Invoke(snapshot);
            return true;
        }

        /// <summary>
        /// Leader-only (130): publishes (or clears, with empty code+room) the room members
        /// should follow into the captain's room/queue. The relay code is the primary target;
        /// the directory room id is the fallback for public rooms. Map/mode default to the
        /// current captain selection when empty/invalid. This service holds no transport, so
        /// publishing or later leaving the party never disconnects any room.
        /// </summary>
        public bool TrySetCaptainFollowRoom(string relayCode, string roomId, string mapId, string mode)
        {
            UgsPartyState snapshot = null;
            string error = null;

            lock (_lock)
            {
                if (!HasPartyUnlocked())
                    error = "Cannot set follow room: no active party.";
                else if (!IsLeaderUnlocked())
                    error = "Cannot set follow room: only the party leader can publish the follow target.";
                else
                {
                    string normalizedCode = NormalizeCode(relayCode);
                    string normalizedRoomId = NormalizeId(roomId);
                    if (normalizedRoomId.Length > 64)
                        error = "Cannot set follow room: room id is too long.";
                    else if (normalizedCode.Length > 0 && normalizedCode.Length != 6)
                        error = "Cannot set follow room: relay code must be 6 characters.";
                    else
                    {
                        _followRelayCode = normalizedCode;
                        _followRoomId = normalizedRoomId;
                        _followMapId = NormalizeMapId(mapId) ?? _selectedMapId;
                        _followMode = NormalizeMode(mode) ?? _selectedMode;
                        snapshot = BuildStateUnlocked();
                    }
                }
            }

            if (error != null)
            {
                RaiseError(error);
                return false;
            }

            FollowTargetChanged?.Invoke(snapshot);
            PartyChanged?.Invoke(snapshot);
            return true;
        }

        /// <summary>
        /// Removes a member from the party. Only the leader can kick other members.
        /// </summary>
        public Task<bool> KickMemberAsync(string playerId)
        {
            UgsPartyMemberInfo removed = null;
            UgsPartyState snapshot = null;
            string error = null;

            lock (_lock)
            {
                if (!HasPartyUnlocked())
                {
                    error = "Cannot kick member: no active party.";
                }
                else if (!IsLeaderUnlocked())
                {
                    error = "Cannot kick member: only the party leader can kick members.";
                }
                else
                {
                    string normalizedTarget = NormalizeId(playerId);
                    if (string.IsNullOrEmpty(normalizedTarget))
                    {
                        error = "Cannot kick member: player ID is required.";
                    }
                    else if (string.Equals(normalizedTarget, _leaderPlayerId, StringComparison.Ordinal))
                    {
                        error = "Cannot kick member: leader cannot kick themselves.";
                    }
                    else
                    {
                        int index = FindMemberIndexUnlocked(normalizedTarget);
                        if (index < 0)
                        {
                            error = "Cannot kick member: player is not in the party.";
                        }
                        else
                        {
                            removed = _members[index];
                            _members.RemoveAt(index);
                            snapshot = BuildStateUnlocked();
                            Debug.Log($"[UgsPartyService] Kicked player {normalizedTarget} from party {_partyId}.");
                        }
                    }
                }
            }

            if (error != null)
            {
                RaiseError(error);
                return Task.FromResult(false);
            }

            if (removed != null)
                MemberLeft?.Invoke(removed.Clone());

            if (snapshot != null)
                PartyChanged?.Invoke(snapshot);

            return Task.FromResult(true);
        }

        /// <summary>
        /// Returns a snapshot of the current member list.
        /// </summary>
        public IReadOnlyList<UgsPartyMemberInfo> GetMembers()
        {
            lock (_lock)
            {
                var copy = new List<UgsPartyMemberInfo>(_members.Count);
                for (int i = 0; i < _members.Count; i++)
                {
                    UgsPartyMemberInfo member = _members[i];
                    if (member != null)
                        copy.Add(member.Clone());
                }

                return copy;
            }
        }

        /// <summary>
        /// Returns a snapshot of a member by player ID, or null if not found.
        /// </summary>
        public UgsPartyMemberInfo GetMember(string playerId)
        {
            string normalizedId = NormalizeId(playerId);
            if (string.IsNullOrEmpty(normalizedId))
                return null;

            lock (_lock)
            {
                UgsPartyMemberInfo member = FindMemberUnlocked(normalizedId);
                return member?.Clone();
            }
        }

        /// <summary>
        /// Returns a snapshot of invites known to this service.
        /// </summary>
        public IReadOnlyList<UgsPartyInviteInfo> GetInvites(bool includeInactive = false)
        {
            DateTime utcNow = DateTime.UtcNow;
            lock (_lock)
            {
                var copy = new List<UgsPartyInviteInfo>(_invites.Count);
                for (int i = 0; i < _invites.Count; i++)
                {
                    UgsPartyInviteInfo invite = _invites[i];
                    if (invite == null)
                        continue;

                    RefreshInviteStatusUnlocked(invite, utcNow);
                    if (!includeInactive && invite.Status != UgsPartyInviteStatus.Pending)
                        continue;

                    copy.Add(invite.Clone());
                }

                return copy;
            }
        }

        /// <summary>
        /// Returns a snapshot of an invite by ID, or null if not found.
        /// </summary>
        public UgsPartyInviteInfo GetInvite(string inviteId)
        {
            string normalizedId = NormalizeId(inviteId);
            if (string.IsNullOrEmpty(normalizedId))
                return null;

            lock (_lock)
            {
                UgsPartyInviteInfo invite = FindInviteUnlocked(normalizedId);
                if (invite == null)
                    return null;

                RefreshInviteStatusUnlocked(invite, DateTime.UtcNow);
                return invite.Clone();
            }
        }

        /// <summary>
        /// Returns a snapshot of the current party state.
        /// </summary>
        public UgsPartyState GetPartyState()
        {
            lock (_lock)
            {
                return HasPartyUnlocked() ? BuildStateUnlocked() : new UgsPartyState();
            }
        }

        /// <summary>
        /// Clears local party state and pending invites.
        /// </summary>
        public void ClearParty()
        {
            bool hadParty;
            lock (_lock)
            {
                hadParty = HasPartyUnlocked() || _members.Count > 0 || _invites.Count > 0;
                ClearPartyUnlocked();
            }

            if (hadParty)
                PartyChanged?.Invoke(new UgsPartyState());
        }

        private bool HasPartyUnlocked()
        {
            return !string.IsNullOrEmpty(_partyId);
        }

        private bool IsLeaderUnlocked()
        {
            return HasPartyUnlocked() &&
                   !string.IsNullOrEmpty(_localPlayerId) &&
                   string.Equals(_leaderPlayerId, _localPlayerId, StringComparison.Ordinal);
        }

        private string ResolveLocalPlayerId(string playerId)
        {
            string normalized = NormalizeId(playerId);
            return string.IsNullOrEmpty(normalized) ? _localPlayerId : normalized;
        }

        private string ResolveLocalDisplayName(string displayName, string playerId)
        {
            string normalized = NormalizeName(displayName, playerId);
            if (!string.IsNullOrEmpty(normalized))
                return normalized;

            if (!string.IsNullOrEmpty(_localDisplayName) && string.Equals(playerId, _localPlayerId, StringComparison.Ordinal))
                return _localDisplayName;

            return NormalizeName(null, playerId);
        }

        private bool CodeMatchesUnlocked(string normalizedCode)
        {
            if (string.IsNullOrEmpty(normalizedCode))
                return false;

            if (string.Equals(NormalizeCode(_partyCode), normalizedCode, StringComparison.OrdinalIgnoreCase))
                return true;

            for (int i = 0; i < _invites.Count; i++)
            {
                UgsPartyInviteInfo invite = _invites[i];
                if (invite == null)
                    continue;

                RefreshInviteStatusUnlocked(invite, DateTime.UtcNow);
                if (invite.Status != UgsPartyInviteStatus.Pending)
                    continue;

                if (string.Equals(NormalizeCode(invite.InviteId), normalizedCode, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(NormalizeCode(invite.PartyCode), normalizedCode, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private UgsPartyInviteInfo FindPendingInviteByCodeOrTargetUnlocked(string normalizedCode, string playerId)
        {
            DateTime utcNow = DateTime.UtcNow;
            UgsPartyInviteInfo byTarget = null;

            for (int i = 0; i < _invites.Count; i++)
            {
                UgsPartyInviteInfo invite = _invites[i];
                if (invite == null)
                    continue;

                RefreshInviteStatusUnlocked(invite, utcNow);
                if (invite.Status != UgsPartyInviteStatus.Pending)
                    continue;

                bool codeMatch = string.Equals(NormalizeCode(invite.InviteId), normalizedCode, StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(NormalizeCode(invite.PartyCode), normalizedCode, StringComparison.OrdinalIgnoreCase);
                if (codeMatch)
                    return invite;

                if (byTarget == null &&
                    !string.IsNullOrEmpty(playerId) &&
                    string.Equals(invite.TargetPlayerId, playerId, StringComparison.Ordinal))
                {
                    byTarget = invite;
                }
            }

            return byTarget;
        }

        private UgsPartyMemberInfo FindMemberUnlocked(string playerId)
        {
            if (string.IsNullOrEmpty(playerId))
                return null;

            for (int i = 0; i < _members.Count; i++)
            {
                UgsPartyMemberInfo member = _members[i];
                if (member != null && string.Equals(member.PlayerId, playerId, StringComparison.Ordinal))
                    return member;
            }

            return null;
        }

        private int FindMemberIndexUnlocked(string playerId)
        {
            if (string.IsNullOrEmpty(playerId))
                return -1;

            for (int i = 0; i < _members.Count; i++)
            {
                UgsPartyMemberInfo member = _members[i];
                if (member != null && string.Equals(member.PlayerId, playerId, StringComparison.Ordinal))
                    return i;
            }

            return -1;
        }

        private UgsPartyInviteInfo FindInviteUnlocked(string inviteId)
        {
            string normalized = NormalizeId(inviteId);
            if (string.IsNullOrEmpty(normalized))
                return null;

            for (int i = 0; i < _invites.Count; i++)
            {
                UgsPartyInviteInfo invite = _invites[i];
                if (invite != null && string.Equals(invite.InviteId, normalized, StringComparison.Ordinal))
                    return invite;
            }

            return null;
        }

        private void UpdateLeaderFlagsUnlocked()
        {
            for (int i = 0; i < _members.Count; i++)
            {
                UgsPartyMemberInfo member = _members[i];
                if (member == null)
                    continue;

                member.IsLeader = string.Equals(member.PlayerId, _leaderPlayerId, StringComparison.Ordinal);
            }
        }

        private UgsPartyState BuildStateUnlocked()
        {
            var state = new UgsPartyState
            {
                PartyId = _partyId,
                PartyCode = _partyCode,
                LeaderPlayerId = _leaderPlayerId,
                MaxMembers = _maxMembers,
                SelectedMapId = _selectedMapId,
                SelectedMode = _selectedMode,
                FollowRelayCode = _followRelayCode,
                FollowRoomId = _followRoomId,
                FollowMapId = _followMapId,
                FollowMode = _followMode,
                Members = new List<UgsPartyMemberInfo>(_members.Count)
            };

            for (int i = 0; i < _members.Count; i++)
            {
                UgsPartyMemberInfo member = _members[i];
                if (member != null)
                    state.Members.Add(member.Clone());
            }

            return state;
        }

        private void ClearPartyUnlocked()
        {
            _partyId = string.Empty;
            _partyCode = string.Empty;
            _leaderPlayerId = string.Empty;
            _maxMembers = DefaultMaxMembers;
            _selectedMapId = "mirage";
            _selectedMode = "Competitive";
            _followRelayCode = string.Empty;
            _followRoomId = string.Empty;
            _followMapId = string.Empty;
            _followMode = string.Empty;
            _members.Clear();
            _invites.Clear();
        }

        private void PublishPartyChanged()
        {
            UgsPartyState snapshot;
            lock (_lock)
            {
                snapshot = HasPartyUnlocked() ? BuildStateUnlocked() : new UgsPartyState();
            }

            PartyChanged?.Invoke(snapshot);
        }

        private void RaiseError(string message)
        {
            string safeMessage = string.IsNullOrWhiteSpace(message) ? "Unknown party error." : message;
            Debug.LogWarning($"[UgsPartyService] {safeMessage}");
            Error?.Invoke(safeMessage);
        }

        private static void RefreshInviteStatusUnlocked(UgsPartyInviteInfo invite, DateTime utcNow)
        {
            if (invite == null)
                return;

            if (invite.Status == UgsPartyInviteStatus.Pending && invite.IsExpired(utcNow))
                invite.Status = UgsPartyInviteStatus.Expired;
        }

        private static string NormalizeId(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
        }

        private static string NormalizeName(string value, string fallbackId)
        {
            if (!string.IsNullOrWhiteSpace(value))
                return value.Trim();

            if (string.IsNullOrWhiteSpace(fallbackId))
                return string.Empty;

            string id = fallbackId.Trim();
            return id.Length <= 8 ? $"Player-{id}" : $"Player-{id.Substring(0, 8)}";
        }

        private static string NormalizeCode(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            return new string(value.Trim().Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        }

        private static int ClampMaxMembers(int maxMembers)
        {
            if (maxMembers < MinMembers)
                return MinMembers;
            if (maxMembers > PartyHardMaxMembers)
                return PartyHardMaxMembers;
            return maxMembers;
        }

        // Mirrors RoomRules.ValidMapId without taking a Core dependency in this service.
        private static string NormalizeMapId(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            string normalized = value.Trim().ToLowerInvariant();
            if (normalized.Length > 40 || normalized == "training")
                return null;

            foreach (char c in normalized)
            {
                bool valid = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_';
                if (!valid)
                    return null;
            }

            return normalized;
        }

        private static string NormalizeMode(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            string normalized = value.Trim();
            if (string.Equals(normalized, "Competitive", StringComparison.OrdinalIgnoreCase)) return "Competitive";
            if (string.Equals(normalized, "Wingman", StringComparison.OrdinalIgnoreCase)) return "Wingman";
            if (string.Equals(normalized, "Casual", StringComparison.OrdinalIgnoreCase)) return "Casual";
            if (string.Equals(normalized, "Practice", StringComparison.OrdinalIgnoreCase)) return "Practice";
            return null;
        }

        private static string GeneratePartyCode()
        {
            // Short, human-shareable code; avoids ambiguous chars. The code is an
            // entry credential, so it comes from a cryptographic RNG.
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            var chars = new char[6];

            for (int i = 0; i < chars.Length; i++)
                chars[i] = alphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(alphabet.Length)];

            return new string(chars);
        }
    }
}