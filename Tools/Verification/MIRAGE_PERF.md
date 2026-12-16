# Comparação de frame time em Mirage

Use uma cópia descartável do projeto. Para medir, copie MirageFrameProbe.cs para Assets/Debug e coloque o componente num objeto da cena de teste. Não inclua o componente na cena de release.

No Editor ou Player de desenvolvimento, use Mirage solo com mesma resolução, quantidade de bots, câmera, posição e número de nuvens, idade da fumaça e intervalo da coleta. Aqueça antes de cada rodada e repita três vezes por preset, evitando misturar amostras de Editor e Player. Mantenha a captura dentro do tempo de vida do efeito medido. O JSON fica na pasta de dados do jogo.

Compare P95/P99 de tempo por quadro, P95 de CPU/GPU disponíveis e a mediana de draw calls, sempre entre cenários equivalentes. -1 ou contagem zero indica que a API não forneceu amostras; não significa custo zero. Câmera ausente ou movida invalida comparações de vista fixa. A leitura visual da fumaça, contraste das silhuetas e latência de entrada precisam de testes próprios no computador/celular; a coleta não mede latência ponta a ponta.
