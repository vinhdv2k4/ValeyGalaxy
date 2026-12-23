"""Studio logo cells of TitleButtons.png: round emblem 85x69 (day, dusk, surprised; 2 frames each) and the 111x60 name plates."""
import math, os, random, sys
import numpy as np
from PIL import Image, ImageDraw
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), 'v2'))
from pix import rgb, star_poly
from sheet_intro import INK, C
from office_room import art
from title_logo import GOLD, NIGHT, LEAF, glyph, grow, down, GL

W, H, CX, CY, R = 85, 69, 42, 34, 30
BODY = """
.....kkkkkk.....
....kyyyyyyk....
...kyYYyyyyyk...
...krrrrrrrrk...
.kkyyyyyyyyyykk.
kyYyyyyyyyyyyyok
.kkkooooooookkk.
...khhhhhhhhk...
...khhhhhhhhk...
...kkhhhhhhkk...
..kRRrrrrrrrk...
..kkrrrrrrrkk...
.kcCccccccccck..
.kCcbbbbbbccck..
kcCcbBbbbbcccdk.
kcCcbBbbbbcccdk.
kcccbbbbbbccddk.
kkccbbbbbbccdkk.
.kppkkkkkkppPk..
..kkkkkkkkkkk..."""
FACE = ['...khsssssshk...', '..kksesssseskk..', '...ksssmmsssk...']
FOX = """
.kk.....kk....
.kok...kok....
.kpokkkopk....
kooooooooook..
kooooooooook..
kooooooooook..
.koooooooook..
..kkooooookkk.
..koooooookook
.kooooooookook
.koooooooookok
.kooooooookwwk
.koooooooookwk
..kkkkkkkkkkk."""


def scene(t, f, shock=False):
    """t 'day' / 'dusk', f frame 0/1. Bands of flat colour, back to front."""
    day = t == 'day'
    P = dict(zip(('s0', 's1', 's2', 's3', 'cl', 'cs', 'm0', 'm1', 'm2', 'v0', 'v1', 'w', 'wl', 'g0', 'g1', 'g2', 'g3'), [rgb(c) for c in (
        '2c7cec 4ca4f8 7cc8fc b4e8fc ffffff c4e4fc 7c90e4 9cb4f4 e8f0ff 5cb4b0 7cd0a0 54bce8 d0f8ff 2c7050 48a04c 7ccc4c c8ec6c' if day else
        '2c2470 5c3c98 b45ca0 f89c84 ffc8a8 c878a8 4c3c90 7c58a8 ffc0a0 3c4c88 50689c e88c9c ffe0b8 1c3458 2c5468 44786c 88a870').split()]))
    im = Image.new('RGB', (W, H), P['s0'])
    d = ImageDraw.Draw(im)
    for y, c in ((14, 's1'), (24, 's2'), (34, 's3')):
        d.rectangle((0, y, W, H), fill=P[c])
    if not day:
        for x, y in ((38, 8), (52, 12), (61, 9), (30, 15), (66, 19), (47, 18)):
            d.point((x, y), rgb('fff4c8'))
        d.ellipse((53, 12, 61, 20), fill=rgb('fff4c8'))
        d.ellipse((51, 10, 58, 17), fill=P['s0'])
        im.paste(P['s1'], (50, 14, 54, 18))
    # big cumulus on the left, small ones to the right
    puffs = [(20, 27, 9), (30, 21, 8), (38, 27, 9), (27, 32, 9), (45, 32, 6), (15, 33, 8), (62, 27, 5), (68, 29, 5), (56, 30, 4), (74, 30, 4)]
    for x, y, r in puffs:
        d.ellipse((x - r, y - r, x + r, y + r), fill=P['cs'])
    for x, y, r in puffs:
        d.ellipse((x - r, y - r, x + r - 3, y + r - 4), fill=P['cl'])
    for x0, y, x1 in ((18, 30, 25), (20, 31, 28), (31, 25, 36), (33, 26, 40), (22, 36, 32), (36, 34, 43)):      # soft folds
        d.line((x0, y, x1, y), fill=P['cs'])
    for x0, y, x1 in ((50, 9 + f, 56), (60, 14 + f, 65), (46, 14, 49)):
        d.line((x0, y, x1, y), fill=P['s2'] if day else P['s1'])
    # distant peak, valley, winding river
    d.polygon([(36, 43), (46, 38), (52, 39), (60, 29), (64, 33), (70, 38), (85, 41), (85, 50), (36, 50)], fill=P['m0'])
    d.polygon([(60, 29), (52, 39), (56, 42), (60, 37)], fill=P['m1'])
    d.polygon([(60, 29), (57, 33), (59, 34), (61, 32), (63, 33)], fill=P['m2'])
    d.polygon([(0, 42), (30, 41), (48, 43), (66, 41), (85, 43), (85, 69), (0, 69)], fill=P['v0'])
    d.polygon([(46, 45), (62, 43), (85, 46), (85, 52), (60, 50)], fill=P['v1'])
    # wide lake with a soft shore instead of a thin river
    d.polygon([(52, 46), (62, 44), (74, 45), (85, 44), (85, 55), (76, 57), (66, 54), (58, 53), (51, 50)], fill=P['wl'])
    d.polygon([(53, 47), (62, 45), (74, 46), (85, 45), (85, 54), (76, 55), (66, 52), (58, 51), (52, 49)], fill=P['w'])
    for x0, y, x1 in ((56, 48, 61), (65 + f, 50, 70 + f), (60, 46, 64), (70, 53, 73)):
        d.line((x0, y, x1, y), fill=P['wl'])
    for x, y in ((44, 45), (46, 46), (68, 43), (71, 43)):         # little farm roofs and trees
        d.rectangle((x, y - 1, x + 1, y), fill=rgb('e8745c') if x == 68 else P['g0'])
    # near hill, sloping down to the right
    hill = [(0, 49), (12, 48), (26, 50), (42, 53), (56, 57), (68, 61), (80, 67), (80, 69), (0, 69)]
    d.polygon(hill, fill=P['g1'])
    d.line(hill[:7], fill=P['g3'], width=2)
    d.polygon([(0, 53), (18, 53), (36, 56), (54, 61), (64, 65), (40, 62), (18, 58), (0, 58)], fill=P['g2'])
    d.polygon([(0, 61), (20, 62), (44, 66), (60, 69), (0, 69)], fill=P['g0'])
    r = random.Random(4)
    for i in range(16):                                        # blades sway one pixel
        x = r.randrange(12, 66)
        y = int(np.interp(x, [p[0] for p in hill[:7]], [p[1] for p in hill[:7]])) + r.randrange(0, 9)
        d.line((x, y, x + (f if i % 2 else 0), y - 2), fill=P['g3'] if i % 3 else P['g2'])
    for x, y, c in ((19, 57, 'ff9cb8'), (24, 61, 'ffffff'), (55, 62, 'ff9cb8'), (15, 53, 'ffffff'), (46, 63, 'ffd84c'), (33, 63, 'ff9cb8'), (59, 60, 'ffffff')):
        d.point([(x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)], rgb(c))
        d.point((x, y), C['gold'])
    # tree framing the left edge
    d.polygon([(10, 52), (13, 38), (11, 22), (15, 14), (19, 16), (17, 26), (18, 40), (21, 52)], fill=INK)
    d.polygon([(12, 51), (14, 38), (13, 22), (16, 16), (16, 27), (17, 41), (19, 51)], fill=rgb('8c5848') if day else rgb('54385c'))
    d.line([(14, 48), (15, 38), (14, 24)], fill=rgb('bc8460') if day else rgb('84587c'))
    dark, mid, lit = (LEAF[0], LEAF[1], LEAF[2]) if day else (rgb('142c50'), rgb('24506c'), rgb('448474'))
    lobes = [(14, 13, 8), (22, 8, 8), (32, 5, 7), (8, 21, 7), (41, 3, 5), (18, 18, 5)]
    for q, c, k in ((1, INK, 0), (0, dark, 0), (-1, mid, 1), (-3, lit, 2)):
        for x, y, s in lobes:
            d.ellipse((x - s - q - k, y - s - q - k, x + s + q - k, y + s + q - k), fill=c)
    for x, y in ((12, 24), (24, 15), (33, 12), (40, 8), (20, 22), (28, 14)):
        d.point([(x, y), (x + 1, y)], mid)
    # farmer and fox
    pal = dict(k=INK, y=C['gold'], Y=GOLD[4], o=GOLD[1], r=rgb('e8505c'), R=rgb('ff8c80'), h=rgb('8c4c3c'), c=rgb('6c5cc8'), C=rgb('9c8cf0'), d=rgb('4c3c98'), b=rgb('b4704c'), B=rgb('e0a070'),
               p=rgb('5c4c6c'), P=rgb('443858'), s=rgb('f8c09c'), e=INK, m=rgb('b03c50'))
    rows = BODY.split()
    if shock:
        rows[7:10] = FACE
    bx, by = 27, 35 - (1 if shock and f else 0)
    art(d, bx, by, '\n'.join(rows), pal)
    q = [[(30, 46), (26, 45), (22, 47), (19, 45)], [(30, 46), (26, 47), (22, 45), (19, 46)]][f]      # scarf in the wind
    d.line(q, fill=INK, width=4)
    d.line(q, fill=pal['r'], width=2)
    art(d, 45, 43, FOX, dict(k=INK, o=rgb('f08c4c'), p=rgb('f8b4a0'), w=rgb('fff4e0')))
    d.line([(48, 53), (47, 55)], fill=rgb('c86440'))
    d.line((49, 55, 54, 55), fill=rgb('c86440'))
    if shock:
        for x in (34, 50):
            d.rectangle((x - 1, 23 if x == 34 else 32, x + 2, 32 if x == 34 else 41), fill=INK)
            y = 24 if x == 34 else 33
            d.rectangle((x, y, x + 1, y + 4), fill=C['gold'])
            d.rectangle((x, y + 6, x + 1, y + 7), fill=C['gold'])
    if not day:                                                # fireflies
        for x, y in ((24, 44 + f), (61, 55 - f), (22, 58), (66, 50 + f)):
            d.point((x, y), rgb('fff08c'))
            d.point([(x - 1, y), (x + 1, y)], rgb('a8b878'))
    return im


def emblem(t, f, shock=False):
    im = Image.new('RGBA', (W, H))
    yy, xx = np.mgrid[0:H, 0:W]
    dist = np.hypot(xx - CX, yy - CY)
    a = np.array(im)
    s = np.array(scene(t, f, shock))
    for r, c in ((R + 3.6, INK), (R + 2.6, GOLD[2]), (R + .6, INK)):
        a[dist < r] = (*c, 255)
    ring = (dist < R + 2.6) & (dist >= R + .6)
    a[ring & (yy + xx < CX + CY - 14)] = (*GOLD[4], 255)
    a[ring & (yy + xx > CX + CY + 16)] = (*GOLD[1], 255)
    m = dist < R - .3
    a[m, :3] = s[m]
    a[m, 3] = 255
    im = Image.fromarray(a, 'RGBA')
    d = ImageDraw.Draw(im)
    d.polygon(star_poly(CX, 5, 6.4, 0, .5), fill=INK)
    d.polygon(star_poly(CX, 5, 4.4, 0, .5), fill=GOLD[4] if f else GOLD[3])
    a = np.array(im)
    a[..., 3] = np.where(a[..., 3] > 0, 255, 0)
    return Image.fromarray(a, 'RGBA')


def plate(f):
    """Name plate beside the emblem. Shows the game's name until a studio name is chosen."""
    im = Image.new('RGBA', (111, 60))
    m = Image.new('1', (111, 60))
    for word, y in (('GALAXY', 6), ('VALLEY', 29)):
        x = 4
        for ch in word:
            g = 'g' if ch == 'G' else ch
            glyph(m, g, x, y, 14, 18, 3 if ch in 'AXYV' else 4)
            x += 17
    m = np.array(m)
    a = np.array(im)
    ext = m | down(m, 1) | down(m, 2)
    a[grow(ext, 1)] = (*INK, 255)
    a[ext & ~m] = (*GOLD[0], 255)
    yy = np.mgrid[0:60, 0:111][0]
    for lim, c in ((0, GOLD[4]), (.35, GOLD[3]), (.7, GOLD[2])):
        a[m & (((yy - 6) % 23) / 18 >= lim)] = (*c, 255)
    im = Image.fromarray(a, 'RGBA')
    d = ImageDraw.Draw(im)
    d.line((8, 54, 98, 54), fill=INK, width=3)
    d.line((8, 54, 98, 54), fill=GOLD[2])
    for i, x in enumerate((8, 53, 98)):
        d.polygon(star_poly(x, 54, 5.4, 0, .5), fill=INK)
        d.polygon(star_poly(x, 54, 3.4, 0, .5), fill=GOLD[4] if (i + f) % 2 else GOLD[3])
    return im


CELLS = {**{f'day{i}': (85 * i, 306, 85, 69) for i in range(2)}, **{f'dusk{i}': (85 * i, 375, 85, 69) for i in range(2)}, 'shock0': (176, 375, 85, 69), 'shock1': (260, 375, 85, 69), 'plate0': (171, 311, 111, 60), 'plate1': (282, 311, 111, 60)}


def build():
    return {**{f'day{i}': emblem('day', i) for i in range(2)}, **{f'dusk{i}': emblem('dusk', i) for i in range(2)}, **{f'shock{i}': emblem('day', i, True) for i in range(2)}, **{f'plate{i}': plate(i) for i in range(2)}}


if __name__ == '__main__':
    out = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), 'compare')
    p = build()
    b = Image.new('RGB', (3 * 89, 73), '#ffffff')
    for i, k in enumerate(('day0', 'dusk0', 'shock0')):
        b.paste(p[k], (i * 89 + 2, 2), p[k])
    b.resize((b.width * 6, b.height * 6), 0).save(f'{out}/sheet_Studio_logo_x6.png')
    def splash(k, i):                                          # TitleMenu splash at 1/3 scale: emblem at w/2-87, text at w/2
        m = Image.new('RGBA', (320, 180), (255, 255, 255, 255))
        for s, x, y in ((p[f'{k}{i}'], 160 - 87, 90 - 34), (p[f'plate{i}'], 160, 90 - 30)):
            m.alpha_composite(s, (x, y))
        return m
    splash('day', 0).convert('RGB').resize((1280, 720), 0).save(f'{out}/sheet_Studio_splash.png')
    from sheet_jojacorps import gif
    gif([splash('day', i // 1 % 2) for i in range(10)] + [splash('shock', i % 2) for i in range(6)] + [splash('dusk', i % 2) for i in range(10)], (960, 540), f'{out}/sheet_Studio_splash.gif', 200)
