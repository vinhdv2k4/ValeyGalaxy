"""Batch 1 of Minigames/TitleButtons.png (400x655): logo, leaf gust frames, menu / back / about / language buttons.
Cells and hidden hotspots follow TitleMenu.cs. No reference pixel is reused."""
import math, os, random, sys
import numpy as np
from PIL import Image, ImageDraw
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), 'v2'))
from pix import rgb, star_poly
from sheet_intro import INK, C
from office_room import art, planet

GOLD = [rgb(c) for c in ('8c4444', 'd07c3c', 'f4ac48', 'ffd470', 'fff4bc')]
NIGHT = [rgb(c) for c in ('1c1c54', '26286c', '343888', '484ca4', '6464bc')]
LEAF = [rgb(c) for c in ('1c6c5c', '34a06c', '74d874', 'd4f89c')]


def arc(cx, cy, rx, ry, a, b, n=14):
    return [(cx + rx * math.cos(math.radians(a + (b - a) * i / n)), cy + ry * math.sin(math.radians(a + (b - a) * i / n))) for i in range(n + 1)]


# letter skeletons in a unit box, stroked at any size
GL = dict(
    G=[arc(.5, .5, .5, .5, -42, -350) + [(.62, .56)]], A=[[(0, 1), (.5, 0), (1, 1)], [(.2, .66), (.8, .66)]], L=[[(0, 0), (0, 1), (1, 1)]], X=[[(0, 0), (1, 1)], [(1, 0), (0, 1)]],
    Y=[[(0, 0), (.5, .52), (1, 0)], [(.5, .52), (.5, 1)]], V=[[(0, 0), (.5, 1), (1, 0)]], E=[[(1, 0), (0, 0), (0, 1), (1, 1)], [(0, .5), (.8, .5)]], N=[[(0, 1), (0, 0), (1, 1), (1, 0)]],
    W=[[(0, 0), (.24, 1), (.5, .3), (.76, 1), (1, 0)]], O=[arc(.5, .5, .5, .5, 0, 360, 24)], D=[[(0, 0), (0, 1), (.4, 1)] + arc(.4, .5, .6, .5, 90, -90) + [(0, 0)]], C=[arc(.55, .5, .55, .5, -48, -312)],
    P=[[(0, 1), (0, 0), (.6, 0)] + arc(.6, .28, .4, .28, -90, 90) + [(0, .56)]], I=[[(.5, 0), (.5, 1)], [(.1, 0), (.9, 0)], [(.1, 1), (.9, 1)]], T=[[(0, 0), (1, 0)], [(.5, 0), (.5, 1)]],
    B=[[(0, 0), (0, 1), (.6, 1)] + arc(.6, .74, .4, .26, 90, -90) + [(0, .48)], [(0, 0), (.5, 0)] + arc(.5, .24, .4, .24, -90, 90)], K=[[(0, 0), (0, 1)], [(1, 0), (.05, .55), (1, 1)]])
GL['R'] = [[(0, 1), (0, 0), (.6, 0)] + arc(.6, .26, .4, .26, -90, 90) + [(0, .52)], [(.45, .52), (1, 1)]]
GL['S'] = [arc(.5, .25, .5, .25, -20, -270) + arc(.5, .75, .5, .25, -90, 160)]
GL['1'] = [[(.5, 0), (.5, 1)]]                               # plain bar for narrow words
GL['g'] = [[(1, .22), (.76, 0), (.24, 0), (0, .2), (0, .8), (.24, 1), (.76, 1), (1, .8), (1, .56), (.62, .56)]]      # open G / O for the signs
GL['o'] = [[(.24, 0), (.76, 0), (1, .2), (1, .8), (.76, 1), (.24, 1), (0, .8), (0, .2), (.24, 0)]]
GL['-'] = [[(.1, .55), (.9, .55)]]


def glyph(m, ch, x, y, w, h, t):
    """Stroke a letter whose outer box is x..x+w, y..y+h into the 1-bit mask m."""
    d = ImageDraw.Draw(m)
    r = t / 2
    f = lambda p: (x + r + p[0] * (w - t), y + r + p[1] * (h - t))
    for line in GL[ch]:
        q = [f(p) for p in line]
        if t < 8:                                            # small lettering: stamp a square nib on whole pixels, no lumps
            for (x0, y0), (x1, y1) in zip(q, q[1:]):
                n = max(1, int(max(abs(x1 - x0), abs(y1 - y0)) * 2))
                for i in range(n + 1):
                    a, b = int(x0 + (x1 - x0) * i / n - r + .5), int(y0 + (y1 - y0) * i / n - r + .5)
                    d.rectangle((a, b, a + t - 1, b + t - 1), fill=1)
            continue
        d.line(q, fill=1, width=t)
        for a, b in q:
            d.ellipse((a - r + .5, b - r + .5, a + r - .5, b + r - .5), fill=1)


def grow(m, n=1, diag=True):
    for i in range(n):
        p = np.pad(m, 1)
        o = p[:-2, 1:-1] | p[2:, 1:-1] | p[1:-1, :-2] | p[1:-1, 2:]
        if diag and i % 2:
            o |= p[:-2, :-2] | p[2:, 2:] | p[:-2, 2:] | p[2:, :-2]
        m = m | o
    return m


def down(m, n):
    o = np.zeros_like(m)
    o[n:] = m[:-n]
    return o


def leaf(im, x, y, ang, l, w):
    """Pointed star-vine leaf, stem at (x, y)."""
    ca, sa = math.cos(ang), math.sin(ang)
    P = lambda u, v: (x + ca * u - sa * v, y + sa * u + ca * v)
    side = lambda s, k=1: [P(l * i / 8, s * k * w / 2 * math.sin(math.pi * (i / 8) ** .8)) for i in range(9)]
    m = Image.new('1', im.size)
    ImageDraw.Draw(m).polygon(side(1) + side(-1)[::-1], fill=1)
    m = np.array(m)
    a = np.array(im)
    s = grow(m) & ~grow(m)
    sh = down(grow(m), 3)
    sh = np.pad(sh, ((0, 0), (0, 2)))[:, 2:] & (a[..., 3] > 0)
    a[sh, :3] = (a[sh, :3] * .62).astype(np.uint8)
    a[grow(m)] = (*rgb('0c3044'), 255)
    a[m] = (*LEAF[1], 255)
    im = Image.fromarray(a, 'RGBA')
    d = ImageDraw.Draw(im)
    lit = side(-1 if ca * 1 + 0 >= 0 else 1, .78)
    d.polygon(lit + [P(l * .95, 0), P(0, 0)], fill=LEAF[2])
    a2 = np.array(im)
    a2[~m] = a[~m]
    im = Image.fromarray(a2, 'RGBA')
    d = ImageDraw.Draw(im)
    d.line([P(1, 0), P(l - 2, 0)], fill=LEAF[0])
    for u in (.3, .5, .7):
        for v in (-1, 1):
            d.line([P(l * u, 0), P(l * (u + .14), v * w * .26)], fill=LEAF[0])
    d.point([P(l * .4, -w * .22 if ca >= 0 else w * .22), P(l * .5, -w * .24 if ca >= 0 else w * .24)], LEAF[3])
    return im


def rod(d, y):
    d.rounded_rectangle((12, y, 387, y + 11), 4, fill=INK)
    d.rounded_rectangle((13, y + 1, 386, y + 10), 3, fill=GOLD[1])
    d.rectangle((14, y + 2, 385, y + 6), fill=GOLD[2])
    d.line((16, y + 2, 383, y + 2), fill=GOLD[3])
    r = random.Random(y)
    for i in range(20):
        x = r.randrange(26, 366)
        d.line((x, y + 4 + r.randrange(3), x + r.randrange(4, 14), y + 4 + r.randrange(3) * 0 + 1), fill=GOLD[1])
    for x in (60, 130, 200, 270, 340):                      # star studs
        d.polygon(star_poly(x, y + 5.5, 4.4, 0, .5), fill=GOLD[0])
        d.polygon(star_poly(x, y + 5, 3.4, 0, .5), fill=GOLD[4])


def knob(d, x, y, body, dark, light):
    """Ringed-planet corner piece; the rope is tied to it."""
    d.ellipse((x - 10, y - 10, x + 10, y + 10), fill=INK)
    d.ellipse((x - 9, y - 9, x + 9, y + 9), fill=dark)
    d.ellipse((x - 9, y - 9, x + 7, y + 6), fill=body)
    d.arc((x - 8, y - 8, x + 6, y + 6), 180, 280, fill=light, width=2)
    d.line((x - 10, y + 3, x + 10, y - 3), fill=INK, width=3)
    d.line((x - 10, y + 3, x + 10, y - 3), fill=GOLD[3])


def rope(d, x):
    d.rectangle((x - 2, 22, x + 2, 170), fill=INK)
    d.rectangle((x - 1, 22, x + 1, 170), fill=rgb('f4e4c4'))
    for y in range(22, 171, 4):
        d.line((x - 1, y + 2, x + 1, y), fill=rgb('b08c94'))
    for y in (30, 160):
        d.rectangle((x - 3, y, x + 3, y + 5), fill=INK)
        d.rectangle((x - 2, y + 1, x + 2, y + 4), fill=rgb('f4e4c4'))
        d.line((x - 2, y + 3, x + 2, y + 1), fill=rgb('b08c94'))


ROW1 = [('G', 44, 41), ('A', 95, 44), ('L', 150, 37), ('A', 196, 44), ('X', 252, 40), ('Y', 302, 44)]
ROW2 = [('V', 65, 40), ('A', 112, 41), ('L', 161, 34), ('L', 203, 34), ('E', 245, 35), ('Y', 288, 40)]


def board(leaf_r=0, leaf_l=0):
    """Whole logo; leaf_r / leaf_l = 0..3 pick the pose of the two leaves the code re-pastes (0 = at rest)."""
    im = Image.new('RGBA', (400, 187))
    d = ImageDraw.Draw(im)
    # night-blue planks with staggered ends
    ends = [(6, 393), (4, 394), (7, 396), (3, 393), (6, 397), (2, 394), (5, 396), (3, 393), (6, 396)]
    band = [NIGHT[0], NIGHT[0], NIGHT[1], NIGHT[1], NIGHT[2], NIGHT[2], NIGHT[2], NIGHT[3], NIGHT[3]]
    for i, (a, b) in enumerate(ends):
        y = 12 + i * 18
        d.rectangle((a, y, b, y + 18), fill=INK)
        d.rectangle((a + 1, y + 1, b - 1, y + 17), fill=band[i])
        d.line((a + 1, y + 1, b - 1, y + 1), fill=[NIGHT[1], NIGHT[1], NIGHT[2], NIGHT[2], NIGHT[3], NIGHT[3], NIGHT[3], NIGHT[4], NIGHT[4]][i])
        r = random.Random(i * 7)
        for _ in range(16):                                 # grain
            x = r.randrange(a + 6, b - 34)
            q = y + r.randrange(4, 16)
            d.line((x, q, x + r.randrange(6, 26), q), fill=tuple(int(v * .88) for v in band[i]))
    r = random.Random(12)
    for i in range(90):
        x, y = r.randrange(16, 384), int(18 + r.random() ** 1.3 * 150)
        d.point((x, y), (NIGHT[4], rgb('a4a4ec'), rgb('fff4c8'))[r.choice((0, 0, 1, 1, 2))])
    for x, y in ((372, 48), (26, 66), (34, 118), (366, 150), (382, 100), (240, 98), (108, 98)):
        d.line((x - 2, y, x + 2, y), fill=rgb('a4a4ec'))
        d.line((x, y - 2, x, y + 2), fill=rgb('a4a4ec'))
        d.point((x, y), rgb('ffffff'))
    # moonlit hills along the bottom
    yy, xx = np.mgrid[0:187, 0:400]
    a = np.array(im)
    ok = a[..., 3] > 0
    for base, amp, k, ph, c, e in ((160, 7, 46, 0, '3c4498', '5c68c0'), (168, 5, 30, 2, '2c3480', '4854ac')):
        line = base - amp * np.sin(xx / k + ph) - amp * .5 * np.sin(xx / k * 2.3 + ph)
        a[ok & (yy >= line)] = (*rgb(c), 255)
        a[ok & (yy >= line) & (yy < line + 1)] = (*rgb(e), 255)
    im = Image.fromarray(a, 'RGBA')
    d = ImageDraw.Draw(im)
    # knot holes (hidden hotspots) and the lone stud at (350, 80)
    for x0, y0, x1, y1 in ((179, 39, 188, 49), (165, 24, 171, 30)):
        d.ellipse((x0 - 1, y0 - 1, x1 + 1, y1 + 1), fill=NIGHT[4])
        d.ellipse((x0, y0, x1, y1), fill=INK)
        d.ellipse((x0 + 1, y0 + 2, x1 - 1, y1), fill=rgb('0c0820'))
    d.rectangle((350, 80, 354, 84), fill=INK)
    d.rectangle((351, 80, 353, 84), fill=GOLD[2])
    d.rectangle((350, 81, 354, 83), fill=GOLD[2])
    d.point([(351, 81), (352, 81), (351, 82)], GOLD[4])
    # letters: gold candy with a carved star in each A
    M = Image.new('1', (400, 187))
    stars = Image.new('1', (400, 187))
    for row, y, h in ((ROW1, 24, 62), (ROW2, 103, 59)):
        for ch, x, w in row:
            if ch == 'A':
                ImageDraw.Draw(M).polygon([(x + w / 2, y + 6), (x + w - 9, y + h * .7), (x + 9, y + h * .7)], fill=1)
                ImageDraw.Draw(stars).polygon(star_poly(x + w / 2 - .5, y + h * .5, 7.6, 0, .5), fill=1)
            glyph(M, ch, x, y, w, h, 14)
    m, s = np.array(M), np.array(stars)
    ext = m.copy()
    for i in range(1, 6):
        ext |= down(m, i)
    edge = grow(ext, 2)
    a = np.array(im)
    sh = down(edge, 4) & (a[..., 3] > 0)
    a[sh, :3] = (a[sh, :3] * .55).astype(np.uint8)
    a[edge] = (*INK, 255)
    a[ext & ~m] = (*GOLD[0], 255)
    yy = np.mgrid[0:187, 0:400][0]
    t = np.where(yy < 98, (yy - 24) / 62, (yy - 103) / 59)
    for lim, c in ((-9, GOLD[4]), (.2, GOLD[3]), (.62, GOLD[2])):
        a[m & (t > lim)] = (*c, 255)
    up = m & ~np.pad(m, ((1, 0), (0, 0)))[:-1]                # rim light on top edges, warm shade at the foot
    a[up] = (*rgb('ffffff'), 255)
    low = m & ~np.pad(m, ((0, 1), (0, 0)))[1:]
    a[low] = (*GOLD[1], 255)
    a[s] = (*NIGHT[2], 255)
    a[s & ~down(s, 2)] = (*INK, 255)
    im = Image.fromarray(a, 'RGBA')
    d = ImageDraw.Draw(im)
    for x in (9, 390):
        rope(d, x)
    rod(d, 4)
    rod(d, 175)
    for x, y, c in ((10, 14, ('f08c5c', 'c05458', 'ffd0a0')), (389, 14, ('7cc4e0', '4c80c0', 'dcf8ff')), (10, 175, ('a484e0', '6c50b4', 'e4d0ff')), (389, 175, ('f08c5c', 'c05458', 'ffd0a0'))):
        knob(d, x, y, *(rgb(q) for q in c))
    # leaves: rectangles (55,135,17,30) (342,0,17,31) (330,109,25,17) (38,2,14,23) (17,15,18,12)
    im = leaf(im, 69, 137, math.radians(114), 27, 14)
    im = leaf(im, 345, 29, math.radians(-70), 28, 14)
    im = leaf(im, 49, 24, math.radians(-112), 21, 12)
    im = leaf(im, 330, 112, math.radians((22, 22, 17, 12)[leaf_r]), (23, 23, 22, 20)[leaf_r], 13)
    im = leaf(im, 35, 26, math.radians((206, 206, 199, 191)[leaf_l]), (17, 17, 16, 15)[leaf_l], 10)
    return im


ICON = dict(
    sprout="""
......kk........
.....kGGk..kk...
...kkkGgk.kGGk..
..kGGkgk.kGggk..
..kGggkgkggkk...
...kkggkgkk.....
.....kkgk.......
......kgk.......
....kkkgkkk.....
..kkyyywyyykk...
.koyyywwwyyyok..
.kooyyyyyyyook..
..kkooooooookk..
....kkkkkkkk....""",
    melon="""
.......kk.......
....kkkgkkk.....
...kGGkgkGGk....
....kkgggkk.....
...kkkkkkkkk....
..kppPppPppPk...
.kpPwpppPpppPk..
.kPpppkppppPpk..
.kpppkykppppPk..
.kPkkyyykkppPk..
.kppkyyykpppPk..
.kpPkykykppPPk..
..kpPpppppPPk...
...kkPPPPPkk....
.....kkkkk......""",
    key="""
....kkkkk.......
...kyyyyyk......
..kywwyyyyk.....
..kywkkkyyk.....
..kyykhkyykkkkk.
..kyykkkyyyyyyyk
..kooyyyyyyyyyok
...kooooookkoyok
....kkkkkkkkokok
...........kkkk.""",
    fox="""
..kk....kk......
.kook..kook.....
.kopokkopok.....
.kooooooook.kk..
kooooooooookook.
kokkoookkookoook
koooooooookkoook
kwwookkoowwkoook
.kwwwwwwwwkooowk
..kkwwwwkkooowwk
.kooooooooowwwk.
.kooookkkooookk.
..kkkkk..kkkk...""")
IPAL = dict(k=INK, g=LEAF[1], G=LEAF[2], h=NIGHT[2], y=C['gold'], w=rgb('fff8e0'), o=rgb('f08c4c'), p=rgb('f47c9c'), P=rgb('c84c84'))


def frame(w, h, hot, b=5):
    """Gold frame with a night window; hot = hovered version."""
    im = Image.new('RGBA', (w, h), (*INK, 255))
    d = ImageDraw.Draw(im)
    g = GOLD[1:] if not hot else [GOLD[2], GOLD[3], GOLD[4], rgb('ffffff')]
    d.rounded_rectangle((1, 1, w - 2, h - 2), 2, fill=g[1])
    d.line((3, 1, w - 4, 1), fill=g[2])
    d.line((1, 3, 1, h - 5), fill=g[2])
    d.rectangle((2, h - (4 if b > 4 else 3), w - 3, h - 2), fill=g[0])
    d.line((w - 2, 3, w - 2, h - 3), fill=g[0])
    d.rounded_rectangle((b, b, w - b - 1, h - b - 1), 2, fill=INK)
    n = NIGHT[1:4] if not hot else [NIGHT[3], NIGHT[4], rgb('8c88dc')]
    d.rounded_rectangle((b + 1, b + 1, w - b - 2, h - b - 2), 2, fill=n[0])
    d.rectangle((b + 1, h // 2, w - b - 2, h - b - 3), fill=n[1])
    a = np.array(im)
    for x, y in ((0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1)):
        a[y, x] = 0
    return Image.fromarray(a, 'RGBA'), n


def label(im, items, t, hot):
    m = Image.new('1', im.size)
    for ch, x, y, w, h in items:
        glyph(m, ch, x, y, w, h, t)
    m = np.array(m)
    a = np.array(im)
    e = grow(m | down(m, 1))
    a[e] = (*INK, 255)
    a[down(m, 1) & ~m] = (*(GOLD[1] if not hot else GOLD[2]), 255)
    a[m] = (*(rgb('ffecb4') if not hot else rgb('ffffff')), 255)
    ys = np.argwhere(m.any(1))
    cut = (ys.min() + ys.max()) // 2 + 1
    b = m.copy()
    b[:cut] = False
    a[b] = (*(GOLD[3] if not hot else rgb('fff0b0')), 255)
    return Image.fromarray(a, 'RGBA')


# the game only needs these three; the third sheet column (old CO-OP) stays empty, EXIT keeps its own column
MENU = dict(
    log=(0, 'globe', 0, 0, 4, [('L', 12, 11, 13, 21), ('o', 28, 11, 16, 21), ('g', 47, 11, 16, 21)]),
    reg=(1, 'sprout', 29, 36, 4, [('R', 11, 11, 15, 21), ('E', 29, 11, 13, 21), ('g', 45, 11, 16, 21)]),
    exit=(3, 'fox', 29, 38, 4, [('E', 11, 11, 12, 20), ('X', 25, 11, 14, 20), ('I', 41, 11, 9, 20), ('T', 52, 11, 13, 20)]))


def globe(d, hot):
    """Little planet rising from the bottom edge of the sign."""
    sea, deep, land, lit = [rgb(c) for c in (('4ca0dc', '3474b8', '74d874', 'b4ecfc') if not hot else ('84d0f8', '5ca8e4', 'c4f49c', 'f0ffff'))]
    d.pieslice((12, 36, 61, 76), 180, 360, fill=INK)
    d.pieslice((13, 37, 60, 75), 180, 360, fill=deep)
    d.pieslice((13, 37, 56, 75), 180, 360, fill=sea)
    for p in ([(19, 46), (24, 42), (31, 42), (33, 45), (29, 48), (27, 52), (21, 51)], [(38, 40), (45, 41), (50, 45), (47, 47), (41, 45)], [(42, 49), (49, 48), (54, 52), (40, 53)]):
        d.polygon(p, fill=land)
    d.line([(20, 46), (24, 43), (30, 43)], fill=LEAF[3] if not hot else rgb('ffffff'))
    d.arc((15, 39, 57, 74), 205, 262, fill=lit)


def menu(name, hot):
    _, icon, ix, iy, t, txt = MENU[name]
    im, n = frame(74, 58, hot)
    d = ImageDraw.Draw(im)
    r = random.Random(len(name))
    for _ in range(12):
        d.point((r.randrange(8, 66), r.randrange(8, 36)), rgb('a4a4ec') if not hot else rgb('ffffff'))
    d.ellipse((2, 45, 71, 70), fill=rgb('38589c') if not hot else rgb('74a0dc'))
    im = label(im, txt, t, hot)
    d = ImageDraw.Draw(im)
    if icon == 'globe':
        globe(d, hot)
    else:
        art(d, ix, iy, ICON[icon], IPAL)
    f, a = np.array(frame(74, 58, hot)[0]), np.array(im)      # frame last, so nothing hangs over it
    keep = np.ones((58, 74), bool)
    keep[6:52, 6:68] = False
    a[keep] = f[keep]
    return Image.fromarray(a, 'RGBA')


def back(hot):
    """66x27 plate with an arrow tip on the right, like a signpost."""
    f, _ = frame(59, 27, hot, 4)
    im = Image.new('RGBA', (66, 27))
    d = ImageDraw.Draw(im)
    d.polygon([(58, 5), (65, 13), (58, 21)], fill=INK)
    d.polygon([(58, 8), (63, 13), (58, 18)], fill=GOLD[2] if not hot else GOLD[4])
    im.paste(f, (0, 0), f)
    return label(im, [('B', 9, 7, 8, 12), ('A', 20, 7, 9, 12), ('C', 32, 7, 8, 12), ('K', 42, 7, 8, 12)], 2, hot)


def about(hot):
    im, n = frame(22, 25, hot, 3)
    d = ImageDraw.Draw(im)
    rows = '.www.|w...w|...ww|..w..|..w..|.....|..w..'.split('|')
    c = rgb('ffecb4') if not hot else rgb('ffffff')
    for q, col in ((1, INK), (0, c)):
        for j, row in enumerate(rows):
            for i, ch in enumerate(row):
                if ch == 'w':
                    d.rectangle((6 + i * 2, 5 + j * 2 + q, 7 + i * 2, 6 + j * 2 + q), fill=col)
    return im


def language(hot):
    im, n = frame(27, 25, hot, 3)
    d = ImageDraw.Draw(im)
    c = rgb('ffecb4') if not hot else rgb('ffffff')
    for q, col in ((1, INK), (0, c)):
        d.rounded_rectangle((6, 6 + q, 20, 14 + q), 3, fill=col)
        d.polygon([(8, 13 + q), (13, 13 + q), (8, 18 + q)], fill=col)
    for x in (9, 13, 17):
        d.rectangle((x - 1, 10, x, 11), fill=rgb('5c4cc0'))
    return im


REST_R, REST_L = (327, 107, 27, 21), (16, 16, 22, 18)
CELLS = {'logo': (0, 0, 400, 187), **{f'{n}{h}': (74 * v[0], 187 + 58 * h, 74, 58) for n, v in MENU.items() for h in (0, 1)}, 'back0': (296, 252, 66, 27), 'back1': (296, 279, 66, 27),
         **{f'gustR{i}': (296 + 27 * i, 187, 27, 21) for i in range(3)}, **{f'gustL{i}': (296 + 22 * i, 208, 22, 18) for i in range(3)},
         'about0': (8, 458, 22, 25), 'about1': (30, 458, 22, 25), 'lang0': (52, 458, 27, 25), 'lang1': (79, 458, 27, 25)}


def build():
    s = Image.new('RGBA', (400, 655))
    at = lambda im, q: im.crop((q[0], q[1], q[0] + q[2], q[1] + q[3]))
    p = {'logo': board()}
    base = np.array(p['logo'])
    for i in range(3):
        for key, kw, q in (('gustR', dict(leaf_r=i + 1), REST_R), ('gustL', dict(leaf_l=i + 1), REST_L)):
            b = board(**kw)
            diff = np.any(np.array(b) != base, 2)
            diff[q[1]:q[1] + q[3], q[0]:q[0] + q[2]] = False
            print(key, i, 'pixels changing outside the cell:', int(diff.sum()))
            p[f'{key}{i}'] = at(b, q)
    for n in MENU:
        for h in (0, 1):
            p[f'{n}{h}'] = menu(n, h)
    for h in (0, 1):
        p[f'back{h}'], p[f'about{h}'], p[f'lang{h}'] = back(h), about(h), language(h)
    for k, (x, y, w, h) in CELLS.items():
        assert p[k].size == (w, h), (k, p[k].size)
        s.paste(p[k], (x, y))
    return s


if __name__ == '__main__':
    art_dir = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    s = build()
    s.save(f'{art_dir}/sheets/TitleButtons_batch1.png')
    ref = Image.open(f'{art_dir}/../Assets/Content/Minigames/TitleButtons.png').convert('RGBA')
    for n, box, k in (('logo', (0, 0, 400, 187), 3), ('buttons', (0, 187, 400, 306), 4), ('small', (0, 455, 110, 485), 6)):
        a, b = ref.crop(box), s.crop(box)
        t = Image.new('RGB', (a.width, a.height * 2 + 6), '#6a8f5a')
        t.paste(a, (0, 0), a)
        t.paste(b, (0, a.height + 6), b)
        t.resize((t.width * k, t.height * k), 0).save(f'{art_dir}/compare/sheet_Title_{n}_ref_vs_new.png')
    # title-screen mock at 1/3 size: TitleMenu.draw positions, scale 3 on a 1920x1080 view
    def mock(sheet, clouds, hot, gust=None):
        c = lambda q: sheet.crop((q[0], q[1], q[0] + q[2], q[1] + q[3]))
        m = Image.new('RGBA', (640, 360), (64, 136, 248, 255))
        def put(sp, x, y):
            t = Image.new('RGBA', m.size)
            t.paste(sp, (x, y))
            m.alpha_composite(t)
        k = lambda x, y, w, h: clouds.crop((x, y, x + w, y + h))
        for q, x, y in (((0, 0, 512, 340), 90, 110), ((0, 471, 149, 66), 20, 60), ((152, 447, 123, 55), 440, 30), ((0, 554, 164, 142), 0, 218), ((390, 543, 122, 153), 518, 207)):
            put(k(*q), x, y)
        put(c((0, 0, 400, 187)), 120, 33)
        if gust is not None:
            put(c((296 + 27 * gust, 187, 27, 21)), 120 + 327, 33 + 107)
            put(c((296 + 22 * gust, 208, 22, 18)), 120 + 16, 33 + 16)
        for i, v in enumerate(MENU.values()):                  # three signs, same 82 px pitch, centred
            put(c((74 * v[0], 245 if i == hot else 187, 74, 58)), 201 + 82 * i, 294)
        return m.convert('RGB')
    cl = Image.open(f'{art_dir}/sheets/Clouds.png')
    mock(s, cl, 0).resize((1280, 720), 0).save(f'{art_dir}/compare/sheet_Title_ingame.png')
    from sheet_jojacorps import gif
    fr = [mock(s, cl, i // 10 % 4, (0, 1, 2, 1)[i % 4] if 10 <= i < 26 else None) for i in range(40)]
    gif(fr, (960, 540), f'{art_dir}/compare/sheet_Title_ingame.gif', 100)
