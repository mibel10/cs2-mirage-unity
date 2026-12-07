# Operação Reator

Atualização solicitada: Butterfly, Stiletto e Classic; personagens reconstruídos; IA tática; novos acabamentos e caixas animadas; launcher; menu principal/compra; interação com a C4; arena industrial vertical inspirada em Nuke.

## Direção e limites

- Preservar a identidade existente: grafite `#0A0F16`, painéis `#111822`, cartões `#1C2735`, papel `#F1F1E9`, âmbar `#F0B253`, verde-água `#8BE7C2` (`MirageMenuPalette`).
- Materiais táticos facetados, silhuetas distintas para CT/T, instalações industriais claras, sinalização legível e iluminação quente com ambiente frio. Preservar o renderizador e a UI uGUI existentes.
- Geometria, texturas e animações originais; nenhuma extração de modelos, texturas ou mapa da Valve. Referências abaixo orientam silhueta e organização espacial, não fornecem assets distribuídos.
- Facas e acabamentos são cosméticos: mesmo `WeaponId.Knife`, alcance, dano, velocidade e recompensa; não criar vantagem competitiva.
- Caixas gratuitas, sem dinheiro real, chaves pagas, comércio ou prêmio resgatável. Mostrar as probabilidades; persistir o resultado antes da animação.
- Manter a rede e a autoridade do anfitrião existentes. Clientes solicitam interações; o anfitrião valida posição, identidade, equipe e tempo. Não substituir o transporte nesta atualização.

## Referências consultadas

- Butterfly: https://stash.clash.gg/weapon/Butterfly-Knife — duas metades articuladas do cabo e rotação de abertura.
- Stiletto: https://stash.clash.gg/weapon/Stiletto-Knife — lâmina estreita, guarda e abertura de canivete.
- Classic: https://stash.clash.gg/weapon/Classic-Knife — lâmina fixa larga, ponta recortada e cabo tradicional.
- Valve, Reintroducing Nuke: https://www.counter-strike.net/reintroducing_nuke/ — objetivos sobrepostos, Heaven/rafters, pátio exterior, rotas alternativas e leitura industrial.
- Contexto: https://en.wikipedia.org/wiki/Nuke_(Counter-Strike).
- A integração de busca retornou HTTP 402; as referências foram encontradas e consultadas diretamente pela web. Ignorar publicidade e informações comerciais das páginas de catálogo.

## Verificação

Ponto de partida limpo: `36b8662149ba10b8cbca524f614f0b1291660d3b`.

Tentativas iniciais, antes das alterações:

- `unity run ... -- -nographics`: o licenciamento foi resolvido, mas o Package Manager local falhou ao conectar ao IPC em 30 segundos. Log externo: `mirage-baseline.log`.
- `cargo test --locked`: primeira compilação das dependências excedeu 1.000 segundos, sem produzir resultado de testes. Não equivale a testes reprovados.

Os resultados finais, comandos reproduzíveis e limitações serão registrados após a implementação; esta seção não representa aprovação antecipada.

Guias de implementação consultados: Unity CLI (`build-run-test.md`, `integration-advanced.md`); craft (`art-direction.md`, `placeholder-assets.md`, `character-motion.md`, `scene-lighting.md`, `game-feel.md`, `game-audio.md`, `game-shell.md`, `visual-scorecard.md`); uGUI; multiplayer (`verification-gate.md`). APIs: Unity 6000.3 `Mesh`, `CharacterController.Move`; uGUI 2.0 `Canvas`.

## Integração e autoridade

- Engine: `m_EditorVersion: 6000.3.29f1` (`ProjectSettings/ProjectVersion.txt`). Pacotes preservados: `com.unity.netcode.gameobjects: 1.12.0`, `com.unity.transport: 2.4.0`, `com.unity.services.multiplayer: 1.1.3` (`Packages/manifest.json`). Não é um novo stack multiplayer: as salas continuam usando os bridges e a admissão existentes.
- `OnlineMultiplayerManager.C4.cs`: `SendObjectiveHold` envia `C4_HOLD|peer|round|P/D|site|held`; o receptor resolve o peer pelo endpoint admitido e confere o ID. Não transporta tempo ou progresso alegado pelo cliente.
- `GameManager.BombInteraction.cs`: `HostObjectiveEligible` valida rodada viva, identidade, equipe, vida, portador, chão, distância horizontal, andar e linha até a bomba. `ObjectiveHoldClock` exige pulsos a cada 0,5s no máximo e reinicia após mudança de posição, rodada ou objetivo.
- Apenas o anfitrião chama `SetAuthoritativeDefuse` e decide a conclusão. `C4_PROGRESS` é apresentação replicada; clientes não completam a rodada localmente. Um segundo CT não pode acumular tempo em paralelo ao defuser selecionado.
- `MirageMatchRevision.Version = 3`, `LegacyHello = "MIRAGE3"`: builds antigas não devem entrar com regras incompatíveis.
- Facas usam o mesmo `WeaponId.Knife`, sem ampliar o protocolo de combate. A coleção continua sendo uma preferência cosmética local, não carteira ou atestado anticheat.
- Orçamento novo de interação: pulsos locais a 10 Hz, progresso a até 6,7 Hz (mais mudanças de estado), até 16 relógios de participantes, correspondendo ao limite de sala existente. A verificação geométrica usa buffers limitados e falha conservadoramente quando saturados.

## Evidência intermediária recuperada após reinício do harness

- `mirage-reactor-tests-3.log`: `[OperationReactorTests] 56 PASSED, 0 FAILED` e `[CompetitiveTestSuite] FINISHED: 81 PASSED, 0 FAILED`; encerrou com `return code 0`. Inclui travessia CT→B, T→A e T→B.
- O mesmo log expôs uma exceção preexistente de `MaterialPropertyBlock` no inicializador de `GameManager`. A antiga tintura de headband foi removida, pois os operadores novos já têm materiais próprios. Esse resultado intermediário não é a evidência final de console limpo.
- `cargo test --locked --no-default-features --jobs 1`: **23 passed; 0 failed**. Testes sem interface; a suite desktop é uma etapa separada.
- A compilação inicial também encontrou o GUID de 33 caracteres de `MirageMatchPrewarm.cs.meta`; corrigido para um GUID válido de 32 caracteres. Dois outros metadados antigos de ícone/pasta também têm GUIDs inválidos e não foram alterados silenciosamente.
- Adicionado `com.unity.pipeline@1.0.1` para inspeção/QA pelo Editor. Não habilitar o servidor Pipeline em builds de release. CLI atualizado de 1.1.0 para 1.3.0; versão do Editor preservada.
