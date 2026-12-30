"""Checking picture: every frame of the named animations in rows, with a look. look.py <out.png> <scale> <dark|light|mid> <look> <names...>"""
import sys
sys.path.insert(0, __import__('os').path.dirname(__import__('os').path.abspath(__file__)))
from seasons import A
from extras import E
import intro
from look_pieces import *
from pieces import LOOKS
k, look = int(sys.argv[2]), sys.argv[4]
T, L = 10, 4
W_, H_ = CELL - 2 * L, CELL - T
names = sys.argv[5:] or list(A)
al = A | E
rows = [(n, i) for n in names for i in range(0, len(al[n]['frames']), 10)]
cols = max(min(len(al[n]['frames']), 10) for n in names)
c = Canvas(cols * W_ * k, len(rows) * H_ * k, BG[sys.argv[3]])
for j, (n, s) in enumerate(rows):
    a = al[n]
    for i, fr in enumerate(a['frames'][s:s + 10]):
        if 'px' in fr:
            px = fr['px']
        else:
            px = compose(look if look != 'own' else n.replace('idle_', '') if n.startswith('idle_s') else 'plain', s + i, fr, a)
        c.draw({(x - L, y - T): v for (x, y), v in px.items() if L <= x < L + W_ and T <= y}, i * W_ * k, j * H_ * k, k)
c.save(sys.argv[1])
