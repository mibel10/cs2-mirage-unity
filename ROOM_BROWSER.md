# Salas personalizadas na internet

No modo **Aberto**, vá em **Online → Salas personalizadas**. Crie uma sala com nome e mapa ou escolha uma sala pública, confira mapa/vagas e confirme **Entrar**. Para uma sala que não deve ser listada, altere a visibilidade para **Só por convite** e compartilhe o código `AB-XXXXXX` normalmente. O catálogo lista salas públicas ativas e compatíveis da mesma versão; ele tem paginação. A aba não aparece no modo EAC. Salas EAC continuam no fluxo separado de código e validação do jogo.

Unity Lobby é o catálogo, não um segundo transporte: os jogadores continuam no Unity Relay DTLS atual. A lista pública nunca contém o código Relay; só quem obtém uma vaga no Lobby consegue o código pela listagem. Um código AB que o anfitrião compartilha deliberadamente também funciona pelo caminho direto; não é senha. Este lote não oferece senha de sala, servidor dedicado nem migração de anfitrião.

O projeto já referencia Multiplayer Services, Relay e Authentication. No painel Unity, confirme que o mesmo projeto/ambiente da build tem **Authentication anônima, Lobby e Relay** disponíveis. Habilite os serviços antes de testar; não coloque tokens ou credenciais no cliente. Altere a versão do jogo quando publicar uma alteração de rede incompatível. Use duas contas em duas redes distintas e confira:

1. A cria sala pública. B abre/atualiza o catálogo, seleciona e entra. Ambos carregam o mapa escolhido.
2. A sai. B é desconectado pelo Relay; a sala deixa de aparecer após limpeza/expiração do Lobby.
3. A cria sala só por convite. Não aparece no catálogo; B consegue pelo código AB.
4. Cancele enquanto cria/entra, feche a guia com uma consulta pendente e simule internet indisponível. Não deve conectar sozinho nem reutilizar resultado antigo.
5. A abra a build com EAC e confirme que as salas abertas não aparecem e não são aceitas como protegidas.

Referências: [Critical Ops — telas e opções de sala](https://criticalopsgame.com/news/patch-1-4-0-notes/), [Unity Lobby — catálogo](https://docs.unity.com/en-us/lobby), [Unity Lobby — heartbeat](https://docs.unity.com/en-us/lobby/heartbeat-a-lobby) e [Unity Lobby — Relay](https://docs.unity.com/en-us/mps-sdk/networking/relay-integration).
