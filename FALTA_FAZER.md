# FALTA_FAZER - CS2 Tactical (Unity 6 + UGS)

Status atual: **compila com todos os SDKs reais do UGS/Vivox habilitados (`UNITY_SERVICES_*`, `VIVOX`, `UGS_ENABLED`), `UgsIntegrationTests` passa (86/86) e `CompetitiveTestSuite` passa (69/69)**. Os 11 prefabs de UI UGS/Vivox foram gerados, a cena `CS2Prototype.unity` e o prefab `UGS_Runtime.prefab` estão conectados e salvos com 0 erros. Ainda resta validar o runtime ao vivo contra o Unity Cloud Dashboard (`development` -> `production`) com 2+ clientes reais.

## 1) Unity Cloud / Dashboard (pré-requisito externo)
- [x] Confirmar projeto vinculado no Editor (`ProjectSettings > Services`): `cloudProjectId` (`22bf844b-1c9a-4b64-a5d1-9014663627c3`, `Cs2JoJo`) e `organizationId` (`miguelbpercymtsvlo3s`) preenchidos em `ProjectSettings.asset`.
- [ ] Confirmar no Unity Dashboard (environment `development`) os serviços ativos: **Authentication, Relay, Multiplayer/Sessions, Matchmaker, QoS, Vivox**.
- [x] **Authentication (decisão + código):** `Username/Password` como fluxo principal + `Anonymous` mantido como fallback (`UgsAuthService` + `AuthPanel.prefab`); falta confirmar os provedores no Dashboard.
- [ ] **Matchmaker:** criar/confirmar filas no Dashboard com IDs alinhados ao código:
  - `premier-5v5` (max ticket 5)
  - `competitive-5v5` (max ticket 5)
  - `wingman-2v2` (max ticket 2)
  - `deathmatch-backfill` (max ticket 4, backfill true) — *código já aceita alias `deathmatch`*.
- [x] **Vivox (decisão + código):** domínio/credenciais em `Settings.json` (`46742-cs2jo-32420`, `mtu1xp.vivox.com`); STT desligado por padrão com opção *opt-in* em `VoiceSettingsPanel` (`MainMenuVoiceSettingsController`).
- [x] **Environment oficial:** definido `development` como padrão durante integração/QA (`UgsConfig.DevelopmentEnvironment`), com promoção planejada para `production` (`UgsConfig.ProductionEnvironment`) no fechamento.

## 2) Unity Editor / Pacotes / Cena
- [x] Pacotes resolvidos no `Packages/manifest.json` e `packages-lock.json` (`com.unity.services.multiplayer` 1.1.3 já inclui Matchmaker/Relay/Sessions; removido `com.unity.services.matchmaker` duplicado para evitar conflito CS0433).
- [x] Versões/APIs reais validadas e compilando com todos os defines UGS/Vivox ativos (`ProjectSettings.asset` + `UgsSetupValidator.ApplyUgsScriptingDefines`).
- [x] Builders executados: `UgsLobbyUiBuilder.BuildAll` (7 prefabs), `UgsVoiceUiBuilder.BuildAll` (4 prefabs), `UgsSceneBuilder.CreateOrWireRuntimeInScene`, `WireReferencesInScene`, `CreateOrUpdateRuntimePrefab`.
- [x] `Assets/Scenes/CS2Prototype.unity` revisada e salva com `UGS_Runtime`, `UgsLegacyNetworkBridge`, painéis do `MainMenuController` (`UGS_LobbyPanels`) e do `HUDController` (`UGS_HudPanels`) conectados.
- [x] `UgsSetupValidator.ValidateUgsSetup` sem erros (0 errors) e `PlayerSettings.runInBackground = true`.

## 3) Runtime E2E UGS (código pronto, pendente teste ao vivo no Dashboard)
- [x] **Código e wiring base:** Auth (`UgsAuthService` com guard pré-init), Sessions/Lobby (`Create`/`Join`/`Browser`/`Party`), Relay (`ToRelayServerData`), Matchmaking (`UgsMatchmakerService` + `UgsQoSService` + `UgsWarmupQueueBridge`), Host Migration (`UgsHostMigrationService` + `ReconnectSnapshot`), Vivox (voz/chat/placar/STT opt-in), Segurança (`HostAuthorityValidator`, `HostLagCompensation`, `NetworkRateLimiter`) e Fallback (`NetworkServiceSelector`, `UgsLegacyNetworkBridge`) compilando e testados offline.
- [ ] **Auth (ao vivo):** validar signup/signin Username/Password, erro/sessão expirada e fallback Anonymous no `development`.
- [ ] **Sessions/Lobby + Relay (ao vivo):** criar sala pública/privada com senha, listar/filtrar, cadeado, join por código, modal senha, party pré-jogo e tráfego 100% via Relay.
- [ ] **Matchmaking (ao vivo):** filas Premier/Competitive/Wingman/DM, QoS/ping max, warmup em fila, "Partida Encontrada - Aceitar", transição para sessão.
- [ ] **Host Migration (ao vivo):** `SessionHostChanged` + `ReconnectSnapshot` rebind (<5s) e estado de round/bomba.
- [ ] **Vivox (ao vivo):** canais por time vs compartilhado, PTT/Open Mic, seleção/teste de microfone, mute/volume no placar, `/team` `/all`, STT opt-in.

## 4) QA / Produção
- [ ] Testes E2E com 2+ clientes reais (Editor + build Windows): sala pública/privada, senha errada/correta, join por código, migração host, matchmaking, voz/chat, reconexão.
- [x] Testes automatizados expandidos: `UgsIntegrationTests` (86/86) + `CompetitiveTestSuite` (69/69).
- [x] Logs de diagnóstico UGS padronizados nos serviços e `UgsBootstrap`.
- [x] Docs atualizados: `docs/ugs/UGS_DASHBOARD_SETUP.md`, `docs/ugs/UGS_RUNBOOK.md`, `docs/ugs/UGS_FINAL_QA_REPORT.md`.
- [ ] Build Windows/Android e smoke test final + promoção `development` -> `production`.

## Comandos úteis
```powershell
# Testes batch
& "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -nographics -quit -projectPath . -executeMethod CompetitiveTestSuite.RunAllTests -logFile test_run.log

# Builders UGS (se métodos MenuItem disponíveis via CLI)
& "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -nographics -quit -projectPath . -executeMethod CS2Prototype.Editor.UGS.UgsLobbyUiBuilder.BuildAll -logFile ugs_build.log
```
