# Fase 4: faces de modelos importados (4/12/2026)

| Como veio no arquivo | Pintado por partes |
|---|---|
| ![original](fase-4-modelo-original.png) | ![pintado](fase-4-modelo-pintado.png) |

As imagens são do HDRP de verdade. O modelo é um .glb lido pelo glTFast do mesmo jeito que o jogo lê:
- quatro "pernas" que, no arquivo, são uma malha só, com um material e uma figura;
- um bloco com dois materiais.

Na imagem da direita:
- a perna 1 está vermelha;
- a perna 2 é a face escolhida, com o destaque em ciano;
- a perna 3 está azul, com a figura repetida 3×3;
- a perna 4 continua como veio no arquivo;
- a primeira parte do bloco está verde, mais lisa e metálica, e a outra parte mantém a cor do arquivo.

## Como um modelo vira faces
- **Peça:** cada pedaço de malha com o seu material é uma peça. Na janela ela aparece como "Peça N".
- **Parte:** dentro de uma peça, cada pedaço solto, que não encosta no resto, é uma parte. Por exemplo, as quatro pernas de uma mesa feitas como uma malha só. Na janela aparece como "Peça N, parte M".
  - Pontos repetidos na mesma posição (costuras de textura) não cortam uma parte em duas.
  - Uma peça com mais de 64 pedaços soltos fica sendo uma parte só.
- **Número da face:** `1000 × (peça + 1) + parte`. A parte 0 é a peça inteira. Os números de 0 a 999 continuam sendo as faces das formas básicas, então nada do que já existe muda.
  - Limite: 511 peças por modelo, e a API aceita números até 512000.
- **Camadas:** a aparência é aplicada nesta ordem, uma por cima da outra:
  1. a do objeto inteiro;
  2. a da peça;
  3. a da parte.

  É a mesma ideia das faces de uma forma básica.

## O que mudou
- `World/WorldObjects.ModelFaces.cs` (novo):
  - **Mapa do modelo:** quando o modelo carrega, o jogo monta o mapa de peças e partes.
  - **Pintar uma parte:**
    - A parte ganha um espaço próprio numa cópia da malha.
    - O arquivo original nunca é alterado.
    - Tirar a pintura devolve a malha e os materiais originais, e a cópia é apagada.
  - **Material da parte:**
    - Parte dos materiais do LifeVerse.
    - Começa com o que veio no arquivo: cor, aspereza, metal, brilho próprio, transparência, lados e a figura (que é tingida, não trocada).
    - Os campos da janela mudam só o que a pessoa mexeu: cor, transparência, aspereza, metal, emissão, figura, repetição e deslocamento da figura, mapa de relevo e dois lados.
  - **Clique e destaque:**
    - O clique escolhe a parte que está embaixo do cursor.
    - Só aquela parte acende, com um destaque que não faz sombra.
  - **Sem recarregar:** pintar não lê o modelo de novo. Só a forma (o arquivo e a animação) recarrega o modelo.
- `World/WorldObjects.cs`:
  - O modelo pintado chega pintado para quem entra depois.
  - Um modelo com partes pintadas fica com a versão completa também de longe.
- `UI/BuildEditor.cs`: na ferramenta de face, a parte escolhida acende e a mensagem diz o nome dela.
- `UI/BuildTool/BuildWindow.Texture.cs`: os nomes "Peça N" e "Peça N, parte M".
- `backend/Modules/Assets/MaterialAssets.cs`:
  - Aceita os números de face dos modelos.
  - Recusa número negativo, número com vírgula, número em texto, face sem número e a mesma face duas vezes.
  - O limite de 32 faces por objeto continua até a Fase 7.

## Testes
- `Tests/EditMode/ModelFacesTests.cs` (6, todos passam):
  - **Mapa:** as quatro pernas viram quatro partes, e os dois materiais do bloco viram duas peças. Uma costura não corta a parte.
  - **Pintar uma perna:**
    - A perna é pintada sozinha.
    - O modelo não é lido de novo.
    - A malha do arquivo fica intacta.
    - A perna mantém a figura, tingida.
    - Pintar igual de novo não muda nada.
    - Tirar a pintura devolve tudo como era.
  - **Camadas:** a aspereza do objeto vale em tudo. A peça ganha a sua cor. A outra peça mantém a cor do arquivo. Uma perna sozinha repete a figura.
  - **Clique:** o clique acima de uma perna escolhe essa perna, e só ela acende. Isso continua valendo depois de pintada.
  - **Quem chega depois:** recebe o modelo já pintado.
  - **Números e nomes:** os números das faces e os nomes mostrados na janela.
- `tests/LifeVerse.Api.Tests`: 160 aprovados, entre eles o novo teste de números de face de modelo.
- Suíte EditMode completa: 424 aprovados, 1 ignorado, 0 falhas.

## Limitações conhecidas
- **Modelos com esqueleto:** as roupas e os modelos animados por ossos ainda não são divididos em partes. Só os modelos com malha comum são.
- **Distância:** os níveis de detalhe guardados (LOD) mostram a aparência original. Por isso, um modelo com partes pintadas usa sempre a versão completa.
- **Restaurar original:** o botão para o objeto inteiro vem na Fase 5. Hoje, apagar a pintura de uma face já devolve o original dela.
- **Deploy:**
  - A API precisa de deploy para aceitar os números de face de modelo.
  - A ilha precisa de deploy para o `peerId` da Fase 2.
- **FBX:** a decisão continua pendente. Hoje o jogo lê GLB e glTF.

## Não verificado
- Não testei dentro do jogo com o mouse de verdade, nem com um modelo grande de verdade (milhares de partes). Os testes usam o mesmo caminho de carregar, pintar e clicar que o jogo usa.
