# UGS Dashboard Setup

**Status:** Operational setup guide (Wave 5 / Iceman-48)  
**Date:** 2026-12-01  
**Repo:** `C:\cs2`  
**Unity:** `6000.3.29f1` (`ProjectSettings/ProjectVersion.txt`)

This document describes how to configure Unity Gaming Services (UGS) for the CS2 prototype: project linking, dashboard services, environments, queues, and local runtime configuration. It complements `docs/ugs/UGS_MIGRATION_MATRIX.md`, which covers migration architecture and contracts.

## 1. Scope and Current Repo State

### In-repo artifacts

| Area | Path | Notes |
|---|---|---|
| Runtime config | `Assets/Scripts/Network/UGS/Core/UgsConfig.cs` | Environment/profile/feature flags; defaults to `production`, `default`, `useUGSNetworking=false`. |
| Bootstrap | `Assets/Scripts/Network/UGS/Core/UgsBootstrap.cs` | Initializes Unity Services Core with environment/profile options; exposes state/events. |
| Runtime installer | `Assets/Scripts/Network/UGS/Core/UgsRuntimeInstaller.cs` | Reflection-based startup hook; initializes UGS only when `UgsConfig.UseUGSNetworking` is enabled. |
| Queue catalog (code) | `Assets/Scripts/Network/UGS/Matchmaking/UgsQueueCatalog.cs` | Canonical queue IDs and gameplay/map rules used by code. |
| Matchmaker service | `Assets/Scripts/Network/UGS/Matchmaking/UgsMatchmakerService.cs` | Ticket create/poll/assignment/cancel wrapper; compile-safe when Matchmaker package is absent. |
| Queue configs (dashboard JSON) | `docs/ugs/matchmaking/*.json` | Matchmaker queue definitions to mirror in Unity Dashboard. |
| Migration matrix | `docs/ugs/UGS_MIGRATION_MATRIX.md` | Target architecture, package candidates, risks, phased plan. |

### Current repo state (updated)

- `Packages/manifest.json` includes `com.unity.services.core` (`1.14.0`), `com.unity.services.authentication` (`3.4.1`), `com.unity.services.multiplayer` (`1.1.3`, which bundles Sessions/Lobbies, Relay, and Matchmaker), `com.unity.services.qos` (`1.3.0`), `com.unity.services.vivox` (`16.6.0`), `com.unity.netcode.gameobjects` (`1.12.0`), and `com.unity.transport` (`2.4.0`). Do **not** install standalone `com.unity.services.matchmaker` alongside `com.unity.services.multiplayer` `1.1.3` (causes `CS0433` duplicate type conflicts).
- `ProjectSettings/ProjectSettings.asset` is linked to `Cs2JoJo` (`cloudProjectId: 22bf844b-1c9a-4b64-a5d1-9014663627c3`, `organizationId: miguelbpercymtsvlo3s`) with all UGS/Vivox scripting defines enabled on `Standalone` and `Android`.
- `UgsConfig.DefaultEnvironment` is set to `development` during integration/QA (`UgsConfig.DevelopmentEnvironment`), with `UgsConfig.ProductionEnvironment` (`production`) ready for release promotion.
- Auth uses **Username/Password** as primary sign-in with **Anonymous** enabled as fallback; Vivox **Speech-to-Text (STT)** is disabled by default and exposed as an opt-in toggle in Voice Settings.

## 2. Prerequisites

1. **Unity Editor:** `6000.3.29f1` (project version).
2. **Unity Project ID:** a Unity Cloud project linked to this Unity project.
3. **Dashboard access:** Unity account with permission to manage Authentication, Relay, Multiplayer/Matchmaker, Vivox, and Environments for the project.
4. **Package validation:** confirm compatible versions for UGS packages before adding them to `Packages/manifest.json`. Candidate packages are listed in `UGS_MIGRATION_MATRIX.md`.
5. **No secrets in git:** do not commit service keys, tokens, or credentials. Use Unity Dashboard project linking and environment-scoped configuration.

## 3. Unity Dashboard Project Setup

### 3.1 Link the Unity project

1. Open the project in Unity 6000.3.29f1.
2. In Unity Editor, open **Edit > Project Settings > Services**.
3. Sign in to the Unity account/organization that owns the target dashboard project.
4. Link this project to the correct Unity Cloud **Organization** and **Project ID**.
5. Confirm `ProjectSettings/ProjectSettings.asset` is updated by Unity with the linked `cloudProjectId` and `organizationId`. Review the diff carefully; these identifiers are project metadata, not secret keys.

### 3.2 Create/verify environments

Create environments in Unity Dashboard to match how the game will be operated. The runtime config defaults to `production`.

| Environment | Purpose | `UgsConfig.EnvironmentName` | Notes |
|---|---|---|---|
| `development` | Local/dev testing, dashboard iteration | `development` | Safe default for initial integration testing. |
| `staging` | Pre-release validation / soak | `staging` | Optional but recommended before production rollout. |
| `production` | Live player traffic | `production` | Default in `UgsConfig`. |

**Rules:**
- Environment names in Dashboard must exactly match `UgsConfig.EnvironmentName`.
- Keep queue/service configuration consistent across environments, except deliberate test differences.
- Use separate dashboard environments for destructive matchmaking/queue experiments.

## 4. Enable Required UGS Services

Enable services in the Unity Dashboard for the linked project. The table below reflects the codebase's intended client-hosted architecture.

| Service | Dashboard action | Required | Repo evidence / notes |
|---|---|---:|---|
| **Authentication** | Enable Authentication; configure Anonymous Sign-In provider. | Yes | `UgsBootstrap` initializes Unity Services; Auth service wrappers exist under `Assets/Scripts/Network/UGS/Auth/`. Anonymous sign-in is the planned MVP path. |
| **Relay** | Enable Relay service. | Yes | Client-hosted target uses Relay allocations/join codes. Service wrapper: `Assets/Scripts/Network/UGS/Relay/UgsRelayService.cs`. |
| **Sessions / Multiplayer** | Enable Sessions/Multiplayer service used by the selected package path. | Yes | Session services exist under `Assets/Scripts/Network/UGS/Sessions/`. Confirm Sessions vs Lobby API based on validated package. |
| **Matchmaker** | Enable Matchmaker; create queues from `docs/ugs/matchmaking/*.json`. | Phase 2 / optional | Queue catalog and matchmaker wrappers exist under `Assets/Scripts/Network/UGS/Matchmaking/`. Direct join code should remain available. |
| **Vivox** | Enable Vivox; configure voice/text credentials in dashboard. | Phase 2/3 / optional | Vivox wrappers exist under `Assets/Scripts/Network/UGS/Vivox/`. Keep isolated behind feature flags/config. |
| **QoS** | Enable QoS if used by matchmaking/region selection. | Optional | `UgsQoSService.cs` exists; verify package/API support before relying on it. |

## 5. Matchmaking Queues

The code catalog and dashboard JSON files must stay aligned. Code is authoritative for queue IDs used by gameplay; JSON files are the dashboard-facing queue definitions.

| Queue ID | Code definition | Dashboard JSON | Mode | Players | Backfill | Timeout | Notes |
|---|---|---|---|---:|---:|---:|---|
| `premier-5v5` | `UgsQueueCatalog.Premier5v5` | `docs/ugs/matchmaking/premier_5v5.json` | Premier 5v5 | 10 (5v5) | No | 120s | Pick/ban map selection in code; bomb 2 sites, MR13, overtime. |
| `competitive-5v5` | `UgsQueueCatalog.Competitive5v5` | `docs/ugs/matchmaking/competitive_5v5.json` | Competitive 5v5 | 10 (5v5) | No | 90s | Competitive pool; bomb 2 sites, MR13, overtime. |
| `wingman-2v2` | `UgsQueueCatalog.Wingman2v2` | `docs/ugs/matchmaking/wingman_2v2.json` | Wingman 2v2 | 4 (2v2) | No | 60s | Wingman pool; bomb 1 site, MR9, overtime. |
| `deathmatch` / `deathmatch-backfill` | `UgsQueueCatalog.Deathmatch` | `docs/ugs/matchmaking/deathmatch_backfill.json` | Deathmatch | 1-10 | Yes | 45s | JSON queue name is `deathmatch-backfill`; code queue ID is `deathmatch`. Verify and normalize naming before enabling matchmaking in production. |

### Queue setup checklist

1. Open Unity Dashboard > Matchmaker > Queues for the target environment.
2. Create/update queues using the corresponding JSON in `docs/ugs/matchmaking/`.
3. Confirm `maxPlayersPerTicket`, team counts, player counts, timeout, and backfill settings match the intended gameplay mode.
4. Confirm queue names/IDs used by dashboard match the IDs the client sends (`UgsQueueIds` / `UgsQueueCatalog`).
5. For `deathmatch-backfill`, resolve the naming mismatch (`deathmatch` in code vs `deathmatch-backfill` JSON/name) before rollout. Pick one canonical ID and update code, JSON, dashboard, and docs together.
6. Publish queue configuration to the intended environment and record the change in release notes/runbook.

## 6. Environment Variables, Secrets, and Config

### 6.1 What must not be committed

Do **not** commit:

- Unity service account keys, API keys, or secret tokens.
- Vivox credentials/secrets if provided outside normal Unity project linking.
- Matchmaker service credentials, cloud function secrets, or dashboard export files containing secrets.
- Player PII, access tokens, or raw diagnostics containing credentials.

### 6.2 Where configuration lives

| Config | Location | Secret? | Owner | Notes |
|---|---|---:|---|---|
| Unity project link | Unity Editor / `ProjectSettings/ProjectSettings.asset` (`cloudProjectId`, `organizationId`) | No (project identifiers) | Dev/Release | Required for UGS initialization against dashboard project. |
| UGS runtime config | `UgsConfig` (`Assets/Scripts/Network/UGS/Core/UgsConfig.cs`) | No | Gameplay/Netcode | Set `EnvironmentName`, `ProfileName`, `UseUGSNetworking`, `InitializeOnStartup`, `VerboseLogging`. |
| Dashboard service config | Unity Dashboard | Usually no, but may manage sensitive credentials | Ops/LiveOps | Queues, Auth providers, Relay/Sessions/Vivox settings. |
| CI/build credentials | CI secret store / local secure env vars | Yes | Build/Release | Use secret manager; never store in repo or plain-text build scripts. |

### 6.3 Local development configuration

- **Default behavior:** `UgsConfig.CreateDefault()` uses `development` (`UgsConfig.DefaultEnvironment`) during QA, `default` profile, `UseUGSNetworking=false`, `InitializeOnStartup=true`, `VerboseLogging=false`. Promote `DefaultEnvironment` (or scene override) to `production` for final release builds.
- **Safe local testing:** use a `development` UGS environment and a non-production project/dashboard configuration when possible.
- **Feature flag:** keep `UseUGSNetworking` disabled until packages, project linking, and dashboard services are ready.
- **Profiles:** `ProfileName` isolates local service state; use distinct profiles when testing multiple local clients on one machine if supported by the installed UGS packages.

### 6.4 Recommended operational practice

- Treat dashboard changes as release-managed configuration. Record who changed what, when, and in which environment.
- Export or screenshot queue configs before major edits.
- Prefer environment-specific rollout: `development` -> `staging` -> `production`.
- For incidents, capture dashboard timestamps, environment, queue name, and session/match/ticket IDs.

## 7. Verification Checklist

Before declaring UGS dashboard setup ready:

- [ ] Unity project is linked to the correct Cloud Project ID and Organization.
- [ ] `development`/`staging`/`production` environments exist as needed and match `UgsConfig.EnvironmentName`.
- [ ] Authentication is enabled; Anonymous Sign-In works in a development build/editor.
- [ ] Relay is enabled and host/client can obtain/join allocations in the target environment.
- [ ] Sessions/Multiplayer service is enabled and session create/join flow works.
- [ ] Matchmaker queues exist for the target environment and match `docs/ugs/matchmaking/*.json`.
- [ ] Queue ID naming mismatch for deathmatch is resolved or explicitly tracked.
- [ ] Vivox is enabled/configured only if voice is being rolled out; credentials are not in repo.
- [ ] `UgsConfig.UseUGSNetworking` is enabled only in builds/environments intended for UGS.
- [ ] Smoke test: two clients can authenticate, create/join session, and complete a basic match flow.

## 8. References

- `docs/ugs/UGS_MIGRATION_MATRIX.md`
- `docs/ugs/UGS_RUNBOOK.md`
- `docs/ugs/matchmaking/competitive_5v5.json`
- `docs/ugs/matchmaking/premier_5v5.json`
- `docs/ugs/matchmaking/wingman_2v2.json`
- `docs/ugs/matchmaking/deathmatch_backfill.json`
- `Assets/Scripts/Network/UGS/Core/UgsConfig.cs`
- `Assets/Scripts/Network/UGS/Core/UgsBootstrap.cs`
- `Assets/Scripts/Network/UGS/Matchmaking/UgsQueueCatalog.cs`
- `Assets/Scripts/Network/UGS/Matchmaking/UgsMatchmakerService.cs`
