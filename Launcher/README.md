# Mirage Launcher

Central nativa em Rust + Slint para **Windows x64**, com arte original em SVG.
As abas **Jogar**, **Downloads**, **Preferências**, **Atividade** e **Sobre** separam
as filas de jogo, a instalação e as preferências. A versão 0.3 traz navegação lateral,
arte industrial original e cartões independentes para cada modo de entrada.

## Novidades da central 0.3

- Perfis **Escolhas salvas**, **Competitivo (240 FPS)**, **Equilibrado (144 FPS)** e
  **Baixo consumo (60 FPS)**. São alvos de configuração, não garantias de desempenho.
  Builds compatíveis recebem `--mirage-profile=...`; o bootstrap protegido herda
  `MIRAGE_GRAPHICS_PROFILE`. O jogo aplica o perfil somente neste processo, sem
  sobrescrever suas preferências salvas.
- Espaço livre na biblioteca, versão instalada e notas da release em áreas próprias.
- Barra de etapas reais: download → SHA-256 → extração → confirmação; velocidade
  suavizada e previsão restante. Até **três tentativas** em falhas transitórias,
  com espera cancelável. Erros de integridade, permissão e rate limit não são repetidos.
- Busca ao abrir e a cada 15 minutos, desativável. Falhas de consulta não apagam o
  último catálogo em memória nem impedem abrir a instalação local.
- Atividade com as oito operações concluídas mais recentes, mantida só na sessão.
- **Exportar diagnóstico sem credenciais** grava `diagnostics.json` na pasta de dados
  do launcher e a abre. Não envia nada, nem inclui caminhos, nomes de usuário,
  ambiente, URLs privadas, tokens ou mensagens brutas de erro.

## Instalar e atualizar

Abra `mirage-launcher.exe`, consulte os downloads e clique em **Instalar**. O
launcher consulta [CsJoJoDownloads](https://github.com/mibel10/CsJoJoDownloads/releases)
sem token. Betas publicadas são opt-in. A pasta de instalação pode ser escolhida
em **Configurações**; mudar a preferência não move os arquivos da pasta antiga.
Downloads mostram progresso, velocidade e ETA e podem ser cancelados. A atualização
é manual e instala um ZIP completo, sem retomada de download parcial.

No GitHub Releases, publique um asset **`Mirage-Windows-x64.zip`**, com
`CS2Tactical.exe`, `UnityPlayer.dll` e `CS2Tactical_Data/` (incluindo
`globalgamemanagers`), mais as DLLs da mesma build. Pode haver uma pasta externa
no ZIP, mas todos os arquivos devem ficar sob a pasta do jogo. Cada pacote
precisa do SHA-256 fornecido pelo GitHub. Releases em rascunho e pacotes sem
digest não são baixados. Não use um pacote `-eac-test` nem inclua qualquer
override privado `.eac`.

O launcher valida tamanho, digest e caminhos e só ativa o ZIP depois de uma
extração completa. A instalação anterior não é apagada nem modificada se o
download falhar. **Verificar arquivos** confere o inventário SHA-256 da
instalação. **Pasta do jogo** abre a pasta exata da versão ativa. Uma build
empacotada no mesmo diretório que o launcher continua abrindo sem download
se não existir uma versão gerenciada nessa pasta configurada. Um pacote local
`-eac-test` sempre abre a própria build, mesmo com outra versão instalada.

## Easy Anti-Cheat

Na aba **Jogar**, os dois modos têm pré-checagens independentes. Se você acabou
    de corrigir a pasta ou copiar o pacote, clique em **Conferir arquivos locais**.

- **Aberto · Unity Relay** verifica os arquivos básicos da build e inicia
  `CS2Tactical.exe --match-pool=open`. O Relay conecta dentro do jogo; a
  pré-checagem não afirma que o serviço remoto está no ar.
- **Protegido · Easy Anti-Cheat** verifica também o inicializador, o módulo
  EAC, a DLL EOS e a configuração correspondente ao produto, sandbox e
  deployment da build Unity. Inicia somente pelo bootstrapper oficial
  `start_protected_game.exe --match-pool=protected`. Nunca desvia para o
  modo aberto. **Arquivos prontos** não comprova uma sessão EAC: confirme
  a proteção dentro da sala no jogo.
- Instale o serviço oficial no Windows uma vez. Se o pacote inclui o
  instalador e o script, **Pasta EAC** leva até eles. Rode
  `Install-MirageEac.ps1` em PowerShell como administrador. O launcher não
  eleva privilégios nem instala serviços. Para publicar uma release, siga
  a configuração, integridade e checklist oficiais da Epic.

No Windows, rode [`Build-Mirage-EAC.cmd`](../Build-Mirage-EAC.cmd) na raiz para
compilar e montar o pacote **local de teste**. Veja [pré-requisitos e caminhos](../Tools/Eac/README.md#um-comando-no-windows-para-a-build-de-teste-com-relay)
e [validação em dois PCs com Relay](../docs/EAC-RELAY.md).

## Compilar apenas o launcher

Com Rust estável e Visual Studio Build Tools (Desktop development with C++):

```powershell
cargo test --locked --manifest-path Launcher/Cargo.toml
cargo build --release --locked --target x86_64-pc-windows-msvc --manifest-path Launcher/Cargo.toml
```

O executável fica em `Launcher/target/x86_64-pc-windows-msvc/release/`.
No Linux, a interface e a instalação podem ser verificadas para desenvolvimento;
o launcher do Mirage só inicia o jogo no Windows. Compilar ou baixar um pacote
não valida a proteção em uma partida.

### Liberar espaço no Windows

**Conferir versões antigas** faz uma prévia. O launcher só oferece para remoção
cópias íntegras que ele reconhece, sem arquivos extras ou modificações locais.
A biblioteca ativa, a cópia anterior distinta mais recente e o marcador de
recuperação são preservados. A remoção só acontece após **Confirmar limpeza**;
uma versão em uso não é removida. O pacote local de teste EAC fora da biblioteca
não faz parte da limpeza.
