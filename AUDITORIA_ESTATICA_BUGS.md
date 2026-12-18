# Auditoria estática de bugs (sem Unity compile)

Data: 2026-12-17 (sessão local)
Escopo: `Assets/Scripts` (runtime + editor). **Compile/smoke Unity não executado** (bloqueio: usuário proibiu compilar; tentativa anterior falhou com `Multiple Unity instances cannot open the same project`).

## Cobertura por módulo (sistemática estática)

| Módulo | Arquivos .cs | Cobertura estática |
|---|---:|---|
| AI | 5 | Varredura + inspeção de `BotAI.cs` (estados/economia/utilitário/nulos) |
| Audio | 5 | Varredura + inspeção de `ProceduralAudio.cs` (API/mix/footsteps/bomb) |
| Combat | 11 | Varredura + inspeção de granadas/fumaça/flash/HE/molotov/health/hitbox |
| Core | 56 | Inspeção de `GameManager*` (match/round/buy/bomb/C4/online/custom room), `UtilityInventory` |
| Editor | 19 | Varredura de padrões (`GetComponent().` pós-CreatePrimitive/AddComponent) — sem bug runtime confirmado |
| Multiplayer | 24 | Inspeção de `OnlineMultiplayerManager`/room runtime/transport; singleton lifecycle |
| Network | 39 | Inspeção UGS core/bootstrap/singletons/lifecycle (`UgsBootstrap`, `UgsNetworkGameService`) |
| Player | 6 | Varredura/inspeção óbvia (movimento/câmera/input null guards) |
| UI | 47 | Inspeção HUD/BuyMenu/MainMenu + varredura de padrões óbvios |
| Weapons | 10 | Inspeção WeaponController/WeaponData/DroppedWeapon/MirageKnifeView |

Métodos: `rg` para padrões (`FindFirstObjectByType<...>().`, `GetComponent<...>().`, `TODO/FIXME/BUG`, `Parse(`, `static *Instance`), leitura de código dos pontos atingidos, e correção apenas de bugs confirmados.

## Bugs confirmados e corrigidos

1. **Buy defuse kit burlava autoridade/fluxo e quebrava refund**
   - Arquivo: `Assets/Scripts/Core/GameManager.BombInteraction.cs:112-135`
   - Evidência: deduzia `PlayerMoney` direto; sem `BeginPurchase/FinishPurchase`; sem bloqueio room-runtime/legacy guest; não limpava `_lastPurchase` (refund ficava válido após compra do kit).
   - Correção: usa fluxo de compra, bloqueia room-runtime/guest legado, usa `SpendMoney()` e só então seta `HasDefuseKit`.

2. **Throw online desequipava granada mesmo rejeitado/não enviado**
   - Arquivos: `Assets/Scripts/Combat/GrenadeThrowController.cs:336-345`, `Assets/Scripts/Combat/GrenadeThrowController.Online.cs:163-200`
   - Evidência: caller desequipava sempre; `TryOnlineThrow` era `void`.
   - Correção: `TryOnlineThrow` retorna `bool`; desequipa só no sucesso.

3. **Utilitário equipado dessincronizava ao comprar/equipar arma**
   - Arquivo: `Assets/Scripts/Weapons/WeaponController.cs` (`SetUtilityEquipped` / `EquipSlot`)
   - Evidência: sem flag persistente; `EquipSlot()` reativava viewmodel ativo.
   - Correção: `_utilityEquipped` persistente; `EquipSlot()` não mostra arma com utilitário equipado.

4. **`OnlineMultiplayerManager.OnDestroy` podia derrubar sessão ativa / singleton stale**
   - Arquivo: `Assets/Scripts/Multiplayer/OnlineMultiplayerManager.cs:212-220`
   - Evidência: chamava `Disconnect()` sempre; não limpava `Instance`.
   - Correção: guarda `Instance == this`, limpa singleton, depois `Disconnect()`.

5. **`StartMatch()` não resetava `HasDefuseKit` entre partidas offline**
   - Arquivo: `Assets/Scripts/Core/GameManager.cs:425`
   - Correção: `HasDefuseKit = false` no reset do match.

6. **`BeginCustomRoomMatch()` sobrescrevia sessão custom sem teardown/unsubscribe**
   - Arquivo: `Assets/Scripts/Core/GameManager.CustomRoomMatch.cs:68-80`
   - Evidência: trocava `_customNetwork` e reinscrevia handlers sem `EndCustomRoomMatch()`.
   - Correção: chama `EndCustomRoomMatch()` se já havia rede ativa diferente.

7. **Granada podia ser usada grátis em treino + OnDisable podia travar arma**
   - Arquivo: `Assets/Scripts/Combat/GrenadeThrowController.cs`
   - Evidência: consumo pulava inventário em treino; `OnDisable` não restaurava estado.
   - Correção: consumo obrigatório (`inventory.Use`) em todos os modos; `OnDisable` limpa estado e restaura arma.

8. **`StartOnlineMatch()` nao resetava kit/stats entre partidas online**
   - Arquivo: `Assets/Scripts/Core/GameManager.cs:452+`
   - Evidencia: resetava round/placar/dinheiro, mas nao zerava `HasDefuseKit` nem stats de jogador.
   - Correcao: zera `HasDefuseKit` e stats (`kills/deaths/headshots/defuses`) no inicio do match online.

9. **`MobileHudCustomizer` singleton sem guarda/limpeza (stale Instance)**
   - Arquivo: `Assets/Scripts/UI/MobileHudCustomizer.cs:Awake/OnDestroy`
   - Evidencia: `Awake()` setava `Instance = this` sem guarda de duplicata; `OnDestroy()` nao limpava `Instance` nem verificava dono.
   - Correcao: guarda de duplicata no `Awake()` + `OnDestroy()` so atua quando `Instance == this` e limpa singleton.

10. **`TrainingArenaController` singleton sem guarda de duplicata no Awake**
    - Arquivo: `Assets/Scripts/Core/TrainingArenaController.cs:Awake`
    - Evidencia: `Awake()` setava `Instance = this` incondicionalmente (demais singletons usam guarda); `OnDestroy()` ja limpava com guarda.
    - Correcao: adicionada guarda de duplicata no `Awake()` (destroy + return) para evitar overwrite/stale singleton.

11. **`CrossPlatformInput` nao limpava `TouchCrouchToggled` no reset de foco**
    - Arquivo: `Assets/Scripts/Core/CrossPlatformInput.cs:ResetOnFocusChange`
    - Evidencia: reset limpava fire/jump/interact/walk/scoreboard touch, mas esquecia `TouchCrouchToggled` (toggle). Em perda/retorno de foco mobile, agachar podia ficar preso.
    - Correcao: limpar `TouchCrouchToggled = false` no reset de foco.


## Revisao por arquivo (runtime, estatica)
- Player (6/6): MirageOperatorModel.cs, PlayerMovement.cs, SpectatorController.cs, SurfaceFriction.cs, TaggingSystem.cs, TrainingLadder.cs — sem bug confirmado.
- Combat (11/11): ArmorSystem.cs, Ballistics.cs, BreakableGlass.cs, BulletImpact.cs, Grenades.cs, GrenadeSmoke.cs, GrenadeThrowController.cs, GrenadeThrowController.Online.cs, HealthSystem.cs, Hitbox.cs, HitboxRegion.cs — bugs confirmados corrigidos em GrenadeThrowController*.cs; demais sem bug confirmado.
- AI (5/5): BotAI.cs, BotNavigationGraph.cs, BotTeamDirector.cs, BotTeamPlan.cs, RoleAssignment.cs — sem bug confirmado.
- Audio (5/5): AudioOcclusion.cs, MapSoundscape.cs, MapSoundscapeProfile.cs, ProceduralAudio.cs, RoundTensionMusic.cs — sem bug confirmado.
- Core (56): revisados por varredura completa + inspecao manual dos fluxos criticos (GameManager*, BombInteraction, BuyWindow, CustomRoomMatch, UtilityInventory, TrainingArenaController, GraphicsPostFxController, ContextPingView, PlantedBomb, Mirage*). Bugs confirmados corrigidos.
  - Revisao arquivo-a-arquivo adicional (sem bug confirmado): BombInteractionRules.cs, EconomyManager.cs, GameSettingsManager.cs, UtilityInventory.cs, ObjectiveHoldClock.cs, PlantedBomb.cs, RefundSystem.cs, CrossPlatformInput.cs (bug corrigido), MirageReactorMap.cs/MirageArenaCatalog.cs (hits GetComponent pós-CreatePrimitive).
  - Revisao arquivo-a-arquivo adicional (sem bug confirmado): RoomRules.cs, RoomRuntimeState.cs, PingSystem.cs, WarmupQueue.cs, VerticalMap.cs, PingController.cs, FriendlyFirePenalty.cs, Factions.cs, MatchExtras.cs, KeybindManager.cs, InputLatency.cs, DeathmatchSpawner.cs, CompetitiveMatchRules.cs, GameModes.cs, FeatureAliases.cs, BombInteractionRules.cs, EconomyManager.cs, GameSettingsManager.cs, UtilityInventory.cs, ObjectiveHoldClock.cs, PlantedBomb.cs, RefundSystem.cs, CrosshairProfile.cs, CompetitiveRankManager.cs, MatchReviewStore.cs, PracticeSessionRules.cs, PracticeComparisons.cs, CrossPlatformInput.cs (bug corrigido), MirageReactorMap.cs/MirageArenaCatalog.cs (hits GetComponent pós-CreatePrimitive).
- Multiplayer (24): revisado OnlineMultiplayerManager + lifecycle/eventos; bug confirmado corrigido. Revisão arquivo-a-arquivo por padrões (null-deref chain, eventos +=/-=, OnDestroy/Awake singleton) em todos os 24 arquivos; UgsLegacyNetworkBridge verificado (subscribe/unsubscribe). Sem novo bug confirmado.
- Network (39): revisados singletons/lifecycle UGS core (Bootstrap/NetworkGameService/Vivox/Sessions/Matchmaking/Security) por varredura e leitura; Network/UGS/Core (11 arquivos) revisado arquivo-a-arquivo (sem bug confirmado).
- Network/EacSdk (2) + Network/UGS/Auth (1): revisados por varredura/leitura (sem bug confirmado).
- Network/UGS/Relay (1) + Network/UGS/Security (3: HostAuthorityValidator/HostLagCompensation/NetworkRateLimiter): revisados arquivo-a-arquivo (sem bug confirmado; singleton guards ok).
- Network/UGS/Vivox (7): revisados (coordinator singleton/lifecycle + Dispose de TextChatService) — sem bug confirmado.
- Network/UGS/Matchmaking (7): revisados (bridges/singletons/serviços) — sem bug confirmado.
- Network/UGS/Sessions (7): revisados (lifecycle/bindings) — sem bug confirmado.
- UI (47): revisados HUD/BuyMenu/MainMenu/MobileHudCustomizer + varredura de padrões; bug confirmado corrigido.
- Weapons (10): revisado WeaponController/MirageKnifeView/DroppedWeapon/WeaponData; bugs confirmados corrigidos.
- Editor (19): varredura de padrões; sem bug runtime confirmado (scripts de editor).
## Riscos/pendências (não comprováveis sem runtime)

- Compile/smoke Unity não executado (bloqueio do usuário/ambiente).
- Validação online real (2 clientes/UGS dashboard) não executada.
- Podem existir bugs de runtime/lógica não detectáveis por inspeção estática.
