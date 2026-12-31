"""Everything he can wear or have beside him, and the table of looks.

A new season: draw one piece below with worn() or prop(), add one row to LOOKS, run build.py. Draw for the resting pose:
the C fills x 25-38, y 33-48; its top edge is y 33 (x 27-36), the eyes are at x 31 and 35, y 35-36, the mouth gap is
x 30-38, y 38-43, his hand is at (22, 44) and he stands on y 54. Keep the face, the gap and the green visible.
"""
from body import *
from props import *

REST_BODY, _ = pose()
_INSIDE = {p for p, c in REST_BODY.items() if c != B}
P = {}


def worn(px):
    """Black and blue outline like his own; the blue only outside of him."""
    return {p: c for p, c in outlined(px, K, B).items() if c != B or p not in _INSIDE}


def prop(px):
    return outlined(px)


def piece(name, slot, anchor, z, *frames):
    """frames: (ms, drawing); one drawing alone = a still."""
    P[name] = {'slot': slot, 'anchor': anchor, 'z': z, 'frames': [x if isinstance(x, tuple) else (0, x) for x in frames]}


def hat(name, x, y, rows, extra=None):
    piece(name, 'head', 'head', 60, worn(text(rows, C, x, y) | (extra or {})))


# ---- on his head ----
hat('cap', 25, 28, '''
.....oooooo.....
...oooooooooo...
..oooowwoooooo..
..oooowwooooooo.
..ooooooooooooo.
..OOOOOOOOOOOOOOOO
''')
hat('crown', 26, 27, '''
y....yy....y
yy..yyyy..yy
yyy.yyyy.yyy
yyyyyyyyyyyy
yryyysyyyryy
YYYYYYYYYYYY
''')
hat('hardhat', 23, 27, '''
......yyyyyy......
....iiyyyyyyyy....
...iyyyyYYyyyyy...
...iyyyyYYyyyyy...
...yyyyyYYyyyyyy..
..YYYYYYYYYYYYYYYY
''')
hat('nightcap', 18, 24, '''
...........bbbb...
........bbbbbbbb..
.....bbbBbbbybbbb.
....bbbBbbbbbbbbbb
..bbbb.bbybbbbybbb
..bb..bbbbbbbbbbbb
www...bbbbbbbbbbbb
www...wwwwwwwwwwwwww
www...wwwwwwwwwwwwww
''')
hat('santa', 18, 23, '''
.........rrrrr....
.......rrrrrrrr...
.....rrrrrrrrrrr..
....rrrRrrrrrrrrr.
...rrrR.rrrrrrrrrr
.rrrR..rrrrrrrrrrr
www....rrrrrrrrrrr
www...wwwwwwwwwwwwww
www...wwwwwwwwwwwwww
''')
hat('pumpkin', 25, 23, '''
......ee........
......ee.e......
...oooOeoooo....
..ooOooOooOooo..
.ooOkooOookOooo.
.ooOkkoOokkOooo.
.oOooooOoooOooo.
.oOkokokokokOoo.
..oOkkkkkkkOoo..
...OOOOOOOOOO...
''')
hat('partyhat', 27, 20, '''
.....yy...
....yyyy..
.....yy...
.....pp...
....ppss..
....ssss..
...spppp..
...ppppss.
..ppsssspp
..sssspppp
.sspppppss
.ppppsssspp
wwwwwwwwwww
''')
hat('tophat', 24, 21, '''
....hhhhhhhhh...
....dddddddddd..
....dhdddddddd..
....dhdddddddd..
....dhdddddddd..
....dhdddddddd..
....dhdddddddd..
....mmmmmmmmmm..
....mmmmmmmmmm..
....dddddddddd..
.hhhhhhhhhhhhhhhh
.dddddddddddddddd
''')
hat('hearts', 24, 23, '''
.rr.rr....rr.rr.
rrrrrrr..rrrrrrr
rwrrrrr..rwrrrrr
.rrrrr....rrrrr.
..rrr......rrr..
...r........r...
...p........p...
....p......p....
....p......p....
..PPPPPPPPPPPP..
''')
hat('bunny', 26, 19, '''
.www....www..
.wpw....wpw..
.wpw....wpw..
.wpw....wpww.
.wpw....wppw.
.wpw....wwpw.
.wpww...wppw.
.wwpw..wwpw..
..wpw..wpww..
..www..www...
...ww..ww....
.wwwwwwwwwww.
''')
hat('strawhat', 21, 27, '''
.......iiiiii.......
......iiiiCiii......
......iiCiiiiii.....
......rrrrrrrrr.....
......RrrrrrrRr.....
.iiiiCiiiiiCiiiiiiii
..YYYYYYYYYYYYYYYYYY
''')
hat('knight', 19, 21, '''
....rrrrr.........
..rrrrrrrrr.......
.rrrRRRRrrrrr.....
rrRR....RRrrr.....
rR....gggggggg....
.....gwwggggggg...
....gwgggggggggg..
....gwgggggggggggg
....gggghhhhhhhhhhh
....ggghkhkhkhkhkhh
....gggghhhhhhhhhhh
....ggghggggggggg.
.....ggh..........
.....ggh..........
.....gg...........
''')
hat('astronaut', 22, 20, '''
.......r............
.......h............
.......h............
......wwwwwwww......
....wwwwwwwwwwww....
...wwwgwwwwwwwwww...
..wwwgoooooooooooo..
..wwwoSsssssSSSSSo..
..wwwoSsswSSSSSSSo..
..wwwgoooooooooooo..
..wwwwwwwwwwwwwwww..
..wgggwwwwwwwwwww...
..wgrgw.............
..wgggw.............
...www..............
''')
hat('pirate', 20, 22, '''
..........dddd..........
.......dddwwwwddd.......
......dddwwwwwwddd......
.dd..ddddwkwwkwdddd..dd.
.dddddddddwwwwdddddddddd
..ddddddddwkkwddddddddd.
...dddddddddddddddddd...
....yyyyyyyyyyyyyyyy....
''')
hat('visor', 23, 30, '''
...SssssssssssS...
..mmmmmmmmmmmmmm..
..pwwpppppppppppppp
...........mmmmmmmmm
''')
hat('bounty', 22, 24, '''
.......yy...........
......OOOOOOOO......
....OooooooooooO....
...OoioooooooooOO...
...OoiooooooooooO...
..hOooooooooooooOh..
..hOhhhhhhhhhhhhhh..
..hOhSSSSShSSSSShh..
...Ohhhhhhhhhhhhhh..
...OoO..............
...OoO..............
...OoO..............
....OO..............
''')

# ---- on his face, round his neck, on his body ----
piece('shades', 'face', 'face', 58, text('''
kkkkkkkkkkkkk
.. kwkkkwkkk
...kkwkkkwkk
....kk...kk.
'''.replace('.. k', '...k'), {'k': K, 'w': (110, 190, 255)}, 27, 34))
piece('shades_pink', 'face', 'face', 58, text('''
PPPPPPPPPPPPP
...PkwkPkwkP
...PkkkPkkkP
....PPP.PPP.
''', dict(C, k=(60, 20, 70)), 27, 34))


def _body(f_):
    """Paint on the C itself: f_(x, y) gives a colour or None for a local place in the C."""
    out = {}
    for y in range(BH):
        for x in range(BW):
            q = (X0 + x, Y0 + y)
            if REST_BODY.get(q) in (G, G2, HL):
                c = f_(x, y)
                if c:
                    out[q] = c
    return out


JACKET, LAPEL = (38, 42, 58), (74, 82, 108)


def _suit(x, y):
    if y < 8 or (x >= 5 and y < 12):
        return None
    if y == 8:
        return LAPEL
    half = {12: 3, 13: 2, 14: 1, 15: 0}.get(y, -1)          # the open jacket: a white V with the tie in it
    if abs(x - 8) <= half:
        return RED if x == 8 else W
    return LAPEL if y >= 12 and abs(x - 8) == half + 1 else JACKET


piece('suit', 'suit', 'body', 52, _body(_suit))
_scarf = _body(lambda x, y: (RED if x // 2 % 2 else W) if y in (12, 13) else ((186, 40, 58) if x // 2 % 2 else (196, 206, 220)) if y == 14 else None)
piece('scarf', 'neck', 'body', 55, (420, _scarf | outlined(text('rr\nrr\nww\nww\nrr', C, 34, 47))), (420, _scarf | outlined(text('rr.\nrr.\n.ww\n.ww\n.rr', C, 34, 47))))
piece('bowtie', 'neck', 'body', 55, outlined(text('rr.rr\nrrRrr\nrr.rr', C, 32, 46)))


def _ring(swap):
    px = {}
    for x in range(-3, 17):
        for y in range(4):
            if (x in (-3, 16) and y in (0, 3)):
                continue
            c = (RED, W)[((x + 3 + swap) // 4) % 2]
            px[(X0 + x, Y0 + 12 + y)] = tuple(int(v * .82) for v in c) if y == 3 else c
    return px


piece('swimring', 'suit', 'body', 52, worn(_ring(0)))


def _cape(i, main, shade, lining):
    px = {}
    wave = [(0, 0, 1, 1), (1, 0, 0, 1), (1, 1, 0, 0), (0, 1, 1, 0)][i]
    for y in range(38, 53):
        t = y - 38
        left = 23 - int(t * .75) - (wave[min(3, t // 4)] if t > 2 else 0)
        for x in range(left, 28 if y < 47 else 31):
            px[(x, y)] = shade if (x - left) % 5 == 3 and t > 2 else main
        if t > 3:
            px[(left, y)] = lining
    for x in range(10, 31):
        if (x + i) % 5 < 2:
            px.pop((x, 52), None)
    return outlined(px, K, B)


for _n, _c in (('cape', (RED, (186, 40, 58), (255, 130, 120))), ('herocape', (BLUE, (30, 84, 180), YELLOW))):
    piece(_n, 'back', 'body', 20, *[(170, _cape(i, *_c)) for i in range(4)])
piece('capeclasp', 'neck', 'body', 55, _body(lambda x, y: {(0, 7): RED, (1, 7): RED, (2, 7): RED, (3, 7): YELLOW, (0, 6): RED, (1, 6): RED}.get((x, y))))
piece('heroclasp', 'neck', 'body', 55, _body(lambda x, y: YELLOW if y == 13 and x not in (6, 7) else (W if y == 13 else {(0, 7): BLUE, (1, 7): BLUE, (2, 7): BLUE, (3, 7): YELLOW, (0, 6): BLUE, (1, 6): BLUE}.get((x, y)))))


def _pelt(x, y):
    """A fur over one shoulder and two stripes of paint on the cheek."""
    if y in (4, 6) and 1 <= x <= 4 - (y == 6):
        return RED
    strap = 9 <= y < 14 and 0 <= x - (y - 9) // 2 <= 2
    if not strap and y < 14:
        return None
    return BROWN2 if (x * 3 + y * 5) % 11 < 2 else (C['c'] if y == 14 and x > 4 else BROWN)


# The hem hangs in rags over his legs; a tooth hangs on the strap.
_hem = {(X0 + x, Y0 + 16 + j): (BROWN2 if x % 5 == 2 else BROWN) for x in range(1, 13) for j in range((2, 1, 2, 3, 1)[x % 5] if x not in (6, 7) else 1)}
_tooth = {(X0 + 1, Y0 + 9): W, (X0 + 2, Y0 + 9): W, (X0 + 1, Y0 + 10): W, (X0 + 2, Y0 + 10): C['c'], (X0 + 2, Y0 + 11): W}
piece('pelt', 'suit', 'body', 52, _body(_pelt) | _hem | _tooth)
# Arrows over his shoulder, behind him.
piece('quiver', 'back', 'body', 20, outlined(text('''
r.r........
rwr..r.r...
.Y...rwr...
.Y....Y....
..Y...Y....
..Y..Y.....
.cccccc....
.nnnnnnn...
..nNnnnn...
..nnnnnnn..
...nnNnnn..
...nnnnnnn.
''', C, 18, 28), K, B))

# ---- in his hand ----
PICK = '''
...ggggg...
.gggghgggg.
gg...nn..gg
g....nn...g
.....nn....
.....nn....
.....nN....
.....nN....
.....nN....
.....nN....
.....nN....
.....NN....
'''
piece('pickaxe', 'hand', 'hand', 65, prop(text(PICK, C, 16, 34)))
ROD = {(21 - (i > 5) - (i > 10) - (i > 14), 47 - i): (BROWN if i < 5 else ORANGE) for i in range(19)}
ROD.update({(22, 47 - i): BROWN2 for i in range(4)})


def _line(x, y0, y1):
    return {(x, y): W for y in range(y0, y1)}


piece('rod', 'hand', 'hand', 65, *[(500, prop(ROD) | _line(16, 29, 42 + i) | outlined(text('rr\nww', C, 15, 42 + i)) | {(17, 28): W}) for i in (0, 1)])
piece('balloon', 'hand', 'hand', 65, *[(600, {(21 - (44 - y) * 2 // 5 - i * (y < 36), y): W for y in range(25, 45)} | prop(text('.rrrrr.\nrrwrrrr\nrwrrrrr\nrrrrrrr\nrrrrrRr\n.rrrRr.\n..rrr..\n...r...', C, 10 - i, 17))) for i in (0, 1)])

# ---- beside him: drawn only while he stands still ----
METEOR = '''
.......yyo
....yoooy.
..yoorrr..
.orhhhhr..
.rhggghho.
rhgghgghr.
rhgggghhr.
rhhghgghr.
.rhhhhhr..
..rrrrr...
'''


def meteor(i):
    """0 to 5 on its way from the top right to the bottom left, behind him."""
    x, y = 52 - i * 10, 4 + i * 5
    px = prop(text(METEOR, C, x, y))
    for n in range(1, 5):
        for a, b, c in ((8 + n * 3, 1 - n * 2, YELLOW), (9 + n * 3, 3 - n * 2, ORANGE), (7 + n * 3, -n * 2, RED)):
            px[(x + a, y + b)] = c
    return {(a, b): c for (a, b), c in px.items() if 0 <= a < 64 and 0 <= b < 64}


piece('meteor', 'scene', 'ground', 30, *([(100, meteor(i)) for i in range(6)] + [(5200, {})]))


def rift(i, x0=51, y0=24, h=29):
    """A bright crack in the air."""
    px = {}
    mid = [0, 1, 1, 2, 1, 0, -1, -1, 0, 1, 0, -1, -2, -1, 0]
    for y in range(h):
        t = min(y, h - 1 - y)
        w = min(4, t // 3) + (1 if (y + i * 3) % 7 < 2 and t > 2 else 0)
        cx = x0 + mid[y // 2 % len(mid)]
        for x in range(-w, w + 1):
            a = abs(x)
            px[(cx + x, y0 + y)] = W if a <= w - 3 or w == 0 else (SKY if a <= w - 2 else (BLUE if a < w else (96, 70, 220)))
    out = outlined(px)
    for n in range(5):
        k = (n * 7 + i * 3) % h
        side = 1 if n % 2 else -1
        out[(x0 + side * (6 + (n + i) % 3), y0 + k)] = (SKY, W, BLUE)[n % 3]
    return out


piece('rift', 'scene', 'ground', 30, *[(160, rift(i)) for i in range(4)])


def cube(i):
    px = {}
    for y in range(15):
        for x in range(11):
            px[(44 + x, 38 + y)] = PURPLE2
    for y in range(4):
        for x in range(11):
            px[(44 + x + 3 - y, 34 + y)] = PURPLE
    for x in range(4):
        for y in range(15):
            if 38 + y - x - 1 >= 34:
                px[(55 + x, 37 - x + y)] = (62, 30, 112)
    out = outlined(px)
    glow = [(182, 90, 240), (214, 130, 255), (246, 190, 255), (214, 130, 255)][i]
    for x, y in ((47, 41), (48, 41), (49, 41), (50, 41), (51, 41), (47, 42), (47, 43), (48, 44), (49, 45), (50, 44), (51, 43), (51, 42), (49, 46), (49, 47), (49, 48), (48, 49), (50, 49), (47, 50), (51, 50), (56, 44), (57, 43), (57, 46), (56, 47)):
        out[(x, y)] = glow
    return out


piece('cube', 'scene', 'ground', 30, *[(320, cube(i)) for i in range(4)])


def snow(i):
    px = {}
    for n in range(13):
        x = (n * n * 11 + n * 5 + (i // 2 + n) % 3) % 60 + 2
        y = (n * n * 7 + n * 29 + i * 6) % 48 + 6
        px[(x, y)] = W if n % 2 else (160, 212, 246)
        if n % 3 == 0:
            px[(x + 1, y)] = W
            px[(x, y + 1)] = W
            px[(x + 1, y + 1)] = W
    return px


def drift():
    px = {}
    for x in range(8, 57):
        h = [1, 1, 2, 2, 2, 3, 3, 3, 3, 2, 2, 2, 1][(x - 8) * 13 // 49] if x < 20 or x > 44 else 0
        for y in range(h):
            px[(x, 53 - y)] = W if y == h - 1 else (206, 226, 244)
    return px


piece('snow', 'scene', 'ground', 70, *[(180, drift() | snow(i)) for i in range(8)])
PARROT = ['''
...rrrr...
..rrwkrr..
..rrwwyyy.
..rrrryY..
.ybrrrr...
yybbrrr...
bbbbrr....
.bbrr.....
..rr......
.rr.......
r.r.......
''', '''
...rrrr...
..rrwkrr..
..rrwwyyy.
..rrrryY..
...rrrr...
..rrrrr...
.ybbrr....
.ybbb.....
yybb......
.bb.......
r.........
''']
piece('parrot', 'friend', 'head', 62, *[(200, prop(text(p, C, 11, 27 + i))) for i, p in enumerate(PARROT)])


def beacon(i):
    """Season X: the beacon with a rift growing over it."""
    px = prop(text('''
....gg....
...gwwg...
...gssg...
..hgssgh..
..hhgghh..
.ohhhhhho.
.oohhhhoo.
.hh.hh.hh.
hh..hh..hh
hh..hh..hh
''', C, 47, 44))
    for y in range(14):
        w = 1 if (y + i) % 4 < 2 else 0
        for x in range(-w, 1 + w + 1):
            px[(51 + x, 30 + y)] = W if x in (0, 1) else SKY
    ring = [(46, 27), (47, 25), (49, 23), (51, 22), (53, 23), (55, 25), (56, 27), (55, 29), (47, 29), (49, 30), (53, 30)]
    r = rift(i, 51, 17, 14)
    px = r | px
    for n, q in enumerate(ring):
        if (n + i) % 3 == 0:
            px[(q[0] + (1 if q[0] > 51 else -1) * 3, q[1])] = ORANGE
    return px


piece('beacon', 'scene', 'ground', 30, *[(170, beacon(i)) for i in range(4)])
FIN = '''
.....hg...
....hgg...
...hggg...
..hgggg...
.hgggggg..
hgggggggg.
'''


def shark(i, front):
    """The fin goes round him: 6 steps in front (to the right), 6 behind (to the left)."""
    x = 4 + i * 9 if front else 49 - i * 9
    px = text(FIN, C, 0, 0)
    if not front:
        px = mirror(px, 9)
    base = 53 if front else 48
    px = prop(shift(px, x, base - 5))
    px = {(a, b): c for (a, b), c in px.items() if b <= base}
    for a in range(-2, 12):
        px[(x + a, base + 1)] = W if (a + i) % 4 else SKY
    return {q: c for q, c in px.items() if 0 <= q[0] < 64}


piece('shark_front', 'scene', 'ground', 71, *([(190, shark(i, True)) for i in range(6)] + [(1140, {})]))
piece('shark_back', 'scene', 'ground', 10, *([(1140, {})] + [(190, shark(i, False)) for i in range(6)]))
COIN = ['.yy.\nyiYy\nyiYy\n.yy.', '.y.\nyiY\nyiY\n.y.', 'y\ny\ny\ny', '.y.\nyiY\nyiY\n.y.']


def coins(i):
    px = {}
    for x, y in ((46, 50), (51, 50), (56, 50), (48, 47), (53, 47), (51, 44)):
        px |= outlined(text('.yyyy.\niyyyyY\n.YYYY.', C, x - 1, y))
    sp = [(47, 43), (58, 48), (54, 41), (45, 48)][i]
    for a, b in ((0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)):
        px[(sp[0] + a, sp[1] + b)] = W
    return px


piece('coins', 'scene', 'ground', 30, *[(300, coins(i)) for i in range(4)])

HEN = ['''
......rr.
.....wwww
.....wkwoo
w....wwwr.
ww..wwww..
wwwwwwwww.
.wwggwwww.
.wwwwwww..
...o.o....
''', '''
..........
w.........
ww........
wwwwwwwrr.
wwwwwwwwww
.wwggwwwkwo
.wwwwwwwwwo
..wwwww.r.
...o.o....
''']
piece('hen', 'scene', 'ground', 30, *[(ms, prop(text(HEN[n], C, 47, 45))) for ms, n in ((1400, 0), (180, 1), (160, 0), (180, 1), (900, 0))])


def sparkles(i, cols=(YELLOW, W, MAGENTA)):
    px = {}
    for n, (x, y) in enumerate(((12, 20), (50, 16), (55, 34), (9, 38), (45, 24), (18, 12))):
        s = (n + i) % 3
        if s:
            for a, b in ((0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)) if s == 1 else ((0, 0),):
                px[(x + a, y + b)] = cols[n % 3]
    return px


piece('sparkles', 'scene', 'ground', 70, *[(260, sparkles(i)) for i in range(3)])
piece('eggs', 'scene', 'ground', 30, prop(text('.pp.\npwpp\nyyyy\npppp\n.pp.', C, 45, 49)) | prop(text('.ss.\nswss\nwwww\nssss\n.ss.', C, 51, 49)))
piece('gift', 'scene', 'ground', 30, prop(text('..yy.yy..\n...yyy...\nrrrryrrrr\nrrrryrrrr\nRRRRYRRRR\nrrrryrrrr\nrrrryrrrr\nrrrryrrrr', C, 45, 46)))
piece('bats', 'scene', 'ground', 10, *[(240, prop(shift(text(b, dict(C, u=PURPLE), 0, 0), 46, 17 + i)) | prop(shift(text(b, dict(C, u=PURPLE), 0, 0), 10, 24 - i)))
                                       for i, b in enumerate(('u..u.u..u\nuuuuuuuuu\n..uuuuu..\n....u....', '...u.u...\n..uuuuu..\nuuuuuuuuu\nuu..u..uu'))])
piece('cake', 'scene', 'ground', 30, *[(300, prop(text(f'....{c}....\n....w....\n.ppppppp.\npwppwppwp\nccccccccc\nccccccccc\nwwwwwwwww', C, 45, 47))) for c in 'yo'])
piece('parasol', 'scene', 'ground', 10, prop(text('''
.......r.......
....rrrwwww....
..rrrrwwwwwrrr.
.rrrrrwwwwwrrrr
rrrrrwwwwwwwrrr
r..r..nw..w..r.
''', C, 45, 25) | {(52, y): W for y in range(31, 54)}))

# name -> (shown name, group, what unlocks it, pieces, idle). Season numbers: 10 = Season X.
LOOKS = {
    'plain': ('Just Corey', 'plain', {}, [], 'idle'),
    'streak3': ('Cap', 'streak', {'days': 3}, ['cap'], 'idle'),
    'streak7': ('Sunglasses', 'streak', {'days': 7}, ['shades'], 'idle'),
    'streak14': ('Cape', 'streak', {'days': 14}, ['cape', 'capeclasp'], 'idle'),
    'streak30': ('Gold crown', 'streak', {'days': 30}, ['crown'], 'idle'),
    'newyear': ('New Year', 'holiday', {'from': '12-31', 'to': '01-02'}, ['tophat', 'bowtie', 'sparkles'], 'cheer'),
    'valentine': ('Valentine', 'holiday', {'from': '02-13', 'to': '02-15'}, ['hearts', 'balloon'], 'idle'),
    'easter': ('Easter', 'holiday', {'easter': 3}, ['bunny', 'eggs'], 'idle'),
    'summer': ('Summer', 'holiday', {'from': '07-01', 'to': '08-15'}, ['strawhat', 'shades_pink', 'parasol'], 'idle'),
    'halloween': ('Halloween', 'holiday', {'from': '10-24', 'to': '11-01'}, ['pumpkin', 'bats'], 'idle'),
    'winterfest': ('Winterfest', 'holiday', {'from': '12-15', 'to': '12-26'}, ['santa', 'scarf', 'gift'], 'idle'),
    # Core V1's first day and Core V2's.
    'corebirthday': ("Core's birthday", 'holiday', {'from': '06-13', 'to': '06-15', 'againFrom': '10-18', 'againTo': '10-20'}, ['partyhat', 'balloon', 'sparkles'], 'cheer'),
    'birthday': ('Party', 'holiday', {}, ['partyhat', 'cake'], 'cheer'),
    's1': ('Pickaxe', 'season', {'season': 1}, ['pickaxe'], 'idle_s1'),
    's2': ('Knight', 'season', {'season': 2}, ['knight'], 'idle_s2'),
    's3': ('Astronaut', 'season', {'season': 3}, ['astronaut'], 'idle_s3'),
    's4': ('Meteor', 'season', {'season': 4}, ['hardhat', 'meteor'], 'idle_s4'),
    's5': ('Rift', 'season', {'season': 5}, ['rift'], 'idle_s5'),
    's6': ('Cube', 'season', {'season': 6}, ['cube'], 'idle_s6'),
    's7': ('Snow', 'season', {'season': 7}, ['scarf', 'snow'], 'idle_s7'),
    's8': ('Pirate', 'season', {'season': 8}, ['pirate', 'parrot'], 'idle_s8'),
    's9': ('Neon', 'season', {'season': 9}, ['visor'], 'idle_s9'),
    's10': ('Beacon', 'season', {'season': 10}, ['beacon'], 'idle_s10'),
    's11': ('Fishing', 'season', {'season': 11}, ['rod'], 'idle_s11'),
    's12': ('Spy', 'season', {'season': 12}, ['suit', 'shades'], 'idle_s12'),
    's13': ('Shark', 'season', {'season': 13}, ['swimring', 'shark_back', 'shark_front'], 'idle_s13'),
    's14': ('Hero', 'season', {'season': 14}, ['herocape', 'heroclasp'], 'idle_s14'),
    's15': ('Bounty hunter', 'season', {'season': 15}, ['bounty', 'coins'], 'idle_s15'),
    's16': ('Wild', 'season', {'season': 16}, ['quiver', 'pelt', 'hen'], 'idle_s16'),
}
