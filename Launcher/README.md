# Mirage Launcher

Launcher nativo em Rust para o **Windows x64**, sem dependências externas.
Não instala drivers, não baixa executáveis e não autentica jogadores.
As opções abrem o menu do jogo; a entrada numa partida continua sendo uma ação
separada do jogador dentro do jogo.

## Compilar e empacotar

No Windows, com o Rust estável x64 e o compilador do Visual Studio Build Tools
(Desktop development with C++), rode na pasta `Launcher`:

```powershell
cargo test --locked
cargo build --release --locked --target x86_64-pc-windows-msvc
```

Copie `target/x86_64-pc-windows-msvc/release/mirage-launcher.exe` para a pasta
do jogo, ao lado de `CS2Tactical.exe` e `CS2Tactical_Data/`. Não misture
arquivos de versões diferentes ou use arquivos de EAC de outro jogo.

- **Crossplay aberto** abre `CS2Tactical.exe --match-pool=open`, sem pedir EAC.
- **Jogar protegido (EAC)** abre o `start_protected_game.exe` oficial com
  `--match-pool=protected`. O bootstrapper encaminha o argumento ao jogo.
  Ausência do bootstrapper ou de `EasyAntiCheat/Settings.json` dá erro sem tentar
  abrir o jogo direto. Esses arquivos são necessários, mas não provam que o
  EAC foi ativado. Na sala Relay 1v1, ambos os processos precisam obter a confirmação de autenticação do SDK EAC.
- O treino com bots fica no menu do jogo, sem depender do EAC.

Para distribuir a opção protegida, prepare os arquivos do produto oficial da
Epic (bootstrapper, serviço e configuração) junto da build e configure o
instalador oficial do jogo conforme a documentação. Depois de montar o pacote protegido, execute `Install-MirageEac.ps1` em PowerShell como administrador. O launcher nunca pede
senhas EOS, não tenta elevar privilégios e não substitui esse instalador.
Veja [Using the Anti-Cheat Interfaces](https://dev.epicgames.com/docs/epic-online-services/trust-and-safety/anti-cheat-interfaces/using-anti-cheat).

## Validação

Os testes de cargo cobrem a seleção do executável, a pasta de trabalho com
espaços, o encaminhamento do argumento, os arquivos ausentes e a ausência de
fallback. A interface Windows e a entrada em partidas protegidas exigem, à
parte, teste no Windows com um pacote real do jogo e deployment EOS válido.
