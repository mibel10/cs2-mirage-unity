# Expansão do Mirage: escopo e validação

Este é o escopo do primeiro lote. Veja [o lote online posterior](MIRAGE-RELAY-ARENAS.md) para o que mudou depois.

## Jogabilidade
- **3, 4, 5, 6, 9:** caminhada silenciosa, transição segura de agachamento, salto menos dependente de FPS, ajuste aéreo e desaceleração por dano com piso de mobilidade.
- **11, 13, 14, 15, 16, 17, 18:** estado do primeiro tiro, recuperação por cadência, recuo visual do equipamento, precisão dependente do movimento, recarga que só confirma a troca na etapa certa, cancelamento sem duplicação e tempos de saque por classe.
- **21, 22, 23, 24, 27:** utilitários com três intensidades, passo fixo, fumaça volumétrica com aberturas transitórias, e contorno de fogo coerente com as áreas afetadas. Local e treino: o efeito online antigo não era sincronizado. Replicação autoritativa ainda fica pendente.
- **32, 39:** tempos de compra e congelamento por modo. Reembolso local da última compra elegível, intacta e ainda dentro da janela; não é reembolso online.
- **51, 52, 53, 56:** passos por material, atenuação e reverberação por ambiente, prioridade de vozes/efeitos e sons de saque, troca, queda e encaixe.
- **81, 82, 83:** visibilidade e audição dos bots, reações por dificuldade e movimentação por objetivo/rotas distintas.

## Interface e multiplayer
- **20, 61, 62, 64, 65, 66, 69, 92, 99:** resumo de dano com o que o protocolo consegue confirmar, miras e prévia editáveis, inventário de utilitários, indicadores configuráveis de equipe, placar com telemetria local disponível, compra em categorias, tempo de quadro e tela de preparação com nome do mapa.
- **71, 72, 73, 75, 76, 78:** separação de aberto/EAC; contagem cancelável ao entrar por convite; RTT/perda de sondas e região quando medidos; tentativa de reconexão aberta com estado que o protocolo já transporta; mensagens específicas; voz de equipe opcional com V e mudo pelo F8.
- O fluxo de convite não substitui um matchmaking classificado. Não há região/ping inventados por sala, reingresso automático protegido ou restauração dedicada de inventário/vida. Dano causado online não possui confirmação autoritativa no resumo existente.

## Quatro mapas
Veja [as arenas e o roteiro de playtest](MIRAGE-ARENAS.md). Os quatro mapas são selecionáveis no modo local, não no Relay. O Mirage original permanece disponível.

## O que foi conferido
- Compilação C# fora do Editor com referências Unity 6, Netcode 1.12 e flags de UGS/Vivox, para os perfis Windows, Linux e Android. Não foi uma build Unity/IL2CPP nem uma build EAC com SDK.
- Teste de telemetria executado: RTT, rejeição de resposta duplicada, janela de perda e reset.
- Checagens numéricas isoladas para salto, munição e quique.
- Pendente: playtest dos quatro mapas, aparência do shader de fumaça, aferição de FPS, voz/Relay reais e partida protegida em dois PCs.
