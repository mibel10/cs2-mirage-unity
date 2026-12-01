# FALTA_FAZER - CS2 Tactical (Unity 6 + UGS)

Status atual: **compila e `CompetitiveTestSuite` passa (69/69)**. A base UGS (Auth/Relay/Sessions/Matchmaker/Vivox), UI/builders, segurança e wiring inicial foram adicionados, mas ainda falta fechar integração/runtime real para ficar **100% production-ready**.

## 1) Unity Cloud / Dashboard (bloqueador)
- [ ] Confirmar projeto vinculado no Editor (`ProjectSettings > Services`): `cloudProjectId` e `organizationId` preenchidos.
- [ ] Ativar no mesmo environment: **Authentication, Relay, Multiplayer/Sessions (ou Lobby), Matchmaker, QoS, Vivox**.
- [ ] **Authentication:** provider Username/Password ativo; decidir se Anonymous fica como fallback.
- [ ] **Matchmaker:** criar filas com IDs finais alinhados ao código:
  - `premier-5v5` (max ticket 5)
  - `competitive-5v5` (max ticket 5)
  - `wingman-2v2` (max ticket 2)
  - `deathmatch-backfill` (max ticket 4, backfill true) — *código já aceita alias `deathmatch`*.
- [ ] **Vivox:** configurar domínio/credenciais SDK v16, canais por time/geral, PTT/Open Mic; definir se STT fica ligado.
- [ ] Definir environment oficial (`development`/`production`) e documentar.

## 2) Unity Editor / Pacotes / Cena
- [ ] Abrir projeto no Unity Editor e resolver pacotes do `Packages/manifest.json` (atualizar `packages-lock.json` sem erros).
- [ ] Validar versões/APIs reais dos pacotes UGS instalados (Sessions/Matchmaker/Vivox podem variar por versão).
- [ ] Executar builders: `CS2 Prototype/UGS/UI/Build All Lobby UI Prefabs`, `Build Voice UI Prefabs`, `Create Or Wire Runtime In Scene`.
- [ ] Revisar `Assets/Scenes/CS2Prototype.unity` e conectar SerializedFields faltantes:
  - MainMenu: Lobby/RoomList/CreateRoom/JoinRoom/Party/Matchmaking/MatchFound/Auth panels.
  - HUD: VoiceHud, ScoreboardVoice, ChatPanel.
  - GameManager/UGS_Runtime: refs de serviços, bridges, toggles.
- [ ] Salvar cena/prefabs e confirmar que não há erros no Console.

## 3) Runtime E2E UGS (código + teste)
- [ ] **Auth:** fluxo completo Username/Password (signup/signin/erro/sessão expirada), display name, fallback anonymous opcional.
- [ ] **Sessions/Lobby:** criar sala pública sem senha e privada com senha; listar salas; filtro; ícone cadeado; join por código; modal senha; party pré-jogo.
- [ ] **Relay/Transporte:** host/client 100% via Relay (sem servidor dedicado), sem port forwarding/VPN.
- [ ] **Matchmaking:** filas Premier/Competitive/Wingman/DM, QoS/ping max, warmup em fila, "Partida Encontrada - Aceitar", transição para sessão.
- [ ] **Host Migration:** `SessionHostChanged` + `ReconnectSnapshot` rebind, retomada <5s, validação de estado de round/bomba.
- [ ] **Vivox:** login, canal por equipe, canal compartilhado halftime/endgame/DM, PTT/Open Mic, seleção/teste de microfone, mute/volume por jogador no placar, ícone de fala, `/team` `/all`, STT (se habilitado).
- [ ] **Segurança host-authoritative:** validar compras, hits, plant/defuse, round actions, rate limit e lag compensation no fluxo real.
- [ ] **Fallback:** toggle legado/UGS funcional e rollback seguro.

## 4) QA / Produção
- [ ] Testes E2E com 2+ clientes reais (Editor + build): sala pública/privada, senha errada/correta, join por código, migração host, matchmaking, voz/chat, reconexão.
- [ ] Adicionar testes PlayMode/Integration para UGS (além da `CompetitiveTestSuite`).
- [ ] Telemetria/logs de erros UGS (Auth/Relay/Sessions/Matchmaker/Vivox).
- [ ] Revisar docs: `docs/ugs/UGS_DASHBOARD_SETUP.md`, `docs/ugs/UGS_RUNBOOK.md`, `docs/ugs/UGS_FINAL_QA_REPORT.md`.
- [ ] Build Windows/Android e smoke test.

## Comandos úteis
```powershell
# Testes batch
& "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -nographics -quit -projectPath . -executeMethod CompetitiveTestSuite.RunAllTests -logFile test_run.log

# Builders UGS (se métodos MenuItem disponíveis via CLI)
& "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -nographics -quit -projectPath . -executeMethod CS2Prototype.Editor.UGS.UgsLobbyUiBuilder.BuildAll -logFile ugs_build.log
```
