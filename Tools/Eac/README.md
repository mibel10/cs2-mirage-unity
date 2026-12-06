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
