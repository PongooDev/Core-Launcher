"""Checking picture: looks standing still. look_pieces.py <out.png> <scale> <dark|light|mid> <cols> <looks...>"""
import sys
sys.path.insert(0, __import__('os').path.dirname(__import__('os').path.abspath(__file__)))
from pieces import *
BG = {'dark': (26, 10, 46, 255), 'light': (232, 236, 244, 255), 'mid': (124, 82, 166, 255)}


def at_time(frames, t):
    total = sum(ms for ms, _ in frames)
    t = t % total if total else 0
    for ms, px in frames:
        if t < ms or not total:
            return px
        t -= ms


def compose(look, pieceframe=0, fr=None, a=None):
    names = LOOKS[look][3]
    if a:
        names = [n for n in names if P[n]['slot'] not in a['hide'] and P[n]['slot'] not in a['wear'] and (a['scene'] or P[n]['slot'] != 'scene')] + list(a['wear'].values())
    body, an = pose(**(fr['pose'] if fr else {}))
    out = dict((fr or {}).get('under') or {})
    order = sorted((P[n]['z'], n) for n in names)
    def add(z0, z1):
        for z, n in order:
            if z0 <= z < z1:
                a = P[n]['anchor']
                r, q = REST[a], an.get(a, REST[a])
                out.update(shift(at_time(P[n]['frames'], pieceframe * 200), q[0] - r[0], q[1] - r[1]))
    add(0, 50); out.update(body); add(50, 99)
    out.update((fr or {}).get('over') or {})
    return out


if __name__ == '__main__':
    k, cols = int(sys.argv[2]), int(sys.argv[4])
    names = sys.argv[5:] or list(LOOKS)
    c = Canvas(cols * CELL * k, (len(names) + cols - 1) // cols * CELL * k, BG[sys.argv[3]])
    for i, n in enumerate(names):
        c.draw(compose(n, 1), i % cols * CELL * k, i // cols * CELL * k, k)
    c.save(sys.argv[1])
