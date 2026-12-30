"""What he does with the launcher and the mouse: the bus, the glider, being thrown and being petted."""
from anims import A, H
from body import *
from extras import E, raw
from props import *


# ---- The bus. It faces right; its open back is where he stands: his feet at x 20, y 46 (LiveCorey.Trips.cs has the same numbers).
def balloon(cx, cy, rx, ry):
    px = {}
    for y in range(-ry, ry + 1):
        for x in range(-rx, rx + 1):
            if (x / (rx + .4)) ** 2 + (y / (ry + .4)) ** 2 <= 1:
                stripe = int(abs(x) / max(1, rx * (1 - (y / (ry + 1)) ** 2) ** .5) * 3)
                px[(cx + x, cy + y)] = (YELLOW if y < 6 else YELLOW2) if stripe == 1 else (MAGENTA if y < 6 else (196, 58, 214))
    for x in range(-rx + 7, -rx + 11):
        px[(cx + x, cy - ry + 3)] = PINK
    return px


def rope(x0, y0, x1, y1):
    n = max(abs(x1 - x0), abs(y1 - y0))
    return {(x0 + round((x1 - x0) * i / n), y0 + round((y1 - y0) * i / n)): C['C'] for i in range(n + 1)}


def bus(i):
    px = rope(18, 19, 9, 38) | rope(46, 19, 53, 37) | rope(25, 21, 27, 45)
    px |= outlined(balloon(32, 11, 18, 9), K, B)
    px |= outlined(text('ggg\nhhh', C, 31, 24)) | text(('.y.\n.o.', 'yoy\n.y.', '.o.\nyoy')[i % 3], C, 31, 22)
    b = text('''
......................bbbbbbbbbbbbbbbbbbbb...
......................bLLLLLLLLLLLLLLLLLLb...
......................bwssssbwssssbwssssbb...
......................bsssssbsssssbsssssSb...
g.....................bsssssbsssssbsssssSb...
g.....................bbbbbbbbbbbbbbbbbbbbb..
g.....................bbbbbbbbbbbbbbbbbbbbbyy
g.....................BBBBBBBBBBBBBBBBBBBBByy
bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb.
bLLbbLLbbLLbbLLbbLLbbbbbbbbbbbbbbbbbbbbbbbbb.
BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB.
''', C | {'L': SKY}, 9, 38)
    b |= {(x + a, 48 + c): (GREY if (a, c) in ((1, 1), (2, 1), (1, 2), (2, 2)) else DARK) for x in (15, 43) for a in range(4) for c in range(4) if (a, c) not in ((0, 0), (3, 0), (0, 3), (3, 3))}
    return px | outlined(b, K, B)


E['bus'] = raw([(110, bus(i)) for i in range(3)])


def puff(i):
    """Out of its back, away from him."""
    return text(('.g\ngg', '.gg\nggg\n.g.', 'g..g\n....\n.g..')[i], C | {'g': ((206, 212, 228), (174, 182, 204), (138, 146, 170))[i]}, (6, 3, 1)[i], (45, 42, 38)[i])


# It waits while the game loads: few pictures, for this may take minutes.
E['bus_wait'] = raw([(500, bus(0)), (500, bus(1)), (500, bus(2)), (300, bus(0) | puff(0)), (300, bus(1) | puff(1)), (400, bus(2) | puff(2))])
A['ride_wait'] = anim([f(1500, look=(1, 0)), f(120, eyes='shut'), f(1300, look=(-2, 0)), f(900, look=(0, -1)), f(120, eyes='shut'), f(1200, look=(0, 1)), f(700, **H)], hide=['hand'])
A['ride'] = anim([f(170, arm='up', **H), f(170, arm='up2', dy=1, **H), f(170, arm='high', **H), f(170, arm='up2', dy=1, **H)], hide=['hand'])


# ---- The glider: a striped wing on two straps, above any hat.
def glider(tilt):
    px = rope(22, 35, 15, 13 + tilt) | rope(42, 38, 49, 13 - tilt)
    wing = {}
    for x in range(-23, 24):
        top = 3 + x * x // 66 + (tilt if x < -8 else -tilt if x > 8 else 0)
        for y in range(7 if abs(x) < 20 else 5):
            wing[(32 + x, top + y)] = ((MAGENTA, PURPLE, SKY)[(x + 24) // 8 % 3]) if y < 5 else PURPLE2
    return px | outlined({p: c for p, c in wing.items() if p[1] >= 2}, K, B)


A['glide'] = anim([f(260, arm='high', armr='high', legs=((3 + a, 0, 1), (9 + a, 1, 1)), lean=0, over=glider(t), **H) for a, t in ((0, 0), (1, 1), (0, 0), (-1, -1))], hide=['hand'])


# ---- Thrown: he enjoys it.
A['tumble'] = anim([f(80, eyes=e, arm=a, armr=b, dy=-3, lean=l, legs=g) for e, a, b, l, g in
                    (('wide', 'high', 'side', -1, ((1, 2, -1), (9, 4, -1))), ('happy', 'side', 'high', 0, ((3, 4, 1), (10, 2, 1))),
                     ('wide', 'up', 'down', 1, ((4, 2, 1), (11, 3, 1))), ('happy', 'down', 'up', 0, ((2, 3, -1), (9, 1, 1))))], hide=['hand'])
A['bump'] = anim([f(110, eyes='squeeze', arm='side', armr='side', dy=-1, squash=1, legs=((2, 2, -1), (10, 2, 1)))], False, 'tumble', hide=['hand'])


# ---- Petted
HEART = 'rr.rr\nrrrrr\n.rrr.\n..r..'


def hearts(i):
    px = {}
    for n, (x, y0) in enumerate(((43, 33), (15, 31), (48, 27))):
        up = (i + n * 2) % 6
        if up < 5:
            px |= outlined(text(HEART if up else 'r.r\nrrr\n.r.', C | {'r': PINK if n % 2 else RED}, x + (up % 2), y0 - up * 3))
    return px


A['petted'] = anim([f(180, lean=l, dy=d, squash=q, arm=a, over=hearts(i), **H) for i, (l, d, q, a) in enumerate(((0, 0, 0, 'down'), (-1, 1, 0, 'down2'), (-1, 1, 1, 'down2'), (0, 0, 0, 'down'), (1, 1, 0, 'back'), (1, 1, 1, 'back')))], hide=['hand'])

# ---- Standing, with his eyes on the mouse: the same breathing as 'idle', so changing between them doesn't show.
for name, at in {'left': (-2, 0), 'right': (1, 0), 'up': (0, -1), 'upleft': (-2, -1), 'upright': (1, -1), 'down': (0, 1)}.items():
    A['gaze_' + name] = anim([f(900, look=at), f(300, dy=1, look=at), f(700, look=at), f(110, eyes='shut'), f(800, look=at), f(300, dy=1, look=at), f(500, look=at)], scene=True)
