# DEVELOPMENT_PROGRESS.md — CS2 Tactical FPS (Unity 6)

## Status das Etapas (Concluído)
- [x] **Etapa 1**: Auditoria inicial (`Unity 6000.3.29f1`, Built-in RP, mapeamento de gargalos de GC/rede).
- [x] **Etapa 2**: Correções estruturais (`/.utmp/` no `.gitignore`, Object Pooling em `BulletImpact` e `WeaponController` tracers, registros estáticos `DroppedWeapon.ActiveWeapons` e `BotAI.ActiveBots`, eliminação de `FindObjectsByType` por frame). Commit `2c775bd`.
- [x] **Etapa 3**: Netcode multiplayer (`NetworkTelemetry.cs` com RTT/Jitter/Loss + simulador de latência/perda, validação anti-cheat + `RECONCILE`, compressão delta de `STATE`, tickrate configurável até 64 Hz, reconexão automática, modo headless `-dedicated`).
- [x] **Etapa 4**: Máquina de estados competitiva MR12 (`CompetitiveMatchRules.cs` com Halftime, troca automática de lados, Overtime MR3, proteção contra encerramento duplicado, cálculo de MVP e resumo de fim de partida).
- [x] **Etapa 5**: Modo Espectador (`SpectatorController.cs` — 1ª e 3ª pessoa com anti-clipping de parede, troca de alvo restrita a aliados do mesmo time para evitar vazamento competitivo).
- [x] **Etapa 6**: Arena de Treinamento (`TrainingArenaController.cs` + `Map_Training` — alvos de reflexo, precisão, circuito de movimento com checkpoints, 3 dificuldades, recordes persistidos e tutorial interativo).
- [x] **Etapa 7**: Iluminação PBR & Materiais (`ReflectionProbe` + `LightProbeGroup` nos 4 mapas, `enableInstancing = true` em todos os materiais PBR 512x512 + normal maps).
- [x] **Etapa 8**: Ranking Competitivo Elo/MMR (`CompetitiveRankManager.cs` — 5 partidas de posicionamento, divisões Bronze→Elite, histórico JSON persistido, penalidade proporcional de abandono, proteção contra registros duplicados e conquistas).
- [x] **Etapa 9**: Sistemas complementares (indicador de PING/LOSS/FPS no HUD, badge de Temporada/MMR/Divisão no Menu Principal, botão Arena de Treino, placar e radar com throttling).
- [x] **Etapa 10**: Otimização extrema & 5 perfis gráficos (`POTATO`, `BAIXO`, `MÉDIO`, `ALTO`, `ULTRA` em `GameSettingsManager.cs` controlando mipmaps, AA, shadows, fog, LOD bias e Reflection Probes).
- [x] **Etapa 11**: Suite de testes automatizados (`CompetitiveTestSuite.cs` — **50 PASSED, 0 FAILED**, `EXIT_CODE=0`, cena `CS2Prototype.unity` regenerada e validada).
- [x] **Etapa 12**: Documentação final, limpeza de logs e commit final.
