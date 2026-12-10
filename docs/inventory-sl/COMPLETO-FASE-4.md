# Inventário completo, fase 4: os menus (9/12/2026)

Esta fase segue a [auditoria 2](AUDITORIA-2.md), tabela dos menus. Cada opção nova faz uma coisa de verdade, gravada no servidor; o que ainda não pode funcionar fica de fora do menu ou aparece cinza com o motivo. **Nada foi commitado nem implantado.**

## 1. O que já existia e foi reaproveitado
- **O menu do inventário** (`shared/Items/InventoryContextActions.cs`): as opções novas são valores novos da mesma lista, decididos pelos mesmos fatos do item.
- **A oferta de itens e o lote de pasta** (fase 1): "Dar a alguém…" usa as rotas de oferta que já existiam (`items/{id}/offers` e `folders/{id}/offers`).
- **Anexar** (`AttachmentsWindow`): "Anexar em…" usa a mesma rota, só escolhendo o ponto.
- **O mapa-múndi**, o céu de cada pessoa (`IslandEnvironment.LocalHour` e `LocalWeather`), o modo Construir e a pasta das fotos.
- **A cópia de um item** (`items/{id}/copy`) e o mover de vários de uma vez (`/move`).

## 2. O que é novo

### Pastas
- **Copiar uma pasta inteira:** `POST /api/v1/inventory/folders/{id}/copy`.
  - Copia as subpastas, os itens que têm o direito de cópia e os links (que continuam apontando para os mesmos originais), tudo numa só gravação e debaixo da trava da pessoa.
  - Os itens sem direito de cópia ficam de fora e a resposta diz quais (`leftOut`, `leftOutNames`).
  - A cópia se chama "Cópia de X" (ou "Cópia de X (2)"…) e respeita os limites: pasta dentro dela mesma, profundidade, número de pastas, 500 itens por cópia, inventário cheio e as subpastas de "Roupas" que só aceitam o seu tipo.
- **Expandir tudo e Recolher tudo:** abre ou fecha a pasta e todas as de dentro; a escolha fica gravada como as outras.
- **Ordenar por nome ou por data:** o menu oferece a ordem que não está em uso.
- **Propriedades:** `GET /api/v1/inventory/folders/{id}` diz onde fica, o tipo, quando foi criada e mudada, quantos itens, subpastas e links tem, quantos não podem ser copiados e o tamanho dos arquivos.
- **Dar a pasta a alguém…:** a pessoa recebe a pasta inteira como lote. Pastas de sistema e a de aparências não podem ser dadas.

### Itens
- **Dar a alguém…** para todo item com o direito de transferência (cinza enquanto está vestido).
- **Anexar em…** para objetos que podem ser anexados: uma janela com os pontos do corpo agrupados por região (sem os pontos da tela).
- **Marcos: Mostrar no mapa.** Abre o mapa-múndi na ilha do marco, com o ponto já escrito.
- **Texturas: Vestir como tatuagem…** escolhe a região e cria uma tatuagem com a imagem; **Exportar para o computador…** grava a imagem em `Fotos/Exportadas` (só com o direito de cópia). Fotos também podem ser exportadas.
- **Gestos: Ativar e Desativar.** `PUT /api/v1/inventory/items/{id}/active`. Um gesto desativado não é disparado pela palavra do chat. A coluna nova `deactivated` guarda o contrário (desligado), para que todo gesto que já existe continue ligado.
- **Materiais: Aplicar no objeto escolhido** (no modo Construir, com um objeto escolhido).
- **Configurações:** **Usar no meu céu** põe a hora e o clima delas só para você; **Gravar o meu céu atual aqui** grava a sua hora e o seu clima no item (precisa do direito de modificar).

### Animações: Tocar no mundo (feito depois, a pedido do dono, 9/12/2026)
- **No menu de uma animação:** "Tocar no mundo" (uma vez) e "Tocar sem parar no mundo" (repete). Fora de uma ilha ficam cinza. "Reproduzir" continua mostrando a animação só para você, num esqueleto.
- **Como funciona:**
  - o jogo baixa o arquivo, toca o primeiro clipe no seu avatar e avisa a ilha (`PlayAnimation`, protocolo 14);
  - a ilha confere o texto e o ritmo (uma a cada 400 ms) e repassa a todos (`AnimationPlayed`); guarda a que repete, para quem chegar depois já ver;
  - quem vê baixa o arquivo por `GET /api/v1/avatars/{avatar}/played/{item}/file`, que só entrega se o item for uma animação, não excluída, da pessoa daquele avatar. Um id inventado não mostra nada.
- **Quando para:** ao andar, voar, sentar, fazer um gesto, em "Parar animações", ou no fim do clipe (uma vez). Quando a que repete para sozinha, o jogo avisa a ilha.
- **Como no Second Life:** tocar uma animação mostra o movimento a quem está perto; quem vê não ganha o item nem direito de cópia, mas o arquivo da animação chega ao jogo dessa pessoa.
- **Protocolo 14:** jogo e ilha precisam ser publicados juntos; um jogo do protocolo 13 é recusado com "o servidor exige o protocolo 14".

### Vários de uma vez
- **Copiar e Recortar** com vários escolhidos: o menu diz "Copiar (os N escolhidos)".
- **Colar** uma cópia copia cada item e cada pasta, nessa ordem, para a pasta escolhida. Colar um recorte move tudo num só pedido.
- Links não são copiados (só recortados); pastas de sistema não são recortadas.

### Ofertas em lote
- **Na janela de ofertas**, os itens de uma pasta dada aparecem juntos, com o nome da pasta e de quem veio, e com um só **Aceitar a pasta** e **Recusar** para o lote inteiro.

## 3. O que não foi feito
- **Editar textura:** o jogo não tem editor de imagens.
- **Usar e abrir conteúdo** de objetos que não são de construção: continua como antes (o "Editar" de um objeto vestido já existe).

## 4. Banco de dados e rede
- **Migração `Phase119FolderToolsGestures`:** soma `inventory.items.deactivated boolean NOT NULL DEFAULT FALSE`. Só soma uma coluna; vem depois da `Phase118`.
- **SQL:** [migracao-Phase119.sql](migracao-Phase119.sql). **Não aplicada.**
- **Protocolo do jogo 13 → 14** ([WIRE_PROTOCOL.md](../unity-migration/WIRE_PROTOCOL.md)): pede implantar a ilha e publicar um cliente obrigatório, juntos. A animação no mundo não precisa de migração.

## 5. Verificação
- **API:** 3.028 de 3.030 com PostgreSQL real. As duas que falharam na suíte inteira passaram rodando sozinhas: a busca de carga (a de sempre) e um teste de colocações ao mesmo tempo dos direitos; depois de reabrir a ligação com o PostgreSQL, os 21 testes de direitos e da fase 4 passaram.
  - `InventoryMenuPhase4Tests`: os menus de pasta, objeto, marco, textura, gesto, material e configuração; a cópia de pasta inteira, com laço, tipo errado e profundidade; as propriedades; o gesto ligado e desligado; e um teste no PostgreSQL com a migração.
  - Um teste antigo dizia que pastas não podiam ser copiadas. Ele foi atualizado, não desligado, porque agora podem.
- **EditMode:** 510 de 512 (os 2 pulados de sempre). Novo: `InventoryMenuClientTests`. Dois testes antigos foram atualizados para as opções novas de materiais e configurações e para "Dar" no grupo "Item".
- **Tocar no mundo:**
  - protocolo: 33 testes (as 48 mensagens, versão 14);
  - ilha: 103 de 104, com um teste novo (repassa, conta a quem chega, para, recusa id inventado e ritmo). O que falhou, de rede ruim com 64 jogadores ("a mensagem de chat chega a todos"), **falha igual no último commit**, sem esta mudança; é anterior;
  - API: 2.974 passaram (59 de PostgreSQL pulados nesta rodada). Novos: o menu, as regras do texto e a rota (só a animação da pessoa daquele avatar, não a de outro, não a excluída). **A rota nova não foi testada no PostgreSQL**; o banco local já tinha sido limpo;
  - EditMode 510/512 (o teste do protocolo passou a 48 mensagens e versão 14);
  - autoteste com GPU com **499 verificações**. Um jogador toca, a ilha de verdade repassa, os outros dois veem o corpo fazer o clipe, a repetição passa do fim, parar para todos, uma vez termina sozinha, um item que a plataforma não dá não toca e um gesto interrompe. Também o menu do inventário chama o tocar;
  - fotos: o avatar fazendo a animação e depois parado. O clipe de teste só move um braço; o resto fica na pose do arquivo.
- **Autoteste com GPU (antes da animação):** 494 verificações. Ele abre o menu da pasta, recolhe e expande tudo, copia e cola uma pasta, cola dois itens copiados, abre as propriedades e Dar, anexa no crânio, desativa um gesto, mostra um marco no mapa, usa e grava o céu, exporta uma imagem e aceita uma pasta dada. Nenhuma palavra sai do lugar nas janelas novas.

### Fotos
| | |
|---|---|
| Menu da pasta | ![](fase4-inventory-folder-menu.png) |
| Propriedades da pasta | ![](fase4-inventory-folder-properties.png) |
| Dar a pasta | ![](fase4-inventory-give.png) |
| Anexar em… | ![](fase4-inventory-attach-point.png) |
| Marco no mapa | ![](fase4-inventory-landmark-map.png) |
| Pasta recebida | ![](fase4-offers-folder.png) |
| Menu de uma animação | ![](fase4-inventory-animation-menu.png) |
| Avatar tocando a animação | ![](fase4-animacao-no-mundo.png) |
| Depois de parar | ![](fase4-animacao-parada.png) |

## 6. Não verificado
- **Numa tela, com mouse:** os menus novos numa sessão de verdade.
- **Com duas pessoas:** dar e aceitar uma pasta; tocar uma animação de verdade (feita num programa de animação) e a outra pessoa ver.
- **Produção:** as migrações Phase116 a Phase119 não foram aplicadas e a API não foi implantada.

## 7. Falta
- **Com autorização do dono:** aplicar Phase116, Phase117, Phase118 e Phase119, implantar a API e, **juntos**, implantar a ilha e publicar um cliente obrigatório (protocolo 14).
- **Fases 5 a 7:** arrastar e várias janelas; desempenho; biblioteca e os testes finais.
