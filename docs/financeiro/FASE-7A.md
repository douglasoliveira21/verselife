# Fase 7a: o livro da API copiado para o Financial Core (espelho)

Feita em 10/12/2026. O dono escolheu o **espelho primeiro**, em vez do corte direto:
- a API continua dona do dinheiro: os 12 caminhos não mudaram, e nada muda para quem joga;
- o livro da API é copiado para o Core, e uma comparação contínua mostra se os dois livros batem;
- depois, na **Fase 7b**, cada caminho passa a usar o Core, um por vez.

## Como a cópia funciona

1. **Uma foto dos saldos.** Na primeira vez, a API soma cada conta do livro dela, com todas as transações feitas até 30 segundos antes. Cada soma vai para o Core como um lançamento de abertura daquela conta.
   - **Por que não repetir a história transação por transação.** Antes da Fase 1, transferências, compras de VerseCoin, ajustes e pagamentos de script mudavam o saldo sem gravar lançamentos. Os lançamentos de abertura que cobrem essa diferença foram gravados depois, na data da Fase 1. Repetida em ordem, uma compra antiga deixaria alguém negativo no Core, e a cópia pararia logo no começo. O teste cobre esse caso.
   - **As transações da foto ficam marcadas antes do envio.** Se a API reiniciar no meio, ela manda a mesma foto de novo, e o Core grava uma vez só, porque cada conta tem uma chave fixa: `snapshot:<tipo>:<dono>`. Uma foto diferente para a mesma conta é recusada (`idempotency_conflict`), e a soma nunca dobra.
2. **Depois, cada transação nova, em ordem e do jeito que foi feita:**
   - a chave é `api:<id da transação>`, então uma cópia mandada duas vezes é gravada uma vez;
   - a cópia espera 30 segundos depois da transação, para uma que termina de gravar atrasada não ser passada para trás;
   - se o Core recusar uma cópia (deixaria uma conta negativa, não fecha, conta desconhecida), ela fica marcada como recusada, com o motivo, no log e no painel. A cópia segue com as próximas e tenta a recusada de novo um minuto depois. Na primeira versão a cópia parava nela; a mudança está em [FASE-7B.md](FASE-7B.md).
3. **Comparação, a cada 5 minutos:**
   - para cada conta, compara a soma dos lançamentos já copiados na API com o saldo no Core;
   - como só entra o que já foi copiado, a comparação é exata mesmo com a cópia andando;
   - o resultado vai para o log e para o painel.

**Contas da API no Core:**

| API | Core |
|---|---|
| `user` de uma pessoa | `user` da pessoa |
| `group_treasury` de um grupo | `group` do grupo |
| `issuance`, `burn`, `opening_balance` | as contas de mesmo nome |
| outras contas da plataforma (`land_hold`, `land_escrow`, `platform_revenue`, taxas) | uma conta `escrow` para cada uma, com um id fixo tirado do nome |

Uma conta que não cabe em nenhuma dessas para a cópia com `unmapped_account`.

**O que o Core confere em cada cópia:**
- cada linha é só débito ou só crédito, com valor positivo;
- os débitos são iguais aos créditos;
- as contas são de verdade. As contas de reserva do próprio Core não podem ser usadas;
- nenhuma conta fica abaixo de zero, menos as de emissão e abertura.

As regras de saldo, bloqueio e limite já foram aplicadas pela API, que ainda é a dona.

## O que mudou no código

**Core:**
- `POST /v1/mirror`: recebe uma cópia;
- `GET /v1/accounts?after=&take=`: todas as contas com saldo, em páginas;
- `FinancialCore__Ledger__AcceptMirror`: o padrão é `true`. Na Fase 7b, quando o dinheiro passar de vez para o Core, vira `false`, e as cópias passam a ser recusadas (`mirror_closed`).

**API:**
- Tabela `economy.core_mirror`, da migração `Phase124CoreMirror`, que só cria a tabela e um índice em `economy.transactions(created_at)`. Ela guarda, para cada transação, se entrou na foto, se foi copiada, se não tinha nada para copiar ou se foi recusada, com o motivo.
- `FinancialCoreMirror.cs`: a foto, a cópia e a comparação.
- `FinancialCoreMirrorWorker`: roda a cada 10 segundos e só liga com `FinancialCore__Mirror__Enabled=true`. Ele escreve no log apenas quando o estado muda: `event=financial_core_mirror state=copying | in_sync | diverged | refused | unreachable` (antes da 7b, `stopped` no lugar de `refused`).
- `GET /api/v1/admin/economy/core` agora também mostra a cópia: quantas transações, quantas copiadas, quantas na foto, as recusadas com o motivo, a última passada e a última comparação.

**Configurações opcionais** (`FinancialCore__Mirror__...`):

| Configuração | Padrão |
|---|---|
| `IntervalSeconds` | 10 |
| `SettleSeconds` | 30 |
| `CompareMinutes` | 5 |
| `Batch` | 200 |

## Testes

Rodados em 10/12/2026 no PostgreSQL 18 local. **Financial Core: 17 de 17 passaram**, com 3 testes novos:
- **No Core:**
  - a cópia com várias linhas é gravada igual;
  - a mesma cópia duas vezes é gravada uma vez;
  - são recusados: saldo negativo, cópia que não fecha, linha com débito e crédito juntos, conta de reserva e conta da plataforma com dono;
  - uma recusa não gasta a chave;
  - com `AcceptMirror=false`, as cópias são recusadas;
  - os livros fecham;
  - a lista de contas vem em páginas.
- **Ponta a ponta,** com o banco da API, o Core de verdade em portas reais e o gateway com certificado:
  - a história inclui uma compra antiga anterior à abertura, abertura, compra de VerseCoin, transferência, reserva de terreno e liquidação com taxa, doação ao cofre de grupo, estorno e uma transação sem lançamentos;
  - a foto deixa os saldos iguais aos da API, e a comparação bate;
  - a transação recente espera o tempo de folga;
  - uma foto mandada de novo após reinício não dobra;
  - a transação que o Core recusa para a cópia e nada depois dela é copiado;
  - uma diferença entre os livros aparece na comparação;
  - com o Core fora do ar, nada é gravado.
- **As contas da API** têm cada uma o seu lugar no Core.
- **Erro achado pelo teste, já corrigido:** a cópia normal mandava de novo as transações que já estavam na foto.

**Não testado de forma automática:** o laço do `FinancialCoreMirrorWorker` (estados e mensagens no log). A lógica que ele chama está coberta pelos testes acima.

**API, suíte completa com PostgreSQL:** 3075 de 3076 passaram. O que falhou é um teste de busca com tempo (8 mil itens e 30 pessoas ao mesmo tempo), que já tinha falhado assim antes e passou quando rodado sozinho.

## O que falta (Fase 7b)

Passar cada um dos 12 caminhos para o Core, um por vez, cada um com teste contra o Core:
1. Os de só dinheiro (transferência, ajuste, compra de VerseCoin, pagamento de script) chamam o Core direto.
2. Os que mexem em outra coisa junto (mercado, terreno, ilha, grupo, objeto) reservam no Core, fazem a parte deles e confirmam ou liberam.
3. O saldo, o extrato e o painel passam a ler do Core.
4. No fim, `AcceptMirror=false` e as tabelas antigas ficam só para leitura.

Enquanto a 7b não acontece, **a API continua sendo a dona do dinheiro**, e o Core é uma cópia conferida.

O passo a passo para ligar a cópia está em [IMPLANTAR-FASE-7A.md](IMPLANTAR-FASE-7A.md).
