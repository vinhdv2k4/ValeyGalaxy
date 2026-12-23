"""New Minigames/Intro.png (240x357): SAME cell map as Minigames/Intro.cs expects, new drawing style.
The original is only opened to compare size/occupancy and to build the side-by-side picture; no pixel is reused."""
import math, os, random, sys
import numpy as np
from PIL import Image, ImageDraw
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, 'v2'))
from pix import rgb, pal, fine, star_poly, ball_tree, cumulus

ART = os.path.dirname(HERE)
REF = os.path.join(ART, '..', 'Assets', 'Content', 'Minigames', 'Intro.png')
OUT = os.path.join(ART, 'sheets')
INK = rgb('2a1c4a')
SHADOW = (0, 0, 0, 82)
SKY_TOP, SKY_BOT = '4088f8', '8ae8ee'          # top must stay equal to skyColor in Intro.cs
TREE = [rgb(c) for c in ('176a48', '2f9c54', '74d060')]
TRUNK = rgb('a86c58')
C = {k: rgb(v) for k, v in dict(
    cream='fff0c8', creamd='f0cc94', creaml='fffbe8', body='4c5cc8', bodyd='36409c', bodyl='7088e8',
    gold='ffc84c', goldd='d88c34', pink='f49cb0', pinkd='c46898', glass='9ce4f4', glassl='dcfaff', glassd='5cb0d0',
    seat='3c5c9c', metal='c8c4dc', metald='8c84a8', metall='eeecf8', tyre='3a3450', tyred='241c38',
    hair='b04c38', skin='f4bc94', green='4c8c80', fox='e07c3c', white='ffffff').items()}


def cell(w, h):
    im = Image.new('RGBA', (w, h))
    return im, ImageDraw.Draw(im)


def ink(im, colour=INK):
    """1px outline outside the drawing, clipped to the cell."""
    a = np.array(im)
    m = a[..., 3] > 0
    p = np.pad(m, 1)
    o = (p[:-2, 1:-1] | p[2:, 1:-1] | p[1:-1, :-2] | p[1:-1, 2:]) & ~m
    a[o] = (*colour, 255)
    return Image.fromarray(a, 'RGBA')


# ------------------------------------------------------------------ vehicles
def wheel(d, cx, cy, r=6):
    d.ellipse((cx - r, cy - r, cx + r, cy + r + 1), fill=C['tyred'])
    d.ellipse((cx - r + 1, cy - r + 1, cx + r - 1, cy + r), fill=C['tyre'])
    d.arc((cx - r + 1, cy - r + 1, cx + r - 1, cy + r), 190, 280, fill=rgb('6a6088'))


def hub(d, x, y):
    """5x5 hub at the exact cell the code spins."""
    d.rectangle((x, y, x + 4, y + 4), fill=C['tyred'])
    d.rectangle((x + 1, y, x + 3, y + 4), fill=C['goldd'])
    d.rectangle((x, y + 1, x + 4, y + 3), fill=C['goldd'])
    d.line((x + 2, y, x + 2, y + 4), fill=C['gold'])
    d.line((x, y + 2, x + 4, y + 2), fill=C['gold'])
    d.point((x + 2, y + 2), C['creaml'])


def bus():
    im, d = cell(128, 64)
    d.rectangle((1, 57, 126, 61), fill=SHADOW)
    d.polygon([(1, 0), (120, 0), (124, 2), (127, 6), (127, 54), (123, 58), (2, 58), (0, 56), (0, 2)], fill=INK)
    d.polygon([(1, 17), (126, 17), (126, 52), (121, 57), (3, 57), (1, 55)], fill=C['body'])
    d.rectangle((1, 50, 121, 57), fill=C['bodyd'])
    d.polygon([(121, 50), (126, 50), (126, 52), (121, 57)], fill=C['bodyd'])
    d.line((1, 18, 1, 49), fill=C['bodyl'])
    # roof
    d.polygon([(2, 1), (119, 1), (123, 3), (126, 7), (126, 15), (1, 15), (1, 2)], fill=C['cream'])
    d.rectangle((1, 13, 126, 15), fill=C['creamd'])
    d.line((2, 1, 119, 1), fill=C['creaml'])
    d.line((1, 2, 1, 12), fill=C['creaml'])
    d.line((0, 16, 127, 16), fill=INK)
    for x in range(8, 118, 11):   # stitched canvas roof
        if not 20 < x < 44:
            d.line((x, 7, x + 3, 7), fill=C['creamd'])
    # suitcase strapped to the roof
    d.rectangle((26, 13, 41, 14), fill=rgb('c89c70'))
    d.rectangle((25, 4, 39, 12), fill=INK)
    d.rectangle((26, 5, 38, 11), fill=rgb('c0683c'))
    d.line((26, 5, 38, 5), fill=rgb('e89858'))
    d.rectangle((26, 10, 38, 11), fill=rgb('8c4434'))
    for x in (28, 35):
        d.line((x, 5, x, 11), fill=C['gold'])
    d.rectangle((31, 3, 33, 4), fill=INK)
    # trim stripes in the original places
    for y, a, b in ((19, 'gold', 'goldd'), (42, 'pink', 'pinkd'), (46, 'gold', 'goldd')):
        d.rectangle((3, y, 93, y + 1), fill=C[a])
        d.line((3, y + 2, 93, y + 2), fill=C[b])
    # six windows
    for i, x in enumerate((2, 17, 33, 49, 65, 81)):
        d.rounded_rectangle((x, 24, x + 13, 39), 2, fill=INK)
        d.rectangle((x + 1, 25, x + 12, 37), fill=C['glass'])
        d.line((x + 1, 38, x + 12, 38), fill=C['cream'])
        d.rectangle((x + 1, 32, x + 4, 37), fill=C['seat'])
        d.line((x + 1, 31, x + 3, 31), fill=C['bodyl'])
        if i in (0, 2):          # drawn curtains
            d.rectangle((x + 1, 25, x + 12, 33 if i == 0 else 35), fill=C['pink'])
            for q in range(x + 2, x + 13, 3):
                d.line((q, 25, q, 33 if i == 0 else 35), fill=C['pinkd'])
            d.line((x + 1, 25, x + 12, 25), fill=C['creaml'])
        if i == 3:               # the traveller
            d.rectangle((x + 4, 34, x + 10, 37), fill=C['green'])
            d.rectangle((x + 4, 33, x + 10, 34), fill=C['gold'])
            d.ellipse((x + 4, 26, x + 10, 33), fill=C['hair'])
            d.rectangle((x + 7, 29, x + 10, 32), fill=C['skin'])
            d.point((x + 9, 30), INK)
        if i == 4:               # and the fox
            d.polygon([(x + 5, 31), (x + 5, 28), (x + 7, 30), (x + 9, 28), (x + 10, 31), (x + 10, 37), (x + 5, 37)], fill=C['fox'])
            d.rectangle((x + 8, 34, x + 10, 37), fill=C['cream'])
            d.point((x + 9, 32), INK)
        if i in (1, 5):
            d.line((x + 6, 35, x + 11, 28), fill=C['glassl'])
            d.line((x + 5, 33, x + 10, 26), fill=C['glassl'])
        d.point((x + 12, 25), C['glassl'])
    # star badge above the door
    d.polygon(star_poly(104, 22, 6, 0, .5), fill=INK)
    d.polygon(star_poly(104, 22, 4.4, 0, .5), fill=C['gold'])
    d.point((103, 21), C['creaml'])
    # folding door
    d.rectangle((96, 31, 111, 58), fill=INK)
    for x in (97, 105):
        d.rectangle((x, 33, x + 5, 56), fill=C['glass'])
        d.rectangle((x, 51, x + 5, 56), fill=C['glassd'])
        d.line((x + 1, 43, x + 4, 38), fill=C['glassl'])
        d.line((x + 1, 47, x + 3, 44), fill=C['glassl'])
        d.line((x, 33, x + 5, 33), fill=C['glassl'])
    d.line((103, 33, 103, 56), fill=C['goldd'])
    d.rectangle((106, 44, 106, 48), fill=C['gold'])
    # windscreen and driver
    d.polygon([(113, 21), (115, 19), (127, 19), (127, 46), (117, 46), (113, 43)], fill=INK)
    d.polygon([(114, 21), (115, 20), (127, 20), (127, 45), (117, 45), (114, 42)], fill=C['glass'])
    d.polygon([(121, 20), (127, 20), (127, 27)], fill=C['glassl'])
    d.rectangle((114, 33, 115, 42), fill=C['seat'])
    d.rectangle((116, 38, 122, 45), fill=rgb('d8584c'))
    d.rectangle((117, 31, 122, 37), fill=C['skin'])
    d.rectangle((116, 29, 122, 31), fill=C['bodyd'])
    d.line((122, 32, 125, 32), fill=C['bodyd'])
    d.point((121, 34), INK)
    d.rectangle((117, 36, 121, 37), fill=C['metall'])
    d.line((122, 41, 125, 40), fill=C['skin'])
    d.line((126, 37, 126, 43), fill=INK)
    # luggage hatches
    for x in (33, 49, 65):
        d.rectangle((x, 50, x + 13, 56), fill=INK)
        d.rectangle((x + 1, 51, x + 12, 55), fill=C['metal'])
        d.line((x + 1, 51, x + 12, 51), fill=C['metall'])
        d.line((x + 1, 55, x + 12, 55), fill=C['metald'])
        d.line((x + 5, 53, x + 8, 53), fill=INK)
    d.rectangle((124, 49, 126, 51), fill=C['creaml'])     # headlamp
    d.rectangle((1, 50, 2, 53), fill=rgb('e85050'))
    for cx in (23, 87):
        d.ellipse((cx - 8, 48, cx + 8, 64), fill=INK)
        wheel(d, cx, 56)
        hub(d, cx - 2, 54)
    a = np.array(im)                                      # keep the ground gap under the body
    keep = np.zeros((64, 128), bool)
    for cx in (23, 87):
        keep |= np.hypot(np.arange(128)[None] - cx, np.arange(64)[:, None] - 56.5) < 7.2
    low = np.arange(64)[:, None] >= 59
    a[low & ~keep] = 0
    a[59:62, 1:126][~keep[59:62, 1:126]] = SHADOW
    return Image.fromarray(a, 'RGBA')


def car_under():
    """Untinted layer: shadow, wheels, glass, people, lamps."""
    im, d = cell(80, 64)
    d.rectangle((2, 50, 79, 61), fill=SHADOW)
    for cx in (24, 56):
        d.ellipse((cx - 8, 48, cx + 7, 63), fill=C['tyred'])
        d.ellipse((cx - 7, 49, cx + 6, 62), fill=C['tyre'])
        d.ellipse((cx - 4, 52, cx + 3, 59), fill=C['metald'])
        d.ellipse((cx - 3, 53, cx + 2, 58), fill=C['metal'])
        d.rectangle((cx - 1, 55, cx, 56), fill=C['gold'])
    d.polygon([(17, 25), (30, 12), (31, 12), (31, 34), (17, 34)], fill=C['glassd'])
    d.polygon([(18, 26), (30, 14), (30, 33), (18, 33)], fill=C['glass'])
    d.line((20, 31, 29, 21), fill=C['glassl'])
    d.line((22, 32, 29, 25), fill=C['glassl'])
    d.polygon([(58, 12), (59, 12), (65, 25), (65, 34), (58, 34)], fill=C['glassd'])
    d.polygon([(59, 15), (64, 26), (64, 33), (59, 33)], fill=C['glass'])
    d.line((60, 31, 63, 27), fill=C['glassl'])
    d.rectangle((35, 24, 46, 34), fill=C['glass'])        # driver in a sun hat
    d.rectangle((38, 26, 43, 32), fill=C['skin'])
    d.rectangle((37, 25, 44, 26), fill=C['cream'])
    d.rectangle((39, 24, 43, 25), fill=C['cream'])
    d.point((39, 28), INK)
    d.rectangle((38, 32, 45, 34), fill=C['pinkd'])
    d.rectangle((48, 26, 55, 34), fill=C['glass'])
    d.line((49, 33, 54, 28), fill=C['glassl'])
    d.rectangle((0, 44, 3, 51), fill=C['gold'])
    d.rectangle((0, 46, 1, 49), fill=C['creaml'])
    d.rectangle((76, 42, 78, 47), fill=rgb('e85050'))
    return im


def car_tint():
    """Greyscale layer: Intro.cs multiplies it by a random carColor."""
    g = lambda v: (v, v, v, 255)
    im, d = cell(80, 64)
    d.polygon([(1, 32), (5, 28), (11, 25), (16, 24), (16, 35), (31, 35), (32, 13), (56, 13), (57, 35), (64, 35), (64, 25), (74, 24), (77, 27), (77, 40),
               (78, 42), (78, 52), (75, 56), (4, 56), (1, 53), (1, 43)], fill=g(200))
    d.polygon([(1, 32), (5, 28), (11, 25), (16, 24), (16, 34), (8, 40), (1, 41)], fill=g(240))
    d.rounded_rectangle((32, 13, 56, 21), 2, fill=g(240))
    d.line((33, 20, 55, 20), fill=g(208))
    d.rounded_rectangle((66, 25, 76, 38), 2, fill=g(240))
    d.line((2, 40, 15, 34), fill=g(208))
    d.polygon([(1, 48), (30, 46), (60, 46), (78, 48), (78, 52), (75, 56), (4, 56), (1, 53)], fill=g(150))
    d.line((17, 37, 62, 37), fill=g(232))
    d.rectangle((4, 53, 75, 55), fill=g(122))
    a = np.array(im)
    m = a[..., 3] > 0
    p = np.pad(m, 1)
    a[m & ~(p[:-2, 1:-1] & p[2:, 1:-1] & p[1:-1, :-2] & p[1:-1, 2:])] = g(44)
    im = Image.fromarray(a, 'RGBA')
    d = ImageDraw.Draw(im)
    d.line((9, 41, 16, 36), fill=g(44))
    d.line((1, 42, 9, 41), fill=g(44))
    d.line((32, 22, 57, 22), fill=g(44))
    d.line((65, 39, 77, 39), fill=g(44))
    for x in (33, 50):
        d.line((x, 36, x, 55), fill=g(44))
    d.rounded_rectangle((40, 41, 46, 44), 1, fill=g(240), outline=g(44))
    clear = np.zeros((64, 80), bool)
    yy, xx = np.mgrid[0:64, 0:80]
    for x0, y0, x1, y1 in ((36, 25, 45, 33), (49, 27, 54, 33), (0, 45, 3, 50), (76, 43, 79, 46)):
        d.rectangle((max(x0 - 1, 0), y0 - 1, min(x1 + 1, 78), y1 + 1), fill=g(44))
        clear[y0:y1 + 1, x0:x1 + 1] = True
    for cx in (23.5, 55.5):
        r = np.hypot(xx - cx, yy - 56)
        a = np.array(im)
        a[(r < 10) & (yy < 57)] = g(44)
        im = Image.fromarray(a, 'RGBA')
        clear |= r < 8.6
    a = np.array(im)
    a[clear] = 0
    im = Image.fromarray(a, 'RGBA')
    d = ImageDraw.Draw(im)
    d.ellipse((32, 31, 38, 36), fill=g(240), outline=g(44))   # mirror
    return im


# --------------------------------------------------------------------- birds
def bird(f):
    """0-3 wing beat seen from behind, 4-5 perched. A small bluebird."""
    b, bd, bl, be = rgb('4c84e0'), rgb('3458b0'), rgb('8cbcf8'), rgb('ffd8a4')
    im, d = cell(16, 16)
    if f < 4:
        tip = (5, 8, 13, 8)[f]
        for s in (-1, 1):
            X = lambda v: 7.5 + s * v
            d.polygon([(X(3), 8), (X(6.5), tip), (X(6.5), tip + 2), (X(3), 11)], fill=bd)
            d.line((X(3), 8, X(6.5), tip), fill=bl)
        d.rectangle((5, 6, 10, 13), fill=b)
        d.rectangle((6, 5, 9, 5), fill=b)
        d.rectangle((6, 5, 7, 6), fill=bl)
        d.rectangle((6, 10, 9, 13), fill=be)
        d.rectangle((7, 8, 8, 8), fill=C['gold'])
        d.point([(6, 7), (9, 7)], fill=INK)
        return ink(im)
    q = f - 4
    d.ellipse((4, 7, 12, 13), fill=b)
    d.polygon([(11, 9), (14, 5 + q), (14, 9)], fill=bd)
    d.rectangle((3 - q, 5 - q + 1, 7 - q, 9), fill=b)
    d.line((4 - q, 5, 6 - q, 5), fill=bl)
    d.rectangle((4, 9, 7, 12), fill=be)
    d.polygon([(7, 9), (12, 9), (9, 12)], fill=bd)
    im = ink(im)
    d = ImageDraw.Draw(im)
    d.line((1 - q, 7, 2 - q, 7), fill=C['gold'])
    d.point((4 - q, 6), INK)
    d.point([(6, 14), (6, 15), (9, 14), (9, 15)], fill=C['goldd'])
    return im


# ----------------------------------------------------------- roadside pieces
def hedge():
    """48 px period: every leaf wraps, so copies join without a seam. Bottom 16 rows continue under the road tile."""
    r = random.Random(12)
    im, d = cell(48, 64)
    cols = [rgb(c) for c in ('1f7a40', '2f9c44', '52bc48', '94e05c')]
    d.rectangle((0, 12, 47, 63), fill=cols[1])
    top = [11 - round(1.6 * math.sin(x / 48 * 2 * math.pi) + 1.2 * math.sin(x / 48 * 6 * math.pi)) for x in range(48)]
    for x in range(48):
        d.line((x, top[x], x, 12), fill=cols[1])
        d.point((x, top[x]), cols[0])
    def leaf(x, y, c, s):
        for u, v in ((0, 0), (s, -1), (s * 2, -1), (s, 0)):
            if 0 <= y + v < 64:
                im.putpixel(((x + u) % 48, y + v), (*c, 255))
    for y in range(14, 64, 2):
        for _ in range(11):
            k = r.random() + (y - 14) / 130
            leaf(r.randrange(48), y + r.randint(0, 1), cols[3] if k < .16 else cols[2] if k < .55 else cols[0], r.choice((-1, 1)))
    for x, h in ((4, 5), (9, 7), (12, 4), (20, 5), (30, 6), (35, 7), (37, 4), (43, 5)):   # tufts
        for i in range(h):
            for u in ((0, 1) if i < h - 2 else (0,)):
                yy = top[x] - i
                im.putpixel(((x + u + (i > h - 3) * (1 if x % 2 else -1)) % 48, max(4, yy)), (*cols[2 if u == 0 else 0], 255))
    for x, y in ((8, 22), (31, 18), (42, 33), (19, 38), (27, 50), (5, 46)):               # little star flowers
        for u, v in ((0, -1), (-1, 0), (1, 0), (0, 1)):
            im.putpixel(((x + u) % 48, y + v), (*rgb('ffd8e8'), 255))
        im.putpixel((x, y), (*C['gold'], 255))
    return im


def road():
    """Three interchangeable 16 px tiles: plain, overgrown kerb, cracked kerb."""
    im, d = cell(48, 16)
    rows = ['52bc48', 'dcd8ea', 'dcd8ea', 'b4aeca', '8c86a4', '5c5672', '5c5672', '66617a'] + ['706c80'] * 8
    for y, c in enumerate(rows):
        d.line((0, y, 47, y), fill=rgb(c))
    r = random.Random(5)
    for t in range(3):
        for _ in range(9):
            d.point((t * 16 + r.randrange(1, 15), r.randrange(8, 15)), rgb(r.choice(('66617a', '807c90'))))
        for x in range(0, 16, 3):
            d.line((t * 16 + x, 0, t * 16 + x, 1), fill=rgb('2f9c44'))
        d.line((t * 16 + 8, 1, t * 16 + 8, 3), fill=rgb('b4aeca'))
    for x, h in ((17, 3), (19, 5), (20, 4), (23, 3), (25, 6), (26, 4), (29, 3)):
        d.line((x, 0, x, h), fill=rgb('2f9c44'))
        d.point((x, h), rgb('94e05c'))
    d.line([(36, 1), (38, 4), (37, 6), (40, 9)], fill=rgb('423c58'))
    d.line([(38, 4), (42, 5), (44, 7)], fill=rgb('423c58'))
    d.point([(35, 7), (41, 8), (43, 5)], fill=rgb('dcd8ea'))
    return im


FONT = dict(G='.###|#...|#...|#.##|#..#|#..#|.##.', A='.##.|#..#|#..#|####|#..#|#..#|#..#', L='#...|#...|#...|#...|#...|#...|####',
            X='#..#|#..#|#..#|.##.|#..#|#..#|#..#', Y='#..#|#..#|#..#|.###|...#|...#|.##.', V='#..#|#..#|#..#|#..#|#..#|.##.|.##.',
            E='####|#...|#...|###.|#...|#...|####')
BIG = {'0': '.###.|#...#|#...#|#...#|#...#|#...#|#...#|#...#|.###.', '5': '#####|#....|#....|####.|....#|....#|....#|#...#|.###.'}


def text(d, x, y, s, font, c, gap=2):
    for ch in s:
        rows = font[ch].split('|')
        for j, row in enumerate(rows):
            for i, q in enumerate(row):
                if q == '#':
                    d.point((x + i, y + j), c)
        x += len(rows[0]) + gap
    return x


def sign():
    im, d = cell(64, 64)
    for x in (5, 54):                        # posts and their grass
        d.ellipse((x - 4, 53, x + 3, 56), fill=rgb('2f7a48'))
        d.rectangle((x, 45, x + 4, 55), fill=INK)
        d.rectangle((x + 1, 45, x + 3, 54), fill=rgb('b0704c'))
        d.line((x + 1, 45, x + 1, 54), fill=rgb('e0a068'))
        d.line((x + 1, 53, x + 1, 55), fill=rgb('52bc48'))
    d.rounded_rectangle((1, 2, 62, 44), 3, fill=INK)
    d.rounded_rectangle((2, 3, 61, 43), 2, fill=C['gold'])
    d.line((4, 43, 59, 43), fill=C['goldd'])
    d.rounded_rectangle((4, 5, 59, 41), 2, fill=rgb('34449c'))
    d.rectangle((4, 32, 59, 39), fill=rgb('2c3888'))
    d.line((6, 41, 57, 41), fill=rgb('2c3888'))
    d.rectangle((4, 39, 59, 40), fill=rgb('2c3888'))
    w = C['cream']
    text(d, 7, 8, 'GALAXY', FONT, w)
    text(d, 8, 17, 'VALLEY', FONT, w)
    d.polygon([(46, 15), (51, 15), (51, 12), (57, 18), (51, 24), (51, 20), (46, 20)], fill=C['gold'])
    text(d, 18, 28, '0', BIG, w)
    d.rectangle((24, 35, 25, 36), fill=w)
    text(d, 27, 28, '5', BIG, w)
    for x in (34, 37, 40):                   # "mi."
        d.line((x, 33, x, 36), fill=w)
    d.line((34, 32, 39, 32), fill=w)
    d.line((42, 33, 42, 36), fill=w)
    d.point([(42, 30), (44, 36)], fill=w)
    for x, y in ((8, 30), (52, 29), (55, 35), (11, 36), (49, 36)):   # night-sky specks on the board
        d.point((x, y), rgb('8cbcf8'))
    return im


# ---------------------------------------------------------------- landscapes
MOUNT = dict(lit=rgb('84c8d0'), sh=rgb('62a4bc'), snow=rgb('f8fff8'), snows=rgb('c4e4f0'))
LAYERS = [[rgb(c) for c in k] for k in (('8edc9c', '70c090', 'b0eca4'), ('84dc74', '60bc6c', 'b0f084'), ('66cc54', '4cac4c', '98e868'))]


def curve(items, base, w, wrap=0):
    x = np.arange(w)
    y = np.full(w, float(base))
    for cx, top, half in items:
        for off in ((-wrap, 0, wrap) if wrap else (0,)):
            q = np.clip(np.abs(x - cx - off) / half, 0, 1)
            y = np.minimum(y, base - (base - top) * np.cos(q * math.pi / 2) ** 1.4)
    p = np.pad(y, 4, mode='wrap' if wrap else 'edge')      # soften the creases where two hills meet
    return np.convolve(p, np.ones(9) / 9, 'valid')


def flush(line, e):
    """Bend a skyline so both ends sit at height e and neighbouring tiles join."""
    t = np.linspace(0, 1, len(line))
    return line + (e - line[0]) * (1 - t) ** 4 + (e - line[-1]) * t ** 4


def mountain(d, seed, cx, top, half, base, snow=0):
    r = random.Random(seed)
    mid, rx = tuple((a + b) // 2 for a, b in zip(MOUNT['lit'], MOUNT['sh'])), cx
    for y in range(top, base):
        f = ((y - top) / (base - top)) ** .86
        le, re = cx - half * f, cx + half * f
        rx = min(max(rx + r.choice((-1, 0, 1, 1) if (y // 6) % 2 else (-1, -1, 0)), le), re)
        d.line((le, y, rx, y), fill=MOUNT['lit'])
        d.line((rx, y, re, y), fill=MOUNT['sh'])
        if (y - top) % 11 < 5 and y - top > 6:       # rock planes
            k = (y - top) % 11
            d.line((rx - 9 - k * 2, y, rx - 4 - k, y), fill=mid) if rx - 9 - k * 2 > le else None
            d.line((rx + 6 + k, y, rx + 11 + k * 2, y), fill=mid) if rx + 11 + k * 2 < re else None
        if snow:
            for x in range(int(le), int(re) + 1):
                if y - top < snow * (.55 + .3 * abs((x + cx) % 7 - 3.5) / 3.5 + .15 * abs(x % 3 - 1)):
                    d.point((x, y), MOUNT['snow'] if x <= rx else MOUNT['snows'])


def hill(im, line, cols, folds=True):
    a = np.array(im)
    h, w = a.shape[:2]
    dep = np.mgrid[0:h, 0:w][0] - line.astype(int)[None]
    g = np.gradient(line)[None]
    m, dk, li = ((*c, 255) for c in cols)
    a[dep >= 0] = m
    if folds:                                         # shaded right-hand slopes, lit crest
        a[(dep >= 2) & (dep < 3 + 16 * np.clip(g - .12, 0, .55))] = dk
    a[(dep >= 0) & (dep < 2) & (g < .1)] = li
    return Image.fromarray(a, 'RGBA')


def floor(im, y0, cols):
    d = ImageDraw.Draw(im)
    for i, (y, c) in enumerate(cols):
        d.rectangle((0, y, im.width, im.height), fill=rgb(c))


def grove(d, pts, wrap=0):
    for x, y, s in sorted(pts, key=lambda p: p[1]):
        for off in ((-wrap, 0, wrap) if wrap else (0,)):
            ball_tree(d, x + off, y, s, TREE, TRUNK, rgb('4cac4c'))


def farmstead(d, x, y):
    """House, silo and golden fields; x,y = left edge of the field at house level."""
    d.polygon([(x, y + 9), (x + 34, y + 7), (x + 28, y + 15), (x + 20, y + 16), (x + 17, y + 19), (x + 3, y + 18)], fill=rgb('f4c45c'))
    for i in range(4):
        d.line((x + 2 + i, y + 11 + i * 2, x + 31 - i * 3, y + 9 + i * 2), fill=rgb('d08c48'))
    hx = x + 16
    d.rectangle((hx, y, hx + 5, y + 6), fill=rgb('fff0c8'))
    d.polygon([(hx - 1, y), (hx + 2.5, y - 4), (hx + 6, y)], fill=rgb('d8584c'))
    d.line((hx + 6, y, hx + 6, y + 6), fill=rgb('c89c70'))
    d.point([(hx + 1, y + 2), (hx + 4, y + 2)], fill=C['body'])
    d.rectangle((hx + 2, y + 4, hx + 3, y + 6), fill=rgb('a04a38'))
    d.rectangle((hx + 8, y - 3, hx + 11, y + 6), fill=C['metal'])
    d.line((hx + 8, y - 3, hx + 8, y + 6), fill=C['metall'])
    d.rectangle((hx + 8, y - 5, hx + 11, y - 4), fill=C['body'])


def trail(d, pts, w0, w1):
    n = len(pts) - 1
    for i in range(n):
        d.line((*pts[i], *pts[i + 1]), fill=rgb('f4d48c'), width=round(w0 + (w1 - w0) * i / max(1, n - 1)))


GREEN = lambda y: [(y, '74d454'), (y + 9, '62c848'), (y + 20, '50b83c')]
EDGE = (31, 40)      # shared skyline height at tile borders (hills cell and farm cell)


def hills_cell():
    im = Image.new('RGBA', (160, 80), (*rgb(SKY_BOT), 255))
    d = ImageDraw.Draw(im)
    for off in (-160, 0, 160):
        mountain(d, 3, 66 + off, 13, 44, 46)
        mountain(d, 4, 123 + off, 5, 52, 46, 5)
    e1, e2 = EDGE
    im = hill(im, flush(curve([(34, 13, 46), (133, 29, 40), (105, 23, 34)], 40, 160, 160), e1), LAYERS[0])
    im = hill(im, flush(curve([(62, 29, 40), (112, 34, 50)], 46, 160, 160), e2), LAYERS[1])
    floor(im, 50, GREEN(50))
    d = ImageDraw.Draw(im)
    grove(d, [(33, 35, 1.8), (43, 31, 1.8), (38, 41, 2), (30, 36, 1.6), (4, 58, 3), (9, 57, 3), (14, 58, 3), (19, 60, 3), (6, 64, 3.2), (12, 63, 3.2), (28, 64, 3.2),
              (44, 57, 3), (10, 71, 3.4), (52, 66, 3.2), (57, 65, 3.2), (62, 67, 3.4), (67, 66, 3.2), (55, 71, 3.4), (60, 73, 3.4), (69, 71, 3.4), (77, 73, 3.2), (41, 75, 3.6),
              (87, 61, 3), (98, 71, 3.4), (117, 60, 3), (135, 75, 3.6), (150, 62, 3)])
    return im


def farm_cell():
    im = Image.new('RGBA', (48, 80), (*rgb(SKY_BOT), 255))
    d = ImageDraw.Draw(im)
    e1, e2 = EDGE
    im = hill(im, flush(curve([(26, 13, 30)], 40, 48), e1), LAYERS[0])
    im = hill(im, flush(curve([(12, 34, 30)], 46, 48), e2), LAYERS[1])
    floor(im, 50, GREEN(50))
    d = ImageDraw.Draw(im)
    trail(d, [(24, 66), (22, 70), (25, 74), (29, 77), (30, 80)], 2, 3)
    trail(d, [(38, 57), (43, 56), (48, 55)], 2, 2)
    grove(d, [(10, 44, 2), (15, 46, 2), (20, 43, 2), (34, 38, 1.8), (43, 34, 1.8), (6, 49, 2.4), (38, 47, 2.2)])
    farmstead(d, 7, 47)
    grove(d, [(39, 55, 2.6), (11, 73, 3.4), (37, 72, 3.2)])
    return im


def panorama():
    im = Image.new('RGBA', (240, 101), (*rgb(SKY_BOT), 255))
    d = ImageDraw.Draw(im)
    for y in range(24):
        d.line((0, y, 240, y), fill=tuple(int(a + (b - a) * (y // 4) / 6) for a, b in zip(rgb('6cc8f4'), rgb(SKY_BOT))))
    mountain(d, 21, 108, 15, 50, 66)
    mountain(d, 22, 204, 22, 48, 66)
    mountain(d, 23, 152, 0, 82, 66, 14)
    cc = [rgb(k) for k in ('fff6e4', 'cfe4f0', 'ffffff')]
    for i, (x, y, w) in enumerate(((84, 23, 16), (106, 17, 26), (182, 20, 28))):
        cumulus(d, 7 + i, x, y, w, cc)
    im = hill(im, curve([(35, 34, 46), (82, 24, 56), (180, 32, 52), (232, 44, 50)], 62, 240), LAYERS[0])
    im = hill(im, curve([(20, 50, 50), (76, 52, 50), (222, 52, 60)], 66, 240), LAYERS[1])
    floor(im, 66, GREEN(68))
    d = ImageDraw.Draw(im)
    grove(d, [(18, 58, 2), (24, 60, 2), (32, 57, 2), (41, 55, 2), (45, 53, 2), (66, 60, 2), (84, 61, 2), (93, 56, 2), (92, 66, 2.2), (182, 58, 2), (190, 60, 2), (199, 57, 2), (180, 62, 2),
              (232, 61, 2.4), (222, 66, 2.6)])
    # waterfall into the lake
    w = [rgb(k) for k in ('5a9cf0', '7cc0fa', 'c4ecff', 'ffffff')]
    d.polygon([(134, 60), (139, 60), (140, 78), (133, 78)], fill=w[1])
    d.line((136, 60, 136, 78), fill=w[3])
    d.line((138, 62, 138, 78), fill=w[2])
    d.polygon([(131, 76), (143, 75), (153, 72), (162, 75), (165, 83), (163, 90), (155, 94), (146, 98), (124, 99), (119, 94), (124, 87), (131, 83)], fill=rgb('d0a070'))
    d.polygon([(132, 78), (143, 77), (153, 74), (161, 76), (163, 83), (161, 89), (154, 92), (146, 96), (125, 97), (121, 94), (126, 88), (132, 85)], fill=w[1])
    d.polygon([(121, 94), (126, 88), (140, 92), (148, 95), (146, 96), (125, 97)], fill=w[0])
    for x, y, l in ((137, 82, 6), (149, 79, 5), (152, 86, 6), (139, 88, 5), (130, 92, 5), (144, 93, 4)):
        d.line((x, y, x + l, y), fill=w[2])
    d.line((131, 79, 142, 79), fill=w[3])
    trail(d, [(190, 82), (188, 87), (190, 92), (195, 96), (196, 101)], 2, 3)
    trail(d, [(204, 76), (214, 75), (226, 77), (240, 76)], 2, 2)
    farmstead(d, 172, 67)
    grove(d, [(6, 79, 3), (11, 78, 3), (16, 80, 3), (21, 79, 3), (8, 86, 3.2), (14, 86, 3.2), (27, 82, 3), (47, 80, 3), (12, 94, 3.4), (54, 88, 3.2), (60, 87, 3.2), (66, 89, 3.4), (71, 88, 3.2),
              (57, 94, 3.4), (64, 96, 3.4), (74, 95, 3.4), (44, 98, 3.6), (89, 82, 3), (98, 93, 3.4), (110, 80, 3), (108, 90, 3.2), (116, 85, 3), (128, 74, 2.8), (146, 71, 2.6), (152, 70, 2.6), (158, 73, 2.8),
              (168, 82, 3), (167, 94, 3.4), (176, 97, 3.4), (208, 72, 2.6), (214, 88, 3.2), (222, 85, 3), (231, 84, 3), (235, 74, 2.8), (213, 97, 3.4), (236, 97, 3.4)])
    return im


def sky():
    im, d = cell(112, 96)
    bands = fine(pal(f'{SKY_TOP} 55a4f8 6cc8f4 {SKY_BOT}'), 8)
    for y in range(96):
        d.line((0, y, 111, y), fill=tuple(int(v) for v in bands[y * len(bands) // 96]))
    cc = [rgb(k) for k in ('fff6e4', 'cfe4f8', 'ffffff')]
    cumulus(d, 3, 36, 32, 66, cc)
    cumulus(d, 5, 10, 73, 46, cc)
    return im


# cell name -> (x, y, w, h) exactly as cut in Minigames/Intro.cs
CELLS = dict(bus=(0, 0, 128, 64), sky=(128, 0, 112, 96), dash=(0, 64, 16, 16), misc=(0, 80, 128, 16), hills=(0, 96, 160, 80), car_under=(160, 112, 80, 64),
             car_tint=(160, 176, 80, 64), hedge=(0, 176, 48, 64), road=(0, 240, 48, 16), sign=(48, 176, 64, 64), farm=(112, 176, 48, 80), panorama=(0, 256, 240, 101),
             **{f'bird{i}': (16 + i * 16, 64, 16, 16) for i in range(6)})


def build():
    s = Image.new('RGBA', (240, 357))
    dash, d = cell(16, 16)
    d.rectangle((0, 7, 15, 10), fill=C['gold'])
    d.line((1, 7, 14, 7), fill=C['cream'])
    d.point([(0, 7), (15, 7), (0, 10), (15, 10)], fill=C['goldd'])
    misc, d = cell(128, 16)
    d.ellipse((21, 2, 25, 6), fill=C['metal'])
    d.point([(23, 3), (24, 3)], fill=C['white'])
    d.line((22, 6, 24, 6), fill=C['metald'])
    d.line((7, 7, 7, 10), fill=C['white'])
    d.line((8, 11, 8, 13), fill=C['white'])
    parts = dict(bus=bus(), sky=sky(), dash=dash, misc=misc, hills=hills_cell(), car_under=car_under(), car_tint=car_tint(), hedge=hedge(), road=road(), sign=sign(),
                 farm=farm_cell(), panorama=panorama(), **{f'bird{i}': bird(i) for i in range(6)})
    for k, (x, y, w, h) in CELLS.items():
        assert parts[k].size == (w, h), (k, parts[k].size)
        s.paste(parts[k], (x, y))
    return s


def scene(s, t, car=(150, 200, 255), bird_on=True):
    """Re-creates drawRoadArea() from Intro.cs with the given sheet (Cursors-based valley strips left out)."""
    c = lambda k: s.crop((CELLS[k][0], CELLS[k][1], CELLS[k][0] + CELLS[k][2], CELLS[k][1] + CELLS[k][3]))
    W, H = 640, 300
    im = Image.new('RGBA', (W, H), (130, 130, 130, 255))
    ImageDraw.Draw(im).rectangle((0, 0, W, 208), fill=(64, 136, 248))
    pos = t * 8
    for i in range(W // 112 + 2):
        im.alpha_composite(c('sky'), (i * 112, 0)) if i % 3 else im.paste(c('sky').crop((0, 0, 1, 96)).resize((112, 96), 0), (i * 112, 0))
    for i in range(6):
        k = c('farm') if i == 2 else c('hills')
        x = sum(48 if j == 2 else 160 for j in range(i)) - pos // 8
        if -160 < x < W:
            im.alpha_composite(k, (max(x, 0), 96), (max(-x, 0), 0))
    def put(sp, x, y):
        x, y = int(x), int(y)
        if x < W and x + sp.width > 0:
            im.alpha_composite(sp, (max(x, 0), max(y, 0)), (max(-x, 0), max(-y, 0)))
    rr = random.Random(1)
    var = [0 if rr.random() < .7 else rr.randrange(3) for _ in range(60)]
    off, first = pos % 48, pos // 48 * 3
    for i in range(W // 16 + 6):
        if i % 3 == 0:
            put(s.crop((0, 176, 48, 224)), i * 16 - off, 160)
            put(c('dash'), i * 16 + 16 - off, 272)
        v = var[(i + first) % 60]
        put(c('road').crop((v * 16, 0, v * 16 + 16, 16)), i * 16 - off, 208)
    put(c('sign'), 560 - pos % 700, 128)
    g = np.array(c('car_tint')).astype(float)
    g[..., :3] *= np.array(car) / 255
    put(c('car_under'), 470 - t * 3, 168)
    put(Image.fromarray(g.astype(np.uint8), 'RGBA'), 470 - t * 3, 168)
    b = c('bus').resize((192, 96), 0)
    put(b, 90, 176)
    h = s.crop((21, 54, 26, 59)).resize((8, 8), 0)
    for x in (23.5, 87.5):
        q = h.rotate(-(pos / 48) * 360 % 360, 0)
        put(q, 90 + x * 1.5 - 4, 176 + 56.5 * 1.5 - 4)
    if bird_on:
        put(c(f'bird{t % 4}'), 330, 110 + 3 * math.sin(t))
        put(c(f'bird{4 + (t // 6) % 2}'), 372, 150)
    return im.convert('RGB')


def main():
    os.makedirs(OUT, exist_ok=True)
    new, ref = build(), Image.open(REF).convert('RGBA')
    new.save(f'{OUT}/Intro.png')
    # side by side, x4, on the game's grass colour
    g = 8
    sh = Image.new('RGB', (240 * 2 + g * 3, 357 + g * 2), '#6a8f5a')
    sh.paste(ref, (g, g), ref)
    sh.paste(new, (240 + g * 2, g), new)
    sh.resize((sh.width * 4, sh.height * 4), 0).save(f'{ART}/compare/sheet_Intro_ref_vs_new_x4.png')
    fr = [scene(new, t) for t in range(24)]
    fr[0].resize((1280, 600), 0).save(f'{ART}/compare/sheet_Intro_ingame.png')
    p = fr[0].quantize(256, dither=0)
    fr = [f.quantize(palette=p, dither=0).resize((1280, 600), 0) for f in fr]
    fr[0].save(f'{ART}/compare/sheet_Intro_ingame.gif', save_all=True, append_images=fr[1:], duration=90, loop=0)
    # checks
    A, B = np.array(new), np.array(ref)
    print('size', new.size, ref.size, '| semi-transparent px new/ref', *(int(((q[..., 3] > 0) & (q[..., 3] < 255)).sum()) for q in (A, B)))
    print('identical opaque pixels:', f"{(np.all(A == B, 2) & (A[..., 3] == 255)).sum() / (B[..., 3] == 255).sum():.1%}")
    for k, (x, y, w, h) in CELLS.items():
        a, b = (q[y:y + h, x:x + w, 3] > 0 for q in (A, B))
        bb = lambda m: tuple(int(v) for v in (*np.argwhere(m).min(0)[::-1], *(np.argwhere(m).max(0)[::-1] + 1)))
        print(f'{k:10} overlap {(a & b).sum() / (a | b).sum():6.1%}  box new {bb(a)} ref {bb(b)}')
    e = lambda x, y0, y1: A[y0:y1, x, :3].astype(int)
    print('seams  sky', np.array_equal(e(128, 0, 96), e(239, 0, 96)), '| hills L=R', int((e(0, 96, 176) == e(159, 96, 176)).all(1).sum()), '/80 | farm L/R vs hills',
          int((e(112, 176, 256) == e(159, 96, 176)).all(1).sum()), int((e(159, 176, 256) == e(0, 96, 176)).all(1).sum()), '/80 | car_tint grey', bool((np.ptp(A[176:240, 160:240, :3].astype(int), axis=2) == 0).all()))


if __name__ == '__main__':
    main()
