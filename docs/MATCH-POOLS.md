# Pareamento aberto e protegido

- **Aberto / crossplay:** `--match-pool=open` (padrão). Mantém as rotas de sala existentes, UGS/Relay ou legado conforme a configuração, e não exige EAC. A campanha/treino offline não depende do EAC.
- **Somente protegidos:** `--match-pool=protected`. No Windows, inicie pelo launcher e, depois, abra **Online > Buscar partida EAC**. Esse modo só disca o servidor dedicado configurado. Não cria sala local, não aceita convite legado ou rota UGS aberta e não troca de fila em caso de erro. A busca pode ser cancelada antes de entrar.

## Distribuir o endereço do servidor

No projeto ou no diretório StreamingAssets da build, inclua um arquivo de texto `mirage-protected-endpoint.json` com o endereço público real, por exemplo:

```json
{"host":"sua-partida.example.org","port":443}
```

O exemplo não é um endpoint implantado. Nenhum endereço de produção vem no código. Os argumentos `--protected-host=<DNS>` e `--protected-port=<porta TCP>`, ou `MIRAGE_EAC_HOST` / `MIRAGE_EAC_PORT`, podem substituir a configuração local. Use nome DNS, não IP. O cliente exige uma cadeia de certificados TLS confiável pelo sistema, com o DNS correto e apta a verificação de revogação. Não há opção para ignorar a validação.

## Servidor protegido

Além dos passos de integração da Epic, execute o servidor Windows dedicado com `-batchmode -nographics -dedicated -map mirage --match-pool=protected`. Configure o mesmo host/porta, libere a porta **TCP** e passe `MIRAGE_EAC_TLS_PFX` (caminho do certificado TLS/PFX com chave privada) e, se necessário, `MIRAGE_EAC_TLS_PFX_PASSWORD` no ambiente privado do servidor. Não inclua PFX ou senha no repositório, launcher ou pacote do jogo.

A conexão protegida usa **TLS 1.2+ direto** com certificado conferido pelo sistema, não o relay legado. O token de identidade EOS e os quadros opacos do EAC trafegam apenas dentro dessa conexão. O servidor verifica o token e espera o estado EAC de autenticação remota do próprio SDK: até lá, o jogador não é incluído no roster ou simulador e pacotes de gameplay não são processados. Timeout, desconexão ou perda de verificação não são convertidos em permissão.

Esta integração redireciona a busca protegida a **um servidor configurado pelo operador**. Ainda não há alocação pública de servidores, fila distribuída, integração com ranqueada global ou implantação EOS confirmada. O transporte protegido é TCP e precisa de testes de latência sob perda antes de uso competitivo. Android/Xbox continuam na fila aberta. Antes de distribuir, testar com dois clientes Windows reais e um servidor, incluindo EAC não iniciado, certificado inválido, rejeição, timeout, entrada de dois protegidos e desconexão.
