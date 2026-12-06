# Easy Anti-Cheat: integração nativa do Mirage

O modo aberto não carrega o SDK. O modo protegido usa EOS Connect e as
interfaces **AntiCheatClient/AntiCheatServer** da Epic. Um argumento do
launcher nunca é prova de proteção. Somente o callback do servidor dedicado
`RemoteAuthComplete` libera um cliente. Falha de inicialização, identidade
inválida ou revogação não libera acesso.

## Pré-requisitos e compilação

1. No [Epic Developer Portal](https://dev.epicgames.com/portal/), crie ou use
   seu próprio produto, sandbox e deployment de **teste**. Configure Epic
   Account Services para autenticação pelo Account Portal, EOS Connect e
   Anti-Cheat. Use duas políticas e dois clientes distintos: política pública
   de menor privilégio para o jogador e política de **servidor confiável**
   para o dedicado. Permita acesso às contas de teste no sandbox.
2. Importe os bindings de C# da Epic e seus plugins nativos Windows x64 e,
   se for hospedar em Linux x64, Linux. O contrato foi compilado contra os
   bindings upstream do
   [EOS Plugin for Unity 6.3.1 / SDK 1.20.1.2](https://github.com/PlayEveryWare/eos_plugin_for_unity/tree/eaf836e2c7c2484e648f74603c31ea94f02847c8/com.playeveryware.eos/Runtime/EOS_SDK).
   Use SDK equivalente ou essa versão. O plugin gerado não substitui os
   componentes do EAC do produto. Se usar o pacote Unity com componentes
   opcionais, não coloque outro EOS Manager/bootstrap de plataforma na
   cena: o provedor do Mirage já possui o ciclo de vida do EOS nesta aplicação.
3. Defina `MIRAGE_EOS_EAC` apenas nos targets desktop que receberam os
   bindings. O modo protegido não executa dentro do Editor. A integração
   de cliente atual é para player Windows; a de servidor dedicado pode
   rodar em Windows ou Linux x64. A configuração do anticheat não deve
   alterar builds Android/Xbox: esses clientes usam o modo aberto.
4. Crie localmente `Assets/StreamingAssets/mirage-eos-client.json`
   **para a build de cliente**. Use somente a credencial de **cliente
   público do jogo**, restrita no portal; o arquivo fica visível no jogo.
   Nunca coloque nele token de usuário, credencial ou segredo do
   servidor. Não publique essa configuração no repositório.

```json
{
  "productId": "ID_DO_PRODUTO",
  "sandboxId": "ID_DO_SANDBOX",
  "deploymentId": "ID_DO_DEPLOYMENT",
  "clientId": "ID_DO_CLIENTE_PUBLICO",
  "clientSecret": "CHAVE_DO_CLIENTE_PUBLICO_RESTRITO"
}
```

Configure o **servidor dedicado** pelo gerenciador de segredos do ambiente.
São exigidos `MIRAGE_EOS_PRODUCT_ID`, `MIRAGE_EOS_SANDBOX_ID`,
`MIRAGE_EOS_DEPLOYMENT_ID`, `MIRAGE_EOS_PLAYER_CLIENT_ID`,
`MIRAGE_EOS_SERVER_CLIENT_ID` e `MIRAGE_EOS_SERVER_CLIENT_SECRET`.
O servidor verifica se a prova de identidade assinada é do cliente
público esperado nesse produto/sandbox/deployment, e então registra aquele
PUID no EAC em modo **ProtectedClient**, sem exceção para plataformas não
protegidas. EOS Device ID não é usado. O **token EOS Connect de identidade**
é diferente do token de acesso à conta Epic; não grave nenhum deles em logs.
Use o transporte TLS protegido com certificado de servidor verificado, não
repasse esse token pela rota casual.

## Distribuição Windows e validação

Use os componentes oficiais do seu produto para gerar os arquivos do
bootstrapper e configurar o executável `CS2Tactical.exe` no pacote EAC.
Inclua o instalador de serviço oficial e o catálogo de integridade gerado
para a build final, conforme a
[lista de validação da Epic](https://dev.epicgames.com/docs/epic-online-services/trust-and-safety/anti-cheat-interfaces/anti-cheat-integration-check-list).
Não renomeie o executável nem gere o catálogo antes de finalizar o pacote.
O launcher inicia `start_protected_game.exe`; o SDK faz o login pela
própria interface da Epic. Não peça senha no launcher.

No Windows distribuído **fora da Epic Games Store**, Account Portal
também exige o serviço de login do EOS em segundo plano. Instale o
[EOS Service Redistributable oficial](https://dev.epicgames.com/docs/epic-online-services/accounts-and-social/crossplay/redistributable-installer?lang=en-US)
e configure a inicialização do EOS da maneira suportada para a distribuição
escolhida. Esse serviço não é o instalador do EAC. Não substitua o
bootstrapper do EAC pelo do EOS, nem presuma que um inicia o outro: valide
a combinação dos dois e a abertura do login/overlay num Windows limpo com
o SDK e a configuração do produto escolhidos. Sem esse teste, o login do
pacote protegido não está validado.

Antes de publicar, teste em dois computadores Windows limpos com contas
Epic de teste no mesmo deployment e um dedicado com TLS:
- Sessão protegida: iniciar pelo bootstrapper, entrar na sala e confirmar
  que nenhum estado de jogo é aceito antes de o servidor validar
  identidade **e** receber `RemoteAuthComplete`.
- Falhas seguras: SDK ausente, boot direto do game, deployment incorreto,
  renúncia de consentimento, desconexão na autenticação e serviço
  indisponível não podem admitir clientes na fila protegida.
- Reconexão: sair e entrar novamente; callbacks do peer antigo não podem
  valer no novo. Uma solicitação de remoção do EAC deve desconectar o
  cliente. Não converta falha técnica em banimento automático.
- Regressão: crossplay aberto e treino offline não iniciam o EOS EAC.
  A distribuição Linux neste âmbito é para **servidor**, não cliente protegido.

A compilação isolada passou para Windows e Linux contra o contrato real de
matchmaking, os bindings oficiais e referências Unity. A variante Android
também passou sem os bindings nem a integração habilitada. Não houve autenticação no portal, empacotamento do
serviço oficial de um produto nem teste real cliente/servidor nesse
ambiente.
