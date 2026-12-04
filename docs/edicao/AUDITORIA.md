# Edição avançada de objetos (referência Second Life): auditoria (4/12/2026)

Etapa 1 do pedido "Sistema avançado de edição de objetos". Nada foi alterado no código nesta etapa.

## O que já existe e funciona (reaproveitar)

| Área | Onde | Estado |
|---|---|---|
| Menu do botão direito → **Editar** | `UI/GameApp.ObjectMenu.cs:74,88`, ações em `shared/Building/ObjectContextActions.cs` | Abre o modo de construção, a janela em "Editar" e seleciona o objeto (ou o conjunto). |
| Seleção | `UI/BuildEditor.cs` (`Select`, `Press`, `Pick`) | Clique, Shift/Ctrl soma. Pega um "aluguel" no objeto: a ilha avisa os outros "X está editando" e recusa edições deles. |
| Caixa de seleção | `BuildEditor.Draw` | Caixa ciano alinhada ao mundo, desenhada na camada da interface (não mexe em luz nem material). Não gira com o objeto e não tem contorno no objeto. |
| Manipuladores | `BuildEditor.BuildHandles/DragTo/EndDrag`, `GizmoMode` Move/Rotate/Scale | Três setas 2D. Em girar e redimensionar são as mesmas setas com outra ponta: **não há anéis de rotação, nem alças nos cantos, nem escala uniforme pelo manipulador**. Grade, ímã, eixos locais, passo de giro e de escala já existem. Arrasto é mostrado ao vivo para os outros (`SendLiveIfDue`/`ShowLive`). |
| Posição/rotação/tamanho numéricos | `UI/BuildTool/BuildWindow.Object.cs` | Campos X/Y/Z de posição, rotação e tamanho. |
| Duplicar, alinhar, desfazer | `BuildEditor` (Ctrl+D, Ctrl+Z/Y), `BuildWindow.Actions.cs` | Existem. |
| Textura por face (primitivos) | `BuildWindow.Texture.cs`, `WorldObjects.PickFace/FacesOf/MaterialsFor` | Ferramenta "selecionar face", cor, transparência, brilho, textura do inventário ou do sistema, relevo, PBR (aspereza, metal, oclusão, emissão), mídia. Guardado em `materialJson.faces[{index,…}]`. |
| Texturas e inventário | `BuildTextureWindow`, inventário existente | Escolher imagem do inventário com miniatura. |
| Servidor e persistência | API `BuildOperations` (revisão por objeto, `revision_conflict`), ilha repassa `update` a todos | Toda mudança é um `update` com `expectedRevision`; a API guarda `material_json`; os outros recebem. Concorrência: aluguel + revisão. |
| Animação do avatar | `Avatar/SkeletalBody*.cs`, `TwoBoneIk.cs`, gesto "Apontar" | Clipes por estado, gestos sincronizados (`GestureMessage`), IK de duas juntas já usado nas pernas. |
| Partículas | `Avatar/LandingDust.cs`, `World/ObjectEffects.cs` | `ParticleSystem` criado por código; servem de modelo. |
| Modelos importados | `Models/ModelScene.cs` (lê nós, malhas, primitivas, materiais, UV), glTFast desenha | Formatos aceitos no envio: **.glb, .gltf, .dae**. Cada primitiva já é identificada (nó, malha, índice). |

## O que falta (o pedido contra o que existe)

1. **Seleção visual**: contorno no objeto (não existe), caixa que gira com o objeto, pontos de canto.
2. **Mão apontando + partículas**: nada existe. O "Apontar" é um gesto de tempo fixo, sem alvo. Para os outros verem, dá para usar o aviso de aluguel que a ilha já manda ("X está editando o objeto Y"): sem mensagem nova de rede.
3. **Manipuladores 3D**: anéis de rotação, alças de escala nos cantos (uniforme) e de esticar nos lados.
4. **Textura em modelo importado: não existe.** O `materialJson` não é aplicado no modelo do glTFast (só nos primitivos). `FacesOf` devolve vazio para modelo. Precisa:
   - mapear cada **primitiva** (nó + malha + primitiva) e, dentro dela, cada **ilha de triângulos conectados**, para separar uma perna de cadeira mesmo quando as quatro dividem malha e material;
   - id de face estável para modelo (ex.: `p3`, `p3.1`) gravado no mesmo `faces[]`;
   - aplicar os materiais por cima do original sem mexer no arquivo, com cache para não criar material por objeto;
   - submalha nova só para a peça isolada (a malha do arquivo fica intacta).
5. **Painel de textura**: rotação, espelhar, alinhar, copiar/colar face, restaurar original estão marcados "chega numa próxima fase". Repetição e deslocamento hoje valem para o objeto todo, não por face.
6. **Várias faces ao mesmo tempo**: hoje é uma face (`PickedFace`).
7. **FBX e OBJ**: o envio não aceita. OBJ é texto simples e dá para converter para glb como já se faz com .dae. FBX é um formato binário fechado; ler no jogo sem biblioteca nativa é grande e arriscado (não há compilador C++ nesta máquina). Proposta: OBJ sim; FBX fica de fora por ora, pedindo para exportar .glb do Blender/Maya.

## Riscos e limites

- `material_json` tem limite de 32 KB na API: um modelo com centenas de peças editadas uma a uma pode passar. Medir e, se precisar, compactar ou subir o limite (mudança na API, sem migração: a coluna é `jsonb`).
- Não há como testar dois jogos reais nesta máquina sem você (o mesmo limite da física).
- Animação da mão: depende do esqueleto do avatar ter `upper_arm_r/lower_arm_r/hand_r` (o corpo padrão tem).

## Plano em fases (cada fase com testes e relatório, como na física)

1. **Seleção**: contorno no objeto, caixa orientada com cantos, atualiza ao mover/girar/escalar.
2. **Mão e partículas**: braço direito por IK apontando para o objeto, feixe de pontos da mão ao objeto, também nos avatares dos outros (via aviso de edição), volta ao normal ao sair.
3. **Manipuladores 3D**: anéis de rotação, alças de escala uniforme e de esticar.
4. **Faces de modelos importados**: mapa de peças e ilhas, escolher face com o clique, destaque só da face, aplicar materiais do `materialJson` no modelo.
5. **Painel de textura completo**: várias faces, repetição/deslocamento/rotação/espelho por face, copiar/colar, restaurar original, PBR em modelo.
6. **OBJ no envio** (FBX conforme decisão).
7. **Servidor, limite de tamanho, sincronização e testes finais** com o relatório.
