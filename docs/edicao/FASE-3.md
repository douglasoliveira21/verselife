# Fase 3: manipuladores 3D (4/12/2026)

| Girar | Esticar |
|---|---|
| ![anéis](fase-3-aneis.png) | ![alças](fase-3-alcas.png) |

As imagens são do HDRP de verdade. Os anéis e os quadradinhos foram marcados na imagem nos pontos exatos que a ferramenta calcula. Na tela do jogo eles são desenhados pela camada da interface: o anel tem a metade da frente forte e a de trás clara, e os quadradinhos têm contorno.

## O que mudou
- `UI/BuildEditor.Handles.cs` (novo) substitui as três setas que serviam para tudo. Continua sendo o mesmo editor, com o mesmo envio, a mesma trava de edição, o mesmo desfazer e o mesmo arrasto ao vivo para os outros.
  - **Posição:** as três setas de antes (agora com ponta de flecha). Grade e ímã continuam iguais.
  - **Girar:** três anéis em volta da seleção, um por eixo do mundo (vermelho X, verde Y, azul Z).
    - Arrastar ao longo do anel gira em volta daquele eixo, e o ponto agarrado segue o mouse.
    - O passo de giro (Configurações › Construção) continua valendo. Alt solta o passo.
    - O anel nunca fica dentro de um objeto grande.
    - Com vários objetos selecionados, eles giram juntos em volta do meio do grupo. Uma parte cujo pai também está selecionado vai junto com ele.
  - **Esticar:**
    - Um quadradinho colorido em cada face da caixa do objeto (ela gira com ele). Estica naquele lado.
    - Um quadradinho branco em cada canto. Muda o tamanho todo na mesma proporção, até o primeiro lado chegar ao limite de 0,01 ou 64.
    - Com vários objetos, todos crescem juntos em volta do meio do grupo.
  - **"Dos dois lados"** (a caixa da janela, que estava desativada esperando esta fase):
    - Ligada: a face puxada e a oposta se afastam igualmente.
    - Desligada: só a face puxada anda e a face oposta fica parada, mesmo com o objeto girado. Com vários objetos selecionados, estica sempre dos dois lados.
  - A distância puxada é medida em metros de verdade na tela. Num modelo importado, que tem tamanho próprio, a escala muda o quanto precisa para a face andar aquela distância.
  - `ApplyHandle`: uma regra só, usada pela imagem ao vivo durante o arrasto e pelo que é enviado à ilha. O que se vê é o que é salvo.
- `UI/BuildEditor.cs`: as funções antigas de arrastar saíram de lá. A tela passou a chamar `DrawHandles`, e o arrasto ao vivo envia o giro calculado.
- `UI/BuildTool/BuildWindow.Top.cs`: "Dos dois lados" ligada, com explicação ao passar o mouse.

## Campos numéricos
Os campos de posição, tamanho e rotação da aba Objeto já existiam e não mudaram. Eles mostram o valor salvo depois de cada arrasto. Para "uniforme ou independente": os cantos mudam tudo na mesma proporção, e as faces e os campos mudam um eixo só.

## Servidor
Nada mudou no servidor. Cada arrasto vira uma edição comum ("update"), com revisão e trava, e passa pela mesma validação de antes.

## Testes
- `Tests/EditMode/EditHandlesTests.cs` (9, todos passam):
  - **Ferramentas:** cada ferramenta mostra os seus manipuladores (3 setas, 3 anéis, 6 faces + 8 cantos sobre a caixa girada). A ferramenta de face os esconde.
  - **Girar:**
    - Arrastar o anel vertical gira para o lado em que o mouse foi. O passo de 15° vale, e o enviado é igual ao mostrado. Gera um passo de desfazer.
    - Os anéis X e Z giram em volta do eixo do mundo, mesmo com o objeto já girado.
  - **Esticar:**
    - Face com "dos dois lados": puxar 0,5 m dá +1 m de largura, no mesmo lugar.
    - Face de um lado só: +0,5 m, o centro anda 0,25 m e a face oposta não se mexe.
    - A face oposta também fica parada num objeto girado e esticado.
    - O canto dobra o tamanho mantendo a forma. Encolher e crescer param no limite sem deformar.
  - **Vários objetos:** giram e crescem em volta do meio do grupo.
  - **Mover e travas:** a seta ainda move e cai na grade. Um objeto que outra pessoa está editando não pode ser agarrado (a mensagem diz quem é). Clicar longe não agarra nada.
- Suíte EditMode completa: 418 aprovados, 1 ignorado, 0 falhas.

## Não verificado
- Não usado dentro do jogo com o mouse de verdade, nem com duas pessoas ao mesmo tempo. Os testes chamam as mesmas funções de apertar, arrastar e soltar que o jogo chama a cada quadro.
- A imagem marca os pontos calculados. Não é uma captura da camada da interface.
- Objetos com ponto de giro (pivot) fora do centro: esticar de um lado só usa a caixa do modelo, então deve funcionar, mas não testei.
