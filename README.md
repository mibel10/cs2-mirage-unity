# Counter-Strike 2 — Tactical Edition (Unity 6)

![Unity](https://img.shields.io/badge/Unity-6000.3.29f1-000000?logo=unity)
![Platform](https://img.shields.io/badge/Plataformas-Windows%20x64%20%7C%20Android%20%7C%20Xbox%20UWP-blue)
![Mode](https://img.shields.io/badge/Modo-Defuse%20MR12%20%2B%20Online%20por%20C%C3%B3digo-orange)
![Tests](https://img.shields.io/badge/Testes-Competitive%20%2B%20Operation%20Reactor-blue)

Um **FPS tático competitivo 3D** inspirado em **Counter-Strike 2**, construído de forma procedural na **Unity 6** (sem assets pagos externos), com **11 mapas e arenas**, **multiplayer online por código de sala**, **gunplay competitiva**, **ranking Elo/MMR**, **modo espectador**, **arena de treinamento** e **controles mobile com joystick dinâmico e HUD modificável**.

## Clutch, revisão e novas arenas

- No treino offline, use **F9 → Retake / Clutch**, escolha um mapa com objetivos A e B e configure o clutch solo. Escolha de 1 a 5 oponentes, site, uma das quatro formações de partida, equipamento e kit. **F8** repete a configuração e **F7** muda a dificuldade. O resultado aparece no HUD. Se faltarem posições livres, troque o site ou a formação.
- Na revisão, **R2 +3s** indica três segundos após o começo observado da segunda rodada. A lista inclui eliminações, plantio e desarme e guarda até 256 eventos. A contagem de flashes considera cada adversário uma vez por lançamento. HE e fogo somam os PV efetivamente removidos dos adversários. Nas salas, o host estima a exposição à flash com posição, direção horizontal e visibilidade. O histórico só é enviado ao fim da partida. Versões antigas do histórico podem não ter essas métricas.
- Cada equipe tem **uma pausa de 30 segundos por partida**, mesmo após a troca de lados. Durante a compra congelada ou entre rodadas da sala, use **F4**, toque no aviso ou pressione **View + Y**. O host suspende o contador da fase e controla a retomada. Offline a pausa está disponível durante a compra congelada.
- **Torre Solar** (`torre`) tem o A no terraço e o B no térreo. Pise na placa azul para chamar o elevador e embarque na plataforma laranja para viajar. As duas rampas também dão acesso ao terraço.
- **Expresso** (`expresso`) tem três trens parados, nove vagões e portas laterais para as plataformas. Os dois mapas estão no catálogo local e online.
- Em **Configurações → Ajustar** ao lado da seleção de mão, use os botões de posição e tamanho. A prévia usa o modelo equipado. Os ajustes são salvos localmente e podem ser restaurados no painel.

Para executar os testes adicionais, use o Unity 6 em modo batch com `-executeMethod MatchExtrasTests.RunAll`. A suíte verifica os relógios, a troca de lados, a revisão, os totais, a serialização do estado da sala e a sustentação física dos objetivos e pontos iniciais. Para validar em rede, conecte dois clientes à Torre Solar, peça uma pausa em cada lado, confira a retomada e acompanhe uma viagem em cada direção. Compare os eventos e as métricas individuais ao terminar.

## Operação Reator

- **Butterfly, Stiletto e Classic** selecionáveis em **Coleção**, além da Karambit. Malhas originais com UVs, cabos/charneiras articulados e poses de saque/inspeção. Todas continuam usando as mesmas regras de combate da faca.
- **Vanguard CT e Ember T**: personagens refeitos com malhas facetadas, equipamento, capacete/headset ou máscara/cachecol, membros articulados, marcha, respiração e recuo. O mesmo rig atende bots e avatares online.
- **IA tática**: rotas A* por pontos autorados com verificação de chão/obstáculos, distância pessoal, contato compartilhado por observação, busca por cobertura durante recarga, carregadores e rajadas, além de plantio temporizado e prioridade de desarme urgente. Sem visão através de paredes ou fumaça.
- **14 acabamentos**: os seis antigos permanecem liberados; oito novos entram em caixas gratuitas. A roleta desacelera até o prêmio real; o resultado é salvo antes da animação e pode ser pulado sem perder o item.
- **Menu principal redesenhado** com navegação lateral e catálogo de arenas; **compra redesenhada** com categorias, comparação de atributos, saldo após a compra e foco por controle.
- **C4**: plantio de 3,2s, desarme de 5s, leitura de andar/alcance e oclusão, interrupção ao soltar, movimento/tiro bloqueados durante a ação e sinais visuais/sonoros. Online, o anfitrião conta o tempo e valida pulsos de continuidade; um cliente não declara a própria vitória.
- **REATOR**: instalação nuclear original inspirada nos princípios de Nuke, com A sobre B, exterior, lobby/hut, rampa, Secreto, Heaven e ventilação agachada. Geometria e sinalização originais, sem assets extraídos da Valve. Disponível no catálogo local e online.
- **Launcher 0.3**: navegação lateral, arte industrial original, perfis de abertura, espaço livre, histórico da sessão, diagnóstico sem credenciais, busca periódica opcional, ETA e tentativas limitadas de download.

Caixas são **gratuitas e exclusivamente cosméticas**, sem chaves pagas, comércio, dinheiro real ou prêmios resgatáveis. Probabilidades exibidas: Arctic 28%, Copper 24%, Verdant 16%, Monochrome 12%, Neon 8%, Solar 6%, Violet 4%, Reactor 2%. A coleção é local; não é inventário comercial autenticado.

Referências, decisões e evidências: [docs/OPERATION_REACTOR.md](docs/OPERATION_REACTOR.md). Para os testes de integração sem regenerar a cena:

```powershell
unity run . -- -nographics -executeMethod OperationReactorTests.RunAll
cargo test --locked --jobs 1 --manifest-path Launcher/Cargo.toml
```

---

## Principais Recursos

### Mapas e arenas
- **`DE_MIRAGE`** — A Site (Triple, Firebox, Default, Tetris, Stairs, Jungle, Palace), Mid (Window, Connector, Short), B Site (B Apps, Van, Market).
- **`DE_VERTIGO`** — Arranha-céu em construção com Rampa A, andaime/gerador no Site A, núcleo de elevador no Mid, Escadas B, guindaste e horizonte urbano.
- **`DE_CACHE`** — Complexo industrial com A Main coberta, Container Vermelho, Quad e Forklift no Site A, Garage e White Box no Mid, B Main e Heaven elevado no Site B.
- **`ARENA DE TREINO`** — Estande de reflexo e precisão, circuito cronometrado de movimento/bhop com checkpoints, paredes de counter-strafe, 3 dificuldades, tempo de reação em `ms`, recordes pessoais e tutorial interativo.
- **ASTROLÁBIO, DOCA NOVE, PRISMA, ESTAÇÃO HORIZONTE** — arenas originais com rotas e mecanismos próprios, construídas ao selecionar.
- **REATOR** — objetivos sobrepostos, duas escadarias, galeria Heaven, exterior e ventilação. O radar acompanha o andar.

### Gunplay & Arsenal Estilo CS2
- **Spray patterns determinísticos** distintos para AK-47 ("7/T") e M4A4, **cone circular de spread** com peso central e **queda de dano por distância**.
- **Counter-Strafe real (34%)**: abaixo de ~85 u/s a precisão trava em 100%, com **view-punch compensável** puxando o mouse para baixo, **tagging** ao receber dano e **penetração de armadura por arma**.
- **Movimentação Source**: `GroundAccelerate`, `AirAccelerate`, air-strafing, jump buffer, bhop no scroll e velocímetro em `u/s`.

| Arma | Slot | Preço | Dano Base | Penetração Armadura | Destaque |
|---|---|---:|---:|---:|---|
| **Glock-18** | Secundária | Grátis | 30 | 47% | Pistola padrão ágil (20 balas) |
| **Desert Eagle** | Secundária | `$700` | 58 | 93% | 1-tap no capacete, recompensa taps cadenciados |
| **SSG 08 (Scout)** | Primária | `$1700` | 65 | 85% | Sniper leve com mira 2x, **mata em 2 tiros no corpo** / 1 na cabeça, alta precisão no pulo |
| **AK-47** | Primária | `$2700` | 36 | 77.5% | 1-tap no capacete, spray clássico T |
| **M4A4** | Primária | `$3100` | 33 | 70% | Alta cadência (666 RPM), spray fechado CT |
| **AWP** | Primária | `$4750` | 115 | 97.5% | Sniper pesada com mira 2x, 1 tiro no tronco/cabeça |
| **Karambit / Butterfly / Stiletto / Classic** | Corpo a corpo | Grátis | 45 / 100 | 85% | Modelo selecionável na Coleção (`3` / `F`), sem alterar dano ou alcance |

### Modo Competitivo MR12, Ranking & Espectador
- **MR12 Completo**: 12 rounds por metade, **Halftime com troca automática de lados**, **Prorrogação (Overtime MR3)** em empate 12–12, economia CS2, C4 (plant `[E]`, fuse 40s, defuse 5s), cálculo de **MVP** e tela de resultado.
- **Bots em Spawn Fixo**: no Single Player, bots nascem agrupados em formação tática na base CT/T (nunca espalhados pelos cantos do mapa), com detecção anti-travamento e drop de M4A4/AK-47.
- **Modo Espectador**: câmeras em **1ª e 3ª pessoa** (`[ESPAÇO]`), troca entre aliados vivos (`[CLIQUE]`), anti-clipping de parede e filtro estrito por equipe (sem vazamento de informações adversárias).
- **Ranking Competitivo (Elo/MMR)**: 5 partidas de posicionamento, divisões **Bronze → Prata → Ouro → Platina → Diamante → Mestre → Elite**, histórico persistido em JSON, conquistas e penalidade proporcional por abandono.

### Multiplayer Online por Código (Zero Configuração)
Funciona pela internet **sem abrir portas no roteador, sem VPN e sem digitar IP**, usando relay UDP confiável com código de sala `CS2-...`:
1. O **Anfitrião** abre a aba **ONLINE**, escolhe **Nome**, **Time (CT/T)** e **Mapa** (`Mirage`, `Vertigo` ou `Cache`) e clica em **CRIAR SALA ONLINE**.
2. O código `CS2-...` é gerado e **copiado automaticamente** (também disponível a qualquer momento no menu de pausa `ESC` → **COPIAR CÓDIGO DA SALA**).
3. O **Amigo** abre **ONLINE**, clica em **COLAR** e depois em **ENTRAR COM ESTE CÓDIGO** — o mapa do anfitrião sincroniza automaticamente.
- Inclui **validação anti-cheat no host + reconciliação**, compressão delta de `STATE`, **reconexão automática**, **telemetria ao vivo (`FPS | PING | LOSS`)**, tickrate configurável até 64 Hz e suporte a **servidor dedicado headless**:
  ```powershell
  .\CS2Tactical.exe -batchmode -nographics -dedicated -map mirage
  ```

### Mobile Pro (Android)
- **Joystick Dinâmico Flutuante**: toque em qualquer ponto da metade esquerda da tela; a base acompanha o polegar e diferencia **Walk silencioso** (inclinação leve) de **Corrida** (inclinação total).
- **Drag-to-Aim no botão FIRE direito**: mire enquanto atira com um único polegar, além de **botão FIRE secundário à esquerda** para jogabilidade *claw* (3/4 dedos).
- **Editor de HUD Modificável**: toque em **HUD** durante a partida para arrastar botões/joystick, ajustar **Tamanho (60%–180%)**, **Opacidade (25%–100%)**, alternar **Joystick Dinâmico/Fixo**, resetar ou **Salvar** permanentemente.

---

## Requisitos do Sistema

### PC (Windows 64-bit)

| Componente | Mínimo (Perfil `POTATO` — 800×600, 30–60 FPS) | Recomendado (Perfil `ALTO` — 1080p, 144+ FPS) |
|---|---|---|
| **Sistema Operacional** | Windows 10 (64-bit) | Windows 10 / 11 (64-bit) |
| **Processador (CPU)** | Intel Core i5-4210U ou equivalente dual-core | AMD Ryzen 5 5500 / Intel Core i5-12400 ou superior |
| **Placa de Vídeo (GPU)** | Intel HD Graphics 4400 (DirectX 11) | AMD Radeon RX 6600 / NVIDIA GTX 1660 Super ou superior |
| **Memória RAM** | 4 GB (consumo alvo < 1,5 GB) | 8 GB+ (recomendado 16–32 GB para multitarefa) |
| **Armazenamento** | 200 MB livres | 200 MB livres (SSD recomendado) |
| **Rede (Online)** | Conexão estável de 1 Mbps+ (UDP/TCP liberado) | Banda larga de 10 Mbps+ |

### Android (APK)

| Componente | Mínimo (Perfil `POTATO` / `BAIXO` — 30 FPS) | Recomendado (Perfil `MÉDIO` / `ALTO` — 60 FPS) |
|---|---|---|
| **Versão do Android** | Android 7.1 (API 25) ou superior | Android 11+ (64-bit ARM64) |
| **Processador (SoC)** | Snapdragon 660 / Helio G70 ou equivalente | Snapdragon 778G / 870 / Dimensity 8000+ ou superior |
| **Memória RAM** | 3 GB | 6 GB ou mais |
| **Armazenamento** | 100 MB livres (APK ~23 MB) | 150 MB livres |
| **Orientação** | Paisagem (Landscape) | Paisagem (Landscape) |

### Perfis Gráficos Escaláveis

| Perfil | Sombras | Neblina | Mipmaps (Texturas) | Anti-Aliasing | Reflection Probes |
|---|---|---|---|---|---|
| **POTATO** | Desligadas | Desligada | 1/4 resolução | Off | Off |
| **BAIXO** | Hard (30m) | Desligada | 1/2 resolução | Off | Off |
| **MÉDIO** | Soft (65m) | Ligada | Full (512px + Normal) | 2x MSAA | On |
| **ALTO** | Soft (120m) | Ligada | Full (512px + Normal) | 4x MSAA | On |
| **ULTRA** | Soft (180m) | Ligada | Full + Aniso Force | 8x MSAA | On |

---

## Controles Principais

| Ação | PC (Teclado/Mouse) | Mobile (Touch) |
|---|---|---|
| Mover / Walk Silencioso | `W A S D` / `Shift` | Joystick Dinâmico (leve = Walk, total = Run) |
| Pular / Agachar | `Espaço` (ou Scroll) / `Ctrl` | `PULO` / `AGACHAR` (toggle) |
| Atirar / Mira Sniper 2x | `Botão Esq.` / `Botão Dir.` | `FIRE` (arraste para mirar) / `MIRA` |
| Menu de Compra | `B` (atalhos `1`–`6`) | `COMPRAR` |
| Plantar / Desarmar C4 / Pegar Arma | Segurar / Apertar `E` | `USAR / C4` |
| Trocar / Dropar / Inspecionar | `1` `2` `3` `Q` / `G` / `F` | `TROCAR` / `DROP` / `SPIN` |
| Placar / Pausa / Editar HUD | `TAB` / `ESC` | `PAUSA` / `HUD` |
| Espectador (ao morrer) | `Clique` (trocar) / `Espaço` (1ª/3ª) | Automático |
| Arena de Treino | `F6` Modo / `F7` Dificuldade / `F8` Reiniciar | Botão `ARENA DE TREINO` no Menu |

---

## Compilação e Testes via Unity CLI

> Requisitos de desenvolvimento: **Unity `6000.3.29f1`** com módulos `Windows Build Support` e `Android Build Support`.

### 1. Regenerar Cena e Rodar os 50 Testes Automatizados
```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -nographics -quit -projectPath . -executeMethod CompetitiveTestSuite.BuildSceneAndRunTests -logFile test_run.log
```

### 2. Compilar Cena + Windows x64 + Android APK
```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -nographics -quit -projectPath . -executeMethod AutoSceneBuilder.BuildAllWindowsAndAndroid -logFile build_all.log
```
Saídas geradas:
- **Windows x64**: `Builds/Windows/CS2Tactical.exe`
- **Android APK**: `Builds/Android/CS2Tactical.apk`

### 3. Compilar Xbox One UWP `.msix` / `.appx` (Developer Mode)
Execute `build_xbox_appx.bat` ou:
```powershell
.\build_xbox_appx.ps1
```

## Mirage Launcher e modos online

O [launcher do Mirage](Launcher/README.md) é nativo em Rust para Windows x64.
Ele abre o jogo em uma das duas opções:

- **Crossplay aberto:** multiplayer normal, sem exigir EAC. O modo de treino
  permanece disponível e não inicia EAC.
- **Somente protegidos:** entra por **Online → Buscar partida EAC**. O build
  Windows precisa ser aberto pelo bootstrapper oficial do produto. O servidor
  dedicado autentica o jogador por TLS e só libera a entrada após a validação
  da Epic; falha de configuração ou validação nunca muda para crossplay aberto.
  Veja como [configurar o endereço e o TLS do dedicado](docs/MATCH-POOLS.md).

O modo protegido aponta para **um dedicado configurado pelo operador**. Ele
não provisiona novos servidores nem usa uma fila pública do Unity Matchmaker.
Android e Xbox continuam no modo aberto. Para ativar a opção protegida em um
ambiente real, siga o [guia do SDK e do deployment Epic](docs/EAC-SDK.md) e
[empacote o build Windows](Tools/Eac/README.md).
