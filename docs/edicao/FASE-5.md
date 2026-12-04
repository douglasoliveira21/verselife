# Fase 5: painel de textura completo (4/12/2026)

| Girar a imagem por face | Duas faces escolhidas ao mesmo tempo |
|---|---|
| ![girar](fase-5-girar-por-face.png) | ![duas faces](fase-5-duas-faces.png) |

As imagens são do HDRP de verdade. Os dois cubos usam a mesma textura do sistema (listras).
- **À esquerda:** o cubo como estava.
- **À direita:**
  - o topo está azul, com a imagem girada 45°;
  - a frente tem a imagem girada 90° (as listras ficaram deitadas);
  - a lateral esquerda está vermelha, espelhada e repetida 2 vezes. Ela fica na sombra, então o espelho é comprovado pelos testes, não pela imagem.
- **Segunda imagem:** o topo e a lateral foram escolhidos juntos (Shift + clique) e acendem ao mesmo tempo.

## O que mudou

### Várias faces ao mesmo tempo
- Com a ferramenta de face, Shift + clique soma uma face às já escolhidas. Shift + clique numa face já escolhida tira essa face.
- Clique sem Shift começa de novo.
- As faces são de um objeto só. Clicar em outro objeto começa de novo.
- Todas as faces escolhidas acendem juntas.
- Qualquer mudança da aba Textura vale para todas as faces escolhidas.
- A janela mostra os valores da última face escolhida. A aba Objeto diz quantas faces estão escolhidas.

### Por face
Passaram a valer por face (antes valiam só para o objeto inteiro):
- repetir na horizontal e na vertical;
- deslocar;
- girar;
- espelhar;
- aspereza, metal e oclusão;
- cor e força do brilho;
- força do relevo;
- os mapas de relevo, ORM e brilho.

Sem face escolhida, cada mudança vale para o objeto inteiro, como antes.

### Girar a imagem ("Rotação (graus)")
- O campo, que estava desativado, agora funciona, de -360° a 360°.
- O material do HDRP não sabe girar uma imagem, então o giro é feito nas coordenadas da imagem da malha, em volta do meio da face.
  - **Forma básica:** o objeto ganha uma malha própria só quando alguma face está girada. Voltar o giro a 0 faz o objeto usar de novo a malha comum.
  - **Modelo importado:** a peça ou parte girada ganha cantos próprios numa cópia da malha. O arquivo nunca é alterado.

### Espelhar
- Duas caixas novas: "Espelhar na horizontal" e "Espelhar na vertical". Elas ficam onde a folha tinha "Alinhar faces planas", que o jogo não tem.
- A imagem corre ao contrário a partir da outra borda, cobrindo a mesma área.
- A API já aceitava essas chaves (`flipU` e `flipV`).

### Copiar, colar e restaurar
- **Botão de cor** (o pequeno ao lado da cor): Copiar cor e Colar cor. A cópia leva a cor, a transparência, o brilho e o brilho total.
- **Botão de textura** (o pequeno ao lado dos canais), com três opções:
  - **Copiar textura:** leva a imagem, os mapas, a repetição, o deslocamento, o giro, o espelho, a aspereza, o metal e os dois lados.
  - **Colar textura:** a face (ou o objeto) que recebe fica exatamente com os valores copiados. Colar uma textura não muda a cor.
  - **Restaurar original** (pede confirmação):
    - Com faces escolhidas, tira o que é só delas.
    - Sem face escolhida, o objeto inteiro volta ao original. Um modelo volta à aparência do arquivo, e uma forma básica volta à superfície padrão.
    - Luz, mídia e animação ficam.
    - Ctrl+Z desfaz.
- A cópia fica guardada durante a sessão, então dá para colar em outro objeto.

### PBR em modelo importado
Aspereza, metal, oclusão, brilho e mapas já valiam no modelo inteiro desde a Fase 4. Agora valem também por peça e por parte.

### Arquivos
- `World/WorldObjects.cs`:
  - `Placement`: repetição, deslocamento e espelho, numa regra só para as texturas do sistema, as imagens do inventário e as imagens dos modelos.
  - `TurnsOf`, e `FromPrim` girando as coordenadas da imagem de cada face.
- `World/WorldObjects.ModelFaces.cs`:
  - `TurnUvs` e `TurnSlot`: o giro por peça e por parte de modelo.
  - `ShowFaces`: o destaque de várias faces.
  - `SurfaceKeys` (antes `LookKeys`), agora também com giro e espelho.
- `UI/BuildEditor.cs`: `PickedFaces` e `ChooseFace` (Shift soma ou tira).
- `UI/BuildTool/BuildWindow.Texture.cs`:
  - as regras de JSON viraram funções puras e testadas: `EditFaces`, `DropFaces`, `SurfaceOf`, `Kept`, `Paste` e `Restore`;
  - o menu de copiar, colar e restaurar;
  - as caixas de espelho;
  - os campos por face.
- `UI/BuildTool/BuildWindow.Top.cs`: o texto com o número de faces escolhidas.

## Servidor
Nada mudou. `uvRotation`, `flipU` e `flipV` já passavam pela validação da API, e as edições continuam sendo um "update" comum, com revisão e trava.

## Testes
- `Tests/EditMode/SurfacePanelTests.cs` (5, todos passam):
  - **Várias faces:**
    - Shift soma e tira faces.
    - Clique sem Shift começa de novo.
    - Outro objeto começa de novo.
    - Tirar o objeto da seleção esvazia a escolha.
    - Três faces acendem juntas, e nada além delas.
  - **Mudança em várias faces:** vale para cada face escolhida (uma entrada por face) e não mexe nas outras faces nem no objeto.
  - **Copiar e colar:**
    - Copiar leva o que a face mostra: o que é do objeto mais o que é só da face.
    - A cor e a textura são cópias separadas.
    - Colar substitui só aquelas chaves.
  - **Restaurar original:** com faces, só elas voltam. Sem face, a aparência inteira sai, e luz, mídia e animação ficam.
  - **Forma básica:**
    - A face espelhada tem a repetição ao contrário, a partir da outra borda.
    - A face girada tem as coordenadas giradas um quarto de volta em volta do meio da face. As outras faces ficam iguais.
    - Voltar o giro a 0 faz o cubo usar de novo a malha comum.
- `Tests/EditMode/ModelFacesTests.cs` (+1, total 7):
  - Uma perna do modelo gira a imagem com cantos próprios: um quarto de volta em volta do meio daquela perna.
  - Os cantos que as outras pernas usam ficam como no arquivo.
  - Outra perna espelha a imagem do próprio arquivo.
  - Tirar a pintura devolve a malha do arquivo.
- Suíte EditMode completa: 430 aprovados, 1 ignorado, 0 falhas.

## Limitações conhecidas
- **Girar:**
  - O mapa de relevo gira junto com a imagem. O reflexo usa tangentes recalculadas.
  - A mídia (imagem ou vídeo da internet) não gira.
- **Ainda indisponíveis na folha:** "Repetições por metro", "Alinhar faces planas" e o botão "Alinhar".
- **Limite de faces:** o limite de 32 faces por objeto continua até a Fase 7.
- **Materiais PBR do inventário:** salvar e editar um material PBR como item do inventário continua dependendo de mudança na API.

## Não verificado
- Não testei dentro do jogo com o mouse de verdade (Shift + clique, os menus de copiar e colar). Os testes chamam as mesmas funções que o clique e os botões chamam.
- A janela de construção inteira não é montada nos testes. As regras dela foram separadas em funções puras, e essas estão testadas.
