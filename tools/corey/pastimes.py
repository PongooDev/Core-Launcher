"""What he does with the launcher's music, with time on his hands and at night. The places they need are in Pastimes.cs."""
from anims import A, H
from body import *
from extras import LC
from pieces import ROD, _line, hat, prop
from props import *

# ---- Music: headphones instead of his hat, nodding to a beat of 480 ms.
hat('headphones', 22, 29, '''
......pppppppp......
....ppppppppppppp...
...pppp......pppp...
..ppp..........ppp..
..pp............pp..
.dmm............mmd.
.dmm............mmd.
.dmm............mmd.
..mm............mm..
''')


def note(i, x, y):
    return outlined(text('.ww\n.w.\n.w.\nww.\nww.', C | {'w': SKY if i % 2 else YELLOW}, x, y))


A['headphones'] = anim([f(240, arm='down2', eyes='happy', over=note(0, 46, 24)), f(240, dy=1, arm='down', eyes='happy', lean=1, over=note(0, 47, 21)),
                        f(240, arm='down2', eyes='shut', over=note(0, 46, 18)), f(240, dy=1, arm='back', eyes='shut', over=note(1, 13, 26)),
                        f(240, arm='down2', eyes='happy', over=note(1, 12, 23)), f(240, dy=1, arm='down', eyes='happy', lean=-1, over=note(1, 13, 20)),
                        f(240, arm='down2', eyes='shut'), f(240, dy=1, arm='back', eyes='shut')], hide=['hand'], wear={'head': 'headphones'})

# ---- Fishing: the line goes over the edge he stands on.
_rod, _up = prop(ROD), prop({(19 - i // 5, 36 - i): (BROWN if i < 5 else ORANGE) for i in range(17)})
FISH = text('..sss...s\n.ssssS.ss\nskssssSs.\nssssssSss\n..SSS...s', C, 9, 34)
BOOT = text('.nnnn.\n.nNNn.\n.nnnn.\n.nnnn.\nnnnnn.\nnnnnnn\ndddddd', C, 11, 34)
LLAMA = text('f.f....\nfff....\nfkf....\nfft...f\n.fffff.\n.fuuff.\n.fffff.\n.f..f..\n.t..t..', LC, 10, 34)


def line(depth, pond, rod=_rod, x=16):
    end = min(62, 58 + depth) if not pond else 50 + depth // 2
    return (POND | rod if pond else rod) | _line(x, 29, end) | {(x, end): RED, (x - 1, end): RED, (x + 1, end): RED, (x, min(63, end + 1)): W}


POND = {(x, y): (W if (x + y * 3) % 7 == 0 else SKY if y == 52 else BLUE) for y in (52, 53) for x in range(9 + (y == 52) * 2, 23 - (y == 52) * 2)}


def fishing(catch, last, pond=False):
    bottom = 52 if pond else CELL
    water = POND if pond else {}
    rise = [shift(catch, 0, bottom - 1 - min(y for _x, y in catch) - up) for up in (5, 14)]
    rise = [{p: c for p, c in prop(px).items() if p[1] < bottom} for px in rise]
    a = shift(_up, 1, -1) | water
    return anim([f(300, arm='up', over=shift(_up, 0, -1)), f(900, look=(-2, 0), over=line(0, pond)), f(500, look=(-2, 0), over=line(1, pond)), f(900, look=(-2, 0), over=line(0, pond)),
                 f(110, eyes='shut', over=line(0, pond)), f(900, look=(1, 0), over=line(1, pond)), f(700, look=(-2, 0), over=line(0, pond)), f(400, look=(-2, 1), over=line(1, pond))]
                + [f(110, look=(-2, 1), eyes='wide', over=line(d, pond), dx=x) for d, x in ((4, 0), (2, 0), (4, -1), (2, 0), (4, -1), (3, 0))]
                + [f(130, arm='high', dy=1, eyes='squeeze', over=a | _line(16, 19, bottom - 6) | rise[0]), f(130, arm='high', dy=1, eyes='squeeze', over=a | _line(16, 19, bottom - 15) | rise[1])]
                + [f(160, arm='high', over=a | _line(16, 19, 34) | prop(shift(catch, d, 0)), **last) for d in (0, 1, 0, -1) * 3] + [f(300, **H)], False, hide=['hand', 'back'])


for _n, _p in (('fish', False), ('pond', True)):
    A[_n] = fishing(FISH, H, _p)
    A[_n + '_boot'] = fishing(BOOT, dict(eyes='wide', armr='side'), _p)
    A[_n + '_llama'] = fishing(LLAMA, dict(eyes='happy', armr='up'), _p)


# ---- A ramp in three pieces on his left; he slides back to where he stood.
def high(x):
    """The ramp's top at a column: 14 at x 3, nothing at x 27."""
    return max(0, round((27 - x) * 14 / 24))


def ramp(pieces):
    px = {}
    for n in range(pieces):                          # the low piece first
        for x in range(19 - n * 8, 27 - n * 8):
            for d in range(high(x)):
                y = 53 - d
                seam = x in (19 - n * 8,)
                px[(x, y)] = BROWN2 if seam or (d == high(x) - 1) else (BROWN if d % 4 else (176, 116, 70))
    return outlined(px)


_hu = outlined(text('ggg.\ngggn\nggg.\n..n.', C, 17, 28) | text('n\nn\nn\nn', C, 21, 30))
_hd = outlined(text('gg.\nggg\n.gg', C, 12, 36) | text('n\n.n\n..n\n...n\n....n', C, 15, 38))
_puff = {(8, 38): W, (10, 36): YELLOW, (6, 40): W, (13, 35): YELLOW}


def slide(ms, x, eyes='happy', **kw):
    return f(ms, sit='floor', eyes=eyes, arm='high', armr='high', dx=x - 32, raised=high(x - 5), under=ramp(3), **kw)


A['ramp'] = anim([fr for n in range(3) for fr in ([f(230, arm='high', look=(-1, 0), under=ramp(n), over=_hu)] + [f(90, arm='side', look=(-1, 0), eyes='shut', dy=1, under=ramp(n + 1), over=_hd | _puff), f(170, arm='high', look=(-1, 0), under=ramp(n + 1), over=_hu)] * 2)]
                 + [f(400, under=ramp(3), **H), f(130, dy=2, squash=1, arm='back', under=ramp(3)), f(130, dx=-7, raised=13, arm='high', armr='high', legs=((3, 3, 1), (9, 3, 1)), under=ramp(3), **H),
                    f(130, dx=-13, raised=17, arm='high', armr='high', legs=((3, 3, 1), (9, 3, 1)), under=ramp(3), **H), slide(500, 17, 'open'), slide(110, 18)]
                 + [slide(60, x) for x in (20, 22, 25, 28, 32)]
                 + [f(400, sit='floor', arm='high', armr='high', under=ramp(3), over=dust(1), **H), f(130, dy=1, squash=1, under=ramp(3), **H)]
                 + [f(140, arm='up', armr='up', dy=-3, legs=((3, 2, 1), (9, 2, 1)), under=ramp(3 - n), **H) if n % 2 else f(140, arm='side', armr='side', dy=1, under=ramp(3 - n), **H) for n in range(4)]
                 + [f(300, **H)], False, hide=['hand', 'back'])


# ---- A little chest on his right.
def chest(lid, light=0):
    px = text('uuuuuuuuuuuu\nuYYYuyyuYYYu\nuuuuuyyuuuuu\nUUUUUyyUUUUU\nuuuuuuuuuuuu\nUUUUUUUUUUUU', C, 46, 48)
    if lid:
        px |= text('uuuuuuuuuuuu\nYYYYYYYYYYYY\nUUUUUUUUUUUU', C, 47, 38) | {(x, y): (YELLOW if (x + y) % 3 else W) for x in range(47, 57) for y in range(45, 48)}
        px |= {(57, y): PURPLE2 for y in range(41, 48)}
    else:
        px |= text('.uuuuuuuuuu.\nuuuuuuuuuuuu\nYYYYYyyYYYYY', C, 46, 45)
    out = outlined(px)
    if light:
        rays = [(48, 34), (52, 31), (56, 33), (50, 28), (54, 26), (47, 30), (57, 29), (52, 36)]
        for n, (x, y) in enumerate(rays):
            if (n + light) % 3:
                out[(x, y - light % 2)] = YELLOW if n % 2 else (255, 236, 160)
                out[(x, y - 1 - light % 2)] = W
    return out


A['chest'] = anim([f(300, look=(1, 0), eyes='wide', over=chest(False)), f(600, look=(1, 0), over=chest(False))]
                  + [f(90, look=(1, 0), armr='side', eyes='happy', over=shift(chest(False), d, 0)) for d in (0, 1, 0, 1, 0, 1)] + [f(300, look=(1, 0), armr='side', over=chest(False))]
                  + [f(150, look=(1, 0), arm='up', eyes='wide', over=chest(True, n)) for n in (1, 2, 3)]
                  + [f(150, arm='high' if n % 2 else 'up', dy=-3 if n % 2 else 1, legs=((3, 2, 1), (9, 2, 1)) if n % 2 else STAND, over=chest(True, n), **H) for n in range(4, 16)] + [f(300, **H)], False, hide=['hand'])


# ---- A bush over him: only his eyes look out, until somebody comes near.
def bush(sway=0, up=0):
    px = {}
    for cx, cy, r in ((22, 47, 7), (42, 47, 7), (27, 40, 8), (37, 39, 8), (32, 45, 9)):
        for y in range(-r, r + 1):
            for x in range(-r, r + 1):
                if x * x + y * y <= r * r + 2 and cy + y < 54:
                    xx, yy = cx + x + (sway if cy + y < 42 else 0), cy + y
                    px[(xx, yy)] = (34, 120, 60) if (xx * 5 + yy * 3) % 11 < 4 or yy > 50 else (58, 170, 74)
    return px


BERRIES = {(24, 44): RED, (41, 45): RED, (30, 50): RED, (37, 48): RED, (21, 49): RED}


def hidden(eyes, sway=0):
    hole = {(x, y) for x in range(28, 39) for y in range(34, 38)}
    return {p: c for p, c in (outlined(bush(sway), K, B) | BERRIES).items() if p not in (hole if eyes else ())}


LEAVES = [((14, 34), (50, 32), (20, 24), (44, 22)), ((10, 38), (54, 37), (16, 26), (48, 25)), ((8, 45), (57, 44), (12, 34), (52, 32))]


def leaves(i):
    return {(x + a, y): (58, 170, 74) if a else (34, 120, 60) for x, y in LEAVES[i] for a in (0, 1)}


A['bush_in'] = anim([f(120, dy=2, squash=1, arm='back', over=hidden(False, 1)), f(120, over=hidden(False, -1)), f(400, over=hidden(False))], False, 'bush')
A['bush'] = anim([f(1500, over=hidden(True)), f(700, look=(-2, 0), over=hidden(True)), f(110, eyes='shut', over=hidden(True)), f(900, look=(1, 0), over=hidden(True)),
                  f(140, over=hidden(False, 1)), f(140, over=hidden(False, -1)), f(1300, over=hidden(False))], hide=['head', 'hand', 'back'])
A['bush_out'] = anim([f(90, dy=2, squash=1, over=hidden(False, 1)), f(120, eyes='happy', arm='high', armr='high', dy=-7, legs=((3, 6, 1), (9, 6, 1)), over=leaves(0)),
                      f(150, eyes='happy', arm='high', armr='high', dy=-8, legs=((2, 7, -1), (10, 7, 1)), over=leaves(1)), f(120, eyes='happy', arm='high', armr='high', dy=-4, legs=((3, 3, 1), (9, 3, 1)), over=leaves(2)),
                      f(130, eyes='happy', arm='side', armr='side', dy=1, squash=1)], False, 'cheer')
for _n in ('bush_in', 'bush_out'):
    A[_n]['hide'] = ['head', 'hand', 'back']

# ---- From behind the window's side
A['peek'] = anim([f(700, look=(-2, 0), arm='down'), f(110, eyes='shut'), f(500, look=(0, 0)), f(160, eyes='happy', arm='up'), f(160, eyes='happy', arm='up2')] + [f(160, eyes='happy', arm='up'), f(160, eyes='happy', arm='up2')] * 3, hide=['hand', 'back'])


# ---- At night: a fire, and something sweet on a stick.
def fire(i):
    flame = ('...y...\n..yo...\n..yoy..\n.yoroy.\n.oriro.\n.oriro.', '....y..\n...oy..\n..yoo..\n.yoroy.\n.oriro.\n.oriro.', '..y....\n..oy...\n.yooy..\n.yoroy.\n.oriro.\n.oriro.')[i % 3]
    px = outlined(text('.nnnnnnn.\nNNnNNNnNN', C, 46, 52) | text(flame, C, 47, 46))
    px[(48 + i % 3 * 2, 42 - i % 3)] = ORANGE
    return px


def stick(i, brown=False):
    return outlined({(41 + n, 44 - n // 3): BROWN for n in range(6)} | {(47 + a, 40 + b): ((226, 186, 130) if brown else W) for a in range(3) for b in range(3)}) | fire(i)


A['campfire'] = anim([f(170, sit='floor', armr='side', look=(1, 0), over=stick(i)) for i in range(18)] + [f(170, sit='floor', armr='side', eyes='happy', over=stick(i, True)) for i in range(18, 24)]
                     + [f(170, sit='floor', armr='mouth', chomp=i % 2, eyes='happy', over=fire(i)) for i in range(24, 32)]
                     + [f(170, sit='floor', eyes='half' if i % 6 < 4 else 'shut', over=fire(i)) for i in range(32, 46)], False, 'sleep', hide=['hand'])
