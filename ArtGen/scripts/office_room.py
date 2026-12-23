"""Office half of Minigames/jojacorps.png, part 1: the big room (0,0,427,240) and its small overlays.
Overlays are crops of the same room drawn in another state, so they always line up. No reference pixel is reused."""
import math, os, sys
import numpy as np
from PIL import Image, ImageDraw
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), 'v2'))
from pix import rgb, star_poly, light_up
from sheet_intro import INK, C

W, H = 427, 240
YY, XX = np.mgrid[0:H, 0:W].astype(float)
F3 = {k: v.split('|') for k, v in dict(
    A='.#.|#.#|###|#.#|#.#', B='##.|#.#|##.|#.#|##.', C='.##|#..|#..|#..|.##', D='##.|#.#|#.#|#.#|##.', E='###|#..|##.|#..|###', F='###|#..|##.|#..|#..',
    G='.##|#..|#.#|#.#|.##', H='#.#|#.#|###|#.#|#.#', I='###|.#.|.#.|.#.|###', J='..#|..#|..#|#.#|.#.', K='#.#|#.#|##.|#.#|#.#', L='#..|#..|#..|#..|###',
    M='#...#|##.##|#.#.#|#...#|#...#', N='#..#|##.#|#.##|#..#|#..#', O='.#.|#.#|#.#|#.#|.#.', P='##.|#.#|##.|#..|#..', R='##.|#.#|##.|#.#|#.#', S='.##|#..|.#.|..#|##.',
    T='###|.#.|.#.|.#.|.#.', U='#.#|#.#|#.#|#.#|.##', V='#.#|#.#|#.#|#.#|.#.', W='#...#|#...#|#.#.#|##.##|#...#', Y='#.#|#.#|.#.|.#.|.#.', Z='###|..#|.#.|#..|###').items()}
F3.update({k: v.split('|') for k, v in {' ': '..|..|..|..|..', '.': '.|.|.|.|#', ':': '.|#|.|#|.', '0': '###|#.#|#.#|#.#|###', '1': '.#.|##.|.#.|.#.|###', '2': '##.|..#|.#.|#..|###', '3': '##.|..#|.#.|..#|##.',
          '4': '#.#|#.#|###|..#|..#', '5': '###|#..|##.|..#|##.', '6': '.##|#..|###|#.#|###', '7': '###|..#|.#.|.#.|.#.', '8': '###|#.#|###|#.#|###', '9': '###|#.#|###|..#|##.', '-': '...|...|###|...|...', '=': '...|###|...|###|...'}.items()})


def word(d, x, y, s, c, k=1):
    """3x5 pixel font, k = whole-number scale."""
    for ch in s:
        g = F3[ch]
        for j, row in enumerate(g):
            for i, q in enumerate(row):
                if q == '#':
                    d.rectangle((x + i * k, y + j * k, x + i * k + k - 1, y + j * k + k - 1), fill=c)
        x += (len(g[0]) + 1) * k
    return x


def art(d, x, y, rows, pal):
    """Pixel map: one letter per pixel, '.' = nothing."""
    for j, row in enumerate(rows.split()):
        for i, ch in enumerate(row):
            if ch != '.':
                d.point((x + i, y + j), pal[ch])


def planet(d, cx, cy, r, body, dark, ring):
    d.arc((cx - r * 1.9, cy - r * .7, cx + r * 1.9, cy + r * .7), 180, 360, fill=ring)
    d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=body)
    d.chord((cx - r, cy - r, cx + r, cy + r), 20, 160, fill=dark)
    d.arc((cx - r * 1.9, cy - r * .7, cx + r * 1.9, cy + r * .7), 0, 180, fill=ring)


# cold slate blues, so grandpa's warm room stays the cosy one
S = [rgb(c) for c in ('1c1e38', '2a2d50', '3a3f68', '4c5482', '646e9e', '8490bc', 'b4c0e0', 'e4ecfc')]
SCREEN, SCREENL = rgb('58c8cc'), rgb('b8f4ec')
CASE = [rgb(c) for c in ('5c5470', '8c84a0', 'b8b0c4', 'dcd4dc')]
DESK = [rgb(c) for c in ('6c4860', '9c6c78', 'c49488', 'dcb09c')]
ORANGE = rgb('ff9450')
ROWS = [100, 107, 117, 132, 154, 187, 240]
LINES = [((109, 100), (0, 209)), ((142, 100), (50, 240)), ((171, 100), (122, 240)), ((198, 100), (187, 240))]


def lx(i, y):
    (x0, y0), (x1, y1) = LINES[i]
    return x0 + (x1 - x0) * (y - y0) / (y1 - y0)


def monitor(d, cx, top, w=16, h=26, on=True):
    x0 = cx - w // 2
    d.rounded_rectangle((x0, top, x0 + w - 1, top + h - 5), 3, fill=INK)
    d.rounded_rectangle((x0 + 1, top + 1, x0 + w - 2, top + h - 6), 2, fill=CASE[2])
    d.line((x0 + 3, top + 1, x0 + w - 4, top + 1), fill=CASE[3])
    d.line((x0 + w - 2, top + 3, x0 + w - 2, top + h - 7), fill=CASE[1])
    for i in range(3):
        d.line((x0 + 5, top + 3 + i * 2, x0 + w - 6, top + 3 + i * 2), fill=CASE[1])
    if h > 14:
        d.rectangle((x0 + 2, top + 9, x0 + w - 3, top + h - 7), fill=INK)
        d.rectangle((x0 + 3, top + 10, x0 + w - 4, top + h - 8), fill=SCREEN if on else S[0])
        d.line((x0 + 4, top + 11, x0 + 7, top + 11), fill=SCREENL)
        d.line((x0 + 4, top + 13, x0 + 5, top + 13), fill=SCREENL)
        d.rectangle((cx - 3, top + h - 4, cx + 2, top + h - 3), fill=INK)


def desk(d, m, a, b, y0, c, e, y1):
    """Desk top: back edge a..b at y0, front edge c..e at y1. m mirrors x."""
    leg = rgb('54384c')
    for x in (c + 4, e - 5):
        d.rectangle(sorted((m(x), m(x + 1))) [0:1] + [y1, max(m(x), m(x + 1)), y1 + 8], fill=leg)
    d.polygon([(m(a), y0), (m(b), y0), (m(e), y1), (m(c), y1)], fill=DESK[2])
    d.line((m(a), y0, m(b), y0), fill=DESK[3])
    d.line((m(c), y1, m(e), y1), fill=DESK[0])
    d.line((m(c), y1 - 1, m(e), y1 - 1), fill=DESK[1])


def keyboard(d, cx, y):
    d.rounded_rectangle((cx - 9, y, cx + 8, y + 4), 1, fill=INK)
    d.rectangle((cx - 8, y + 1, cx + 7, y + 3), fill=CASE[2])
    for j in range(2):
        for i in range(-7 + j, 7, 2):
            d.point((cx + i, y + 1 + j), CASE[0])


def chair(d, cx, top, c, cl):
    d.rounded_rectangle((cx - 7, top, cx + 6, 244), 3, fill=INK)
    d.rounded_rectangle((cx - 6, top + 1, cx + 5, 244), 2, fill=c)
    d.line((cx - 4, top + 1, cx + 3, top + 1), fill=cl)
    d.line((cx - 5, top + 3, cx - 5, 239), fill=cl)


def mouse(d, x, y):
    d.ellipse((x - 2, y - 2, x + 1, y + 2), fill=INK)
    d.point([(x - 1, y - 1), (x, y - 1), (x - 1, y), (x, y)], CASE[3])


HAIR = dict(
    mop="""
...kkkkk...
..khhHhhkk.
.khhHhhhhhk
khhhhhhhhhk
khhHhhhhhhk
khhhhhhhhhk
khhhhhhhdhk
.khdhhhdhk.
..kdkhdkk..
...kssk....""",
    tail="""
...kkkkk...
..khHHhhk..
.khHhhhhhk.
khHhhhhhhhk
khhhhhhhhhk
khhhhhhhhhk
.khhhhhhdk.
.kkhhhhdkk.
...kppk....
...khhk....
..khhhdk...
..khhhdk...
...khdk....
...kdk.....""",
    bun="""
....kkk....
...khHhk...
...kkkkk...
..khhHhhk..
.khhHhhhhk.
khhhhhhhhhk
khhhhhhhhhk
.khhhhhhdk.
.kkhhhhdkk.
...kssk....""",
    short="""
...kkkkk...
..khHHhhk..
.khhhhhhhk.
khhhhhhhhhk
ksdhhhhhdsk
kskhhhhhksk
.kkssssskk.
..ksssssk..
...ksssk...""")


def worker(d, cx, top, style, hair, shirt, skin, l, r, seat, t=0, jog=(0, 0)):
    """Seen from behind. l, r = hand positions; t nudges a typing pose by one pixel."""
    sh, sd = shirt
    y = top + 10
    for hx, hy, s in ((*l, -1), (*r, 1)):                       # sleeves then hands
        a = (cx + s * 6, y + 5)
        d.line((*a, hx, hy + 2), fill=INK, width=5)
        d.line((*a, hx, hy + 2), fill=sh if s < 0 else sd, width=3)
        if s < 0:
            hx, hy = hx + jog[0], hy + jog[1]                    # only the hand moves, the sleeve stays
        d.ellipse((hx - 2, hy - 2, hx + 2, hy + 2), fill=INK)
        d.rectangle((hx - 1, hy - 1, hx + 1, hy + 1), fill=skin)
        d.point((hx - 1, hy - 1), rgb('ffe0c0'))
    d.rounded_rectangle((cx - 9, y, cx + 8, y + 22), 5, fill=INK)
    d.rounded_rectangle((cx - 8, y + 1, cx + 7, y + 22), 4, fill=sh)
    d.line((cx + 7, y + 5, cx + 7, y + 22), fill=sd)
    chair(d, cx, y + 6, *seat)
    art(d, cx - 6, top + t, HAIR[style], dict(k=INK, h=hair[0], H=hair[1], d=hair[2], s=skin, p=ORANGE))


def block(im, m, st, right):
    """One bank of cubicles. m maps left-bank x to picture x."""
    d = ImageDraw.Draw(im)
    top = lambda y: [(m(lx(0, y)), y), (m(lx(3, y)), y)]
    d.polygon([(m(109), 100), (m(198), 100), (m(187), 240), (m(-31), 240)], fill=S[2])
    spots = [None, None, [(103, 128), (143, 128), (179, 128)], [(91, 145), (135, 145), (176, 145)], [(60, 172), (116, 172), (167, 172)], [(33, 197), (102, 199), (162, 202)]]
    for r in range(6):
        y0, y1 = ROWS[r], ROWS[r + 1]
        layer = im.copy()
        d = ImageDraw.Draw(layer)
        for c in range(3):
            a, b, e = lx(c, y0), lx(c + 1, y0), lx(c + 1, y1)
            d.polygon([(m(a), y0), (m(b), y0), (m(e), y1), (m(lx(c, y1)), y1)], fill=S[2])          # side panel in shade
            d.polygon([(m(a), y0), (m(b), y0), (m(e), y1), (m(a), y1)], fill=S[4])                  # lit back panel
            if r > 2:
                d.polygon([(m(a), y0), (m(b), y0), (m(lx(c + 1, y0 + 3)), y0 + 3), (m(a), y0 + 3)], fill=S[3])
        if spots[r]:
            for c, (x, y) in enumerate(spots[r]):
                if r == 4:
                    desk(d, m, x - 14, x + 19, 183, x - 17, x + 23, 197)
                if r == 5:
                    n = (y0 + 25, [(24, 63, 9, 50, 226), (93, 126, 81, 121, 228), (144, 186, 140, 183, 231)][c])
                    p0, p1, q0, q1, yf = n[1]
                    d.polygon([(m(p0), 232), (m(p1), 232), (m(q1), 240), (m(q0), 240)], fill=S[3])   # floor shadow
                    desk(d, m, p0, p1, n[0], q0, q1, yf)
                w, h = {2: (12, 12), 3: (14, 14), 4: (15, 24), 5: (16, 26)}[r]
                monitor(d, m(x), y, w, h, on=not (r == 4 and c == 1 and right))
                if r == 4 and c != 1:
                    d.ellipse((m(x) - 5, 183, m(x) + 4, 192), fill=INK)
                    d.ellipse((m(x) - 4, 184, m(x) + 3, 192), fill=rgb(('5c3854', '', 'c87c50')[c]))
        if r == 4:                                              # notice and a candle-lit cupcake
            x = m(129)
            d.rectangle((x - 3, 165, x + 3, 176), fill=INK)
            d.rectangle((x - 2, 166, x + 2, 175), fill=S[6])
            planet(d, x, 170, 1.4, ORANGE, ORANGE, S[3])
            x = m(134)
            d.rectangle((x - 2, 182, x + 1, 186), fill=rgb('f49cb0'))
            d.line((x, 178, x, 181), fill=S[7])
            d.point((x, 177), C['gold'])
        if r == 5:
            people(d, m, st, right)
        mask = Image.new('1', (W, H))
        ImageDraw.Draw(mask).polygon([(m(lx(0, y0)), y0), (m(lx(3, y0)), y0), (m(lx(3, y1)), y1), (m(lx(0, y1)), y1)], fill=1)
        im.paste(layer, (0, 0), mask)
    d = ImageDraw.Draw(im)
    for i in range(4):                                          # partition rails
        d.line((m(LINES[i][0][0]), 100, m(LINES[i][1][0]), LINES[i][1][1]), fill=S[7])
    for y in ROWS[:-1]:
        d.line([*top(y)], fill=S[7])


def people(d, m, st, right):
    t = st.get('typeR' if right else 'typeL', 0)
    x0, x1, x2 = m(33), m(102), m(162)
    for x, y in ((x0 + 21, 192), (x0 + 32, 197)) if not right else ((x0 - 24, 193), (x0 - 36, 197)):
        d.rectangle((x - 3, y, x + 3, y + 9), fill=S[6])
        d.line((x - 1, y + 3, x + 1, y + 3), fill=S[3])
        d.line((x - 1, y + 5, x + 1, y + 5), fill=S[3])
        d.point((x, y), rgb('f0506c'))
    for x, y in ((x0, 218), (x1, 219), (x2, 223)):
        keyboard(d, x, y)
    mx = x0 + 13 if not right else x0 - 13
    mouse(d, mx, 219)
    if not right:
        worker(d, x0 - 1, 211, 'mop', [rgb(c) for c in ('e0a03c', 'ffd070', 'b06c34')], (rgb('d8505c'), rgb('a03858')), rgb('f4bc94'), (x0 - 7, 220 - t), (x0 + 5, 219 + t), (S[2], S[4]))
        mouse(d, x1 + 13, 221)
        worker(d, x1, 214, 'tail', [rgb(c) for c in ('5c3454', '8c5478', '40243c')], (rgb('4c9c80'), rgb('34706c')), rgb('d89070'), (x1 - 7, 221), (x1 + 13, 221), (S[2], S[4]))
        chair(d, x2 - 5, 231, S[2], S[4])
        d.rectangle((x2 - 17, 216, x2 - 12, 223), fill=C['gold'])
        d.line((x2 - 16, 218, x2 - 13, 218), fill=C['goldd'])
        d.line((x2 - 16, 220, x2 - 14, 220), fill=C['goldd'])
    else:
        mouse(d, x2 - 13, 221)
        d.rounded_rectangle((x2 + 13, 217, x2 + 18, 223), 1, fill=INK)
        d.rectangle((x2 + 14, 218, x2 + 17, 222), fill=ORANGE)
        worker(d, x2 + 4, 225, 'short', [rgb(c) for c in ('4c4470', '7468a0', '342c50')], (rgb('58a4c0'), rgb('3c7498')), rgb('a8685c'), (x2 - 5, 231), (x2 + 13, 231), (S[2], S[4]))
        q = st.get('mouse', 0)
        mouse(d, x1 - 13 + (0, 1, 2)[q], 221 - (0, 1, 0)[q])
        worker(d, x1 + 1, 214, 'bun', [rgb(c) for c in ('f07848', 'ffb070', 'b84c44')], (rgb('6c74d8'), rgb('4c4ca4')), rgb('f4bc94'), (x1 - 13, 221), (x1 + 8, 222), (S[2], S[4]), jog=((0, 1, 2)[q], -(0, 1, 0)[q]))
        worker(d, x0, 211, 'short', [rgb(c) for c in ('a0c060', 'd0e48c', '6c8c50')], (rgb('c89c48'), rgb('946c44')), rgb('e0a080'), (x0 - 4, 220 - t), (x0 + 6, 219 + t), (S[2], S[4]))


def manager(d, x, y, flip):
    """Silhouette watching from behind the glass."""
    k, g = rgb('1c4478'), rgb('c0f4fc')
    f = -1 if flip else 1
    d.ellipse((x - 4, y, x + 4, y + 9), fill=k)
    d.rectangle((x - 3, y - 4, x + 3, y + 1), fill=k)                     # top hat
    d.line((x - 6, y + 1, x + 6, y + 1), fill=k)
    d.line((x - 3, y + 4, x - 1, y + 4), fill=g)
    d.line((x + 1, y + 4, x + 3, y + 4), fill=g)
    d.polygon([(x - 5, y + 10), (x + 5, y + 10), (x + 5, y + 21), (x - 5, y + 21)], fill=k)
    d.polygon([(x - 1, y + 10), (x + 1, y + 10), (x, y + 14)], fill=g)
    d.rectangle((x - 4, y + 21, x - 2, y + 28), fill=k)
    d.rectangle((x + 2, y + 21, x + 4, y + 28), fill=k)
    d.line((x + f * 5, y + 11, x + f * 9, y + 15), fill=k, width=2)       # cup held out
    d.rectangle((x + f * 9 - 1, y + 12, x + f * 9 + 1, y + 14), fill=g)


def side_window(im, m, flip):
    q = [(m(29), 59), (m(87), 53), (m(87), 96), (m(35), 123), (m(29), 124)]
    layer = Image.new('RGB', (W, H), rgb('4c9cd8'))
    d = ImageDraw.Draw(layer)
    xs = sorted((m(29), m(88)))
    d.polygon([(m(29), 97), (m(88), 86), (m(88), 125), (m(29), 125)], fill=rgb('74c4ec'))
    for i in range(5):
        d.line((m(29), 101 + i * 7, m(88), 88 + i * 3), fill=rgb('5cacdc'))
    for x0, x1 in ((40, 30), (56, 50), (72, 74)):
        d.line((m(x0), 92, m(x1), 125), fill=rgb('5cacdc'))
    d.polygon([(m(37), 70), (m(46), 69), (m(46), 93), (m(37), 95)], fill=rgb('3c84c4'))   # far door
    d.rectangle((*sorted((m(39), m(43)))[:1], 73, sorted((m(39), m(43)))[1], 78), fill=rgb('9ce4f4'))
    manager(d, m(62), 79, flip)
    for off in (0, 9):                                                                    # glare
        a = np.array(layer)
        g = np.abs((XX - m(74)) + (YY - 70) * .7 * (1 if not flip else 1) - off) < (2.6 if off == 0 else 1)
        light_up(a, g, rgb('b0f0ff'), .35)
        layer = Image.fromarray(a, 'RGB')
    mask = Image.new('1', (W, H))
    ImageDraw.Draw(mask).polygon(q, fill=1)
    im.paste(layer, (0, 0), mask)
    d = ImageDraw.Draw(im)
    d.line([*q, q[0]], fill=INK, width=4)
    d.line([*q, q[0]], fill=S[4], width=2)
    d.line((m(30), 58, m(87), 52), fill=S[6])


BIG_L, SMALL_L = [24, 61, 92, 128, 162, 196, 232, 266, 300, 336, 370, 404], [144, 179, 213, 248, 283, 317]


def lamp(d, x, y, k):
    """Little flying-saucer pendant; k=1 near row, 0 far row."""
    d.line((x, 0, x, y), fill=INK)
    w, h = ((5, 5), (9, 8))[k]
    d.pieslice((x - w, y, x + w, y + h * 2), 180, 360, fill=INK)
    d.pieslice((x - w + 1, y + 1, x + w - 1, y + h * 2 - 1), 180, 360, fill=S[4])
    d.arc((x - w + 1, y + 1, x + w - 1, y + h * 2 - 1), 190, 270, fill=S[6])
    d.line((x - w - 1, y + h, x + w + 1, y + h), fill=INK)
    b = (3, 6)[k]
    d.pieslice((x - b, y + h - b, x + b, y + h + b + 1), 0, 180, fill=rgb('fff4c8'))
    d.line((x - b + 1, y + h + 1, x + b - 1, y + h + 1), fill=rgb('ffffff'))


def office(**st):
    im = Image.new('RGB', (W, H), S[1])
    d = ImageDraw.Draw(im)
    d.rectangle((109, 0, 336, 119), fill=S[3])
    d.polygon([(0, 0), (426, 0), (336, 11), (109, 11)], fill=S[4])
    d.line([(0, 0), (109, 11), (336, 11), (426, 0)], fill=S[1])
    d.line((109, 11, 109, 119), fill=S[1])
    d.line((336, 11, 336, 119), fill=S[1])
    for x in (125, 180, 269, 317):
        d.line((x, 12, x, 118), fill=S[2])
        d.line((x + 1, 12, x + 1, 118), fill=S[4])
    for x in (12, 100, 345, 414):
        d.line((x, 0, x, 239), fill=rgb('24264a'))
    # light pools
    a = np.array(im)
    dist = np.min([np.hypot(XX - x, (YY - 26) * .8) for x in BIG_L], 0)
    for r, k in ((44, .07), (30, .09), (18, .13), (12, .16)):
        light_up(a, dist < r, rgb('c8d4ff'), k)
    im = Image.fromarray(a, 'RGB')
    d = ImageDraw.Draw(im)
    # company sign
    planet(d, 205, 49, 8, ORANGE, rgb('d86050'), rgb('ffe0a8'))
    d.line((199, 45, 202, 43), fill=rgb('ffd0a0'))
    x = 223
    for g in ('####.|##.##|##.##|##.##|####.|####.|##.##|##.##|##.##', '####.|##.##|##.##|####.|##.##|##.##|##.##|##.##|####.', '##|##|##|##|##|##|##|##|##', '######|######|..##..|..##..|..##..|..##..|..##..|..##..|..##..'):
        for j, row in enumerate(g.split('|')):
            for i, q in enumerate(row):
                if q == '#':
                    d.point((x + i + 1, 45 + j + 1), S[1])
                    d.point((x + i, 45 + j), S[7])
        x += len(g.split('|')[0]) + 2
    word(d, 196, 69, 'STAY IN ORBIT.', S[6])
    # work / rest lamps
    on = st.get('work', 1)
    if on:
        a = np.array(im)
        for r, k in ((7.6, .25), (5.6, .35)):
            light_up(a, np.hypot(XX - 197, YY - 89) < r, rgb('58f090'), k)
        im = Image.fromarray(a, 'RGB')
        d = ImageDraw.Draw(im)
    for x, c, l in ((197, rgb('48e078') if on else rgb('2c7058'), rgb('d8ffe0') if on else rgb('4c9474')), (240, rgb('803454'), rgb('a85070'))):
        d.ellipse((x - 4, 85, x + 4, 93), fill=INK)
        d.ellipse((x - 3, 86, x + 3, 92), fill=c)
        d.rectangle((x - 1, 87, x, 88), fill=l)
    word(d, 206, 87, 'WORK', S[7])
    word(d, 248, 87, 'REST', S[5])
    for x in (126, 163, 282, 317):                              # round vents
        d.ellipse((x - 6, 49, x + 6, 61), fill=INK)
        d.ellipse((x - 5, 50, x + 5, 60), fill=S[5])
        for y in (53, 55, 57):
            d.line((x - 3, y, x + 3, y), fill=S[1])
    for x in (133, 288):                                        # shuttered windows
        d.rectangle((x, 68, x + 21, 97), fill=INK)
        d.rectangle((x + 1, 69, x + 20, 95), fill=S[6])
        for q in (x + 2, x + 12):
            for y in range(71, 94, 2):
                d.line((q, y, q + 7, y), fill=S[2])
        d.line((x + 1, 96, x + 20, 96), fill=S[4])
    mir = lambda v: 447 - v
    side_window(im, lambda v: v, False)
    side_window(im, mir, True)
    # aisle: checkered floor running to the back wall
    d = ImageDraw.Draw(im)
    a = np.array(im)
    fl = (YY >= 119) & (XX >= 196) & (XX <= 256)
    z = 1 / np.maximum(YY - 78, 1)
    chk = (np.floor((XX - 226) * z * 2.6 + .5) + np.floor(560 * z)).astype(int) % 2
    a[fl & (chk == 0)] = rgb('a8c4dc')
    a[fl & (chk == 1)] = rgb('dce4f0')
    a[fl & (YY < 124)] = (a[fl & (YY < 124)] * .75).astype(np.uint8)
    im = Image.fromarray(a, 'RGB')
    d = ImageDraw.Draw(im)
    d.line((198, 118, 254, 118), fill=INK)
    d.line((198, 117, 254, 117), fill=S[5])
    for m in ((lambda v: v), (lambda v: 452 - v)):              # end faces of the partitions
        d.polygon([(m(198), 100), (m(200), 107), (m(201), 119), (m(197), 240), (m(187), 240)], fill=S[2])
        d.line([(m(200), 107), (m(201), 119), (m(197), 240)], fill=S[1])
    block(im, lambda v: int(round(v)), st, False)
    block(im, lambda v: int(round(452 - v)), st, True)
    d = ImageDraw.Draw(im)
    for x in SMALL_L:
        lamp(d, x, 5, 0)
    for x in BIG_L:
        lamp(d, x, 12, 1)
    return im.convert('RGBA')


# name: (sheet x, y, w, h, room x, room y, room state)
OVER = {**{f'typeL{i}': (264 + 19 * i, 581, 19, 17, 22, 211, dict(typeL=i)) for i in range(2)}, **{f'mouse{i}': (305 + 12 * i, 581, 12, 12, 332, 215, dict(mouse=i)) for i in range(3)},
        **{f'typeR{i}': (460 + 13 * i, 581, 13, 17, 414, 211, dict(typeR=i)) for i in range(2)}, **{f'work{i}': (426 + 16 * i, 581, 16, 16, 189, 81, dict(work=1 - i)) for i in range(2)}}

if __name__ == '__main__':
    out = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), 'compare')
    im = office()
    im.resize((1708, 960), 0).save(f'{out}/office_room.png')
    im.crop((0, 185, 215, 240)).resize((1505, 385), 0).save(f'{out}/z1.png')
    im.crop((212, 185, 427, 240)).resize((1505, 385), 0).save(f'{out}/z2.png')
    base = np.array(im)
    for k, (_, _, w, h, x, y, s) in OVER.items():               # state changes must stay inside the pasted cell
        q = np.any(np.array(office(**s)) != base, 2)
        q[y:y + h, x:x + w] = False
        print(k, 'pixels changing outside the cell:', int(q.sum()), np.argwhere(q)[:3].tolist())
