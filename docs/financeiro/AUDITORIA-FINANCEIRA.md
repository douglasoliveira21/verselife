# LifeVerse Financial Core: auditoria inicial e plano

Feita em 10/12/2026, lendo o código da `main` (commit `a73de32`). Esta é a **etapa 2 do projeto (auditoria obrigatória)**. Nada no código foi mudado.

O documento tem 7 partes:
1. como o dinheiro funciona hoje;
2. as vulnerabilidades encontradas, por gravidade;
3. o que precisa ser isolado e migrado;
4. as funções do painel que precisam ser preservadas;
5. o plano de migração em fases;
6. as decisões que dependem do dono;
7. os riscos que continuam.

---

## 1. Arquitetura financeira atual

### 1.1 Onde fica o dinheiro

Tudo está **dentro da API principal** (`backend/`), no **mesmo PostgreSQL** do resto do jogo, com a **mesma conexão e o mesmo usuário de banco**.

| Tabela | Esquema | Para que serve |
|---|---|---|
| `wallets` | `economy` | **O saldo de verdade.** `AvailableCoins` (inteiro `long`), `IsBlocked`, `DailyTransferLimit`. `AvailableCoins` é token de concorrência. |
| `accounts` | `economy` | Contas contábeis: `user`, `treasury`, `land_escrow`, holds e cofres de grupo. A coluna `Balance` **nunca é atualizada**. |
| `transactions` | `economy` | Uma linha por operação: tipo, valor, quem iniciou, contraparte, metadados. A chave de idempotência é única. |
| `ledger_entries` | `economy` | Débitos e créditos por conta. **Só uma parte das operações escreve aqui** (seção 2). |
| `payment_holds` | `economy` | Dinheiro separado durante a compra de terreno ou ilha (pagamento em duas fases). |
| `coin_orders` | `economy` | Pedidos de compra de VerseCoin com dinheiro real. |
| `script_payout_authorizations` | `economy` | Permissão do dono para um script pagar pessoas. |
| `rental_plans`, `rentals` | `economy` | Planos e aluguéis de hospedagem de ilha. |
| `products`, `orders`, `world_stores` | `marketplace` | Mercado, pedidos e lojas no mundo. |
| `group_treasuries`, `group_ledger` | `social` | Cofre de cada grupo, com saldo próprio (token de concorrência) e extrato. |
| `parcel_transactions` | `land` | Histórico financeiro dos terrenos, ligado à transação do ledger. |
| `admin_audits` | `admin` | Registro das ações de administradores. |

O que está certo hoje:
- Valores são **inteiros** (`long`), nunca `float` ou `double`.
- O gasto em dobro é barrado por **concorrência otimista**:
  - dois débitos simultâneos da mesma carteira não passam os dois;
  - o perdedor recebe `try_again` e nada fica gravado (`EconomyConcurrency.cs`).
- Toda operação de saldo tem uma **chave de idempotência única**.
- Nada credita moedas por informação do cliente Unity.

### 1.2 Todos os caminhos que mudam saldo

Encontrados pela busca de toda escrita em `AvailableCoins`, `LedgerEntries` e `LedgerTransactions`:

| # | Operação | Arquivo | Quem chama | Escreve lançamentos (débito e crédito)? |
|---|---|---|---|---|
| 1 | Transferência entre jogadores | `Modules/Economy/EconomyEndpoints.cs` `TransferAsync` | Jogo e painel (`POST /economy/transfer`) | **Não** |
| 2 | Compra no mercado, também como presente | `EconomyEndpoints.cs` `PurchaseAsync` | Jogo e busca | Sim (comprador, vendedor, taxa) |
| 3 | Compra de objeto no mundo | `Modules/Worlds/BuildOperations.Sales.cs` | Ilha | Sim |
| 4 | Compra de VerseCoin (webhook) | `Modules/Economy/CoinPurchases.cs` `ApplyAsync` | Provedor de pagamento | **Não** |
| 5 | Estorno de VerseCoin | `CoinPurchases.cs` | Provedor de pagamento | **Não** |
| 6 | Ajuste administrativo (crédito ou débito) | `Modules/Economy/EconomyAdmin.cs` `AdjustAsync` | Painel | **Não** |
| 7 | Pagamento a objeto por script | `Modules/Scripting/ScriptPayments.cs` | **Servidor de ilha** | **Não** |
| 8 | Pagamento feito por script (payout) | `Modules/Scripting/ScriptPayouts.cs` | **Servidor de ilha** | **Não** |
| 9 | Compra, venda e aluguel de terreno, depósitos | `Modules/Land/LandCommerce.cs` + `PaymentHolds.cs` | Jogo | Sim |
| 10 | Compra, venda e aluguel de ilha, depósitos | `Modules/Land/IslandCommerce.cs` | Jogo | Sim |
| 11 | Hospedagem de ilha (plano) | `Modules/Land/IslandHosting.cs` | Jogo | Sim |
| 12 | Cofre do grupo: doar, retirar, taxa de entrada, venda do grupo | `Modules/Groups/GroupService.Economy.cs`, `GroupService.cs` | Jogo | Sim |

### 1.3 Quem tem acesso ao dinheiro

- **Jogador:** só pela API, com o token da sessão (JWT). A API sempre lê o preço e o saldo do banco.
- **Servidores de ilha:**
  - todos usam **a mesma chave de serviço** (`IslandServer:SharedKey`, cabeçalho `X-LifeVerse-Service-Key`);
  - eles **dizem qual ilha são** pelo id na URL;
  - para pagamentos de script, **dizem quem pagou** (`PayerUserId`).
- **Scripts Lua:** não tocam no banco. Pedem ao servidor da ilha, que pede à API.
- **Painel web:** chama a API.
- **Administradores:**
  - são os ids da variável `LIFEVERSE_ADMIN_USER_IDS`;
  - passam **um único código MFA fixo** (`LIFEVERSE_ADMIN_MFA_TOKEN`), igual para todos.

### 1.4 Dependências entre as áreas

Estas operações hoje gravam dinheiro **e** outra coisa **na mesma transação do banco**. É o ponto mais difícil de separar:

- **Mercado:** o pagamento e a entrega do item no inventário, com os direitos do item.
- **Terreno e ilha:** o pagamento e a troca de dono, mais os objetos que vão junto.
- **Grupo:** a taxa e a entrada do membro; a retirada e o extrato do grupo.
- **Objeto à venda:** o pagamento e a cópia do objeto para o inventário.
- **Avisos:** `PropertyNotices` grava o aviso "pagamento recebido" junto com o dinheiro.

Separar o banco financeiro quebra essa garantia "tudo ou nada". O plano da seção 5 resolve isso com **reserva, confirmação e liberação**, o mesmo modelo que já existe em `PaymentHolds` para terrenos.

---

## 2. Vulnerabilidades encontradas

Gravidade: **crítica** (pode criar ou tirar dinheiro de quem não deveria), **alta**, **média** e **baixa**.

### Críticas

**V1. Uma única chave de serviço para todas as ilhas, e a ilha diz quem pagou.**
- **Onde:** `ScriptPayments.cs` e `ScriptPayouts.cs`, que usam `HasValidServiceKey`.
- **O problema:** quem tem a chave pode dizer que é qualquer ilha que esteja rodando e mandar tirar até 100.000 VC$ por pedido da carteira de **qualquer jogador**, para o dono de qualquer objeto daquela ilha. A API confia na ilha quando ela diz que "o jogador confirmou".
- **De onde a chave pode vazar:** está no Easypanel, no supervisor e em cada contêiner de ilha.

**V2. O ajuste administrativo cria moedas sem controle.**
- **Onde:** `EconomyAdmin.AdjustAsync`.
- **O problema:**
  - qualquer administrador da lista, com o código MFA comum, credita até 1 trilhão de VC$ a qualquer conta;
  - não há segunda aprovação nem limite por administrador;
  - não há conta de emissão: a moeda "aparece" na carteira.
- Isso é **emissão por simples alteração de saldo**, que o projeto proíbe.

**V3. O MFA do painel é um segredo fixo e comum a todos.**
- **Onde:** `AdminEndpoints.Admin`.
- **O problema:**
  - não é um código que muda (TOTP), nem é pessoal;
  - quem souber o código e entrar numa conta da lista tem **todos** os poderes;
  - não existe separação entre operador financeiro, auditor, responsável por pagamentos e administrador de segurança.

### Altas

**V4. O livro contábil está incompleto.**
- **O problema:** transferências, compras e estornos de VerseCoin, ajustes administrativos e pagamentos de scripts gravam só a linha em `transactions`, **sem débito e crédito**.
- **Por isso, hoje não dá para:**
  - provar que débitos e créditos fecham;
  - conciliar o saldo das carteiras com os lançamentos;
  - saber o total emitido de forma contábil. O painel soma os tipos `coin_purchase` e `admin_adjustment`, e isso não pega moedas criadas por fora.

**V5. Nada no banco impede alterar ou apagar lançamentos.**
- **O problema:**
  - não há trigger, permissão ou regra que bloqueie `UPDATE` ou `DELETE` em `transactions` e `ledger_entries`;
  - a chave estrangeira `ledger_entries → transactions` é **em cascata**: apagar uma transação apaga os lançamentos dela;
  - o usuário de banco da API é dono das tabelas.

**V6. Nada no banco impede saldo negativo.**
- **O problema:** a regra `saldo >= 0` só existe no código C#. Não há `CHECK` na coluna. Um erro em qualquer um dos 12 caminhos, ou um SQL manual, deixa saldo negativo sem nenhum alarme.

**V7. O banco financeiro é o mesmo de tudo.**
- **O problema:** uma falha em qualquer módulo dá acesso de escrita às carteiras. Isso vale para uma injeção, um bug ou um vazamento da string de conexão da API, de qualquer área: inventário, upload, social e outras. Não há credencial separada para o dinheiro.

**V8. A auditoria do administrador é pobre.**
- **O que `admin_audits` não guarda:**
  - o IP;
  - o valor;
  - o motivo: fica só nos metadados da transação, e não aparece no bloqueio de carteira;
  - o resultado;
  - a aprovação.
- **E ela não é protegida:** pode ser apagada pelo mesmo usuário de banco.

### Médias

- **V9. Sem conciliação automática nem alerta.**
  - A lista de "carteiras suspeitas" existe, mas só olha transferências das últimas 24 horas e só aparece quando alguém abre a página.
  - Nada avisa sobre emissão anormal, divergência ou repetição de pedidos.
- **V10. Estorno com saldo já gasto.**
  - A carteira é bloqueada (`chargeback_review`), mas a diferença não vira dívida registrada. Ela fica só no texto `Reason`.
- **V11. Usuário apagado de verdade apaga a carteira.**
  - `wallets` e `accounts` estão em **cascata** a partir de `users`.
  - Hoje os usuários são apagados só logicamente (`DeletedAt`), mas um `DELETE` físico levaria o saldo junto.
- **V12. Taxa de entrada de grupo sem idempotência real.**
  - A chave tem um `Guid` aleatório (`join:{me}:{Guid.NewGuid()}`).
  - Hoje ela é protegida porque um membro não entra duas vezes, mas não pela chave.
- **V13. Os limites de transferência valem só para `user_transfer`.**
  - Presentes do mercado, pagamentos a objetos e doações ao cofre de grupo não somam no limite diário.
  - Por esses caminhos dá para mover valores grandes sem o limite pegar.

### Baixas

- **V14.** O webhook do provedor de teste usa HMAC com um segredo fixo. Está certo para teste, mas cada provedor real tem seu próprio jeito de assinar, e isso ainda não existe.
- **V15.** A conta `treasury` pode ter duplicatas (`EnsureAccount` usa a mais antiga). Funciona, mas suja a contabilidade.
- **V16.** Não há procedimento escrito nem testado de backup e restauração do banco.

**Não encontrei:**
- SQL montado com texto do usuário: tudo passa pelo EF Core com parâmetros;
- uso de `float` ou `double` em dinheiro;
- crédito de moeda vindo do cliente Unity.

---

## 3. O que precisa ser isolado e migrado

### 3.1 Vai para o Financial Core (banco financeiro exclusivo)

| Hoje | No Financial Core |
|---|---|
| `economy.wallets` | `wallets` (saldo **projetado**, recalculável pelos lançamentos) |
| `economy.accounts` | `ledger_accounts` (contas de usuário, grupo, plataforma, emissão, destruição, holds, escrow) |
| `economy.transactions` | `ledger_transactions` (imutável) |
| `economy.ledger_entries` | `ledger_entries` (imutável, com débitos e créditos fechando por transação) |
| `economy.payment_holds` | `financial_holds` |
| `economy.coin_orders` | `payment_orders` |
| (não existe) | `payment_webhooks` (todo evento recebido, mesmo repetido ou inválido) |
| (chaves espalhadas) | `idempotency_keys` (chave, origem, resultado guardado) |
| configuração + `DailyTransferLimit` | `financial_limits` (com histórico) |
| parte de `admin.admin_audits` | `financial_audit_logs` (só inserção) |
| (não existe) | `currency_issuance`, `currency_burns` |
| `social.group_treasuries` (o saldo) | conta `group` no ledger. O extrato do grupo (`group_ledger`) continua na API, ligado à transação. |
| `economy.script_payout_authorizations` | fica no Core, porque é uma permissão de gasto |

### 3.2 Continua na API principal

- Produtos, pedidos e lojas do mercado: o **preço** é lido pelo Core da API e conferido por ela, e o pedido guarda o id da transação.
- Planos de aluguel, contratos e terrenos: o Core só recebe "reserve X da pessoa Y para o contrato Z".
- O extrato do grupo, o histórico dos terrenos e os avisos: guardam o id da transação do Core.

### 3.3 APIs que mudam

Todos os 12 caminhos da tabela 1.2 deixam de escrever `AvailableCoins`. Em vez disso:
- **Operação só de dinheiro** (transferência, pagamento de script, ajuste, compra de VerseCoin): chamam o Core.
- **Operação com outra coisa junto** (mercado, terreno, ilha, grupo, objeto):
  1. **reservam** no Core;
  2. fazem a parte delas na API;
  3. **confirmam** ou **liberam** a reserva.

As **rotas públicas** (`/api/v1/economy/*`, `/api/v1/admin/economy/*`) e as **respostas** continuam iguais. O jogo e o painel não mudam.

---

## 4. Funções do painel que precisam ser preservadas

Levantado de `web/panel/public/js/admin/economy.js`, `dashboard.js`, `views/wallet.js` e das rotas da API.

| O que o painel faz hoje | Rota | Fica |
|---|---|---|
| Resumo da economia: moedas nas carteiras, carteiras, bloqueadas, vendido, estornado, ajustes, transações e volume de 24 horas, pedidos pendentes e em revisão, receita | `GET /admin/economy/summary` | Sim, mais circulação contábil, emissões e destruições |
| Carteiras para olhar (suspeitas) | `GET /admin/economy/suspicious` | Sim, mais alertas novos |
| Ver uma carteira: saldo, bloqueio, limite, últimas 50 movimentações | `GET /admin/economy/wallets/{id}` | Sim |
| Bloquear e desbloquear com motivo | `POST /admin/economy/wallets/{id}/block` | Sim |
| Limite diário por pessoa, com motivo | `POST /admin/economy/wallets/{id}/limit` | Sim, com histórico |
| Ajuste (crédito ou débito) com motivo e chave | `POST /admin/economy/wallets/{id}/adjust` | Sim, como **lançamento de emissão ou destruição**, com aprovação acima de um valor |
| Busca de usuários para a economia | `GET /admin/users` | Sim |
| Números gerais | `GET /admin/panel/overview` | Sim |
| Carteira do jogador no painel: resumo, extrato, recibo | `GET /economy/wallet/summary`, `/wallet/transactions`, `/wallet/transactions/{id}` | Sim |
| Registros do administrador | `GET /admin/audit` | Sim, mais IP, valor, motivo e resultado |

**Ainda não existem no painel e o projeto pede:**
- relatórios de emissões, destruições, estornos e compras;
- histórico de limites;
- fila de aprovações;
- papéis financeiros separados.

Eles entram como **telas novas**, sem tirar nenhuma das atuais.

---

## 5. Plano de migração em fases

Cada fase termina com testes rodados e um relatório, e sem perder nenhuma função. As fases 1 a 3 melhoram a segurança **já no sistema atual**, sem precisar de servidor novo, e preparam os dados para a mudança.

**Fase 1. Livro completo no sistema atual.** Feita em 10/12/2026: ver [FASE-1.md](FASE-1.md).
- Os 6 caminhos sem lançamento (1, 4, 5, 6, 7, 8) passam a gravar débito e crédito.
- Entram as contas `issuance` (emissão) e `burn` (destruição):
  - uma compra de VerseCoin vira emissão para a carteira;
  - um estorno vira destruição;
  - um ajuste vira emissão ou destruição com motivo.
- Entra uma **conciliação**, que compara o saldo de cada carteira com a soma dos lançamentos e mostra no painel o que diverge.
- Para o histórico antigo sem lançamentos, uma migração cria **lançamentos de abertura**, marcados como tal, para que cada carteira feche. Nenhuma linha antiga é alterada.

**Fase 2. Proteções no banco.** Feita em 10/12/2026: ver [FASE-2.md](FASE-2.md).
- Migração com:
  - `CHECK (AvailableCoins >= 0)`;
  - triggers que barram `UPDATE` e `DELETE` em `transactions`, `ledger_entries` e na auditoria;
  - troca da cascata por `RESTRICT`;
  - verificação de que cada transação fecha (débitos = créditos).
- Uma conta de banco **só para a API, sem ser dona das tabelas**. O dono aplica as migrações com outra conta.

**Fase 3. Administração segura.** Feita em 10/12/2026: ver [FASE-3.md](FASE-3.md).
- MFA **por pessoa** (TOTP), no lugar do código comum.
- Papéis separados, com permissões por operação: administrador geral, operador financeiro, auditor financeiro, responsável por pagamentos e administrador de segurança.
- Aprovação de **uma segunda pessoa** para emissão, destruição e ajustes acima de um valor.
- Limite de ajuste por administrador.
- Auditoria com IP, valor, motivo, resultado e aprovação.
- Alertas.

**Fase 4. Ilhas sem poder sobre o dinheiro alheio.** Feita em 10/12/2026: ver [FASE-4.md](FASE-4.md). Só vale por completo depois dos passos 4 e 5 de lá.
- Cada servidor de ilha recebe uma **credencial própria e de curta duração**, ligada ao id dele.
- Um pagamento de script passa a exigir um **comprovante assinado pelo jogo do jogador**:
  - o jogador confirma no próprio jogo;
  - o jogo pede à API um token de uso único, com valor, objeto e validade de 60 s;
  - a ilha apenas repassa esse token.
- Assim uma ilha comprometida não consegue gastar o dinheiro de ninguém.

**Fase 5. O serviço LifeVerse Financial Core.** Feita em 10/12/2026, num contêiner separado no mesmo servidor: ver [FASE-5.md](FASE-5.md). O serviço e o gateway estão prontos e testados; os caminhos do dinheiro passam para ele na Fase 7, e pedidos e webhooks ficam para a Fase 8.
- Projeto novo em ASP.NET Core (`financial-core/`), com PostgreSQL próprio e:
  - Gateway na API;
  - reserva, confirmação e liberação;
  - idempotência;
  - limites;
  - emissão e destruição;
  - webhooks;
  - mTLS entre a API e o Core;
  - Redis só para limites de frequência.
- Todo o código da fase 1 é **mudado de lugar**, não reescrito do zero.

**Fase 6. Infraestrutura isolada.**
- VPS exclusiva, rede privada (WireGuard entre o servidor atual e a VPS do Core) e firewall que bloqueia tudo por padrão.
- PostgreSQL sem porta pública.
- Segredos fora do código, com rotação.
- Backup criptografado fora da VPS, com recuperação para um ponto no tempo (WAL) e **teste de restauração**.
- Monitoramento próprio.

**Fase 7. Migração dos dados e corte.** Dividida em duas por decisão do dono (10/12/2026). **7a, o espelho,** está feita: o livro da API é copiado para o Core e os dois são comparados, com a API ainda dona do dinheiro; ver [FASE-7A.md](FASE-7A.md). **7b** passa cada caminho para o Core, um por vez: a transferência entre jogadores está pronta e testada, desligada até o dono ligar; ver [FASE-7B.md](FASE-7B.md). O plano original abaixo continua valendo para o corte final.
1. Backup integral.
2. A economia entra em **modo somente leitura** por alguns minutos.
3. Cópia para o banco novo.
4. **Comparação**: cada saldo, cada transação e o total em circulação, que precisam bater a zero.
5. A API passa a usar o Core.
6. Testes no ar.
7. Abertura.
- **Volta atrás:** a API pode voltar a usar o banco antigo, que não foi apagado, enquanto nada for gravado no novo. Depois disso, só para a frente com correções.
- As tabelas antigas ficam **apenas para leitura** por um período combinado antes de serem arquivadas.

**Fase 8. Pagamentos reais.**
- Mercado Pago e/ou Asaas com:
  - assinatura de webhook de cada um;
  - pedidos pendentes;
  - estornos e contestações;
  - conciliação diária com o relatório do provedor.
- Nenhum dado de cartão passa pelo LifeVerse: o checkout é do provedor.

**Ponto de partida dos testes**, rodado em 10/12/2026: os 103 testes atuais da economia, compras de VerseCoin, holds, pagamentos de script e cofre de grupo deram **98 aprovados, 0 falhas e 5 ignorados**. Os ignorados são os que precisam do PostgreSQL local ligado.

**Testes de cada fase:** os 16 itens da seção 14 do projeto, mais um **teste de regressão** com todas as rotas e respostas do painel e do jogo antes e depois.

---

## 6. Decisões que dependem do dono

1. **Servidor:** contratar uma VPS separada para o Financial Core e o banco dele (custo mensal), ou começar num contêiner separado no mesmo servidor e mudar depois. As fases 1 a 4 não dependem disso.
2. **Provedor de pagamento:** Mercado Pago, Asaas ou os dois. Para a fase 8 é preciso a conta e as chaves de teste do provedor.
3. **Quem é quem na administração:** quais pessoas ficam com cada papel. Com uma pessoa só, a "segunda aprovação" não tem como funcionar, e é preciso decidir o que fazer.
4. **Valores:**
   - a partir de quanto um ajuste precisa de segunda aprovação;
   - o limite diário de emissão;
   - o limite por administrador.
5. **Migrações no banco de produção:** como sempre, eu preparo o SQL e você aplica. As fases 1, 2 e 3 têm migrações.

---

## 7. Riscos que continuam

Nenhuma arquitetura é inviolável. Depois de tudo pronto, continuam:
- **Conta de administrador comprometida, com o MFA dela.** Diminui com a segunda aprovação, os limites e os alertas, mas não some.
- **Bug na lógica do próprio Core.** Diminui com testes, conciliação diária e a imutabilidade dos lançamentos, que permitem corrigir sem apagar.
- **Provedor de pagamento:** fraude de cartão e contestação depois que as moedas foram gastas.
- **Acesso físico ou do provedor à VPS.** Diminui com disco criptografado e backups fora dela.
- **Um único dono com todos os acessos de infraestrutura.** É um risco de pessoa, não de código.
