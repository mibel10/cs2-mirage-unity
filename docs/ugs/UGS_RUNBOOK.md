# UGS Runbook

**Status:** Operational runbook (Wave 5 / Iceman-48)  
**Date:** 2026-12-01  
**Repo:** `C:\cs2`  
**Scope:** Unity Gaming Services (UGS) dashboard operations, queues, environment/secrets handling, and incident response for the CS2 prototype.

Use this runbook during setup, rollout, live operations, and incident response. For initial configuration details, see `docs/ugs/UGS_DASHBOARD_SETUP.md`. For architecture/migration context, see `docs/ugs/UGS_MIGRATION_MATRIX.md`.

## 1. Service Inventory

| Component | Type | Location / Identifier | Owner | Notes |
|---|---|---|---|---|
| UGS runtime config | Code/config | `Assets/Scripts/Network/UGS/Core/UgsConfig.cs` | Netcode | Controls `EnvironmentName`, `ProfileName`, `UseUGSNetworking`, `InitializeOnStartup`, `VerboseLogging`. |
| UGS bootstrap | Code | `Assets/Scripts/Network/UGS/Core/UgsBootstrap.cs` | Netcode | Initializes Unity Services; emits state/failure events; logs `[UgsBootstrap]`. |
| Runtime installer | Code | `Assets/Scripts/Network/UGS/Core/UgsRuntimeInstaller.cs` | Netcode | Attempts init only when `UseUGSNetworking` is enabled. |
| Matchmaker queue catalog | Code | `Assets/Scripts/Network/UGS/Matchmaking/UgsQueueCatalog.cs` | Netcode/Design | Canonical queue IDs: `premier-5v5`, `competitive-5v5`, `wingman-2v2`, `deathmatch`. |
| Matchmaker dashboard configs | Config | `docs/ugs/matchmaking/*.json` | LiveOps/Netcode | Source files for dashboard queue definitions. |
| UGS project link | Unity project metadata | `ProjectSettings/ProjectSettings.asset` | Release/DevOps | `cloudProjectId` and `organizationId` must point to the intended Unity Cloud project. |
| Unity Dashboard | External | Unity Cloud Dashboard | LiveOps/Release | Environment, Auth, Relay, Sessions/Multiplayer, Matchmaker, Vivox configuration. |

## 2. Normal Operations

### 2.1 Pre-release checklist

Run before enabling UGS in a new environment or release:

- [ ] Confirm Unity project is linked to the correct Cloud Project/Organization.
- [ ] Confirm target environment exists in Dashboard (`development`, `staging`, or `production`).
- [ ] Confirm `UgsConfig.EnvironmentName` matches the target Dashboard environment.
- [ ] Confirm required services are enabled: Authentication, Relay, Sessions/Multiplayer; Matchmaker/Vivox/QoS only if in scope.
- [ ] Confirm matchmaking queue dashboard config matches `docs/ugs/matchmaking/*.json` and `UgsQueueCatalog`.
- [ ] Confirm no secrets/tokens were added to git.
- [ ] Confirm `UseUGSNetworking` is set intentionally for the build.
- [ ] Run smoke test with two clients: auth, create/join, basic gameplay flow.

### 2.2 Enabling UGS networking

1. Validate packages and dashboard configuration first (see `UGS_DASHBOARD_SETUP.md`).
2. Set `UgsConfig.UseUGSNetworking = true` in the intended configuration/profile.
3. Ensure `EnvironmentName` points to the correct Dashboard environment.
4. Keep `VerboseLogging` enabled only for development/staging diagnosis; disable or limit in production unless actively debugging.
5. Build and run a smoke test before broad rollout.

**Expected startup signals:**
- Log: `[UgsBootstrap] Initializing Unity Services ...`
- State transitions: `NotInitialized -> Initializing -> Initialized`
- On failure: `[UgsBootstrap] ... initialization failed` and `OnInitializationFailed`.

### 2.3 Disabling / rollback

Use this when UGS initialization, matchmaking, or session services are causing player impact.

1. **Immediate mitigation:** set `UgsConfig.UseUGSNetworking = false` in the affected build/config path and redeploy/hotfix as appropriate.
2. **If issue is queue-specific:** disable or pause the affected Matchmaker queue in Dashboard; leave other queues active if healthy.
3. **If issue is environment-specific:** move test traffic to `staging`/`development`; do not point production builds at a broken environment.
4. **If issue is dashboard config regression:** revert the last known good queue/service configuration. Use saved JSON/export/screenshot from the change record.
5. **Record rollback:** capture time, environment, operator, affected queue/service, and player impact.

## 3. Queue Operations

### 3.1 Canonical queues

| Queue ID (code) | Dashboard JSON | Backfill | Expected behavior |
|---|---|---:|---|
| `premier-5v5` | `docs/ugs/matchmaking/premier_5v5.json` | No | 5v5, full lobby required, 120s timeout. |
| `competitive-5v5` | `docs/ugs/matchmaking/competitive_5v5.json` | No | 5v5, full lobby required, 90s timeout. |
| `wingman-2v2` | `docs/ugs/matchmaking/wingman_2v2.json` | No | 2v2, full lobby required, 60s timeout. |
| `deathmatch` | `docs/ugs/matchmaking/deathmatch_backfill.json` | Yes | Backfill enabled; JSON currently named `deathmatch-backfill` - verify naming before changes. |

### 3.2 Changing a queue

1. Identify the target environment and queue.
2. Diff the intended change against the repo JSON in `docs/ugs/matchmaking/`.
3. Confirm code compatibility: queue ID, team/player counts, backfill, and mode rules must match `UgsQueueCatalog` and gameplay expectations.
4. Apply change in Dashboard development/staging first.
5. Run matchmaking smoke tests: ticket creation, poll, assignment, cancel/timeout behavior.
6. Promote to production during a controlled window.
7. Update repo JSON/docs in the same change set when the dashboard config becomes canonical.

### 3.3 Queue incident response

| Symptom | Likely cause | Action |
|---|---|---|
| Tickets never match | Queue disabled, wrong environment, pool/team rules too strict, insufficient players | Verify queue enabled in correct environment; check timeout/team/player rules; test with known-good ticket payload. |
| Players matched into wrong mode/map rules | Queue/code mismatch | Disable affected queue; compare Dashboard config to `UgsQueueCatalog` and JSON; fix naming/rules; redeploy if code mismatch. |
| Deathmatch not filling | Backfill disabled or naming mismatch | Check `deathmatch-backfill` dashboard config has `backfillEnabled=true`; confirm client uses expected queue ID. |
| Matchmaker errors after deploy | Package/API mismatch, bad credentials/project link, queue schema drift | Check `[UgsMatchmakerService]` logs, dashboard audit/config, and package compatibility; roll back config or disable queue. |

## 4. Environments and Secrets

### 4.1 Environment handling

- `UgsConfig.EnvironmentName` selects the UGS environment. Default during integration/QA is `development` (`UgsConfig.DevelopmentEnvironment`); promote to `production` (`UgsConfig.ProductionEnvironment`) at release sign-off.
- Use `development` for local/integration testing, `staging` for pre-release, `production` for live.
- Auth supports Username/Password primary sign-in and Anonymous fallback; Vivox Speech-to-Text (STT) is disabled by default (opt-in via `MainMenuVoiceSettingsController`).
- Never test destructive queue/config changes directly in production.
- When reproducing a production issue, capture environment, timestamp, and IDs, then reproduce in staging with equivalent config.

### 4.2 Secrets handling

**Never commit secrets to git.** This includes:

- Service keys, API secrets, access tokens.
- Vivox credentials not managed by Unity project linking.
- CI/cloud credentials embedded in scripts, logs, or screenshots.

**Allowed in repo (non-secret):**
- Unity Cloud project identifiers written by Unity linking (`cloudProjectId`, `organizationId`) when intentionally tracked.
- Queue definitions and non-secret operational docs.

**Operational rules:**
- Store CI/deployment secrets in a secure secret manager or CI secret store.
- Rotate credentials on suspected exposure.
- Redact tokens/player PII from logs before sharing.
- If a secret is accidentally committed, treat as exposed: rotate immediately, remove from history as appropriate, and document the incident.

## 5. Monitoring and Diagnostics

### 5.1 Logs and signals

| Signal | Where | What to look for |
|---|---|---|
| Bootstrap logs | Player/client log, Unity console | `[UgsBootstrap]` initialization, environment/profile, failures. |
| Matchmaker logs | Player/client log, Unity console | `[UgsMatchmakerService]` ticket create/poll/cancel/assignment errors. |
| UGS state/events | Code events in `UgsBootstrap` | `State`, `IsInitialized`, `LastError`, `OnInitializationFailed`. |
| Dashboard telemetry | Unity Dashboard | Auth/Relay/Sessions/Matchmaker/Vivox service health, usage, errors, queue status. |
| Network HUD | In-game HUD telemetry | RTT/jitter/loss/bandwidth indicators; compare with player reports. |

### 5.2 Incident data to capture

Collect before making risky changes:

- Time (UTC and local), environment, build/version/commit.
- Player ID(s), session ID, match ID, ticket ID, queue name.
- Client platform and region.
- Exact error message and stack/log excerpt.
- Whether `UseUGSNetworking` was enabled and which `EnvironmentName` was configured.
- Recent dashboard/config changes.

## 6. Common Runbooks

### 6.1 UGS initialization fails

1. Check client log for `[UgsBootstrap]` error.
2. Verify project link (`cloudProjectId`, `organizationId`) is present and correct.
3. Verify `UgsConfig.EnvironmentName` exists in Dashboard.
4. Verify required UGS packages are installed and compatible with Unity 6000.3.29f1.
5. Verify Authentication/service availability in Dashboard.
6. If widespread, disable `UseUGSNetworking` and roll back to last known good build/config.

### 6.2 Matchmaking degraded

1. Identify affected queue(s), environment, and time window.
2. Check Dashboard queue status and recent config changes.
3. Validate queue config against `docs/ugs/matchmaking/*.json`.
4. Confirm code/client queue ID matches Dashboard queue name/ID.
5. Pause affected queue or disable backfill/matchmaking entry point if needed.
6. After fix, run smoke tests in staging before re-enabling in production.

### 6.3 Session/join failures

1. Confirm Authentication and Relay are healthy in Dashboard.
2. Check join code/session ID validity and expiration.
3. Verify client and host are on the same environment and compatible build.
4. Inspect `[UgsBootstrap]` and session/relay service logs.
5. If Relay/Sessions outage is suspected, communicate incident and disable UGS flow.

### 6.4 Suspected secret exposure

1. Remove exposed material from active channels immediately; redact logs/screenshots.
2. Rotate/revoke affected credentials in Dashboard/secret store.
3. Assess git history and CI artifacts for exposure.
4. Document scope, rotation time, and follow-up actions.
5. Add/prevent recurrence: secret scanning, review checklist, avoid plain-text secrets.

## 7. Escalation

Escalate when:

- Production players cannot authenticate, create/join sessions, or matchmake.
- A rollback is required.
- Secrets/credentials may be exposed.
- Dashboard/service outage persists beyond quick config rollback.

**Escalation payload should include:** environment, affected service/queue, start time, impact estimate, reproduction steps, IDs/logs, and mitigation already attempted.

## 8. Change Management

- Treat Dashboard queue/environment changes like code changes: review, record, and test.
- Keep `docs/ugs/matchmaking/*.json` and this runbook updated when queue behavior changes.
- Resolve the `deathmatch` vs `deathmatch-backfill` naming mismatch before production matchmaking rollout.
- Revisit this runbook after UGS package versions are pinned and end-to-end flows are validated.