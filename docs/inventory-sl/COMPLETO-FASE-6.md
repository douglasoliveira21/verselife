# Inventário completo, fase 6: desempenho (10/12/2026)

Esta fase segue a [auditoria 2](AUDITORIA-2.md), parte 14 ("Desempenho"). Não há migração nem rota nova. O único ajuste na API: o código da lista de pastas (`ListFoldersAsync`) passou de privado a público para o teste chamá-lo; a rota e a resposta não mudaram. **Nada foi commitado nem implantado.**

## 1. Como estava (medido no código)
- A árvore "Meu inventário" era um `ScrollView` com **um elemento por linha**. Cada linha tinha uns 6 elementos (a linha, a seta ou o espaço, a figura, o nome, o texto ao lado). Todas as linhas abertas eram criadas, vistas ou não: uma pasta de 3.000 itens toda aberta dava cerca de 18 mil elementos.
- As pastas vinham em páginas de 50, com "Ver mais" clicado a cada página.
- Cada `inventory_changed`, e cada mudança feita na própria janela, **apagava a árvore inteira e a montava de novo**. As linhas sumiam e voltavam aos poucos, conforme as respostas chegavam. Uma pasta já rolada voltava à primeira página, e a rolagem era posta de volta depois de 350 ms.
- Não havia miniatura de nada no inventário.

## 2. O que mudou

### Árvore virtualizada
- **A árvore virou dados** (`UI/InventoryTreeModel.cs`):
  - cada linha é um `TreeLine`;
  - cada parte que se preenche sozinha (o conteúdo de uma pasta aberta, da lixeira, da roupa atual) é um `TreeNode`;
  - o `TreeModel` guarda tudo isso e o que se sabe de cada linha: o tipo, o que o servidor disse e como ela abre.
- **A tela é um `ListView` de linhas da mesma altura (30 px).** Ele cria só as linhas que cabem na tela, mais algumas de folga, e as reaproveita ao rolar.
  - Medido no autoteste: com a pasta de 2.500 itens aberta (2.511 linhas), a lista tem **12 elementos de linha**.
  - Pular para pontos quaisquer da lista leva em média 19 ms por quadro (pior 24 ms). Isso é o quadro inteiro do jogo, com a ilha desenhada.
- **O que já existia continua:**
  - seleção com Ctrl e Shift;
  - setas do teclado (a lista rola até a linha escolhida);
  - arrastar para pastas, lixeira, mundo, avatar e outra janela;
  - menus do botão direito e duplo clique;
  - etiqueta "vestido" e direitos que faltam;
  - as três janelas.
- As respostas que chegam para uma pasta já fechada, ou para uma árvore já trocada, não entram em lugar nenhum. A árvore antiga deixava essas respostas aparecerem embaixo de uma pasta fechada.

### Páginas
- Cada pasta pede **100 itens por vez**, o máximo do servidor.
- **A página seguinte chega sozinha** quando o fim da lista aparece na tela. "Ver mais" continua como botão.
- Medido no autoteste: a primeira página aparece em 92 ms; rolando até o fim, as 25 páginas chegam em menos de 1 s.

### Atualização incremental
- Uma mudança no servidor (`inventory_changed`, de outra sessão ou de outra janela) ou na própria janela não apaga mais a árvore:
  1. ela é lida de novo num **modelo novo**, ao lado do que está na tela;
  2. **todas as páginas que estavam abertas** são pedidas juntas, cada uma no seu lugar;
  3. quando chega a última resposta (ou depois de 6 s), o modelo novo **toma o lugar do antigo de uma vez**.
- Por isso as linhas não piscam, a rolagem fica no mesmo lugar e a seleção fica. Um item escolhido que sumiu sai da seleção.
- Trocar de aba, buscar e abrir a lixeira pelo botão mostram o novo na hora, como antes.

### Miniaturas
- As **propriedades ao lado da árvore** mostram a imagem de uma **textura ou foto** de até 8 MB.
- A imagem é baixada uma vez, reduzida a no máximo 128 px e guardada num cache das 64 usadas por último (`UI/ThumbnailCache.cs`). A mais antiga é liberada da memória.
- Escolher o item de novo, nesta ou em outra janela, usa a imagem guardada. Vários pedidos da mesma imagem enquanto ela chega fazem um download só.
- A redução é feita no processador, então funciona também sem placa de vídeo, como nos testes.

### Correção de layout
- Com a lista nova e as propriedades ao lado, a parte do meio não encolhia: as abas ficavam por cima da busca e a barra de baixo era cortada. Isso apareceu na foto do autoteste.
- Agora a busca, as abas e a barra de baixo não encolhem; só a parte do meio cede espaço. O autoteste confere isso.

## 3. Banco
- Nenhuma migração.
- O índice `(dono, pasta, apagado)` dos itens já existia e é o que a página de uma pasta usa.

## 4. Como foi verificado
- **PostgreSQL real** (`InventoryScalePostgresTests`, novo):
  - **Montagem:** 5.000 itens, 61 pastas (20 no alto e 40 dentro delas) e 200 links. Uma pasta tem 3.000 itens, 1.500 estão espalhados e 500 estão soltos.
  - **O que o teste confere:**
    - as contagens de cada pasta, incluindo a de links;
    - as 30 páginas de 100 da pasta grande, sem repetir nem perder item;
    - a ordem por nome numa página do meio;
    - os soltos, a busca, os recentes e os links.
  - **Tempos, rodando sozinho:**
    - pastas com as contagens: 82 ms;
    - página de 100: média de 18 ms, pior de 30 ms;
    - busca: 32 ms;
    - 200 links: 9 ms.
  - **Tempos, com a suíte inteira:** o percentil 90 das páginas fica em 47 ms. A pior página pode passar de 4 s quando outro teste de carga usa o mesmo banco. Por isso o teste exige o percentil 90 abaixo de 1 s e a média abaixo de 400 ms, e só mostra a pior.
  - **Testes de carga em sequência:** o teste novo e o de carga da busca (`SearchPostgresTests`) passaram a ser uma coleção do xUnit, `PostgreSQL com carga`, para não rodarem ao mesmo tempo.
- **API inteira com PostgreSQL real:** 3.033 de 3.034.
  - A que falha é o teste de carga da busca com 30 pessoas ao mesmo tempo (`SearchPostgresTests.EightThousand…`). Ele passa sozinho (31 s) e já falhava assim na suíte inteira nas fases anteriores.
- **Ilha:** 104 de 104.
- **EditMode:** 522 de 524 (as 2 de sempre ficam de fora por precisar de tela). Os 7 testes novos de `InventoryTreePerformanceTests`:
  - as linhas na ordem em que se veem, qualquer que seja a ordem das respostas;
  - uma pasta fechada esquece as suas linhas, e uma resposta atrasada não entra;
  - 10.050 linhas em ordem em menos de meio segundo, e de novo em menos de 25 ms;
  - o elemento de uma linha que não é linha ("Ver mais") é feito uma vez só;
  - o cache guarda as últimas usadas e libera a mais antiga;
  - quais itens têm miniatura;
  - a imagem grande fica pequena, e a pequena fica como está.
- **Autoteste com GPU:** passou com 507 verificações. As novas, com uma pasta de 2.500 itens servida pelo stub:
  - abrir a pasta mostra a primeira página de 100 sem criar uma linha por item;
  - rolar até o fim traz as 25 páginas sozinho, sem repetir;
  - com tudo aberto, a lista continua com as linhas da tela;
  - pular 40 vezes para pontos quaisquer não pesa;
  - uma mudança do servidor relê a árvore e a troca **uma vez só**; enquanto relê, a árvore na tela não perde nenhuma linha; depois as 25 páginas estão de volta e a rolagem está no mesmo lugar;
  - a miniatura da textura aparece nas propriedades, pequena e baixada uma vez; escolher de novo usa a guardada;
  - a busca, as abas e a barra de baixo ficam inteiras com as propriedades ao lado.
- **Fotos** (nesta pasta):
  - `fase6-pasta-com-2500-itens.png`: a pasta "Muitos itens" aberta, com a miniatura da textura nas propriedades ao lado;
  - `fase6-arvore.png`: a árvore de sempre (pastas, links, itens), desenhada pela lista nova.

## 5. O que falta
- **Ver numa tela, com mouse:**
  - rolar com a roda do mouse uma pasta de milhares de itens numa sessão real;
  - a miniatura de uma textura de verdade, enviada por upload.
- **Implantação:** esta fase muda o jogo e, na API, só um teste. Ela vai junto com o cliente obrigatório da fase 4 (protocolo 14), com a autorização do dono.
- **Fase 7:** biblioteca e testes finais.
