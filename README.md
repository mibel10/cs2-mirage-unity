# Counter-Strike 2 — Tactical Edition (Unity 6)

![Unity](https://img.shields.io/badge/Unity-6000.3.29f1-000000?logo=unity)
![Platform](https://img.shields.io/badge/Plataformas-Windows%20x64%20%7C%20Android%20%7C%20Xbox%20UWP-blue)
![Mode](https://img.shields.io/badge/Modo-Defuse%20MR12%20%2B%20Online%20por%20C%C3%B3digo-orange)
![Tests](https://img.shields.io/badge/Testes%20Automatizados-50%2F50%20Passing-brightgreen)

Um **FPS tático competitivo 3D** inspirado em **Counter-Strike 2**, construído 100% de forma procedural na **Unity 6** (sem assets pagos externos), com **4 mapas**, **multiplayer online por código de sala sem VPN/port forwarding**, **gunplay competitiva**, **ranking Elo/MMR**, **modo espectador**, **arena de treinamento** e **controles mobile com joystick dinâmico e HUD modificável**.

---

## Principais Recursos

### 4 Mapas Jogáveis (Single Player & Online)
- **`DE_MIRAGE`** — A Site (Triple, Firebox, Default, Tetris, Stairs, Jungle, Palace), Mid (Window, Connector, Short), B Site (B Apps, Van, Market).
- **`DE_VERTIGO`** — Arranha-céu em construção com Rampa A, andaime/gerador no Site A, núcleo de elevador no Mid, Escadas B, guindaste e horizonte urbano.
- **`DE_CACHE`** — Complexo industrial com A Main coberta, Container Vermelho, Quad e Forklift no Site A, Garage e White Box no Mid, B Main e Heaven elevado no Site B.
- **`ARENA DE TREINO`** — Estande de reflexo e precisão, circuito cronometrado de movimento/bhop com checkpoints, paredes de counter-strafe, 3 dificuldades, tempo de reação em `ms`, recordes pessoais e tutorial interativo.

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
| **Karambit** | Corpo a corpo | Grátis | 45 / 100 | 85% | Lâmina curva procedural com giro no anel (`3` / `F`) + 6 skins |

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
