# Fase 5: o serviço LifeVerse Financial Core

Feita em 10/12/2026. Por decisão do dono, roda num **contêiner separado no mesmo servidor**. A mudança para uma VPS própria fica para a Fase 6.

**Resumo.** O Core existe, está testado e pode ser implantado, mas **o dinheiro dos jogadores ainda não passa por ele**:
- a API continua usando o próprio banco para todas as movimentações;
- a troca acontece na Fase 7, depois de copiar e comparar os saldos;
- assim, implantar o Core agora não muda nada para quem joga.

## O que foi feito

### O serviço (`financial-core/`)
- Um projeto ASP.NET Core próprio, com **banco PostgreSQL só dele** (esquema `fin`). Não divide banco, conexão nem usuário com a API.

**Livro contábil de partidas dobradas:**
- **Contas** (`accounts`), uma por tipo e dono:
  - pessoa (`user`), grupo (`group`), garantia (`escrow`);
  - taxas da plataforma (`treasury`), reservas (`hold`);
  - emissão (`issuance`), destruição (`burn`), abertura (`opening_balance`).
- **Transações** (`transactions`) e **lançamentos** (`entries`). Toda transação fecha: a soma dos débitos é igual à dos créditos.
- O saldo da conta anda junto com os lançamentos, na mesma transação do banco. A conciliação confere os dois.

**Operações (rotas internas `/v1`):**

| Operação | Rota | Para quê |
|---|---|---|
| Transferência | `POST /v1/transfers` | De uma conta para até 8 contas. Uma venda com taxa é uma transferência só. |
| Reserva | `POST /v1/holds` | Separa o dinheiro de uma compra que também muda algo fora do Core (item, terreno, ilha). |
| Confirmação | `POST /v1/holds/{id}/capture` | Paga a reserva a quem recebe. O que sobrar volta ao dono. |
| Liberação | `POST /v1/holds/{id}/release` | Devolve a reserva. Uma reserva vencida é devolvida sozinha a cada minuto. |
| Emissão | `POST /v1/issuances` | Cria moedas (compra de VerseCoin, crédito do administrador), com motivo e quem aprovou. |
| Destruição | `POST /v1/burns` | Tira moedas de circulação (estorno, débito do administrador). |
| Bloqueio e limite | `POST /v1/wallets/{id}/block`, `/limit` | Com motivo, guardados num histórico. |
| Saldo, extrato, transação | `GET /v1/accounts/...`, `GET /v1/transactions/{id}` | Leitura. |
| Conciliação | `GET /v1/reconciliation` | Contas cujo saldo não bate com os lançamentos, transações que não fecham, e emitido − destruído = em circulação. |

**Regras que o Core garante, não importa quem peça:**
- **Idempotência:**
  - a mesma chave com o mesmo pedido devolve a mesma resposta, sem mover dinheiro de novo;
  - a mesma chave com outro pedido é recusada (`idempotency_conflict`);
  - uma recusa não gasta a chave.
- **Gasto em dobro:** as contas são travadas no banco (`FOR UPDATE`), sempre na ordem dos ids, o que evita duas operações esperando uma pela outra. No teste, 25 pagamentos ao mesmo tempo de uma carteira com 100 passaram exatamente 10 de 10 e deixaram o saldo em 0.
- **Limites:** valor máximo por envio e limite diário por pessoa, com um limite próprio por carteira. Só contam os envios entre pessoas (`user_transfer`).
- **Carteira bloqueada:** não envia, não reserva e não paga. O administrador ainda pode debitar dela.
- **Moedas** só nascem por emissão e só morrem por destruição. Uma transferência não pode tirar dinheiro das contas de emissão, destruição ou reserva.

**Travas no próprio banco (na migração):**
- saldo nunca negativo, menos nas contas de emissão e abertura;
- um lançamento é só débito ou só crédito;
- gatilhos que recusam `UPDATE`, `DELETE` e `TRUNCATE` nas transações, lançamentos, emissões, destruições, histórico de limites, auditoria e chaves;
- gatilho que recusa, no `COMMIT`, uma transação que não fecha;
- uma reserva só sai de "ativa" para um estado final, sem mudar valor nem dono.

**Contas do banco:** [sql/fase5-core-banco.sql](sql/fase5-core-banco.sql) cria duas, como na Fase 2:
- `financial_owner`: dono das tabelas, só para as migrações;
- `financial_app`: a que o serviço usa. Ela lê e insere, só atualiza saldo e reserva, e não pode apagar nada nem mudar o tipo de uma conta.

**Auditoria:** cada pedido fica registrado (`audit_logs`, só inserção), feito ou recusado, com quem pediu, o IP, o valor, a chave e o resultado.

**Limite de frequência:** por quem chama, 200 pedidos por segundo por padrão (`FinancialCore__RateLimit__PerSecond`).

### Segurança da conexão (mTLS)
- O Core tem a **própria autoridade certificadora**.
- **Porta 8443:**
  - só aceita conexão de quem mostra um certificado de cliente emitido por essa autoridade e com um nome permitido (`lifeverse-api`);
  - sem certificado, com certificado de outra autoridade ou com um nome fora da lista, nem a conexão abre;
  - o nome do certificado é quem fica no livro e na auditoria.
- **Porta 8080:** sem TLS, responde só `/health`, para a checagem do contêiner.
- **Do lado da API:** ela só aceita o Core se o certificado do servidor for da mesma autoridade. As autoridades públicas da máquina não valem para isso.
- **Os certificados** são gerados pelo próprio serviço (`--make-certs`) e podem ir em variáveis de ambiente em base 64.

### O gateway na API
- `backend/Modules/Economy/FinancialCoreClient.cs` tem todas as operações acima, pelo mTLS. Quando o Core não responde, a API recebe `unreachable`; reenviar com a mesma chave é seguro.
- **Desligado** enquanto `FinancialCore__Url` não estiver configurada.
- Rota nova no painel: `GET /api/v1/admin/economy/core`. Ela diz se o Core está configurado, se responde com o certificado da API e se os livros dele fecham.

## Testes

Rodados em 10/12/2026 no PostgreSQL 18 local.

**Financial Core: 13 de 13 passaram.**
- emissão, transferência e livros fechando;
- recusa por falta de saldo sem gravar nada;
- idempotência, inclusive a mesma chave 12 vezes ao mesmo tempo (uma movimentação só);
- 25 pagamentos simultâneos sem passar do saldo;
- limites e bloqueio;
- reserva, confirmação com taxa, liberação, reserva vencida;
- emitido − destruído = em circulação;
- contas inválidas recusadas;
- o banco recusando alterar, apagar, truncar e desequilibrar;
- a conta de serviço do SQL movendo dinheiro sem conseguir apagar nem reescrever;
- mTLS de verdade em portas reais:
  - entram só os certificados certos;
  - o gateway da API funciona, com certificados em base 64 como no painel;
  - um gateway que confia em outra autoridade não conversa com o Core;
  - a porta sem TLS só responde `/health`.

**API, suíte completa com PostgreSQL:** 3075 de 3076 passaram. O teste que falhou é de teletransporte com corrida de tempo e passou quando rodado sozinho.

## O que a Fase 5 não resolve (e onde entra)

- **Os 12 caminhos do dinheiro ainda usam o banco da API.** Ligar cada um ao Core (reservar, fazer a parte da API, confirmar ou liberar) e copiar os saldos é a **Fase 7**. Antes disso, cada caminho ganha um teste contra o Core.
- **Pedidos de compra de VerseCoin e webhooks do provedor** (`payment_orders`, `payment_webhooks`) ficam para a **Fase 8**, junto com o provedor de pagamento.
- **Redis:** não foi usado. Com um contêiner só, o limite de frequência em memória basta. Ele entra se o Core passar a rodar em mais de uma cópia.
- **Mesmo servidor:**
  - o contêiner é separado, mas a máquina é a mesma da API e das ilhas;
  - quem tomar a máquina inteira alcança os dois;
  - a VPS própria, a rede privada e os backups criptografados são a **Fase 6**.

## Como implantar (sem afetar os jogadores)

O passo a passo detalhado, para quem não é programador, está em [IMPLANTAR-FASE-5.md](IMPLANTAR-FASE-5.md). Em resumo:
1. Criar o banco `financial-db` e as duas contas.
2. Gerar os certificados com `--make-certs`.
3. Criar o serviço `financial-core`, sem domínio público, com as variáveis do guia.
4. Ligar o gateway na API.
5. Conferir no log da API a linha `event=financial_core_ok`.

Para voltar atrás: apagar `FinancialCore__Url` da API. Nada do jogo depende do Core nesta fase.
