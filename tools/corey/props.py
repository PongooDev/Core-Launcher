"""Small things that belong to one animation: treadmill, snack, hammer, sleep letters, dust."""
from pixels import *

W = (240, 246, 250)
GREY = (150, 160, 176)
GREY2 = (98, 106, 124)
DARK = (44, 50, 64)
RED = (240, 76, 76)
ORANGE = (255, 150, 44)
YELLOW = (255, 214, 64)
YELLOW2 = (226, 164, 30)
BROWN = (150, 94, 54)
BROWN2 = (108, 64, 40)
SKY = (150, 226, 255)
BLUE = (52, 120, 230)
PINK = (255, 110, 190)
MAGENTA = (232, 69, 255)
PURPLE = (140, 82, 214)
PURPLE2 = (92, 48, 156)
C = {'w': W, 'g': GREY, 'h': GREY2, 'd': DARK, 'r': RED, 'o': ORANGE, 'y': YELLOW, 'Y': YELLOW2, 'n': BROWN, 'N': BROWN2, 's': SKY, 'b': BLUE,
     'p': PINK, 'm': MAGENTA, 'u': PURPLE, 'U': PURPLE2, 'k': K, 'G': G, 'D': G2, 'L': HL, 'R': (186, 40, 58), 'e': (58, 170, 74), 'E': (34, 120, 60),
     'O': (214, 104, 24), 'i': (255, 236, 160), 'S': (92, 178, 222), 'P': (196, 58, 140), 'c': (238, 216, 176), 'C': (208, 176, 130), 'B': (30, 74, 160)}


def dots(n):
    """Thinking: a small cloud that grows above him."""
    px = {}
    if n >= 1:
        px.update({(43, 29): W, (44, 29): W, (43, 28): W, (44, 28): W})
    if n >= 2:
        px.update({(47 + x, 23 + y): W for x in range(3) for y in range(3)})
    if n >= 3:
        px.update(text('..wwwww..\n.wwwwwww.\nwwkwkwkww\n.wwwwwww.\n..wwwww..', C, 45, 14))
    return outlined(px)


def sweat(i):
    return outlined(text('s\ns\nw' if i < 2 else 's\ns', C, 42, 30 + i * 2)) if i < 2 else outlined(text('s\ns', C, 42, 34))


def zzz(i):
    z = 'wwwww\n...w.\n..w..\n.w...\nwwwww'
    small = 'wwww\n..w.\n.w..\nwwww'
    px = {}
    if i % 6 >= 1:
        px.update(outlined(text(small, C, 41, 31 - (i > 2))))
    if i % 6 >= 2:
        px.update(outlined(text(z, C, 47, 23 - (i > 3))))
    if i % 6 >= 4:
        px.update(outlined(text('wwwwww\n....w.\n...w..\n..w...\n.w....\nwwwwww', C, 54, 14)))
    return px


def dust(i):
    p = {0: [(17, 52), (18, 53), (18, 52), (46, 52), (47, 53), (46, 53)], 1: [(14, 51), (15, 52), (17, 53), (49, 51), (48, 52), (47, 53)], 2: [(12, 50), (15, 52), (51, 50), (49, 52)]}[i]
    return {q: (186, 194, 214) for q in p}


def treadmill_belt(i):
    px = {}
    for x in range(14, 51):
        for y in range(49, 52):
            px[(x, y)] = DARK if y < 51 else GREY2
    px = outlined(px)
    for x in range(14, 51):
        if (x + i * 2) % 8 < 2:
            px[(x, 49)] = GREY
    for x in (16, 17, 47, 48):
        px[(x, 53)] = K
    return px


def treadmill_front(i):
    px = {(51, y): GREY for y in range(31, 51)}
    px.update({(52, y): GREY2 for y in range(31, 51)})
    px.update({(x, 35): GREY for x in range(47, 51)})
    px.update(text('ddddd\ndLLLd\ndddddd', C, 48, 28))
    px[(49 + i % 3, 29)] = YELLOW
    return outlined(px)


def snack(i):
    """A burger that gets smaller."""
    if i == 3:
        return {(44, 40): YELLOW, (46, 43): BROWN, (43, 45): YELLOW}
    rows = [r[2 * i:] for r in ['.ooooo.', 'oiooioo', 'eeeeeee', 'NNNNNNN', '.ooooo.']]
    return outlined(text('\n'.join(rows), C, 41, 37))


def hammer(i, spark=True):
    """The hammer goes with his hand; a plank with a nail lies on his left."""
    px = outlined(text('nnnnnnnn\nNNNNNNNN', C, 9, 52))
    if i == 0:
        px.update(outlined(text('ggg.\ngggn\nggg.\n..n.', C, 17, 28) | text('n\nn\nn\nn', C, 21, 30)))
    elif i == 1:
        px.update(outlined(text('gg.\nggg\n.gg', C, 12, 36) | text('n\n.n\n..n\n...n\n....n', C, 15, 38)))
    else:
        px.update(outlined(text('ggg\nggg\nggg\nggg', C, 12, 45) | text('nnnnn', C, 15, 46)))
        if spark:
            px.update({(9, 47): YELLOW, (10, 49): W, (8, 50): YELLOW, (17, 50): W, (18, 48): YELLOW})
    return px
