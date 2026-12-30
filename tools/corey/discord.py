"""Pictures for the Discord application (Rich Presence > Art Assets), 1024 x 1024. The owner uploads them; the file name is the asset key.

discord.py <folder>. Discord cuts the small picture to a circle, so its drawing stays in the middle.
"""
import os
import sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import storm
from extras import big_c
from icons import cells
from look_pieces import compose
from pieces import LOOKS
from pixels import *
from props import YELLOW, ORANGE, SKY, MAGENTA

N = 48


def scene(px):
    """On a square piece of the storm, his place chosen so that he and his prop are in the middle."""
    c = Canvas(N, N)
    n = storm.noise(30, 16)
    for y in range(N):
        for x in range(N):
            c.set(x, y, storm.pick(storm.SKY_, .1 + (y / N) * .5 + (n(x / 10, y / 5) - .5) * .8, x, y))
    xs, ys = [x for x, _ in px], [y for _, y in px]
    c.draw(shift(px, (N - 1 - max(xs) - min(xs)) // 2, (N - 1 - max(ys) - min(ys)) // 2))
    big, out = c.scaled(21), Canvas(1024, 1024)              # 48 x 21 = 1008, the edge pixels fill the rest
    rows = [bytes(r[:4]) * 8 + bytes(r) + bytes(r[-4:]) * 8 for r in big.rows]
    out.rows = [rows[0]] * 8 + rows + [rows[-1]] * 8
    return out


def badge(px, colour):
    """The small picture: a sign on a round dark ground with a coloured rim, on a 32 grid."""
    c = Canvas(32, 32)
    for y in range(32):
        for x in range(32):
            d = ((x - 15.5) ** 2 + (y - 15.5) ** 2) ** .5
            c.set(x, y, (26, 10, 46) if d < 13.2 else (colour if d < 14.8 else K))
    c.draw(px)
    return c.scaled(32)


def sign(name, colour):
    return outlined({(x + 8, y + 8): colour for x, y in cells(name)})


def main(out):
    os.makedirs(out, exist_ok=True)

    def save(c, name):
        assert c.w == c.h == 1024
        c.save(os.path.join(out, name + '.png'))
    save(scene(big_c(26, 38, 8, round_=9)), 'core_logo')
    for n, l in LOOKS.items():
        if l[1] == 'season' or n == 'plain':
            save(scene({p: c for p, c in compose(n, 1).items() if n != 's7' or 14 < p[0] < 50 and p[1] > 18}), 'corey' if n == 'plain' else 'season_' + n[1:])
    for name, icon, colour in (('state_launcher', 'Home', HL), ('state_starting', 'Clock', YELLOW), ('state_lobby', 'Players', SKY), ('state_match', 'Target', MAGENTA),
                               ('state_hosting', 'Servers', G)):
        save(badge(sign(icon, colour), colour), name)
    save(badge(shift(compose('plain'), -16, -28), G), 'state_corey')


if __name__ == '__main__':
    main(sys.argv[1])
