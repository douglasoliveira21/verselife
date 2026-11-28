"""Writes docs/design/asset-upload-coordinate-map.{md,json} from the upload windows of the viewer (upload_extract.py).
Run from the repository root: python -I unity/tools/sl-build-map/upload_map.py <viewer-src>"""
import io, json, os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import upload_extract

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..'))
COMMIT = 'e960123230d521e8557a9582100bebcac36a7ca2'
TAG = 'Second_Life_Release#e960123-26.4'
SCALE = 1.45                       # the same as the build tool, so both read with the same type size
REFERENCE = (1920, 1080)
TALLEST = 990                      # proposed: a window taller than this scrolls (only the material editor)

KIND = {'button': 'Botão', 'text': 'Rótulo', 'check_box': 'Caixa de marcar', 'spinner': 'Campo numérico', 'combo_box': 'Lista suspensa', 'panel': 'Painel', 'tab_container': 'Abas',
        'line_editor': 'Campo de texto', 'texture_picker': 'Seletor de textura', 'color_swatch': 'Amostra de cor', 'slider': 'Controle deslizante', 'view_border': 'Divisor', 'icon': 'Ícone',
        'scroll_list': 'Lista', 'text_editor': 'Área de texto', 'scroll_container': 'Área rolável', 'layout_stack': 'Pilha de leiaute', 'layout_panel': 'Faixa da pilha', 'last_tab': 'Marcador de aba', 'drawn': 'Área desenhada pelo código'}

# The preview areas of the image and BVH windows are not in the XML: postBuild() builds them from constants (bottom-left origin).
RESIZE_HANDLE_WIDTH = 11            # indra/llui/llresizehandle.h
PREVIEW_HPAD = int(RESIZE_HANDLE_WIDTH * 2 ** -0.5) + 2
DRAWN = {  # window: (name, texture height, vertical pad, button height, file, line, description)
    'image': ('mPreviewRect', 320, -24 + 35, 16 + 7 + 16 + 35, 'llfloaterimagepreview.cpp', 110, 'Prévia da imagem (plana, no avatar ou no prim esculpido); arrastar gira ou desloca, a roda aproxima'),
    'animation-bvh': ('mPreviewRect', 300, 35, 16 + 35, 'llfloaterbvhpreview.cpp', 206, 'Prévia da animação num avatar; arrastar gira, a roda aproxima'),
}


def drawn(window):
    name, texture, vpad, button, source, line, does = DRAWN[window['key']]
    top, bottom = texture + vpad, PREVIEW_HPAD + button + PREVIEW_HPAD
    D[window['key'] + ':' + name] = does
    return {'id': window['key'] + '/' + name, 'name': name, 'tag': 'drawn', 'tab': '(janela)', 'source': source, 'line': line, 'visible': True, 'enabled': True, 'notes': ['calculada das constantes de postBuild()'],
            'abs_x': PREVIEW_HPAD, 'abs_y': window['height'] - top, 'w': window['width'] - 2 * PREVIEW_HPAD, 'h': top - bottom}

LODS = {'high': 'alto', 'medium': 'médio', 'low': 'baixo', 'lowest': 'mínimo'}
D = {  # what each control does; names are the original ones. "window:name" wins over "name"
    'name_form': 'Nome do item (até 63 caracteres; começa com o nome do arquivo)', 'description_form': 'Descrição do item (até 127 caracteres)', 'ok_btn': 'Envia ao servidor, mostrando o preço', 'cancel_btn': 'Fecha sem enviar',
    'info_text': 'Aviso sobre o envio (preenchido pelo código)', 'model:description_form': 'Nome do modelo (o campo se chama description_form no original)', 'model:cancel_btn': 'Fecha sem enviar', 'model:ok_btn': 'Envia o modelo (aparece depois do cálculo; liga quando o servidor autoriza)',
    'calculate_btn': 'Pede ao servidor os pesos e o preço', 'reset_btn': 'Limpa os ajustes e o formulário', 'import_tab': 'Abas: Nível de detalhe, Física, Opções de envio, Substituições, Registro',
    'gen_normals': 'Gerar as normais de novo', 'crease_angle': 'Ângulo de suavização das normais (0–180, padrão 75)', 'lod_status_message_text': 'Aviso sobre os níveis de detalhe', 'lod_status_message_icon': 'Ícone do aviso',
    'physics_lod_combo': 'De onde vem a forma física: um nível de detalhe, arquivo próprio ou caixa', 'physics_file': 'Arquivo da malha física', 'physics_browse': 'Escolher o arquivo da malha física',
    'Method': 'Método de decomposição', 'Decompose Quality': 'Qualidade da decomposição', 'Cosine%': 'Suavização antes de decompor', 'Close Holes (Slow)': 'Fechar buracos (lento)', 'Decompose': 'Analisar (dividir em cascos)', 'decompose_cancel': 'Cancela a análise',
    'Fill Mode': 'Modo de preenchimento', 'Voxel Resolution': 'Resolução dos voxels', 'Num Hulls': 'Cascos por malha', 'Num Vertices': 'Vértices por casco', 'Error Tolerance': 'Tolerância de erro', 'Analyze': 'Analisar', 'analyze_cancel': 'Cancela a análise',
    'Simplify Method': 'Método de simplificação', 'Combine Quality': 'Passadas', 'Detail Scale': 'Escala de detalhe', 'Retain%': 'Quanto manter (%)', 'Simplify': 'Simplificar os cascos', 'simplify_cancel': 'Cancela a simplificação',
    'physics_triangles': 'Triângulos físicos', 'physics_points': 'Vértices físicos', 'physics_hulls': 'Cascos', 'physics_status_message_text': 'Aviso sobre a física',
    'import_scale': 'Escala do modelo (0,01–64; 1 = como veio)', 'import_dimensions': 'Medidas finais em metros', 'upload_textures': 'Enviar junto as texturas do arquivo',
    'upload_skin': 'Enviar os pesos de pele', 'upload_joints': 'Enviar as posições das juntas', 'lock_scale_if_joint_position': 'Travar a escala quando há posições de junta', 'pelvis_offset': 'Subir ou descer o avatar (−3 a 3)',
    'skin_too_many_joints': 'Erro: juntas demais', 'skin_unknown_joint': 'Erro: junta desconhecida', 'joints_list': 'Juntas do modelo', 'pos_overrides_list': 'Posições substituídas da junta escolhida', 'conflicts_description': 'Quantas juntas conflitam',
    'log_text': 'Registro do que a leitura e o cálculo fizeram', 'verbose_logging': 'Registro detalhado',
    'upload_fee': 'Preço do envio', 'prim_weight': 'Impacto no terreno', 'download_weight': 'Peso de download', 'physics_weight': 'Peso físico', 'server_weight': 'Peso no servidor', 'price_breakdown': 'Preço por parte: download, física, instâncias, texturas, modelo', 'physics_breakdown': 'Custo físico: casco base, malha, analisada',
    'warning_title': 'Título do aviso de permissão', 'warning_message': 'Aviso: sem direito de enviar modelos', 'status': 'Estado do carregamento ou do envio',
    'preview_panel': 'Visualização 3D do modelo (desenhada pelo código)', 'preview_lod_combo': 'Nível mostrado na visualização', 'show_edges': 'Mostrar arestas', 'show_physics': 'Mostrar a física', 'show_textures': 'Mostrar texturas', 'show_skin_weight': 'Mostrar pesos de pele', 'show_joint_overrides': 'Mostrar juntas substituídas', 'show_joint_positions': 'Mostrar juntas', 'physics_explode': 'Afastar os cascos na visualização (0–3)',
    'priority': 'Prioridade da animação (0–4)', 'loop_check': 'Repetir', 'loop_in_point': 'Início da repetição (%)', 'loop_out_point': 'Fim da repetição (%)', 'hand_pose_combo': 'Pose das mãos (13)', 'emote_combo': 'Expressão do rosto (nenhuma + 19)', 'preview_base_anim': 'Ver enquanto: parado, andando, sentado ou voando',
    'ease_in_time': 'Entrada suave (0–10 s)', 'ease_out_time': 'Saída suave (0–10 s)', 'play_btn': 'Reproduzir', 'pause_btn': 'Pausar (ocupa o lugar de Reproduzir)', 'stop_btn': 'Parar', 'playback_slider': 'Posição na animação', 'bad_animation_text': 'Erro de leitura da animação',
    'clothing_type_combo': 'Ver a imagem como: imagem, cabelo, cabeça, tronco, pernas, saia ou prim esculpido', 'bad_image_text': 'Erro de leitura da imagem', 'lossless_check': 'Compressão sem perdas (só imagens pequenas)',
    'number_of_items': 'Quantos arquivos vão', 'textures_2k_warning': 'Aviso: texturas serão reduzidas a 2048 px', 'upload_2k': 'Reduzir texturas a no máximo 1024 px', 'upload_cost': 'Preço total', 'upload_btn': 'Envia todos', 'new_folder_textbox': 'Link sobre a redução das texturas',
    'double sided': 'Material dos dois lados', 'base_color_texture': 'Textura de cor base', 'base color': 'Tom da cor base', 'transparency': 'Opacidade', 'alpha mode': 'Transparência: nenhuma, mistura ou máscara', 'alpha cutoff': 'Corte da máscara', 'metallic_roughness_texture': 'Textura de oclusão, aspereza e metal', 'metalness factor': 'Fator de metal', 'roughness factor': 'Fator de aspereza', 'emissive_texture': 'Textura emissiva', 'emissive color': 'Tom emissivo', 'normal_texture': 'Textura normal',
    'unsaved_changes': 'Aviso de mudanças não salvas', 'save': 'Salvar (envia as texturas novas)', 'save_as': 'Salvar como', 'total_upload_fee': 'Preço total das texturas', 'material:cancel': 'Fecha o editor', 'materials_scroll': 'Parte rolável com os canais do material',
    'default-perms:ok': 'Guarda as permissões padrão', 'default-perms:cancel': 'Fecha sem guardar',
    'upload_help': 'Como mudar a pasta de destino (pelo inventário)', 'upload-folders:upload_textures': 'Pasta de destino das imagens', 'upload_sounds': 'Pasta de destino dos sons', 'upload_animation': 'Pasta de destino das animações', 'upload_models': 'Pasta de destino dos modelos', 'upload_pbr': 'Pasta de destino dos materiais',
}
for key, word in LODS.items():
    D.update({'lod_source_' + key: 'Nível %s: de onde vem (arquivo, gerar automático/preciso/solto%s)' % (word, '' if key == 'high' else ', usar o de cima'), 'lod_file_' + key: 'Nível %s: arquivo' % word, 'lod_browse_' + key: 'Nível %s: escolher arquivo' % word,
              'lod_mode_' + key: 'Nível %s: limite por triângulos ou por erro' % word, 'lod_triangle_limit_' + key: 'Nível %s: limite de triângulos' % word, 'lod_error_threshold_' + key: 'Nível %s: erro máximo' % word,
              key + '_triangles': 'Nível %s: triângulos' % word, key + '_vertices': 'Nível %s: vértices' % word, key + '_status': 'Nível %s: estado' % word, 'status_icon_' + key: 'Nível %s: ícone do estado' % word, key + '_label': 'Rótulo do nível %s' % word})
for kind, word in (('objects', 'objetos'), ('uploads', 'envios'), ('scripts', 'scripts'), ('notecards', 'notas'), ('gestures', 'gestos'), ('wearables', 'roupas'), ('env_settings', 'ambientes'), ('env_materials', 'materiais'), ('env_material', 'materiais')):
    for letter, right in (('c', 'próximo dono copia'), ('m', 'próximo dono modifica'), ('t', 'próximo dono transfere'), ('s', 'compartilhar com o grupo'), ('e', 'qualquer pessoa copia'), ('a', 'qualquer pessoa copia')):
        D['%s_%s' % (kind, letter)] = '%s: %s' % (word.capitalize(), right)

MENU = [('Image...', 'Importar imagem', 'Ctrl+U', 'tga, bmp, jpg, jpeg, png', 'preço mostrado na janela'), ('Sound (L$[COST])...', 'Importar som', '—', 'wav', 'preço no próprio menu'),
        ('Animation (L$[COST])...', 'Importar animação', '—', 'bvh, anim', 'preço no próprio menu'), ('Model...', 'Importar modelo 3D', 'Ctrl+Alt+U', 'dae, gltf, glb', 'preço calculado pelo servidor na janela'),
        ('Material...', 'Importar material PBR', '—', 'gltf, glb', 'preço por textura no editor'), ('Bulk...', 'Envio em lote', '—', 'todos os acima (menos modelos)', 'preço total na confirmação')]

STATES = {
    'model': ['Ao abrir: **Calcular peso e preço** visível; **Upload** escondido (`ok_btn` oculto).',
              'Calcular: limpa o registro, esconde **Calcular**, mostra **Upload** desligado e pede a cotação (`onClickCalculateBtn`).',
              '**Upload** liga só com permissão da conta, endereço de envio devolvido pelo servidor e modelo sem erros (`isModelUploadAllowed`).',
              'Qualquer ajuste volta a **Calcular** e os pesos viram "a calcular" (`toggleCalculateButton(true)`).',
              '**Calcular** some se o esqueleto não serve para enviar posições de juntas.',
              'Cada nível de detalhe mostra arquivo e botão, ou modo e limite, conforme a origem escolhida (visibilidade controlada pelo código).',
              'Física: o painel de análise é um dos dois, conforme a biblioteca de decomposição. Na compilação oficial (com Havok) aparecem a análise `havok` e o passo 3 de simplificação; sem Havok só a análise `vhacd`, e a simplificação fica oculta (`llmodelpreview.cpp:2629-2638`). **Analisar/Simplificar** viram **Cancelar** enquanto rodam.',
              'Campo e botão do arquivo físico só ligam quando a origem é um arquivo.',
              'Pesos de pele só ligam em modelo com esqueleto; travar escala só com posições de junta; os dois avisos de junta só aparecem com erro.',
              'Sem direito de enviar: título e aviso aparecem (`warning_title`, `warning_message`).', 'O controle de afastar cascos só aparece com a física visível.'],
    'animation-bvh': ['**Pausar** ocupa o lugar de **Reproduzir** enquanto toca.', 'Mexer no início ou no fim da repetição marca **Loop**.', 'Entrada suave limitada à duração menos a saída suave (e vice-versa).', 'Arquivo ilegível ou com mais de 60 s: mensagem em `bad_animation_text`.'],
    'animation-anim': ['Só nome, descrição, preço e cancelar: um `.anim` já traz prioridade, repetição e transições dentro do arquivo.'],
    'image': ['Imagem ilegível: aviso visível, lista de visualização e **Upload** desligados.', '"Compressão sem perdas" só liga para imagens pequenas.', '"Ver como" mostra a imagem numa parte de avatar ou num prim esculpido (visualização 3D desenhada pelo código).'],
    'sound': ['O arquivo é conferido **antes** de a janela abrir: WAV PCM, 44,1 kHz, 8 ou 16 bits, 1 ou 2 canais, até 30 s; se não servir, só aparece a mensagem de erro.', 'A janela **não** tem reproduzir nem parar.'],
    'bulk': ['Aviso, caixa "reduzir a 1024" e link só existem se houver textura maior que 1024 px; sem elas a janela encolhe.', 'A escolha de 1024/2048 é guardada e o preço é recalculado ao mudar.', 'É uma confirmação modal: não há lista de arquivos, progresso por arquivo nem repetição.'],
    'material': ['**Salvar** e **Salvar como** só ligam com mudanças.', 'Cada textura nova mostra o seu preço; o total soma as quatro.'],
    'default-perms': ['Linha "Uploads": as permissões que cada envio novo recebe.'],
    'upload-folders': ['Painel das preferências: mostra para onde cada tipo de envio vai; muda-se pelo menu do inventário.'],
}


def label_of(r):
    value = r.get('value') if r['tag'] == 'text' else None            # a text widget may carry its words in value=""
    return ' '.join((r.get('label') or r.get('text') or value or '').split())[:70]


def what_it_does(window, r):
    found = D.get(window + ':' + r['name']) or D.get(r['name'])
    if r['tag'] == 'text' and not (found and r['name'] not in ('text',)):
        words = label_of(r)
        return 'Rótulo: “%s”' % words if words else 'Texto preenchido pelo código'
    if found:
        return found
    if r['tag'] == 'view_border':
        return 'Divisor'
    if r['tag'] in ('panel', 'layout_stack', 'layout_panel', 'last_tab'):
        return 'Agrupamento' + (' (aba %s)' % r['label'] if r.get('label') else '')
    if r['tag'] == 'icon':
        return 'Ícone'
    return label_of(r) or r.get('tool_tip', '') or '—'


def main():
    windows = upload_extract.extract(sys.argv[1])
    for w in windows:
        if w['key'] in DRAWN:
            w['widgets'].append(drawn(w))
    out = {'source': {'repository': 'https://github.com/secondlife/viewer', 'tag': TAG, 'commit': COMMIT, 'license': 'LGPL-2.1 (fatos de leiaute extraídos; nenhum código copiado)'},
           'lifeverse': {'reference': list(REFERENCE), 'scale': SCALE, 'tallest': TALLEST}, 'menu': [dict(zip(('original', 'lifeverse', 'shortcut', 'formats', 'price'), m)) for m in MENU], 'windows': []}
    md = ['# Importação de assets: mapa de coordenadas', '',
          'Gerado por `unity/tools/sl-build-map/upload_map.py` a partir do visualizador oficial do Second Life, tag `%s` (commit `%s`). Os arquivos são LGPL-2.1: daqui saem só medidas, nomes e comportamentos; nenhum código foi copiado. O mesmo conteúdo, com mais campos (arquivo, linha, estados, chamadas), está em [asset-upload-coordinate-map.json](asset-upload-coordinate-map.json).' % (TAG, COMMIT), '',
          '## Como ler', '',
          '- **X, Y, W, H originais:** pixels do visualizador, contados do canto superior esquerdo da janela (cabeçalho incluído), calculados com as regras de leiaute de `llview.cpp` (inclusive posições relativas ao componente anterior e o leiaute antigo com origem embaixo). As duas áreas de prévia que só existem no C++ (imagem e animação BVH) saem das constantes de `postBuild()`. Nada foi medido em tela.',
          '- **X, Y, W, H LifeVerse:** relativos à janela, em pixels da referência 1920 × 1080, com a escala proposta **%s** (a mesma do editor de construção). A coluna "Janela" de cada seção diz onde ela abriria (centralizada, como no original).' % str(SCALE).replace('.', ','),
          '- Suposições: espaçamento 0 dentro de `layout_stack` (só o envio em lote); alturas padrão de botões e listas vindas dos modelos de widget; a prévia 3D do modelo ocupa o `preview_panel`.', '',
          '## Menu Upload (Construir › Upload, e o "+" do inventário)', '', '| Item original | No LifeVerse | Atalho | Formatos aceitos | Preço |', '|---|---|---|---|---|']
    md += ['| %s | %s | %s | %s | %s |' % m for m in MENU]
    md += ['', 'Todos os itens (menos o envio em lote) desligam quando a conta ou o lugar não permitem enviar (`File.EnableUpload`, `File.EnableUploadModel`, `File.EnableUploadMaterial`); o item de modelo só aparece com a função disponível.', '']
    summary = ['## Janelas', '', '| Janela | Arquivo | Original (L × A) | LifeVerse (L × A) | Abre em (1920 × 1080) | Redimensiona | Componentes |', '|---|---|---|---|---|---|---|']
    sections = []
    total = 0
    for w in windows:
        width, height = round(w['width'] * SCALE), round(w['height'] * SCALE)
        shown = min(height, TALLEST)
        at = (max(0, (REFERENCE[0] - width) // 2), max(8, (REFERENCE[1] - shown) // 2))
        size = '%d × %d' % (width, shown) + (' (rola; inteira: %d)' % height if shown < height else '')
        summary.append('| %s | `%s` | %d × %d | %s | %d, %d | %s | %d |' % (w['what'], w['file'], w['width'], w['height'], size, at[0], at[1], 'sim' if w['resizable'] else 'não', len(w['widgets'])))
        record = {'key': w['key'], 'file': w['file'], 'what': w['what'], 'title': w['title'], 'original': {'w': w['width'], 'h': w['height'], 'minW': w['min_width'], 'minH': w['min_height'], 'resizable': w['resizable']},
                  'lifeverse': {'x': at[0], 'y': at[1], 'w': width, 'h': shown, 'contentH': height}, 'states': STATES.get(w['key'], []), 'strings': w['strings'], 'widgets': []}
        section = ['## %s (`%s`)' % (w['what'], w['key']), '']
        if STATES.get(w['key']):
            section += ['**Estados condicionais**', ''] + ['- ' + s for s in STATES[w['key']]] + ['']
        section += ['| ID original | Componente | X | Y | W | H | X LV | Y LV | W LV | H LV | Funcionalidade |', '|---|---|---|---|---|---|---|---|---|---|---|']
        tab = None
        for r in w['widgets']:
            lv = {k: (None if r[k2] is None else round(r[k2] * SCALE)) for k, k2 in (('x', 'abs_x'), ('y', 'abs_y'), ('w', 'w'), ('h', 'h'))}
            does = what_it_does(w['key'], r) + ('' if r['visible'] else ' _(oculto ao abrir)_') + ('' if r['enabled'] else ' _(desligado ao abrir)_')
            if r['tab'] != tab:
                tab = r['tab']
                if tab != '(janela)' or any(x['tab'] != '(janela)' for x in w['widgets']):
                    section.append('| **%s** | | | | | | | | | | |' % ('Fora das abas' if tab == '(janela)' else 'Aba ' + tab))
            cell = lambda v: '—' if v is None else str(v)
            section.append('| `%s` | %s | %s | %s | %s | %s | %s | %s | %s | %s | %s |' % (r['name'].replace('|', '/'), KIND.get(r['tag'], r['tag']), cell(r['abs_x']), cell(r['abs_y']), cell(r['w']), cell(r['h']), cell(lv['x']), cell(lv['y']), cell(lv['w']), cell(lv['h']), does.replace('|', '/')))
            entry = {'id': r['id'], 'name': r['name'], 'type': r['tag'], 'tab': r['tab'], 'source': r['source'], 'line': r['line'], 'original': {'x': r['abs_x'], 'y': r['abs_y'], 'w': r['w'], 'h': r['h']}, 'lifeverse': lv,
                     'visibleAtLoad': r['visible'], 'enabledAtLoad': r['enabled'], 'does': what_it_does(w['key'], r), 'notes': r['notes']}
            for key in ('label', 'value', 'text', 'tool_tip', 'follows', 'min_val', 'max_val', 'increment', 'initial_value', 'items', 'callbacks', 'control_name'):
                if r.get(key) not in (None, '', []):
                    entry[key] = r[key]
            record['widgets'].append(entry)
            total += 1
        sections += section + ['']
        out['windows'].append(record)
    md += summary + ['', '**%d componentes** em %d janelas.' % (total, len(windows)), ''] + sections
    design = os.path.join(ROOT, 'docs', 'design')
    io.open(os.path.join(design, 'asset-upload-coordinate-map.md'), 'w', encoding='utf-8', newline='\n').write('\n'.join(md).rstrip() + '\n')
    io.open(os.path.join(design, 'asset-upload-coordinate-map.json'), 'w', encoding='utf-8', newline='\n').write(json.dumps(out, ensure_ascii=False, indent=1) + '\n')
    plain = [(w['key'], r['name']) for w in out['windows'] for r in w['widgets'] if r['does'] == '—']
    print('windows', len(windows), 'widgets', total, 'without description', len(plain), plain[:20])


if __name__ == '__main__':
    main()
