# Relatório de auditoria de bugs — cs2-mirage-unity

Auditoria extensa com 16 varreduras scan-only (fatias disjuntas cobrindo todo o C# de
`Assets/Scripts`, Launcher Rust, Tools/EAC e workflows), seguida de rodada de correção
por fatia e integração final sequencial. Relatórios brutos por fatia em
`.tmp_audit_reports/scan_XX.md` e `fix_XX.md` (fora do repo).

**Totais:** 347 achados (2 CRITICA · 41 ALTA · ~125 MEDIA · ~179 BAIXA) →
~319 corrigidos integralmente, ~10 parciais, ~18 pendentes documentados (design ou
não-triviais). 154 arquivos alterados (+5.139/−1.306). Nenhuma cena/prefab/.meta editado.

## CRITICA corrigidas
- Join por código UGS sempre falhava: reflexão procurava `JoinByCodeAsync` inexistente → chamada tipada `JoinBySessionCodeAsync` (UI/UGS).
- Comandos host-only (`RSTART/RSYNC/REND/BEXPLODE/WELCOME`) aceitos de qualquer remetente no relay UGS → só `ServerClientId` + rate-limit por comando.

## ALTA corrigidas (destaques)
- HIT no UGS: atacante derivado do sender (payload ignorado), validator ausente/nulo = rejeita, `CreateDefault` fail-closed; `treatNoNetworkAsHost=false` default.
- Crash pré-auth `MRP1|` (`parts[1]` sem checar Length) no relay protegido.
- Slowloris TLS pré-auth: deadline total + varredura de pending + cap por IP; actor fantasma removido em `RejectProtectedPeer`/expiração protegida; nome TLS limitado a 48.
- Reconnect protegido: contadores de sequência re-baselinados no resume autenticado.
- Bot T que recolhe C4 nunca plantava (callback não atribuído) → soft-lock corrigido.
- Shotgun ignorava `pelletCount=9` → loop de pellets; reload-cancel pós-commit concedia tiro imediato → penalidade até `_reloadEnd`.
- Recompra da mesma arma cobrava preço cheio sem recibo → guarda no cliente + `WeaponController.HasWeapon(id)` + recusa em `PurchaseWeapon` (host de sala já rejeitava via `ContainsKey`).
- Overtime resetava dinheiro/armas a cada 3 rounds (reuso de `HalftimePending`) → `SideSwapPending` separado + chamadores integrados (offline, sala custom e `SwapRoomTeams(resetMoney)`).
- `MatchReviewStore` sobrescrevia journal de versão desconhecida → quarentena `.rejected-*`.
- Auth: sign-in/sign-up aceitava sessão anônima como sucesso; backfill retornava sucesso falso; result-reporter marcava reportado antes do HTTP; relay retornava `Success` sem `ServerData`.
- Touch: joystick travava em pointer-cancel; HUD customizer desabilitado em edit mode prendia input/tiro.
- Editor: builders descartavam cena dirty/ambient errada; teste abria cena `Single`; queueIds inexistentes; `speakerEntryPrefab` não fiado.

## Integração final (sequencial)
- OT: `GameManager.cs`, `GameManager.CustomRoomMatch.cs`, `OnlineMultiplayerManager.RoomAuthority.cs`.
- Compra duplicada: `WeaponController.HasWeapon` + guarda em `PurchaseWeapon`.
- Voz: replay de mutes do scoreboard ao entrar no canal (`ReplayAllPlayerVoiceStates`), sync periódico de mutes p/ quem entra depois, `SetLocalMuted` fiado, flag STT sincronizada sem relogin.
- Launcher: verify SHA-256 da instalação gerenciada antes do spawn; bundle rotulado não-verificado. Correção de `%*` nos `.cmd` (scan com shift esvazaria os args → `SAVEDARGS`).

## Pendentes documentados (não corrigidos de propósito)
- Design/infra: wallet autoritativa legacy `BUY_REQ` (mitigado: guest legacy bloqueado); manifesto assinado/Authenticode do launcher; `.pfx` Xbox versionado (rotacionar + gerar efêmero; remover cegamente quebraria o build local); kick real por peer no relay protegido (sem chamadores hoje); volume/sensibilidade Vivox e indicadores de fala (sem API/feed no wrapper atual); handlers legados mortos client-authoritative.
- Não-triviais/latentes: alternância de vez no `MapVeto`, setter de `IsFreezeTime` no refund, trim de IDs do ranking, classes legadas de smoke, `SetSurfaceType` sem chamadores, `CIBuild` compilar cena sem rebuild, rebuild manual dos prefabs UGS via builders no Unity.

## Verificação
- `git diff --check`: limpo (exit 0).
- Python (Tools/Eac): 32 testes OK (2 skipped de plataforma).
- NÃO executado: compilação Unity nem `cargo test` (máquina derrubou o servidor nas tentativas; editor/batchmode indisponível). Vários agentes fizeram parse Roslyn/releitura de diff. **Compilação no Unity e smoke host+client continuam pendentes de validação.**
- Mudanças NÃO commitadas (154 arquivos aguardando revisão).
