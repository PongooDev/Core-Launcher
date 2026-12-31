"""What he does with the launcher and the mouse: riding on the bus, the glider, being thrown and being petted."""
from anims import A, H
from body import *
from props import *


def rope(x0, y0, x1, y1):
    n = max(abs(x1 - x0), abs(y1 - y0))
    return {(x0 + round((x1 - x0) * i / n), y0 + round((y1 - y0) * i / n)): C['C'] for i in range(n + 1)}


# ---- On the bus (bus.py). A loading game may take minutes: calm pictures, 240 ms or longer.
A['ride_wait'] = anim([f(1500, look=(1, 0)), f(120, eyes='shut'), f(1300, look=(-2, 0)), f(900, look=(0, -1)), f(120, eyes='shut'), f(1200, look=(0, 1)), f(700, **H)], hide=['hand'])
A['ride'] = anim([f(170, arm='up', **H), f(170, arm='up2', dy=1, **H), f(170, arm='high', **H), f(170, arm='up2', dy=1, **H)], hide=['hand'])
A['ride_wave'] = anim([f(260, arm=a, dy=d, **H) for a, d in (('up', 0), ('high', 0), ('up2', 1), ('high', 0), ('up', 0), ('high', 0), ('up2', 1))] + [f(700, **H)], False, 'ride_wait', hide=['hand'])
A['ride_bounce'] = anim([f(260, dy=d, squash=d, lean=l, arm=a, **H) for d, l, a in ((0, -1, 'side'), (1, 0, 'down'), (0, 1, 'side'), (1, 0, 'down')) * 3], False, 'ride_wait', hide=['hand'])
A['ride_point'] = anim([f(400, look=(1, 0)), f(300, armr='up', eyes='wide', look=(1, -1)), f(1300, armr='point', look=(1, -1)), f(260, armr='up', **H), f(260, armr='point', dy=1, **H), f(260, armr='up', **H), f(700, **H)],
                       False, 'ride_wait', hide=['hand'])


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
