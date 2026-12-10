# Fase 4: ilhas sem poder sobre o dinheiro dos jogadores

Feita em 10/12/2026, depois da Fase 3. Ela trata o **V1** da [auditoria](AUDITORIA-FINANCEIRA.md):
- fecha a segunda metade (o servidor da ilha dizia à API quem pagava, e a API acreditava), **depois do passo 4 abaixo**;
- reduz a primeira (todas as ilhas usavam a mesma chave da plataforma inteira). O que falta está no fim deste documento.

## Antes e depois

**Antes:** quando um objeto com script pedia um pagamento, a ilha mostrava a janela ao jogador. Quando ele clicava em "Pagar", **a própria ilha** dizia à API: "o jogador X pagou Y". Uma ilha com defeito ou invadida podia dizer isso de qualquer pessoa que estivesse nela, sem a pessoa clicar em nada. E com a chave única, uma ilha invadida podia se passar por qualquer outra.

**Depois:**

1. **O próprio jogo do jogador assina o pagamento.**
   - Quando a pessoa clica em "Pagar", o jogo, que está logado com a conta dela, pede à API um **comprovante** daquele pagamento.
   - O comprovante vale só para aquele jogador, aquela ilha, aquele script, aquele valor e aquele pedido, e dura **60 segundos**.
   - A ilha só repassa o comprovante. Ela não consegue fabricar nem mudar um, porque ele é assinado com a chave da API, que a ilha não tem.
   - O mesmo comprovante não paga duas vezes, nem se a ilha mandar várias vezes ao mesmo tempo.
   - A janela do jogo agora mostra "**Sai da sua carteira: VC$ …**" com o valor que o jogo vai assinar, e não o texto que o objeto escreveu.
2. **Cada ilha tem uma credencial própria.**
   - O supervisor das ilhas pede à API uma credencial **para cada ilha que liga**, ligada àquela ilha e àquele servidor, com validade de **2 horas**. A ilha renova a credencial sozinha enquanto está ligada.
   - **A ilha não recebe mais a chave da plataforma.**
   - Com a credencial, a ilha só alcança as próprias rotas: os pedidos do próprio servidor, os bilhetes de entrada para ela e a aparência dos avatares. Ela não consegue se registrar como outra ilha, agir em nome de outro servidor nem usar as rotas do supervisor.
   - O supervisor continua com a chave da plataforma, que agora só serve para ele.

Nada muda para quem joga, além da linha com o valor na janela de pagamento.

## Como pôr no ar

As novidades entram **desligadas**, para que nada pare enquanto as versões antigas ainda estão no ar. São quatro passos, nesta ordem:

1. **Deploy da API** (`app`). Os comprovantes e as credenciais passam a existir, mas ninguém é obrigado a usar.
2. **Deploy do serviço das ilhas** (`island-supervisor`), que traz o supervisor e o servidor da ilha novos. Como da outra vez, a troca da ilha precisa de um commit novo, Deploy e Stop/Start.
   - Depois disso, cada ilha liga com a própria credencial.
   - Para conferir, procure no log do `island-supervisor`: **não pode aparecer** "the API gave no credential".
3. **Publicar o jogo novo, 0.9.17, como obrigatório.** É ele que pede o comprovante quando a pessoa clica em "Pagar". O protocolo não mudou, então o jogo 0.9.16 continua entrando nas ilhas novas.
4. **Quando todos estiverem na 0.9.17**, no serviço **app** → **Environment**, crie as duas variáveis abaixo e faça **Deploy**:
   - `Economy__ScriptPaymentGrantRequired` = `true`: daí em diante **nenhum pagamento de script acontece sem o comprovante do jogador**.
   - `IslandServer__PlatformKeyOnIslandRoutes` = `false`: daí em diante **a chave da plataforma não abre mais as rotas das ilhas**, só as do supervisor.

**Para voltar atrás:** apague as duas variáveis e faça Deploy.

**Se o passo 4 for feito antes da hora:**
- quem ainda estiver na 0.9.16 não consegue pagar objetos com script (o objeto recebe "pagamento recusado");
- uma ilha com o servidor antigo não consegue entrar.

Nenhuma moeda se perde em nenhum dos dois casos.

## Testes

Rodados em 10/12/2026:
- **`IslandCredentialsTests`** (4 testes):
  - a ilha alcança só as próprias rotas, e o resto é recusado (403);
  - uma credencial alterada à mão, vencida ou assinada por outra plataforma é recusada (401);
  - a chave da plataforma pode ser tirada das rotas das ilhas e continua valendo nas do supervisor;
  - uma ilha não se registra como outra ilha nem como outro servidor;
  - o supervisor entrega à ilha a credencial e **um valor vazio no lugar da chave da plataforma**, para que nem a chave do ambiente seja herdada. Com uma API antiga, a ilha liga como antes.
- **`ScriptPaymentTests`** (3 testes novos):
  - com o comprovante obrigatório, a palavra da ilha sozinha não move moeda nenhuma;
  - com o comprovante, o pagamento acontece uma vez só, e o livro registra `signedByPlayer`;
  - um comprovante de outro valor, outro pagador, outro pedido, vencido ou alterado é recusado, mesmo com o comprovante ainda opcional;
  - só o próprio jogador pede o comprovante, e só para um script daquela ilha, que não seja dele e que ele tenha saldo para pagar.
- **`IslandCredentialsPostgresTests`** (PostgreSQL 18 real):
  - a ilha se registra com a própria credencial;
  - sem comprovante, o pagamento é recusado;
  - com o comprovante enviado **três vezes ao mesmo tempo**, a moeda se move uma vez só;
  - o livro contábil continua fechado.
- **Servidor da ilha** (`LifeVerse.IslandServer.Tests`, 105 testes): um teste novo mostra que a ilha usa a credencial recebida, renova antes de faltarem 40 minutos e passa a usar a nova.
- **Bateria completa da API com o PostgreSQL ligado:** 3074 testes.
  - 3073 passaram na rodada.
  - Falhou `SearchPostgresTests.EightThousandRealThingsAreSearchedByThirtyPeopleAtOnceWithTheFullPrivacyCheck`, que mede tempo e não toca em dinheiro. Rodado sozinho, passou.
- **Jogo (Unity):**
  - os 523 testes EditMode passaram, e eles compilam o jogo inteiro;
  - a conferência do mundo (`-lifeverse-world-selfcheck`, rodada com janela) passou as **508** checagens. Entre elas há uma nova: a janela de pagamento mostra "Sai da sua carteira: VC$ 1.500", e "Pagar" pede o comprovante com o script e o valor certos e o manda junto com a resposta;
  - rodada sem placa de vídeo (`-nographics`), essa conferência para antes, numa checagem de tatuagem que nada tem a ver com dinheiro. Por isso ela é rodada com janela.
- **Não testado:** o caminho completo no ar (supervisor real → ilha real → jogo real → API real). Isso só dá para conferir depois dos passos 1 a 3.

## O que a Fase 4 não resolve

- **A chave da plataforma ainda fica no mesmo contêiner das ilhas.**
  - O supervisor precisa dela, e hoje as ilhas rodam no mesmo contêiner e com o mesmo usuário do sistema (root).
  - Uma ilha invadida a ponto de executar comandos no sistema ainda poderia ler a chave do supervisor.
  - Mesmo assim, ela **não consegue gastar o dinheiro de ninguém**: depois do passo 4, todo pagamento de jogador exige o comprovante assinado pelo jogo dele, e a chave da plataforma não fabrica comprovantes.
  - Para fechar isso de vez, é preciso rodar cada ilha com um usuário próprio do sistema, sem acesso ao supervisor. Isso entra na **Fase 6** (infraestrutura).
- **Pagamentos que saem da carteira do dono de um objeto** (`economy.pay` dos scripts) continuam dependendo da autorização que o dono dá ao script, com limite por pagamento, limite por dia e prazo. Uma ilha invadida ainda poderia usar essa autorização até esses limites, mas só para objetos da própria ilha.
- **Entregas de itens por script** seguem a mesma regra de antes: só objetos da própria ilha.
