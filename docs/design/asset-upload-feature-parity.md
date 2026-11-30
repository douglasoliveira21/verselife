# Importação e upload de assets: matriz de fidelidade funcional

Fase 1 (pesquisa e auditoria), 28/11/2026. A fase não implementou nada nem alterou interface, API, banco ou armazenamento. Depois dela, no mesmo dia, o achado 1 foi corrigido e a infraestrutura de envio da Fase 3 foi feita e implantada (ver o [projeto](asset-upload-infrastructure.md)). As coordenadas estão em [asset-upload-coordinate-map.md](asset-upload-coordinate-map.md) e [.json](asset-upload-coordinate-map.json). As linhas da janela de modelo foram atualizadas na Fase 4.

## Referência analisada

- Visualizador oficial `secondlife/viewer`, tag `Second_Life_Release#e960123-26.4`, commit `e960123230d521e8557a9582100bebcac36a7ca2` (LGPL-2.1). Firestorm não foi usado. Daqui saíram medidas, nomes, limites e comportamentos; nenhum código foi copiado.
- Nem todo nome sugerido na especificação existe assim nesta versão. A janela de animação são duas (`floater_animation_bvh_preview.xml` e `floater_animation_anim_preview.xml`); `LLFloaterSoundPreview` e `LLFloaterAnimPreview` são declaradas em `llfloaternamedesc.h`, não em arquivos próprios; `lluploadfloater.cpp` e `lluploadfloaterobservers.cpp` não apareceram no levantamento. O registro das janelas está em `llviewerfloaterreg.cpp`.
- Principais arquivos consultados (em `indra/newview/`, salvo indicação): `menu_viewer.xml`, `menu_inventory.xml`, `menu_inventory_add.xml`, `floater_model_preview.xml`, `floater_animation_bvh_preview.xml`, `floater_animation_anim_preview.xml`, `floater_image_preview.xml`, `floater_sound_preview.xml`, `floater_bulk_upload.xml`, `floater_material_editor.xml`, `floater_perms_default.xml`, `panel_preferences_uploads.xml`, `llfloatermodelpreview.cpp`, `llmodelpreview.cpp`, `llfloaterbvhpreview.cpp`, `llfloaterimagepreview.cpp`, `llfloaternamedesc.cpp`, `llcharacter/llbvhloader.cpp`, `llfloaterbulkupload.cpp`, `llmaterialeditor.cpp`, `llmeshrepository.cpp`, `llviewermenufile.cpp`, `llfilepicker.cpp`, `llviewerfloaterreg.cpp`, `llprimitive/llmodelloader.cpp`, `llprimitive/lldaeloader.cpp`, `llprimitive/llmodel.cpp`, `llui/llresizehandle.h`.
- **Wiki e base de conhecimento:** consultadas só pelos resumos de uma busca; a página de conhecimento que tentei abrir pede verificação anti-robô, que não contornei. Onde discordam do visualizador, vale o código: som de até 10 s na [base de conhecimento](https://community.secondlife.com/knowledgebase/english/uploading-assets-r75/) contra 30 s nas constantes desta versão; animação de até 30 s na [wiki](https://wiki.secondlife.com/wiki/How_to_create_animations) contra 60 s; malha só em `.dae` nas páginas antigas contra `dae`, `gltf` e `glb` no seletor atual. Segundo os mesmos resumos, enviar malha na grade principal exige dados de pagamento e aceite dos termos de propriedade intelectual ([Mesh/Prerequisites](https://wiki.secondlife.com/wiki/Mesh/Prerequisites)), e as taxas variam com a assinatura. São regras do serviço, não da interface, e não foram adotadas aqui.

## Como ler a matriz

- **Existe no LifeVerse:** Sim, Parcial ou Não.
- **Estado:** *Existente* (faz o que a referência faz), *Parcial*, *Ausente*, *Bloqueado* (depende de uma decisão sua, indicada em D1–D10), *Extensão exclusiva do LifeVerse* (não existe na referência; a coluna "Existe" diz se já há algo) ou *Não aplicável*.
- **Evidência:** `arquivo:linha`. `B/` = `backend/`, `U/` = `unity/UnityClient/Assets/LifeVerse/`, `S/` = visualizador (`indra/newview/` salvo indicação). "Busca vazia" quer dizer que procurei no código e não achei; não é prova de inexistência.
- Os comportamentos do LifeVerse foram **lidos no código**, não exercitados nesta fase.

## Resumo

144 linhas. Das 21 implementadas, 17 são da Fase 4 (28/11/2026) e têm a API implantada em 28/11/2026 e o jogo só no código, sem instalador; as 4 anteriores são do servidor, implantado no mesmo dia. Nenhuma passou pela fase de validação.

| Área | Existente | Parcial | Ausente | Bloqueado | Extensão | Não aplicável | Implementado |
|---|---|---|---|---|---|---|---|
| 1. Menu de importação | 0 | 5 | 4 | 0 | 1 | 0 | 0 |
| 2. Modelos 3D | 3 | 1 | 1 | 0 | 4 | 0 | 5 |
| 3. Nível de detalhe | 0 | 0 | 0 | 3 | 1 | 0 | 7 |
| 4. Física | 0 | 4 | 1 | 3 | 0 | 0 | 0 |
| 5. Opções, rigging, custo | 1 | 5 | 3 | 1 | 4 | 0 | 5 |
| 6. Animações | 0 | 9 | 7 | 0 | 5 | 0 | 0 |
| 7. Imagens e texturas | 3 | 4 | 4 | 1 | 4 | 1 | 0 |
| 8. Sons | 3 | 3 | 2 | 1 | 3 | 0 | 0 |
| 9. Materiais e lote | 1 | 1 | 5 | 0 | 2 | 0 | 1 |
| 10. Inventário, servidor, construção | 7 | 9 | 1 | 0 | 2 | 0 | 3 |
| **Total** | **18** | **41** | **28** | **9** | **26** | **1** | **21** |

Os dados de produção ainda não foram conferidos para o achado 1.

## 1. Menu de importação

| Funcionalidade | Localização no Second Life | Comportamento original | Existe no LifeVerse | Implementação necessária | Dependências | Estado | Evidência |
|---|---|---|---|---|---|---|---|
| Menu Upload no menu Construir | Build › Upload (`menu_viewer.xml`) | Imagem, Som, Animação, Modelo, Material, Lote | Parcial: botões soltos em várias janelas; no Construir só "Importar modelo…" | Menu único com os seis itens e os custos | Cotação no servidor | Parcial | `U/UI/BuildTool/BuildWindow.Actions.cs:32`, `U/UI/MoreWindows.cs:73`, `U/UI/AvatarStudioWindow.cs:115` |
| Upload pelo inventário | "+" › Upload (`menu_inventory_add.xml`) | Os mesmos seis itens | Não (o inventário só envia pacotes) | Submenu no inventário com a pasta atual como destino | Menu Upload | Ausente | busca por `Uploads.` em `U/UI/InventoryManagerWindow.cs` vazia |
| "Importar textura" separado de imagem | — (imagem e textura são o mesmo asset) | Uma só opção: Image | Não | Se aprovado, um atalho que abre a janela de imagem já com o tipo "textura"; sem duplicar arquivo | D8 | Extensão exclusiva do LifeVerse | `S/menu_viewer.xml` |
| Itens desligados sem permissão | `File.EnableUpload*` | Menu desliga conforme conta e região | Parcial: a rota de capacidades existe | Menu consultando a rota | Janelas | Parcial | `B/Modules/Assets/Uploads/UploadEndpoints.cs` |
| Custo visível no menu | "Sound (L$[COST])…" | Preço no próprio item | Parcial: o servidor informa os preços; o menu ainda não existe | Menu mostrando o preço | Janelas; valores seus | Parcial | `B/Modules/Assets/Uploads/UploadEndpoints.cs` |
| Atalhos Ctrl+U (imagem) e Ctrl+Alt+U (modelo) | `menu_viewer.xml` | Abrem o seletor | Não | Registrar em `KeyBindings` | Menu Upload | Ausente | `U/Avatar/KeyBindings.cs` |
| Seletor de arquivos no jogo compilado | `llfilepicker.cpp` | Diálogo do sistema com filtro por tipo | Parcial: janela "Abrir" do Windows com filtro por tipo, um arquivo por vez (a lista do jogo fica só para quando ela falha) | Seleção múltipla | — | Parcial | `U/UI/FileChooser.cs`, `U/UI/WindowsFileDialog.cs` |
| Pastas de destino por tipo | Preferências › Uploads (`panel_preferences_uploads.xml`) | Pasta padrão para imagem, som, animação, modelo, material | Não: o item cai na raiz | Preferência por conta e `folderId` no envio | API de envio | Ausente | `B/Modules/Assets/AssetEndpoints.cs:36` |
| Permissões padrão dos envios | `floater_perms_default.xml`, linha Uploads | Próximo dono copia/modifica/transfere, grupo, todos | Não: todo envio nasce com todos os direitos | Preferência aplicada pelo servidor | API de envio | Ausente | `B/Data/Entities.cs:680-684` |
| Nome (63) e descrição (127) na janela | Todas as janelas de envio | Nome começa com o do arquivo; título da janela é o arquivo | Parcial: nome tirado do arquivo no servidor (até 160); descrição sempre vazia e sem edição | Campos na janela, no envio e no item | API de envio e de item | Parcial | `B/Modules/Assets/AssetEndpoints.cs:36`, `:13` |

## 2. Modelos 3D (janela, formatos e visualização)

| Funcionalidade | Localização no Second Life | Comportamento original | Existe no LifeVerse | Implementação necessária | Dependências | Estado | Evidência |
|---|---|---|---|---|---|---|---|
| Janela Upload Model (5 abas + prévia) | `floater_model_preview.xml` (980 × 625, redimensionável) | Abas à esquerda, prévia à direita, pesos e preço embaixo | Sim | Comparar com o visualizador em tela | Protótipo aprovado | Implementado | `U/UI/Upload/ModelUploadWindow.cs` |
| COLLADA `.dae` | `llfilepicker.cpp`; `lldaeloader.cpp` | Aceito | Sim: converte para glTF no cliente, com pele e animações; DTD e entidades externas recusados | Ligar à janela nova | — | Existente | `U/Models/ColladaConverter.cs:33` |
| glTF / GLB | `llviewermenufile.cpp`; `llmodelpreview.cpp:795` | Aceitos | Sim: só arquivos autocontidos (o cliente empacota) | — | — | Existente | `U/Models/GltfUploadPackager.cs`, `B/Modules/Assets/AssetStorage.cs:41` |
| FBX | — | Não aceito | Não | Biblioteca nativa | D5 | Extensão exclusiva do LifeVerse | busca vazia |
| OBJ | — | Não aceito | Não | Leitor próprio em C# (sem dependência) | D8 | Extensão exclusiva do LifeVerse | busca vazia |
| Prévia 3D real | `preview_panel` | Renderiza o modelo a cada mudança | Sim | — | — | Implementado | `U/UI/Upload/ModelStage.cs` |
| Orbitar, aproximar, deslocar | `llfloatermodelpreview.cpp:887-948` | Arrastar orbita (com modificador desloca); roda aproxima | Sim, com mouse e teclado | Conferir com mouse de verdade | — | Implementado | `U/UI/Upload/ModelStage.cs` |
| Centralizar e restaurar câmera | — (sem botão no XML) | — | Não | Botões discretos | D8 | Extensão exclusiva do LifeVerse | `S/floater_model_preview.xml` |
| Mostrar arestas (wireframe) e texturas | `show_edges`, `show_textures` | Liga e desliga | Sim | — | Shader próprio | Implementado | `U/UI/Upload/ModelStage.cs` |
| Mostrar física, pesos de pele, juntas | `show_physics`, `show_skin_weight`, `show_joint_positions`, `show_joint_overrides` | Sobrepostos ao modelo | Parcial: falta mostrar juntas trocadas | Depende das posições de juntas | Física e rigging | Parcial | `U/UI/Upload/ModelStage.cs` |
| Afastar cascos | `physics_explode` (0–3) | Só com a física visível | Não: o controle aparece apagado | Deslocar cada casco do centro | Decomposição | Ausente | `U/UI/Upload/ModelUploadWindow.Model.cs` |
| Iluminação, grade e eixos | — | — | Sim | — | D8 | Extensão exclusiva do LifeVerse | `U/UI/Upload/ModelStage.cs` |
| Escolher o LOD mostrado | `preview_lod_combo` | High a Lowest | Sim | — | LODs | Implementado | `U/UI/Upload/ModelUploadWindow.Model.cs` |
| Prévia isolada do mundo e liberada ao fechar | janela própria | Recursos da janela | Sim | — | — | Existente | `U/UI/Upload/ModelStage.cs` |

## 3. Nível de detalhe (LOD)

| Funcionalidade | Localização no Second Life | Comportamento original | Existe no LifeVerse | Implementação necessária | Dependências | Estado | Evidência |
|---|---|---|---|---|---|---|---|
| Quatro níveis High, Medium, Low, Lowest | aba Level of Detail | Uma linha por nível | Sim: guardados com a versão do modelo | Instalador novo | API e banco | Implementado | `B/Modules/Assets/AssetLevels.cs`, `shared/Building/ModelLevels.cs` |
| Carregar arquivo por nível | `lod_file_*`, `lod_browse_*` | Cada nível aceita um arquivo | Sim | Instalador novo | Formato do asset (D4) | Implementado | `U/UI/Upload/ModelUploadWindow.Send.cs`, `B/Modules/Assets/Uploads/UploadStores.cs` |
| Gerar: automático, preciso, solto | `lod_source_*` (meshoptimizer, `llmodelpreview.cpp:46`) | Três modos de simplificação | Parcial: agrupamento de vértices, só a partir de 3.000 triângulos, sem pesos de pele | Simplificador por colapso de arestas, com atributos | D3 | Bloqueado | `U/World/MeshSimplifier.cs:11-22` |
| Usar o nível de cima | "Use LoD above" | Disponível menos no High | Sim, na janela | Guardar com os níveis | LODs | Implementado | `U/UI/Upload/ModelUploadWindow.Model.cs` |
| Limite por triângulos ou por erro | `lod_mode_*`, `lod_triangle_limit_*`, `lod_error_threshold_*` | Passo 10; erro até 100 | Não | Alimentar o simplificador | D3 | Bloqueado | `S/floater_model_preview.xml` |
| Recalcular normais e ângulo | `gen_normals`, `crease_angle` | 0–180, padrão 75 | Sim, na cópia enviada | — | — | Implementado | `U/Models/GlbFile.cs` |
| Tabela por nível (triângulos, vértices, estado) | `*_triangles`, `*_vertices`, `*_status` | Atualiza após cada geração | Sim | — | LODs | Implementado | `U/UI/Upload/ModelUploadWindow.Model.cs` |
| Colunas de submeshes e materiais por nível | — | Não mostra | Não | Colunas extras | D8 | Extensão exclusiva do LifeVerse | `S/floater_model_preview.xml` |
| Pesos de pele em níveis gerados | `llmodelpreview.cpp:2131` | Copia os pesos do ponto mais próximo | Não | Preservar ou transferir pesos | D3 | Bloqueado | `U/World/MeshSimplifier.cs` |
| Conferir materiais entre níveis | `lod_status_message_text` | Erro quando os níveis não batem | Sim: na janela e no servidor, pela mesma regra | Instalador novo | LODs | Implementado | `shared/Building/ModelLevels.cs` |
| LOD em jogo | motor do visualizador | Escolhe pela distância e tamanho | Sim: o nível guardado pela distância; sem níveis, a malha leve feita em jogo | O Alto ainda é sempre baixado | LODs, distribuição | Implementado | `U/World/WorldObjects.Levels.cs` |

## 4. Física

| Funcionalidade | Localização no Second Life | Comportamento original | Existe no LifeVerse | Implementação necessária | Dependências | Estado | Evidência |
|---|---|---|---|---|---|---|---|
| Origem da forma física (LOD, arquivo, caixa) | passo 1, `physics_lod_combo` | Um nível, arquivo próprio ou Bounding Box | Parcial: malha, caixa, convexa ou nenhuma, sobre a malha visual | Nível menor ou arquivo próprio; colisão de malha no mundo | LODs, D4 | Parcial | `U/UI/Upload/ModelUploadWindow.Model.cs` |
| Analisar (decomposição convexa) | passo 2, `Analyze`/`Decompose` | Biblioteca externa; parâmetros lidos dela em execução (`llfloatermodelpreview.cpp:1153-1175`) | Não: só um casco único | Biblioteca de decomposição | D2 | Bloqueado | busca vazia |
| Parâmetros (modo, resolução, cascos, vértices, tolerância) | painéis `havok` / `vhacd` | Conforme a biblioteca | Não | Expor os da biblioteca escolhida | D2 | Bloqueado | `S/floater_model_preview.xml` |
| Simplificar cascos | passo 3 | Método, passadas, escala de detalhe ou reter | Não | Depois da decomposição | D2, D3 | Bloqueado | `S/floater_model_preview.xml` |
| Cancelar análise ou simplificação | `*_cancel` | Botão troca de lugar | Não | Trabalho em segundo plano cancelável | D2 | Ausente | busca vazia |
| Resultados (triângulos, vértices, cascos) e avisos | `physics_*` | Atualizados ao fim | Parcial | Contagens por casco | D2 | Parcial | `U/UI/Upload/ModelUploadWindow.cs` |
| Dimensões, complexidade e peso físico na aba | pesos no rodapé | Peso vem do servidor | Parcial: triângulos, vértices e cascos do colisor; sem peso | Peso calculado no servidor | D1 | Parcial | `U/UI/Upload/ModelUploadWindow.Model.cs` |
| Servidor não confia na física do cliente | servidor da grade | Recalcula | Parcial: o servidor valida a estrutura do glTF; a ilha Unity monta o colisor | Validar limites de casco no servidor e na ilha | D4 | Parcial | `B/Modules/Assets/GltfStructure.cs`, `B/Modules/Assets/GltfLimits.cs:19-22` |

## 5. Opções de envio, rigging, materiais do modelo e custo

| Funcionalidade | Localização no Second Life | Comportamento original | Existe no LifeVerse | Implementação necessária | Dependências | Estado | Evidência |
|---|---|---|---|---|---|---|---|
| Escala (0,01–64) e dimensões finais | aba Upload options | Não altera o arquivo | Parcial: escala e medidas na janela, aplicadas ao colocar na ilha | Escala de importação guardada no asset | Formato (D4) | Parcial | `U/UI/Upload/ModelUploadWindow.Send.cs` |
| Incluir texturas | `upload_textures` | Opcional, muda o preço | Sim | — | Cotação | Implementado | `U/Models/GlbFile.cs` |
| Eixo e unidade do arquivo | `lldaeloader.cpp:1217-1227` | Normaliza ao ler | Sim para COLLADA (eixo para cima e unidade) | Testes de conversão por formato | — | Existente | `U/Models/ColladaConverter.cs` |
| Pesos de pele | `upload_skin` | Só com esqueleto | Sim: envia como corpo ou roupa do avatar | — | Avatar | Implementado | `U/UI/Upload/ModelUploadWindow.Send.cs`, `shared/Avatar/WearableValidator.cs` |
| Posições de juntas, travar escala, Z offset | aba Overrides | −3 a 3 | Não | Substituições de juntas no avatar | Avatar, D4 | Ausente | busca vazia |
| Ossos desconhecidos e juntas demais | `llmodelloader.cpp:468-499` | Erros próprios; bloqueiam o rig | Sim: junta por junta, com as verificações do servidor | — | Avatar | Implementado | `U/UI/Upload/ModelUploadWindow.Model.cs`, `shared/Avatar/AvatarModelValidator.cs` |
| Pesos inválidos, não normalizados, vértices sem influência | `lldaeloader.cpp:1663` | Normaliza ao ler | Parcial: o cliente aponta cada caso; no servidor não confirmei todos | Testar cada caso no validador compartilhado | — | Parcial | `U/Models/ModelScene.cs` |
| Lista de juntas e conflitos | `joints_list`, `pos_overrides_list` | Por junta | Sim | — | Avatar | Implementado | `U/UI/Upload/ModelUploadWindow.Model.cs` |
| Vestir no avatar de teste, com poses | prévia usa um avatar | Modelo no corpo | Sim: como corpo ou vestido no corpo do jogo | — | Avatar | Implementado | `U/UI/Upload/ModelStage.cs`, `U/Avatar/AvatarWardrobe.cs` |
| Mapear esqueleto externo | — (só nomes e apelidos aceitos) | Sem tela de mapeamento | Parcial: reconhece nomes Blender, Mixamo e padrão | Tela de mapeamento de ossos | D8 | Extensão exclusiva do LifeVerse | `shared/Avatar/HumanoidTemplate.cs` |
| Roupas, sapatos, cabelo, acessórios, corpos | Mesh com pele; itens vestíveis | Uploader único | Sim, em tabelas próprias do avatar, fora do inventário geral | Decidir se viram assets do inventário | D4 | Parcial | `B/Data/LifeVerseDbContext.cs:264-271` |
| Lista de materiais com miniatura, dimensões e estado | — (só materiais por face, até 8) | Não há lista na janela | Parcial: contagem | Lista | D8 | Extensão exclusiva do LifeVerse | `S/llprimitive` (limite de 8 faces) |
| Substituir textura ou usar do inventário antes do envio | — | Troca-se depois, na construção | Parcial: troca ou tira antes do envio; do inventário não | Materiais como itens | D8 | Extensão exclusiva do LifeVerse | `U/UI/Upload/ModelMaterialsWindow.cs` |
| Limites por modelo | 8 faces; 65.535 vértices por face | Divide faces grandes | Sim, outros: 300 mil triângulos, 64 materiais, 32 texturas, 5.000 nós, 100 MB | Tornar configuráveis | D6 | Parcial | `B/Modules/Assets/GltfLimits.cs:19-22` |
| Calcular peso e preço | `calculate_btn`; capacidade `NewFileAgentInventory` (`llmeshrepository.cpp:2600`) | Servidor devolve preço e pesos; só então libera o envio | Parcial: preço sim, pesos não | Fórmula dos pesos | D1, D4 | Parcial | `U/UI/Upload/ModelUploadWindow.Send.cs`, `B/Modules/Assets/Uploads/UploadEndpoints.cs` |
| Download, física, servidor, impacto no terreno e detalhamento | `llfloatermodelpreview.cpp:1938-1951` | Pesos e preço por parte | Não | Fórmula configurável pelo administrador | D1 | Bloqueado | busca vazia |
| Identificador, validade, restrições e avisos da cotação | a interface não mostra prazo | — | Sim: cotação assinada com id, validade, restrições, avisos e autorização | Mostrar na janela | Janelas | Extensão exclusiva do LifeVerse | `B/Modules/Assets/Uploads/UploadQuotes.cs` |
| Aba Registro | `log_text`, `verbose_logging` | Mensagens da leitura | Não | Registro por importação | — | Ausente | busca vazia |
| Limpar ajustes e formulário | `reset_btn` | Volta ao arquivo | Não | Botão | Janela nova | Ausente | busca vazia |

## 6. Animações

| Funcionalidade | Localização no Second Life | Comportamento original | Existe no LifeVerse | Implementação necessária | Dependências | Estado | Evidência |
|---|---|---|---|---|---|---|---|
| Janela de animação | `floater_animation_bvh_preview.xml`, `…_anim_preview.xml` | Prévia, parâmetros, enviar | Parcial: envio direto no estúdio do avatar, sem janela | Janela conforme o mapa | Protótipo | Parcial | `U/UI/AvatarStudioWindow.cs:172` |
| BVH | `llbvhloader` via `llfloaterbvhpreview.cpp` | Aceito, até 60 s | Não | Leitor BVH em C# no `shared` | D8 | Ausente | busca vazia |
| `.anim` | `LLFloaterAnimPreview` | Aceito; parâmetros dentro do arquivo | Não | Leitor do formato binário e mapa de ossos do Second Life | D8 | Ausente | busca vazia |
| glTF/GLB animado | — | Não aceito como animação | Sim: até 5 MB, 20 trechos, 60 mil chaves, 8 ossos, 0,2–30 s | Manter | — | Extensão exclusiva do LifeVerse | `shared/Avatar/AnimationClips.cs:215-216` |
| FBX animado | — | Não aceito | Não | Biblioteca | D5 | Extensão exclusiva do LifeVerse | busca vazia |
| Prévia num avatar real | `mPreviewRect` (262 × 266) | Avatar com a animação; orbitar e aproximar (`:518-572`) | Parcial: boneco de palitos no inventário | Prévia com o avatar do jogo | Avatar | Parcial | `shared/Avatar/StickFigure.cs:6`, `U/UI/ItemPreviewWindow.cs:101-118` |
| Reproduzir, pausar, parar, linha do tempo | `play_btn`, `pause_btn`, `stop_btn`, `playback_slider` | Um botão troca com o outro | Parcial: linha do tempo no inventário | Controles na janela | Prévia | Parcial | `U/UI/ItemPreviewWindow.cs:115-118` |
| Reiniciar, passo a passo, velocidade | — | — | Não | Controles extras | D8 | Extensão exclusiva do LifeVerse | `S/floater_animation_bvh_preview.xml` |
| Prioridade 0–4 por região do corpo | `priority` | Vence por junta quem tem prioridade maior | Não: só troca por estado | Camadas por região com prioridade, na rede também | Avatar, protocolo, D4 | Ausente | `shared/Avatar/AnimationClips.cs:27` |
| Repetir, início e fim (%) | `loop_*` | Editar marca Loop | Parcial: repete o trecho inteiro | Pontos de repetição | Formato (D4) | Parcial | `shared/Avatar/StickFigure.cs:37` |
| Entrada e saída suaves (0–10 s) | `ease_*_time` | Limitadas pela duração | Não por animação | Pesos de transição por clipe | Prioridade | Ausente | busca vazia |
| Pose das mãos (13) | `hand_pose_combo` | Muda os dedos | Parcial: o jogo escolhe a forma da mão pela situação; a animação não escolhe | Tabela de poses por animação | Avatar | Parcial | `U/Avatar/HandFingers.cs` |
| Expressão facial (nenhuma + 19) | `emote_combo` | Toca a expressão | Não confirmei morphs faciais | Depende do avatar ter expressões | Avatar | Ausente | busca vazia |
| Ver enquanto parado, andando, sentado, voando | `preview_base_anim` | Mistura com a base | Não | Camada base na prévia | Prioridade | Ausente | busca vazia |
| Validação (duração, ossos, valores inválidos, escala, deslocamento) | `bad_animation_text` | Falha de leitura ou longa demais | Parcial: duração, ossos, deslocamento no lugar; NaN não confirmado caso a caso | Testes por caso | — | Parcial | `shared/Avatar/AnimationClips.cs:215-247` |
| Quadros, taxa, ossos animados, compatibilidade | — | Não mostra | Parcial: duração | Painel de informações | D8 | Extensão exclusiva do LifeVerse | `U/UI/ItemPreviewWindow.cs:111` |
| Retargeting, máscaras, root motion | — | Esqueleto fixo | Parcial: mapa de nomes para o esqueleto padrão | Conforme aprovação | D8 | Extensão exclusiva do LifeVerse | `shared/Avatar/HumanoidTemplate.cs` |
| Animação como item de inventário | item Animation | Copiar, dar, vender, colocar em objeto | Parcial: arquivos do avatar ficam em tabela própria; a categoria `animations` aceita envio | Um só caminho: asset com item | D4 | Parcial | `B/Data/LifeVerseDbContext.cs:264`, `B/Modules/Assets/AssetVersioning.cs:24` |
| Tocar localmente e no avatar pelo inventário | `Animation Audition`, `Animation Play` (`menu_inventory.xml:540-548`) | Só para si ou para todos | Parcial: prévia local | Tocar no próprio avatar | Protocolo | Parcial | `U/UI/ItemPreviewWindow.cs:72-118` |
| Usar em scripts | `llStartAnimation` (não verificado nesta pesquisa) | Script com permissão toca o item | Parcial: só "wave" e "dance" | Tocar asset do conteúdo do objeto | Scripts, protocolo | Parcial | `scripting/ScriptHost.Api.cs:647-655` |
| Usar em móveis e poses | script sobre assento (não verificado) | Avatar senta com a animação | Não encontrado | Pose por assento | Scripts | Ausente | busca vazia por pose de assento |

## 7. Imagens e texturas

| Funcionalidade | Localização no Second Life | Comportamento original | Existe no LifeVerse | Implementação necessária | Dependências | Estado | Evidência |
|---|---|---|---|---|---|---|---|
| Janela Upload Image | `floater_image_preview.xml` (300 × 502) | Nome, descrição, prévia, enviar | Não: envia direto ao escolher o arquivo | Janela conforme o mapa | Protótipo | Ausente | `U/UI/PictureChooser.cs:21` |
| PNG, JPG/JPEG | `llfilepicker.cpp` | Aceitos | Sim, com conferência estrutural no servidor | — | — | Existente | `B/Modules/Assets/AssetFormats.cs`, `B/Modules/Assets/AssetStorage.cs:56` |
| TGA e BMP | idem | Aceitos | Parcial: só como textura de modelo | Aceitar como imagem, convertendo no cliente | — | Parcial | `U/Models/PictureConverter.cs`, `U/UI/FilePicker.cs:70` |
| WebP | — | Não aceito | Sim | Manter | — | Extensão exclusiva do LifeVerse | `U/World/Pictures.cs:16` |
| TIFF | — | Não aceito | Não | Não recomendo | — | Não aplicável | busca vazia |
| Ver como: plano, partes do avatar, prim esculpido | `clothing_type_combo` | Dez opções | Não | Prévia no avatar e em superfícies; prim esculpido não existe aqui | Prévia 3D | Ausente | busca vazia |
| Cubo, esfera, cilindro | — | — | Não | Formas extras | D8 | Extensão exclusiva do LifeVerse | `S/floater_image_preview.xml` |
| Original × processada, canais, quadriculado, zoom | arrastar e roda (`llfloaterimagepreview.cpp:529-640`) | Desloca e aproxima; sem canais | Parcial: mostra a imagem | Zoom igual ao original; canais como extensão | D8 | Parcial | `U/UI/ItemPreviewWindow.cs` |
| Resolução, tamanho, transparência, espaço de cor | — | A janela não mostra | Parcial: largura e altura guardadas | Painel de informações | D8 | Extensão exclusiva do LifeVerse | `B/Data/Entities.cs:650-651` |
| Redimensionar para potência de dois, limite 1024/2048 | código da janela e ajustes `max_texture_dimension_*` | Automático; preço maior acima de 1024 × 1024 | Não: guarda como veio (até 8192 e 20 MB) | Processamento com limites configuráveis | D6 | Ausente | `B/Modules/Assets/AssetStorage.cs:56` |
| Compressão sem perdas | `lossless_check` | Só imagens pequenas | Não aplicável a JPEG 2000; o equivalente é escolher a compressão | Definir política | D6, D8 | Bloqueado | `S/floater_image_preview.xml` |
| Mipmaps e compressão de GPU | formato JPEG 2000 progressivo | Detalhe por distância | Não confirmado para texturas de objeto | Gerar mipmaps e comprimir ao carregar | Distribuição | Parcial | `U/World/Pictures.cs:35` |
| Tipo de textura (cor, normal, metal…) e espaço de cor | — (definido pelo uso) | — | Parcial: o uso no material define | Metadado opcional; carregar linear onde for dado | D8 | Extensão exclusiva do LifeVerse | `B/Modules/Assets/MaterialAssets.cs:19` |
| Miniaturas | geradas pelo visualizador | Em listas e seletores | Não: há coluna, nunca preenchida | Gerar no cliente e validar, ou gerar no servidor | D9 | Ausente | `B/Data/Entities.cs:647` |
| Aplicar em objetos e faces | aba Texture da construção | Seletor do inventário | Sim | — | — | Existente | `U/UI/BuildTool/BuildDialogs.cs:186-232`, `B/Modules/Assets/MaterialAssets.cs:12` |
| Perfil, grupo, ilha | perfil usa texturas do inventário | Escolher imagem | Sim: do computador ou do inventário | — | — | Existente | `U/UI/ProfileHubWindow.cs:66`, `U/UI/GroupProfileWindow.cs:339` |
| Placas, lojas, interfaces de objeto | textura em prim; mídia | Conforme o objeto | Parcial: como textura de objeto e produto | Conferir cada uso | — | Parcial | `U/UI/MarketWindow.cs:38` |

## 8. Sons

| Funcionalidade | Localização no Second Life | Comportamento original | Existe no LifeVerse | Implementação necessária | Dependências | Estado | Evidência |
|---|---|---|---|---|---|---|---|
| Janela Upload Sound | `floater_sound_preview.xml` (300 × 187) | Nome, descrição, preço, enviar, cancelar | Não: som só entra pela janela de venda do mercado ou dentro de um pacote | Janela conforme o mapa | Protótipo | Ausente | `U/UI/MarketWindow.cs:45`, `B/Modules/Inventory/InventoryPacks.cs:123` |
| WAV | `llvorbisencode.h` | PCM, 44,1 kHz, 8/16 bits, 1–2 canais, até 30 s; conferido antes de abrir | Sim, sem esses limites (até 25 MB) | Limites configuráveis | D6 | Parcial | `B/Modules/Assets/AssetStorage.cs:63`, `B/Modules/Assets/AssetFormats.cs` |
| OGG Vorbis e MP3 | — | Não aceitos | Sim | Manter | — | Extensão exclusiva do LifeVerse | `U/Audio/Sounds.cs:46` |
| FLAC | — | Não aceito | Não | Decodificador | D5 | Extensão exclusiva do LifeVerse | busca vazia |
| Reproduzir, parar, repetir, volume, posição, forma de onda | — (a janela não toca) | — | Parcial: tocar, parar e repetir no inventário | Na janela, antes de enviar | D8 | Extensão exclusiva do LifeVerse | `U/UI/ItemPreviewWindow.cs:142-153` |
| Duração, taxa, bits, canais, tamanho | só nas mensagens de erro | — | Parcial: duração e metadados no servidor | Painel de informações | D8 | Parcial | `B/Data/Entities.cs:652` |
| Conversão, normalização, cortar silêncio | converte para Ogg Vorbis antes de enviar | Sempre converte | Não: guarda como veio | Política de conversão | D5, D6 | Bloqueado | `B/Modules/Assets/AssetEndpoints.cs:36` |
| Tocar pelo inventário | `Sound Play` (`menu_inventory.xml:502`) | Ouve | Sim | — | — | Existente | `U/UI/ItemPreviewWindow.cs:142-153` |
| Em objetos e scripts | conteúdo do objeto | Script toca o item | Sim | — | — | Existente | `scripting/ScriptHost.Api.cs:147-158`, `B/Modules/Scripting/ScriptingEndpoints.Source.cs:91` |
| Em animações ou gestos | gesto (não verificado nesta pesquisa) | Gesto junta som e animação | Não verificado | Conforme aprovação | — | Ausente | busca vazia |
| Áudio 3D, distância, limites de simultâneos | motor | Atenua com a distância | Sim: 30 m, 16 sons, 8 transmissões, 3 downloads | — | — | Existente | `U/Audio/WorldSounds.cs:18`, `:74` |
| Proteção contra abuso sonoro | silenciar objeto e volume | Controle de quem ouve | Parcial: barramentos de volume e limite por script | Silenciar por objeto ou dono; regra por ilha | — | Parcial | `U/Audio/Buses.cs`, `scripting/ScriptHost.Api.cs:156` |

## 9. Materiais PBR e envio em lote

| Funcionalidade | Localização no Second Life | Comportamento original | Existe no LifeVerse | Implementação necessária | Dependências | Estado | Evidência |
|---|---|---|---|---|---|---|---|
| Material como asset de inventário | item Material | Salvar, aplicar, vender | Não: material é JSON dentro do objeto | Tipo de asset `materials` | D4 | Ausente | `B/Modules/Assets/MaterialAssets.cs:10-14` |
| Editor de material | `floater_material_editor.xml` | Cor base, metal e aspereza, emissiva, normal, alfa, dois lados; salvar | Parcial: os campos existem na aba Textura do objeto | Editor conforme o mapa | D4, protótipo | Parcial | `U/UI/BuildTool/BuildWindow.Texture.cs`, `B/Modules/Assets/MaterialAssets.cs:19-26` |
| Importar material de `.gltf`/`.glb` | menu Material | Abre o editor preenchido | Não | Ler materiais com o glTFast | Asset de material | Ausente | busca vazia |
| Preço por textura nova | `*_upload_fee`, `total_upload_fee` | Soma das texturas | Não: o editor de material não existe; o preço por imagem existe | Editor somando as cotações | Asset de material | Ausente | busca vazia |
| Transformações de UV | na construção, não no editor | — | Sim, no objeto | — | — | Existente | `B/Modules/Assets/MaterialAssets.cs:26` |
| Prévia 3D do material (esfera, cubo, luzes) | o XML do editor não tem área de prévia | — | Não | Prévia com formas e iluminações | D8 | Extensão exclusiva do LifeVerse | `S/floater_material_editor.xml` |
| Envio em lote: confirmação | `floater_bulk_upload.xml` | Quantidade, preço total, reduzir a 1024, confirmar | Não | Janela conforme o mapa | Seleção múltipla, D1 | Ausente | `U/UI/FilePicker.cs` |
| Tipos em lote | `llviewermenufile.cpp`, `llfloaterbulkupload.cpp` | Imagem, som, animação, glTF de material | Não | Mesmo conjunto | Os envios de cada tipo | Ausente | busca vazia |
| Lista por arquivo, progresso, repetir, pasta, renomear | — | Não existe | Não | Janela de fila | D8 | Extensão exclusiva do LifeVerse | `S/floater_bulk_upload.xml` |
| Não cobrar duas vezes | servidor | Cobra por arquivo enviado | Sim: chave por envio, reserva e razão com chave única | Usar na fila em lote | Janelas | Implementado | `B/Modules/Assets/Uploads/UploadService.cs` |

## 10. Inventário, permissões, servidor, economia, distribuição e construção

| Funcionalidade | Localização no Second Life | Comportamento original | Existe no LifeVerse | Implementação necessária | Dependências | Estado | Evidência |
|---|---|---|---|---|---|---|---|
| Item separado do asset | inventário × asset | Item aponta para o asset | Sim | — | — | Existente | `B/Data/Entities.cs:623-704` |
| Campos do item | Properties (`menu_inventory.xml:360`) | Nome, descrição, criador, dono, data, permissões | Parcial: sem descrição editável, sem miniatura; tipo, versão, tamanho e estado existem | Completar campos | API | Parcial | `U/UI/InventoryManagerWindow.cs:228-235`, `B/Modules/Assets/AssetEndpoints.cs:13` |
| Pastas, renomear, mover, lixeira, versões | inventário | — | Sim; versões são extensão | Categoria Materiais; separar Imagens e Modelos se quiser | D8 | Existente | `B/Modules/Inventory/InventoryEndpoints.cs:26-49` |
| Permissões copiar, modificar, transferir, revender | permissões do item e do próximo dono | Aplicadas pelo servidor | Sim | Aplicar também no envio | — | Existente | `B/Modules/Inventory/ItemRightsEndpoints.cs:18-69`, `B/Data/Entities.cs:680-688` |
| Estados do envio com progresso real | diálogo "Uploading…" e mensagens | Estado simples | Parcial: o cliente tem o fluxo com cotação e progresso medido, sem tela; o servidor responde num pedido só | Ligar às janelas; processamento em segundo plano se preciso | Janelas | Parcial | `U/World/UploadPipeline.cs`, `U/World/ProgressContent.cs` |
| Retomar envio interrompido | — | Reenvia | Parcial: a repetição do pedido é segura; não há envio em partes | Envio em partes | D4, D10 | Extensão exclusiva do LifeVerse | `B/Modules/Assets/S3ObjectStore.cs:112-116` |
| Hash SHA-256 e integridade | identificador de asset | — | Sim | Conferir no download | — | Existente | `B/Modules/Assets/AssetEndpoints.cs:35`, `U/World/GameFiles.cs:20` |
| **Deduplicação segura** | cada envio cria um asset | — | Sim: só o arquivo da própria pessoa é reaproveitado (achado 1) | Implantar e conferir os dados de produção | Autorização de deploy | Implementado | `B/Modules/Assets/AssetReuse.cs:12-18` |
| URLs temporárias assinadas, apagar, envio em partes | capacidades por região | — | Não: o armazenamento só grava e lê; o download passa pela API | Avaliar depois de medir | D10 | Extensão exclusiva do LifeVerse | `B/Modules/Assets/S3ObjectStore.cs:39-52` |
| Cotas por pessoa e por tipo | limites do serviço | — | Parcial: cota total (100 GB) e limites por tipo no código | Configuráveis | D6 | Parcial | `B/Modules/Inventory/InventoryStorage.cs:21-23` |
| Limpeza de temporários e contagem de referências | servidor | — | Parcial: verificação de integridade do inventário; objetos órfãos não são apagados | Rotina de limpeza | D10 | Parcial | `B/Modules/Inventory/ItemRightsEndpoints.cs:67-69` |
| Validação autoritativa de arquivos maliciosos | servidor | — | Parcial: estrutura de PNG, JPEG, WebP, WAV, Ogg, MP3 e glTF; sem referências externas | Decodificar de fato, testar bombas de descompressão e profundidade | — | Parcial | `B/Modules/Assets/AssetStorage.cs:41-63`, `B/Modules/Assets/GltfStructure.cs` |
| Limite de frequência de envios | servidor | — | Sim: 120 por minuto por pessoa, configurável | Instalador novo | Deploy | Implementado | `B/Program.cs`, `B/Infrastructure/RateLimitSettings.cs` |
| Cobrança, reserva, estorno, histórico, idempotência | taxa por envio | Cobra ao enviar | Sim, com todos os preços em zero | Implantar; definir valores depois das janelas | Deploy | Implementado | `B/Modules/Assets/Uploads/UploadService.cs` |
| Preços, isenções, gratuidade, limites por conta | assinatura define as taxas | — | Parcial: preços na configuração; sem isenções nem limites por conta | Valores seus; isenções | D1 | Parcial | `B/Modules/Assets/Uploads/UploadPrices.cs` |
| Moderação antes de disponibilizar | denúncia posterior | — | Parcial: marca "pending" mas o asset já fica pronto | Decidir a regra | D8 | Parcial | `B/Modules/Assets/AssetEndpoints.cs:36` |
| Download sob demanda, cache, prioridade, hash | visualizador | Por distância | Sim: manifesto com hash e distância, cache de 512 MB, fila | Incluir LODs e tipos novos | — | Existente | `B/Modules/Assets/AssetManifest.cs:22`, `U/World/AssetPreloader.cs:20`, `U/World/DownloadThrottle.cs` |
| Acesso só ao que está em uso na ilha | região | — | Sim | — | — | Existente | `B/Modules/Assets/MeshAssets.cs:72` |
| Carregamento progressivo e por LOD | malha por nível | Baixa o nível necessário | Parcial: o nível é baixado quando a distância pede | Começar pelo nível distante, sem baixar o Alto | LODs, D4 | Parcial | `U/World/AssetPreloader.Levels.cs` |
| Posicionar do inventário, mover, girar, escalar, vincular, faces, colisão, conteúdo, scripts, recolher | construção | — | Sim, no editor refeito | Preservar LODs, rig e física dos modelos novos | — | Existente | `U/UI/BuildEditor.cs:358`, `U/UI/BuildTool/BuildWindow.Content.cs:68-81`, `B/Modules/Assets/AssetEndpoints.cs:51` |
| Arrastar do inventário para o mundo | arrastar e soltar | Cria no ponto solto | Não: "Colocar do inventário…" | Arrastar e soltar | Inventário na mesma tela | Ausente | `U/UI/BuildTool/BuildWindow.Actions.cs:31` |
| Responsividade e escala | escala de interface | — | Sim no sistema atual (janelas e escala); as janelas novas ainda não existem | Fotos nas sete resoluções (Fase 2) | Protótipos | Parcial | `U/UI/UiRoot.cs`, `U/UI/FloatingWindow.cs` |

## Achados da auditoria

1. **Deduplicação entre contas (permissão e propriedade): corrigida em 28/11/2026, ainda não implantada.** O envio, e também o desempacotamento de `.zip`, procuravam o mesmo SHA-256 em **todos** os assets. Quem enviava os mesmos bytes de outra pessoa recebia um item que apontava para o asset **dela**, com todos os direitos e as versões que ela publicasse; e, com dois assets de mesmo conteúdo, o envio falhava com erro 500 (`SingleOrDefault`). Reproduzido por teste antes da correção. Agora só é reaproveitado um asset **da própria pessoa**, da mesma categoria e cuja versão atual são aqueles bytes (`B/Modules/Assets/AssetReuse.cs`); nos outros casos nasce asset, item e arquivo guardado próprios. O arquivo não é compartilhado entre contas: economizaria espaço, mas exigiria contagem de referências antes de qualquer limpeza. Itens criados antes da correção são listados por `scripts/diagnostics/items-from-shared-uploads.sql` (só leitura).
2. **Sem limite de frequência no envio** (corrigido na Fase 3) e o arquivo inteiro é copiado para a memória antes de validar (até 100 MB por pedido).
3. **Moderação:** o asset nasce "ready" com moderação "pending".
4. **Dois caminhos para conteúdo de avatar:** corpos, roupas e animações do avatar ficam em tabelas próprias, fora do inventário e das permissões de item.
5. **Miniaturas:** o campo existe e não vi nenhum código que o preencha.
6. **Nada cobrava envio**: a Fase 3 fez a cobrança sobre a carteira e a reserva em duas fases, com preços em zero.

## O que reaproveitar

- **Interface:** `UiRoot`, `Theme.uss` (Varanda, dia e noite), `UiKit`, `FloatingWindow`, `SectionWindow`, `Icon`, `Tooltips`, o gerador de leiaute do editor de construção (`U/UI/BuildTool/BuildLayout.cs`) para posicionar componentes pelo mapa.
- **Cliente:** `ColladaConverter`, `GltfUploadPackager`, `ModelInspector`, `PictureConverter`, decodificador WebP, `AudioDecode`, a prévia em RenderTexture, `ItemPreviewWindow`, `AssetPreloader`.
- **Compartilhado:** validadores de corpo, roupa e animação; `HumanoidTemplate`.
- **Servidor:** `AssetValidator`, `AssetFormats`, `GltfStructure`, armazenamento S3/local, versões, direitos de item, `LedgerAsync` e `PaymentHolds`.
- **Pacotes já no cliente:** glTFast 6.21.0 e os módulos `imageconversion` e `unitywebrequestaudio`.

## Bibliotecas candidatas (nada foi instalado)

Licenças conferidas por busca na internet em 28/11/2026, em sua maior parte em fontes de terceiros; antes de adotar, conferir o arquivo de licença do próprio repositório e fixar a versão. Compatibilidade e desempenho **não foram testados**. Bibliotecas nativas precisam de binários para Windows (cliente e ilha) e Linux/Alpine (se rodarem no servidor, com a regra de imagem Alpine sem ICU).

| Para quê | Biblioteca | Licença | Unity / jogo compilado | Desempenho e dependências | Riscos e limitações | Parecer |
|---|---|---|---|---|---|---|
| LOD | [meshoptimizer](https://github.com/zeux/meshoptimizer) (a mesma do Second Life) | MIT | C/C++: plugin nativo | Muito rápida; sem dependências | Atributos na simplificação eram experimentais numa versão citada; pesos de pele por conta nossa | **Recomendada** |
| LOD | [UnityMeshSimplifier](https://github.com/Whinarn/UnityMeshSimplifier) | MIT | C# puro, funciona em execução | Mais lenta que nativa; sem dependências | Marcado "up for adoption", última versão antiga; pesos de pele não confirmados | Alternativa sem plugin |
| LOD | Algoritmo próprio (colapso por quádricas) em C# no `shared` | nossa | Total | Mais trabalho nosso | Qualidade depende de testes | Alternativa sem dependência |
| Decomposição convexa | [CoACD](https://github.com/SarahWeiii/CoACD) | MIT no repositório principal (um pacote Unity cita Apache 2.0) | C++: plugin nativo | Mais lenta, bons cascos; tem dependências próprias a conferir | Tempo de cálculo; empacotamento por plataforma | Candidata |
| Decomposição convexa | [V-HACD](https://github.com/kmammou/v-hacd) v4 | BSD-3 | C++ de cabeçalho único: plugin nativo | Rápida e simples de compilar | Uma listagem de terceiros diz que está arquivada, em favor do CoACD | Candidata |
| FBX (e OBJ) | [ufbx](https://github.com/ufbx/ufbx) | MIT ou domínio público | C, dois arquivos: plugin nativo | Leve, sem dependências | Ponte C# por conta nossa | Se quiser FBX |
| FBX | Assimp, FBX SDK da Autodesk, TriLib (pago) | BSD-3, proprietária, paga (de memória, não conferidas) | Plugin ou asset pago | Pesadas | Redistribuição e custo | Não recomendo |
| FLAC | dr_flac (dr_libs) | domínio público ou MIT-0 (de memória, a busca não confirmou) | C de um arquivo: plugin nativo ou porta | Leve | Ganho pequeno | Adiar FLAC |
| Conversão de áudio no servidor | [FFmpeg](https://ffmpeg.org/doxygen/8.0/md_LICENSE.html) como processo | LGPL 2.1+; vira GPL com partes opcionais | Só servidor | Pesado; pacote do sistema | Precisa isolamento e limites; escolher a compilação | Só se a conversão for aprovada |
| Imagens no servidor (miniatura, redução) | SkiaSharp | MIT (de memória, a busca não cobriu) | Só servidor | Binário nativo para musl | Conferir no Alpine | Candidata |
| Imagens no servidor | [ImageSharp](https://docs.sixlabors.com/articles/imagesharp/) | Six Labors Split License: gratuita só em certos casos; exige chave nas versões novas | Só servidor | C# puro | Custo e licença | Não recomendo |

Sem biblioteca: BVH, `.anim`, OBJ, TGA e BMP podem ser lidos em C# próprio.

## Formatos

| Tipo | Original | LifeVerse hoje | Proposta |
|---|---|---|---|
| Modelo | dae, gltf, glb | dae, gltf, glb | + OBJ (leitor próprio); FBX só com D5 |
| Animação | bvh, anim | glb | + bvh e anim |
| Imagem | tga, bmp, jpg, jpeg, png | png, jpg, webp (tga e bmp só em modelos) | + tga e bmp |
| Som | wav | wav, ogg, mp3 | manter; FLAC adiado |
| Material | gltf, glb | — | gltf, glb |

## Decisões que preciso de você

Nenhuma bloqueia os protótipos da Fase 2, que usariam valores marcados como exemplo.

| # | Decisão | Minha proposta |
|---|---|---|
| D1 | Preços em VerseCoin, fórmula da malha, isenções, validade da cotação | Tabela configurável pelo administrador, começando em zero até você aprovar valores |
| D2 | Biblioteca de decomposição convexa | Testar CoACD e V-HACD num protótipo isolado e escolher pelos resultados |
| D3 | Simplificador de LOD | meshoptimizer por plugin nativo |
| D4 | Mudanças de API e banco: cotação, estados do envio, LODs, material como asset, animação no inventário, prioridade | Desenhar na Fase 3 e aprovar antes de migrar |
| D5 | FBX, FLAC, conversão no servidor | Adiar; entregar primeiro os formatos originais |
| D6 | Limites (resolução, duração, tamanho, frequência, cotas) | Manter os atuais como padrão, todos configuráveis; não impor os do Second Life |
| D7 | Seletor de arquivos | **Decidido em 29/11/2026:** a janela de arquivos do Windows (sem dependência nova). Seleção múltipla continua pendente |
| D8 | Extensões marcadas na matriz | Incluir as de prévia (câmera, canais, tocar som, fila do lote); deixar o resto para depois |
| D9 | Onde gerar miniaturas | No cliente, com o servidor conferindo tamanho e formato (sem biblioteca nova) |
| D10 | Armazenamento (URLs assinadas, envio em partes, limpeza) | Manter o atual; reavaliar com medições |
| — | Escala das janelas | 1,45, a do editor de construção; o editor de material (387 × 1302) rola, limitado a 990 de altura |

## Adaptações que o protótipo vai precisar justificar

- Textos em português ocupam mais espaço que em inglês; onde não couber na medida original, a diferença será anotada no comparativo.
- A fonte e os controles do LifeVerse são maiores que os do visualizador; a escala 1,45 compensa, mantendo as posições relativas.
- Itens que não existem no LifeVerse (prim esculpido, impacto no terreno como no Second Life) precisam de equivalente ou ficam desligados com explicação; não serão retirados sem sua autorização.
- O Second Life não tem comparativo possível sem capturas dele: as capturas originais da Fase 2 precisam do visualizador instalado ou de imagens que você forneça.
