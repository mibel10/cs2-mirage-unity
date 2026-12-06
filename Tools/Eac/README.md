# Empacotar o launcher e o jogo no Windows

Este script monta uma **nova** pasta de distribuição. Não baixa o SDK, não ativa proteção na Epic, não instala o serviço, não autentica jogadores e não publica builds.

## Requisitos

- Python 3.9 ou mais novo.
- Build Windows x64 da Unity contendo `CS2Tactical.exe` e `CS2Tactical_Data/`.
- Executável Windows do launcher compilado a partir de [Launcher](../../Launcher).
- Só para o pacote protegido: build Unity com a integração EOS habilitada e a biblioteca Windows do SDK. Use o pacote Windows **oficial da Epic**, obtido pelo titular do produto; não use binários de outra origem. Configure o produto, sandbox e deployment no arquivo `EasyAntiCheat/Settings.json`, indicando `CS2Tactical.exe` como executável. O script aceita somente um diretório que já contenha `start_protected_game.exe`, `EasyAntiCheat/EasyAntiCheat_EOS_Setup.exe` e o JSON configurado. Não coloque credenciais privadas de servidor nesse diretório.

## Montagem

Crossplay aberto, sem os arquivos de inicialização do EAC:

```powershell
python Tools/Eac/stage_windows.py --game Builds/Windows --launcher Launcher/target/x86_64-pc-windows-msvc/release/mirage-launcher.exe --output Builds/Mirage-Open
```

Ambos os modos, com os arquivos oficiais configurados:

```powershell
python Tools/Eac/stage_windows.py --game Builds/Windows --launcher Launcher/target/x86_64-pc-windows-msvc/release/mirage-launcher.exe --official-dist C:/caminho/para/dist --output Builds/Mirage-Online
```

Use uma pasta de saída nova. O jogo final não é o launcher; gere o manifesto de integridade da Epic para o build final conforme a documentação e rode o checklist oficial, incluindo instalação pelo instalador da Epic em Windows e um teste com servidor dedicado. Não use o script de empacotamento como prova de proteção. Os testes de empacotamento usam apenas arquivos de teste que **não são executáveis**.

- [Integração, configuração e integridade do EAC](https://dev.epicgames.com/docs/epic-online-services/trust-and-safety/anti-cheat-interfaces/using-anti-cheat)
- [Checklist oficial da Epic](https://dev.epicgames.com/docs/epic-online-services/trust-and-safety/anti-cheat-interfaces/anti-cheat-integration-check-list)

## Testes locais

`python -m unittest discover -s Tools/Eac` cobre a preparação do pacote. A política
das filas pode ser testada com `dotnet run --project Tools/Eac/PolicyTests`
(.NET 8, sem dependências de terceiros). Para o teste opcional de TLS, passe
`-- /caminho/certificado-de-teste.pfx`. Use uma CA temporária já confiável
somente no processo de teste, SAN `localhost`, um ponto de distribuição de CRL
alcançável e senha de fixture `test-only`. Não use a chave de produção para testes.

### Testar um módulo baixado do Portal sem distribuí-lo

Acrescente `--test-module-config "C:/pasta-privada/modulo-baixado.eac"` ao
comando protegido e use `--output Builds/Mirage-eac-test`. A opção copia
os bytes do arquivo oficial para `CS2Tactical.exe.eac`, sem interpretar
nem publicar o conteúdo. O empacotador recusa arquivos `.eac` nas pastas
de entrada de qualquer distribuição. Não publique a saída de teste.

### Preparar um clone novo no Windows

Com Unity **6000.3.29f1**, Python 3.9+, Rust e Visual Studio Build Tools (C++), rode na raiz do clone:

```powershell
py -3 .\Tools\Eac\prepare_local.py "C:\Downloads\EOS-SDK-CSharp-61032899-Release-v1.20.1.2.zip" "C:\Downloads\game.exe.eac"
```

Informe os cinco campos do GameClient de teste quando o script pedir, ou use `--config` com o caminho de um JSON local. O script monta `.eac-local/` e importa os bindings e a DLL em `Assets/Plugins/MirageLocalEOS/`; ambos ficam fora do Git. Não rode em um projeto que já importou outra cópia do EOS. Na Unity, confira que a DLL está marcada para Standalone Windows x86_64, vincule o Unity Authentication e Relay, feche o editor e use os comandos abaixo. Nunca use chave de servidor nem envie o módulo de teste ao Git.

### Um comando no Windows para a build de teste com Relay

Na raiz do projeto, já com Unity Hub (a versão de ProjectVersion.txt), Rust,
Visual Studio Build Tools C++, bindings EOS e plugin Windows x64 instalados:

1. Coloque o dist Windows oficial e configurado em `.eac-local/dist/`.
2. Coloque o JSON do GameClient em `.eac-local/mirage-eos-client.json` e o
   arquivo de módulo do portal em `.eac-local/game.eac`. A pasta é ignorada pelo Git.
3. Abra `Build-Mirage-EAC.cmd` na raiz, ou rode `python Tools/Eac/build_protected_windows.py`. O .cmd abre a pasta gerada automaticamente. Use `Build-Mirage-EAC.cmd --check` para conferir os arquivos antes de compilar. Se preferir não mover
   os arquivos, passe `--dist`, `--config` e `--module` com caminhos locais.

O script verifica os IDs, compila jogo e launcher e monta uma nova pasta de
teste em Builds. Mantém o log da Unity, não altera símbolos em ProjectSettings
e não instala serviços no seu PC. Instale o pacote só no ambiente de teste
com `Install-MirageEac.ps1` em PowerShell admin. Use [o checklist Relay](../../docs/EAC-RELAY.md)
para validar com dois PCs. O script não envia credenciais, não publica a saída,
não gera catálogo de distribuição assinado e não substitui o teste EAC real.
