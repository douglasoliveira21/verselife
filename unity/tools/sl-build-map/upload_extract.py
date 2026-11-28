"""Where every widget of the Second Life upload windows ends up, with the same layout rules as the build tool (slmap.py). Read only: the downloaded files are data.
upload_map.py imports it to write docs/design/asset-upload-coordinate-map.{md,json}."""
import os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import slmap

WINDOWS = [   # file, key, what it is, header (0 for a panel)
    ('floater_model_preview.xml', 'model', 'Importar modelo 3D', slmap.HEADER),
    ('floater_animation_bvh_preview.xml', 'animation-bvh', 'Importar animação (BVH)', slmap.HEADER),
    ('floater_animation_anim_preview.xml', 'animation-anim', 'Importar animação (.anim)', slmap.HEADER),
    ('floater_image_preview.xml', 'image', 'Importar imagem', slmap.HEADER),
    ('floater_sound_preview.xml', 'sound', 'Importar som', slmap.HEADER),
    ('floater_bulk_upload.xml', 'bulk', 'Envio em lote (confirmação)', 0),
    ('floater_material_editor.xml', 'material', 'Editor de material PBR (também importa glTF)', slmap.HEADER),
    ('floater_perms_default.xml', 'default-perms', 'Permissões padrão do que se cria ou envia', slmap.HEADER),
    ('panel_preferences_uploads.xml', 'upload-folders', 'Preferências: pastas de destino dos envios', 0),
]


def extract(src):
    slmap.configure(src)
    result = []
    for filename, key, what, header in WINDOWS:
        window = slmap.floater(filename, key, header=header)
        window['what'] = what
        result.append(window)
    return result


if __name__ == '__main__':
    for w in extract(sys.argv[1]):
        print('=====', w['key'], w['file'], '%sx%s' % (w['width'], w['height']), 'resizable' if w['resizable'] else '', len(w['widgets']))
        for r in w['widgets']:
            text = r.get('label') or r.get('text') or r.get('tool_tip') or ''
            print('%-26s|%-10s|%-14s|%4s,%4s %4sx%-4s|%s%s' % (r['name'][:26], r['tag'][:10], r['tab'][:14], r['abs_x'], r['abs_y'], r['w'], r['h'], '' if r['visible'] else '(oculto) ', text[:50]))
