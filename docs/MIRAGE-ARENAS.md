# Expansão de arenas do Mirage

Em **Jogar → 4 novos mapas**, clique em **Próximo** para percorrer as arenas.
Os três mapas de partida existentes e a arena de treino continuam disponíveis.
As novas arenas também ficam disponíveis em **Online → Arenas novas** no Unity
Relay em ambos os modos, entre versões compatíveis.
Veja o [roteiro online](MIRAGE-RELAY-ARENAS.md).

| Arena | Elemento visual | Mecânica |
| --- | --- | --- |
| Astrolábio | Arenito com frisos de cobre e sinalização âmbar/azul | Duas placas mudam a fase do observatório. Uma abre o eixo central; a outra abre as duas laterais. A sinalização avisa antes da troca e há intervalo entre comandos. |
| Doca Nove | Concreto molhado, contêineres e iluminação verde-petróleo | Maré cíclica sobe e fecha os dois acessos do túnel. Se tiver alguém dentro, as comportas não bloqueiam a saída. As docas externas ficam abertas. |
| Prisma | Pilares angulares e luz rosa/azul | A primeira placa arma uma janela de 12 segundos. A segunda alterna a diagonal das divisórias, com intervalo antes de uma nova troca. |
| Estação Horizonte | Trilhos, plataforma e sinalização ferroviária | O vagão alterna entre dois pontos da estação e serve de cobertura móvel. Para se alguém estiver na trajetória e avisa antes de partir. |

Os mapas são gerados sob demanda, com geometria, colisões, pontos de spawn,
dois objetivos, pontos para os bots, malhas decorativas sem colisão e materiais
compartilhados dentro de cada arena. Os mapas inativos não simulam física.

## Roteiro de validação no Editor
1. Abrir o menu e passar por todas as quatro arenas, voltar ao Mirage, depois ao
   treino. Conferir a prévia, nomes, seleção por controle e retorno ao menu.
2. Jogar CT e T, conferir nascimentos, objetivos, navegação dos bots e virada
   de rodada. Medir tempo até cada objetivo e conferir trechos fora de alcance.
3. Trocar as duas fases do Astrolábio em ambos os sentidos. Ficar no vão durante
   a troca e conferir que a porta reabre, sem prender o personagem.
4. Jogar um ciclo completo na Doca Nove com o túnel vazio e outro com alguém
   dentro. Checar áudio/visual do aviso, drenagem e duas rotas secas.
5. No Prisma, totalizar uma ativação antes do prazo e deixar outra expirar.
   Conferir que uma placa mantida pressionada não alterna repetidamente.
6. No Horizonte, observar duas viagens do vagão e cruzar o trilho durante a
   saída. Conferir parada, retomada e ausência de aprisionamento.
7. A partir de um mapa novo, abrir **Online**. Conferir que as quatro arenas também estão disponíveis nos dois modos do Unity Relay.
8. Medir tempo de quadro nos quatro mapas no dispositivo alvo. Compilação
   estática não substitui esse teste, nem valida a composição visual da cena.
