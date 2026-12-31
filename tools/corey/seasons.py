"""The small idle of every season. Each is an animation like the ones in anims.py."""
from anims import A, H
from body import *
from pieces import METEOR, PICK, ROD, meteor, prop, _line
from props import *


def stars(i):
    px = {}
    for n, (x, y) in enumerate(((10, 14), (52, 12), (57, 36), (6, 40), (46, 24), (18, 22), (50, 48))):
        px[(x, y)] = W
        if (n + i) % 4 == 0:
            for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                px[(x + a, y + b)] = SKY
    return px


# 1: swings the pickaxe into a rock
ROCK = prop(text('...ggg..\n..gwggg.\n.ggggggh\ngggghhgh\nhhhhhhhh', C, 8, 49))
_up = prop(text(PICK, C, 17, 24))
_mid = prop(text('.g......\ngg......\ngg......\ng.nn....\ng...nn..\ngg....nn\n.g......', C, 13, 35))
_hit = prop(text('..gg....\n.gg.....\n.g......\ngnn.....\ng..nnn..\n.g....nn\n..g.....', C, 12, 41))
_bits = {(7, 45): W, (10, 41): YELLOW, (5, 48): GREY, (18, 49): GREY, (19, 51): YELLOW}
A['idle_s1'] = anim(([f(260, arm='high', look=(-1, 0), under=ROCK, over=_up), f(90, arm='side', look=(-1, 0), under=ROCK, over=_mid),
                      f(200, arm='back', eyes='shut', dy=1, under=ROCK, over=_hit | _bits), f(160, arm='back', dy=1, under=ROCK, over=_hit)] * 3
                     + [f(700, arm='high', under=ROCK, over=_up, **H)]), False, hide=['hand'])

# 2: raises a little sword
SWORD = 'w\nw\nw\nw\nw\nw\nw\nw\nw'
_sw = prop({(20, y): (W if y % 4 else SKY) for y in range(16, 29)} | {(x, 29): YELLOW2 for x in range(18, 23)} | {(20, 30): BROWN, (20, 31): BROWN})
_gl = {(20, 14): W, (18, 16): W, (22, 16): W, (17, 13): YELLOW, (23, 13): YELLOW}
A['idle_s2'] = anim([f(300), f(120, arm='side'), f(400, arm='high', over=shift(_sw, 1, 0), **H), f(120, arm='high', over=shift(_sw, 1, 0) | shift(_gl, 1, 0), **H),
                     f(500, arm='high', over=shift(_sw, 1, 0), **H), f(120, arm='high', over=shift(_sw, 1, 0) | shift(_gl, 1, 0), **H), f(300, arm='high', over=shift(_sw, 1, 0), **H), f(300)], False)

# 3: floats
_fl = [(0, 0), (-2, 1), (-4, 2), (-6, 3), (-7, 3), (-7, 2), (-6, 1), (-4, 2), (-2, 1), (0, 0)]
A['idle_s3'] = anim([f(200, dy=d, arm=('side', 'up')[i % 4 > 1], armr='side' if d < -2 else None, legs=((3 - (d < -3), -d if d else 0, -1 if d < -3 else 1), (9 + (d < -3), max(0, -d - 1), 1)),
                       over=stars(i), eyes='happy' if d < -4 else 'open') for i, (d, l) in enumerate(_fl)], False)

# 4: ducks under a meteor
A['idle_s4'] = anim([f(400, look=(1, -1)), f(150, look=(1, -1), eyes='wide')] + [f(110, look=l, eyes='wide', dy=d, squash=q, arm='up', under=meteor(i))
                     for i, (l, d, q) in enumerate((((1, -1), 0, 0), ((1, -1), 1, 0), ((0, -1), 2, 1), ((-1, -1), 2, 1), ((-2, -1), 1, 0), ((-2, -1), 0, 0)))]
                    + [f(400, look=(-2, 0)), f(140, eyes='shut'), f(700, arm='up', **H)], False)

# 5: puts a hand into the rift
_sp = [{(50, 40): W, (47, 36): SKY, (46, 45): BLUE}, {(48, 34): W, (46, 47): SKY, (49, 44): W}]
A['idle_s5'] = anim([f(400, look=(1, 0)), f(200, look=(1, 0), dx=1, armr='side'), f(300, look=(1, 0), dx=2, armr='point', over=_sp[0]), f(160, look=(1, 0), dx=2, armr='point', eyes='wide', over=_sp[1]),
                     f(160, look=(1, 0), dx=2, armr='point', eyes='wide', over=_sp[0]), f(160, dx=0, armr='up', eyes='squeeze'), f(600, armr='up', arm='up', **H), f(300)], False, scene=True)

# 6: pats the cube
A['idle_s6'] = anim([f(400, look=(1, 0)), f(160, look=(1, 0), armr='side')] + [f(140, armr='point', look=(1, 0)), f(140, armr='side', look=(1, 0), dy=1)] * 3
                    + [f(500, armr='side', eyes='wide'), f(600, **H)], False, scene=True)

# 7: shivers, then is happy about the snow
A['idle_s7'] = anim([f(90, dx=i % 2, arm='hip', armr='mouth', eyes='squeeze') for i in range(10)] + [f(300), f(200, arm='up', armr='up', **H), f(200, arm='up2', armr='up', dy=1, **H)] + [f(200, arm='up', armr='up', **H)], False, scene=True)

# 8: "Arr!"
A['idle_s8'] = anim([f(300), f(160, arm='hip', chomp=1), f(420, arm='up', armr='side', eyes='wink'), f(160, arm='up2', chomp=1, eyes='wink'), f(420, arm='up', armr='side', eyes='wink'), f(500, arm='hip', **H)], False)


# 9: neon steps
def neon(i):
    return {(x, 55): (MAGENTA, SKY, PINK)[(x // 6 + i) % 3] for x in range(14, 51) if (x // 6 + i) % 3 != 1 or x % 2}


A['idle_s9'] = anim([f(160, arm=a, armr=b, lean=l, dy=d, under=neon(i), eyes='happy') for i, (a, b, l, d) in
                     enumerate((('robot', 'down', -1, 0), ('side', 'side', 0, 1), ('down', 'robot', 1, 0), ('side', 'side', 0, 1)) * 3)], False)

# 10: shades his eyes from the beacon
A['idle_s10'] = anim([f(400, look=(1, -1)), f(500, look=(1, -1), eyes='wide'), f(160, eyes='squeeze', lean=-1), f(300, eyes='half', lean=-1, arm='hip'), f(400, look=(1, -1)), f(700, arm='up', **H)], False, scene=True)

# 11: casts and lands a fish
_rod = prop(ROD)
_rodup = prop({(19 - i // 5, 36 - i): (BROWN if i < 5 else ORANGE) for i in range(17)})
_fish = text('..sss...s\n.ssssS.ss\nskssssSs.\nssssssSss\n..SSS...s', C, 0, 0)
_pool = {(x, 54): SKY if x % 4 else W for x in range(6, 18)}


def _bob(d):
    return _rod | _line(16, 29, 49 + d) | outlined(text('rr\nww', C, 15, 49 + d)) | _pool


A['idle_s11'] = anim([f(200, arm='up', over=shift(_rodup, 0, -1)), f(500, look=(-2, 0), over=_bob(0)), f(400, look=(-2, 0), over=_bob(1)), f(400, look=(-2, 0), over=_bob(0)),
                      f(120, look=(-2, 0), eyes='wide', over=_bob(3)), f(120, look=(-2, 0), eyes='wide', over=_bob(2)), f(120, look=(-2, 0), eyes='wide', over=_bob(3)),
                      f(200, arm='high', dy=1, eyes='squeeze', over=shift(_rodup, 1, -1) | _line(16, 19, 34) | prop(shift(_fish, 9, 34))),
                      f(900, arm='high', over=shift(_rodup, 1, -1) | _line(16, 19, 30) | prop(shift(_fish, 9, 30)), **H)], False, hide=['hand'])

# 12: on the look-out
A['idle_s12'] = anim([f(400), f(300, lean=-1, look=(-1, 0), arm='down2'), f(500, lean=-1, dx=-2, look=(-1, 0)), f(300, lean=0, dx=0), f(500, lean=1, dx=2, look=(1, 0), arm='down2'),
                      f(300), f(200, armr='mouth'), f(700, armr='up')], False)

# 13: watches the fin go round, waves at it
A['idle_s13'] = anim([f(300, look=(-2, 0), dy=1), f(300, look=(-1, 0)), f(300, look=(0, 0), eyes='wide', dy=1), f(300, look=(1, 0), eyes='wide'), f(300, look=(1, 0), dy=1), f(200, arm='up', armr='side', **H),
                      f(200, arm='up2', armr='side', dy=1, **H), f(200, arm='up', armr='side', **H)], False, scene=True)

# 14: hero pose
A['idle_s14'] = anim([f(300), f(200, arm='hip', dy=1), f(900, arm='hip', lean=0), f(140, arm='hip', eyes='shut'), f(400, arm='hip'), f(110, dy=2, squash=1, arm='back'),
                      f(160, dy=-4, arm='down', armr='high', legs=((1, 5, -1), (8, 3, -1)), **H), f(500, dy=-6, arm='down', armr='high', legs=((1, 7, -1), (8, 5, -1)), **H),
                      f(160, dy=-3, arm='down', armr='high', legs=((2, 3, -1), (9, 2, -1)), **H), f(400, **H)], False)


# 15: flips a coin
def coin(y, n):
    return prop(text(('.yy.\nyiYy\nyiYy\n.yy.', 'y\ny\ny\ny')[n % 2], C, 18 + n % 2, y))


A['idle_s15'] = anim([f(300, arm='side', over=coin(34, 0))] + [f(90, arm='side', look=(-2, -1 if y < 26 else 0), over=coin(y, n)) for n, y in enumerate((28, 22, 17, 14, 13, 14, 17, 22, 28))]
                     + [f(140, arm='side', over=coin(34, 0)), f(700, arm='side', over=coin(34, 0) | {(23, 31): W, (22, 32): W, (24, 32): W, (23, 33): W}, **H)], False, scene=True)


# 16: shoots an arrow at a target
def bow(pull):
    px = {(17, 36): BROWN, (16, 37): BROWN, (15, 38): BROWN2, (14, 39): BROWN, (14, 40): BROWN, (14, 41): BROWN2, (14, 42): BROWN, (15, 43): BROWN2, (16, 44): BROWN, (17, 45): BROWN}
    return prop(px) | {(18 + (pull if 39 <= y <= 42 else pull // 2 if 38 <= y <= 43 else 0), y): W for y in range(37, 45)}


def arrow(x):
    return prop({(x + i, 40): YELLOW2 for i in range(1, 7)} | {(x, 40): W, (x + 7, 39): RED, (x + 7, 41): RED})


_target = prop(text('rrr\nrwr\nwrw\nrwr\nrrr', C, 3, 38) | {(4, y): BROWN for y in range(43, 54)})
A['idle_s16'] = anim([f(300, arm='side', look=(-1, 0), under=_target, over=bow(0) | arrow(11)), f(200, arm='side', look=(-2, 0), under=_target, over=bow(1) | arrow(12)),
                      f(600, arm='side', look=(-2, 0), under=_target, over=bow(2) | arrow(13)), f(70, arm='side', look=(-2, 0), under=_target, over=bow(0) | arrow(8)),
                      f(110, arm='side', look=(-2, 0), eyes='wide', under=_target, over=bow(0) | arrow(5)), f(500, arm='side', look=(-2, 0), under=_target, over=bow(0) | arrow(5)),
                      f(800, arm='up', under=_target, over=arrow(5), **H)], False)
