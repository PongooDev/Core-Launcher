"""The storm of the first intro: sky, two strips of cloud that tile sideways, hills, bolts and a soft flash."""
import math
import os
import random
from pixels import *

SKY_ = [(26, 10, 46), (32, 12, 54), (39, 13, 62), (47, 13, 69), (58, 22, 84), (75, 32, 107)]
FAR = [(47, 13, 69), (56, 20, 82), (66, 26, 95), (75, 32, 107)]
NEAR = [(26, 10, 46), (34, 12, 56), (42, 13, 64), (75, 32, 107), (124, 82, 166)]
BAYER = [[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]


def noise(seed, period):
    """Smooth noise that repeats every `period` cells sideways."""
    r = random.Random(seed)
    grid = [[r.random() for _ in range(period)] for _ in range(64)]

    def at(x, y):
        x0, y0 = math.floor(x), math.floor(y)
        fx, fy = x - x0, y - y0
        fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
        g = lambda a, b: grid[b % 64][a % period]
        return (g(x0, y0) * (1 - fx) + g(x0 + 1, y0) * fx) * (1 - fy) + (g(x0, y0 + 1) * (1 - fx) + g(x0 + 1, y0 + 1) * fx) * fy
    return at


def pick(colours, v, x, y):
    v = max(0, min(len(colours) - 1.001, v * (len(colours) - 1)))
    return colours[int(v) + (v % 1 > (BAYER[y % 4][x % 4] + .5) / 16)]


def sky(w=192, h=108):
    n = noise(3, 16)
    c = Canvas(w, h)
    for y in range(h):
        for x in range(w):
            c.set(x, y, pick(SKY_, (y / h) ** 1.3 * .75 + (n(x / 12, y / 5) - .5) * .5, x, y))
    return c


def clouds(seed, colours, w, h, top, big):
    """Heavy at the top, torn at the bottom edge."""
    a, b, d = noise(seed, w // big), noise(seed + 1, w * 2 // big), noise(seed + 2, w * 4 // big)
    c = Canvas(w, h)
    for x in range(w):
        for y in range(h):
            v = a(x / big, y / big * 1.6) * .55 + b(x * 2 / big, y * 2 / big * 1.6) * .3 + d(x * 4 / big, y * 4 / big * 1.6) * .15
            if v > .30 + max(0, y / h - top) * .62:
                # light catches the lower edge of each lump
                e = a(x / big, (y + 3) / big * 1.6) * .55 + b(x * 2 / big, (y + 3) * 2 / big * 1.6) * .3 + d(x * 4 / big, (y + 3) * 4 / big * 1.6) * .15
                c.set(x, y, pick(colours, .3 + (v - e) * 4.5 + (y / h) * .35, x, y))
    return c


def hills(w=256, h=26):
    n = noise(8, 8)
    m = noise(9, 32)
    c = Canvas(w, h)
    for x in range(w):
        t = int(4 + n(x / 32, 0) * 13 + m(x / 8, 0) * 4)
        for y in range(t, h):
            c.set(x, y, (62, 26, 90) if y == t else ((26, 10, 46) if y > t + 2 else (36, 12, 58)))
    return c


def bolt(seed, w=48, h=96):
    r = random.Random(seed)
    lines = []

    def run(x, y, end, slope, width):
        while y < end:
            n = r.randint(4, 9)
            s = slope + r.choice((-1.1, -.6, .6, 1.1))
            for _ in range(n):
                if y >= end:
                    break
                lines.append((x, y, width))
                x += s
                y += 1
            if width > 1 and r.random() < .3 and 10 < y < end * .7:
                run(x, y, min(end, y + r.randint(12, 26)), (-1.0, 1.0)[len(lines) % 2], 1)
    run(w / 2 + r.randint(-6, 6), 0, h - 2, 0, 2)
    core, prev = {}, None
    for x, y, wd in lines:
        for i in range(wd):
            core[(int(x) + i, int(y))] = 1
    out = {}
    for x, y in grow(core, True) | grow(core):
        out[(x, y)] = (232, 69, 255)
    for p in grow(out):
        if p not in core and (p[0] + p[1]) % 2:
            out[p] = (176, 13, 204)
    for p in core:
        out[p] = (255, 236, 255)
    return {p: c for p, c in out.items() if 0 <= p[0] < w and 0 <= p[1] < h}


def build(folder):
    sky().save(os.path.join(folder, 'intro-sky.png'))
    clouds(21, FAR, 256, 64, .25, 32).save(os.path.join(folder, 'intro-clouds-far.png'))
    clouds(44, NEAR, 256, 56, .15, 32).save(os.path.join(folder, 'intro-clouds-near.png'))
    hills().save(os.path.join(folder, 'intro-hills.png'))
    b = Canvas(48 * 4, 96)
    for i, s in enumerate((2, 5, 8)):
        b.draw(bolt(s), i * 48)
    thin = {p: (124, 82, 166) if c != (255, 236, 255) else (232, 69, 255) for p, c in bolt(5).items() if c != (176, 13, 204)}
    b.draw(thin, 144)
    b.save(os.path.join(folder, 'intro-bolts.png'))
    f = []
    for y in range(128):
        row = bytearray()
        for x in range(128):
            d = min(1, (((x - 63.5) / 63) ** 2 + ((y - 63.5) / 63) ** 2) ** .5)
            t = 1 - d
            row += bytes((232, 69, 255)) + bytes([int(255 * t * t * (3 - 2 * t))])
        f.append(row)
    write_png(os.path.join(folder, 'intro-flash.png'), 128, 128, f)
