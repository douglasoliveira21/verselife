# Importação de assets: mapa de coordenadas

Gerado por `unity/tools/sl-build-map/upload_map.py` a partir do visualizador oficial do Second Life, tag `Second_Life_Release#e960123-26.4` (commit `e960123230d521e8557a9582100bebcac36a7ca2`). Os arquivos são LGPL-2.1: daqui saem só medidas, nomes e comportamentos; nenhum código foi copiado. O mesmo conteúdo, com mais campos (arquivo, linha, estados, chamadas), está em [asset-upload-coordinate-map.json](asset-upload-coordinate-map.json).

## Como ler

- **X, Y, W, H originais:** pixels do visualizador, contados do canto superior esquerdo da janela (cabeçalho incluído), calculados com as regras de leiaute de `llview.cpp` (inclusive posições relativas ao componente anterior e o leiaute antigo com origem embaixo). As duas áreas de prévia que só existem no C++ (imagem e animação BVH) saem das constantes de `postBuild()`. Nada foi medido em tela.
- **X, Y, W, H LifeVerse:** relativos à janela, em pixels da referência 1920 × 1080, com a escala proposta **1,45** (a mesma do editor de construção). A coluna "Janela" de cada seção diz onde ela abriria (centralizada, como no original).
- Suposições: espaçamento 0 dentro de `layout_stack` (só o envio em lote); alturas padrão de botões e listas vindas dos modelos de widget; a prévia 3D do modelo ocupa o `preview_panel`.

## Menu Upload (Construir › Upload, e o "+" do inventário)

| Item original | No LifeVerse | Atalho | Formatos aceitos | Preço |
|---|---|---|---|---|
| Image... | Importar imagem | Ctrl+U | tga, bmp, jpg, jpeg, png | preço mostrado na janela |
| Sound (L$[COST])... | Importar som | — | wav | preço no próprio menu |
| Animation (L$[COST])... | Importar animação | — | bvh, anim | preço no próprio menu |
| Model... | Importar modelo 3D | Ctrl+Alt+U | dae, gltf, glb | preço calculado pelo servidor na janela |
| Material... | Importar material PBR | — | gltf, glb | preço por textura no editor |
| Bulk... | Envio em lote | — | todos os acima (menos modelos) | preço total na confirmação |

Todos os itens (menos o envio em lote) desligam quando a conta ou o lugar não permitem enviar (`File.EnableUpload`, `File.EnableUploadModel`, `File.EnableUploadMaterial`); o item de modelo só aparece com a função disponível.

## Janelas

| Janela | Arquivo | Original (L × A) | LifeVerse (L × A) | Abre em (1920 × 1080) | Redimensiona | Componentes |
|---|---|---|---|---|---|---|
| Importar modelo 3D | `floater_model_preview.xml` | 980 × 625 | 1421 × 906 | 249, 87 | sim | 177 |
| Importar animação (BVH) | `floater_animation_bvh_preview.xml` | 280 × 652 | 406 × 945 | 757, 67 | não | 25 |
| Importar animação (.anim) | `floater_animation_anim_preview.xml` | 300 × 187 | 435 × 271 | 742, 404 | não | 7 |
| Importar imagem | `floater_image_preview.xml` | 300 × 502 | 435 × 728 | 742, 176 | não | 12 |
| Importar som | `floater_sound_preview.xml` | 300 × 187 | 435 × 271 | 742, 404 | não | 7 |
| Envio em lote (confirmação) | `floater_bulk_upload.xml` | 430 × 207 | 624 × 300 | 648, 390 | não | 14 |
| Editor de material PBR (também importa glTF) | `floater_material_editor.xml` | 267 × 898 | 387 × 990 (rola; inteira: 1302) | 766, 45 | sim | 40 |
| Permissões padrão do que se cria ou envia | `floater_perms_default.xml` | 700 × 273 | 1015 × 396 | 452, 342 | não | 66 |
| Preferências: pastas de destino dos envios | `panel_preferences_uploads.xml` | 517 × 408 | 750 × 592 | 585, 244 | não | 12 |

**360 componentes** em 9 janelas.

## Importar modelo 3D (`model`)

**Estados condicionais**

- Ao abrir: **Calcular peso e preço** visível; **Upload** escondido (`ok_btn` oculto).
- Calcular: limpa o registro, esconde **Calcular**, mostra **Upload** desligado e pede a cotação (`onClickCalculateBtn`).
- **Upload** liga só com permissão da conta, endereço de envio devolvido pelo servidor e modelo sem erros (`isModelUploadAllowed`).
- Qualquer ajuste volta a **Calcular** e os pesos viram "a calcular" (`toggleCalculateButton(true)`).
- **Calcular** some se o esqueleto não serve para enviar posições de juntas.
- Cada nível de detalhe mostra arquivo e botão, ou modo e limite, conforme a origem escolhida (visibilidade controlada pelo código).
- Física: o painel de análise é um dos dois, conforme a biblioteca de decomposição. Na compilação oficial (com Havok) aparecem a análise `havok` e o passo 3 de simplificação; sem Havok só a análise `vhacd`, e a simplificação fica oculta (`llmodelpreview.cpp:2629-2638`). **Analisar/Simplificar** viram **Cancelar** enquanto rodam.
- Campo e botão do arquivo físico só ligam quando a origem é um arquivo.
- Pesos de pele só ligam em modelo com esqueleto; travar escala só com posições de junta; os dois avisos de junta só aparecem com erro.
- Sem direito de enviar: título e aviso aparecem (`warning_title`, `warning_message`).
- O controle de afastar cascos só aparece com a física visível.

| ID original | Componente | X | Y | W | H | X LV | Y LV | W LV | H LV | Funcionalidade |
|---|---|---|---|---|---|---|---|---|---|---|
| **Fora das abas** | | | | | | | | | | |
| `left_panel` | Painel | 3 | 25 | 635 | 595 | 4 | 36 | 921 | 863 | Agrupamento |
| `model_name_representation_panel` | Painel | 6 | 29 | 525 | 50 | 9 | 42 | 761 | 72 | Agrupamento |
| `name_label` | Rótulo | 21 | 29 | 290 | 15 | 30 | 42 | 420 | 22 | Rótulo: “Model name:” |
| `description_form` | Campo de texto | 21 | 49 | 290 | 19 | 30 | 71 | 420 | 28 | Nome do modelo (o campo se chama description_form no original) |
| `import_tab` | Abas | 3 | 89 | 635 | 330 | 4 | 129 | 921 | 478 | Abas: Nível de detalhe, Física, Opções de envio, Substituições, Registro |
| `last_tab` | Marcador de aba | 3 | 93 | 635 | 10 | 4 | 135 | 921 | 14 | Agrupamento |
| **Aba Level of Detail** | | | | | | | | | | |
| `lod_panel` | Painel | 4 | 110 | 633 | 308 | 6 | 160 | 918 | 447 | Agrupamento (aba Level of Detail) |
| `lod_tab_border` | Divisor | 7 | 110 | 628 | 306 | 10 | 160 | 911 | 444 | Divisor |
| `source` | Rótulo | 89 | 125 | 335 | 18 | 129 | 181 | 486 | 26 | Rótulo: “Source” |
| `triangles` | Rótulo | 424 | 125 | 65 | 18 | 615 | 181 | 94 | 26 | Rótulo: “Triangles” |
| `vertices` | Rótulo | 489 | 125 | 65 | 18 | 709 | 181 | 94 | 26 | Rótulo: “Vertices” |
| `high_label` | Rótulo | 14 | 153 | 75 | 18 | 20 | 222 | 109 | 26 | Rótulo do nível alto |
| `lod_source_high` | Lista suspensa | 89 | 150 | 135 | 20 | 129 | 218 | 196 | 29 | Nível alto: de onde vem (arquivo, gerar automático/preciso/solto) |
| `lod_file_high` | Campo de texto | 229 | 150 | 120 | 20 | 332 | 218 | 174 | 29 | Nível alto: arquivo |
| `lod_browse_high` | Botão | 354 | 150 | 70 | 20 | 513 | 218 | 102 | 29 | Nível alto: escolher arquivo |
| `lod_mode_high` | Lista suspensa | 229 | 150 | 130 | 20 | 332 | 218 | 188 | 29 | Nível alto: limite por triângulos ou por erro _(oculto ao abrir)_ |
| `lod_triangle_limit_high` | Campo numérico | 362 | 150 | 55 | 20 | 525 | 218 | 80 | 29 | Nível alto: limite de triângulos _(oculto ao abrir)_ |
| `lod_error_threshold_high` | Campo numérico | 362 | 150 | 55 | 20 | 525 | 218 | 80 | 29 | Nível alto: erro máximo _(oculto ao abrir)_ |
| `high_triangles` | Rótulo | 417 | 155 | 65 | 15 | 605 | 225 | 94 | 22 | Nível alto: triângulos |
| `high_vertices` | Rótulo | 482 | 155 | 65 | 15 | 699 | 225 | 94 | 22 | Nível alto: vértices |
| `high_status` | Rótulo | 547 | 155 | 65 | 15 | 793 | 225 | 94 | 22 | Nível alto: estado |
| `status_icon_high` | Ícone | 567 | 153 | 16 | 16 | 822 | 222 | 23 | 23 | Nível alto: ícone do estado |
| `medium_label` | Rótulo | 14 | 184 | 75 | 18 | 20 | 267 | 109 | 26 | Rótulo do nível médio |
| `lod_source_medium` | Lista suspensa | 89 | 181 | 135 | 20 | 129 | 262 | 196 | 29 | Nível médio: de onde vem (arquivo, gerar automático/preciso/solto, usar o de cima) |
| `lod_file_medium` | Campo de texto | 229 | 181 | 120 | 20 | 332 | 262 | 174 | 29 | Nível médio: arquivo _(oculto ao abrir)_ |
| `lod_browse_medium` | Botão | 354 | 181 | 70 | 20 | 513 | 262 | 102 | 29 | Nível médio: escolher arquivo _(oculto ao abrir)_ |
| `lod_mode_medium` | Lista suspensa | 229 | 181 | 130 | 20 | 332 | 262 | 188 | 29 | Nível médio: limite por triângulos ou por erro |
| `lod_triangle_limit_medium` | Campo numérico | 362 | 181 | 55 | 20 | 525 | 262 | 80 | 29 | Nível médio: limite de triângulos |
| `lod_error_threshold_medium` | Campo numérico | 362 | 181 | 55 | 20 | 525 | 262 | 80 | 29 | Nível médio: erro máximo _(oculto ao abrir)_ |
| `medium_triangles` | Rótulo | 417 | 186 | 65 | 15 | 605 | 270 | 94 | 22 | Nível médio: triângulos |
| `medium_vertices` | Rótulo | 482 | 186 | 65 | 15 | 699 | 270 | 94 | 22 | Nível médio: vértices |
| `medium_status` | Rótulo | 547 | 186 | 65 | 15 | 793 | 270 | 94 | 22 | Nível médio: estado |
| `status_icon_medium` | Ícone | 567 | 184 | 16 | 16 | 822 | 267 | 23 | 23 | Nível médio: ícone do estado |
| `low_label` | Rótulo | 14 | 215 | 75 | 18 | 20 | 312 | 109 | 26 | Rótulo do nível baixo |
| `lod_source_low` | Lista suspensa | 89 | 212 | 135 | 20 | 129 | 307 | 196 | 29 | Nível baixo: de onde vem (arquivo, gerar automático/preciso/solto, usar o de cima) |
| `lod_file_low` | Campo de texto | 229 | 212 | 120 | 20 | 332 | 307 | 174 | 29 | Nível baixo: arquivo _(oculto ao abrir)_ |
| `lod_browse_low` | Botão | 354 | 212 | 70 | 20 | 513 | 307 | 102 | 29 | Nível baixo: escolher arquivo _(oculto ao abrir)_ |
| `lod_mode_low` | Lista suspensa | 229 | 212 | 130 | 20 | 332 | 307 | 188 | 29 | Nível baixo: limite por triângulos ou por erro |
| `lod_triangle_limit_low` | Campo numérico | 362 | 212 | 55 | 20 | 525 | 307 | 80 | 29 | Nível baixo: limite de triângulos |
| `lod_error_threshold_low` | Campo numérico | 362 | 212 | 55 | 20 | 525 | 307 | 80 | 29 | Nível baixo: erro máximo _(oculto ao abrir)_ |
| `low_triangles` | Rótulo | 417 | 217 | 65 | 15 | 605 | 315 | 94 | 22 | Nível baixo: triângulos |
| `low_vertices` | Rótulo | 482 | 217 | 65 | 15 | 699 | 315 | 94 | 22 | Nível baixo: vértices |
| `low_status` | Rótulo | 547 | 217 | 65 | 15 | 793 | 315 | 94 | 22 | Nível baixo: estado |
| `status_icon_low` | Ícone | 567 | 215 | 16 | 16 | 822 | 312 | 23 | 23 | Nível baixo: ícone do estado |
| `lowest_label` | Rótulo | 14 | 246 | 75 | 18 | 20 | 357 | 109 | 26 | Rótulo do nível mínimo |
| `lod_source_lowest` | Lista suspensa | 89 | 243 | 135 | 20 | 129 | 352 | 196 | 29 | Nível mínimo: de onde vem (arquivo, gerar automático/preciso/solto, usar o de cima) |
| `lod_file_lowest` | Campo de texto | 229 | 243 | 120 | 20 | 332 | 352 | 174 | 29 | Nível mínimo: arquivo _(oculto ao abrir)_ |
| `lod_browse_lowest` | Botão | 354 | 243 | 70 | 20 | 513 | 352 | 102 | 29 | Nível mínimo: escolher arquivo _(oculto ao abrir)_ |
| `lod_mode_lowest` | Lista suspensa | 229 | 243 | 130 | 20 | 332 | 352 | 188 | 29 | Nível mínimo: limite por triângulos ou por erro |
| `lod_triangle_limit_lowest` | Campo numérico | 362 | 243 | 55 | 20 | 525 | 352 | 80 | 29 | Nível mínimo: limite de triângulos |
| `lod_error_threshold_lowest` | Campo numérico | 362 | 243 | 55 | 20 | 525 | 352 | 80 | 29 | Nível mínimo: erro máximo _(oculto ao abrir)_ |
| `lowest_triangles` | Rótulo | 417 | 248 | 65 | 15 | 605 | 360 | 94 | 22 | Nível mínimo: triângulos |
| `lowest_vertices` | Rótulo | 482 | 248 | 65 | 15 | 699 | 360 | 94 | 22 | Nível mínimo: vértices |
| `lowest_status` | Rótulo | 547 | 248 | 65 | 15 | 793 | 360 | 94 | 22 | Nível mínimo: estado |
| `status_icon_lowest` | Ícone | 567 | 248 | 16 | 16 | 822 | 360 | 23 | 23 | Nível mínimo: ícone do estado |
| `lod_status_message_icon` | Ícone | 14 | 284 | 16 | 16 | 20 | 412 | 23 | 23 | Ícone do aviso |
| `lod_status_message_text` | Rótulo | 35 | 284 | 584 | 16 | 51 | 412 | 847 | 23 | Aviso sobre os níveis de detalhe |
| `lod_tab_border1` | Divisor | 14 | 330 | 614 | 0 | 20 | 478 | 890 | 0 | Divisor |
| `gen_normals` | Caixa de marcar | 14 | 350 | 614 | 15 | 20 | 508 | 890 | 22 | Gerar as normais de novo |
| `crease_label` | Rótulo | 204 | 350 | 100 | 15 | 296 | 508 | 145 | 22 | Rótulo: “Crease Angle:” _(desligado ao abrir)_ |
| `crease_angle` | Campo numérico | 309 | 345 | 60 | 20 | 448 | 500 | 87 | 29 | Ângulo de suavização das normais (0–180, padrão 75) _(desligado ao abrir)_ |
| **Aba Physics** | | | | | | | | | | |
| `physics_panel` | Painel | 4 | 110 | 633 | 308 | 6 | 160 | 918 | 447 | Agrupamento (aba Physics) |
| `physics_tab_border` | Divisor | 7 | 110 | 628 | 306 | 10 | 160 | 911 | 444 | Divisor |
| `physics geometry` | Painel | 22 | 125 | 589 | 21 | 32 | 181 | 854 | 30 | Agrupamento |
| `first_step_name` | Rótulo | 22 | 125 | 210 | 20 | 32 | 181 | 304 | 29 | Rótulo: “Step 1: Pick a physics model :” |
| `physics_lod_combo` | Lista suspensa | 242 | 127 | 130 | 18 | 351 | 184 | 188 | 26 | De onde vem a forma física: um nível de detalhe, arquivo próprio ou caixa |
| `physics_file` | Campo de texto | 382 | 125 | 154 | 20 | 554 | 181 | 223 | 29 | Arquivo da malha física |
| `physics_browse` | Botão | 540 | 125 | 70 | 20 | 783 | 181 | 102 | 29 | Escolher o arquivo da malha física |
| `physics_tab_border1` | Divisor | 22 | 166 | 589 | 0 | 32 | 241 | 854 | 0 | Divisor |
| `physics analysis havok` | Painel | 22 | 176 | 589 | 65 | 32 | 255 | 854 | 94 | Agrupamento _(oculto ao abrir)_ |
| `method_label` | Rótulo | 22 | 176 | 589 | 20 | 32 | 255 | 854 | 29 | Rótulo: “Step 2: Convert to hulls (optional)” |
| `analysis_method_label` | Rótulo | 22 | 206 | 100 | 15 | 32 | 299 | 145 | 22 | Rótulo: “Method:” |
| `quality_label` | Rótulo | 137 | 206 | 100 | 15 | 199 | 299 | 145 | 22 | Rótulo: “Quality:” |
| `smooth_method_label` | Rótulo | 252 | 206 | 100 | 15 | 365 | 299 | 145 | 22 | Rótulo: “Smooth:” |
| `Method` | Lista suspensa | 22 | 221 | 100 | 20 | 32 | 320 | 145 | 29 | Método de decomposição |
| `Decompose Quality` | Lista suspensa | 137 | 221 | 100 | 20 | 199 | 320 | 145 | 29 | Qualidade da decomposição |
| `Cosine%` | Lista suspensa | 252 | 221 | 100 | 20 | 365 | 320 | 145 | 29 | Suavização antes de decompor |
| `Close Holes (Slow)` | Caixa de marcar | 362 | 226 | 100 | 15 | 525 | 328 | 145 | 22 | Fechar buracos (lento) |
| `Decompose` | Botão | 520 | 220 | 90 | 20 | 754 | 319 | 130 | 29 | Analisar (dividir em cascos) |
| `decompose_cancel` | Botão | 520 | 220 | 90 | 20 | 754 | 319 | 130 | 29 | Cancela a análise _(oculto ao abrir)_ |
| `physics analysis vhacd` | Painel | 22 | 176 | 589 | 65 | 32 | 255 | 854 | 94 | Agrupamento _(oculto ao abrir)_ |
| `method_label` | Rótulo | 22 | 176 | 589 | 20 | 32 | 255 | 854 | 29 | Rótulo: “Step 2: Convert to hulls (optional)” |
| `analysis_method_label` | Rótulo | 22 | 206 | 100 | 15 | 32 | 299 | 145 | 22 | Rótulo: “Fill Mode:” |
| `quality_label` | Rótulo | 127 | 206 | 85 | 15 | 184 | 299 | 123 | 22 | Rótulo: “Resolution:” |
| `quality_label` | Rótulo | 237 | 206 | 95 | 15 | 344 | 299 | 138 | 22 | Rótulo: “Hulls per Mesh:” |
| `smooth_method_label` | Rótulo | 337 | 206 | 95 | 15 | 489 | 299 | 138 | 22 | Rótulo: “Vertices per hull:” |
| `tolerance_label` | Rótulo | 437 | 206 | 100 | 15 | 634 | 299 | 145 | 22 | Rótulo: “Error tolerance:” |
| `Fill Mode` | Lista suspensa | 22 | 221 | 100 | 20 | 32 | 320 | 145 | 29 | Modo de preenchimento |
| `Voxel Resolution` | Lista suspensa | 127 | 221 | 100 | 20 | 184 | 320 | 145 | 29 | Resolução dos voxels |
| `Num Hulls` | Campo numérico | 237 | 221 | 60 | 20 | 344 | 320 | 87 | 29 | Cascos por malha |
| `Num Vertices` | Campo numérico | 337 | 221 | 60 | 20 | 489 | 320 | 87 | 29 | Vértices por casco |
| `Error Tolerance` | Campo numérico | 437 | 221 | 60 | 20 | 634 | 320 | 87 | 29 | Tolerância de erro |
| `Analyze` | Botão | 520 | 220 | 90 | 20 | 754 | 319 | 130 | 29 | Analisar |
| `analyze_cancel` | Botão | 520 | 220 | 90 | 20 | 754 | 319 | 130 | 29 | Cancela a análise _(oculto ao abrir)_ |
| `physics_tab_border2` | Divisor | 22 | 261 | 589 | 0 | 32 | 378 | 854 | 0 | Divisor |
| `physics simplification` | Painel | 22 | 271 | 589 | 66 | 32 | 393 | 854 | 96 | Agrupamento _(oculto ao abrir)_ |
| `second_step_label` | Rótulo | 22 | 271 | 589 | 20 | 32 | 393 | 854 | 29 | Rótulo: “Step 3: Simplify” |
| `simp_method_header` | Rótulo | 22 | 301 | 100 | 15 | 32 | 436 | 145 | 22 | Rótulo: “Method:” |
| `pass_method_header` | Rótulo | 162 | 301 | 41 | 15 | 235 | 436 | 59 | 22 | Rótulo: “Passes:” |
| `Detail Scale label` | Rótulo | 243 | 301 | 80 | 15 | 352 | 436 | 116 | 22 | Rótulo: “Detail scale:” |
| `Retain%_label` | Rótulo | 243 | 301 | 80 | 15 | 352 | 436 | 116 | 22 | Rótulo: “Retain:” _(oculto ao abrir)_ |
| `Simplify Method` | Lista suspensa | 22 | 316 | 100 | 20 | 32 | 458 | 145 | 29 | Método de simplificação |
| `Combine Quality` | Lista suspensa | 162 | 316 | 41 | 20 | 235 | 458 | 59 | 29 | Passadas |
| `Detail Scale` | Campo numérico | 243 | 316 | 60 | 20 | 352 | 458 | 87 | 29 | Escala de detalhe |
| `Retain%` | Campo numérico | 243 | 316 | 60 | 20 | 352 | 458 | 87 | 29 | Quanto manter (%) _(oculto ao abrir)_ |
| `Simplify` | Botão | 343 | 316 | 90 | 20 | 497 | 458 | 130 | 29 | Simplificar os cascos |
| `simplify_cancel` | Botão | 343 | 316 | 90 | 20 | 497 | 458 | 130 | 29 | Cancela a simplificação |
| `physics_tab_border3` | Divisor | 22 | 357 | 589 | 0 | 32 | 518 | 854 | 0 | Divisor |
| `physics info` | Painel | 22 | 369 | 319 | 19 | 32 | 535 | 463 | 28 | Agrupamento |
| `results_text` | Rótulo | 22 | 372 | 50 | 15 | 32 | 539 | 72 | 22 | Rótulo: “Results:” |
| `physics_triangles` | Rótulo | 72 | 372 | 90 | 15 | 104 | 539 | 130 | 22 | Triângulos físicos |
| `physics_points` | Rótulo | 162 | 372 | 85 | 15 | 235 | 539 | 123 | 22 | Vértices físicos |
| `physics_hulls` | Rótulo | 247 | 372 | 85 | 15 | 358 | 539 | 123 | 22 | Cascos |
| `physics message` | Painel | 22 | 393 | 589 | 19 | 32 | 570 | 854 | 28 | Agrupamento |
| `physics_status_message_icon` | Ícone | 22 | 393 | 16 | 16 | 32 | 570 | 23 | 23 | Ícone |
| `physics_status_message_text` | Rótulo | 40 | 396 | 573 | 15 | 58 | 574 | 831 | 22 | Aviso sobre a física |
| **Aba Upload options** | | | | | | | | | | |
| `modifiers_panel` | Painel | 4 | 110 | 633 | 308 | 6 | 160 | 918 | 447 | Agrupamento (aba Upload options) |
| `border` | Divisor | 7 | 110 | 628 | 306 | 10 | 160 | 911 | 444 | Divisor |
| `scale_label` | Rótulo | 24 | 125 | 140 | 16 | 35 | 181 | 203 | 23 | Rótulo: “Scale (1=no scaling):” |
| `import_scale` | Campo numérico | 174 | 121 | 80 | 20 | 252 | 175 | 116 | 29 | Escala do modelo (0,01–64; 1 = como veio) |
| `dimensions_label` | Rótulo | 274 | 126 | 90 | 15 | 397 | 183 | 130 | 22 | Rótulo: “Dimensions:” |
| `import_dimensions` | Rótulo | 364 | 126 | 140 | 15 | 528 | 183 | 203 | 22 | Medidas finais em metros |
| `upload_textures` | Caixa de marcar | 24 | 161 | 140 | 15 | 35 | 233 | 203 | 22 | Enviar junto as texturas do arquivo |
| **Aba Overrides** | | | | | | | | | | |
| `rigging_panel` | Painel | 4 | 110 | 633 | 308 | 6 | 160 | 918 | 447 | Agrupamento (aba Overrides) |
| `avatar_tab_border` | Divisor | 7 | 110 | 628 | 306 | 10 | 160 | 911 | 444 | Divisor |
| `upload_skin` | Caixa de marcar | 24 | 118 | 628 | 15 | 35 | 171 | 911 | 22 | Enviar os pesos de pele |
| `upload_joints` | Caixa de marcar | 24 | 140 | 628 | 15 | 35 | 203 | 911 | 22 | Enviar as posições das juntas |
| `lock_scale_if_joint_position` | Caixa de marcar | 24 | 162 | 628 | 15 | 35 | 235 | 911 | 22 | Travar a escala quando há posições de junta |
| `pelvis_offset_label` | Rótulo | 244 | 118 | 200 | 15 | 354 | 171 | 290 | 22 | Rótulo: “Z offset (raise or lower avatar):” |
| `pelvis_offset` | Campo numérico | 344 | 143 | 80 | 20 | 499 | 207 | 116 | 29 | Subir ou descer o avatar (−3 a 3) |
| `skin_too_many_joints` | Rótulo | 439 | 117 | 195 | 17 | 637 | 170 | 283 | 25 | Erro: juntas demais |
| `skin_unknown_joint` | Rótulo | 439 | 118 | 195 | 32 | 637 | 171 | 283 | 46 | Erro: junta desconhecida |
| `joints_descr` | Rótulo | 24 | 183 | 150 | 15 | 35 | 265 | 218 | 22 | Rótulo: “Joints:” |
| `joints_list` | Lista | 24 | 198 | 200 | 199 | 35 | 287 | 290 | 289 | Juntas do modelo |
| `conflicts_description` | Rótulo | 24 | 399 | 200 | 15 | 35 | 579 | 290 | 22 | Quantas juntas conflitam |
| `pos_overrides_descr` | Rótulo | 229 | 183 | 300 | 15 | 332 | 265 | 435 | 22 | Rótulo: “Position overrides for joint '[JOINT]':” |
| `pos_overrides_list` | Lista | 229 | 198 | 385 | 100 | 332 | 287 | 558 | 145 | Posições substituídas da junta escolhida |
| **Aba Log** | | | | | | | | | | |
| `logs_panel` | Painel | 4 | 110 | 633 | 308 | 6 | 160 | 918 | 447 | Agrupamento (aba Log) |
| `log_tab_border` | Divisor | 7 | 110 | 628 | 289 | 10 | 160 | 911 | 419 | Divisor |
| `log_text` | Área de texto | 8 | 110 | 628 | 289 | 12 | 160 | 911 | 419 | Registro do que a leitura e o cálculo fizeram |
| `verbose_logging` | Caixa de marcar | 10 | 408 | 70 | 10 | 14 | 592 | 102 | 14 | Registro detalhado |
| **Fora das abas** | | | | | | | | | | |
| `weights_and_warning_panel` | Painel | 7 | 422 | 629 | 195 | 10 | 612 | 912 | 283 | Agrupamento |
| `calculate_btn` | Botão | 10 | 425 | 165 | 20 | 14 | 616 | 239 | 29 | Pede ao servidor os pesos e o preço |
| `cancel_btn` | Botão | 181 | 425 | 80 | 20 | 262 | 616 | 116 | 29 | Fecha sem enviar |
| `ok_btn` | Botão | 42 | 425 | 80 | 20 | 61 | 616 | 116 | 29 | Envia o modelo (aparece depois do cálculo; liga quando o servidor autoriza) _(oculto ao abrir)_ |
| `reset_btn` | Botão | 366 | 425 | 265 | 20 | 531 | 616 | 384 | 29 | Limpa os ajustes e o formulário |
| `upload_fee` | Rótulo | 12 | 455 | 130 | 15 | 17 | 660 | 188 | 22 | Preço do envio |
| `prim_weight` | Rótulo | 142 | 455 | 130 | 15 | 206 | 660 | 188 | 22 | Impacto no terreno |
| `download_weight` | Rótulo | 272 | 455 | 130 | 15 | 394 | 660 | 188 | 22 | Peso de download |
| `physics_weight` | Rótulo | 402 | 455 | 130 | 15 | 583 | 660 | 188 | 22 | Peso físico |
| `server_weight` | Rótulo | 532 | 455 | 130 | 15 | 771 | 660 | 188 | 22 | Peso no servidor |
| `price_breakdown_panel` | Painel | 13 | 475 | 120 | 100 | 19 | 689 | 174 | 145 | Agrupamento |
| `text` | Rótulo | 16 | 479 | 120 | 10 | 23 | 695 | 174 | 14 | Rótulo: “Price Breakdown” |
| `price_breakdown_border` | Divisor | 16 | 504 | 110 | 0 | 23 | 731 | 160 | 0 | Divisor |
| `price_breakdown_labels` | Rótulo | 16 | 509 | 70 | 80 | 23 | 738 | 102 | 116 | Rótulo: “Download: Physics: Instances: Textures: Model:” |
| `price_breakdown` | Rótulo | 86 | 509 | 40 | 80 | 125 | 738 | 58 | 116 | Preço por parte: download, física, instâncias, texturas, modelo |
| `physics_costs_panel` | Painel | 398 | 475 | 120 | 100 | 577 | 689 | 174 | 145 | Agrupamento |
| `text` | Rótulo | 401 | 479 | 120 | 10 | 581 | 695 | 174 | 14 | Rótulo: “Physics Costs” |
| `price_breakdown_border` | Divisor | 401 | 504 | 110 | 0 | 581 | 731 | 160 | 0 | Divisor |
| `physics_breakdown_labels` | Rótulo | 403 | 509 | 65 | 80 | 584 | 738 | 94 | 116 | Rótulo: “Base Hull: Mesh: Analysed:” |
| `physics_breakdown` | Rótulo | 468 | 509 | 40 | 80 | 679 | 738 | 58 | 116 | Custo físico: casco base, malha, analisada |
| `warning_title` | Rótulo | 13 | 580 | 40 | 10 | 19 | 841 | 58 | 14 | Título do aviso de permissão |
| `warning_message` | Rótulo | 54 | 581 | 462 | 20 | 78 | 842 | 670 | 29 | Aviso: sem direito de enviar modelos |
| `status` | Rótulo | 13 | 599 | 462 | 10 | 19 | 869 | 670 | 14 | Estado do carregamento ou do envio |
| `lod_label` | Rótulo | 640 | 29 | 290 | 15 | 928 | 42 | 420 | 22 | Rótulo: “Preview:” |
| `preview_panel` | Painel | 640 | 48 | 325 | 408 | 928 | 70 | 471 | 592 | Visualização 3D do modelo (desenhada pelo código) |
| `right_panel` | Painel | 640 | 461 | 340 | 140 | 928 | 668 | 493 | 203 | Agrupamento |
| `preview_lod_combo` | Lista suspensa | 640 | 464 | 150 | 18 | 928 | 673 | 218 | 26 | Nível mostrado na visualização |
| `label_display` | Rótulo | 810 | 466 | 53 | 18 | 1174 | 676 | 77 | 26 | Rótulo: “Display...” |
| `show_edges` | Caixa de marcar | 810 | 494 | 53 | 10 | 1174 | 716 | 77 | 14 | Mostrar arestas |
| `show_physics` | Caixa de marcar | 810 | 514 | 53 | 10 | 1174 | 745 | 77 | 14 | Mostrar a física |
| `show_textures` | Caixa de marcar | 810 | 534 | 53 | 10 | 1174 | 774 | 77 | 14 | Mostrar texturas |
| `show_skin_weight` | Caixa de marcar | 810 | 554 | 53 | 10 | 1174 | 803 | 77 | 14 | Mostrar pesos de pele |
| `show_joint_overrides` | Caixa de marcar | 810 | 574 | 130 | 10 | 1174 | 832 | 188 | 14 | Mostrar juntas substituídas |
| `show_joint_positions` | Caixa de marcar | 810 | 605 | 130 | 10 | 1174 | 877 | 188 | 14 | Mostrar juntas |
| `physics_explode_label` | Rótulo | 642 | 546 | 150 | 10 | 931 | 792 | 218 | 14 | Rótulo: “Preview Spread:” |
| `physics_explode` | Controle deslizante | 640 | 561 | 150 | 20 | 928 | 813 | 218 | 29 | Afastar os cascos na visualização (0–3) |

## Importar animação (BVH) (`animation-bvh`)

**Estados condicionais**

- **Pausar** ocupa o lugar de **Reproduzir** enquanto toca.
- Mexer no início ou no fim da repetição marca **Loop**.
- Entrada suave limitada à duração menos a saída suave (e vice-versa).
- Arquivo ilegível ou com mais de 60 s: mensagem em `bad_animation_text`.

| ID original | Componente | X | Y | W | H | X LV | Y LV | W LV | H LV | Funcionalidade |
|---|---|---|---|---|---|---|---|---|---|---|
| `name_label` | Rótulo | 10 | 26 | 280 | 23 | 14 | 38 | 406 | 33 | Rótulo: “Name:” |
| `name_form` | Campo de texto | 100 | 26 | 170 | 23 | 145 | 38 | 246 | 33 | Nome do item (até 63 caracteres; começa com o nome do arquivo) |
| `description_label` | Rótulo | 10 | 54 | 170 | 23 | 14 | 78 | 246 | 33 | Rótulo: “Description:” |
| `description_form` | Campo de texto | 100 | 54 | 170 | 23 | 145 | 78 | 246 | 33 | Descrição do item (até 127 caracteres) |
| `priority` | Campo numérico | 10 | 81 | 160 | 23 | 14 | 117 | 232 | 33 | Prioridade da animação (0–4) |
| `loop_check` | Caixa de marcar | 10 | 104 | 100 | 14 | 14 | 151 | 145 | 20 | Repetir |
| `loop_in_point` | Campo numérico | 15 | 123 | 130 | 23 | 22 | 178 | 188 | 33 | Início da repetição (%) |
| `loop_out_point` | Campo numérico | 155 | 123 | 120 | 23 | 225 | 178 | 174 | 33 | Fim da repetição (%) |
| `hand_label` | Rótulo | 10 | 146 | 110 | 23 | 14 | 212 | 160 | 33 | Rótulo: “Hand Pose” |
| `hand_pose_combo` | Lista suspensa | 140 | 146 | 130 | 23 | 203 | 212 | 188 | 33 | Pose das mãos (13) |
| `emote_label` | Rótulo | 10 | 174 | 110 | 23 | 14 | 252 | 160 | 33 | Rótulo: “Expression” |
| `emote_combo` | Lista suspensa | 140 | 174 | 130 | 23 | 203 | 252 | 188 | 33 | Expressão do rosto (nenhuma + 19) |
| `preview_label` | Rótulo | 10 | 202 | 110 | 23 | 14 | 293 | 160 | 33 | Rótulo: “Preview while” |
| `preview_base_anim` | Lista suspensa | 140 | 202 | 130 | 23 | 203 | 293 | 188 | 33 | Ver enquanto: parado, andando, sentado ou voando |
| `ease_in_time` | Campo numérico | 10 | 235 | 210 | 23 | 14 | 341 | 304 | 33 | Entrada suave (0–10 s) |
| `ease_out_time` | Campo numérico | 10 | 258 | 210 | 23 | 14 | 374 | 304 | 33 | Saída suave (0–10 s) |
| `play_btn` | Botão | 10 | 281 | 23 | 23 | 14 | 407 | 33 | 33 | Reproduzir |
| `pause_btn` | Botão | 10 | 281 | 23 | 23 | 14 | 407 | 33 | 33 | Pausar (ocupa o lugar de Reproduzir) _(oculto ao abrir)_ |
| `stop_btn` | Botão | 33 | 281 | 23 | 23 | 48 | 407 | 33 | 33 | Parar |
| `playback_slider` | Controle deslizante | 66 | 281 | 200 | 23 | 96 | 407 | 290 | 33 | Posição na animação |
| `bad_animation_text` | Rótulo | 70 | 309 | 200 | 72 | 102 | 448 | 290 | 104 | Erro de leitura da animação |
| `ok_btn` | Botão | 10 | 587 | 128 | 23 | 14 | 851 | 186 | 33 | Envia ao servidor, mostrando o preço |
| `cancel_btn` | Botão | 142 | 587 | 128 | 23 | 206 | 851 | 186 | 33 | Fecha sem enviar |
| `info_text` | Rótulo | 10 | 620 | 270 | 35 | 14 | 899 | 392 | 51 | Aviso sobre o envio (preenchido pelo código) |
| `mPreviewRect` | Área desenhada pelo código | 9 | 317 | 262 | 266 | 13 | 460 | 380 | 386 | Prévia da animação num avatar; arrastar gira, a roda aproxima |

## Importar animação (.anim) (`animation-anim`)

**Estados condicionais**

- Só nome, descrição, preço e cancelar: um `.anim` já traz prioridade, repetição e transições dentro do arquivo.

| ID original | Componente | X | Y | W | H | X LV | Y LV | W LV | H LV | Funcionalidade |
|---|---|---|---|---|---|---|---|---|---|---|
| `name_label` | Rótulo | 10 | 27 | 275 | 15 | 14 | 39 | 399 | 22 | Rótulo: “Name:” |
| `name_form` | Campo de texto | 10 | 42 | 280 | 19 | 14 | 61 | 406 | 28 | Nome do item (até 63 caracteres; começa com o nome do arquivo) |
| `description_label` | Rótulo | 10 | 71 | 270 | 15 | 14 | 103 | 392 | 22 | Rótulo: “Description:” |
| `description_form` | Campo de texto | 10 | 86 | 280 | 19 | 14 | 125 | 406 | 28 | Descrição do item (até 127 caracteres) |
| `ok_btn` | Botão | 35 | 120 | 150 | 22 | 51 | 174 | 218 | 32 | Envia ao servidor, mostrando o preço |
| `cancel_btn` | Botão | 190 | 120 | 90 | 22 | 276 | 174 | 130 | 32 | Fecha sem enviar |
| `info_text` | Rótulo | 10 | 152 | 270 | 35 | 14 | 220 | 392 | 51 | Aviso sobre o envio (preenchido pelo código) |

## Importar imagem (`image`)

**Estados condicionais**

- Imagem ilegível: aviso visível, lista de visualização e **Upload** desligados.
- "Compressão sem perdas" só liga para imagens pequenas.
- "Ver como" mostra a imagem numa parte de avatar ou num prim esculpido (visualização 3D desenhada pelo código).

| ID original | Componente | X | Y | W | H | X LV | Y LV | W LV | H LV | Funcionalidade |
|---|---|---|---|---|---|---|---|---|---|---|
| `name_label` | Rótulo | 10 | 32 | 300 | 15 | 14 | 46 | 435 | 22 | Rótulo: “Name:” |
| `name_form` | Campo de texto | 10 | 52 | 280 | 19 | 14 | 75 | 406 | 28 | Nome do item (até 63 caracteres; começa com o nome do arquivo) |
| `description_label` | Rótulo | 10 | 76 | 280 | 15 | 14 | 110 | 406 | 22 | Rótulo: “Description:” |
| `description_form` | Campo de texto | 10 | 96 | 280 | 19 | 14 | 139 | 406 | 28 | Descrição do item (até 127 caracteres) |
| `preview_label` | Rótulo | 10 | 120 | 105 | 25 | 14 | 174 | 152 | 36 | Rótulo: “Preview image as:” |
| `clothing_type_combo` | Lista suspensa | 120 | 123 | 160 | 18 | 174 | 178 | 232 | 26 | Ver a imagem como: imagem, cabelo, cabeça, tronco, pernas, saia ou prim esculpido |
| `bad_image_text` | Rótulo | 10 | 212 | 160 | 45 | 14 | 307 | 232 | 65 | Erro de leitura da imagem |
| `lossless_check` | Caixa de marcar | 12 | 419 | 280 | 16 | 17 | 608 | 406 | 23 | Compressão sem perdas (só imagens pequenas) _(desligado ao abrir)_ |
| `cancel_btn` | Botão | 165 | 437 | 125 | 20 | 239 | 634 | 181 | 29 | Fecha sem enviar |
| `ok_btn` | Botão | 15 | 437 | 125 | 20 | 22 | 634 | 181 | 29 | Envia ao servidor, mostrando o preço |
| `info_text` | Rótulo | 10 | 467 | 270 | 35 | 14 | 677 | 392 | 51 | Aviso sobre o envio (preenchido pelo código) |
| `mPreviewRect` | Área desenhada pelo código | 9 | 171 | 282 | 239 | 13 | 248 | 409 | 347 | Prévia da imagem (plana, no avatar ou no prim esculpido); arrastar gira ou desloca, a roda aproxima |

## Importar som (`sound`)

**Estados condicionais**

- O arquivo é conferido **antes** de a janela abrir: WAV PCM, 44,1 kHz, 8 ou 16 bits, 1 ou 2 canais, até 30 s; se não servir, só aparece a mensagem de erro.
- A janela **não** tem reproduzir nem parar.

| ID original | Componente | X | Y | W | H | X LV | Y LV | W LV | H LV | Funcionalidade |
|---|---|---|---|---|---|---|---|---|---|---|
| `name_label` | Rótulo | 10 | 27 | 275 | 15 | 14 | 39 | 399 | 22 | Rótulo: “Name:” |
| `name_form` | Campo de texto | 10 | 42 | 280 | 19 | 14 | 61 | 406 | 28 | Nome do item (até 63 caracteres; começa com o nome do arquivo) |
| `description_label` | Rótulo | 10 | 71 | 270 | 15 | 14 | 103 | 392 | 22 | Rótulo: “Description:” |
| `description_form` | Campo de texto | 10 | 86 | 280 | 19 | 14 | 125 | 406 | 28 | Descrição do item (até 127 caracteres) |
| `ok_btn` | Botão | 35 | 120 | 150 | 22 | 51 | 174 | 218 | 32 | Envia ao servidor, mostrando o preço |
| `cancel_btn` | Botão | 190 | 120 | 90 | 22 | 276 | 174 | 130 | 32 | Fecha sem enviar |
| `info_text` | Rótulo | 10 | 152 | 270 | 35 | 14 | 220 | 392 | 51 | Aviso sobre o envio (preenchido pelo código) |

## Envio em lote (confirmação) (`bulk`)

**Estados condicionais**

- Aviso, caixa "reduzir a 1024" e link só existem se houver textura maior que 1024 px; sem elas a janela encolhe.
- A escolha de 1024/2048 é guardada e o preço é recalculado ao mudar.
- É uma confirmação modal: não há lista de arquivos, progresso por arquivo nem repetição.

| ID original | Componente | X | Y | W | H | X LV | Y LV | W LV | H LV | Funcionalidade |
|---|---|---|---|---|---|---|---|---|---|---|
| `maint_layout` | Pilha de leiaute | 8 | 1 | 421 | 203 | 12 | 1 | 610 | 294 | Agrupamento |
| `count_panel` | Faixa da pilha | 8 | 1 | 421 | 27 | 12 | 1 | 610 | 39 | Agrupamento |
| `number_of_items` | Rótulo | 28 | 7 | 421 | 20 | 41 | 10 | 610 | 29 | Quantos arquivos vão |
| `warning_panel` | Faixa da pilha | 8 | 28 | 421 | 37 | 12 | 41 | 610 | 54 | Agrupamento |
| `textures_2k_warning` | Rótulo | 28 | 34 | 381 | 30 | 41 | 49 | 552 | 44 | Aviso: texturas serão reduzidas a 2048 px |
| `checkbox_panel` | Faixa da pilha | 8 | 65 | 421 | 23 | 12 | 94 | 610 | 33 | Agrupamento |
| `upload_2k` | Caixa de marcar | 28 | 69 | 421 | 16 | 41 | 100 | 610 | 23 | Reduzir texturas a no máximo 1024 px |
| `cost_panel` | Faixa da pilha | 8 | 88 | 421 | 27 | 12 | 128 | 610 | 39 | Agrupamento |
| `upload_cost` | Rótulo | 28 | 94 | 421 | 20 | 41 | 136 | 610 | 29 | Preço total |
| `buttoms_panel` | Faixa da pilha | 8 | 115 | 421 | 29 | 12 | 167 | 610 | 42 | Agrupamento |
| `upload_btn` | Botão | 92 | 116 | 120 | 23 | 133 | 168 | 174 | 33 | Envia todos |
| `cancel_btn` | Botão | 224 | 116 | 120 | 23 | 325 | 168 | 174 | 33 | Fecha sem enviar |
| `link_panel` | Faixa da pilha | 8 | 144 | 421 | 40 | 12 | 209 | 610 | 58 | Agrupamento |
| `new_folder_textbox` | Rótulo | 28 | 150 | 421 | 39 | 41 | 218 | 610 | 57 | Link sobre a redução das texturas |

## Editor de material PBR (também importa glTF) (`material`)

**Estados condicionais**

- **Salvar** e **Salvar como** só ligam com mudanças.
- Cada textura nova mostra o seu preço; o total soma as quatro.

| ID original | Componente | X | Y | W | H | X LV | Y LV | W LV | H LV | Funcionalidade |
|---|---|---|---|---|---|---|---|---|---|---|
| `materials_scroll` | Área rolável | 4 | 25 | 261 | 768 | 6 | 36 | 378 | 1114 | Parte rolável com os canais do material |
| `panel_material` | Painel | 4 | 25 | 236 | 768 | 6 | 36 | 342 | 1114 | Agrupamento |
| `double sided` | Caixa de marcar | 14 | 25 | 120 | 25 | 20 | 36 | 174 | 36 | Material dos dois lados |
| `base_color_texture_pnl` | Painel | 5 | 55 | 256 | 196 | 7 | 80 | 371 | 284 | Agrupamento |
| `base_color_lbl` | Rótulo | 15 | 60 | 128 | 10 | 22 | 87 | 186 | 14 | Rótulo: “Base Color:” |
| `base_color_texture` | Seletor de textura | 15 | 78 | 128 | 151 | 22 | 113 | 186 | 219 | Textura de cor base |
| `base_color_upload_fee` | Rótulo | 15 | 212 | 128 | 10 | 22 | 307 | 186 | 14 | Rótulo: “No upload fee” |
| `base_color_tint_lbl` | Rótulo | 148 | 63 | 128 | 10 | 215 | 91 | 186 | 14 | Rótulo: “Tint” |
| `base color` | Amostra de cor | 148 | 78 | 40 | 40 | 215 | 113 | 58 | 58 | Tom da cor base |
| `base_color_transparency_lbl` | Rótulo | 148 | 123 | 96 | 10 | 215 | 178 | 139 | 14 | Rótulo: “Alpha” |
| `transparency` | Campo numérico | 148 | 138 | 64 | 19 | 215 | 200 | 93 | 28 | Opacidade |
| `alpha_mode_lbl` | Rótulo | 148 | 162 | 90 | 10 | 215 | 235 | 130 | 14 | Rótulo: “Alpha mode” |
| `alpha mode` | Lista suspensa | 148 | 176 | 89 | 23 | 215 | 255 | 129 | 33 | Transparência: nenhuma, mistura ou máscara |
| `alpha_cutoff_lbl` | Rótulo | 148 | 204 | 96 | 10 | 215 | 296 | 139 | 14 | Rótulo: “Alpha Cutoff” |
| `alpha cutoff` | Campo numérico | 148 | 219 | 64 | 19 | 215 | 318 | 93 | 28 | Corte da máscara |
| `metallic_texture_pnl` | Painel | 5 | 256 | 256 | 175 | 7 | 371 | 371 | 254 | Agrupamento |
| `metallic_roughness_lbl` | Rótulo | 15 | 261 | 256 | 10 | 22 | 378 | 371 | 14 | Rótulo: “Metallic-Roughness:” |
| `metallic_roughness_texture` | Seletor de textura | 15 | 279 | 128 | 151 | 22 | 405 | 186 | 219 | Textura de oclusão, aspereza e metal |
| `metallic_upload_fee` | Rótulo | 15 | 413 | 128 | 10 | 22 | 599 | 186 | 14 | Rótulo: “No upload fee” |
| `metallic_factor_lbl` | Rótulo | 148 | 264 | 128 | 10 | 215 | 383 | 186 | 14 | Rótulo: “Metallic Factor” |
| `metalness factor` | Campo numérico | 148 | 279 | 64 | 19 | 215 | 405 | 93 | 28 | Fator de metal |
| `roughness_factor_lbl` | Rótulo | 148 | 303 | 105 | 10 | 215 | 439 | 152 | 14 | Rótulo: “Roughness Factor” |
| `roughness factor` | Campo numérico | 148 | 318 | 64 | 19 | 215 | 461 | 93 | 28 | Fator de aspereza |
| `emissive_texture_pnl` | Painel | 5 | 436 | 256 | 175 | 7 | 632 | 371 | 254 | Agrupamento |
| `emissive_lbl` | Rótulo | 15 | 441 | 64 | 10 | 22 | 639 | 93 | 14 | Rótulo: “Emissive:” |
| `emissive_texture` | Seletor de textura | 15 | 459 | 128 | 151 | 22 | 666 | 186 | 219 | Textura emissiva |
| `emissive_upload_fee` | Rótulo | 15 | 593 | 128 | 10 | 22 | 860 | 186 | 14 | Rótulo: “No upload fee” |
| `emissive_tint_lbl` | Rótulo | 148 | 444 | 128 | 10 | 215 | 644 | 186 | 14 | Rótulo: “Tint” |
| `emissive color` | Amostra de cor | 148 | 459 | 40 | 40 | 215 | 666 | 58 | 58 | Tom emissivo |
| `normal_texture_pnl` | Painel | 5 | 616 | 256 | 175 | 7 | 893 | 371 | 254 | Agrupamento |
| `normal_lbl` | Rótulo | 15 | 621 | 64 | 10 | 22 | 900 | 93 | 14 | Rótulo: “Normal:” |
| `normal_texture` | Seletor de textura | 15 | 639 | 128 | 151 | 22 | 927 | 186 | 219 | Textura normal |
| `normal_upload_fee` | Rótulo | 15 | 773 | 128 | 10 | 22 | 1121 | 186 | 14 | Rótulo: “No upload fee” |
| `button_panel` | Painel | 5 | 797 | 246 | 97 | 7 | 1156 | 357 | 141 | Agrupamento |
| `unsaved_changes` | Rótulo | 15 | 797 | 200 | 10 | 22 | 1156 | 290 | 14 | Aviso de mudanças não salvas |
| `save` | Botão | 5 | 814 | 120 | 25 | 7 | 1180 | 174 | 36 | Salvar (envia as texturas novas) _(desligado ao abrir)_ |
| `save_as` | Botão | 131 | 814 | 120 | 25 | 190 | 1180 | 174 | 36 | Salvar como _(desligado ao abrir)_ |
| `total_upload_fee` | Rótulo | 15 | 844 | 220 | 10 | 22 | 1224 | 319 | 14 | Preço total das texturas |
| `button_border` | Divisor | 5 | 871 | 246 | 0 | 7 | 1263 | 357 | 0 | Divisor |
| `cancel` | Botão | 66 | 878 | 121 | 25 | 96 | 1273 | 175 | 36 | Fecha o editor |

## Permissões padrão do que se cria ou envia (`default-perms`)

**Estados condicionais**

- Linha "Uploads": as permissões que cada envio novo recebe.

| ID original | Componente | X | Y | W | H | X LV | Y LV | W LV | H LV | Funcionalidade |
|---|---|---|---|---|---|---|---|---|---|---|
| `default permissions` | Painel | 10 | 27 | 690 | 216 | 14 | 39 | 1000 | 313 | Agrupamento (aba Default Permissions) |
| `view_border` | Divisor | 10 | 35 | 430 | 18 | 14 | 51 | 624 | 26 | Divisor |
| `label_1` | Rótulo | 10 | 37 | 115 | 16 | 14 | 54 | 167 | 23 | Rótulo: “Next owner:” |
| `label_2` | Rótulo | 130 | 37 | 100 | 16 | 188 | 54 | 145 | 23 | Rótulo: “Copy” |
| `label_3` | Rótulo | 235 | 37 | 100 | 16 | 341 | 54 | 145 | 23 | Rótulo: “Modify” |
| `label_4` | Rótulo | 340 | 37 | 100 | 16 | 493 | 54 | 145 | 23 | Rótulo: “Transfer” |
| `label_5` | Rótulo | 445 | 37 | 100 | 32 | 645 | 54 | 145 | 46 | Rótulo: “Share with group” |
| `label_6` | Rótulo | 550 | 37 | 120 | 32 | 798 | 54 | 174 | 46 | Rótulo: “Allow anyone to copy” |
| `label_7` | Rótulo | 10 | 79 | 100 | 16 | 14 | 115 | 145 | 23 | Rótulo: “Objects” |
| `icon` | Ícone | 112 | 79 | 18 | 16 | 162 | 115 | 26 | 23 | Ícone |
| `objects_c` | Caixa de marcar | 175 | 79 | 100 | 16 | 254 | 115 | 145 | 23 | Objetos: próximo dono copia |
| `objects_m` | Caixa de marcar | 275 | 79 | 100 | 16 | 399 | 115 | 145 | 23 | Objetos: próximo dono modifica |
| `objects_t` | Caixa de marcar | 375 | 79 | 100 | 16 | 544 | 115 | 145 | 23 | Objetos: próximo dono transfere |
| `objects_s` | Caixa de marcar | 475 | 79 | 120 | 16 | 689 | 115 | 174 | 23 | Objetos: compartilhar com o grupo |
| `objects_e` | Caixa de marcar | 595 | 79 | 100 | 16 | 863 | 115 | 145 | 23 | Objetos: qualquer pessoa copia |
| `label_8` | Rótulo | 10 | 99 | 100 | 16 | 14 | 144 | 145 | 23 | Rótulo: “Uploads” |
| `icon` | Ícone | 112 | 99 | 18 | 16 | 162 | 144 | 26 | 23 | Ícone |
| `uploads_c` | Caixa de marcar | 175 | 99 | 100 | 16 | 254 | 144 | 145 | 23 | Envios: próximo dono copia |
| `uploads_m` | Caixa de marcar | 275 | 99 | 100 | 16 | 399 | 144 | 145 | 23 | Envios: próximo dono modifica |
| `uploads_t` | Caixa de marcar | 375 | 99 | 100 | 16 | 544 | 144 | 145 | 23 | Envios: próximo dono transfere |
| `uploads_s` | Caixa de marcar | 475 | 99 | 120 | 16 | 689 | 144 | 174 | 23 | Envios: compartilhar com o grupo |
| `uploads_e` | Caixa de marcar | 595 | 99 | 100 | 16 | 863 | 144 | 145 | 23 | Envios: qualquer pessoa copia |
| `label_9` | Rótulo | 10 | 119 | 100 | 16 | 14 | 173 | 145 | 23 | Rótulo: “Scripts” |
| `icon` | Ícone | 112 | 119 | 18 | 16 | 162 | 173 | 26 | 23 | Ícone |
| `scripts_c` | Caixa de marcar | 175 | 119 | 100 | 16 | 254 | 173 | 145 | 23 | Scripts: próximo dono copia |
| `scripts_m` | Caixa de marcar | 275 | 119 | 100 | 16 | 399 | 173 | 145 | 23 | Scripts: próximo dono modifica |
| `scripts_t` | Caixa de marcar | 375 | 119 | 100 | 16 | 544 | 173 | 145 | 23 | Scripts: próximo dono transfere |
| `scripts_s` | Caixa de marcar | 475 | 119 | 120 | 16 | 689 | 173 | 174 | 23 | Scripts: compartilhar com o grupo |
| `scripts_e` | Caixa de marcar | 595 | 119 | 100 | 16 | 863 | 173 | 145 | 23 | Scripts: qualquer pessoa copia |
| `label_10` | Rótulo | 10 | 139 | 100 | 16 | 14 | 202 | 145 | 23 | Rótulo: “Notecards” |
| `icon` | Ícone | 112 | 139 | 18 | 16 | 162 | 202 | 26 | 23 | Ícone |
| `notecards_c` | Caixa de marcar | 175 | 139 | 100 | 16 | 254 | 202 | 145 | 23 | Notas: próximo dono copia |
| `notecards_m` | Caixa de marcar | 275 | 139 | 100 | 16 | 399 | 202 | 145 | 23 | Notas: próximo dono modifica |
| `notecards_t` | Caixa de marcar | 375 | 139 | 100 | 16 | 544 | 202 | 145 | 23 | Notas: próximo dono transfere |
| `notecards_s` | Caixa de marcar | 475 | 139 | 120 | 16 | 689 | 202 | 174 | 23 | Notas: compartilhar com o grupo |
| `notecards_e` | Caixa de marcar | 595 | 139 | 100 | 16 | 863 | 202 | 145 | 23 | Notas: qualquer pessoa copia |
| `label_11` | Rótulo | 10 | 159 | 100 | 16 | 14 | 231 | 145 | 23 | Rótulo: “Gestures” |
| `icon` | Ícone | 112 | 159 | 18 | 16 | 162 | 231 | 26 | 23 | Ícone |
| `gestures_c` | Caixa de marcar | 175 | 159 | 100 | 16 | 254 | 231 | 145 | 23 | Gestos: próximo dono copia |
| `gestures_m` | Caixa de marcar | 275 | 159 | 100 | 16 | 399 | 231 | 145 | 23 | Gestos: próximo dono modifica |
| `gestures_t` | Caixa de marcar | 375 | 159 | 100 | 16 | 544 | 231 | 145 | 23 | Gestos: próximo dono transfere |
| `gestures_s` | Caixa de marcar | 475 | 159 | 120 | 16 | 689 | 231 | 174 | 23 | Gestos: compartilhar com o grupo |
| `gestures_a` | Caixa de marcar | 595 | 159 | 100 | 16 | 863 | 231 | 145 | 23 | Gestos: qualquer pessoa copia |
| `label_12` | Rótulo | 10 | 179 | 100 | 16 | 14 | 260 | 145 | 23 | Rótulo: “Wearables” |
| `icon` | Ícone | 112 | 179 | 18 | 16 | 162 | 260 | 26 | 23 | Ícone |
| `wearables_c` | Caixa de marcar | 175 | 179 | 100 | 16 | 254 | 260 | 145 | 23 | Roupas: próximo dono copia |
| `wearables_m` | Caixa de marcar | 275 | 179 | 100 | 16 | 399 | 260 | 145 | 23 | Roupas: próximo dono modifica |
| `wearables_t` | Caixa de marcar | 375 | 179 | 100 | 16 | 544 | 260 | 145 | 23 | Roupas: próximo dono transfere |
| `wearables_s` | Caixa de marcar | 475 | 179 | 120 | 16 | 689 | 260 | 174 | 23 | Roupas: compartilhar com o grupo |
| `wearables_e` | Caixa de marcar | 595 | 179 | 100 | 16 | 863 | 260 | 145 | 23 | Roupas: qualquer pessoa copia |
| `label_13` | Rótulo | 10 | 199 | 100 | 16 | 14 | 289 | 145 | 23 | Rótulo: “Settings” |
| `icon` | Ícone | 112 | 199 | 18 | 16 | 162 | 289 | 26 | 23 | Ícone |
| `env_settings_c` | Caixa de marcar | 175 | 199 | 100 | 16 | 254 | 289 | 145 | 23 | Ambientes: próximo dono copia _(desligado ao abrir)_ |
| `env_settings_m` | Caixa de marcar | 275 | 199 | 100 | 16 | 399 | 289 | 145 | 23 | Ambientes: próximo dono modifica |
| `env_settings_t` | Caixa de marcar | 375 | 199 | 100 | 16 | 544 | 289 | 145 | 23 | Ambientes: próximo dono transfere |
| `env_settings_s` | Caixa de marcar | 475 | 199 | 120 | 16 | 689 | 289 | 174 | 23 | Ambientes: compartilhar com o grupo _(desligado ao abrir)_ |
| `env_settings_e` | Caixa de marcar | 595 | 199 | 100 | 16 | 863 | 289 | 145 | 23 | Ambientes: qualquer pessoa copia _(desligado ao abrir)_ |
| `label_14` | Rótulo | 10 | 219 | 100 | 16 | 14 | 318 | 145 | 23 | Rótulo: “Materials” |
| `icon` | Ícone | 112 | 219 | 18 | 16 | 162 | 318 | 26 | 23 | Ícone |
| `env_material_c` | Caixa de marcar | 175 | 219 | 100 | 16 | 254 | 318 | 145 | 23 | Materiais: próximo dono copia |
| `env_materials_m` | Caixa de marcar | 275 | 219 | 100 | 16 | 399 | 318 | 145 | 23 | Materiais: próximo dono modifica |
| `env_materials_t` | Caixa de marcar | 375 | 219 | 100 | 16 | 544 | 318 | 145 | 23 | Materiais: próximo dono transfere |
| `env_materials_s` | Caixa de marcar | 475 | 219 | 120 | 16 | 689 | 318 | 174 | 23 | Materiais: compartilhar com o grupo |
| `env_materials_e` | Caixa de marcar | 595 | 219 | 100 | 16 | 863 | 318 | 145 | 23 | Materiais: qualquer pessoa copia |
| `ok` | Botão | 475 | 247 | 100 | 20 | 689 | 358 | 145 | 29 | Guarda as permissões padrão |
| `cancel` | Botão | 580 | 247 | 100 | 20 | 841 | 358 | 145 | 29 | Fecha sem guardar |

## Preferências: pastas de destino dos envios (`upload-folders`)

**Estados condicionais**

- Painel das preferências: mostra para onde cada tipo de envio vai; muda-se pelo menu do inventário.

| ID original | Componente | X | Y | W | H | X LV | Y LV | W LV | H LV | Funcionalidade |
|---|---|---|---|---|---|---|---|---|---|---|
| `title` | Rótulo | 33 | 10 | 250 | 12 | 48 | 14 | 362 | 17 | Rótulo: “Current destination folders for uploads” |
| `title_models` | Rótulo | 37 | 39 | 100 | 12 | 54 | 57 | 145 | 17 | Rótulo: “Images” |
| `upload_textures` | Rótulo | 37 | 56 | 370 | 27 | 54 | 81 | 536 | 39 | Pasta de destino das imagens |
| `title_sounds` | Rótulo | 37 | 90 | 100 | 12 | 54 | 130 | 145 | 17 | Rótulo: “Sounds” |
| `upload_sounds` | Rótulo | 37 | 107 | 370 | 27 | 54 | 155 | 536 | 39 | Pasta de destino dos sons |
| `title_animation` | Rótulo | 37 | 141 | 100 | 12 | 54 | 204 | 145 | 17 | Rótulo: “Animations” |
| `upload_animation` | Rótulo | 37 | 158 | 370 | 27 | 54 | 229 | 536 | 39 | Pasta de destino das animações |
| `title_model` | Rótulo | 37 | 192 | 100 | 12 | 54 | 278 | 145 | 17 | Rótulo: “Models” |
| `upload_models` | Rótulo | 37 | 209 | 370 | 27 | 54 | 303 | 536 | 39 | Pasta de destino dos modelos |
| `title_pbr` | Rótulo | 37 | 243 | 100 | 12 | 54 | 352 | 145 | 17 | Rótulo: “PBR Materials” |
| `upload_pbr` | Rótulo | 37 | 260 | 370 | 27 | 54 | 377 | 536 | 39 | Pasta de destino dos materiais |
| `upload_help` | Rótulo | 33 | 293 | 387 | 30 | 48 | 425 | 561 | 44 | Como mudar a pasta de destino (pelo inventário) |
