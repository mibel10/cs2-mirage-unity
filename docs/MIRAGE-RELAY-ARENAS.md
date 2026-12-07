# Mirage: salas abertas e protegidas no Unity Relay

## Convites
- Salas abertas usam **AB-XXXXXX**, no Unity Relay com DTLS. Os convites antigos
  não são aceitos. Crie uma sala nova e compartilhe o código novo.
- As salas EAC mantêm o código de seis caracteres, usam um canal separado e
  exigem a validação oficial da Epic. Entrar no Relay não prova proteção.
- O antigo transporte externo do modo aberto foi removido. Use a mesma
  versão em ambos os PCs para aproveitar todas as funções novas.

## O que entrou
- Em **Online → Arenas novas**, uma sala Unity Relay pode iniciar Astrolábio,
  Doca Nove, Prisma ou Estação Horizonte. O anfitrião move portas, maré e
  vagão; o cliente interpola estados limitados enviados por ele. As placas
  usam o estado do jogador que o anfitrião já recebeu, não pedidos avulsos.
- Os recursos novos negociam compatibilidade após a autenticação Relay/EAC.
  Mapas novos exigem a versão compatível dos dois lados. Essa negociação
  não é uma prova de proteção, nem substitui a validação oficial.
- Granadas nas salas Unity Relay usam uma cota por rodada de fumaça, flash, HE
  e incendiário. O host valida fase, estoque, posição e cadência; ele
  comunica trajetória, detonação e dano de utilitário. A trajetória exibida
  no cliente é apenas visual. O flash usa a posição confirmada, com efeito
  visual local conforme a câmera.
- **Partida rápida** não publica salas abertas com código manual. Só as
  salas criadas pela partida rápida entram no diretório do Unity, que busca
  no mesmo modo (aberto ou EAC), reserva uma vaga e inicia a rota normal.
  Não é matchmaking classificado nem provisiona servidores dedicados.
- Uma queda comum no Relay protegido reserva o lugar por até 50 segundos.
  As contas originais precisam passar por nova validação do EAC e o cliente
  aguarda a confirmação da rodada do anfitrião antes de retomar. O relógio
  da rodada e o objetivo ficam pausados no anfitrião durante a reserva.
- O resumo de dano soma a vida de fato removida **no próprio anfitrião** por
  um convidado, confirmada pelo host de volta a quem causou o dano. Não
  extrapola esse número para alvos que o anfitrião não controla.

## Limites restantes
- O relógio, objetivo, vaga, equipe e placar da rodada podem ser recuperados.
  O host ainda não tem uma carteira ou um inventário autoritativos para
  todo convidado, nem mantém toda a vida remota. Esses dados não são
  restaurados por afirmação do cliente. Reembolso online só para a compra
  do anfitrião. O dano causado em alvos remotos ainda não é confirmado.
- Rejeição por integridade ou autenticação não dispara uma reconexão
  automática ou abre a sala em modo desprotegido.

## Teste integrado pendente
Com ambas as máquinas na mesma build Windows, duas contas Epic autorizadas,
EAC instalado e o projeto Unity Services vinculado:
1. Testar salas por código e partida rápida, inclusive a separação aberto/EAC.
2. Em cada arena nova, observar o mesmo estado de placas, comportas e vagão
   dos dois lados durante uma rodada, pausa e reinício.
3. Arremessar cada utilitário de ambos os PCs; conferir estoque, detonação,
   dano em cobertura e resumo quando o convidado acerta o anfitrião.
4. Interromper brevemente a rede do convidado; conferir a reserva, o relógio
   do host, a revalidação e a retomada da rodada. Testar também expiração da
   reserva e encerramento da sala, sem misturar contas.
5. Confirmar voz Vivox, visual dos mapas, shader da fumaça e FPS na build.
