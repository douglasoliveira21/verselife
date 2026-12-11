# Como implantar a Fase 5 (passo a passo, sem precisar saber programação)

**O que você vai fazer.** Colocar no ar, no mesmo servidor do jogo, o serviço que vai cuidar das moedas (o "Financial Core"). Ele tem um banco de dados só dele.

**Isto não muda nada para os jogadores.** Nesta fase o dinheiro ainda não passa pelo Core. Se algo der errado, o jogo continua funcionando normalmente.

**Tempo:** uns 40 minutos. Pode parar entre as partes e continuar outro dia.

**Você vai precisar de:**
- o Easypanel aberto no navegador, já logado;
- este computador, com a pasta `lifeverse` (onde está o projeto);
- um bloco de notas para anotar as senhas que você vai criar. Guarde-o num lugar seguro, **fora** da pasta do projeto.

---

## Antes de começar: escolha 3 senhas

Invente três senhas diferentes e anote no seu bloco de notas:

| Nome no bloco de notas | Para que serve |
|---|---|
| **SENHA-DONO** | Conta que cria as tabelas do banco. |
| **SENHA-SERVICO** | Conta que o serviço usa no dia a dia. |
| **SENHA-CERTIFICADOS** | Protege os arquivos de certificado. |

Regras para as três:
- use **só letras e números**, com 16 caracteres ou mais (exemplo de formato: `Kq7mZp2Rt9WxLb4N`);
- **não use** `;`, `'`, `"`, espaço nem `!`. Eles quebram as linhas de configuração;
- **não** coloque essas senhas em nenhum arquivo da pasta do projeto. O arquivo `docs/financeiro/sql/fase5-core-banco.sql` vai para o GitHub e deve continuar com `TROQUE-ESTA-SENHA`. Você vai digitar as senhas só no Easypanel.

## Descubra o nome do seu projeto no Easypanel

1. Abra o Easypanel e entre no projeto onde estão a API e o `island-supervisor`.
2. Olhe o endereço no navegador. Ele fica assim: `http://38.4.141.223:3000/projects/NOME/...`.
3. A palavra no lugar de `NOME` é o nome do projeto. Anote como **PROJETO**.

Neste guia, onde aparecer `PROJETO`, troque pelo nome que você anotou. Exemplo: se o projeto se chama `lifeverse`, então `PROJETO_financial-core` vira `lifeverse_financial-core`.

---

## Parte 1: criar o banco de dados do Core

### 1.1 Criar o serviço de banco
1. Dentro do projeto, clique em **+ Service** (ou **Create Service**).
2. Escolha **Postgres**.
3. Preencha:
   - **Service Name:** `financial-db`
   - **Database Name:** `postgres`
   - **Database User:** `postgres`
   - **Database Password:** clique para gerar uma senha, ou invente uma. Ela só vai ser usada agora, no console. Pode anotar como **SENHA-POSTGRES**.
   - **Image:** deixe como está.
4. Clique em **Create**. Espere ficar verde (rodando).
5. **Não** ligue "Expose" nem porta pública. O banco só pode ser acessado de dentro do servidor.

### 1.2 Abrir o console do banco
1. Clique no serviço **financial-db**.
2. Abra a aba ou botão **Console**. Ele abre uma tela preta, onde se digitam comandos.
3. Digite e aperte Enter:
   ```
   psql -U postgres
   ```
4. Deve aparecer `postgres=#`. Agora você está dentro do banco.

### 1.3 Criar as contas e o banco

Cole **um bloco por vez** e aperte Enter depois de cada um. Antes de colar, troque `SENHA-DONO` e `SENHA-SERVICO` pelas suas senhas. Os blocos são curtos porque o console embaralha linhas muito longas.

Bloco 1:
```
CREATE ROLE financial_owner LOGIN PASSWORD 'SENHA-DONO';
```
Bloco 2:
```
CREATE ROLE financial_app LOGIN PASSWORD 'SENHA-SERVICO';
```
Bloco 3:
```
CREATE DATABASE lifeverse_financial OWNER financial_owner;
```
Bloco 4 (muda para o banco novo; o começo da linha passa a mostrar `lifeverse_financial=#`):
```
\connect lifeverse_financial
```
Bloco 5:
```
REVOKE ALL ON SCHEMA public FROM PUBLIC;
```
Bloco 6:
```
GRANT USAGE, CREATE ON SCHEMA public TO financial_owner;
```
Bloco 7:
```
CREATE SCHEMA fin AUTHORIZATION financial_owner;
```
Bloco 8:
```
GRANT USAGE ON SCHEMA fin TO financial_app;
```
Bloco 9:
```
ALTER DEFAULT PRIVILEGES FOR ROLE financial_owner IN SCHEMA fin GRANT SELECT, INSERT ON TABLES TO financial_app;
```
Bloco 10:
```
ALTER DEFAULT PRIVILEGES FOR ROLE financial_owner IN SCHEMA fin GRANT USAGE, SELECT ON SEQUENCES TO financial_app;
```

Cada bloco deve responder com uma palavra, sem `ERROR`:

| Bloco | Resposta esperada |
|---|---|
| 1 e 2 | `CREATE ROLE` |
| 3 | `CREATE DATABASE` |
| 4 | `You are now connected to database "lifeverse_financial"` |
| 5 | `REVOKE` |
| 6 | `GRANT` |
| 7 | `CREATE SCHEMA` |
| 8 | `GRANT` |
| 9 e 10 | `ALTER DEFAULT PRIVILEGES` |

Para sair, digite `\q` e aperte Enter.

**Se aparecer `ERROR`:** copie a mensagem e me mande. Não tente consertar sozinho.

### 1.4 Anotar o endereço interno do banco
- Na página do **financial-db**, procure **Internal Host** (ou "Host interno"). Deve ser `PROJETO_financial-db`. Anote como **HOST-BANCO**.
- A porta é `5432`.

---

## Parte 2: gerar os certificados (no seu computador)

Os certificados são as "chaves" que fazem só a API conseguir falar com o Core.

1. Abra o **PowerShell**: menu Iniciar, digite `PowerShell` e abra.
2. Vá para a pasta do projeto:
   ```powershell
   cd C:\Users\Douglas\Documents\lifeverse
   ```
3. Rode o comando abaixo numa linha só. Antes, troque `SENHA-CERTIFICADOS` pela sua senha e `PROJETO` pelo nome do projeto:
   ```powershell
   dotnet run --project financial-core -- --make-certs "$PWD\secrets\financial-core" SENHA-CERTIFICADOS "financial-core,PROJETO_financial-core" lifeverse-api
   ```
   Copie o `"$PWD\secrets\financial-core"` exatamente assim, com as aspas. Sem o `$PWD`, os arquivos vão parar dentro da pasta `financial-core` e os comandos de copiar não os encontram.
4. Espere um pouco, porque ele compila na primeira vez. No fim aparece uma lista de arquivos, como `...\lifeverse\secrets\financial-core\ca.pfx`, `ca.crt`, `server.pfx` e `lifeverse-api.pfx`.
5. A pasta `secrets` **não vai para o GitHub**, porque está ignorada. Faça uma cópia dela num pendrive ou em outro lugar seguro.
6. O arquivo `ca.pfx` é o mais importante: ele gera certificados novos. **Não** suba ele em lugar nenhum.

Para copiar um certificado para colar no Easypanel, use este comando. Ele coloca o conteúdo na área de transferência, como um Ctrl+C:
```powershell
Get-Content secrets\financial-core\server.pfx.base64.txt | Set-Clipboard
```
Depois é só dar Ctrl+V no Easypanel. Os outros arquivos funcionam igual: troque só o nome.

---

## Parte 3: criar o serviço do Core no Easypanel

### 3.1 Criar o App
1. No mesmo projeto, clique em **+ Service** e escolha **App**.
2. **Service Name:** `financial-core`. Clique em **Create**.
3. Na aba **Source** (ou **General**):
   - escolha **GitHub**, o mesmo repositório da API e a branch `main`;
   - **Build Path:** `/` (a raiz).
4. Na parte **Build**:
   - escolha **Dockerfile**;
   - **File:** `financial-core/Dockerfile`.
   - Salve.
5. **Não** crie domínio em **Domains**. O Core não pode ser acessado pela internet.

### 3.2 Variáveis de ambiente

1. Abra a aba **Environment**.
2. Cole as 6 linhas abaixo, uma por linha, trocando o que está em MAIÚSCULAS:
   ```
   ConnectionStrings__Financial=Host=HOST-BANCO;Port=5432;Database=lifeverse_financial;Username=financial_app;Password=SENHA-SERVICO
   ConnectionStrings__FinancialMigrations=Host=HOST-BANCO;Port=5432;Database=lifeverse_financial;Username=financial_owner;Password=SENHA-DONO
   FinancialCore__Tls__ServerCertificatePassword=SENHA-CERTIFICADOS
   FinancialCore__Tls__ServerCertificateBase64=
   FinancialCore__Tls__ClientAuthorityBase64=
   ASPNETCORE_ENVIRONMENT=Production
   ```
3. Complete as duas linhas que terminam em `=`. Cada uma recebe um texto longo, sem espaços nem quebras de linha:
   - **`FinancialCore__Tls__ServerCertificateBase64=`:** no PowerShell, rode
     ```powershell
     Get-Content secrets\financial-core\server.pfx.base64.txt | Set-Clipboard
     ```
     e cole logo depois do `=`.
   - **`FinancialCore__Tls__ClientAuthorityBase64=`:** rode
     ```powershell
     Get-Content secrets\financial-core\ca.crt.base64.txt | Set-Clipboard
     ```
     e cole logo depois do `=`.
4. Clique em **Save**.

### 3.3 Fazer o deploy
1. Clique em **Deploy**.
2. Espere o build terminar, uns 2 a 5 minutos.
3. Abra **Logs**. Está certo se aparecer, sem erros vermelhos:
   - `Now listening on: https://[::]:8443`
   - `Now listening on: http://[::]:8080`
4. **Se aparecer erro:** copie as últimas linhas do log e me mande. Ou entre no Easypanel pelo painel do navegador aqui que eu leio.

### 3.4 Liberar a atualização de saldos (só uma vez, depois do primeiro deploy)
O primeiro deploy criou as tabelas. Agora volte ao console do **financial-db**:
1. **Console**, depois `psql -U postgres`, depois `\connect lifeverse_financial`.
2. Cole, um de cada vez:
   ```
   GRANT UPDATE (balance, blocked, blocked_reason, daily_transfer_limit, updated_at) ON fin.accounts TO financial_app;
   ```
   ```
   GRANT UPDATE (status, close_transaction_id, closed_at) ON fin.holds TO financial_app;
   ```
   Os dois devem responder `GRANT`.
3. Para conferir, cole:
   ```
   SELECT count(*) FROM fin.accounts;
   ```
   Deve mostrar `0`: o livro existe e está vazio.
4. Saia com `\q`.

---

## Parte 4: ligar a API ao Core

Isto só faz a API **conversar** com o Core para conferir se ele está bem. O dinheiro continua no banco da API.

1. Abra o serviço da **API** no Easypanel e vá em **Environment**.
2. **Acrescente** estas 4 linhas no fim, sem apagar as que já existem:
   ```
   FinancialCore__Url=https://PROJETO_financial-core:8443
   FinancialCore__ClientCertificatePassword=SENHA-CERTIFICADOS
   FinancialCore__ClientCertificateBase64=
   FinancialCore__AuthorityBase64=
   ```
3. Complete as duas linhas que terminam em `=`:
   - **`FinancialCore__ClientCertificateBase64=`:** rode
     ```powershell
     Get-Content secrets\financial-core\lifeverse-api.pfx.base64.txt | Set-Clipboard
     ```
     e cole depois do `=`.
   - **`FinancialCore__AuthorityBase64=`:** rode
     ```powershell
     Get-Content secrets\financial-core\ca.crt.base64.txt | Set-Clipboard
     ```
     e cole depois do `=`.
4. **Save** e depois **Deploy** da API.
5. Espere a API voltar. O jogo fica fora por alguns segundos, como em qualquer deploy da API.

## Parte 5: conferir

Uns 10 segundos depois de a API subir, ela testa sozinha a conversa com o Core e escreve o resultado no log dela. Depois, ela testa de novo a cada 5 minutos e só escreve quando o resultado muda.

1. Abra o serviço da **API** e clique em **Logs**.
2. Procure a palavra `financial_core`:

| O que aparece no log | O que significa |
|---|---|
| `event=financial_core_ok caller=lifeverse-api` | Tudo certo: a API fala com o Core e o livro dele fecha. |
| `event=financial_core_unreachable` | A API não conseguiu falar com o Core. O fim da linha (`detail=`) diz o motivo: `name_mismatch` (o certificado foi gerado com outro nome de projeto: gere de novo com o nome certo), `not_our_authority` (o `ca.crt` colado não é o mesmo dos certificados), `Name does not resolve` (endereço errado em `FinancialCore__Url`), `timeout` ou `Connection refused` (o Core está parado). |
| `event=financial_core_unbalanced` | O Core respondeu, mas o livro não fecha. Não deveria acontecer: me avise. |
| Nada com `financial_core` | A API não recebeu as variáveis da Parte 4. Confira se salvou e fez o deploy. |

Depois me avise "fiz a fase 5, conferir". Eu confiro os logs do `financial-core` e da API. Para isso, entre no Easypanel pelo painel do navegador aqui.

## Se precisar desfazer

- **Desligar a ligação:** no serviço da API, apague a linha `FinancialCore__Url`, salve e faça o deploy. O jogo não depende do Core nesta fase.
- **Parar o Core:** no serviço `financial-core`, clique em **Stop**. Não apague o `financial-db`: depois da Fase 7 ele vai guardar o dinheiro de verdade.
