"""Galaxy Valley intro: 5 original scenes, 480x270 native, 10 fps.
  python intro.py stills          one key frame per scene (fast check)
  python intro.py all             every frame + GIFs
  python intro.py all 2 3         only scenes 2 and 3, then rebuild intro_full.gif
Nothing is read from Assets/Content: all shapes are drawn here."""
import math, os, random, sys
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from PIL import Image, ImageDraw
from pix import *

OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))), 'intro_v2')
FPS = 10
ease = lambda x: (lambda c: c * c * (3 - 2 * c))(min(1, max(0, x)))
LAND = (338, 193)  # where the star lands; shared by scenes 2, 3 and 5


# ------------------------------------------------------------------ 1 galaxy
def scene1(t, n):
    f = t / (n - 1)
    neb = fbm(11, 120, 4)
    v = (neb - .42) * .95 * (1 - np.abs(YY - 150 + (XX - 240) * .35) / 210)
    cx, cy, tilt = 232, 128, -.38
    dx, dy = XX - cx, YY - cy
    u = dx * math.cos(tilt) - dy * math.sin(tilt)
    w = (dx * math.sin(tilt) + dy * math.cos(tilt)) / .42
    r = np.hypot(u, w) + 1e-3
    th = np.arctan2(w, u) + f * .5
    arm = (.5 + .5 * np.cos(2 * (th - 2.5 * np.log(r / 12)))) ** 1.8
    clump = .65 + .7 * noise(31, 9, 7)
    g = np.exp(-r / 62) * (.25 + 1.05 * arm * clump) * (r < 215) + 1.1 * np.exp(-(r / 17) ** 2)
    a = ramp(np.clip(v, 0, .45) + g * .95, GALAXY, .9)
    im = img(a)
    d = ImageDraw.Draw(im)
    stars(d, 5, 260, t)
    # the seed star leaves the core and flies towards the viewer
    k = ease((f - .22) / .78)
    pos = lambda q: (cx + 150 * q ** 1.25, cy - 46 * math.sin(q * 2.2) + 150 * q ** 2.1)
    a = np.array(im)
    if k > 0:
        x, y = pos(k)
        glow(a, x, y, 14 + 44 * k, GOLD[2], .17)
        im = img(a)
        d = ImageDraw.Draw(im)
        rr = random.Random(9)
        for i in range(34):
            q = k - i * .013
            if q <= 0:
                break
            px, py = pos(q)
            s = (1 - i / 34) * (1 + 5 * k)
            c = GOLD[1] if i < 9 else GOLD[2] if i < 19 else GOLD[3] if i < 27 else GOLD[4]
            d.ellipse((px - s, py - s, px + s, py + s), fill=c)
            if i % 2 == 0:
                j = rr.uniform(-1, 1) * (4 + 9 * k)
                d.point((px + j, py - j * .6), GOLD[0])
        seed_star(d, x, y, 2 + 11 * k, f * 5)
        a = np.array(im)
    return a


# -------------------------------------------------- the valley (night and day)
NIGHTC = dict(
    far=('3a5296', '2c3f80', '7a9cd4', '5a78b8'),
    hills=(('2c4a86', '243c74', '3c60a0'), ('24507e', '1c406c', '34689a'), ('1f5472', '184460', '2f6e8a')),
    ground=pal('174460 1c506a 236074 2c7280'), river=pal('2448a0 3464c4 5c94e4 b4d8fc'),
    soil=('4a3a6a', '64508a'), crop=('2c8478', '4cb08c'), wall=('8a5a78', '603f64', 'b07c90'),
    roof=('4456a8', '323e88', '6a80d0'), window='ffd870', path='5a5c90',
    tree=('123a54', '1c5266', '2f7480'), trunk='4a3a6a', shadow='163a58',
    fore=('08123a', '0e2450', '183c6a', '2a5c86'), fence='7a5c94')
DAYC = dict(
    far=('7cc8c0', '62aeb0', 'f4fff0', 'c0e8e0'),
    hills=(('86d49a', '6cbc94', 'a4e4a4'), ('84d87c', '66bc70', 'a8ea88'), ('74cc58', '58b050', '9ce46c')),
    ground=pal('4cae38 5cc03c 74d048 92de5c'), river=pal('5a9cf0 7cbcfa a4dcff f0fcff'),
    soil=('d08c48', 'f0bc5c'), crop=('3c9a34', '8cdc4c'), wall=('f0b878', 'c08058', 'ffe0a8'),
    roof=('d8584c', 'a83c48', 'f48c6c'), window='fff6c8', path='f4d07c',
    tree=('1c7440', '34984c', '6cc85c'), trunk='a86c50', shadow='46a03c',
    fore=('0c3a34', '1c6438', '3c9c3c', '84d44c'), fence='d49860')


def river_c(y):
    q = (y - 168) / 102
    return 236 + 44 * np.sin(q * 5.2 + .5) * (.35 + q) - 30 * q, 2.5 + 30 * q ** 1.5


def house(d, x, y, c, lit):
    w, ws, wl = (rgb(k) for k in c['wall'])
    ro, rs, rl = (rgb(k) for k in c['roof'])
    d.rectangle((x - 1, y - 15, x + 35, y + 1), fill=INK)
    d.rectangle((x, y - 15, x + 21, y), fill=w)
    d.rectangle((x + 22, y - 15, x + 34, y), fill=ws)
    for i in range(3):
        d.line((x, y - 11 + i * 4, x + 21, y - 11 + i * 4), fill=ws)
    d.line((x, y - 14, x, y), fill=wl)
    # gambrel barn-house roof with a round loft window
    d.polygon([(x - 5, y - 13), (x + 1, y - 26), (x + 11, y - 33), (x + 27, y - 33), (x + 36, y - 26), (x + 40, y - 13)], fill=INK)
    d.polygon([(x - 3, y - 14), (x + 2, y - 25), (x + 11, y - 32), (x + 20, y - 25), (x + 24, y - 14)], fill=ro)
    d.polygon([(x + 12, y - 32), (x + 27, y - 32), (x + 35, y - 25), (x + 38, y - 14), (x + 25, y - 14), (x + 21, y - 25)], fill=rs)
    for i in range(3):
        d.line((x + 15 + i * 4, y - 29 + i * 5, x + 30 + i * 2, y - 29 + i * 5), fill=ro)
    d.line((x + 2, y - 25, x + 11, y - 32), fill=rl)
    d.line((x + 12, y - 32, x + 26, y - 32), fill=rl)
    win = rgb(c['window'])
    d.ellipse((x + 7, y - 26, x + 13, y - 20), fill=INK)
    d.ellipse((x + 8, y - 25, x + 12, y - 21), fill=win)
    d.rectangle((x + 2, y - 11, x + 8, y - 5), fill=INK)
    d.rectangle((x + 3, y - 10, x + 7, y - 6), fill=win)
    d.line((x + 5, y - 10, x + 5, y - 6), fill=ws)
    d.rectangle((x + 12, y - 11, x + 18, y), fill=INK)
    d.rectangle((x + 13, y - 10, x + 17, y), fill=ws)
    d.rectangle((x + 26, y - 10, x + 31, y - 5), fill=INK)
    d.rectangle((x + 27, y - 9, x + 30, y - 6), fill=win)
    d.rectangle((x + 27, y - 40, x + 32, y - 31), fill=INK)
    d.rectangle((x + 28, y - 39, x + 31, y - 32), fill=ws)


def plot(d, x, y, w, h, c, seed, crop=True):
    """Ploughed bed in slight perspective."""
    r = random.Random(seed)
    s, sl = rgb(c['soil'][0]), rgb(c['soil'][1])
    d.polygon([(x + 5, y), (x + w - 5, y), (x + w, y + h), (x, y + h)], fill=s)
    for j in range(2, h, 4):
        k = 5 * (1 - j / h)
        d.line((x + k + 1, y + j, x + w - k - 1, y + j), fill=sl)
        if crop:
            for i in range(int(k) + 3, w - int(k) - 2, 5):
                g = r.randint(1, 3)
                d.line((x + i, y + j, x + i, y + j - g), fill=rgb(c['crop'][0]))
                d.point((x + i - 1, y + j - g), rgb(c['crop'][1]))
                d.point((x + i + 1, y + j - g), rgb(c['crop'][1]))


def bumps(items, base):
    """Rolling skyline from a few wide round hills."""
    x = np.arange(W)
    y = np.full(W, float(base))
    for cx, top, half in items:
        q = np.clip(np.abs(x - cx) / half, 0, 1)
        y = np.minimum(y, base - (base - top) * np.cos(q * math.pi / 2) ** 1.35)
    return y


HILLS = (([(20, 124, 120), (150, 112, 110), (262, 136, 90), (440, 116, 130)], 172),
         ([(86, 142, 130), (236, 150, 100), (368, 138, 120), (490, 146, 90)], 182),
         ([(0, 160, 110), (176, 166, 120), (300, 170, 90), (436, 160, 120)], 190))


def hills(im, c, dy=0, trees=True):
    """Far massif and three layers of rolling hills with round trees."""
    d = ImageDraw.Draw(im)
    r = random.Random(77)
    a, b, s, ss = (rgb(q) for q in c['far'])
    for cx, top, half, dep in ((92, 98, 120, 7), (470, 92, 120, 9), (330, 56, 168, 24)):
        peak(d, r, cx, top + dy, half, 178 + dy, a, b, s, ss, dep)
    a = np.array(im)
    streak = noise(101, 26, 9)   # slanted rock planes
    streak = streak[YY.astype(int), np.clip(XX + (YY - 100) * np.where(XX < 330, .8, -.8), 0, W - 1).astype(int)]
    lit, sh = c['far'][0], c['far'][1]
    mid = tuple((np.array(rgb(lit)) * .5 + np.array(rgb(sh)) * .5).astype(int))
    a[np.all(a == rgb(lit), 2) & (streak > .6)] = mid
    a[np.all(a == rgb(sh), 2) & (streak < .36)] = mid
    im = img(a)
    tc, tr, shd = [rgb(q) for q in c['tree']], rgb(c['trunk']), rgb(c['shadow'])
    for i, ((items, base), cols) in enumerate(zip(HILLS, c['hills'])):
        m, dk, li = (rgb(q) for q in cols)
        fl = bumps([(x, y + dy, h) for x, y, h in items], base + dy)
        line = fl.astype(int)
        a = np.array(im)
        dep = YY - line[None, :]
        a[dep >= 0] = m
        n = noise(110 + i, 74, 15)
        slope = np.gradient(fl)[None, :]
        a[(dep > 4) & (n + slope * .22 > .66)] = dk          # soft shaded folds, right-facing side
        a[(dep >= 0) & (dep < 2 + 3 * n) & (slope < .05)] = li
        im = img(a)
        d = ImageDraw.Draw(im)
        if not trees:
            continue
        groups = [(r.randrange(W), r.randint(3, 8)) for _ in range(9 + i * 2)]
        pts = []
        for gx, k in groups:
            for _ in range(k):
                x = int(gx + r.gauss(0, 13))
                if 0 <= x < W:
                    pts.append((line[x] + r.randint(5, 24), x))
        for y, x in sorted(pts):
            ball_tree(d, x, y, 2 + i * .7, tc, tr, dk)
    return im


def valley(sky, c, t, lit=True):
    """Hills, woods, river and farm over a given sky. Same geometry for night and dawn."""
    r = random.Random(78)
    im = hills(img(sky), c)
    d = ImageDraw.Draw(im)
    # valley floor
    a = np.array(im)
    line = bumps([(60, 176, 150), (250, 182, 120), (420, 177, 150)], 188).astype(int)
    floor = YY >= line[None, :]
    v = (YY - 175) / 95 * .5 + (noise(41, 84, 13) - .5) * .75 + .3
    a[floor] = ramp(v, c['ground'], .55)[floor]
    cx, hw = river_c(np.maximum(YY, 168))
    wob = 2 * (noise(55, 12, 6) - .5)
    dist = np.abs(XX - cx) - hw - wob
    riv = (dist < 0) & (YY > line[None, :] + 1)
    bank = (dist >= 0) & (dist < 1.6 + hw * .06) & (YY > line[None, :] + 1)
    a[bank] = rgb(c['soil'][0])
    stripes = noise(66, 16, 2.2)
    shift = np.roll(stripes, t % W, axis=1)
    a[riv] = ramp(.12 + shift * .72, c['river'], .15)[riv]
    im = img(a)
    d = ImageDraw.Draw(im)
    # farm on the left bank
    p = rgb(c['path'])
    for i in range(46):
        x, y = 116 + 5 * math.sin(i / 8) - i * .5, 199 + i * 1.5
        d.ellipse((x - 2 - i * .07, y - 1, x + 2 + i * .07, y + 1), fill=p)
    plot(d, 34, 203, 58, 19, c, 1)
    plot(d, 136, 207, 48, 17, c, 2)
    plot(d, 22, 229, 68, 22, c, 3)
    house(d, 100, 199, c, lit)
    fc = rgb(c['fence'])
    for x in range(20, 98, 8):
        d.line((x, 194, x, 199), fill=fc)
    d.line((20, 196, 97, 196), fill=fc)
    # loose trees and flowers on the right bank
    tc, tr, shd = [rgb(k) for k in c['tree']], rgb(c['trunk']), rgb(c['shadow'])
    for x, y, w, h in ((420, 192, 13, 11), (446, 200, 16, 14), (292, 186, 8, 7), (392, 184, 9, 8), (20, 190, 12, 10), (66, 186, 9, 8)):
        ball_tree(d, x, y + h + 3, int(w * .66), tc, tr, shd)
    for _ in range(170):
        x, y = r.randrange(W), r.randint(196, 262)
        if a[y, x].tolist() in c['ground'].tolist():
            d.line((x, y, x + r.choice((-1, 1)), y - 2), fill=tuple(int(q) for q in c['ground'][r.choice((0, 3))]))
    return im


def foreground(d, c, sway=0):
    """Leafy frame in both lower corners, every leaf drawn."""
    r = random.Random(4)
    cols = [rgb(q) for q in c['fore']]
    for x, y, w, h in ((-8, 214, 24, 30), (482, 206, 26, 34), (2, 246, 38, 30), (470, 242, 44, 34), (52, 268, 34, 18), (416, 270, 34, 16)):
        leaves(d, r, x, y, w, h, cols)
    grass(d, r, 0, W, lambda x: 270, 110, cols[1:3], (4, 11), sway)


def night_sky(t, horizon=170):
    v = (YY / horizon) ** 1.5 * .92
    band = np.exp(-((YY - 66 + (XX - 240) * .22) / 30) ** 2) * (fbm(71, 60, 4) - .28) * .95
    a = ramp(v + np.clip(band, 0, 1), NIGHT, .9)
    im = img(a)
    stars(ImageDraw.Draw(im), 12, 210, t, 150)
    return np.array(im)


# --------------------------------------------------------- 2 star over valley
def scene2(t, n):
    f = t / (n - 1)
    c = NIGHTC
    im = valley(night_sky(t), c, t)
    d = ImageDraw.Draw(im)
    for i in range(7):  # chimney smoke
        q = (i + (t % 10) / 10) / 7
        x, y, s = 130 + 9 * q * q + 2 * math.sin(q * 6 + t / 8), 158 - 34 * q, 1 + 2.6 * q
        if q < .9:
            d.ellipse((x - s, y - s, x + s, y + s), fill=rgb('5a78b8' if q < .5 else '3c60a0'))
    a = np.array(im)
    glow(a, 112, 190, 26, GOLD[2], .12, 3)
    k = (f - .12) / .56
    hit = (f - .68) / .32
    if 0 < k < 1:
        pos = lambda q: (52 + (LAND[0] - 52) * q, -14 + (LAND[1] + 14) * q ** 1.18)
        x, y = pos(k)
        glow(a, x, y, 40, GOLD[2], .13)
        im = img(a)
        d = ImageDraw.Draw(im)
        for i in range(60, 0, -1):
            q = k - i * .007
            if q > 0:
                px, py = pos(q)
                s = 3.4 * (1 - i / 60)
                col = GOLD[1] if i < 14 else GOLD[2] if i < 30 else GOLD[3] if i < 45 else rgb('7a4c9f')
                d.ellipse((px - s, py - s, px + s, py + s), fill=col)
        seed_star(d, x, y, 5, t * .7)
        a = np.array(im)
    elif hit >= 0:
        x, y = LAND
        pulse = max(0, 1 - hit * 2.2)
        if pulse > .75:
            tint(a, np.ones((H, W), bool), GOLD[0], .55)
        glow(a, x, y, 38 + 80 * pulse, GOLD[2], .2, 4, .62)
        beam = (np.abs(XX - x) < (3 + 5 * pulse) * (.25 + .75 * YY / y)) & (YY < y)
        light_up(a, beam, GOLD[1], .5)
        ring = np.abs(np.hypot(XX - x, (YY - y) / .35) - 90 * ease(hit * 1.6)) < 1.6
        if hit < .6:
            tint(a, ring & (YY > 176), GOLD[1], .7)
        im = img(a)
        d = ImageDraw.Draw(im)
        d.ellipse((x - 5, y - 2, x + 5, y + 2), fill=GOLD[1])
        d.ellipse((x - 3, y - 1, x + 3, y + 1), fill=GOLD[0])
        a = np.array(im)
    im = img(a)
    foreground(ImageDraw.Draw(im), c)
    return np.array(im)


# ------------------------------------------------------------- 3 the witness
def outlined(dst, spr, x, y, rim):
    """Paste a sprite with a 1px ink outline and a warm rim on the side facing the light."""
    s = np.array(spr)
    m = s[..., 3] > 0
    p = np.pad(m, 1)
    edge = m & ~p[1:-1, 2:]
    s[edge, :3] = rim
    o = (p[:-2, 1:-1] | p[2:, 1:-1] | p[1:-1, :-2] | p[1:-1, 2:]) & ~m
    s[o] = (*INK, 255)
    spr = Image.fromarray(s, 'RGBA')
    dst.paste(spr, (x, y), spr)


def traveller(t):
    """Back view: short copper hair, sage poncho, long mustard scarf, lantern."""
    im = Image.new('RGBA', (110, 100))
    d = ImageDraw.Draw(im)
    w = lambda i: math.sin(i * .55 - t * .7) * (i * .26)
    for i in range(24, -1, -1):  # scarf tail, streaming left
        x, y = 48 - i * 1.6, 41 + w(i) + i * .12
        d.rectangle((x - 1, y - 3, x + 1, y + 3 - i * .04), fill=rgb('b8702c' if i % 7 < 1 else 'e0a03c'))
        d.point((x, y - 3), rgb('ffd270'))
        d.line((x - 1, y + 3, x + 1, y + 3), fill=rgb('b8702c'))
    d.rectangle((47, 76, 53, 90), fill=rgb('3c3560'))   # legs
    d.rectangle((57, 76, 63, 90), fill=rgb('3c3560'))
    d.rectangle((47, 84, 53, 92), fill=rgb('6a3c38'))
    d.rectangle((57, 84, 63, 92), fill=rgb('6a3c38'))
    d.line((47, 84, 53, 84), fill=rgb('8f5648'))
    d.line((57, 84, 63, 84), fill=rgb('8f5648'))
    d.polygon([(68, 52), (80, 58), (79, 62), (66, 60)], fill=rgb('4c7a74'))  # arm
    d.rectangle((79, 58, 82, 62), fill=rgb('e8a880'))
    d.polygon([(46, 42), (64, 42), (71, 54), (74, 75), (66, 79), (56, 77), (45, 79), (36, 75), (39, 54)], fill=rgb('4c7a74'))
    d.polygon([(46, 42), (52, 42), (47, 58), (45, 78), (36, 75), (39, 54)], fill=rgb('35585f'))
    d.polygon([(60, 44), (64, 44), (70, 55), (72, 74), (66, 76), (65, 58)], fill=rgb('6f9c84'))
    for x in range(38, 73, 5):  # woven hem
        y = 70 + (abs(x - 55) < 10)
        d.polygon([(x, y), (x + 2, y - 3), (x + 4, y)], fill=rgb('e0a03c'))
    d.line((55, 50, 54, 68), fill=rgb('35585f'))
    d.ellipse((42, 15, 68, 41), fill=rgb('a04a38'))  # hair
    d.polygon([(42, 28), (68, 28), (69, 38), (64, 43), (59, 40), (55, 44), (50, 40), (45, 43), (41, 37)], fill=rgb('a04a38'))
    d.ellipse((42, 16, 55, 38), fill=rgb('7a3438'))
    d.ellipse((46, 16, 68, 39), fill=rgb('a04a38'))
    d.arc((49, 18, 66, 34), 285, 20, fill=rgb('dc7a48'), width=2)
    for x, y, k in ((50, 27, 8), (56, 30, 9), (62, 29, 8)):
        d.line((x, y, x - 1, y + k), fill=rgb('7a3438'))
    d.line((55, 15, 52, 11), fill=rgb('a04a38'), width=2)
    d.rectangle((45, 40, 66, 46), fill=rgb('e0a03c'))
    d.line((46, 40, 65, 40), fill=rgb('ffd270'))
    d.line((45, 46, 66, 46), fill=rgb('b8702c'))
    # lantern
    d.line((81, 62, 81, 65), fill=rgb('8a6a50'))
    d.rectangle((77, 65, 85, 67), fill=rgb('6a4a50'))
    d.rectangle((78, 68, 84, 75), fill=GOLD[1])
    d.rectangle((80, 69, 82, 74), fill=GOLD[0])
    d.rectangle((77, 76, 85, 77), fill=rgb('6a4a50'))
    return im


def fox(t):
    """Sitting fox companion, back view, tail sweeping."""
    im = Image.new('RGBA', (52, 44))
    d = ImageDraw.Draw(im)
    s = math.sin(t * .35) * 3
    o, dk, cr = rgb('d8743c'), rgb('a04a38'), rgb('ffe3c4')
    for i in range(18):
        q = i / 17
        x, y, r = 21 - 15 * q, 37 - 9 * q * q + s * q, 2.5 + 3.2 * math.sin(q * 2.6)
        d.ellipse((x - r, y - r, x + r, y + r), fill=cr if q > .74 else dk)
        if q < .74:
            d.ellipse((x - r + 1, y - r, x + r - 1, y + r - 2), fill=o)
    d.ellipse((19, 19, 37, 41), fill=o)
    d.ellipse((19, 21, 27, 41), fill=dk)
    d.polygon([(20, 16), (20, 4), (27, 9)], fill=dk)
    d.polygon([(36, 16), (37, 4), (30, 9)], fill=dk)
    d.polygon([(22, 14), (22, 8), (26, 11)], fill=o)
    d.ellipse((20, 8, 37, 23), fill=o)
    d.ellipse((20, 11, 26, 22), fill=dk)
    return im


def scene3(t, n):
    f = t / (n - 1)
    c = NIGHTC
    a = night_sky(t + 40, 210)
    im = img(a)
    r = random.Random(15)
    im = hills(im, c, 38)
    a = np.array(im)
    # light column from the landing place
    lx, ly = 352, 212
    p = .5 + .5 * math.sin(t * .5)
    glow(a, lx, ly, 100 + 6 * p, rgb('f0842c'), .1, 4, .7)
    glow(a, lx, ly, 44 + 4 * p, GOLD[1], .2, 3, .7)
    for wd, k in ((15, .2), (8, .3), (3, .6)):
        m = (np.abs(XX - lx) < wd * (.25 + .75 * YY / ly)) & (YY < ly)
        light_up(a, m, GOLD[2] if wd > 3 else GOLD[1], k)
    light_up(a, np.hypot(XX - lx, (YY - ly) / .28) < 19 + 2 * p, GOLD[1], .7)
    im = img(a)
    d = ImageDraw.Draw(im)
    rr = random.Random(3)
    for i in range(26):
        x, sp, ph = rr.uniform(-34, 34), rr.uniform(.5, 1.2), rr.random()
        q = (ph + f * sp) % 1
        d.point((lx + x * (1 - q * .4), ly - 130 * q), GOLD[0] if q < .5 else GOLD[2])
    # near hill
    hx = np.arange(W)
    top = (196 + 58 * ((hx - 140) / 250.) ** 2 + 3 * noise(19, 26, 1, W, 1)[0]).astype(int)
    a = np.array(im)
    dep = YY - top[None, :]
    m = dep >= 0
    tex = fbm(23, 26, 3)
    a[m] = ramp(.62 - dep / 70 + (tex - .5) * .8, pal('08123a 0e2450 143460 1f4c74'), .5)[m]
    im = img(a)
    d = ImageDraw.Draw(im)
    sway = round(math.sin(t * .45))
    grass(d, r, 0, W, lambda x: top[x], 330, [rgb('143460'), rgb('1f4c74'), rgb('2f7480')], (3, 9), -sway)
    grass(d, r, 170, 330, lambda x: top[x], 46, [GOLD[3], rgb('8a7a58')], (3, 7), -sway)
    outlined(im, fox(t), 176, int(top[204]) - 39, GOLD[2])
    outlined(im, traveller(t), 84, int(top[140]) - 90, GOLD[2])
    a = np.array(im)
    glow(a, 165, int(top[140]) - 19, 27 + p * 2, GOLD[2], .11, 3)
    im = img(a)
    d = ImageDraw.Draw(im)
    grass(d, random.Random(8), 118, 226, lambda x: top[x] + 5, 60, [rgb('143460'), rgb('1f4c74')], (3, 7), -sway)
    return np.array(im)


# ---------------------------------------------------------- 4 the seed sprouts
def leaf(d, x, y, size, side, up=.55):
    if size < 1:
        return
    tip = (x + side * size, y - size * up)
    d.polygon([(x, y), (x + side * size * .28, y - size * .62), (x + side * size * .75, y - size * .78), tip,
               (x + side * size * .7, y - size * .12)], fill=rgb('2d6c5a'))
    if size > 3:
        d.polygon([(x, y - 1), (x + side * size * .3, y - size * .55), (x + side * size * .72, y - size * .7), tip], fill=rgb('7cbc62'))
        d.line((x + side * size * .3, y - size * .52, x + side * size * .7, y - size * .66), fill=rgb('c8ec84'))
        d.line((x, y, *tip), fill=rgb('3d8a5c'))


def scene4(t, n):
    f = t / (n - 1)
    cx, cy = 240, 206
    p = .5 + .5 * math.sin(t * .6)
    grow = ease((f - .22) / .5)
    bloom = ease((f - .68) / .22)
    sy = cy - 14 - 80 * grow
    R = 150 + 26 * bloom + 5 * p
    light = np.clip(1 - np.hypot(XX - cx, (YY - (cy - 34 * grow)) * 1.15) / R, 0, 1)
    a = ramp(.06 + light * .74 + (fbm(81, 70, 3) - .5) * .3 * light, fine(pal('0c0c2c 141650 1f2874 34409a 5a4cb0 8a5cc4 c474c8 f49cb0'), 2), 0)
    ang = np.arctan2(YY - sy, XX - cx) + t * .02   # slow rays
    far = np.hypot(XX - cx, YY - sy)
    for reach, edge in ((95, .5), (150, .62), (215, .74), (300, .85)):   # rays thin out in steps
        light_up(a, (np.cos(ang * 9) > edge) & (far < reach * (.45 + .55 * bloom)), rgb('ff9a5a'), .07 + .05 * bloom)
    im = img(a)
    d = ImageDraw.Draw(im)
    stars(d, 44, 90, t, 120)
    # grass wall behind the crater
    r = random.Random(6)
    back = ridge(17, 180, 10, 90, 3)
    for x in range(W):
        d.line((x, back[x], x, H), fill=rgb('143460'))
    for i in range(420):
        x = r.randrange(W)
        q = max(0, 1 - abs(x - cx) / 210)
        g = [rgb('184460'), rgb('1f5c70'), rgb('2c8478'), rgb('4cae38'), rgb('92de5c')]
        j = min(4, int(q * 3.4 + r.random() * 1.6))
        h = r.randint(7, 20)
        l = r.choice((-3, -2, 2, 3))
        d.line((x, back[x] + 4, x + l * .4, back[x] - h * .55), fill=g[max(0, j - 1)])
        d.line((x + l * .4, back[x] - h * .55, x + l, back[x] - h), fill=g[j])
    # crater: rim, bowl, lit soil
    a = np.array(im)
    e = np.hypot((XX - cx) / 178, (YY - 219) / 46) + (noise(27, 14, 8) - .5) * .07
    soil = pal('1c1230 32203f 4e2f48 7a4638 a8603c dc8a44 ffc870')
    lit = np.clip(1 - np.hypot(XX - cx, (YY - cy - 6) * 2.1) / 190, 0, 1)
    ground = YY >= back[None, :] + 14
    a[ground & (e >= 1.13)] = ramp(.2 + lit * .5 + (fbm(91, 20, 3) - .5) * .5, pal('0e2450 143460 1c506a 2c7280 3c9a64'), .6)[ground & (e >= 1.13)]
    rim = e < 1.13
    clod = (noise(37, 7, 4) - .5) * .42
    a[rim] = ramp(.36 + lit * .5 + clod * .7 + (e < .97) * .12, soil, .5)[rim]
    bowl = e < .9
    wall = np.clip((e - .52) / .38, 0, 1) * np.where(YY < 219, .5, .22)   # steep inner side falls into shadow
    a[bowl] = ramp(.1 + lit * (.8 + .08 * p) - wall + clod * .55, soil, .5)[bowl]
    im = img(a)
    d = ImageDraw.Draw(im)
    for i in range(22):  # stones around the bowl, lit on the side facing the seed
        th = r.uniform(0, 6.28)
        q = r.uniform(.94, 1.1)
        x, y, s = cx + math.cos(th) * 178 * q, 219 + math.sin(th) * 46 * q, r.uniform(2.5, 7)
        if y > 266 or abs(x - cx) < 60:
            continue
        side = 1 if x < cx else -1
        d.ellipse((x - s * 1.3 - 1, y - s - 1, x + s * 1.3 + 1, y + s * .8 + 1), fill=INK)
        d.ellipse((x - s * 1.3, y - s, x + s * 1.3, y + s * .8), fill=rgb('4c3a62'))
        d.ellipse((x - s * .9 + side * s * .35, y - s * .9, x + s * .7 + side * s * .35, y + s * .2), fill=rgb('8a6a84'))
        d.line((x + side * s * .4 - 1, y - s * .6, x + side * s * .4 + 1, y - s * .6), fill=GOLD[1])
    # mound + seed
    d.ellipse((cx - 30, cy + 2, cx + 30, cy + 17), fill=rgb('dc8a44'))
    d.ellipse((cx - 23, cy + 2, cx + 21, cy + 11), fill=rgb('ffc870'))
    a = np.array(im)
    glow(a, cx, cy - 4, 46 + 5 * p, GOLD[1], .16, 3)
    im = img(a)
    d = ImageDraw.Draw(im)
    if grow > 0:  # stem and leaves
        bend = lambda q: cx + 5 * math.sin(q * 3.1) * grow + math.sin(t * .3) * q * 1.6
        pts = [(bend(i / 30), cy - 4 - (cy - 4 - sy) * i / 30) for i in range(31)]
        d.line(pts, fill=rgb('1f4a50'), width=5)
        d.line(pts, fill=rgb('3d8a5c'), width=3)
        d.line([(x - 1, y) for x, y in pts], fill=rgb('7cbc62'))
        for q, side, sz in ((.26, -1, 27), (.36, 1, 29), (.52, -1, 21), (.6, 1, 19)):
            i = int(q * 30)
            leaf(d, *pts[i], sz * ease((grow - q * .55) / .45), side)
    seed_star(d, cx, cy - 1, 13)
    d.ellipse((cx - 20, cy + 6, cx + 20, cy + 15), fill=rgb('a8603c'))
    d.ellipse((cx - 14, cy + 7, cx + 14, cy + 11), fill=rgb('dc8a44'))
    if grow > .55:  # star blossom
        x = cx + 5 * math.sin(3.1) * grow + math.sin(t * .3) * 1.6
        s = 3 + 5 * ease((grow - .55) / .45) + 13 * bloom
        if bloom > 0:
            d.polygon(star_poly(x, sy, s + 5 * bloom, .63, .5), fill=rgb('b565b0'))
            d.polygon(star_poly(x, sy, s + 3 * bloom, .63, .46), fill=rgb('ec8fb0'))
        seed_star(d, x, sy, s)
    rr = random.Random(2)
    for i in range(48):  # rising motes
        x0, sp, ph = rr.gauss(0, 70), rr.uniform(.6, 1.6), rr.random()
        q = (ph + f * sp) % 1
        x, y = cx + x0 + 5 * math.sin(q * 9 + i), 212 - 190 * q
        c = GOLD[0] if q < .35 else GOLD[1] if q < .6 else GOLD[2] if q < .85 else GOLD[3]
        d.point((x, y), c)
        if i % 4 == 0 and q < .7:
            for u, v in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                d.point((x + u, y + v), GOLD[2])
    return np.array(im)


# --------------------------------------------------------- 5 sunrise and title
GLYPH = dict(
    G=(20, [(5, 0), (16, 0), (20, 4), (20, 9), (14, 9), (14, 6), (8, 6), (6, 8), (6, 19), (8, 21), (14, 21), (14, 17), (11, 17), (11, 12), (20, 12), (20, 23), (16, 27), (5, 27), (0, 22), (0, 5)], None),
    A=(21, [(0, 27), (6, 0), (15, 0), (21, 27), (15, 27), (14, 22), (7, 22), (6, 27)], [(8.3, 16.5), (12.7, 16.5), (10.5, 6.5)]),
    L=(17, [(0, 0), (6, 0), (6, 21), (17, 21), (17, 27), (0, 27)], None),
    X=(21, [(0, 0), (7, 0), (10.5, 8), (14, 0), (21, 0), (14, 13.5), (21, 27), (14, 27), (10.5, 19), (7, 27), (0, 27), (7, 13.5)], None),
    Y=(21, [(0, 0), (7, 0), (10.5, 10), (14, 0), (21, 0), (13.5, 16), (13.5, 27), (7.5, 27), (7.5, 16)], None),
    V=(21, [(0, 0), (6.5, 0), (10.5, 18), (14.5, 0), (21, 0), (14.5, 27), (6.5, 27)], None),
    E=(17, [(0, 0), (17, 0), (17, 6), (6, 6), (6, 11), (14, 11), (14, 16), (6, 16), (6, 21), (17, 21), (17, 27), (0, 27)], None))


def word(text, sc, bands, light, side, ink):
    gap = 4
    wd = int(sum(GLYPH[c][0] * sc + gap for c in text)) + 14
    h = int(27 * sc)
    m = Image.new('1', (wd, h + 16))
    d = ImageDraw.Draw(m)
    x = 6
    for i, c in enumerate(text):
        w, pol, hole = GLYPH[c]
        y = 5 + (i % 2)
        d.polygon([(x + a * sc, y + b * sc) for a, b in pol], fill=1)
        if hole:
            d.polygon([(x + a * sc, y + b * sc) for a, b in hole], fill=0)
        x += w * sc + gap
    m = np.array(m)
    sh = lambda k, dx, dy: np.roll(np.roll(k, dy, 0), dx, 1)
    ext = m.copy()
    for i in range(1, 5):
        ext |= sh(m, 0, i)
    ol = ext.copy()
    for _ in range(2):
        ol = ol | sh(ol, 1, 0) | sh(ol, -1, 0) | sh(ol, 0, 1) | sh(ol, 0, -1)
    out = np.zeros((*m.shape, 4), np.uint8)
    out[ol] = (*ink, 255)
    out[ext] = (*side, 255)
    yy = np.mgrid[0:m.shape[0], 0:m.shape[1]][0]
    band = np.clip((yy - 5) * len(bands) // h, 0, len(bands) - 1)
    out[m] = np.concatenate([np.array(bands, np.uint8)[band], np.full((*m.shape, 1), 255, np.uint8)], 2)[m]
    out[m & ~sh(m, 0, 1)] = (*light, 255)
    out[m & ~sh(m, 1, 0)] = (*light, 255)
    return Image.fromarray(out, 'RGBA')


def logo():
    a = word('GALAXY', 1.5, [rgb(k) for k in ('fff2c0', 'ffe58a', 'ffc04a', 'f79a3a')], GOLD[0], rgb('a8443a'), rgb('2a1648'))
    b = word('VALLEY', 1.5, [rgb(k) for k in ('d8f494', 'a9d862', '6cba58', '3d9a5c')], rgb('f4ffd0'), rgb('23605a'), rgb('2a1648'))
    im = Image.new('RGBA', (max(a.width, b.width) + 4, a.height + b.height + 8))
    im.paste(a, ((im.width - a.width) // 2, 18), a)
    im.paste(b, ((im.width - b.width) // 2, 18 + a.height - 6), b)
    d = ImageDraw.Draw(im)
    x = im.width // 2
    d.ellipse((x - 1, 16, x + 1, 22), fill=rgb('3d8a5c'))
    leaf(d, x, 22, 14, -1)
    leaf(d, x, 22, 14, 1)
    seed_star(d, x, 10, 8)
    return im


def star_tree(d, r, x, y, t):
    """The blossom has become a tree in the field where the star fell."""
    d.polygon([(x - 6, y + 1), (x - 3, y - 26), (x + 2, y - 26), (x + 6, y + 1)], fill=rgb('5a3440'))
    d.polygon([(x - 4, y), (x - 2, y - 26), (x - 1, y - 26), (x - 1, y)], fill=rgb('995c40'))
    leaves(d, r, x, y - 31, 26, 20, [rgb(k) for k in ('8a3c94', 'cc64b0', 'f49cc8', 'ffd8e0')])
    for i, (u, v) in enumerate(((-14, -32), (-3, -43), (11, -38), (15, -31), (-5, -26), (4, -30))):
        s = 2.6 if (t // 3 + i) % 6 else 3.6
        d.polygon(star_poly(x + u, y + v, s + 1.4), fill=GOLD[3])
        d.polygon(star_poly(x + u, y + v, s), fill=GOLD[0])


def scene5(t, n):
    f = t / (n - 1)
    c = DAYC
    sun = (111, 126 - 32 * ease(f / .7))
    v = (YY / 165) ** 1.05 * .9 - .02 + .22 * np.exp(-(np.hypot(XX - sun[0], (YY - sun[1]) * 1.3) / 110) ** 2)
    sky = ramp(v, DAWN, .85)
    im = img(sky)
    d = ImageDraw.Draw(im)
    stars(d, 12, 34, t, 34, ('5a90f4', '7cb4fa', 'b4dcff', 'fff6cc'))
    a = np.array(im)
    glow(a, *sun, 62, rgb('fff2c0'), .3, 3)
    im = img(a)
    d = ImageDraw.Draw(im)
    d.ellipse((sun[0] - 19, sun[1] - 19, sun[0] + 19, sun[1] + 19), fill=rgb('fff8d8'))
    cc = [rgb(k) for k in ('fff6e4', 'd4dcec', 'ffffff')]
    for i, (x, y, w, sp) in enumerate(((-6, 58, 84, .5), (392, 40, 74, .5), (120, 30, 46, .3), (346, 92, 60, .3), (30, 100, 40, .2))):
        cumulus(d, 40 + i, x + int(t * sp), y, w, cc)
    im = valley(np.array(im), c, t, False)
    d = ImageDraw.Draw(im)
    star_tree(d, random.Random(31), LAND[0], LAND[1] + 8, t)
    rr = random.Random(5)
    for i in range(30):  # petals drifting from the tree
        q = (rr.random() + f * rr.uniform(.7, 1.3)) % 1
        x, y = LAND[0] + rr.uniform(-20, 20) + 95 * q, LAND[1] - 26 + 66 * q + 5 * math.sin(q * 11 + i)
        d.line((x, y, x + 1, y), fill=rgb('ffc7c8' if i % 3 else 'ec8fb0'))
    b = (t // 2) % 4
    for i in range(5):  # birds
        x, y = -40 + 330 * f + i * 13 - (i % 2) * 5, 104 - 34 * f + (i * 7) % 15
        w = (2, 1, -1, 1)[(b + i) % 4]
        d.line((x - 3, y - w, x, y), fill=rgb('2c4a86'))
        d.line((x, y, x + 3, y - w), fill=rgb('2c4a86'))
    foreground(d, c, round(math.sin(t * .4)))
    k = (f - .3) / .22
    if k > 0:
        L = logo()
        y = int(14 - 130 * (1 - ease(k)) + (4 * math.sin((k - 1) * 5) * math.exp(-(k - 1) * 2.2) if k > 1 else 0))
        im.paste(L, ((W - L.width) // 2, y), L)
    return np.array(im)


SCENES = [(scene1, 40, .8), (scene2, 44, .5), (scene3, 40, .5), (scene4, 52, .9), (scene5, 56, .95)]


def render(job):
    s, t = job
    fn, n, _ = SCENES[s]
    a = fn(t, n)
    k = min(1, (t + 1) / 6) if s else min(1, (t + 1) / 8)
    if s < len(SCENES) - 1:
        k = min(k, (n - t) / 6)
    return s, t, dissolve(a, k)


def save_gif(frames, path, scale):
    ims = [img(f) for f in frames]
    src = Image.new('RGB', (W, H * len(ims[::6])))  # one palette for the clip: colours never flicker
    for i, m in enumerate(ims[::6]):
        src.paste(m, (0, i * H))
    p = src.quantize(256, dither=0)
    out = [m.quantize(palette=p, dither=0).resize((W * scale, H * scale), 0) for m in ims]
    out[0].save(path, save_all=True, append_images=out[1:], duration=1000 // FPS, loop=0, optimize=False)


def main():
    mode = sys.argv[1] if len(sys.argv) > 1 else 'stills'
    os.makedirs(OUT, exist_ok=True)
    if mode == 'stills':
        jobs = [(s, int((n - 1) * k)) for s, (_, n, k) in enumerate(SCENES)]
    else:
        todo = [int(q) - 1 for q in sys.argv[2:]] or list(range(len(SCENES)))
        jobs = [(s, t) for s in todo for t in range(SCENES[s][1])]
    with ProcessPoolExecutor(min(6, os.cpu_count() or 2)) as ex:
        res = list(ex.map(render, jobs, chunksize=1 if mode == 'stills' else 4))
        if mode == 'stills':
            for s, t, a in res:
                img(a).save(f'{OUT}/scene{s + 1}.png')
                img(a).resize((W * 3, H * 3), 0).save(f'{OUT}/preview_scene{s + 1}.png')
            return
        clips = {s: [a for q, _, a in res if q == s] for s in todo}
        for s, c in clips.items():
            os.makedirs(f'{OUT}/frames/scene{s + 1}', exist_ok=True)
            for t, a in enumerate(c):
                img(a).save(f'{OUT}/frames/scene{s + 1}/{t:03}.png')
        fs = [ex.submit(save_gif, c, f'{OUT}/scene{s + 1}.gif', 2) for s, c in clips.items()]
        every = [clips[s][t] if s in clips else np.array(Image.open(f'{OUT}/frames/scene{s + 1}/{t:03}.png')) for s in range(len(SCENES)) for t in range(SCENES[s][1])]
        fs.append(ex.submit(save_gif, every, f'{OUT}/intro_full.gif', 2))
        for q in fs:
            q.result()


if __name__ == '__main__':
    main()
