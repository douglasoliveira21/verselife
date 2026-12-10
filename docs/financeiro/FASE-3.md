# Fase 3: administração segura

Feita em 10/12/2026, depois da Fase 2, que foi publicada e conferida (`1 | 5 | 4`). Ela fecha **V1** (um código MFA único para todos os administradores) e **V2** (todo administrador podia tudo, sem limite e sem segunda pessoa).

Decisões do dono para esta fase:
- **Duas pessoas** administram.
- Ajustes **a partir de VC$ 10.000**, para mais ou para menos, precisam da aprovação de outra pessoa.
- Cada administrador pode emitir **no máximo VC$ 100.000 em 24 horas**, mesmo com aprovação.

Nenhuma função do painel foi removida.

## O que mudou

### 1. Código próprio de cada pessoa (aplicativo autenticador)

- Cada pessoa da administração liga um **aplicativo autenticador** (Google Authenticator, Microsoft Authenticator, Authy e outros). O código tem 6 números e muda a cada 30 segundos.
- Quem ligou o aplicativo **não entra mais com o código único do servidor**. Nenhum código passa duas vezes, nem no mesmo minuto.
- A chave do aplicativo fica **lacrada no banco** (AES-GCM). Quem só tem acesso ao banco não consegue lê-la. Ela só abre com a chave que está no Environment da API.
- Depois do código, o painel recebe uma **sessão de 30 minutos**. Ela só vale para aquela pessoa e para aquele login. O painel não guarda mais o código, e quando a sessão acaba ele pede um código novo.
- Enquanto alguém ainda não ligou o aplicativo, **o código único continua funcionando para essa pessoa**. Assim nada para no dia do Deploy. Quando as duas pessoas tiverem o aplicativo, o código único pode ser desligado (passo 4 abaixo).

### 2. Papéis

| Papel | O que pode |
|---|---|
| **Administrador geral** | Usuários, grupos, ilhas, moderação, biblioteca, versão do jogo (tudo o que o painel já fazia fora da economia). |
| **Operador financeiro** | Enviar e retirar moedas, bloquear e limitar carteiras, aprovar ou recusar os ajustes grandes **dos outros**. |
| **Auditor** | Só ler: economia, conferência do livro contábil, aprovações e registros. |
| **Pagamentos** | Ler a economia. As telas de pagamento chegam na Fase 5. |
| **Segurança** | Dar e tirar papéis, desligar uma pessoa da administração, zerar o autenticador de alguém, ler os registros. |

- Quem pode ser administrador continua sendo a lista `LIFEVERSE_ADMIN_USER_IDS`. Os papéis só dizem o que cada pessoa da lista pode fazer.
- **Quem está na lista e ainda não teve os papéis definidos tem todos**, como antes da Fase 3. Por isso nada muda no dia do Deploy.
- O painel mostra no menu só as páginas dos papéis da pessoa. A API confere o papel em **cada chamada**.
- Ninguém tira de si mesmo o papel de segurança, e ninguém desliga a si mesmo.
- Quando os papéis de uma pessoa mudam, ou o autenticador dela é zerado, a sessão dela acaba e ela entra de novo.

### 3. Segunda pessoa e limite diário

- Um ajuste **a partir de VC$ 10.000** (enviar ou retirar) não acontece na hora. Ele vira um **pedido**, que aparece na página **Economia** em "Ajustes esperando aprovação".
- **Outra pessoa** com o papel de operador financeiro aprova ou recusa, sempre com motivo. Quem pediu não pode aprovar, só cancelar. O pedido vence em 24 horas.
- Quando é aprovado, o ajuste acontece na hora, com lançamentos no livro contábil, e o pedido fecha na mesma transação. Dois cliques em "Aprovar" ao mesmo tempo fazem o ajuste **uma vez só**.
- Cada pessoa pode emitir **no máximo VC$ 100.000 em 24 horas**, somando o que já foi feito e o que está esperando aprovação. Passou disso, o pedido é recusado e a recusa fica registrada. Retirar moedas não conta para esse limite.
- Os valores podem ser mudados sem novo código: `Finance__ApprovalThreshold` e `Finance__DailyIssueLimit` no Environment da API.

### 4. Registros mais completos

- Todo registro de auditoria feito numa chamada da administração agora guarda o **endereço IP** e o **navegador**, em duas colunas novas.
- Os ajustes registram **valor, motivo, resultado, saldo depois, quem pediu e quem aprovou**.
- Ficam registrados também: entradas na administração (e por qual código), **códigos errados**, autenticador ligado ou zerado, papéis mudados (antes e depois), pessoas desligadas e religadas, pedidos, aprovações, recusas e ajustes recusados pelo limite.

## Como pôr no ar

A migração `Phase122AdminSecurity` só **acrescenta**: as tabelas `platform.admin_members` e `platform.admin_approvals`, e as colunas `ip_address` e `user_agent` em `platform.admin_audits`. Ela roda sozinha no Deploy.

1. **(Opcional, mas só agora.)** No serviço **app** → **Environment**, crie `Admin__SecretKey` com uma senha longa, só letras e números, com 40 caracteres ou mais. Ela lacra as chaves dos autenticadores. Sem ela, a API usa a chave do login (`Jwt__SigningKey`), e se essa chave for trocada um dia, **todos os autenticadores precisam ser configurados de novo**. Se for criar `Admin__SecretKey`, crie **antes** do passo 3. Depois de criada, não troque.
2. Faça **Deploy da API** (`app`) e do **painel** (`frontend`). Os dois precisam ir juntos, porque o painel novo guarda a sessão em vez do código.
3. Entre no painel e passe pelo segundo passo com o código do servidor, como hoje. Abra **Administração → Segurança da administração** e clique em **Configurar o aplicativo**:
   - no aplicativo, adicione uma conta pela chave de configuração;
   - digite os 6 números que ele mostrar.

   O painel pede o código de novo, e daí em diante só vale o do aplicativo.
4. Na mesma página, em **Pessoas da administração**, clique na segunda pessoa e em **Mudar papéis**. Por exemplo, só **Operador financeiro**, ou o que ela for fazer. Ela precisa estar em `LIFEVERSE_ADMIN_USER_IDS`.
5. A segunda pessoa entra com o código do servidor e configura o aplicativo dela, como no passo 3.
6. Quando a tabela mostrar **Autenticador: ligado** para as duas, crie no Environment da API `Admin__SharedCode` = `false` e faça Deploy. **O código único deixa de abrir a administração.**

**Se alguém perder o celular:** quem tem o papel de segurança abre a pessoa e clica em **Zerar o autenticador**. Se for a única pessoa de segurança e o código único já estiver desligado:
1. volte `Admin__SharedCode` para `true` e faça Deploy;
2. rode no `verselife`:
   ```sql
   UPDATE platform.admin_members SET totp_secret = NULL, totp_pending = NULL, totp_confirmed_at = NULL WHERE user_id = 'ID-DA-PESSOA';
   ```
3. entre com o código único e configure o aplicativo de novo;
4. desligue o código único outra vez.

## Testes

Rodados em 10/12/2026:
- **`AdminSecurityTests`** (11 testes, em memória):
  - os códigos batem com os valores de referência da norma RFC 6238;
  - a sessão de 30 minutos não vale para outra pessoa nem para outro login, nem alterada à mão, nem depois de 30 minutos;
  - depois de ligar o aplicativo, o código único é recusado e nenhum código passa duas vezes;
  - cada papel abre só a sua parte, e só o papel de segurança muda papéis;
  - mudar papéis ou desligar alguém encerra a sessão dessa pessoa;
  - um ajuste grande espera aprovação, quem pediu não aprova, e aprovar duas vezes é recusado;
  - um pedido recusado ou vencido nunca mexe na carteira;
  - o limite de 24 horas conta o que está esperando, não conta retiradas e vale por pessoa;
  - os registros levam o endereço IP e o navegador.
- **`AdminSecurityPostgresTests`** (PostgreSQL 18 real): roda a migração e testa nas tabelas novas:
  - o segundo passo e a ligação do aplicativo;
  - duas aprovações do mesmo pedido enviadas ao mesmo tempo, das quais só uma faz o ajuste;
  - o limite diário lido do livro contábil;
  - o livro contábil continua fechado;
  - os registros gravam normalmente na tabela de auditoria, que desde a Fase 2 só aceita inserções.
- **Testes ajustados:** `PanelTests.TheSecondStepNeedsTheAccountAndTheCode` passou a esperar a sessão (`200`, com o token) em vez do antigo `204`.
- **Bateria completa da API com o PostgreSQL ligado:** 3066 de 3066 passaram.
- **O painel não foi testado no navegador.** Os scripts passam na conferência de sintaxe (`node --check`), mas as telas novas só foram vistas no código. Confira na primeira vez:
  - a página **Segurança da administração**;
  - os botões de aprovação em **Economia**.

## O que a Fase 3 não resolve

- **Sessões encerradas na hora só enquanto a API não reinicia.** Quando uma pessoa perde papéis, é desligada ou tem o autenticador zerado, a API anota isso na memória. Se a API reiniciar logo depois, uma sessão antiga dessa pessoa ainda pode valer **até completar os 30 minutos**. Isso também supõe uma única API rodando, como hoje.
- **A lista de administradores continua no Environment** (`LIFEVERSE_ADMIN_USER_IDS`). Quem tem acesso ao Easypanel ainda manda em quem é administrador. O acesso ao Easypanel precisa ficar só com o dono.
- O código único continua aceito para quem não ligou o aplicativo, até o passo 6.
- A chave única das ilhas fica para a **Fase 4**. As telas de pagamento e estorno ficam para a **Fase 5**.
