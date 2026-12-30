"""Every animation of Corey, as poses and times. Season idles are in seasons.py."""
from body import *
from props import *

A = {}
UP = dict(eyes='happy', arm='up')

A['idle'] = anim([f(900), f(300, dy=1, squash=0), f(700), f(110, eyes='shut'), f(800), f(300, dy=1), f(500)], scene=True)
A['blink'] = anim([f(110, eyes='shut'), f(120), f(110, eyes='shut')], False, scene=True)
A['look'] = anim([f(300), f(700, look=(1, 0)), f(200), f(700, look=(-2, 0)), f(110, eyes='shut'), f(300), f(600, look=(0, -1)), f(200)], False, scene=True)
A['wave'] = anim([f(120, eyes='happy', arm='side')] + [f(160, **UP), f(160, eyes='happy', arm='up2')] * 3 + [f(120, eyes='happy', arm='side')], False, scene=True)
A['talk'] = anim([f(130, chomp=1), f(130), f(130, chomp=1), f(170), f(130, chomp=1, arm='side'), f(150, arm='side'), f(130, chomp=1), f(300)], scene=True)
A['think'] = anim([f(400, look=(1, -1), armr='mouth', over=dots(1)), f(400, look=(1, -1), armr='mouth', over=dots(2)), f(700, look=(1, -1), armr='mouth', over=dots(3)),
                   f(300, look=(1, -1), armr='mouth')])
A['cheer'] = anim([f(100, eyes='happy', arm='side', armr='side', dy=1), f(140, eyes='happy', arm='high', armr='high', dy=-4, legs=((3, 3, 1), (9, 3, 1))),
                   f(160, eyes='happy', arm='high', armr='high', dy=-6, legs=((2, 5, -1), (10, 5, 1))),
                   f(140, eyes='happy', arm='high', armr='high', dy=-3, legs=((3, 2, 1), (9, 2, 1))), f(120, eyes='happy', arm='side', armr='side', dy=1, squash=1)])
A['worried'] = anim([f(260, eyes='worry', arm='hip', armr='mouth', over=sweat(0)), f(260, eyes='worry', arm='hip', armr='mouth', over=sweat(1)),
                     f(260, eyes='worry', arm='hip', armr='mouth', over=sweat(2)), f(500, eyes='worry', arm='hip', armr='mouth'),
                     f(700, eyes='happy', arm='side', armr='side')])
A['point_left'] = anim([f(500, eyes='open', look=(-2, 0), arm='point'), f(180, eyes='open', look=(-2, 0), arm='point', dx=-1), f(500, look=(-2, 0), arm='point'),
                        f(180, look=(-2, 0), arm='point', dx=-1), f(600, arm='point', eyes='happy')], hide=['hand'])
A['point_right'] = anim([f(500, look=(1, 0), armr='point'), f(180, look=(1, 0), armr='point', dx=1), f(500, look=(1, 0), armr='point'),
                         f(180, look=(1, 0), armr='point', dx=1), f(600, armr='point', eyes='happy')])


def steps(toe, look, ms, arms=('down', 'back')):
    apart, pass1, pass2 = ((1, 0, toe), (10, 0, toe)), ((4, 0, toe), (8, 2, toe)), ((4, 2, toe), (8, 0, toe))
    return [f(ms, look=look, legs=apart, arm=arms[0], dy=1), f(ms, look=look, legs=pass1, arm='down2'),
            f(ms, look=look, legs=apart, arm=arms[1], dy=1), f(ms, look=look, legs=pass2, arm='down2')]


A['walk'] = anim(steps(1, (1, 0), 130))
A['walk_left'] = anim(steps(-1, (-2, 0), 130))


def running(over=None, under=None):
    a = [((-1, 2, 1), (10, 0, 1), 0, 'back', 1), ((3, 1, 1), (8, 1, 1), -1, 'down', 1), ((1, 0, 1), (11, 2, 1), 0, 'side', 1), ((5, 1, 1), (7, 1, 1), -1, 'down', 1)]
    return [f(90, look=(1, 0), legs=(l, r), dy=dy, arm=arm, lean=le, eyes='open', over=over(i) if over else None, under=under(i) if under else None)
            for i, (l, r, dy, arm, le) in enumerate(a)]


A['run'] = anim(running())
A['treadmill'] = anim([dict(x, over=treadmill_front(i), under=treadmill_belt(i), pose=dict(x['pose'], raised=5)) for i, x in enumerate(running() + running())], hide=['hand', 'back'])
A['treadmill']['frames'][3]['pose']['eyes'] = A['treadmill']['frames'][4]['pose']['eyes'] = 'happy'

A['sit'] = anim([f(1100, sit='edge'), f(110, sit='edge', eyes='shut'), f(1300, sit='edge'), f(700, sit='edge', look=(1, 0)), f(500, sit='edge')], hide=['hand'])
SW = [((3, a, 1), (9, b, 1)) for a, b in ((0, 1), (0, 0), (1, 0), (0, 0))]
A['sit_swing'] = anim([f(240, sit='edge', legs=l, eyes='happy' if i in (4, 5, 6) else 'open') for i, l in enumerate(SW + SW)], hide=['hand'])
A['sit_talk'] = anim([f(130, sit='edge', chomp=1), f(130, sit='edge'), f(130, sit='edge', chomp=1), f(200, sit='edge'), f(130, sit='edge', chomp=1, arm='side'), f(300, sit='edge', arm='side')], hide=['hand'])
A['sit_wave'] = anim([f(160, sit='edge', **UP), f(160, sit='edge', eyes='happy', arm='up2')] * 3, False, 'sit', hide=['hand'])
A['sleep'] = anim([f(600, sit='floor', eyes='shut', over=zzz(i), squash=s) for i, s in enumerate((0, 0, 1, 1, 0, 0))], hide=['hand', 'face'], wear={'head': 'nightcap'})

A['jump'] = anim([f(110, dy=2, squash=1, arm='back', eyes='open'), f(110, dy=-3, squash=-1, arm='high', eyes='happy', legs=((3, 1, 1), (9, 1, 1))),
                  f(200, dy=-6, arm='up', eyes='happy', legs=((3, 5, 1), (9, 4, 1)))], False, 'fall', hide=['hand'])
A['fall'] = anim([f(110, eyes='wide', arm='high', armr='high', dy=-2, legs=((2, 1, -1), (10, 2, 1))), f(110, eyes='wide', arm='up', armr='up', dy=-2, legs=((3, 2, -1), (9, 1, 1)))], hide=['hand'])
A['land'] = anim([f(110, eyes='squeeze', dy=2, squash=2, arm='side', armr='side', legs=((1, 0, -1), (11, 0, 1)), over=dust(0)),
                  f(110, eyes='squeeze', dy=1, squash=1, arm='side', legs=((2, 0, -1), (10, 0, 1)), over=dust(1)), f(140, eyes='happy', over=dust(2)), f(160, eyes='happy')], False, 'wave', hide=['hand'])
A['carried'] = anim([f(130, eyes='open' if b else 'happy', look=(0, 1) if b else (0, 0), arm='up', armr='up', dy=-2, lean=0, legs=((3 + a, b * 3, 1), (9 + a, 3 - b * 3, 1))) for a, b in ((-1, 0), (0, 1), (1, 0), (0, 1))], hide=['hand'])

A['eat'] = anim([f(350, armr='mouth', look=(1, 0), over=snack(0)), f(140, armr='mouth', chomp=1, eyes='happy', over=snack(1)), f(140, armr='mouth', eyes='happy', over=snack(1)),
                 f(140, armr='mouth', chomp=1, eyes='happy', over=snack(1)), f(300, armr='mouth', look=(1, 0), over=snack(1)),
                 f(140, armr='mouth', chomp=1, eyes='happy', over=snack(2)), f(140, armr='mouth', eyes='happy', over=snack(2)), f(140, armr='mouth', chomp=1, eyes='happy', over=snack(2)),
                 f(500, eyes='happy', armr='side', over=snack(3)), f(500, eyes='happy')])
A['build'] = anim([f(220, arm='high', look=(-1, 0), over=hammer(0)), f(90, arm='side', look=(-1, 0), over=hammer(1)), f(160, arm='back', look=(-1, 0), eyes='shut', dy=1, over=hammer(2)),
                   f(140, arm='side', look=(-1, 0), over=hammer(1, False))] * 3
                  + [f(500, arm='high', eyes='happy', over=hammer(0))], hide=['hand', 'back'], wear={'head': 'hardhat'})

# Dances: 960 ms each, so one can follow another at any time.
H = dict(eyes='happy')
A['dance_bounce'] = anim([f(120, arm='up' if i % 4 < 2 else 'up2', dy=(0, 2, 0, 1)[i % 4], armr='up' if i >= 4 else 'side', **H) for i in range(8)])
A['dance_arms'] = anim([f(120, arm=a, armr=b, lean=l, dy=d, **H) for a, b, l, d in
                        (('high', 'down', -1, 0), ('up', 'down2', -1, 1), ('side', 'side', 0, 0), ('down', 'up', 1, 1), ('down', 'high', 1, 0), ('down2', 'up', 1, 1), ('side', 'side', 0, 0), ('up', 'down', -1, 1))])
A['dance_slide'] = anim([f(120, dx=x, arm=a, armr=b, legs=l, lean=n, **H) for x, a, b, l, n in
                         ((0, 'side', 'side', STAND, 0), (2, 'down', 'side', ((3, 0, 1), (11, 1, 1)), 1), (4, 'down', 'point', ((5, 0, 1), (13, 0, 1)), 1), (3, 'side', 'side', ((4, 1, -1), (12, 0, -1)), 0),
                          (0, 'side', 'side', ((3, 0, -1), (9, 0, -1)), 0), (-2, 'side', 'down', ((1, 1, -1), (9, 0, -1)), -1), (-4, 'point', 'down', ((-1, 0, -1), (7, 0, -1)), -1), (-3, 'side', 'side', ((0, 0, 1), (8, 1, 1)), 0))])
A['dance_robot'] = anim([f(240, arm=a, armr=b, dy=d, look=(k, 0), lean=n) for a, b, d, k, n in
                         (('robot', 'robot2', 0, 1, 0), ('robot2', 'robot', 1, 1, 1), ('robot', 'robot', 0, -2, 0), ('robot2', 'robot2', 1, -2, -1))])
A['dance_hop'] = anim([f(120, arm=a, armr=b, dy=d, legs=l, squash=s, **H) for a, b, d, l, s in
                       (('side', 'side', 1, STAND, 1), ('up', 'up', -3, ((3, 3, 1), (9, 0, 1)), 0), ('high', 'high', -5, ((1, 5, -1), (9, 2, 1)), 0), ('up', 'up', -2, ((3, 2, 1), (9, 0, 1)), 0),
                        ('side', 'side', 1, STAND, 1), ('up', 'up', -3, ((3, 0, 1), (9, 3, 1)), 0), ('high', 'high', -5, ((3, 2, -1), (11, 5, 1)), 0), ('up', 'up', -2, ((3, 0, 1), (9, 2, 1)), 0))])
A['dance_swing'] = anim([f(120, arm=a, armr=b, dx=x, dy=d, **H) for a, b, x, d in
                         (('point', None, 2, 0), ('down2', 'down2', 0, 1), ('down2', 'point', -2, 0), ('down2', 'down2', 0, 1),
                          ('point', None, 2, 0), ('down', 'point', -2, 1), ('point', None, 2, 0), ('down2', 'down2', 0, 1))])
