"""The intro's own art: the island in layers, the lit edges of the clouds, the bus far off, CORE's letters, and the logo that breaks open."""
import math
import os
import random
from anims import A, H
from body import *
from extras import E, W, big_c, raw, white_of
from pixels import *
import trips
from storm import BAYER, FAR, bolt, noise, pick

W_, H_ = 340, 160           # wider than a window ever shows: the layers slide
MID = W_ // 2               # here the logo stands when they have come to rest
RIM = (124, 82, 166)
LIT, LIT2 = (255, 214, 110), (240, 150, 70)


def sky(w=256, h=H_):
    n = noise(3, 16)
    shades = [(20, 8, 38), (26, 10, 46), (36, 13, 60), (50, 17, 76), (72, 27, 104), (106, 42, 140), (150, 62, 176), (196, 92, 200)]
    c = Canvas(w, h)
    for y in range(h):
        for x in range(w):
            low = max(0, (y - 40) / (h - 58))
            side = 1 - abs(x - w * .56) / w * .9
            c.set(x, y, pick(shades, .05 + low ** 1.25 * 1.02 * side + (n(x / 13, y / 5) - .5) * .3, x, y))
    return c


def cloud_value(seed, w, big):
    a, b, d = noise(seed, w // big), noise(seed + 1, w * 2 // big), noise(seed + 2, w * 4 // big)
    return lambda x, y: a(x / big, y / big * 1.6) * .55 + b(x * 2 / big, y * 2 / big * 1.6) * .3 + d(x * 4 / big, y * 4 / big * 1.6) * .15


def clouds(seed, colours, w, h, top, big, lit=None):
    """Heavy at the top, torn below. With lit, a list of (x, y, reach), only the edges a flash behind them shows."""
    at = cloud_value(seed, w, big)
    c = Canvas(w, h)
    for x in range(w):
        for y in range(h):
            v = at(x, y)
            edge = .30 + max(0, y / h - top) * .62
            if v <= edge:
                continue
            e = at(x, y + 3)
            if lit is None:
                c.set(x, y, pick(colours, .3 + (v - e) * 4.5 + (y / h) * .35, x, y))
                continue
            light = max(1 - math.hypot(min(abs(x - lx), w - abs(x - lx)), (y - ly) * 1.6) / reach for lx, ly, reach in lit)
            if light > 0:
                glow = light * (.05 + max(0, .09 - (v - edge)) * 9 + max(0, v - e) * 4)
                if glow > (BAYER[y % 4][x % 4] + .5) / 16 * .9 + .08:
                    c.set(x, y, pick([(124, 60, 170), (186, 96, 224), (240, 190, 255)], glow * .9, x, y))
    return c


# ---- The island
class Layer:
    """A silhouette with a lit upper edge."""

    def __init__(self, fill, rim, deep=None):
        self.px, self.fill, self.rim, self.deep, self.extra = set(), fill, rim, deep or fill, {}

    def column(self, x, top):
        self.px |= {(x, y) for y in range(int(top), H_)}

    def rect(self, x, y, w, h):
        self.px |= {(x + i, y + j) for i in range(w) for j in range(h)}

    def canvas(self):
        c = Canvas(W_, H_)
        for x, y in self.px:
            c.set(x, y, self.rim if (x, y - 1) not in self.px else self.deep if (x, y - 5) in self.px and (x + y) % 2 == 0 else self.fill)
        for (x, y), v in self.extra.items():
            c.set(x, y, v)
        return c


def pine(l, x, foot, tall):
    for i in range(tall):
        tier = i % 5
        half = min(1 + i * .28 + tier * .55, tall * .30)
        for d in range(-int(half), int(half) + 1):
            l.px.add((x + d, foot - tall + i))
    l.rect(x, foot - 1, 1, 4)


def far():
    n, m = noise(11, 16), noise(12, 64)
    l = Layer((66, 28, 100), (140, 76, 184))
    for x in range(W_):
        peak = 26 * math.exp(-((x - 92) / 30) ** 2) + 17 * math.exp(-((x - 250) / 40) ** 2)
        l.column(x, H_ - 38 - peak - n(x / 24, 0) * 9 - m(x / 6, 0) * 3)
    # A town far off: three towers of different height, one with a mast, a few windows.
    for x, w, top in ((206, 9, 64), (217, 12, 53), (231, 8, 70), (241, 10, 77)):
        l.rect(x, top, w, H_ - top)
        for k in range(top + 4, 104, 5):
            for i in range(2, w - 2, 3):
                if (x * 7 + k * 5 + i * 3) % 11 in (0, 4):
                    l.extra[(x + i, k)] = LIT2
    l.rect(222, 43, 1, 10)
    l.extra[(222, 42)] = (255, 90, 120)
    return l.canvas()


def mid():
    n, m = noise(21, 12), noise(22, 48)
    l = Layer((38, 14, 64), (92, 42, 130))
    ground = {}
    for x in range(W_):
        ground[x] = int(H_ - 25 - n(x / 34, 0) * 15 - m(x / 9, 0) * 2 - 9 * math.exp(-((x - 60) / 36) ** 2))
        l.column(x, ground[x])
    r = random.Random(5)
    x = 4
    while x < W_ - 6:
        if not (92 < x < 124 or 262 < x < 296 or abs(x - MID) < 26):
            pine(l, x, ground[x] + 2, r.randint(11, 22))
        x += r.randint(5, 13)
    # A house with someone home, and a wooden look-out.
    g = max(ground[k] for k in range(98, 119)) + 1
    l.rect(99, g - 13, 19, 16)
    for i in range(8):
        l.rect(97 + i, g - 14 - i, 23 - 2 * i, 1)
    l.rect(112, g - 23, 3, 7)
    for i, j in ((0, 0), (1, 0), (3, 0), (4, 0), (0, 1), (1, 1), (3, 1), (4, 1), (0, 3), (1, 3), (3, 3), (4, 3)):
        l.extra[(103 + i, g - 10 + j)] = LIT if j < 2 else LIT2
    g = max(ground[k] for k in range(268, 292)) + 1
    for a in (0, 14):
        l.rect(271 + a, g - 34, 2, 36)
    for i in range(14):
        l.px |= {(272 + i, g - 6 - i), (286 - i, g - 6 - i)}
    l.rect(267, g - 36, 24, 2)
    l.rect(270, g - 46, 2, 10)
    l.rect(286, g - 46, 2, 10)
    for i in range(6):
        l.rect(266 + i * 2, g - 47 - i, 26 - 4 * i, 1)
    l.extra |= {(278 + i, g - 41 + j): LIT for i in range(3) for j in range(3)}
    return l.canvas()


def near():
    n = noise(31, 24)
    l = Layer((18, 7, 32), RIM, (22, 9, 40))
    top = {}
    for x in range(W_):
        away = min(1, max(0, (abs(x - MID) - 34) / 40))
        top[x] = int(H_ - 15 - away * (n(x / 17, 0) * 9 - 1))
        l.column(x, top[x])
    r = random.Random(9)
    for x in range(2, W_ - 2):
        if r.random() < .3:
            for i in range(r.randint(1, 3)):
                l.px.add((x + (i > 1) * r.choice((-1, 1)), top[x] - 1 - i))
    for x in list(range(12, 70, 9)) + list(range(262, 330, 9)):        # an old fence
        t = top[x] - 7 + (x // 9) % 2
        l.rect(x, t, 2, 9)
        l.rect(x, t + 2, 9 if (x // 9) % 4 else 5, 1)
    for x, w, h in ((76, 13, 6), (250, 9, 5)):                          # boulders
        for i in range(-w // 2, w // 2 + 1):
            l.column(x + i, top[x] + 1 - h * (1 - (2 * i / (w + 1)) ** 2) ** .5)
    return l.canvas()


# ---- The bus, far off
def half(px):
    out = {}
    for x, y in {(x // 2, y // 2) for x, y in px}:
        found = [px[p] for p in ((2 * x, 2 * y), (2 * x + 1, 2 * y), (2 * x, 2 * y + 1), (2 * x + 1, 2 * y + 1)) if p in px]
        bright = [c for c in found if c not in (K, B)]
        if len(found) > 1:
            out[(x, y)] = max(bright, key=bright.count) if bright else found[0]
    return out


def mix(c, d, t):
    return tuple(round(a + (b - a) * t) for a, b in zip(c, d))


def shade(px):
    """Against the light: dark, its own colours only a hint, its windows lit."""
    out = {}
    for p, c in px.items():
        r, g, b = c
        window = 36 <= p[1] * 2 <= 46 and p[0] * 2 > 30 and b > 190 and g > 150
        out[p] = LIT if window else mix((30, 11, 52), c, .34)
    return out


def bus():
    c = Canvas(32 * 2, 32)
    for i in range(2):
        c.draw(shade(half(E['bus']['frames'][i]['px'])), 32 * i)
    return c


# ---- CORE
def letter(rows):
    """Cells of 3 x 3 with cut corners, a light upper half and a shadow below."""
    px = {}
    on = {(x, y) for y, row in enumerate(rows) for x, ch in enumerate(row) if ch == '#'}
    for x, y in on:
        for i in range(3):
            for j in range(3):
                out = [(a, b) for a, b in ((-1, -1), (1, -1), (-1, 1), (1, 1)) if (i, j) == (a + 1, b + 1)]
                if out and not ((x + out[0][0], y) in on or (x, y + out[0][1]) in on):
                    continue
                px[(x * 3 + i, y * 3 + j)] = y * 3 + j
    return px


LETTERS = [('.#####.', '#######', '##...##', '##.....', '##.....', '##...##', '#######', '.#####.'),
           ('.#####.', '#######', '##...##', '##...##', '##...##', '##...##', '#######', '.#####.'),
           ('######.', '#######', '##...##', '##...##', '######.', '##.###.', '##..###', '##...##'),
           ('#######', '#######', '##.....', '#####..', '#####..', '##.....', '#######', '#######')]


def letters():
    c = Canvas(28 * 4, 32)
    for i, rows in enumerate(LETTERS):
        tones = [HL, G, G, G2] if i == 0 else [(255, 255, 255), (244, 232, 255), (222, 196, 250), (190, 146, 232)]
        px = {p: tones[min(3, y // 6)] for p, y in letter(rows).items()}
        px = outlined(px, (18, 7, 32))
        px |= {(x, y + 1): (18, 7, 32) for x, y in list(px) if (x, y + 1) not in px}
        c.draw(px, 28 * i + 3, 3)
    return c


# ---- The logo breaks open
CRACKS = [[(29, 9), (31, 13), (28, 16), (30, 19)],
          [(27, 27), (22, 30), (24, 35), (20, 39), (23, 44)],
          [(36, 11), (39, 14), (37, 18), (42, 21)],
          [(30, 52), (33, 47), (38, 45), (41, 40)],
          [(21, 21), (25, 24), (20, 28)]]


def cracked(n):
    c = big_c(28, 42, 9, round_=10)
    body = {p for p, v in c.items() if v not in (K, B)}
    out = dict(c)
    for line in CRACKS[:n]:
        core = set()
        for (x0, y0), (x1, y1) in zip(line, line[1:]):
            s = max(abs(x1 - x0), abs(y1 - y0))
            core |= {(x0 + round((x1 - x0) * i / s), y0 + round((y1 - y0) * i / s)) for i in range(s + 1)}
        core &= body
        for p in grow(core) & body:
            out[p] = HL
        for p in core:
            out[p] = W
    return out


_c = lambda **k: pose(**k)[0]
E['intro_crack'] = raw([(130, cracked(1)), (60, shift(cracked(1), 1, 0)), (110, cracked(2)), (60, shift(cracked(3), -1, 0)), (90, cracked(3)), (50, shift(cracked(4), 1, 0)), (60, shift(cracked(5), -1, 0))], loop=False, next='intro_pop')
E['intro_pop'] = raw([(70, big_c(34, 34, 9, round_=10)), (60, big_c(24, 46, 8, round_=9, white=True)), (60, big_c(18, 30, 6, round_=5, white=True)), (60, white_of(_c(legs=(), arm='none', eyes='shut'))),
                      (70, white_of(_c(arm='side', armr='side', eyes='shut', dy=2, squash=2))), (90, _c(arm='side', armr='side', eyes='shut', dy=2, squash=2)),
                      (70, _c(eyes='shut', dy=-3, legs=((3, 2, 1), (9, 2, 1)), arm='up')), (110, _c(eyes='shut', dy=-5, legs=((3, 3, 1), (9, 3, 1)), arm='high')), (70, _c(eyes='shut', dy=-2, arm='up')),
                      (90, _c(eyes='squeeze', dy=1, squash=1, arm='side', armr='side')), (110, _c(eyes='shut'))], loop=False, next='intro_shake')
A['intro_shake'] = anim([f(55, eyes='squeeze', dx=d, lean=-d, arm='down2') for d in (-1, 1) * 4] + [f(220, eyes='wide'), f(90, eyes='shut'), f(160, **H)], False, 'intro_wave', hide=['hand'])
A['intro_wave'] = anim([f(130, arm=a, dy=d, **H) for a, d in (('up', 0), ('up2', 1), ('high', 0), ('up2', 1)) * 2] + [f(130, arm='high', armr='high', dy=d, squash=s, **H) for d, s in ((-3, 0), (-4, 0), (0, 1), (0, 0))], False, hide=['hand'])


def build(folder):
    save = lambda c, name: c.save(os.path.join(folder, f'intro-{name}.png'))
    save(sky(), 'sky')
    save(clouds(21, FAR, 256, 78, .25, 32), 'clouds-far')
    save(clouds(21, FAR, 256, 78, .25, 32, [(70, 44, 58), (196, 34, 50)]), 'clouds-lit')
    save(clouds(44, [(20, 8, 38), (28, 10, 48), (38, 13, 60), (66, 28, 98), (104, 62, 146)], 256, 56, .15, 32), 'clouds-near')
    save(far(), 'far')
    save(mid(), 'mid')
    save(near(), 'near')
    save(bus(), 'bus')
    save(letters(), 'letters')
    px = bolt(2, 340, 146)
    foot = [x for x, y in px if y >= 142]
    c = Canvas(170, 146)
    c.draw(shift(px, 85 - sum(foot) // len(foot), 0))
    save(c, 'bolt')
