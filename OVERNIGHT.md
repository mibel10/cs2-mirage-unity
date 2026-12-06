# Operação Overnight • CS2 Mirage Unity

- Branch: `overnight/2026-12-06` (base pública `2e6c833`).
- Primeira rodada: preservado o piloto existente; iniciando revisão do ciclo EOS/EAC.
- Ajuste desta rodada: falhas terminais de login, sessão e transporte EAC encerram a conexão protegida sem esperar a expiração geral; mensagem oficial de integridade é exibida quando disponível. O dedicado continua exigindo identidade e `RemoteAuthComplete`; não há fallback silencioso nem banimento por erro técnico.
- Referências: [interfaces oficiais](https://dev.epicgames.com/docs/epic-online-services/trust-and-safety/anti-cheat-interfaces/anti-cheat-interfaces) e [checklist da Epic](https://dev.epicgames.com/docs/epic-online-services/trust-and-safety/anti-cheat-interfaces/anti-cheat-integration-check-list).
- Pendente: teste real em Windows limpo, bootstrapper e instalador do produto, contas de teste e deployment na Epic, servidor dedicado e TLS. Procedimentos detalhados em `docs/EAC-SDK.md`.
- Próxima rodada: validar ciclo login/logout e preparar roteiro de testes de regressão com servidor dedicado.

- Verificação local: 10 testes de empacotamento e suíte de política/TLS. A Unity e o serviço live não foram executados.

- Segunda rodada EAC: perda do login EOS Connect do PUID ativo agora encerra prontamente a sessão, com remoção do listener no teardown. TLS local: conexão bidirecional e rejeição de nome errado passaram.

- Provedor EAC compilado isoladamente para Windows e Linux com os bindings upstream do EOS SDK e referências Unity.

- Empacotamento Windows rejeita configurações EOS ambíguas nos dois JSON e arquivos incompatíveis ou colidentes no Windows. As proteções e credenciais reais não foram alteradas.

- Verificação desta rodada: 12 testes do empacotador aprovados, incluindo duplicação de campos de jogador e colisão de caminhos.

- Bots: visão e verificação de impactos reaproveitam um buffer por bot em vez de alocar e ordenar todos os resultados. Com o buffer cheio, consultam todos os hits para não ignorar a cobertura. Busca do jogador sem alvo espaçada, referências nulas de patrulha toleradas. Compilação isolada dos bots e dependências reais com referências Unity em Windows/Linux. Validar patrulha e oclusão (inclusive buffer cheio) no Play Mode; FPS não medido.

- Empacotamento EAC: valida a forma da configuração pública também na distribuição aberta, recusa uma segunda cópia fora de StreamingAssets, nomes Win32 reservados e tipos comuns de arquivos privados em ambas as pastas de entrada. Não é um scanner de conteúdo: mantenha servidor, configuração secreta e chaves em diretórios separados. Foram aprovados 17 testes Python locais de preparação; o SDK/portal e a instalação real não foram executados nesta rodada.

- EOS Connect: uma renovação de autenticação por vez; se o SDK não retornar em 35 s, fecha a sessão protegida sem rebaixar para a fila aberta. Encerrar/reconectar limpa a renovação e invalida respostas antigas. Compilação isolada Windows/Linux usando bindings reais do EOS SDK 1.20.1.2; o teste com serviço real e expiração acelerada ainda depende do produto no Portal. Referência: [Epic, Refresh Player Authentication](https://dev.epicgames.com/docs/epic-online-services/eos-fundamentals/connect-interface/connect-guide/refresh-player-authentication?lang=en-US).

- Áudio de posição: fontes são criadas sob demanda e reaproveitadas, com limite por instância (16). Sons de objetivo ganham prioridade quando há muita concorrência; fontes param ao desativar e clipes gerados são liberados no descarte. Mantive os clipes existentes. C# de referência em Windows/Linux e variante Android; ainda falta medir alocações no Profiler e ouvir a mixagem com vários jogadores.

- Empacotamento EAC: a leitura das duas configurações agora tem limite real de 16 KiB, valida UTF-8 e recusa aninhamento excessivo e números não finitos. O diagnóstico não imprime conteúdo do arquivo. Os 20 testes Python passaram, incluindo BOM UTF-8 no limite e ausência de distribuição parcial quando a configuração é rejeitada. Não executa o EAC nativo nem substitui a validação no Portal.

- Configurações do Mirage: índices inválidos de cor e controles não quebram o menu; tamanho, espessura e espaçamento da mira são saneados ao carregar e alterar. A primeira execução móvel limita a 60 FPS (alvo, não medição); preferências já válidas e padrão desktop de 240 foram preservados. Alterações de HUD/controles não voltam a procurar todas as luzes e probes na cena. Arquivo compilado com referências Unity Windows/Linux/Android; 5 verificações de lógica em cada cenário desktop/móvel com dublês, sem teste de cena.

- Empacotamento Windows: verifica junções, links e outros pontos de redirecionamento antes de entrar nas pastas da build e do pacote EOS. Arquivos obrigatórios também precisam ser arquivos comuns. Regressão com atributo Windows simulado verifica que a pasta redirecionada nem chega a ser percorrida; todos os 21 testes locais passaram. Monte a distribuição a partir de entradas limpas e estáveis; execução nativa EAC segue pendente.
