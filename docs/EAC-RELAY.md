# Mirage: sala Peer-to-Peer protegida via Unity Relay (piloto 1v1)

O jogador hospeda e compartilha um código do Unity Relay. Esse modo não usa
endereço de servidor dedicado nem credencial TrustedServer. Não é uma fila
ranqueada ou uma arquitetura em que o host não pode manipular a partida.
O modo aberto e o treino continuam separados.

## Preparar uma build local
1. Na Unity, conecte o projeto ao projeto UGS que tem Authentication e Relay
   habilitados. A build Windows x64 precisa do SDK EOS oficial, dos símbolos
   Relay/Transport existentes e de `MIRAGE_EOS_EAC`. Vincule o cliente
   `GameClient` (User Required) ao Epic Account Services no deployment de teste.
2. Use apenas a configuração pública desse cliente em
   `Assets/StreamingAssets/mirage-eos-client.json`; veja o esquema em [EAC-SDK.md](EAC-SDK.md).
   A credencial de servidor não é usada. Não envie configurações privadas ao Git.
3. Monte a distribuição com o `dist` Windows oficial em [Tools/Eac](../Tools/Eac).
   Para o módulo de teste, use `--test-module-config` e uma saída `-eac-test`.
   Fora da Epic Games Store, prepare também o redistribuível de login EOS conforme o guia.
4. Nos PCs de teste, abra PowerShell como administrador e execute
   `Install-MirageEac.ps1` a partir do pacote montado. Use somente os arquivos
   oficiais do seu produto. Abra o launcher e selecione **Jogar protegido (EAC)**.

## Validar antes de mesclar ou distribuir
Em dois PCs Windows, entre com duas contas de teste Epic distintas. O anfitrião
cria uma sala pelo menu Online; o convidado cola o código e entra. Aguarde
a confirmação nas duas máquinas e confira movimento, dano, placar e rounds.
Verifique que abrir sem o bootstrapper não dá acesso protegido; teste também
login cancelado, saída de um jogador, timeout e novo código para reconectar.
A alocação protegida aceita só um convidado. Operações de jogo não devem ser
processadas antes da confirmação local do SDK. Não envie o arquivo .eac de teste.
