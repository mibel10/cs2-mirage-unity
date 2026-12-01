# UGS Migration Matrix — Legacy Custom UDP Relay to Unity Gaming Services

**Status:** Draft (Wave 1 / Iceman-01)  
**Date:** 2026-12-01  
**Repo:** `C:\cs2`  
**Unity:** `6000.3.29f1` (`ProjectSettings/ProjectVersion.txt`)  
**Target architecture:** Client-hosted (no dedicated game servers). One player hosts; peers connect through UGS Relay.  
**Scope:** Technical migration plan and integration contracts. This document does **not** implement UGS.

## 1. Current-State Audit

### 1.1 Source Files Reviewed

| File | Role | Key responsibilities |
|---|---|---|
| `Assets/Scripts/Multiplayer/OnlineMultiplayerManager.cs` | Transport + session + protocol | Noray relay registration, invite code `CS2-<hex(openId|roomCode)>`, host/client UDP, reliable wrapper `R|seq|payload` + `ACK`, heartbeat `PING/PONG`, reconnect, state sync, round/bomb messages, anti-cheat bounds/speed clamp. |
| `Assets/Scripts/Core/GameManager.cs` | Match authority / game rules | Offline/online/training modes, round lifecycle, bomb plant/defuse/explode, win conditions, scoring, money, spectator, online warmup/round start/sync/end handling. |
| `Assets/Scripts/UI/MainMenuController.cs` | Online UI flow | Host/join by invite code, team/map selection, copy/paste code, status display, enters online match on host-ready/client-joined. |
| `Assets/Scripts/UI/HUDController.cs` | HUD/telemetry display | Round/score/timer, killfeed, warnings, defuse bar, scoreboard, FPS/ping/loss overlay from `OnlineMultiplayerManager.Telemetry`. |
| `Assets/Scripts/Multiplayer/NetworkTelemetry.cs` | Telemetry | RTT, RFC3550 jitter, packet loss %, upload/download KB/s, simulated latency/loss for QA. |
| `Assets/Scripts/Multiplayer/ReconnectSnapshot.cs` | Reconnect state | JSON-serialized snapshot (round/scores/time/bomb/carrier/placeholder player state). |
| `Assets/Scripts/Multiplayer/RemotePlayerAvatar.cs` | Remote representation | Spawn, interpolation, visual/hitboxes, `ApplyNetworkState`. |
| `Assets/Scripts/Multiplayer/RemoteHitbox.cs` | Hit registration | Head/body damage multiplier routed to avatar owner. |
| `Packages/manifest.json` | Package baseline | No UGS packages. Has `com.unity.multiplayer.center` 1.0.1 and `com.unity.ugui` only; no NGO/Relay/Lobby/Auth/Matchmaker/Vivox. |

### 1.2 Current Runtime Topology

```text
[Host Player] --TCP control--> Noray foxssake.studio:8890 (register-host, connect-relay)
[Host/Client] --UDP reg-->    Noray foxssake.studio:8809 ("PID" -> "OK")
[Host/Client] --UDP game-->   Relay endpoint assigned by Noray ("$rwx" handshake)
                         \
                          > Custom pipe-delimited messages, host-authoritative gameplay
```

- **No dedicated server.** Host is a player process (`IsHost == true`, `LocalPeerId == 1`).
- **Session identity:** invite code encodes `openId|roomCode`; room code is 5 chars.
- **Transport:** raw `System.Net.Sockets.TcpClient`/`UdpClient`, background threads, `ConcurrentQueue` marshaling to Unity main thread.
- **Reliability:** manual selective reliability. `R|seq|payload` + `ACK|seq`, resend up to 15 attempts every 160ms, duplicate suppression per endpoint (256 seq window).
- **Authority:** host validates movement bounds/speed, clamps damage, relays/broadcasts gameplay events, decides round end in online defuse mode.

### 1.3 Current Capability Matrix

| Capability | Current implementation | Evidence | Migration disposition |
|---|---|---|---|
| Player identity | Local display name only; no persistent account. | `MainMenuController.onlineNameInput`, `LocalPlayerName` | Replace with UGS Authentication player ID + profile name. Keep display name as cosmetic. |
| Session creation | Host registers on Noray, generates room code/invite code, copies to clipboard. | `StartHostAsync`, `RegisterOnNoray`, `BuildInviteCode`, `OnHostReady` | Replace with Lobby/Session create + Relay allocation + join code. |
| Session discovery/join | Manual invite-code paste; parse `CS2-` hex payload. | `TryParseInviteCode`, `JoinByCodeAsync`, `ClientSetupWorker` | Replace with Session/Lobby join code; optionally add browse/query later. |
| Transport/connectivity | Noray relay UDP punch-through with `$rwx` handshake. | `HostControlLoop`, `ClientSetupWorker`, `UdpReceiveLoop` | Replace with Unity Relay + NGO/UTP or Relay-integrated transport. |
| Host migration | None. Host disconnect causes client reconnect attempts then failure. | `RunNetworkMaintenance` client timeout, `Disconnect` | Out of initial scope for client-hosted MVP; design interface for future host migration if UGS/session supports it. |
| Reconnect | Client retries `JoinByCodeAsync` up to 3 times; host sends `ROUND_SYNC` with optional base64 snapshot. | `_reconnectAttempts`, `SendRoundSyncToPeer`, `ReconnectSnapshot` | Replace with session rejoin + NGO reconnect/scene/state resync; keep snapshot contract for gameplay state. |
| State sync | 15-64 Hz unreliable `STATE` with delta gating; interpolation on remotes. | `Update` state send, `STATE` handler, `RemotePlayerAvatar.ApplyNetworkState` | Replace with NGO NetworkVariables/NetworkTransform or custom network messages over NGO. |
| Gameplay events | Reliable custom messages: `HIT`, `KILL`, `ROUND_START/SYNC/END`, `BOMB_*`, `JOIN/LEAVE/WELCOME/REJECT`, `RECONCILE`. | `ProcessPacket`, public send/broadcast methods | Map to NGO RPCs/custom messages and session/player state. |
| Voice/chat | None. | N/A | Add Vivox v16; text chat optional. |
| Matchmaking | None; invite-code only. | N/A | Add Matchmaker as optional layer over Sessions/Lobby; keep direct join code. |
| Telemetry | Local RTT/jitter/loss/bandwidth, HUD display, simulator. | `NetworkTelemetry`, `HUDController.UpdateFpsCounter` | Preserve telemetry interface; feed from NGO/UTP/Relay stats where available. |
| Anti-cheat / validation | Host bounds check, speed burst reconcile, damage clamp. | `STATE`/`HIT` handlers | Keep server-authoritative host checks; move to network message handlers/NetworkBehaviour server RPC validation. |
| Security | No auth, no encryption beyond relay transport, no trusted identity. | Invite code contains openId but no auth token | UGS Auth + Relay join allocation + session access tokens; never trust client gameplay authority. |

### 1.4 Current Protocol Inventory (Migration Mapping Input)

| Message | Reliability | Direction | Purpose | UGS/NGO target |
|---|---:|---|---|---|
| `HELLO` | Reliable | Client -> Host | Join request with room code, name, team. | Session join + player metadata / custom approve flow. |
| `WELCOME` | Reliable | Host -> Client | Assigned peer ID, host info, map. | Join acceptance, session properties, spawn/init RPC. |
| `REJECT` | Reliable | Host -> Client | Join denied. | Session join failure / approval denial. |
| `JOIN` / `LEAVE` | Reliable | Host -> Clients | Roster updates. | Session player joined/left events. |
| `STATE` | Unreliable | Client -> Host, Host -> Clients | Position/yaw/crouch/hp/alive/kills/deaths. | NetworkTransform + NetworkVariables / custom state message. |
| `RECONCILE` | Reliable | Host -> Client | Authoritative position correction. | Server-side correction / ClientNetworkTransform reconciliation. |
| `SHOOT` | Unreliable | Client -> Host -> Clients | Cosmetic/audio shot event. | Client RPC/proxy RPC or NetworkList/event; validate rate. |
| `HIT` | Reliable | Client -> Host/target | Damage request/application. | ServerRpc `RequestHit` + host validation + ClientRpc/targeted update. |
| `KILL` | Reliable | Client/Host -> Host/Clients | Killfeed/reward event. | Host-authoritative kill event RPC. |
| `ROUND_START/SYNC/END` | Reliable | Host -> Clients | Round lifecycle and reconnect sync. | NetworkVariables + ClientRpc; snapshot on late join/reconnect. |
| `BOMB_PLANT_REQ`/`BOMB_PLANTED` | Reliable | Client <-> Host | Plant request and authoritative planted state. | ServerRpc request, host validates, ClientRpc/state replicate. |
| `BOMB_DEFUSE_REQ` | Reliable | Client -> Host | Defuse request. | ServerRpc request, host validates. |
| `BOMB_EXPLODED` | Reliable | Host -> Clients | Explosion event. | ClientRpc/event. |
| `PING`/`PONG` | Unreliable | Both | RTT/loss telemetry. | Transport/NGO stats; keep app-level ping only if needed. |

## 2. Target UGS Client-Hosted Architecture

### 2.1 Service Roles

| UGS Service | Role in target architecture | Required for MVP | Notes |
|---|---|---:|---|
| **Authentication** | Persistent anonymous/player identity, session token for other UGS services. | Yes | Start with Anonymous Sign-In; allow platform/provider upgrade later. |
| **Relay** | NAT traversal/data relay for client-hosted sessions; no dedicated game server. | Yes | Host allocates Relay, publishes join code/allocation to Session; clients join allocation. |
| **Sessions** (Lobby-era Sessions API / Multiplayer Services Sessions) | Session lifecycle, join code, player metadata, host/player roster, properties. | Yes | Prefer modern Sessions package over legacy Lobby where compatible with Unity 6000.3 and NGO. |
| **Matchmaker** | Optional queue/rule-based matchmaking that creates/places players into Sessions. | No (Phase 2) | Keep direct join code as primary UX. |
| **Vivox v16** | Voice comms (team/party/session channel), mute/block, device controls. | No (Phase 2/3) | Use v16 package/API only; isolate behind voice interface. |

### 2.2 Target Topology

```text
[Player] -> UGS Authentication
    |-> Host: Create Relay Allocation + Session (join code, map, mode, host id)
    |-> Client: Join Session by code -> Receive Relay join data -> Connect NGO client
    |-> Optional: Matchmaker queue -> Session assignment
    `-> Optional: Vivox login/join channel

[Host Client = NGO Host/Server authority]
    |- NGO/UTP over Relay
    |- authoritative round/bomb/damage validation
    `- replicated state to NGO clients
```

### 2.3 Package Candidates

> Versions must be resolved against Unity 6000.3.29f1 compatibility at implementation time. Pin exact versions in `Packages/manifest.json` after validation in-editor.

| Package | Candidate | Purpose | Risk / validation |
|---|---|---|---|
| `com.unity.services.core` | Latest compatible | UGS initialization/bootstrap. | Verify Unity 6000.3.29f1 compatibility. |
| `com.unity.services.authentication` | Latest compatible | Anonymous sign-in, player ID. | Confirm token persistence and editor/player parity. |
| `com.unity.services.multiplayer` | Latest compatible | Sessions/Lobby + Relay integration workflow (preferred modern path). | Validate API shape: Sessions vs Lobby classes; confirm client-hosted Relay path. |
| `com.unity.transport` | UTP 2.x compatible | Low-level transport used by NGO. | Must match NGO version constraints. |
| `com.unity.netcode.gameobjects` | NGO 2.x compatible | NetworkBehaviour, RPCs, NetworkVariables, spawning, scene mgmt. | Major refactor: current code is not NGO-based. |
| `com.unity.services.matchmaker` | Latest compatible | Queue-based matchmaking. | Optional; requires backend rules/tickets; not needed for invite-code MVP. |
| `com.unity.services.vivox` | v16.x | Voice chat. | Validate v16 API and platform credentials; isolate from gameplay netcode. |
| `com.unity.multiplayer.tools` (dev) | Optional | Profiler/network debugging. | Dev-only. |

**Manifest impact (planned):** add UGS/NGO packages; retain existing modules. Do not remove `com.unity.multiplayer.center` until confirmed unused.

## 3. Integration Contracts / Interfaces

The migration should introduce adapters so gameplay code does not call UGS/NGO APIs directly. Existing `OnlineMultiplayerManager` can become a facade during transition, then be split.

### 3.1 Proposed Contracts

```csharp
// Namespace suggestion: CS2Prototype.Multiplayer.Services
public interface IAuthService
{
    Task<AuthState> SignInAsync(bool silent = true, CancellationToken ct = default);
    string PlayerId { get; }
    string DisplayName { get; }
    bool IsSignedIn { get; }
}

public interface ISessionService
{
    Task<SessionInfo> CreateHostSessionAsync(CreateSessionRequest req, CancellationToken ct = default);
    Task<SessionInfo> JoinByCodeAsync(string joinCode, JoinSessionRequest req, CancellationToken ct = default);
    Task LeaveAsync(CancellationToken ct = default);
    SessionInfo Current { get; }
    event Action<SessionInfo> SessionChanged;
    event Action<SessionPlayerInfo> PlayerJoined;
    event Action<string> PlayerLeft;
}

public interface IRelayTransportService
{
    Task<RelayHostAllocationInfo> AllocateHostAsync(int maxConnections, CancellationToken ct = default);
    Task<RelayJoinAllocationInfo> JoinAsync(string joinCode, CancellationToken ct = default);
    Task ConfigureHostTransportAsync(RelayHostAllocationInfo alloc, CancellationToken ct = default);
    Task ConfigureClientTransportAsync(RelayJoinAllocationInfo alloc, CancellationToken ct = default);
    NetworkTransportStats GetStats();
}

public interface IMatchmakerService
{
    Task<MatchmakingTicket> EnqueueAsync(MatchmakingRequest req, CancellationToken ct = default);
    Task CancelAsync(string ticketId, CancellationToken ct = default);
    event Action<MatchmakingTicket> TicketUpdated;
}

public interface IVoiceService
{
    Task InitializeAsync(CancellationToken ct = default);
    Task JoinSessionChannelAsync(string sessionId, CancellationToken ct = default);
    Task LeaveChannelAsync(CancellationToken ct = default);
    Task SetMutedAsync(bool muted, CancellationToken ct = default);
}
```

### 3.2 Gameplay/Network Contract Boundary

| Boundary | Current owner | Target owner | Contract |
|---|---|---|---|
| UI host/join | `MainMenuController` | `MainMenuController` -> `IMultiplayerSessionController` | UI calls `Create/Join/Leave/CopyCode`; receives status/events; no socket/protocol knowledge. |
| Match rules | `GameManager` | `GameManager` / host authority component | GameManager consumes network events (`OnRoundStart`, `OnRoundEnd`, etc.) through interface; host-only decisions behind `INetworkAuthority`. |
| Player state replication | `OnlineMultiplayerManager.Update` + `STATE` | NGO NetworkTransform/NetworkVariables or state sender component | `INetworkPlayerStateSync.PublishLocalState(LocalPlayerStateDto)`; remote receives via replicated state. |
| Reliable gameplay events | Custom `SendReliableToEndpoint` | NGO ServerRpc/ClientRpc/custom messages | `IGameplayNetworkEvents.RequestPlant`, `RequestDefuse`, `ReportHit`, `NotifyKill`, `BroadcastRound*`. |
| Telemetry | `NetworkTelemetry` | `NetworkTelemetry` + transport adapter | `INetworkTelemetrySource.Sample()` fills ping/jitter/loss/bitrate; HUD reads same DTO. |
| Reconnect snapshot | `ReconnectSnapshot` | `ReconnectSnapshot` + session/rejoin service | `IReconnectStateProvider.Capture()` / `Apply()`; host stores authoritative snapshot; client applies after rejoin/spawn. |

### 3.3 DTOs / Event Contracts (minimum)

```csharp
public struct SessionInfo {
    string SessionId; string JoinCode; string MapId; string Mode;
    string HostPlayerId; bool IsHost; int MaxPlayers; SessionState State;
}

public struct SessionPlayerInfo {
    string PlayerId; string DisplayName; string Team; int PeerSlot; bool IsHost;
}

public struct LocalPlayerStateDto {
    Vector3 Position; float Yaw; bool Crouch; float Health; bool Alive;
    int Kills; int Deaths; int Tick;
}

public struct RoundSyncDto {
    int Round; int CtScore; int TScore; float TimeRemaining;
    bool IsFreeze; bool IsWarmup; int BombCarrierPeerId;
    bool BombPlanted; Vector3 BombPos; string BombSite; float BombTimeRemaining;
}
```

### 3.4 Compatibility Contract During Migration

- Keep existing public events on `OnlineMultiplayerManager` temporarily (`OnHostReady`, `OnClientJoined`, `OnRound*`, bomb events) as an adapter facade.
- Introduce a feature flag: `MultiplayerBackend.LegacyNoray | UgsClientHosted`.
- GameManager/UI should target the facade/interface, not raw sockets or UGS SDK types.

## 4. Migration Matrix

| Area | Current | Target UGS | Change type | Risk | Owner phase | Acceptance criteria |
|---|---|---|---|---|---|---|
| Bootstrap/init | No UGS init. | Initialize UnityServices + sign in Authentication at startup/menu. | Additive | Medium: startup blocking/failure UX. | P1 | App boots offline-safe; auth retries; player ID available. |
| Session create/join | Noray TCP/UDP + invite code. | Sessions + Relay join code. | Replace | High: core flow regression. | P1 | Host creates session, client joins by code on two machines over internet. |
| Transport | Raw UDP/TCP sockets, manual reliability. | NGO + Unity Transport + Relay allocation. | Replace | High: protocol rewrite. | P1-P2 | Reliable/unreliable messages map; no background socket threads needed for gameplay. |
| Player identity/roster | Name/team in HELLO/WELCOME/JOIN. | Auth PlayerId + Session player data. | Replace | Medium: duplicate names, stale roster. | P1 | Roster shows stable player IDs/names; leave/join events accurate. |
| State replication | Manual `STATE` string at 15-64Hz. | NetworkVariables/NetworkTransform/custom ticks. | Replace | High: bandwidth/desync. | P2 | Movement/combat state within parity tolerance; no main-thread stalls. |
| Round/bomb authority | Host methods in OnlineMultiplayerManager/GameManager. | Host-authoritative ServerRpc handlers + replicated round state. | Refactor | High: gameplay regressions. | P2 | Existing online defuse round flow passes smoke tests. |
| Reconnect | Manual reconnect attempts + ROUND_SYNC snapshot. | Session rejoin + state resync/snapshot. | Refactor | High: edge cases. | P3 | Client rejoins mid-round; receives correct score/time/bomb state. |
| Matchmaking | None. | Matchmaker tickets -> Session. | Additive | Medium: backend config/rules. | P3 | Queue places two compatible players into same session. |
| Voice | None. | Vivox v16 channels. | Additive | Medium: platform/credentials/device UX. | P3 | Team/session voice join/mute/unmute works. |
| Telemetry/debug | Custom ping/jitter/loss HUD. | Preserve HUD; source from transport/runtime stats. | Adapt | Low | P2 | HUD shows RTT/loss; QA sim hooks retained or replaced. |
| Security/anti-cheat | Basic host bounds/speed/damage clamp. | Keep host validation; add Auth/session access control. | Adapt | High: trust boundaries. | P1-P3 | No unauth join; invalid movement/damage rejected host-side. |

## 5. Risks and Mitigations

| ID | Risk | Impact | Likelihood | Mitigation |
|---|---|---|---:|---|
| R1 | NGO/UTP/UGS package versions incompatible with Unity 6000.3.29f1. | Blocks migration. | Medium | Validate exact versions in an isolated branch/editor first; pin versions; document upgrade path. |
| R2 | Large refactor from raw socket singleton to NGO NetworkBehaviours. | Regression in round/bomb/combat. | High | Introduce adapter facade; migrate by vertical slices (connect/roster/state/round/bomb). |
| R3 | Client-hosted authority still vulnerable to host cheating. | Competitive integrity. | High | Keep host validation, log suspicious events, plan dedicated server path later; document trust model. |
| R4 | Session/Lobby API churn (Lobby legacy vs Sessions). | Rework. | Medium | Use `com.unity.services.multiplayer` Sessions path if compatible; isolate behind `ISessionService`. |
| R5 | Reconnect and mid-round join parity. | Bad UX/desync. | Medium | Define authoritative snapshot DTO; test reconnect matrix before removing legacy path. |
| R6 | Voice/chat credentials and privacy/compliance. | Release blocker. | Medium | Gate Vivox behind feature flag; add mute/block/report hooks; separate secrets/config. |
| R7 | Current UI assumes `CS2-` invite code format. | UX confusion. | Low | Support transition period: accept legacy code format in UI? No legacy backend; instead show clear new join code and migration note. |
| R8 | Background thread/socket assumptions in code. | Deadlocks/main-thread bugs during refactor. | Medium | Remove socket threads; use async/await + Unity main-thread dispatch only at service boundary. |

## 6. Implementation Plan (Actionable)

### Phase P0 — Spike / Foundation
- [ ] Confirm Unity 6000.3.29f1-compatible package versions for Auth, Multiplayer/Sessions, Relay, NGO, Transport, Vivox v16.
- [ ] Add packages in a dedicated branch and confirm editor compile.
- [ ] Create `CS2Prototype.Multiplayer.Services` interfaces and DTOs (no SDK refs in gameplay).
- [ ] Add `MultiplayerBackend` feature flag and adapter shell.

### Phase P1 — Auth + Session + Relay Connect
- [ ] Implement `UgsAuthService` (Anonymous Sign-In).
- [ ] Implement `UgsSessionRelayService` (host allocate Relay, create Session, publish join code; client join).
- [ ] Wire `MainMenuController` host/join to session controller; preserve status UX.
- [ ] Map join code copy/paste to UGS session join code.
- [ ] Add smoke test: two editors/builds connect over internet.

### Phase P2 — Gameplay Replication
- [ ] Introduce NGO NetworkManager/bootstrap for online mode.
- [ ] Replace `STATE` string replication with NetworkTransform/NetworkVariables/custom tick message.
- [ ] Replace HIT/KILL/BOMB/ROUND messages with ServerRpc/ClientRpc handlers.
- [ ] Keep host-authoritative validation currently in `ProcessPacket`.
- [ ] Adapt HUD telemetry to transport stats.

### Phase P3 — Reconnect, Matchmaker, Vivox
- [ ] Implement reconnect/resync using `ReconnectSnapshot` DTO + session rejoin.
- [ ] Add optional Matchmaker queue UI/flow.
- [ ] Add Vivox v16 session voice channel, mute/unmute, push-to-talk hook.
- [ ] Remove legacy Noray code path after parity and soak.

## 7. Acceptance / Test Matrix

| Test | Type | Pass criteria |
|---|---|---|
| Auth bootstrap | Playmode/manual | Anonymous sign-in succeeds; failure shows actionable UI. |
| Host create session | Manual/network | Join code generated; session visible in UGS dashboard/logs. |
| Client join by code | 2 clients | Client joins host over Relay; roster updates on both sides. |
| Round flow parity | Gameplay | Freeze, round start, plant, defuse, explode, timeout, score, money replicate. |
| Hit/kill authority | Gameplay/security | Damage validated host-side; invalid hit rejected; killfeed consistent. |
| Reconnect | Network fault | Client reconnects within window and receives round sync snapshot. |
| Telemetry | HUD | Ping/loss/jitter/bitrate visible or explicitly marked unavailable. |
| Voice (Phase 3) | Manual | Two players hear each other in same session/team channel; mute works. |

## 8. Open Decisions

1. **Sessions API choice:** Use `com.unity.services.multiplayer` Sessions if compatible with Unity 6000.3.29f1; otherwise fall back to Lobby+Relay composition. Confirm before P1 coding.
2. **NGO vs custom transport:** NGO is recommended for maintainability; custom netcode over UTP is possible but duplicates work already in NGO. Default recommendation: NGO.
3. **Host migration:** Not in MVP. If required, evaluate Multiplayer Services host migration capabilities and state snapshot requirements.
4. **Dedicated server path:** Current target is client-hosted only. Keep authority boundaries explicit so dedicated server can be added later.
5. **Legacy Noray removal:** Keep behind feature flag until UGS path reaches parity and passes soak tests.

## 9. File/Contract Deliverables for Next Waves

| Deliverable | Suggested path | Purpose |
|---|---|---|
| Service interfaces/DTOs | `Assets/Scripts/Multiplayer/Services/*.cs` | SDK-agnostic contracts. |
| UGS adapters | `Assets/Scripts/Multiplayer/Services/Ugs/*.cs` | Auth/Session/Relay/Vivox/Matchmaker implementations. |
| Network facade | `Assets/Scripts/Multiplayer/OnlineMultiplayerManager.cs` (refactor) | Preserve UI/GameManager integration while backend changes. |
| NGO gameplay objects | `Assets/Scripts/Multiplayer/Netcode/*.cs` | NetworkBehaviours, RPCs, synced state. |
| Migration tests/checklist | `docs/ugs/UGS_MIGRATION_TESTPLAN.md` | Manual and automated validation matrix. |
