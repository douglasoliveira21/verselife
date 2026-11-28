# Importação de assets: protótipos da Fase 2 (aprovados)

**Aprovados pelo dono em 28/11/2026, como estão:** a organização das janelas, o menu "Construir" com o "+" do inventário, as nove extensões e a proposta para telas baixas. Preços, bibliotecas, limites e mudanças de API e banco **não** fazem parte desta aprovação: ver o [projeto da infraestrutura](../asset-upload-infrastructure.md). As capturas guardam o aviso "para aprovação" do momento em que foram feitas.

Feitos em UI Toolkit, dentro da Unity, em 28/11/2026. **A interface do jogo não mudou** e o `Theme.uss` não foi alterado por esta fase: o protótipo fica em `unity/UnityClient/Assets/LifeVerse/Prototypes/AssetUpload/` e só existe no editor (não entra no jogo gerado).

**Nada aqui funciona ainda:** os controles não respondem, nada é enviado e os **preços, pesos, limites e nomes de método são exemplos** que esperam a sua decisão. As posições vêm do [mapa de coordenadas](../asset-upload-coordinate-map.json).

## Capturas (1920 × 1080)

| Nº | Estado | Captura | Comparativo |
|--:|---|---|---|
| 1 | Menu principal de envio | [captura](01-menu.jpg) | [lado a lado](comparativos/01-menu.png) |
| 2 | Malha: nível de detalhe | [captura](02-malha-lod.jpg) | [lado a lado](comparativos/02-malha-lod.png) |
| 3 | Malha: física | [captura](03-malha-fisica.jpg) | [lado a lado](comparativos/03-malha-fisica.png) |
| 4 | Malha: opções de envio | [captura](04-malha-opcoes.jpg) | [lado a lado](comparativos/04-malha-opcoes.png) |
| 5 | Malha com rigging | [captura](05-malha-rigging.jpg) | [lado a lado](comparativos/05-malha-rigging.png) |
| 6 | Malha com materiais | [captura](06-malha-materiais.jpg) | [lado a lado](comparativos/06-malha-materiais.png) |
| 7 | Arestas (wireframe) | [captura](07-malha-arestas.jpg) | [lado a lado](comparativos/07-malha-arestas.png) |
| 8 | Colisores | [captura](08-malha-colisores.jpg) | [lado a lado](comparativos/08-malha-colisores.png) |
| 9 | Peso e preço calculados | [captura](09-malha-custo.jpg) | [lado a lado](comparativos/09-malha-custo.png) |
| 10 | Animação | [captura](10-animacao.jpg) | [lado a lado](comparativos/10-animacao.png) |
| 11 | Repetição | [captura](11-animacao-repeticao.jpg) | [lado a lado](comparativos/11-animacao-repeticao.png) |
| 12 | Animação no avatar | [captura](12-animacao-avatar.jpg) | [lado a lado](comparativos/12-animacao-avatar.png) |
| 13 | Imagem | [captura](13-imagem.jpg) | [lado a lado](comparativos/13-imagem.png) |
| 14 | Textura com transparência | [captura](14-textura-transparencia.jpg) | [lado a lado](comparativos/14-textura-transparencia.png) |
| 15 | Textura num objeto | [captura](15-textura-objeto.jpg) | [lado a lado](comparativos/15-textura-objeto.png) |
| 16 | Som | [captura](16-som.jpg) | [lado a lado](comparativos/16-som.png) |
| 17 | Material PBR | [captura](17-material.jpg) | [lado a lado](comparativos/17-material.png) |
| 18 | Envio em lote (fila) | [captura](18-lote.jpg) | [lado a lado](comparativos/18-lote.png) |
| 19 | Confirmação do preço | [captura](19-confirmacao.jpg) | [lado a lado](comparativos/19-confirmacao.png) |
| 20 | Envio em andamento | [captura](20-progresso.jpg) | [lado a lado](comparativos/20-progresso.png) |
| 21 | Envio concluído | [captura](21-concluido.jpg) | [lado a lado](comparativos/21-concluido.png) |
| 22 | Envio com erro | [captura](22-erro.jpg) | [lado a lado](comparativos/22-erro.png) |

Os estados 2, 10, 13 e 17 também em 1280 × 720, 1366 × 768, 2560 × 1440, 3840 × 2160, 2560 × 1080 e 5120 × 1440, na pasta [resolucoes](resolucoes/).

## Sobre os comparativos

À esquerda **não há uma captura do Second Life**: é a janela original **reconstruída pelas coordenadas dos arquivos**, em cinza e com os textos em inglês. O que o visualizador desenha por código (a prévia 3D, a imagem) aparece só como área marcada. Para comparar com o programa de verdade faltam capturas do visualizador em tamanho real: instalado nesta máquina ou enviadas por você. Os estados 1, 18 e 20 a 22 não têm janela correspondente no original.

## O que é real nas prévias e o que não é

| Real (renderizado ou lido na hora da foto) | Exemplo |
|---|---|
| Banco feito em código, em quatro resoluções de malha; contagens de triângulos, vértices e medidas dele | Os quatro níveis **não** saíram de um simplificador |
| Corpo do jogo com esqueleto (73 juntas lidas do arquivo) e as animações "parado" e "andando" do jogo | Mostrado como manequim, porque o corpo não tem roupa própria; os nomes de arquivo e os ajustes da animação |
| Arestas, cascos e juntas desenhados a partir da geometria | Os cascos são as próprias peças do banco: **não há decomposição convexa** |
| Texturas, material numa esfera, imagem transparente criada em código | Dados do painel de canais, exceto tamanho e dimensões |
| Forma de onda, duração e taxa de um MP3 do jogo | Preços, pesos, estados da fila, progresso e erros |

## O que muda em relação ao original

| Adaptação | Motivo |
|---|---|
| Janelas na escala 1,45, centralizadas (modelo 1421 × 906, animação 406 × 945, imagem 435 × 728, material 387 × 990) | A mesma do editor de construção |
| Caixas de marcar com 22 px, campos numéricos de 23 a 29, listas de 27 a 30, textos com 19 ou mais | Leitura; crescem em torno do centro do original |
| Botão "Procurar…" dos níveis mais estreito e contagem de triângulos 8 px à direita | No original os dois se sobrepõem 7 px |
| Texto final da animação e "Cancelar" do material terminam na borda da janela | No original passam 3 a 5 px |
| Física como na compilação oficial (com Havok): análise e passo 3; sem "Close Holes" | "Close Holes" é da outra biblioteca; a do LifeVerse não foi escolhida |
| Confirmação em lote sem barra de título | Como no original |
| Material rola e mantém os botões parados embaixo | A janela inteira (1302) não cabe em 1080 |
| Letras, cores, cantos e ícones do LifeVerse; textos em português; "VC$" | Identidade |
| Não há barra de menus: menu "Construir" e botão "+" do inventário | Proposta a aprovar |

## Telas baixas

Em 1280 × 720 e 1366 × 768 as janelas de modelo, animação e material não cabem. No original a janela de modelo não encolhe abaixo do tamanho inicial; a proposta aqui é: a prévia 3D encolhe, a parte das abas (modelo) e os canais (material) rolam, e os botões e pesos ficam sempre visíveis. As medidas estão no [relatorio.txt](relatorio.txt).

## Extensões do LifeVerse (marcadas em vermelho nas capturas)

Nenhuma existe no Second Life. Diga quais entram:

1. "Textura" no menu de envio.
2. Ferramentas da câmera na prévia do modelo (restaurar, centralizar, luz, grade, eixos).
3. Painel de materiais ao lado da janela de modelo.
4. Canais, zoom e dados da imagem; ver a textura em formas.
5. Trecho repetido marcado na linha do tempo da animação.
6. Ouvir o som antes de enviar, com forma de onda (e aceitar MP3 e OGG).
7. Prévia 3D do material.
8. Fila de envio em lote com estado e progresso por arquivo.
9. Janelas de progresso (16 etapas), concluído e erro.

## Perguntas que a aprovação respondeu (a 5 continua aberta)

1. Se a organização das janelas está aprovada.
2. Onde ficam o menu "Construir" e o "+" do inventário.
3. Quais extensões entram.
4. A proposta para telas baixas.
5. Para a Fase 3, as decisões D1 a D4 da [matriz de fidelidade](../asset-upload-feature-parity.md): preços, bibliotecas e mudanças de API e banco.

## O que não está nos 22 estados

- Janelas do mapa sem captura: animação `.anim` (nome, descrição e dois botões), permissões padrão e pastas de destino.
- Na janela de modelo, 40 controles condicionais: a aba Registro, o limite por erro, arquivos nos níveis médio a mínimo, os botões de cancelar a análise, os avisos de juntas e de permissão e o painel da outra biblioteca de decomposição (lista no [relatorio.txt](relatorio.txt)).
- Mensagens de animação ou imagem ilegível.

## Como refazer

```text
Unity.exe -projectPath unity/UnityClient -executeMethod LifeVerse.Unity.EditorTools.EditorChecks.Play -lifeverse-editor-run saida.log -lifeverse-upload-prototypes <pasta>
```

Com a janela do editor aberta (sem `-batchmode`). O relatório aponta janelas fora da tela, componentes fora da janela ou sobrepostos e textos cortados.
