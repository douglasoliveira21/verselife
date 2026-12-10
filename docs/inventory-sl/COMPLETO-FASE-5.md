# Inventário completo, fase 5: arrastar e janelas (9/12/2026)

Esta fase segue a [auditoria 2](AUDITORIA-2.md), parte "Arrastar e janelas". Tudo o que muda alguma coisa usa rotas que já existiam e fica gravado no servidor; a fase não criou rota nova nem migração. **Nada foi commitado nem implantado.**

## 1. O que já existia e foi reaproveitado
- **O arrasto do inventário** (`InventoryManagerWindow.Drag.cs`): o mesmo arrasto leva itens e pastas para outra pasta, para a lixeira, para o mundo e para o conteúdo de um objeto. Agora também para o avatar e para outra janela.
- **O menu do item** (`shared/Items/InventoryContextActions.cs`): soltar no avatar escolhe a mesma opção do menu (Vestir, Substituir ou Anexar), com as mesmas regras.
- **As faces de um objeto** (`Objects.PickFace`, `BuildWindow.EditFaces`, `BuildWindow.FaceName`), feitas para o painel de edição.
- **O aviso ao vivo do inventário** (`inventory_changed`), que já chegava a todas as sessões da pessoa.
- **As propriedades de um item** (a janela "Propriedades"): o painel ao lado usa as mesmas linhas.

## 2. O que é novo

### Soltar no próprio avatar
- Arrastar um item do inventário e soltar sobre o seu avatar faz o que o menu faria:
  - uma roupa, parte do corpo ou camada da pele é **vestida** (ou **substitui** a do mesmo lugar);
  - um objeto 3D é **anexado** no ponto padrão;
  - o que não pode ir para o avatar (uma imagem, um som, um item sem modelo 3D) não muda nada, e a janela diz por quê.
- Enquanto arrasta sobre o avatar, a dica diz "solte no seu avatar para vestir ou anexar".
- O avatar conta como uma caixa de 70 cm em volta do corpo, da sola dos pés até 1,85 m.

### Textura na face certa
- Soltar uma imagem num objeto põe a textura **só na face que está sob o cursor**. O resto do objeto continua como estava.
- Com **Shift** apertado, a imagem vai para o objeto inteiro, como antes.
- A mensagem diz qual face recebeu a imagem ("Topo (0)", "Lado 2"…).

### Várias janelas do inventário
- O botão novo no alto da janela (e "Abrir outra janela do inventário" no menu de opções) abre mais uma janela: "Inventário 2" e "Inventário 3", no máximo três.
- Cada janela tem o seu lugar na tela, as suas pastas abertas, a sua aba e a sua ordem, lembradas neste computador.
- **Arrastar de uma janela para uma pasta da outra move** o item ou a pasta. A pasta da outra janela acende verde (pode) ou vermelha (não pode) enquanto se arrasta.
- Quando uma janela muda alguma coisa, as outras leem a árvore de novo na hora. O aviso ao vivo vem logo depois e se junta à mesma leitura.

### O que cada linha diz
- **"vestido"**: uma etiqueta no fim da linha de cada item que está no avatar agora (anexos, roupas e camadas da pele, como a plataforma informa).
- **Os direitos que faltam**: "não copia", "não modifica", "não transfere", junto do tipo do item. Um item com todos os direitos não diz nada a mais.

### O estado da sincronização
- O rodapé da janela diz como está a árvore:
  - "Atualizando…" enquanto lê;
  - "Ao vivo · agora" ou "Ao vivo · às 21:40" com a ligação ao vivo;
  - "Sem ligação ao vivo · às 21:40 (use Atualizar)" quando a ligação caiu (na cor de aviso);
  - "Atualizado · às …" quando não se sabe da ligação.

### Propriedades ao lado da árvore
- O botão "i" no alto (ou "Propriedades ao lado" no menu de opções) abre um painel à direita da árvore.
- Ao escolher um item, o painel mostra as propriedades dele (as mesmas da janela de propriedades, uma embaixo da outra), sem abrir outra janela. Diz também "vestido agora" quando o item está no avatar.
- A escolha fica lembrada em cada janela.

## 3. Arquivos
- **Novos:**
  - `unity/UnityClient/Assets/LifeVerse/UI/InventoryManagerWindow.Panes.cs`: várias janelas, etiquetas das linhas, painel ao lado e estado da sincronização;
  - `unity/UnityClient/Assets/LifeVerse/Tests/EditMode/InventoryWindowsClientTests.cs`.
- **Mudados:**
  - `InventoryManagerWindow.cs`, `.Tree.cs`, `.Live.cs`, `.Drag.cs` e `.Context.cs` (soltar no avatar, `WearByDrop`);
  - `InventoryDrop.cs` (`HitsAvatar`, `WithFaceTexture`) e `BuildEditor.Drop.cs` (a face sob o cursor);
  - `ApiUi.cs` e `GameApp.cs` (`OverOwnAvatar`, `OpenAnotherInventory`, `LiveConnected`);
  - `Theme.uss` (a etiqueta e o painel);
  - `WorldSyncSelfCheck.cs` (as verificações abaixo).

## 4. Como foi verificado
- **EditMode:** 515 de 517 (as 2 de sempre ficam de fora por precisar de tela). Os 5 testes novos de `InventoryWindowsClientTests`:
  - o raio acerta o avatar só em volta do corpo (não ao lado, nem acima da cabeça, nem de costas);
  - a imagem vai na face pedida e o resto do material fica igual; sem face, vai no objeto inteiro;
  - as palavras dos direitos que faltam;
  - as palavras do rodapé (atualizando, ao vivo, sem ligação, só a hora);
  - os nomes e números das janelas, no máximo três, reaproveitando o número de uma fechada.
- **Autoteste com GPU:** passou com 505 verificações. As novas:
  - soltar a imagem «Tijolo» num objeto, com o raio vindo de lado, põe a textura só na face daquele lado, e o objeto inteiro não muda;
  - a linha do item vestido mostra «vestido», e o rodapé diz o estado depois de ler;
  - o painel ao lado mostra as propriedades do item escolhido (com «vestido agora») e nenhuma palavra sai do lugar;
  - abrir a segunda janela, que mostra a árvore; arrastar «Tijolo» da primeira para a pasta «Roupas» da segunda manda o `/move` certo, e a outra janela lê de novo na hora; a terceira abre, a quarta não;
  - soltar no avatar um item sem modelo 3D diz por quê e não muda nada; soltar um objeto 3D o anexa (`POST` de anexos com o item).
- **Fotos** (nesta pasta):
  - `fase5-propriedades-ao-lado.png`: a árvore com as propriedades ao lado e a etiqueta «vestido»;
  - `fase5-duas-janelas.png`: «Inventário» e «Inventário 2» abertas juntas, com o rodapé «Ao vivo · agora»;
  - `fase5-textura-na-face.png`: a mensagem «Textura "Tijolo" aplicada na face lado 4 (5) de "Caixa"». A imagem do teste é inventada (não tem arquivo), por isso a cor da face não muda na foto; o material gravado tem a textura só naquela face.
- **API e ilha:** não rodaram de novo, porque esta fase não mudou nada nelas.

## 5. O que falta
- **Ver numa tela, com mouse:** arrastar de verdade sobre o avatar e entre duas janelas numa sessão real (o autoteste faz o mesmo caminho por código, sem o mouse).
- **Implantação:** esta fase só muda o jogo. Ela vai junto com o cliente obrigatório da fase 4 (protocolo 14), com a autorização do dono.
