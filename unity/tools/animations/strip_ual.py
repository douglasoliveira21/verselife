"""Makes the file of animations the game ships from the Universal Animation Library (Quaternius, CC0), "Standard" version.

Only the skeleton and the chosen animations are kept (no mesh, no textures), so about a sixth of the original goes into the game.
    python -I strip_ual.py <UAL1_Standard.glb> <out.bytes>
The animations keep their names. Source: https://quaternius.itch.io/universal-animation-library (see assets/licenses/).
"""
import json
import struct
import sys

KEEP = ['Idle_Loop', 'Idle_Talking_Loop', 'Walk_Loop', 'Walk_Formal_Loop', 'Jog_Fwd_Loop', 'Sprint_Loop',
        'Jump_Start', 'Jump_Loop', 'Jump_Land', 'Roll',
        'Crouch_Idle_Loop', 'Crouch_Fwd_Loop',
        'Sitting_Enter', 'Sitting_Idle_Loop', 'Sitting_Talking_Loop', 'Sitting_Exit',
        'Swim_Fwd_Loop', 'Swim_Idle_Loop']
SIZES = {'SCALAR': 4, 'VEC3': 12, 'VEC4': 16}


def main(source, target):
    data = open(source, 'rb').read()
    assert data[:4] == b'glTF', 'a binary glTF is needed'
    length = struct.unpack_from('<I', data, 12)[0]
    gltf = json.loads(data[20:20 + length])
    binary = data[20 + length + 8:]
    nodes = [{k: v for k, v in node.items() if k in ('name', 'children', 'translation', 'rotation', 'scale', 'matrix')} for node in gltf['nodes']]
    out = bytearray()
    views, accessors, copied = [], [], {}

    def copy(index):
        if index in copied:
            return copied[index]
        a = gltf['accessors'][index]
        view = gltf['bufferViews'][a['bufferView']]
        size = SIZES[a['type']]
        assert a['componentType'] == 5126, 'floats only'
        start = view.get('byteOffset', 0) + a.get('byteOffset', 0)
        stride = view.get('byteStride', size)
        block = b''.join(binary[start + i * stride:start + i * stride + size] for i in range(a['count']))
        views.append({'buffer': 0, 'byteOffset': len(out), 'byteLength': len(block)})
        out.extend(block)
        item = {'bufferView': len(views) - 1, 'componentType': 5126, 'count': a['count'], 'type': a['type']}
        for key in ('min', 'max'):
            if key in a:
                item[key] = a[key]
        accessors.append(item)
        copied[index] = len(accessors) - 1
        return copied[index]

    animations = []
    by_name = {a['name']: a for a in gltf['animations']}
    missing = [n for n in KEEP if n not in by_name]
    assert not missing, 'not in the file: %s' % missing
    for name in KEEP:
        animation = by_name[name]
        samplers, channels, seen = [], [], {}
        for channel in animation['channels']:
            node = channel['target'].get('node')
            path = channel['target']['path']
            # rotations of every bone, and where the hips go; nothing else is read by the game
            if path == 'scale' or (path == 'translation' and gltf['nodes'][node].get('name') not in ('pelvis', 'root')):
                continue
            index = channel['sampler']
            if index not in seen:
                s = animation['samplers'][index]
                seen[index] = len(samplers)
                samplers.append({'input': copy(s['input']), 'output': copy(s['output']), 'interpolation': s.get('interpolation', 'LINEAR')})
            channels.append({'sampler': seen[index], 'target': {'node': node, 'path': path}})
        animations.append({'name': name, 'samplers': samplers, 'channels': channels})

    doc = {'asset': {'version': '2.0', 'generator': 'LifeVerse strip_ual.py (Universal Animation Library by Quaternius, CC0)'},
           'scene': 0, 'scenes': gltf.get('scenes', [{'nodes': [0]}]), 'nodes': nodes, 'animations': animations,
           'accessors': accessors, 'bufferViews': views, 'buffers': [{'byteLength': len(out)}]}
    text = json.dumps(doc, separators=(',', ':')).encode()
    text += b' ' * (-len(text) % 4)
    out.extend(b'\0' * (-len(out) % 4))
    with open(target, 'wb') as f:
        f.write(struct.pack('<4sII', b'glTF', 2, 28 + len(text) + len(out)))
        f.write(struct.pack('<I4s', len(text), b'JSON'))
        f.write(text)
        f.write(struct.pack('<I4s', len(out), b'BIN\0'))
        f.write(out)
    print('%s: %d animations, %d bytes' % (target, len(animations), 28 + len(text) + len(out)))


if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2])
