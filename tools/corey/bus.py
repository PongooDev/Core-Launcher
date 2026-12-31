"""His bus: a flat-nosed little van under a striped balloon, with Core's C on it. He rides on its open back.

Drawn facing right; the ones to the left are mirrored here and get their C afterwards, so it stays a C both ways.
A picture is a balloon (it swings: BUS_TILTS) behind a van (its propeller turns, its burner burns, its springs give), and dust in front.
Flights.cs has the same numbers: the box (x 6 to 57, y 0 to 53) and his place, his feet at x 20, y 46. The wall in front of his
legs is a drawing of its own ('bus_wall'), so he stands in it and not before it.
"""
from extras import E
from body import *
from props import *

CREAM, CREAM2 = (255, 244, 220), (222, 200, 172)
LIGHT, NAVY = (112, 172, 255), (30, 74, 160)
MAGENTA2, MAGENTA3, YELLOW3 = (255, 142, 255), (176, 44, 200), (190, 124, 24)
FIRE = {'w': (255, 250, 214), 'y': YELLOW, 'o': ORANGE}
TILTS = (-2, -1, 0, 1, 2)

# Half the balloon's width, from its top row down: round above, narrow at its mouth.
HALF = (6, 9, 12, 14, 15, 16, 17, 17, 18, 18, 18, 18, 17, 17, 16, 15, 14, 12, 10, 8, 6, 5, 5)
MIDDLE, TOP = 32, 2


def lean(tilt, y):
    """The top swings further than the mouth."""
    return round(tilt * (len(HALF) - (y - TOP)) / 12)


def balloon(tilt, left):
    """Seven strips of cloth round it, lit from the upper left, Core's C on a patch in the middle, and its ropes."""
    from math import asin, pi
    px = {}
    for y0, x0, y1, x1 in ((TOP + 15, -14, 41, -21), (TOP + 15, 14, 33, 20)):
        n = y1 - y0
        for i in range(n + 1):
            y = y0 + i
            px[(MIDDLE + round(x0 + (x1 - x0) * i / n) + (lean(tilt, y) if y < TOP + len(HALF) else 0), y)] = C['C'] if i % 4 else C['n']
    cloth = {}
    sun = -1 if left else 1             # the light stays where it is when the bus is turned round
    for j, half in enumerate(HALF):
        for x in range(-half, half + 1):
            around = asin(max(-1, min(1, x / (half + .5)))) / (pi / 2)
            strip = int((around + 1) * 3.5)
            lit = around * sun * .7 + (j - 8) / 14
            warm = strip % 2 == 0
            tones = (MAGENTA2, MAGENTA, (206, 54, 230), MAGENTA3) if warm else ((255, 240, 140), YELLOW, YELLOW2, YELLOW3)
            cloth[(MIDDLE + x + lean(tilt, TOP + j), TOP + j)] = tones[0 if lit < -.72 else 1 if lit < .34 else 2 if lit < .92 else 3]
    # The skirt round its mouth
    for y in range(TOP + len(HALF) - 2, TOP + len(HALF)):
        cloth |= {(MIDDLE + x + lean(tilt, y), y): PURPLE2 if (x + y) % 3 == 0 else PURPLE for x in range(-HALF[-1], HALF[-1] + 1)}
    px |= outlined(cloth, K, B)
    return px


PATCH = '''
..wwwwwww..
.wwwwwwwww.
wwwGGGGGwww
wwGGGGGGGww
wwGGkkkkkww
wwGGkwwwwww
wwGGkwwwwww
wwGGGGGGGww
wwDGGGGGDww
.wwkkkkkkw.
..cwwwwwc..
'''


def patch(tilt):
    return {(x + lean(tilt, y), y): c for (x, y), c in text(PATCH, C | {'w': CREAM, 'c': CREAM2}, MIDDLE - 5, TOP + 4).items()}


VAN = '''
...........................wwwwwwwwwwwwwwww...
.........................wwwwwwwwwwwwwwwwwww..
.........................ccccccccccccccccccc..
........................LLLLLLLLLLLLLLLLLLLLL.
........................LwsssSbwsssSbwssssssS.
........................bsssSSbsssSSbssssssSSk
........................bssSSsbssSSsbsssssSSsk
........................bsSSssbsSSssbssssSSsSk
........................bbbbbbbbbbbbbSSSSSSSSb
........................bbbbbbbbbbbbbbbbbbbbbb
wbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbyy
wbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbyi
wwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwbb
bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb
BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBgg
.BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB.
'''
VX, VY = 10, 32


def wheel(x, turn):
    px = {(x + a, 46 + c): DARK for a in range(6) for c in range(6) if (a, c) not in ((0, 0), (5, 0), (0, 5), (5, 5))}
    px |= {(x + a, 46 + c): GREY for a in (2, 3) for c in (2, 3)}
    px[(x + 2 + turn % 2, 48 + (turn // 2) % 2)] = W
    return px


def wall(low=0):
    """The open back's side, as high as his legs."""
    px = {(x, VY + 9 + low): CREAM for x in range(11, 34)}
    for x in range(10, 34):
        for y, c in ((10, LIGHT), (11, BLUE), (12, CREAM), (13, BLUE), (14, NAVY)):
            px[(x, VY + y + low)] = CREAM if y < 12 and x in (10, 33) else c
    for x in (16, 22, 28):
        px[(x, VY + 10 + low)] = px[(x, VY + 11 + low)] = NAVY
    return px


def van(turn, flame, low=0):
    c = C | {'L': LIGHT, 'b': BLUE, 'B': NAVY, 'w': W, 'c': CREAM2, 's': SKY, 'S': (112, 196, 236)}
    px = {(x, y + low): v for (x, y), v in text(VAN, c, VX, VY).items()}
    px |= wall(low)
    # Its rail behind him, and the propeller that pushes it.
    px |= {(10, y + low): CREAM2 for y in range(VY + 4, VY + 10)} | {(9, VY + 12 + low): GREY2}
    whole = outlined(px, K, B)
    for x in (15, 43):
        whole |= outlined(wheel(x, turn), K)
    blade = (range(-4, 5), range(-3, 4), range(-1, 2))[turn % 3]
    whole |= {(8, VY + 12 + low + y): W if abs(y) > 2 else GREY for y in blade}
    whole[(8, VY + 12 + low)] = DARK
    # The burner hangs under the balloon's mouth.
    fire = {0: ('.y.\n.o.', '.w.\nyoy', '.y.\nyoy'), 1: ('.w.\nywy\nywy\noyo', 'yw.\nywy\noyy\noyo', '.wy\nywy\nyyo\noyo')}[flame][turn % 3]
    whole |= outlined(text('hhh\nghg', C, MIDDLE - 1, 31 + low))
    whole |= text(fire, FIRE, MIDDLE - 1, 31 + low - fire.count('\n') - 1)
    return whole


def dust(i):
    """The wheels touch down."""
    grey = {'w': (214, 222, 238), 'g': (150, 160, 186)}
    side = ('.w.\nwww', '..ww.\n.wwww\ngwwwg', '.g..w\nw..g.\n..g.w', 'g...g\n.....\n.g...')[i]
    px = text(side, grey, (13, 10, 8, 7)[i], (50, 49, 48, 47)[i] + (i < 1))
    return px | text('\n'.join(r[::-1] for r in side.split('\n')), grey, (49, 50, 51, 52)[i], (50, 49, 48, 47)[i] + (i < 1))


def turned(px, left):
    return mirror(px, 64) if left else px


def picture(ms, tilt, turn, flame=0, low=0, left=False, puffs=None):
    back = turned(balloon(tilt, left), left)
    sign = patch(-tilt if left else tilt)
    return {'ms': ms, 'px': turned(van(turn, flame, low), left), 'under': back | sign, 'over': turned(dust(puffs), left) if puffs is not None else None}


for side in ('', '_left'):
    left = side != ''
    for t in TILTS:
        E[f'bus{t:+d}{side}'] = anim([picture(120, t, i, left=left) for i in range(3)])
        E[f'bus_burn{t:+d}{side}'] = anim([picture(120, t, i, 1, left=left) for i in range(3)])
    # Down on its springs, with dust; the same without when he hops on or off.
    E['bus_land' + side] = anim([picture(90, 2, 0, low=1, left=left, puffs=0), picture(90, 2, 1, low=1, left=left, puffs=1), picture(100, 1, 2, left=left, puffs=2), picture(110, 0, 0, left=left, puffs=3), picture(120, -1, 1, left=left),
                                 picture(120, -1, 2, left=left)], False, 'bus+0' + side)
    E['bus_dip' + side] = anim([picture(80, 0, 0, low=1, left=left), picture(80, 1, 1, low=1, left=left), picture(100, 0, 2, left=left), picture(90, -1, 0, low=1, left=left), picture(120, 0, 1, left=left)], False, 'bus+0' + side)
    E['bus_wall' + side] = anim([{'ms': 0, 'px': turned(outlined(wall(), K), left), 'under': None, 'over': None}])

# What it flies past. Drawn in its cell's upper left corner; the place in the sky is Skies.cs.
SKYC = {'w': (246, 248, 255), 'l': (206, 214, 240), 'm': (160, 170, 214)}
E['sky_big'] = anim([{'ms': 0, 'under': None, 'over': None, 'px': text('''
.........wwwwww...........
.......wwwwwwwwww..www....
..www.wwwwwwwwwwwwwwwww...
.wwwwwwwwwwwwwwwwwwwwwwww.
wwwwwwwwwwwwwwwwwwwwwwwwww
llwwwwlllwwwwwwllllwwwwwll
.lllllllllllllllllllllllm.
..mmmm.mmmmmmmmm..mmmmm...
''', SKYC)}])
E['sky_middle'] = anim([{'ms': 0, 'under': None, 'over': None, 'px': text('''
.....wwww.......
..wwwwwwww.ww...
.wwwwwwwwwwwwww.
wwwwwwwwwwwwwwww
.lllwwwllllwwll.
...mmmmm..mmm...
''', SKYC)}])
E['sky_small'] = anim([{'ms': 0, 'under': None, 'over': None, 'px': text('...www....\n.wwwwwww..\nwwwwwwwwww\n.lll.llll.', SKYC)}])
BIRD = ('k......k\n.kk..kk.\n...kk...', '........\nkkk..kkk\n...kk...')
E['sky_bird'] = anim([{'ms': 240, 'under': None, 'over': None, 'px': text(b, {'k': SKYC['w']})} for b in BIRD])
