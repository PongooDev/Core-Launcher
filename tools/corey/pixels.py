"""Pixel drawing without any package: a drawing is a dict {(x, y): (r, g, b)}, a PNG writer, outlines and text maps."""
import struct
import zlib

K = (8, 12, 16)        # black outline
B = (0, 174, 239)      # blue outline
G = (0, 230, 164)      # Corey
G2 = (0, 204, 160)     # Corey, shaded
HL = (120, 255, 214)   # Corey, light


def _chunk(tag, data):
    return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data))


def write_png(path, width, height, rows, palette=None):
    """rows: bytes per row, RGBA, or palette indexes when palette (list of RGB, index 0 = see-through) is given."""
    raw = b''.join(b'\0' + bytes(r) for r in rows)
    kind = 3 if palette else 6
    out = b'\x89PNG\r\n\x1a\n' + _chunk(b'IHDR', struct.pack('>IIBBBBB', width, height, 8, kind, 0, 0, 0))
    if palette:
        out += _chunk(b'PLTE', b''.join(bytes(c) for c in palette)) + _chunk(b'tRNS', b'\0')
    out += _chunk(b'IDAT', zlib.compress(raw, 9)) + _chunk(b'IEND', b'')
    with open(path, 'wb') as f:
        f.write(out)


class Canvas:
    """An RGBA picture for overview sheets and the Discord art."""

    def __init__(self, w, h, bg=(0, 0, 0, 0)):
        self.w, self.h = w, h
        self.rows = [bytearray(bytes(bg) * w) for _ in range(h)]

    def set(self, x, y, c):
        if 0 <= x < self.w and 0 <= y < self.h:
            self.rows[y][x * 4:x * 4 + 4] = bytes(c[:3]) + b'\xff'

    def blend(self, x, y, c, a):
        if 0 <= x < self.w and 0 <= y < self.h and a > 0:
            r = self.rows[y]
            i = x * 4
            for k in range(3):
                r[i + k] = int(r[i + k] + (c[k] - r[i + k]) * a + .5)
            r[i + 3] = max(r[i + 3], int(a * 255))

    def draw(self, px, ox=0, oy=0, k=1):
        for (x, y), c in px.items():
            for j in range(k):
                yy = oy + y * k + j
                if 0 <= yy < self.h:
                    x0, x1 = max(0, ox + x * k), min(self.w, ox + x * k + k)
                    if x1 > x0:
                        self.rows[yy][x0 * 4:x1 * 4] = (bytes(c[:3]) + b'\xff') * (x1 - x0)

    def rect(self, x, y, w, h, c):
        for j in range(max(0, y), min(self.h, y + h)):
            x0, x1 = max(0, x), min(self.w, x + w)
            self.rows[j][x0 * 4:x1 * 4] = (bytes(c[:3]) + b'\xff') * (x1 - x0)

    def scaled(self, k):
        o = Canvas(0, 0)
        o.w, o.h = self.w * k, self.h * k
        o.rows = []
        for r in self.rows:
            n = b''.join(bytes(r[i:i + 4]) * k for i in range(0, len(r), 4))
            o.rows += [n] * k
        return o

    def save(self, path):
        write_png(path, self.w, self.h, self.rows)


def grow(s, diag=False):
    """The pixels right around a set of pixels."""
    n = [(1, 0), (-1, 0), (0, 1), (0, -1)] + ([(1, 1), (1, -1), (-1, 1), (-1, -1)] if diag else [])
    s = set(s)
    return {(x + a, y + b) for x, y in s for a, b in n} - s


def outlined(px, black=K, blue=None):
    """px with a black outline around it and, if wanted, the blue one around that."""
    out = dict(px)
    o1 = grow(px)
    for p in o1:
        out[p] = black
    if blue:
        for p in grow(set(px) | o1):
            out[p] = blue
    return out


def text(rows, colours, x=0, y=0):
    """A drawing from lines of letters; '.' and ' ' are see-through."""
    out = {}
    for j, row in enumerate(rows.strip('\n').split('\n')):
        for i, ch in enumerate(row):
            if ch not in '. ':
                out[(x + i, y + j)] = colours[ch]
    return out


def shift(px, dx, dy):
    return {(x + dx, y + dy): c for (x, y), c in px.items()}


def mirror(px, axis2):
    """Mirrored left to right; axis2 = left edge + right edge."""
    return {(axis2 - x, y): c for (x, y), c in px.items()}
