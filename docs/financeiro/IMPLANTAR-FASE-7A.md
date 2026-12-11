# Como ligar a Fase 7a (cópia do livro para o Core), passo a passo

**O que você vai fazer:** atualizar o Core e a API e ligar a cópia. O livro de moedas da API passa a ser copiado para o Core, e os dois livros são comparados sozinhos a cada 5 minutos.

**Isto não muda nada para os jogadores.** A API continua dona do dinheiro: saldos, compras e transferências funcionam como antes. Se algo der errado, basta desligar a cópia (último passo).

**Tempo:** uns 15 minutos.

---

## Passo 1: cópia de segurança do banco da API (recomendado)

A atualização da API só cria uma tabela nova, sem mexer nas existentes. Mesmo assim, é bom ter uma cópia antes de qualquer mudança na economia.

1. No Easypanel, abra o serviço **postgres** (o banco da API, não o `financial-db`).
2. Procure a aba **Backups**.
   - Se houver um backup automático configurado, confira se o último é de hoje.
   - Se não houver, use o botão de backup manual, se existir.
3. Se não achar a opção, pode seguir: a mudança no banco é pequena e só acrescenta.

## Passo 2: atualizar o Core

1. Abra o serviço **financial-core**.
2. Clique em **Deploy** e espere terminar.
3. Em **Logs**, deve aparecer de novo `Now listening on: https://[::]:8443`.

O Core precisa ir **antes** da API, porque é ele que tem a rota nova da cópia.

## Passo 3: atualizar a API e ligar a cópia

1. Abra o serviço **app** (a API) e vá em **Environment**.
2. Acrescente esta linha no fim, sem apagar nada:
   ```
   FinancialCore__Mirror__Enabled=true
   ```
3. Clique em **Save** e depois em **Deploy**.

Ao subir, a API cria sozinha a tabela nova (`economy.core_mirror`). Uns 10 segundos depois, a cópia começa.

## Passo 4: conferir

Me avise "fiz o deploy da 7a, conferir", com o painel do navegador aqui logado no Easypanel, que eu leio o log.

Se quiser conferir sozinho, abra os **Logs** do serviço **app** e procure `financial_core_mirror`. As mensagens devem aparecer nesta ordem:

1. `state=copying snapshot_accounts=...`: a foto dos saldos foi para o Core. O número é quantas contas têm saldo.
2. `state=in_sync accounts=...`: **os dois livros batem.** Este é o estado normal.

| Se aparecer | O que quer dizer |
|---|---|
| `state=refused ... error=insufficient_funds` (`stopped` na primeira versão) | Uma transação deixaria uma conta negativa no Core. A cópia segue com as outras e tenta essa de novo a cada minuto; se o aviso some sozinho, era só ordem de chegada. Me avise: é uma diferença no livro da API que precisa ser entendida. |
| `state=refused ... error=unmapped_account` | Há uma conta no livro da API de um tipo que a cópia não conhece. Me avise. |
| `state=refused ... error=idempotency_conflict` | A foto já tinha sido mandada com outros valores (por exemplo, se o banco da API foi restaurado de um backup). Me avise e não mexa em nada. |
| `state=refused ... error=status_404` | O Core ainda está na versão antiga. Faça o Passo 2 e espere. |
| `state=diverged differences=...` | Os livros não batem em alguma conta. Me avise. |
| `state=unreachable` | A API não alcança o Core. Confira se o `financial-core` está rodando. |
| `permission denied for table core_mirror` | O usuário da API no banco não recebeu permissão na tabela nova. Me avise que eu passo o comando. |

## Se precisar desligar

No serviço **app**, em **Environment**:
1. Troque a linha para `FinancialCore__Mirror__Enabled=false` (ou apague a linha).
2. Clique em **Save** e depois em **Deploy**.

A cópia para, e o que já foi copiado fica no Core. Ligar de novo continua de onde parou.
