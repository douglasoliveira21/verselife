"""Writes the layout the game's upload windows are drawn from: the positions of docs/design/asset-upload-coordinate-map.json, only the windows the game has and only what it needs.
Run from the repository root: python -I unity/tools/sl-build-map/upload_layout.py"""
import io, json, os

# the windows the game draws from the map; the others join when their phase builds them
WINDOWS = ('model',)

root = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..'))
source = json.load(io.open(os.path.join(root, 'docs', 'design', 'asset-upload-coordinate-map.json'), encoding='utf-8'))
windows = []
for w in source['windows']:
    if w['key'] not in WINDOWS:
        continue
    widgets, seen = [], {}
    for r in w['widgets']:
        # the official build of the viewer shows the Havok analysis; the other panel is for builds without that library
        if 'physics analysis vhacd' in r['id']:
            continue
        # the original repeats some names in different panels: the second one gets a number
        name = r['name']
        seen[name] = seen.get(name, 0) + 1
        if seen[name] > 1:
            name = '%s#%d' % (name, seen[name])
        l = r['lifeverse']
        item = {'n': name, 't': r['type'], 'x': l['x'], 'y': l['y'], 'w': l['w'] or 0, 'h': l['h'] or 0}
        if r['tab'] != '(janela)':
            item['tab'] = r['tab']
        if not r['visibleAtLoad']:
            item['hidden'] = True
        widgets.append(item)
    windows.append({'key': w['key'], 'w': w['lifeverse']['w'], 'h': w['lifeverse']['h'], 'widgets': widgets})
target = os.path.join(root, 'unity', 'UnityClient', 'Assets', 'LifeVerse', 'UI', 'Resources', 'LifeVerse', 'UI', 'UploadLayout.json')
text = json.dumps({'source': source['source']['tag'], 'scale': source['lifeverse']['scale'], 'windows': windows}, ensure_ascii=False, separators=(',', ':'))
io.open(target, 'w', encoding='utf-8', newline='\n').write(text.replace('},{', '},\n{') + '\n')
print('widgets', sum(len(w['widgets']) for w in windows), 'bytes', os.path.getsize(target))
