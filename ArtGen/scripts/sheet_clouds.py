"""New Minigames/Clouds.png (512x1002). Same cells as TitleMenu.cs, Background.cs and Summit.cs cut. No reference pixel is reused."""
import math, os, random, sys
import numpy as np
from PIL import Image, ImageDraw
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, 'v2'))
from pix import rgb, star_poly
from sheet_intro import FONT, INK, C
ART = os.path.dirname(HERE)
REF = os.path.join(ART, '..', 'Assets', 'Content', 'Minigames', 'Clouds.png')
W, H = 512, 1002
# highlight, light, soft shade, deep shade, deepest
SUN = [rgb(k) for k in ('ffffff', 'fff6e8', 'd4d8f8', 'aab2ec', '8490d8')]
NAVY = rgb('26368c')


def blob(size, lobe, seed, q0, q1, dx=0, dy=0, k=1.0):
    """Mask of one cloud lobe: solid middle, rim of clearly separate puffs of mixed size."""
    cx, cy, rx, ry = lobe
    r = random.Random(seed)
    im = Image.new('1', size)
    d = ImageDraw.Draw(im)
    cx, cy = cx + dx, cy + dy
    a, b = rx * k, ry * k
    d.ellipse((cx - a * .84, cy - b * .84, cx + a * .84, cy + b * .84), fill=1)
    t = r.uniform(0, 1)
    end = t + 6.283
    while t < end:
        q = min(r.uniform(q0, q1), min(a, b) * .62)
        x, y = cx + math.cos(t) * max(0, a - q), cy + math.sin(t) * max(0, b - q)
        d.ellipse((x - q, y - q, x + q, y + q), fill=1)
        t += q * 1.55 / max(6, math.hypot(math.sin(t) * a, math.cos(t) * b))
    return np.array(im)


def cloud(size, lobes, seed, tones, q0, q1, alpha=255, folds=1.0, floor=None, buds=4):
    """Lobes back to front. Every lobe grows smaller buds, and its shade edge is scalloped by its own puffs."""
    hi, li, sh, dp = tones
    w, h = size
    a = np.zeros((h, w, 4), np.uint8)
    r = random.Random(seed)
    yy = np.mgrid[0:h, 0:w][0]
    full = []
    for cx, cy, rx, ry in lobes:
        full.append((cx, cy, rx, ry, 1))
        for i in range(buds):
            t = r.uniform(-3.3, .5) if i else r.uniform(.3, 2.6)
            z = r.uniform(.34, .56)
            full.append((cx + math.cos(t) * rx * .62, cy + math.sin(t) * ry * .6, max(rx * z, q0), max(ry * z, q0), 0))
    full.sort(key=lambda l: l[1] + l[3] * .7)
    u = q0 / 7
    for n, (cx, cy, rx, ry, main) in enumerate(full):
        lobe, s = (cx, cy, rx, ry), seed * 100 + n
        base = blob(size, lobe, s, q0, q1)
        body = base & blob(size, lobe, s + 31, q0 * .8, q1 * .8, -rx * .09 - u, -ry * .13 - 2 * u, .93)
        top = base & blob(size, lobe, s + 57, q0 * .7, q1 * .7, -rx * .16 - u, -ry * .24 - 2 * u, .72)
        for m, c in ((base, sh), (body, li), (top, hi)):
            if floor:
                m = m & (yy < floor)
            a[m] = (*c, alpha)
        im = Image.fromarray(a, 'RGBA')
        d = ImageDraw.Draw(im)
        used = []
        for _ in range(int(folds * (rx + ry) / 9)):
            t, p = r.uniform(-.6, 2.6), r.uniform(.3, .8)
            x, y, q = cx + math.cos(t) * rx * p, cy + math.sin(t) * ry * p, r.uniform(q0 * .5, q0 * .95)
            if x - q < 0 or x + q >= w or y + q >= (floor or h) or any(math.hypot(x - e, y - f) < q0 * 1.7 for e, f in used):
                continue
            used.append((x, y))
            a0 = r.uniform(5, 45)
            d.arc((x - q, y - q, x + q, y + q), a0, a0 + r.uniform(80, 120), fill=(*sh, alpha), width=2 if q > 4 else 1)
        a = np.array(im)
    return a


def big_cloud():
    z = (512, 340)
    a = np.zeros((340, 512, 4), np.uint8)
    def over(l):
        m = l[..., 3] > 0
        a[m] = l[m]                                      # replace instead of blending: alpha keeps five clean steps
    c = [rgb(k) for k in ('ffffff', 'fff6e8', 'd4d8f8', 'aab2ec', '8490d8', '6674c4', '5462b0')]
    n = [NAVY] * 4
    over(cloud(z, [(66, 250, 48, 58), (440, 204, 48, 66), (456, 252, 34, 44), (150, 306, 90, 26), (300, 304, 140, 24), (404, 292, 62, 26)], 2, n, 8, 13, 58, 0, None, 3))
    over(cloud(z, [(94, 262, 52, 44), (170, 298, 96, 26), (300, 294, 110, 24), (410, 262, 60, 40)], 5, [c[4], c[5], c[5], c[6]], 8, 14, 124, .6))
    over(cloud(z, [(180, 236, 74, 34), (330, 234, 84, 34), (104, 250, 40, 38), (160, 268, 58, 36), (238, 262, 62, 40), (316, 266, 54, 36), (376, 250, 48, 38), (430, 230, 36, 26)], 6, [c[2], c[3], c[4], c[5]], 7, 13, 205, 1))
    over(cloud(z, [(96, 108, 30, 30), (62, 146, 26, 32), (232, 78, 32, 36), (166, 84, 24, 32), (308, 78, 26, 34), (194, 66, 36, 52), (272, 56, 40, 48), (252, 104, 30, 30), (338, 72, 22, 32), (386, 104, 28, 28), (412, 114, 18, 32), (122, 158, 58, 56), (204, 134, 60, 62),
                   (288, 130, 58, 64), (356, 142, 52, 50), (402, 160, 36, 46), (446, 186, 28, 32)], 7, [c[0], c[1], c[2], c[3]], 7, 13, 255, .8))
    over(cloud(z, [(128, 206, 46, 34), (190, 198, 46, 36), (252, 206, 48, 34), (318, 200, 48, 38), (380, 204, 44, 34), (428, 198, 32, 24)], 8, [c[0], c[1], c[3], c[4]], 6, 12, 255, .9))
    return Image.fromarray(a, 'RGBA')


def small_cloud(w, h, lobes, seed, alpha=233, r=(3.5, 6)):
    return Image.fromarray(cloud((w, h), lobes, seed, [SUN[0], SUN[1], SUN[2], SUN[3]], *r, alpha, .6, h - 1, 3), 'RGBA')


def shade_cloud(w, h, lobes, seed):
    """Faint silhouettes: a pale rim, a darker body and a few pale folds."""
    a = cloud((w, h), lobes, seed, [NAVY] * 4, 4.5, 8, 58, 0, None, 2)
    b = cloud((w, h), [(x + 2, y - 2, rx * .82, ry * .8) for x, y, rx, ry in lobes], seed + 9, [NAVY] * 4, 4, 8, 124, 0, None, 3)
    a[b[..., 3] > 0] = b[b[..., 3] > 0]
    im = Image.fromarray(a, 'RGBA')
    d, r = ImageDraw.Draw(im), random.Random(seed)
    for x, y, rx, ry in lobes:
        for _ in range(3):
            u, v, q = x + r.uniform(-.5, .5) * rx, y + r.uniform(-.4, .5) * ry, r.uniform(4, 7)
            d.arc((u - q, v - q, u + q, v + q), 20, 150, fill=(*NAVY, 58), width=2)
    return im


# ------------------------------------------------------------ leafy corner frames, three seasons
SEASON = [dict(ink='0c1838', t=('123450', '1c5c5c', '2c8a58', '74cc5c'), low=('14404c', '207050', '3ca050', '94dc68'), wood=('6a4034', 'a8683c'), fl='ffd8e8'),
          dict(ink='280c30', t=('5a1c40', '9c3440', 'dc6034', 'ffb048'), low=('4c1c4c', '8c3054', 'd05048', 'ff9450'), wood=('4a2c3c', '7c4c44'), fl='ffe58a'),
          dict(ink='141c50', t=('24408c', '3c68b8', '6ca0e0', 'c4e4fc'), low=('2c4c98', '4c7cc8', '84b8f0', 'e4f6ff'), wood=('4c4878', '7c74a8'), fl='ffffff')]
LEFT = dict(mass=[(0, 26, 13, 28), (16, 52, 26, 24), (6, 90, 46, 44), (58, 88, 25, 26), (60, 108, 22, 24), (82, 130, 12, 13)],
            low=[(16, 128, 30, 20), (56, 130, 26, 18), (125, 132, 36, 28), (106, 136, 22, 14), (148, 140, 15, 12)],
            twigs=[(24, 32, 1, 1), (122, 104, 1, 1)], boughs=[(40, 48, 1)], solid=[(0, 60, 40, 142), (0, 112, 76, 142), (70, 132, 92, 142), (92, 136, 158, 142)])
RIGHT = dict(mass=[(118, 26, 13, 28), (104, 56, 18, 20), (92, 78, 44, 24), (110, 100, 40, 40), (66, 118, 22, 18)],
             low=[(30, 144, 30, 11), (52, 140, 18, 9), (88, 142, 34, 16), (110, 140, 24, 18)],
             twigs=[(104, 38, 1, 1)], boughs=[(84, 80, -1), (46, 122, -1)], solid=[(70, 76, 122, 153), (4, 146, 122, 153), (56, 122, 122, 153)])


def stamp(d, x, y, s, c, big=False):
    d.line((x, y, x + s * 2, y + 1), fill=c)
    d.line((x + s, y + 1, x + s * 3, y + 2), fill=c)
    if big:
        d.point((x + s * 3, y + 3), c)


def leaf(d, x, y, l, ang, cols, ink):
    """Single large leaf for the twigs."""
    ux, uy = math.cos(ang), math.sin(ang)
    P = lambda a, b: (x + ux * a - uy * b, y + uy * a + ux * b)
    d.polygon([P(-1, 0), P(l * .4, -l * .42), P(l + 1.5, 0), P(l * .4, l * .42)], fill=ink)
    d.polygon([P(1, 0), P(l * .4, -l * .24), P(l - .5, 0), P(l * .4, l * .24)], fill=cols[2])
    d.line((*P(1, 0), *P(l * .7, 0)), fill=cols[3])


def twig(d, x, y, sc, s, big=None):
    """Sapling: forked stem with separate leaves."""
    ink, (wd, wl) = rgb(s['ink']), [rgb(k) for k in s['wood']]
    segs = [((0, 0), (0, -12), 4), ((0, -10), (-7, -19), 3), ((0, -10), (5, -23), 3), ((1, -9), (13, -15), 3)]
    for (a, b), (c, e), w in segs:
        d.line((x + a * sc, y + b, x + c * sc, y + e), fill=ink, width=w + 2)
    for (a, b), (c, e), w in segs:
        d.line((x + a * sc, y + b, x + c * sc, y + e), fill=wd, width=w)
        d.line((x + a * sc - 1, y + b, x + c * sc - 1, y + e), fill=wl)
    cols = [rgb(k) for k in s['t']]
    for a, b, l, t in ((-7, -19, 9, -1.9), (-7, -17, 7, 2.6), (5, -23, 9, -1.2), (6, -22, 10, -.2), (13, -15, 9, -.5), (13, -14, 7, 1), (2, -8, 7, 1.3), (-2, -9, 7, 2.2)):
        leaf(d, x + a * sc, y + b, l, t if sc > 0 else math.pi - t, cols, ink)


def bough(d, x, y, sg, s):
    """Branch reaching out over the scene, with hanging threads and a little star lantern."""
    ink, (wd, wl) = rgb(s['ink']), [rgb(k) for k in s['wood']]
    segs = [((-6, 0), (14, -6), 5), ((12, -5), (28, -14), 3), ((10, -5), (13, -22), 3), ((14, -6), (30, -4), 3)]
    for (a, b), (c, e), w in segs:
        d.line((x + a * sg, y + b, x + c * sg, y + e), fill=ink, width=w + 2)
    for (a, b), (c, e), w in segs:
        d.line((x + a * sg, y + b, x + c * sg, y + e), fill=wd, width=w)
        d.line((x + a * sg, y + b - 1, x + c * sg, y + e - 1), fill=wl)
    for a, l in ((3, 9), (8, 14), (19, 8), (26, 12)):
        d.line((x + a * sg, y - 1, x + a * sg, y + l), fill=ink)
    d.polygon(star_poly(x + 8 * sg, y + 16, 5, 0, .5), fill=ink)
    d.polygon(star_poly(x + 8 * sg, y + 16, 3.6, 0, .5), fill=C['gold'])
    d.point((x + 8 * sg, y + 15), C['creaml'])
    cols = [rgb(k) for k in s['t']]
    for a, b, l, t in ((28, -14, 9, -.7), (27, -13, 8, .5), (13, -22, 9, -1.9), (13, -21, 9, -.7), (30, -4, 9, .1), (28, -3, 8, 1.2), (20, -9, 7, -1.7), (5, -4, 7, -2.0), (16, -4, 7, 1.4)):
        leaf(d, x + a * sg, y + b, l, t if sg > 0 else math.pi - t, cols, ink)


def frame(w, h, spec, s, seed):
    """Foliage mass. Same seed for all seasons, so the silhouette never changes."""
    im = Image.new('RGBA', (w, h))
    d = ImageDraw.Draw(im)
    ink = rgb(s['ink'])
    sg = 1 if spec is LEFT else -1
    for x, y, q, _ in spec['twigs'][:1] if spec is RIGHT else spec['twigs']:
        twig(d, x, y, q * sg, s)
    for x0, y0, x1, y1 in spec['solid']:
        d.rectangle((x0, y0, x1, y1), fill=ink)
    r = random.Random(seed)
    for group, cols, n in ((spec['mass'], s['t'], .30), (spec['low'], s['low'], .36)):
        cols = [rgb(k) for k in cols]
        for cx, cy, rx, ry in group:
            d.ellipse((cx - rx + 2, cy - ry + 2, cx + rx - 2, cy + ry), fill=ink)
            for i in range(int((rx + ry) * 1.1)):         # ragged leafy outline
                t = i / ((rx + ry) * 1.1) * 6.283
                x, y = cx + math.cos(t) * (rx - 1), cy + math.sin(t) * (ry - 1)
                stamp(d, round(x) - 1, round(y) - 1, r.choice((-1, 1)), ink, True)
            for _ in range(int(rx * ry * n)):
                u, v = r.uniform(-1, 1), r.uniform(-1, 1)
                if u * u + v * v > .9:
                    continue
                k = -v * .8 - u * .35 + r.uniform(-.55, .55)
                c = cols[3] if k > 1.0 else cols[2] if k > .5 else cols[1] if k > -.15 else cols[0]
                stamp(d, round(cx + u * rx), round(cy + v * ry), r.choice((-1, 1)), c, k > .5)
        for x, y, q in spec['boughs'] if group is spec['mass'] else ():
            bough(d, x, y, q, s)
    for _ in range(9):                                     # tiny star flowers
        cx, cy, rx, ry = r.choice(spec['mass'][1:] + spec['low'][:2])
        x, y = round(cx + r.uniform(-.6, .6) * rx), round(cy + r.uniform(-.6, .6) * ry)
        for u, v in ((0, -1), (-1, 0), (1, 0), (0, 1)):
            d.point((x + u, y + v), rgb(s['fl']))
        d.point((x, y), C['gold'])
    if s is SEASON[2]:                                     # snow settles on every top edge
        a = np.array(im)
        m = a[..., 3] > 0
        for k, c in ((0, 'ffffff'), (1, 'ffffff'), (2, 'c4e4fc')):
            top = m & ~np.roll(np.pad(m, ((k + 1, 0), (0, 0)))[:h], 0, 0)
            keep = np.array([[(x * 7 + y * 3) % 5 > k for x in range(w)] for y in range(h)])
            a[top & keep & (np.arange(h)[:, None] > 2)] = (*rgb(c), 255)
        im = Image.fromarray(a, 'RGBA')
    return im


def badge():
    """Studio card for the summit scene: sleeping fox under a moon. Placeholder wording = the game's name."""
    im = Image.new('RGBA', (138, 130))
    d = ImageDraw.Draw(im)
    d.rounded_rectangle((6, 6, 131, 107), 16, fill=rgb('fff6e8'))
    d.rounded_rectangle((10, 10, 127, 103), 13, fill=INK)
    d.rounded_rectangle((11, 11, 126, 102), 12, fill=rgb('2c3a94'))
    d.ellipse((66, 14, 118, 66), fill=rgb('4c5cc8'))
    d.ellipse((72, 18, 112, 58), fill=C['gold'])
    d.ellipse((72, 18, 108, 55), fill=rgb('ffe9a0'))
    for x, y, q in ((86, 30, 4), (99, 42, 3), (84, 46, 2)):
        d.ellipse((x - q, y - q, x + q, y + q), fill=rgb('f4c45c'))
    for x, y, q in ((24, 28, 4), (40, 20, 2), (56, 32, 3), (20, 52, 2), (120, 72, 2), (30, 70, 2), (118, 28, 2), (48, 48, 2)):
        d.polygon(star_poly(x, y, q + 1, 0, .4), fill=rgb('fff6e8'))
    o, od, ol, cr = (rgb(k) for k in ('ec8440', 'b8503c', 'ffb468', 'fff0d8'))
    # tail wraps in front, head rests on it
    d.ellipse((18, 74, 122, 122), fill=INK)
    d.ellipse((20, 76, 120, 122), fill=od)
    d.ellipse((24, 77, 112, 118), fill=o)
    for s in (-1, 1):
        X = lambda v: 66 + s * v
        d.polygon([(X(8), 62), (X(28), 36), (X(35), 70)], fill=INK)
        d.polygon([(X(11), 62), (X(27), 41), (X(32), 68)], fill=o if s < 0 else od)
        d.polygon([(X(17), 60), (X(26), 48), (X(28), 64)], fill=rgb('5a2c4a'))
    d.polygon([(30, 74), (40, 58), (56, 53), (76, 53), (92, 58), (102, 74), (90, 90), (74, 100), (58, 100), (42, 90)], fill=INK)
    d.polygon([(32, 74), (41, 60), (56, 55), (76, 55), (91, 60), (100, 74), (89, 88), (73, 98), (59, 98), (43, 88)], fill=o)
    d.polygon([(41, 60), (56, 55), (70, 55), (56, 60), (46, 68)], fill=ol)
    d.polygon([(32, 75), (50, 76), (62, 86), (66, 84), (70, 86), (82, 76), (100, 75), (89, 88), (73, 98), (59, 98), (43, 88)], fill=cr)
    d.polygon([(43, 88), (59, 98), (73, 98), (89, 88), (74, 94), (58, 94)], fill=rgb('e4c8c0'))
    for x in (43, 78):
        d.arc((x, 64, x + 11, 75), 20, 160, fill=INK, width=2)
    d.ellipse((61, 83, 71, 90), fill=INK)
    d.line((63, 85, 65, 85), fill=rgb('fff6e8'))
    d.line((66, 90, 66, 93), fill=INK)
    for x in (39, 88):
        d.line((x, 81, x + 4, 81), fill=rgb('f49cb0'), width=2)
    a = np.array(im)
    card = Image.new('L', im.size)
    ImageDraw.Draw(card).rounded_rectangle((11, 11, 126, 102), 12, fill=255)
    ring = Image.new('RGBA', im.size)
    q = ImageDraw.Draw(ring)
    q.rounded_rectangle((6, 6, 131, 107), 16, fill=rgb('fff6e8'))
    q.rounded_rectangle((10, 10, 127, 103), 13, fill=INK)
    b = np.array(ring)
    b[np.array(card) > 0] = a[np.array(card) > 0]
    im = Image.fromarray(b, 'RGBA')
    x = 7
    big = Image.new('L', (69, 9))
    e = ImageDraw.Draw(big)
    px = 0
    for ch in 'GALAXY VALLEY':
        if ch == ' ':
            px += 3
            continue
        for j, row in enumerate(FONT[ch].split('|')):
            for i, c in enumerate(row):
                if c == '#':
                    e.point((px + i, j), 255)
        px += 5
    big = big.resize((big.width * 2, big.height * 2), 0)
    t = Image.new('RGBA', big.size, (*rgb('fff6e8'), 255))
    im.paste(t, (4, 114), big)
    return im


CELLS = dict(big=(0, 0, 512, 340), shade1=(15, 412, 90, 50), shade2=(112, 346, 128, 88), shade3=(256, 341, 176, 114), small0=(152, 447, 123, 55), small1=(0, 471, 149, 66), small2=(410, 467, 63, 37),
             left0=(0, 554, 164, 142), left1=(0, 707, 164, 142), left2=(0, 860, 164, 142), right0=(390, 543, 122, 153), right1=(390, 696, 122, 153), right2=(390, 849, 122, 153), badge=(210, 842, 138, 130))


def build():
    p = dict(big=big_cloud(), badge=badge(),
             shade1=shade_cloud(90, 50, [(28, 28, 20, 16), (52, 24, 22, 18), (68, 32, 16, 12)], 1),
             shade2=shade_cloud(128, 88, [(30, 46, 24, 26), (56, 34, 26, 30), (82, 40, 28, 34), (104, 50, 18, 26), (64, 60, 46, 18)], 2),
             shade3=shade_cloud(176, 114, [(82, 36, 28, 32), (46, 66, 34, 28), (118, 58, 34, 32), (146, 60, 20, 30), (86, 80, 66, 24)], 3),
             small0=small_cloud(123, 55, [(60, 24, 24, 20), (34, 32, 20, 16), (86, 32, 22, 16), (18, 43, 14, 7), (106, 43, 13, 7), (60, 42, 44, 9)], 4),
             small1=small_cloud(149, 66, [(68, 28, 28, 24), (38, 42, 24, 18), (100, 42, 28, 18), (17, 55, 14, 7), (130, 54, 15, 8), (72, 52, 56, 10)], 5, r=(4.5, 7.5)),
             small2=small_cloud(63, 37, [(32, 15, 14, 12), (17, 25, 12, 9), (47, 25, 12, 9), (32, 28, 24, 7)], 6, r=(3, 4.5)))
    for i, s in enumerate(SEASON):
        p[f'left{i}'], p[f'right{i}'] = frame(164, 142, LEFT, s, 3), frame(122, 153, RIGHT, s, 4)
    sheet = Image.new('RGBA', (W, H))
    for k, (x, y, w, h) in CELLS.items():
        assert p[k].size == (w, h), k
        cut = np.array(p[k])
        a = np.array(sheet)
        t = a[y:y + h, x:x + w]
        t[cut[..., 3] > 0] = cut[cut[..., 3] > 0]
        sheet = Image.fromarray(a, 'RGBA')
    return sheet


def report(new, ref, cells):
    A, B = np.array(new), np.array(ref)
    print('size', new.size, ref.size, 'identical opaque px', f"{(np.all(A == B, 2) & (A[..., 3] == 255)).sum() / (B[..., 3] == 255).sum():.2%}", 'colours', len(np.unique(A[A[..., 3] > 0][:, :3], axis=0)))
    for k, (x, y, w, h) in cells.items():
        a, b = (q[y:y + h, x:x + w, 3] > 0 for q in (A, B))
        bb = lambda m: tuple(int(v) for v in (*np.argwhere(m).min(0)[::-1], *(np.argwhere(m).max(0)[::-1] + 1)))
        print(f'  {k:8} overlap {(a & b).sum() / max(1, (a | b).sum()):5.0%} new {bb(a)} ref {bb(b)}')


def main():
    new, ref = build(), Image.open(REF).convert('RGBA')
    new.save(f'{ART}/sheets/Clouds.png')
    sh = Image.new('RGB', (W * 2 + 24, H + 16), '#4088f8')
    sh.paste(ref, (8, 8), ref)
    sh.paste(new, (W + 16, 8), new)
    sh.resize((sh.width * 2, sh.height * 2), 0).save(f'{ART}/compare/sheet_Clouds_ref_vs_new_x2.png')
    report(new, ref, CELLS)
    # title-screen mock: same rects and x3 scale as TitleMenu.draw, drawn at 1/3 size
    c = lambda k: new.crop((CELLS[k][0], CELLS[k][1], CELLS[k][0] + CELLS[k][2], CELLS[k][1] + CELLS[k][3]))
    m = Image.new('RGBA', (640, 360), (64, 136, 248, 255))
    for k, x, y in (('big', 90, 110), ('small1', 20, 60), ('small0', 420, 40), ('small2', 300, 30), ('left0', 0, 218), ('right0', 518, 207)):
        s = c(k)
        m.alpha_composite(s.crop((0, 0, min(s.width, 640 - x), min(s.height, 360 - y))), (x, y))
    m.convert('RGB').resize((1920, 1080), 0).save(f'{ART}/compare/sheet_Clouds_title.png')


if __name__ == '__main__':
    main()
