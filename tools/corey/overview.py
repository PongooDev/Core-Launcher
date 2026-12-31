"""Pictures to look at (not part of the app): overview.py <folder>. Every look, animation and icon, large and at real size."""
import os
import sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from extras import E, big_c
from icons import ICONS, cells
from look_pieces import BG, compose
from pieces import *
from seasons import A
import bus
import drops
import pastimes
import trips



GL = {'A': '25755', 'B': '65656', 'C': '34443', 'D': '65556', 'E': '74647', 'F': '74644', 'G': '34553', 'H': '55755', 'I': '72227', 'J': '11152', 'K': '55655', 'L': '44447', 'M': '57755',
      'N': '65555', 'O': '25552', 'P': '65644', 'Q': '25563', 'R': '65655', 'S': '34216', 'T': '72222', 'U': '55557', 'V': '55552', 'W': '55775', 'X': '55255', 'Y': '55222', 'Z': '71247',
      '0': '75557', '1': '26227', '2': '61247', '3': '61216', '4': '55711', '5': '74616', '6': '34757', '7': '71122', '8': '75757', '9': '75716', '_': '00007', '-': '00700', ' ': '00000'}


NEW = ['bus+0', 'bus_burn-1', 'bus_land', 'bus_dip_left', 'ride_wait', 'ride_wave', 'ride_bounce', 'ride_point', 'ride', 'glide', 'tumble', 'bump', 'petted']
DROPS = ['carried', 'carried_tight', 'drop_small', 'drop_middle', 'drop_high', 'stretch', 'scratch', 'one_leg', 'knock']
SITS = ['ground_down', 'ground', 'ground_look', 'ground_lean', 'ground_yawn', 'ground_doze', 'ground_up', 'sit_look', 'sit_yawn', 'sit_doze', 'llama_sit', 'pond', 'pond_boot']
PAST = ['headphones', 'fish', 'fish_boot', 'fish_llama', 'ramp', 'chest', 'bush_in', 'bush', 'bush_out', 'peek', 'campfire']


def write(c, s, x, y, k, col):
    for ch in s.upper():
        for j, r in enumerate(GL.get(ch, '00000')):
            for i in range(3):
                if int(r) >> (2 - i) & 1:
                    c.rect(x + i * k, y + j * k, k, k, col)
        x += 4 * k


def glow(c, cx, cy, size):
    for y in range(size):
        for x in range(size):
            d = min(1, (((x - size / 2) / (size / 2)) ** 2 + ((y - size / 2) / (size / 2)) ** 2) ** .5)
            t = 1 - d
            c.blend(cx - size // 2 + x, cy - size // 2 + y, G, .235 * t * t * (3 - 2 * t))


def looks(path, k, bg, light):
    names = list(LOOKS)
    cols = 7
    w, h = CELL * k, (CELL - 6) * k + 14
    c = Canvas(cols * w, (len(names) + cols - 1) // cols * h, bg)
    for i, n in enumerate(names):
        x, y = i % cols * w, i // cols * h
        glow(c, x + 32 * k, y + 37 * k, 56 * k)
        c.draw(shift(compose(n, 2), 0, -6), x, y, k)
        write(c, n + ' ' + LOOKS[n][0], x + 6, y + h - 14, 2, light)
    c.save(path)


def animations(path, names, k, bg, light, wide=12, one=1):
    al = A | E
    w = CELL * k
    h = CELL * k
    c = Canvas(max(min(wide, (len(al[n]['frames']) + one - 1) // one) for n in names) * w, len(names) * h, bg)
    for j, n in enumerate(names):
        for i, fr in enumerate(al[n]['frames'][::one][:wide]):
            px = (fr['under'] or {}) | fr['px'] | (fr['over'] or {}) if 'px' in fr else compose(n[5:] if n.startswith('idle_s') else 'plain', i, fr, al[n])
            c.draw(px, i * w, j * h, k)
        write(c, n, 4, j * h + 4, 2, light)
    c.save(path)


if __name__ == '__main__':
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    dark, light = BG['dark'], BG['light']
    looks(os.path.join(out, 'looks-dark.png'), 3, dark, (230, 220, 245))
    looks(os.path.join(out, 'looks-light.png'), 3, light, (60, 40, 90))
    basic = [n for n in A if not n.startswith(('dance', 'idle_s', 'gaze')) and n not in NEW + PAST + DROPS + SITS]
    animations(os.path.join(out, 'poses-1.png'), basic[:12], 2, dark, (230, 220, 245))
    animations(os.path.join(out, 'poses-2.png'), basic[12:], 2, light, (60, 40, 90))
    animations(os.path.join(out, 'new.png'), NEW + ['bus_wall', 'sky_big', 'sky_middle', 'sky_small', 'sky_bird', 'gaze_left', 'gaze_right', 'gaze_up', 'gaze_down'], 2, dark, (230, 220, 245))
    animations(os.path.join(out, 'drops.png'), DROPS, 2, dark, (230, 220, 245), 17, 2)
    animations(os.path.join(out, 'sits.png'), SITS, 2, dark, (230, 220, 245), 14, 1)
    animations(os.path.join(out, 'pastimes.png'), PAST, 2, dark, (230, 220, 245), 17, 2)
    animations(os.path.join(out, 'dances.png'), [n for n in A if n.startswith('dance')], 3, BG['mid'], (255, 255, 255))
    animations(os.path.join(out, 'season-idles.png'), [n for n in A if n.startswith('idle_s')], 2, dark, (230, 220, 245))
    animations(os.path.join(out, 'pet-intro-confetti.png'), list(E), 2, dark, (230, 220, 245))
    c = Canvas(11 * 100, (len(ICONS) + 10) // 11 * 90, dark)
    for i, n in enumerate(ICONS):
        x, y = i % 11 * 100, i // 11 * 90
        for (a, b) in cells(n):
            c.rect(x + 14 + a * 3, y + 14 + b * 3, 3, 3, (236, 230, 244))
            c.rect(x + 72 + a, y + 30 + b, 1, 1, (236, 230, 244))
        write(c, n, x + 8, y + 70, 2, (170, 140, 200))
    c.save(os.path.join(out, 'icons.png'))
