"""Makes everything in src/Core.Launcher/Assets/Corey from the drawings here. No packages needed: python tools/corey/build.py

Also checks that each look keeps Corey recognisable (see check_looks) and stops with a message if one doesn't.
"""
import json
import os
import sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from body import *
from extras import E
from icons import ICONS, cells, geometry
from pieces import LOOKS, P
from seasons import A
import bus
import drops
import intro
import pastimes
import trips
import storm

OUT = os.path.join(HERE, '..', '..', 'src', 'Core.Launcher', 'Assets', 'Corey')
COLUMNS = 16


def check_looks():
    """The eyes or glasses on the face, the mouth gap open, and nearly all of his green and outline visible."""
    rest, _ = pose()
    gap = [(x, y) for x in range(X0 + 5, X0 + BW) for y in range(Y0 + 6, Y0 + 10)]
    green = [p for p, c in rest.items() if c in (G, G2, HL)]
    for name, (_t, _g, _u, names, idle) in LOOKS.items():
        assert idle in A, (name, idle)
        for n in names:
            worst = {}
            for _ms, px in P[n]['frames']:
                assert all(0 <= x < CELL and 0 <= y < CELL for x, y in px), f'{n} leaves its cell'
                worst |= px
            if P[n]['slot'] != 'scene':
                assert not any(p in worst for p in gap), f'{n} fills the mouth gap'
        front = {p for n in names if P[n]['z'] >= 50 and P[n]['slot'] != 'scene' for p in P[n]['frames'][0][1]}
        seen = sum(p not in front for p in green) / len(green)
        assert seen > (.45 if 'suit' in names else .62), f'{name}: only {seen:.0%} of the green is visible'
        slots = [P[n]['slot'] for n in names if P[n]['slot'] != 'scene']
        assert len(slots) == len(set(slots)), f'{name}: two pieces in one slot'


def main():
    os.makedirs(OUT, exist_ok=True)
    check_looks()
    sheet, seen, palette = [], {}, [(0, 0, 0)]

    def cell(px):
        key = frozenset(px.items())
        if key not in seen:
            assert all(0 <= x < CELL and 0 <= y < CELL for x, y in px), 'a drawing leaves its cell'
            seen[key] = len(sheet)
            sheet.append(px)
            for c in px.values():
                if c not in palette:
                    palette.append(c)
        return seen[key]

    data = {'version': 1, 'cell': CELL, 'columns': COLUMNS, 'ground': GROUND, 'center': CENTER, 'glowCenter': [32, 43], 'glowSize': 56,
            'rest': REST, 'anims': {}, 'pieces': {}, 'looks': {}}
    for name, a in (A | E).items():
        out = {}
        if not a['loop']:
            out['loop'] = False
            out['next'] = a['next'] or 'idle'
        for k in ('scene', 'hide', 'wear'):
            if a[k]:
                out[k] = a[k]
        out['frames'] = []
        for fr in a['frames']:
            px, an = (fr['px'], REST) if 'px' in fr else pose(**fr['pose'])
            one = {'c': cell(px), 'ms': fr['ms']}
            one |= {n: v for n, v in an.items() if v != REST[n]}
            for k in ('under', 'over'):
                if fr[k]:
                    one[k] = cell({(x, y): c for (x, y), c in fr[k].items() if 0 <= x < CELL and 0 <= y < CELL})
            out['frames'].append(one)
        data['anims'][name] = out
    for name, p in P.items():
        data['pieces'][name] = {'slot': p['slot'], 'anchor': p['anchor'], 'z': p['z'], 'frames': [{'c': cell(px), 'ms': ms} for ms, px in p['frames']]}
    for name, (title, group, unlock, names, idle) in LOOKS.items():
        data['looks'][name] = {'name': title, 'group': group} | unlock | {'pieces': names, 'idle': idle}

    assert len(palette) <= 256, len(palette)
    index = {c: i for i, c in enumerate(palette) if i}
    rows = (len(sheet) + COLUMNS - 1) // COLUMNS
    grid = [bytearray(COLUMNS * CELL) for _ in range(rows * CELL)]
    for i, px in enumerate(sheet):
        for (x, y), c in px.items():
            grid[i // COLUMNS * CELL + y][i % COLUMNS * CELL + x] = index[c]
    write_png(os.path.join(OUT, 'corey.png'), COLUMNS * CELL, rows * CELL, grid, palette)
    lines = [f'"{k}": {json.dumps(v)}' for k, v in data.items() if k not in ('anims', 'pieces', 'looks')]
    for k in ('anims', 'pieces', 'looks'):
        lines.append(f'"{k}": {{\n' + ',\n'.join(f'  "{n}": {json.dumps(v, separators=(",", ":"))}' for n, v in data[k].items()) + '\n}')
    with open(os.path.join(OUT, 'corey.json'), 'w', encoding='utf-8', newline='\n') as f:
        f.write('{\n' + ',\n'.join(lines) + '\n}\n')

    size = 256                                      # the glow: strongest in the middle, gone well before the edge
    glow = []
    for y in range(size):
        row = bytearray()
        for x in range(size):
            d = min(1, (((x - 127.5) / 126) ** 2 + ((y - 127.5) / 126) ** 2) ** .5)
            t = 1 - d
            row += bytes(G) + bytes([int(60 * t * t * (3 - 2 * t) + .5)])
        glow.append(row)
    write_png(os.path.join(OUT, 'glow.png'), size, size, glow)

    with open(os.path.join(OUT, 'icons.xaml'), 'w', encoding='utf-8', newline='\n') as f:
        f.write('<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"\n                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">\n'
                '    <!-- Made by tools/corey/build.py from icons.py. 16 x 16 units; draw at 16 or 32 with SnapsToDevicePixels. -->\n')
        for n in ICONS:
            f.write(f'    <Geometry x:Key="Icon.{n}">{geometry(cells(n))}</Geometry>\n')
        f.write('</ResourceDictionary>\n')
    storm.build(OUT)
    intro.build(OUT)
    print(len(sheet), 'cells,', len(palette) - 1, 'colours,', len(data['anims']), 'animations,', len(P), 'pieces,', len(LOOKS), 'looks,', len(ICONS), 'icons')
    for n in sorted(os.listdir(OUT)):
        print(f'{os.path.getsize(os.path.join(OUT, n)):8d}  {n}')


if __name__ == '__main__':
    main()
