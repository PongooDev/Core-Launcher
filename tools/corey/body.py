"""Corey himself: one function that draws the green C in any pose, and every animation as a list of poses."""
from pixels import *

CELL, GROUND, CENTER = 64, 54, 32
X0, Y0, BW, BH = 25, 33, 14, 16      # the C at rest: 14 x 16 pixels
REST = {'head': (32, 33), 'face': (33, 36), 'body': (32, 48), 'hand': (22, 44), 'ground': (32, 54)}

# His back arm, from the shoulder at (-1, 8); the last point is the hand.
ARM = {
    'down': [(-1, 0), (-1, 1), (-2, 1), (-2, 2), (-2, 3), (-3, 2), (-3, 3)],
    'down2': [(-1, 0), (-1, 1), (-2, 1), (-1, 2), (-2, 2), (-1, 3), (-2, 3)],
    'back': [(-1, 0), (-2, 0), (-2, 1), (-3, 1), (-3, 2), (-4, 1), (-4, 2)],
    'side': [(-1, 0), (-2, 0), (-2, -1), (-3, 0), (-3, -1), (-4, 0), (-4, -1)],
    'point': [(-1, 0), (-2, 0), (-1, -1), (-2, -1), (-3, -1), (-4, -1), (-5, -1), (-6, -1)],
    'up': [(-1, 0), (-1, -1), (-2, -1), (-2, -2), (-3, -2), (-3, -3), (-4, -3), (-3, -4), (-4, -4)],
    'up2': [(-1, 0), (-1, -1), (-2, -1), (-2, -2), (-3, -2), (-3, -3), (-2, -4), (-2, -3), (-3, -4)],
    'high': [(-1, 0), (-1, -1), (-2, -1), (-2, -2), (-2, -3), (-3, -3), (-2, -4), (-3, -4), (-2, -5), (-3, -5), (-3, -6), (-2, -6)],
    'hip': [(-1, 0), (-2, 0), (-2, 1), (-3, 1), (-3, 2), (-2, 3), (-1, 3), (-2, 2)],
    'robot': [(-1, 0), (-2, 0), (-3, 0), (-4, 0), (-4, -1), (-4, -2), (-4, -3), (-3, 1), (-4, 1), (-3, -3)],
    'robot2': [(-1, 0), (-2, 0), (-3, 0), (-4, 0), (-4, 1), (-4, 2), (-4, 3), (-3, -1), (-4, -1), (-3, 3)],
    'none': [],
}
# His front arm, only when he uses it, from the lower jaw at (14, 12).
ARMR = {
    None: [],
    'side': [(0, 0), (0, -1), (1, 0), (1, -1), (2, -1), (2, -2), (3, -1), (3, -2)],
    'point': [(0, 0), (0, -1), (1, 0), (1, -1), (2, -1), (3, -1), (4, -1), (5, -1), (6, -1)],
    'up': [(0, 0), (0, -1), (1, -1), (1, -2), (2, -2), (2, -3), (3, -3), (3, -4), (2, -4), (3, -5), (2, -5)],
    'high': [(0, 0), (1, 0), (1, -1), (2, -1), (2, -2), (2, -3), (3, -3), (3, -4), (2, -4), (3, -5), (3, -6), (2, -5), (2, -6)],
    'down': [(0, 0), (0, 1), (1, 1), (1, 2), (2, 2), (1, 3), (2, 3)],
    'down2': [(0, 0), (0, 1), (1, 1), (0, 2), (1, 2), (0, 3), (1, 3)],
    'mouth': [(0, 0), (1, 0), (1, -1), (2, -1), (2, -2), (2, -3), (1, -3)],
    'robot': [(0, 0), (1, 0), (2, 0), (3, 0), (3, -1), (3, -2), (3, -3), (2, 1), (3, 1), (2, -3)],
    'robot2': [(0, 0), (1, 0), (2, 0), (3, 0), (3, 1), (3, 2), (3, 3), (2, -1), (3, -1), (2, 3)],
}
# Legs when he sits on the ground, over his lower edge: from (x, y) at his left edge and the ground. k = the black line around them.
GROUND_LEGS = {
    'cross': (-3, -4, ('..kkkk........kkkk..', '.kGGGGkkkkkkkkGGGGk.', 'kGGDGGGGGkkGGGGGDGGk', '.kDDDDkGGGGGGkDDDDk.')),
    'long': (1, -5, ('.............kkkk', '.............kGGk', 'kkkkkkkkkkkkkkGGk', 'GGGGGGGGGGGGGkGDk', 'DDDDDDDDDDDDDkDDk')),
    'long2': (1, -5, ('.................', '..............kkk', 'kkkkkkkkkkkkkkGGk', 'GGGGGGGGGGGGGkGDG', 'DDDDDDDDDDDDDkDDD')),
}
STAND = ((3, 0, 1), (9, 0, 1))          # legs: x, how far the foot is off the ground, which way the toe points


def pose(eyes='open', look=(0, 0), arm='down', armr=None, legs=STAND, dx=0, dy=0, chomp=0, squash=0, lean=0,
         sit=None, raised=0):
    """One drawing of Corey. Returns (pixels, anchors).

    dx, dy move the C (dy down); standing legs stretch so the feet stay where they are. squash takes rows out of his
    belly. lean moves everything above the mouth sideways. sit: None, 'edge' (legs hang), 'floor' (feet towards us) or one of GROUND_LEGS. raised: the whole of him that much higher.
    """
    if sit:
        dy += 3
    ox, oy = X0 + dx, Y0 + dy
    px = {}

    def at(x, y):                                   # local place in the C -> cell
        top = y <= 4 + (chomp > 0)
        return ox + x + (lean if top else 0), oy + y + (squash if y < 12 else 0)

    for y in range(BH):
        if squash > 0 and 12 <= y < 12 + squash:
            continue
        for x in range(BW):
            cx, cy = min(x, BW - 1 - x), min(y, BH - 1 - y)
            if (cx, cy) in ((0, 0), (1, 0), (0, 1)):
                continue
            if x >= 5 and 5 + chomp <= y <= 10 - chomp and not (x >= 10 and y in (5 + chomp, 10 - chomp) and chomp == 0):
                continue
            px[at(x, y)] = G2 if (y >= BH - 2 or (x >= 5 and y == 4 + chomp)) else G
    if squash < 0:                                  # stretched: fill the rows that opened
        for y in range(oy + 12 + squash, oy + 12):
            for x in range(BW):
                px[(ox + x, y)] = G
    for x in range(3, 9):
        px[at(x, 1)] = HL
    px[at(2, 2)] = HL

    base = oy + BH
    extra = {}
    if sit == 'edge':
        for lx, swing, toe in legs:
            for i in range(6):
                sx = swing if i >= 3 else 0
                for x in range(2):
                    px[(ox + lx + x + sx, base + i)] = G2
            px[(ox + lx + (2 if toe > 0 else -1) + swing, base + 5)] = G2
    elif sit in GROUND_LEGS:
        gx, gy, rows = GROUND_LEGS[sit]
        for j, row in enumerate(rows):
            for i, ch in enumerate(row):
                if ch != '.':
                    extra[(ox + gx + i, GROUND + gy + j)] = {'k': K, 'G': G, 'D': G2}[ch]
    elif sit == 'floor':
        for lx in (4, 10):
            for x in range(4):
                for y in range(2):
                    extra[(ox + lx + x, base - 2 + y)] = G2 if y else G
            for x in range(-1, 5):
                extra[(ox + lx + x, base - 3)] = K if 0 <= x < 4 else extra.get((ox + lx + x, base - 3), K)
            extra[(ox + lx - 1, base - 2)] = extra[(ox + lx - 1, base - 1)] = K
    else:
        for lx, lift, toe in legs:
            bottom = Y0 + 19 - lift
            for y in range(base, max(bottom, base + 1)):
                for x in range(2):
                    px[(ox + lx + x - (dx if lift == 0 else 0) * (y > base), y)] = G2
            by = max(bottom, base + 1) - 1
            px[(ox + lx + (2 if toe > 0 else -1) - (dx if lift == 0 and by > base else 0), by)] = G2
    if extra:
        px.update({p: c for p, c in extra.items() if c != K})

    s = oy + 8 + squash
    for x, y in ARM[arm]:
        px[(ox + x, s + y)] = G
    s = oy + 12 + min(squash, 0)
    for x, y in ARMR[armr]:
        px[(ox + 14 + x, s + y)] = G

    ey = 2 + look[1]
    for e in (6, 10):
        ex = e + look[0]
        if eyes == 'open':
            dots = [(0, 0), (0, 1)]
        elif eyes == 'shut':
            dots = [(0, 1), (1, 1)]
        elif eyes == 'happy':
            dots = [(-1, 1), (0, 0), (1, 1)]
        elif eyes == 'wide':
            dots = [(0, -1), (0, 0), (0, 1)]
        elif eyes == 'half':
            dots = [(0, 1), (1, 1), (0, 0)] if e == 6 else [(0, 1), (-1, 1), (0, 0)]
        elif eyes == 'wink':
            dots = [(0, 0), (0, 1)] if e == 6 else [(-1, 1), (0, 0), (1, 1)]
        elif eyes == 'squeeze':
            dots = [(-1, 0), (0, 1), (-1, 2)] if e == 6 else [(1, 0), (0, 1), (1, 2)]
        elif eyes == 'worry':
            dots = [(0, 0), (0, 1), (-1, -1)] if e == 6 else [(0, 0), (0, 1), (1, -1)]
        for a, b in dots:
            px[at(ex + a, ey + b)] = K

    body = set(px)
    o1 = grow(body)
    for p in o1:
        px[p] = K
    gap = {at(x, y) for x in range(5, BW + 1) for y in range(5, 11)}
    for p in grow(body | o1):
        if p not in gap:
            px[p] = B
    if extra:
        px.update({p: c for p, c in extra.items() if c == K and p in body})
    hx, hy = (ARM[arm] or [(0, 0)])[-1]
    anchors = {'head': (32 + dx + lean, 33 + dy + squash), 'face': (33 + dx + lean, 36 + dy + squash),
               'body': (32 + dx, 48 + dy), 'hand': (ox + hx, oy + 8 + squash + hy)}
    if raised:
        px = shift(px, 0, -raised)
        anchors = {n: (x, y - raised) for n, (x, y) in anchors.items()}
    return px, anchors


def f(ms, **kw):
    """One frame: time and pose; under= and over= are extra drawings behind and in front of him."""
    under, over = kw.pop('under', None), kw.pop('over', None)
    return {'ms': ms, 'pose': kw, 'under': under, 'over': over}


def anim(frames, loop=True, next=None, scene=False, hide=(), wear=None):
    return {'frames': frames, 'loop': loop, 'next': next, 'scene': scene, 'hide': list(hide), 'wear': wear or {}}
