"""The pet llama, confetti and the logo that turns into him."""
from body import *
from props import *

E = {}


def raw(frames, **kw):
    """An animation of ready drawings instead of poses."""
    a = anim([{'ms': ms, 'px': px, 'under': None, 'over': None} for ms, px in frames], **kw)
    return a


LC = dict(C, f=(246, 226, 188), F=(214, 180, 130), t=(168, 122, 84), q=(255, 150, 170))
BODY = '''
.ff.............
fffF............
ffffffffffffff..
.ffUuuuuuUfffff.
.ffUuymyuUfffff.
.ffUuuuuuUffff..
.fffffffffffff..
.FFfffffffFFF...
'''
HEAD = '''
.f...f..
.tf.ft..
.ffffff.
.fffkfff
.ffffftt
.fffffF.
.ffff...
.ffff...
.ffff...
'''
HEADSHUT = HEAD.replace('.fffkfff', '.ffkkfff')


def llama(legs=(0, 0, 0, 0), up=0, head=(0, 0), shut=False, lie=False):
    """legs: how far each foot is off the ground."""
    y = 41 - up + (5 if lie else 0)
    px = text(BODY, LC, 22, y)
    px |= text(HEADSHUT if shut else HEAD, LC, 33 + head[0], y - 7 + head[1])
    if lie:
        px |= {(x, 51): LC['F'] for x in range(24, 36)} | {(x, 52): LC['t'] for x in range(35, 38)}
        px = {(a, b - 1): c for (a, b), c in px.items()}
    else:
        for x, l in zip((23, 26, 31, 34), legs):
            for yy in range(y + 8, 52 - l):
                px[(x, yy)] = LC['f']
                px[(x + 1, yy)] = LC['F']
            px[(x, 51 - l)] = px[(x + 1, 51 - l)] = LC['t']
    return outlined(px, K, B)


E['llama_idle'] = raw([(900, llama()), (260, llama(head=(0, 1))), (800, llama()), (110, llama(shut=True)), (700, llama()), (300, llama(head=(1, 0)))])
E['llama_walk'] = raw([(130, llama((0, 1, 1, 0))), (130, llama(head=(0, 1))), (130, llama((1, 0, 0, 1))), (130, llama(head=(0, 1)))])
E['llama_jump'] = raw([(110, llama(head=(0, 1))), (160, llama((0, 0, 2, 2), 3)), (200, llama((4, 4, 4, 4), 5, shut=True)), (160, llama((2, 2, 0, 0), 3)), (120, llama(head=(0, 1)))], loop=False, next='llama_idle')
E['llama_sleep'] = raw([(800, llama(shut=True, lie=True, head=(0, 2))), (800, llama(shut=True, lie=True, head=(0, 3)) | outlined(text('www\n.w.\nwww', C, 43, 34))),
                        (800, llama(shut=True, lie=True, head=(0, 2)) | outlined(text('www\n.w.\nwww', C, 43, 33)) | outlined(text('www\n..w\n.w.\nw..\nwww', C, 48, 25)))])
E['llama_dance'] = raw([(120, llama((0, 0, 2, 0), 0, (0, -1), True)), (120, llama(head=(1, 1), shut=True)), (120, llama((0, 2, 0, 2), 1, (0, -1), True)), (120, llama(head=(-1, 1), shut=True))] * 2)

# Confetti: a strip, a square, a star and a C, tumbling; 8 kinds, 4 frames.
CONF = [
    ['rrrr\nrrrr', 'rr\nrr\nrr', 'RRRR', '.rr\nrr.\nr..'], ['yyy\nyyy\nyyy', '.y.\nyyy\n.y.', 'YYY\nYYY', '.y.\nyyy\n.y.'],
    ['mm\nmm\nmm\nmm', '..m\n.mm\nmm.\nm..', 'uuuu', 'm..\nmm.\n.mm\n..m'], ['sss\nsss', 'ss\nss\nss', 'SSS', 'ss\nss\nss'],
    ['LLL\nL..\nL..\nLLL', '.LL\nL..\nL..\n.LL', 'DDD\nD..\nDDD', '.LL\nL..\nL..\n.LL'], ['..y..\nyyyyy\n.yyy.\n.y.y.', '.y.\nyyy\n.y.', 'YYYYY\n.YYY.', '.y.\nyyy\n.y.'],
    ['www\nwww', 'ww\nww\nww', 'www', '.ww\nww.'], ['ppp\nppp\nppp', '.p.\nppp\n.p.', 'PPP', '.p.\nppp\n.p.'],
]
for n, k_ in enumerate(CONF):
    fr = []
    for t in k_:
        r = t.split('\n')
        fr.append((90, text(t, C, 32 - len(r[0]) // 2, 32 - len(r) // 2)))
    E[f'confetti_{n}'] = raw(fr)


def big_c(w, h, t, light=0, bottom=52, round_=5, white=False):
    """The C of the logo: w x h, t thick, corners cut round."""
    x0, y0 = 32 - w // 2, bottom - h
    px = {}
    r = min(round_, w // 2)
    a0, a1 = h * 3 // 10 + (h < 24), h - h * 3 // 10 - (h < 24)
    for y in range(h):
        for x in range(w):
            cx, cy = min(x, w - 1 - x), min(y, h - 1 - y)
            if cx < r and cy < r and (r - cx - .5) ** 2 + (r - cy - .5) ** 2 > r * r + .5:
                continue
            ix, iy = min(x - t, w - 1 - x - t), min(y - t, h - 1 - y - t)
            if t <= x and iy >= 0 and (x < w - t or a0 <= y < a1):
                rr = 3 if w > 20 else 1
                if not (ix < rr and iy < rr and ix >= 0 and (rr - ix - .5) ** 2 + (rr - iy - .5) ** 2 > rr * rr + .5):
                    continue
            px[(x0 + x, y0 + y)] = W if white else (G2 if y >= h - 3 else G)
    return outlined(px, W if white else K, HL if white else B)


def white_of(px):
    return {p: (HL if c == B else W) for p, c in px.items()}


_c = [big_c(28, 42, 9, round_=10), big_c(30, 38, 9, round_=10), big_c(26, 32, 8, round_=8, white=True), big_c(20, 24, 6, round_=5, white=True)]
_co = lambda **k: pose(**k)[0]
E['intro_logo'] = raw([(0, _c[0])])
E['intro_morph'] = raw([(260, _c[0]), (110, big_c(32, 36, 9, round_=10)), (110, big_c(26, 46, 8, round_=9)), (90, _c[1]), (90, _c[2]), (90, _c[3]), (90, white_of(_co(legs=(), arm='none', eyes='shut'))),
                        (110, white_of(_co(arm='side', eyes='shut', dy=1, squash=1))), (160, _co(arm='side', eyes='shut', dy=1, squash=1)), (120, _co(eyes='shut', dy=-2, legs=((3, 2, 1), (9, 2, 1)), arm='up')),
                        (120, _co(eyes='shut', dy=1)), (300, _co(eyes='shut')), (260, _co()), (110, _co(eyes='shut')), (400, _co())], loop=False, next='wave')
