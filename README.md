# Valuzy Sage 50c

Conector separado para consultar o Sage 50c a partir do Valuzy Core e, mais tarde, preparar documentos de venda a partir de ordens aprovadas. Este repositório não altera o Valuzy Core.

**Estado: esqueleto de desenvolvimento.** A consola, o contrato proposto da fila e as consultas com dados fictícios não usam o Sage. O adaptador COM e a preparação real do documento ainda não estão implementados. Nenhuma operação escreve no Sage. Não instalar em produção.

## Arquitetura

App Valuzy → backend na VPS → fila de pedidos → conector Windows C# x86 → API local do Sage. O conector pede trabalho e devolve resultados por HTTPS de saída. Não abrir portas de entrada para o Sage ou SQL. Não colocar credenciais do Sage na aplicação. Restringir o destino HTTPS através da configuração e rede, gerir a chave da fila fora do código, atribuir permissões por empresa e limitar o conteúdo dos pedidos, respostas e registos.

Os controladores de clientes, artigos e vendas estão separados da fila e do adaptador do Sage. A API oficial é local (COM Interop); não disponibiliza este contrato HTTP. Referência: [exemplos oficiais](https://github.com/sage-portugal/50c-API).

## Preparar o ambiente de testes

1. Confirmar com o informático onde corre o motor Sage, edição, versão/build, empresa de testes, acesso ao Windows e condições de utilização da API. Usar dados fictícios.
2. No Windows, abrir `Valuzy.Sage.sln` no Visual Studio com o componente de desenvolvimento .NET Desktop e o targeting pack .NET Framework 4.8. Selecionar `Debug | x86` e compilar. A configuração de base não referencia DLLs do Sage.
3. Executar `Valuzy.Sage.Connector.exe --self-test`. O teste local usa dados fictícios, não acede à rede e confirma as três leituras, a rejeição de outra empresa e o bloqueio de escritas.
4. Para testar o transporte, configurar uma fila **de testes** conforme o contrato abaixo. Ajustar no `.exe.config` local o `QueueBaseUrl` e o `SageCompanyId` fictício. Definir `VALUZY_SAGE_QUEUE_API_KEY` apenas no ambiente protegido da conta/processo Windows do conector. Executar `Valuzy.Sage.Connector.exe --demo`. Não apontar para a fila de produção.
5. Para integrar o Sage, desenvolver `ISageAdapter` com os Interops da instalação validada. Usar `SageInterop.example.props` como guia para um `SageInterop.local.props` ignorado pelo Git; corrigir os nomes e caminhos e usar `EmbedInteropTypes=false`. Não publicar DLLs nem copiar código do exemplo sem confirmar os termos com a Sage/parceiro. O `SageProductCode` no ficheiro é um marcador reservado para o futuro adaptador. Confirmar a inicialização e resolução das dependências COM na instalação, na empresa de testes e no processo STA x86. Só avaliar um serviço Windows depois de testar execução sem sessão interativa.

## Contrato proposto para a fila de testes

- A base configurada termina em `/` e usa HTTPS com certificado válido. O conector envia um token `Bearer` e não segue redirecionamentos.
- `POST jobs/claim` com `{}` → `204` se não houver trabalho, ou `200 application/json` com `jobId`, `leaseToken`, `companyId`, `operation` e os campos da operação. A fila reserva o pedido de forma atómica a um único conector e verifica a empresa autorizada.
- Operações: `customer.read` e `item.read` recebem `code`; `invoice.read` recebe `documentType`, `documentSeries` e `documentNumber`. Os dados fictícios reconhecidos são `CLIENTE-TESTE`, `ARTIGO-TESTE` e `FT/TESTE/1`.
- `POST jobs/complete` com `jobId`, `leaseToken`, `status` e, quando aplicável, `code` e `recordRef` → `204` de aceitação. A fila valida a concessão e deve aceitar confirmações repetidas sem efeitos adicionais. Perante falha HTTP, o protótipo para; verificar o estado antes de reiniciar.
- `sales_document.prepare` está bloqueada. Não a ativar até haver autorização validada no backend, tipo/série e estado de preparação validados no Sage, e reconciliação testada. Usar uma referência imutável por empresa e ordem e registar a identidade do documento Sage. Se houver dúvida após uma tentativa, procurar o documento antes de repetir. Sem confirmação, enviar para revisão humana.

## Limite fiscal

Começar por ler um cliente, um artigo e uma fatura na empresa de testes. Depois, preparar um documento não emitido a partir de uma ordem aprovada e confirmar no Sage que ficou no estado previsto. Não emitir automaticamente, não alterar faturas emitidas e não escrever diretamente na base de dados. Para corrigir um documento emitido, usar o documento retificativo aplicável no Sage (por exemplo, nota de crédito), em coordenação com a equipa financeira.
