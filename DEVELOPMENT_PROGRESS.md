# DEVELOPMENT_PROGRESS.md — CS2 Tactical FPS (Unity 6)

## Etapa 1: Auditoria Inicial (Concluída)

### Ambiente & Dependências
- **Unity Version**: `6000.3.29f1`
- **Render Pipeline**: Built-in Render Pipeline (`m_CustomRenderPipeline: {fileID: 0}` em `GraphicsSettings.asset`, shaders `Standard` / `Unlit/Color`). URP **não** está instalada no `Packages/manifest.json` (`com.unity.ugui@2.0.0`, `com.unity.multiplayer.center@1.0.1` + módulos nativos).
- **Build Targets instalados**: Windows x64 (`StandaloneWindows64`), Android (`AndroidPlayer`), Linux (`LinuxStandaloneSupport`).

### Arquitetura Atual & Gargalos Identificados
1. **Netcode (`OnlineMultiplayerManager.cs`)**:
   - Já possui relay zero-config Noray (`foxssake.studio`) + UDP confiável (`R|<seq>` + `ACK`) + heartbeat.
   - **Lacunas identificadas**: sem descoberta LAN UDP; sem monitoramento real de **ping (RTT), jitter e perda de pacotes**; sem reconexão automática; sem validação autoritativa de dano/velocidade no host (anti-cheat básico); sem suporte a modo Dedicated Server headless (`-dedicated`) ou simulador de latência/perda de pacotes para testes; sem privacidade de sala (Pública/Privada/LAN) nem filtro de relevância para espectador.
2. **Rounds & Condições de Vitória (`GameManager.cs`)**:
   - Possui modo Defuse básico, mas sem **MR12 configurável**, sem **troca automática de lados (Halftime)**, sem **Prorrogação (Overtime)**, sem **cálculo de MVP** e sem **tela de resultados / fim de partida**.
3. **Modo Espectador**:
   - Inexistente (ao morrer em Defuse online, a câmera ficava estática no chão até o próximo round).
4. **Mapa de Treinamento**:
   - Inexistente.
5. **Iluminação & Materiais**:
   - Built-in RP com 512x512 PBR + normal maps. Faltam **Reflection Probes**, **Light Probes**, **GPU Instancing** habilitado nos materiais, e 5 perfis gráficos reais (**POTATO, Baixo, Médio, Alto, Ultra**).
6. **Ranking Competitivo**:
   - Inexistente (sem Elo/MMR, partidas de posicionamento, divisões Bronze→Elite, histórico de partidas, penalidade de abandono ou leaderboard local persistido).
7. **Gargalos Críticos de GC / Performance**:
   - `BulletImpact.Spawn` cria `Quad` + `new Material` (vazamento de material!) a cada tiro.
   - `WeaponController.SpawnBulletTracer` cria/destrói `GameObject` + `LineRenderer` a cada tiro.
   - `HUDController.UpdateRadar` chama `FindObjectsByType<BotAI>` todo frame.
   - `WeaponController.FindNearestDroppedWeapon` chama `FindObjectsByType<DroppedWeapon>` todo frame.
   - `GameManager.RefreshScoreboards` aloca `StringBuilder` e strings todo frame mesmo com placar TAB fechado.
   - `.utmp/` (cache de build Android) ausente no `.gitignore`.

## Plano de Execução por Etapas
- [x] **Etapa 1**: Auditoria e registro de arquitetura/gargalos.
- [ ] **Etapa 2**: Correções estruturais (`.gitignore`, object pooling, eliminação de `FindObjectsByType` por frame, commit baseline).
- [ ] **Etapa 3**: Netcode multiplayer autoritativo, LAN discovery, reconexão, telemetria (ping/jitter/loss), simulador de rede, suporte headless dedicated.
- [ ] **Etapa 4**: Máquina de estados de rounds MR12, Halftime (troca de lados), Overtime, MVP e Tela de Resultados.
- [ ] **Etapa 5**: Modo Espectador (1ª e 3ª pessoa, troca de alvo, HUD observado, anti-vazamento de info adversária).
- [ ] **Etapa 6**: Arena de Treinamento interativa (alvos de reflexo, percurso de movimento, desafios cronometrados, dificuldades, recordes, tutorial).
- [ ] **Etapa 7**: Iluminação PBR (Reflection/Light Probes), GPU Instancing e consistência visual.
- [ ] **Etapa 8**: Ranking Competitivo Elo/MMR (Posicionamento, Bronze→Elite, histórico, temporadas, leaderboard, penalidade de abandono, proteção contra duplicados).
- [ ] **Etapa 9**: Sistemas complementares (indicador de rede/ping/loss no HUD, conquistas, estatísticas, replay/histórico de eventos de round, denúncias, tela de carregamento).
- [ ] **Etapa 10**: Otimização extrema & 5 perfis gráficos (POTATO, Baixo, Médio, Alto, Ultra) com 0 B/frame nos loops críticos.
- [ ] **Etapa 11**: Suite de testes automatizados (Unity EditMode/Batchmode runner) + testes de regressão + reconstrução de cena.
- [ ] **Etapa 12**: Correções finais, commits e relatório final completo.
