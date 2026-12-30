"""Being held and let go, sitting down where there is no edge for his legs, and a few small idles."""
from anims import A, H
from body import *
from extras import E, llama, raw
from props import *

# ---- Held: shaken, he pulls his legs up and holds on with both hands.
A['carried_tight'] = anim([f(70, eyes=e, arm='high', armr='high', dy=-2, dx=x, squash=1, legs=((4, 4, 1), (8, 4, 1))) for e, x in (('squeeze', 0), ('happy', 1), ('squeeze', 0), ('happy', -1))], hide=['hand'])


# ---- Let go
def brush(i):
    """Dust he pats off himself."""
    return {p: (186, 194, 214) for p in (((44, 48), (47, 50), (18, 49)), ((46, 46), (49, 49), (16, 47)), ((48, 45), (51, 48), (14, 46)))[i % 3]}


def stars(i, y=26):
    px = {}
    for n in range(3):
        k = (i + n * 4) % 12
        x = (0, 3, 6, 9, 12, 14, 12, 9, 6, 3, 0, -2)[k]
        d = (0, -1, -2, -2, -1, 0, 1, 2, 2, 2, 1, 0)[k]
        px |= outlined(text('.y.\nyyy\n.y.', C | {'y': YELLOW if n else W}, 25 + x, y + d))
    return px


A['drop_small'] = anim([f(90, dy=2, squash=1, arm='side', armr='side', **H), f(160, dy=2, squash=1, arm='down2', over=dust(0)), f(120, dy=1), f(500, look=(0, -1)), f(110, eyes='shut'), f(300, look=(0, -1))]
                       + [f(120, arm='back' if i % 2 else 'down2', armr='down' if i % 2 else 'down2', look=(1, 1) if i < 4 else (-1, 1), over=brush(i)) for i in range(8)] + [f(400, arm='hip', **H)], False, hide=['hand'])
A['drop_middle'] = anim([f(100, eyes='squeeze', dy=2, squash=3, arm='side', armr='side', legs=((1, 0, -1), (11, 0, 1)), over=dust(0)), f(120, eyes='squeeze', dy=2, squash=2, arm='side', armr='side', legs=((1, 0, -1), (11, 0, 1)), over=dust(1)),
                         f(100, squash=-1, eyes='wide', over=dust(2))]
                        + [f(110, eyes='half', lean=(0, 1, 0, -1)[i % 4], arm='side', armr='down', over=stars(i)) for i in range(12)]
                        + [f(60, eyes='squeeze', dx=d, lean=-d, arm='down2') for d in (-1, 1) * 4] + [f(110, eyes='shut'), f(600, arm='up', **H)], False, hide=['hand'])
A['drop_high'] = anim([f(100, eyes='squeeze', sit='floor', squash=3, arm='high', armr='high', over=dust(0)), f(110, eyes='squeeze', sit='floor', squash=2, arm='side', armr='side', over=dust(1)), f(120, eyes='wide', sit='floor', arm='side', armr='side', over=dust(2))]
                      + [f(120, eyes='half', sit='floor', lean=(0, 1, 1, 0, -1, -1)[i % 6], arm='down2', over=stars(i, 29)) for i in range(15)]
                      + [f(200, eyes='shut', sit='floor'), f(300, eyes='wide', sit='floor')]
                      + [f(110, sit='floor', chomp=c, dy=c, arm='hip', armr='side', **H) for c in (1, 0) * 5]
                      + [f(200, sit='floor', arm='side', armr='side', **H), f(130, dy=2, squash=2, arm='back', **H), f(110, dy=-3, arm='up', armr='up', legs=((3, 2, 1), (9, 2, 1)), **H), f(120, dy=1, squash=1, **H), f(400, arm='up', **H)], False, hide=['hand'])

# ---- On the ground
CROSS = dict(sit='cross')
LONG = dict(sit='long')
A['ground_down'] = anim([f(120, dy=2, squash=1, arm='side'), f(110, sit='cross', squash=2, arm='side'), f(300, **CROSS)], False, 'ground', hide=['hand'])
A['ground'] = anim([f(1300, **CROSS), f(110, eyes='shut', **CROSS), f(900, **CROSS), f(300, sit='cross', squash=1), f(700, **CROSS), f(300, sit='cross', squash=1)], hide=['hand'])
A['ground_up'] = anim([f(130, sit='cross', squash=1, arm='side'), f(130, dy=2, squash=2, arm='back'), f(110, dy=-2, squash=-1, arm='up', legs=((3, 1, 1), (9, 1, 1)), **H), f(120, dy=1), f(300, **H)], False, hide=['hand'])
A['ground_lean'] = anim([f(200, arm='side', **LONG), f(900, lean=-1, arm='back', look=(0, -1), **LONG), f(400, lean=-1, arm='back', sit='long2', **H), f(300, lean=-1, arm='back', **LONG, **H)]
                        + [f(220, lean=-1, arm='back', sit='long2' if i % 2 else 'long', **H) for i in range(8)] + [f(1200, lean=-1, arm='back', look=(1, -1), **LONG), f(110, lean=-1, arm='back', eyes='shut', **LONG), f(900, lean=-1, arm='back', look=(0, -1), **LONG), f(200, arm='side', **LONG)], False, 'ground', hide=['hand'])


def yawn(**s):
    return [f(300, eyes='half', **s), f(250, eyes='shut', arm='side', armr='side', chomp=1, **s), f(250, eyes='shut', arm='up', armr='up', squash=-1, **s), f(900, eyes='squeeze', arm='high', armr='high', squash=-1, **s),
            f(250, eyes='shut', arm='up2', armr='mouth', **s), f(300, eyes='half', armr='mouth', chomp=1, **s), f(300, eyes='half', **s), f(110, eyes='shut', **s), f(400, **s)]


def doze(**s):
    return ([f(500, eyes='half', **s), f(300, eyes='shut', **s), f(400, eyes='half', **s)] + [f(600, eyes='shut', squash=(0, 1)[i // 2 % 2], over=zzz(i), **s) for i in range(12)]
            + [f(250, eyes='wide', **s), f(300, look=(-2, 0), **s), f(300, look=(1, 0), **s), f(500, eyes='happy', **s)])


def around(**s):
    return [f(700, look=(1, 0), **s), f(200, **s), f(800, look=(-2, 0), lean=-1, **s), f(110, eyes='shut', **s), f(600, look=(0, -1), **s), f(500, look=(1, -1), lean=1, **s), f(300, **s), f(160, arm='up', **s, **H), f(160, arm='up2', **s, **H), f(160, arm='up', **s, **H), f(300, **s)]


for n, s, wear in (('ground', CROSS, 0), ('sit', dict(sit='edge'), 0)):
    A[n + '_look'] = anim(around(**s), False, n, hide=['hand'])
    A[n + '_yawn'] = anim(yawn(**s), False, n, hide=['hand'])
    A[n + '_doze'] = anim(doze(**s), False, n, hide=['hand'])

E['llama_sit'] = raw([(1100, llama(lie=True)), (110, llama(shut=True, lie=True)), (900, llama(lie=True, head=(0, 1))), (700, llama(lie=True, head=(1, 0)))])

# ---- Small idles, standing
A['stretch'] = anim([f(200, arm='side', armr='side'), f(200, arm='up', armr='up', squash=-1, eyes='shut'), f(700, arm='high', armr='high', squash=-1, eyes='squeeze'), f(300, arm='high', armr='high', squash=-1, lean=-1, eyes='shut'),
                     f(300, arm='high', armr='high', squash=-1, lean=1, eyes='shut'), f(200, arm='side', armr='side', dy=1), f(500, **H)], False, hide=['hand'])
A['scratch'] = anim([f(300, look=(-1, -1))] + [f(110, arm='high' if i % 2 else 'up2', look=(0, -1), lean=-(i % 2)) for i in range(10)] + [f(110, eyes='shut'), f(500, **H)], False, scene=True, hide=['hand'])
A['one_leg'] = anim([f(200, arm='side', armr='side')] + [x for i in range(5) for x in (f(110, arm='side', armr='side', dy=1, legs=((4, 0, 1), (9, 4, 1)), eyes='happy'), f(130, arm='up', armr='up', dy=-3, legs=((4, 3, 1), (9, 6, 1)), eyes='happy'))]
                    + [f(120, arm='side', lean=1, dy=1, eyes='wide', legs=((4, 0, 1), (10, 2, 1))), f(140, arm='up', lean=-1, eyes='wide'), f(500, **H)], False, hide=['hand'])
_tap = {(41, 50): W, (45, 50): W, (40, 52): YELLOW, (46, 52): YELLOW}
A['knock'] = anim([f(300, look=(1, 1)), f(160, dy=2, squash=1, look=(1, 1), armr='side')] + [x for _ in range(3) for x in (f(110, dy=2, squash=1, look=(1, 1), armr='down', over=_tap), f(140, dy=2, squash=1, look=(1, 1), armr='side'))]
                  + [f(600, look=(1, 1), armr='mouth'), f(110, eyes='shut'), f(500, **H)], False, hide=['hand'])
