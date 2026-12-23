"""Grandpa half of Minigames/jojacorps.png (1200x800). Same cells and overlay offsets as GrandpaStory.cs. No reference pixel is reused.
The office half of the sheet is still empty here, so the output is NOT a drop-in yet."""
import math, os, random, sys
import numpy as np
from PIL import Image, ImageDraw
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, 'v2'))
from pix import rgb, star_poly, noise, light_up
from sheet_intro import INK, C, ink
from sheet_clouds import report
ART = os.path.dirname(HERE)
REF = os.path.join(ART, '..', 'Assets', 'Content', 'Minigames', 'jojacorps.png')
W, H = 427, 240
YY, XX = np.mgrid[0:H, 0:W].astype(float)
BLACK = (0, 0, 0)
NIGHT = rgb('0c0820')


def poly_mask(pts):
    m = Image.new('1', (W, H))
    ImageDraw.Draw(m).polygon(pts, fill=1)
    return np.array(m)


def shape(d, pts, fill, w=1):
    """Filled polygon with an ink contour."""
    d.polygon(pts, fill=fill)
    d.line([*pts, pts[0]], fill=INK, width=w)


# --------------------------------------------------------------- walls and floor
def wall_pattern():
    """0 plain, 1 vine, 2 star, 3 moon; half-drop repeat of 36x34."""
    im = Image.new('L', (W, 110))
    d = ImageDraw.Draw(im)
    for i in range(-1, 14):
        for j in range(-1, 5):
            x, y = i * 36, j * 34 + (17 if i % 2 else 0)
            d.arc((x + 8, y - 8, x + 26, y + 10), 20, 160, fill=1)
            d.arc((x + 22, y + 2, x + 34, y + 14), 190, 350, fill=1)
            d.arc((x + 4, y + 8, x + 20, y + 24), 200, 340, fill=1)
            for u, v in ((9, 4), (24, 3), (30, 1), (12, 7)):
                d.line((x + u, y + v, x + u + 2, y + v - 2), fill=1)
            d.ellipse((x - 5, y - 5, x + 4, y + 4), fill=3)
            d.ellipse((x - 2, y - 6, x + 6, y + 2), fill=0)
            d.point((x + 2, y - 2), 2)
            for u, v in ((17, 14), (0, 14)):
                d.line((x + u - 2, y + v, x + u + 2, y + v), fill=2)
                d.line((x + u, y + v - 2, x + u, y + v + 2), fill=2)
            d.point([(x + 12, y + 17), (x + 26, y + 10)], fill=2)
    return np.array(im)


WALL = np.array([[rgb(k) for k in row] for row in (('201a54', '2a2466', '4c4088', '5c5088'), ('302c78', '3c3a8c', '7460b4', '9c84b0'), ('46449a', '5654ac', 'b088d0', 'f0c488'))], np.uint8)
FLOOR = [rgb(k) for k in ('fff6b0', 'ffe272', 'f8bc4c', 'dc9044', 'a86450', '6c4258')]
FIRE = (353, 98)


def backdrop(v):
    a = np.zeros((H, W, 3), np.uint8)
    dw = np.hypot(XX - FIRE[0], (YY - 60) * 1.15)
    lvl = np.where(dw < 152 + 5 * v, 2, np.where(dw < 262 + 7 * v, 1, 0))
    a[:104] = WALL[lvl[:104], wall_pattern()[:104]]
    a[98:104] = np.array([rgb('3a2450'), rgb('58345c'), rgb('8c5060')], np.uint8)[lvl[98:104]]
    a[98] = a[103] = INK
    # floor: hard-edged pools of firelight over planks
    df = np.hypot(XX - FIRE[0], (YY - 122) * 1.75)
    f = np.zeros((H, W), int)
    for i, r in enumerate((58, 100, 156, 222, 292)):
        f[df > r + (4 + i) * v] = i + 1
    a[104:] = np.array(FLOOR, np.uint8)[f[104:]]
    lines = (104, 122, 140, 158, 176, 194, 212)
    r = random.Random(6)
    dark = np.zeros((H, W), bool)
    grain = np.zeros((H, W), bool)
    for y in lines:
        dark[y] = True
        x = r.randint(10, 60)
        while x < W:
            dark[y:y + 18, x] = True
            for _ in range(2):
                gx, gy = x + r.randint(6, 40), y + r.randint(4, 14)
                grain[gy, gx:gx + r.randint(6, 16)] = True
            x += r.randint(56, 110)
    dark[:104] = grain[:104] = False
    a[dark] = (a[dark] * .74).astype(np.uint8)
    a[grain] = (a[grain] * .9).astype(np.uint8)
    return a


# ------------------------------------------------------------------- props
def window(d):
    d.rectangle((48, 3, 104, 59), fill=INK)
    d.rectangle((49, 4, 103, 58), fill=rgb('c8884c'))
    d.line((49, 4, 103, 4), fill=rgb('f0c078'))
    d.line((49, 4, 49, 58), fill=rgb('f0c078'))
    d.rectangle((52, 7, 100, 53), fill=INK)
    for i, c in enumerate(('1c2c7c', '24409c', '3058b8', '4478d0')):
        d.rectangle((53, 8 + i * 11, 99, min(52, 18 + i * 11)), fill=rgb(c))
    r = random.Random(8)
    for _ in range(24):
        d.point((r.randint(54, 98), r.randint(9, 40)), rgb(r.choice(('8cb4f0', 'fff6e8', 'c4d8fc'))))
    for i in range(16):                                   # the star seed again, falling past the window
        d.line((60 + i, 13 + i * .62, 61 + i, 13 + i * .62), fill=rgb('4c78d8' if i < 5 else 'a4c4f8' if i < 10 else 'ffe58a'))
    d.polygon(star_poly(78, 24, 4.4, .2, .5), fill=C['gold'])
    d.point((77, 23), C['creaml'])
    d.polygon([(53, 48), (62, 43), (72, 47), (84, 41), (99, 47), (99, 52), (53, 52)], fill=rgb('1c3c74'))
    d.rectangle((75, 7, 77, 53), fill=rgb('c8884c'))
    d.rectangle((52, 30, 100, 32), fill=rgb('c8884c'))
    d.line((75, 7, 75, 53), fill=rgb('f0c078'))
    d.line((52, 30, 100, 30), fill=rgb('f0c078'))
    d.rectangle((47, 55, 105, 59), fill=INK)              # sill
    d.rectangle((48, 56, 104, 58), fill=rgb('f0c078'))
    d.line((48, 58, 104, 58), fill=rgb('a8643c'))


def charm(im):
    """Gold moon-and-star mobile between window and chimney."""
    t = Image.new('RGBA', (18, 30))
    d = ImageDraw.Draw(t)
    d.ellipse((2, 5, 14, 17), fill=C['gold'])
    d.ellipse((6, 3, 17, 14), fill=(0, 0, 0, 0))
    d.arc((2, 5, 14, 17), 130, 220, fill=C['creaml'])
    d.line((8, 0, 8, 4), fill=C['goldd'])
    d.line((8, 17, 8, 21), fill=C['goldd'])
    d.polygon(star_poly(8, 24, 4, 0, .48), fill=C['gold'])
    d.point((8, 23), C['creaml'])
    t = ink(t)
    im.paste(t, (247, 3), t)


def stones(d, x0, y0, x1, y1, seed, row=11):
    """Rounded field stones, warmer the closer they are to the fire."""
    r = random.Random(seed)
    d.rectangle((x0, y0, x1, y1), fill=rgb('4a2848'))
    y = y0 + 1
    while y < y1 - 2:
        h = min(row, y1 - y)
        x = x0 + 1 - (r.randint(4, 9) if r.random() < .5 else 0)
        while x < x1:
            w = r.randint(12, 20)
            a, b = max(x, x0 + 1), min(x + w, x1 - 1)
            if b - a > 3:
                k = max(0, 1 - math.hypot((a + b) / 2 - FIRE[0], y - 84) / 74)
                t = [('7c5484', 'a47898', '5c3c6c'), ('a86878', 'd89c90', '7c4868'), ('d0784c', 'f8b468', '9c5054')][min(2, int(k * 3 + r.random() * .5))]
                d.rounded_rectangle((a, y, b, y + h - 2), 2, fill=rgb(t[2]))
                d.rounded_rectangle((a, y, b - 1, y + h - 3), 2, fill=rgb(t[0]))
                d.line((a + 2, y, b - 3, y), fill=rgb(t[1]))
                if b - a > 9:
                    d.point([(a + 4, y + 4), (b - 5, y + h - 5)], fill=rgb(t[2]))
            x += w + 2
        y += h


def telescope(d):
    d.rounded_rectangle((320, 6, 383, 30), 2, fill=INK)
    d.rounded_rectangle((321, 7, 382, 29), 2, fill=rgb('8c4a3c'))
    d.line((323, 7, 380, 7), fill=rgb('d08858'))
    d.rectangle((323, 9, 380, 27), outline=rgb('6a3438'))
    d.rounded_rectangle((342, 8, 361, 13), 1, fill=C['goldd'])
    d.rectangle((343, 9, 360, 12), fill=C['gold'])
    d.line((346, 10, 357, 10), fill=rgb('a8643c'))
    for x0, x1, h in ((326, 339, 2), (339, 356, 3), (356, 374, 4)):
        d.rectangle((x0 - 1, 21 - h - 1, x1 + 1, 21 + h + 1), fill=INK)
        d.rectangle((x0, 21 - h, x1, 21 + h), fill=rgb('4c6cc0') if x0 == 339 else C['gold'])
        d.line((x0, 21 - h + 1, x1, 21 - h + 1), fill=rgb('9cbcf8') if x0 == 339 else C['creaml'])
        d.line((x0, 21 + h, x1, 21 + h), fill=rgb('30448c') if x0 == 339 else C['goldd'])
    d.rectangle((375, 16, 377, 26), fill=INK)
    d.rectangle((376, 17, 376, 25), fill=C['glassl'])


def fire_box(a, v):
    m = poly_mask([(313, 118), (313, 75), (318, 69), (326, 67), (380, 67), (388, 69), (393, 75), (393, 118)])
    d = np.hypot(XX - 353, (YY - 100) * 1.1)
    a[m] = rgb('6a2440')
    for r, c in ((40, 'a83c3c'), (31, 'e06434'), (22, 'f89438'), (13, 'ffc85c')):
        a[m & (d < r + 1.5 * v)] = rgb(c)
    return m


def logs(d, ox, oy):
    """Two crossed logs, drawn both in the room and in every flame frame."""
    b, l, k = rgb('a8583c'), rgb('e09058'), rgb('6a3038')
    shape(d, [(ox + 10, oy + 14), (ox + 18, oy + 10), (ox + 62, oy + 20), (ox + 60, oy + 27), (ox + 52, oy + 27)], b)
    d.line((ox + 18, oy + 12, ox + 58, oy + 21), fill=l)
    d.rounded_rectangle((ox + 3, oy + 21, ox + 70, oy + 33), 5, fill=INK)
    d.rounded_rectangle((ox + 4, oy + 22, ox + 69, oy + 32), 4, fill=b)
    d.line((ox + 9, oy + 23, ox + 60, oy + 23), fill=l)
    d.line((ox + 8, oy + 31, ox + 64, oy + 31), fill=k)
    for x in (16, 30, 47):
        d.line((ox + x, oy + 27, ox + x + 6, oy + 27), fill=k)
    d.ellipse((ox + 60, oy + 22, ox + 69, oy + 32), fill=rgb('e0a870'))
    d.ellipse((ox + 62, oy + 24, ox + 67, oy + 30), outline=b)


def flame(d, x, base, h, w, sway):
    for k, c in ((1, 'e85830'), (.74, 'ff9c38'), (.46, 'ffdc68'), (.24, 'fffbe0')):
        hh, ww = h * (.35 + .65 * k) if k < 1 else h, w * k
        d.polygon([(x - ww, base - ww * .7), (x - ww * .7, base - hh * .45), (x + sway * k, base - hh), (x + ww * .8, base - hh * .4), (x + ww, base - ww * .7), (x + ww * .5, base), (x - ww * .5, base)], fill=rgb(c))


def fire(f):
    im = Image.new('RGBA', (74, 42))
    d = ImageDraw.Draw(im)
    wave = lambda p, m: m * math.sin(f * math.pi / 2 + p)      # period 4 frames, so the loop closes
    for x, h, w, p in ((17, 19, 6, 0), (32, 22, 7, 1.7), (46, 21, 7, 3.3), (59, 17, 6, 4.6)):
        flame(d, x, 26, h + wave(p, 2.6), w, wave(p + 1, 2.4))
    d.rounded_rectangle((2, 34, 71, 41), 3, fill=rgb('e85830'))
    d.rectangle((0, 38, 73, 41), fill=rgb('e85830'))
    d.rounded_rectangle((8, 35, 65, 39), 2, fill=rgb('ff9c38'))
    logs(d, 0, 0)
    for x, h, w, p in ((24, 11, 4, 2.2), (39, 13, 5, .6), (53, 10, 4, 3.9)):
        flame(d, x, 29, h + wave(p, 1.6), w, wave(p + 2, 1.6))
    for i, (x, y) in enumerate(((22, 9), (40, 5), (54, 8), (30, 3))):
        d.point((x + (f * 2 + i) % 5, (y - f * 2 - i) % 11), rgb('ffdc68'))
    return im


def grate():
    im = Image.new('RGBA', (70, 32))
    d = ImageDraw.Draw(im)
    d.rectangle((0, 27, 69, 31), fill=INK)
    d.rectangle((1, 28, 68, 29), fill=rgb('8c84a8'))
    for i in range(8):
        x = i * 9 + (0 if i < 4 else 1)
        d.rectangle((x, 15, x + 3, 30), fill=INK)
        d.rectangle((x + 1, 16, x + 2, 29), fill=rgb('8c84a8'))
        d.line((x + 1, 16, x + 1, 26), fill=rgb('dcd8ec'))
        d.polygon([(x + 1, 13), (x + 2, 13), (x + 3, 15), (x, 15)], fill=C['gold'])
    return im


def fireplace(im, v):
    d = ImageDraw.Draw(im)
    d.rectangle((316, 0, 387, 46), fill=INK)
    stones(d, 317, 0, 386, 45, 3)
    d.rectangle((295, 62, 409, 120), fill=INK)
    stones(d, 296, 62, 408, 119, 4, 12)
    # keystone arch and glowing mouth
    a = np.array(im)
    m = poly_mask([(309, 120), (309, 73), (316, 66), (325, 63), (381, 63), (390, 66), (397, 73), (397, 120)])
    a[m] = INK
    m = poly_mask([(310, 120), (310, 74), (317, 67), (326, 64), (380, 64), (389, 67), (396, 74), (396, 120)])
    a[m] = rgb('f0a45c')
    fire_box(a, v)
    im = Image.fromarray(a, 'RGB')
    d = ImageDraw.Draw(im)
    d.rectangle((309, 118, 397, 120), fill=INK)
    # timber mantel
    d.polygon([(300, 44), (404, 44), (410, 51), (410, 63), (294, 63), (294, 51)], fill=INK)
    d.polygon([(301, 45), (403, 45), (408, 51), (296, 51)], fill=rgb('e09858'))
    d.rectangle((295, 52, 409, 62), fill=rgb('a8583c'))
    d.line((295, 52, 409, 52), fill=rgb('ffc880'))
    d.rectangle((295, 60, 409, 62), fill=rgb('7c3c40'))
    for x, y, l in ((302, 56, 22), (334, 57, 30), (372, 55, 26), (350, 54, 12)):
        d.line((x, y, x + l, y), fill=rgb('8c4438'))
    telescope(d)
    # framed photo of the grandchild
    d.rectangle((362, 32, 376, 48), fill=INK)
    d.rectangle((363, 33, 375, 47), fill=C['gold'])
    d.rectangle((365, 35, 373, 45), fill=C['glass'])
    d.ellipse((366, 36, 372, 42), fill=C['hair'])
    d.rectangle((367, 39, 371, 42), fill=C['skin'])
    d.point([(368, 40), (370, 40)], fill=INK)
    d.rectangle((366, 43, 372, 45), fill=C['gold'])
    # potted star sprout
    d.polygon([(390, 44), (398, 44), (397, 50), (391, 50)], fill=INK)
    d.polygon([(391, 45), (397, 45), (396, 49), (392, 49)], fill=rgb('d87450'))
    d.line((394, 40, 394, 44), fill=rgb('3c9a48'))
    d.line((391, 41, 393, 43), fill=rgb('74d060'))
    d.line((395, 43, 397, 41), fill=rgb('74d060'))
    d.polygon(star_poly(394, 38, 3.6, 0, .5), fill=C['gold'])
    logs(d, 317, 74)
    g = grate()
    im.paste(g, (320, 75), g)
    return im


# ---------------------------------------------------------------- bed and grandpa
QUILT = [(42, 117), (48, 107), (60, 101), (83, 96), (89, 88), (101, 82), (120, 79), (132, 73), (143, 70), (162, 76), (180, 80), (190, 90), (200, 99), (214, 107), (226, 116), (233, 121),
         (200, 137), (165, 150), (137, 160), (125, 160), (90, 147), (60, 137), (42, 132)]


def quilt(a):
    m = poly_mask(QUILT)
    bottom = np.where(m.any(0), H - 1 - np.argmax(m[::-1], 0), 0)
    up = bottom[None, :] - YY
    n = noise(44, 46, 17, W, H) * .65 + noise(45, 17, 9, W, H) * .35
    ridge = np.exp(-((YY - (118 - (XX - 60) * .17)) / 13) ** 2)          # the sleeper's legs
    t = .30 + n * .62 + ridge * .34 - np.clip((20 - up) / 40, 0, 1)
    tone = np.digitize(t, (.42, .62, .86, 1.04))
    a[m] = np.array([rgb(k) for k in ('2a2874', '3a3c9c', '4c58c0', '6478dc', '86a0f4')], np.uint8)[tone][m]
    moon = m & poly_mask([(84, 99), (90, 86), (122, 78), (136, 84), (112, 100)])
    a[moon] = np.array([rgb(k) for k in ('3c70b8', '4c94d0', '68b8e4', '94dcf4', 'c4f4fc')], np.uint8)[np.clip(tone, 0, 4)][moon]
    a[m & (up < 9)] = rgb('2a2468')
    a[m & (up >= 5) & (up < 7)] = C['gold']
    a[m & (up >= 4) & (up < 5)] = C['goldd']
    im = Image.fromarray(a, 'RGB')
    d = ImageDraw.Draw(im)
    st = [(62, 118), (80, 108), (98, 121), (118, 108), (142, 116), (134, 134), (108, 139), (150, 96), (170, 106), (156, 138), (78, 131), (178, 133), (199, 127)]
    for i, j in ((0, 1), (1, 2), (2, 3), (3, 4), (4, 5), (5, 6), (3, 7), (7, 8), (5, 9), (2, 10), (9, 11), (11, 12)):     # stitched constellations
        (x0, y0), (x1, y1) = st[i], st[j]
        k = int(math.hypot(x1 - x0, y1 - y0) // 3)
        for q in range(2, k - 1):
            if q % 2 == 0:
                d.point((x0 + (x1 - x0) * q / k, y0 + (y1 - y0) * q / k), rgb('aebcff'))
    for i, (x, y) in enumerate(st):
        d.polygon(star_poly(x, y, 3.6 if i % 3 else 5, .2 * (i % 3), .45), fill=C['gold'])
        d.point((x, y - 1), C['creaml'])
    for p in ([(66, 111), (78, 114), (94, 113)], [(112, 128), (124, 121), (130, 125)], [(140, 103), (152, 104), (166, 98)]):
        d.line(p, fill=rgb('2e3090'))
    d.line([*QUILT, QUILT[0]], fill=INK)
    d.line([(49, 107), (61, 102), (82, 97)], fill=rgb('86a0f4'))
    return im


def bed_frame(d):
    w, l, k = rgb('b86c48'), rgb('f0b074'), rgb('7c4040')
    for x, y0, y1 in ((42, 130, 168), (124, 156, 198), (265, 98, 147)):
        d.rectangle((x - 1, y0, x + 6, y1), fill=INK)
        d.rectangle((x, y0, x + 5, y1 - 1), fill=w)
        d.line((x + 5, y0, x + 5, y1 - 1), fill=l)
        d.line((x, y0, x, y1 - 1), fill=k)
        d.rectangle((x, y1 - 5, x + 5, y1 - 4), fill=k)


def bedding(d):
    shape(d, [(226, 77), (231, 76), (270, 95), (270, 101), (264, 102)], rgb('b86c48'))
    d.line((230, 77, 268, 96), fill=rgb('f0b074'))
    d.ellipse((263, 89, 273, 99), fill=INK)
    d.ellipse((264, 90, 272, 98), fill=C['gold'])
    d.point([(266, 92), (267, 92)], fill=C['creaml'])
    shape(d, [(214, 100), (263, 100), (264, 111), (231, 123), (222, 114)], rgb('5c4c98'))      # mattress
    d.line((262, 109, 233, 120), fill=rgb('8470c0'))
    shape(d, [(212, 86), (232, 80), (240, 84), (263, 99), (238, 108), (222, 106)], rgb('fff0dc'))   # big pillow
    d.polygon([(224, 105), (238, 107), (261, 99), (248, 98), (234, 101)], fill=rgb('d8c4dc'))
    shape(d, [(208, 97), (220, 99), (236, 107), (226, 116), (214, 108)], rgb('e0e4ff'))
    d.line([(213, 101), (222, 105), (228, 111)], fill=rgb('a8b0e8'))


def sheet_fold(d):
    p = [(134, 72), (143, 70), (158, 71), (166, 77), (176, 72), (184, 74), (184, 85), (192, 94), (205, 101), (214, 108), (203, 107), (186, 100), (177, 90), (160, 89), (148, 84)]
    shape(d, p, rgb('e0e4ff'))
    d.polygon([(148, 83), (160, 88), (177, 89), (170, 83), (156, 80)], fill=rgb('a8b0e8'))
    d.line([(166, 78), (172, 82), (180, 84)], fill=rgb('8890d8'))
    d.line([(188, 95), (198, 101), (206, 104)], fill=rgb('a8b0e8'))


def grandpa(d, mouth):
    """Sleepy face tilted on the pillow: closed eyes, bushy brows, round nose, silver beard.
    mouth: 0 shut, 1 open, 2 half open. Everything that changes stays inside the 18x18 patch at (189, 69)."""
    b0, b1, b2, b3 = (rgb(k) for k in ('f4f2ff', 'd8d4f0', 'b4acd8', '8c84b8'))      # silver hair
    sk, sl, sd = rgb('f4b48c'), rgb('ffd4ac'), rgb('d08470')
    # pillow behind the head
    d.ellipse((204, 72, 232, 99), fill=INK)
    d.ellipse((205, 73, 231, 98), fill=rgb('fff0dc'))
    d.polygon([(211, 96), (222, 97), (230, 89), (230, 82), (221, 91)], fill=rgb('d8c4dc'))
    # nightcap
    shape(d, [(197, 65), (202, 60), (212, 59), (221, 64), (227, 73), (228, 82), (223, 83), (219, 77), (213, 72)], rgb('5a4cb4'))
    d.line([(203, 61), (212, 60), (220, 65), (225, 72)], fill=rgb('8c80e0'))
    d.point([(208, 63), (216, 67), (222, 74)], fill=C['gold'])
    d.polygon(star_poly(227, 86, 5.4, .2, .5), fill=INK)
    d.polygon(star_poly(227, 86, 4, .2, .5), fill=C['gold'])
    # beard first, face on top of it
    shape(d, [(186, 76), (182, 81), (180, 87), (183, 92), (187, 93), (190, 97), (195, 95), (199, 98), (203, 94), (207, 93), (211, 87), (212, 80), (200, 78)], b1)
    d.polygon([(182, 88), (187, 90), (191, 94), (196, 92), (200, 95), (204, 91), (209, 89), (206, 92), (203, 93), (199, 97), (195, 94), (190, 96), (187, 92), (184, 91)], fill=b2)
    for q in ([(185, 82), (184, 86), (186, 89)], [(190, 86), (190, 90), (192, 92)], [(198, 89), (199, 92)], [(205, 87), (204, 90)]):
        d.line(q, fill=b3)
    d.line([(187, 80), (186, 84)], fill=b0)
    d.line([(194, 88), (195, 91)], fill=b0)
    d.line([(202, 88), (202, 91)], fill=b0)
    # face
    shape(d, [(190, 77), (191, 71), (195, 67), (201, 66), (208, 69), (212, 75), (212, 81), (207, 84), (198, 82)], sk)
    d.line([(192, 72), (195, 68), (200, 67)], fill=sl)
    d.line([(211, 76), (211, 80), (207, 83)], fill=sd)
    # fur brim of the cap
    shape(d, [(190, 71), (193, 65), (200, 62), (208, 65), (214, 72), (215, 81), (211, 81), (209, 74), (202, 69), (195, 69)], rgb('fff6ec'))
    d.line([(203, 67), (209, 71), (212, 77), (212, 80)], fill=rgb('dccce4'))
    # brows, closed eyes, cheeks
    d.line((192, 71, 196, 71), fill=b0)
    d.line((191, 72, 194, 72), fill=b1)
    d.line((203, 73, 207, 75), fill=b0)
    d.line((204, 74, 208, 76), fill=b1)
    d.point([(192, 74), (193, 75), (194, 75), (195, 74)], fill=INK)
    d.point([(202, 77), (203, 78), (204, 78), (205, 78), (206, 77)], fill=INK)
    d.line((191, 77, 192, 77), fill=rgb('f08c84'))
    d.line((205, 80, 208, 80), fill=rgb('f08c84'))
    # moustache, two wings under the nose
    left = [(198, 79), (193, 78), (187, 76), (183, 78), (186, 81), (192, 83), (197, 83)]
    right = [(197, 79), (202, 81), (208, 83), (212, 87), (207, 88), (200, 86), (196, 83)]
    for w in (left, right):
        d.polygon(w, fill=b0)
    d.line([(189, 76), (187, 75), (183, 77), (181, 79)], fill=INK)      # tips stand clear of the linen
    d.line([(209, 83), (213, 87), (212, 89)], fill=INK)
    d.line([(182, 78), (186, 82), (192, 84), (196, 84)], fill=b3)
    d.line([(197, 84), (200, 87), (207, 89), (212, 88)], fill=b3)
    if mouth == 1:
        d.polygon([(192, 84), (198, 84), (198, 86), (193, 86)], fill=INK)
        d.line((194, 86, 197, 86), fill=rgb('e0606c'))
    elif mouth == 2:
        d.line((193, 85, 198, 85), fill=INK)
    # nose
    d.ellipse((195, 74, 201, 80), fill=rgb('a8506c'))
    d.ellipse((195, 74, 200, 79), fill=rgb('f09c84'))
    d.rectangle((196, 75, 197, 76), fill=rgb('ffd0b4'))


def arm(d, hand):
    s, sl, sd = rgb('e07078'), rgb('ffa8a0'), rgb('a8486c')
    sleeve = [(204, 93), (210, 91), (215, 98), (213, 107), (205, 115), (196, 121), (190, 114), (199, 108), (203, 101)]
    if hand == 'letter':
        shape(d, [(159, 114), (186, 114), (186, 126), (159, 126)], rgb('fff4dc'))
        d.line((160, 115, 172, 121), fill=rgb('c8a490'))
        d.line((185, 115, 174, 121), fill=rgb('c8a490'))
        d.line((160, 125, 185, 125), fill=rgb('e8d0b8'))
        d.ellipse((169, 117, 176, 124), fill=rgb('b03458'))
        d.polygon(star_poly(172.5, 120.5, 3, 0, .5), fill=C['gold'])
    shape(d, sleeve, s)
    d.line([(210, 92), (214, 98), (212, 106)], fill=sl)
    d.polygon([(191, 115), (199, 109), (203, 103), (204, 110), (196, 119)], fill=sd)
    for a, b in (((203, 98), (213, 101)), ((201, 104), (211, 108)), ((196, 110), (203, 116))):      # pyjama stripes
        d.line((*a, *b), fill=rgb('fff0dc'))
    d.line((189, 113, 196, 121), fill=rgb('fff0dc'), width=2)
    # sleeve is painted after the hand so the cuff always covers the wrist
    key = dict(k=rgb('5c2c48'), s=rgb('f4b48c'), l=rgb('ffd4ac'), d=rgb('d08470'))
    for y, row in enumerate(HAND['open' if hand == 'open' else 'curl']):
        for x, ch in enumerate(row):
            if ch in key:
                d.point((174 + x, 113 + y), key[ch])
    d.line((189, 113, 195, 120), fill=rgb('fff0dc'), width=2)


# drawn pixel by pixel at (174, 113): a gap under the thumb and a full dark line between the fingers
HAND = dict(open="""
......kkkkk...kkk...
.....kllllskkklssk..
......kkkssslllsssk.
.........kkssssssssk
...........kksssssdk
....kkkkkkk.ksssssdk
...klllllsskksssssdk
...ksssssssssssssddk
..kkkkkkkkkkkssssddk
.klllllllsssssssssdk
.kssssssssssssssssdk
..kkkkkkkkkkkssssddk
...klllllssssssssddk
...ksssssssssssssdk.
....kkkkkkkkksssddk.
......kllssssssdkk..
.......kkkkkkkkk....""".split(), curl="""
.........kkkk.kkk...
.......kkllllklssk..
......kllskssllsssk.
......kskkkssssssssk
.......k...ksssssddk
........kkkkksssssdk
......kkllllsssssddk
.....kllssssssssssdk
.....ksskkkkkssssddk
.....kkklllllsssssdk
....kllssssssssssddk
....ksskkkkkkssssddk
....kkkllllssssssddk
.....kllssssssssddk.
.....kkkkkkksssddkk.
......kllsssssdkk...
.......kkkkkkkk.....""".split())


def silhouettes(d):
    n, e = NIGHT, rgb('2c5478')
    r = random.Random(3)
    for a, l in ((-2.5, 26), (-2.1, 34), (-1.75, 40), (-1.4, 38), (-1.05, 34), (-.7, 26)):          # fern in a pot
        for q in range(0, l, 2):
            x, y = 18 + math.cos(a) * q, 178 + math.sin(a) * q + (q / l) ** 3 * 9
            d.ellipse((x - 1, y - 1, x + 1, y + 1), fill=n)
            s = 5 * (1 - q / l) + 2
            for t in (a - 1.1, a + 1.1):
                d.line((x, y, x + math.cos(t) * s, y + math.sin(t) * s), fill=n)
                d.point((x + math.cos(t) * s, y + math.sin(t) * s), rgb('24505c'))
    d.polygon([(10, 176), (27, 176), (25, 188), (12, 188)], fill=n)
    d.line((26, 178, 25, 186), fill=rgb('6a4050'))
    d.polygon([(0, 187), (58, 189), (66, 194), (66, 218), (0, 218)], fill=n)
    d.line([(36, 189), (58, 190), (65, 194), (65, 217)], fill=e)
    d.ellipse((66, 199, 102, 240), fill=n)                # yarn basket
    for i in range(4):
        d.arc((70 + i * 5, 202 + i, 92 + i * 3, 236), 200, 300, fill=rgb('9c6440'), width=2)
    ch = [(344, 218), (347, 208), (353, 201), (362, 202), (370, 204), (374, 196), (382, 181), (394, 172), (408, 168), (427, 167), (427, 218)]
    d.polygon(ch, fill=n)
    for w, c in ((3, 'a03c4c'), (1, 'ff9c4c')):
        d.line(ch[:10], fill=rgb(c), width=w)


def room(v=0, mouth=0, hand='letter'):
    a = backdrop(v)
    # window glow and moonbeam, flat steps
    for r, k in ((58, .10), (42, .12)):
        light_up(a, (np.hypot(XX - 76, (YY - 32) * 1.05) < r) & (YY < 104), rgb('4ca8e8'), k)
    light_up(a, poly_mask([(54, 60), (100, 60), (142, 104), (82, 104)]), rgb('6cd0f0'), .3)
    im = Image.fromarray(a, 'RGB')
    d = ImageDraw.Draw(im)
    window(d)
    charm(im)
    im = fireplace(im, v)
    a = np.array(im)
    sh = poly_mask([(42, 133), (130, 160), (172, 150), (190, 157), (132, 182), (76, 196), (46, 168)]) | poly_mask([(176, 158), (268, 142), (272, 147), (190, 163)])
    sh &= YY >= 104
    a[sh] = (a[sh] * np.array((.62, .55, .68))).astype(np.uint8)
    # hearth light on the wall beside the chimney
    im = Image.fromarray(a, 'RGB')
    d = ImageDraw.Draw(im)
    bed_frame(d)
    bedding(d)
    im = quilt(np.array(im))
    d = ImageDraw.Draw(im)
    sheet_fold(d)
    grandpa(d, mouth)
    arm(d, hand)
    silhouettes(d)
    d.rectangle((0, 218, W, H), fill=BLACK)
    a = np.array(im)
    for cx, sx in ((10, -1), (W - 11, 1)):                 # rounded picture corners
        c = ((XX - cx) * sx > 0) & (YY < 10) & (np.hypot(XX - cx, YY - 10) > 10.5)
        a[c] = 0
    return Image.fromarray(a, 'RGB').convert('RGBA')


# ------------------------------------------------------------------ the letter
def seal(im, cx, cy, clip=None):
    s = Image.new('RGBA', im.size)
    d = ImageDraw.Draw(s)
    for a, b in (((cx - 7, cy + 11), (cx - 11, cy + 25)), ((cx + 5, cy + 11), (cx + 8, cy + 24))):   # ribbon tails
        d.polygon([(a[0] - 3, a[1]), (a[0] + 4, a[1]), (b[0] + 4, b[1]), (b[0], b[1] - 3), (b[0] - 4, b[1])], fill=INK)
        d.polygon([(a[0] - 2, a[1]), (a[0] + 3, a[1]), (b[0] + 2, b[1] - 2), (b[0], b[1] - 5), (b[0] - 2, b[1] - 2)], fill=C['gold'])
    for i in range(12):
        t = i * math.pi / 6
        x, y = cx + math.cos(t) * 12.5, cy + math.sin(t) * 12.5
        d.ellipse((x - 4, y - 4, x + 4, y + 4), fill=INK)
    for i in range(12):
        t = i * math.pi / 6
        x, y = cx + math.cos(t) * 12.5, cy + math.sin(t) * 12.5
        d.ellipse((x - 3, y - 3, x + 3, y + 3), fill=rgb('d8486c'))
        d.arc((x - 3, y - 3, x + 3, y + 3), 180, 290, fill=rgb('ff94a4'))
    d.ellipse((cx - 13, cy - 13, cx + 13, cy + 13), fill=rgb('d8486c'))
    d.ellipse((cx - 11, cy - 11, cx + 11, cy + 11), fill=rgb('a42c5c'))
    d.ellipse((cx - 10, cy - 9, cx + 11, cy + 11), fill=rgb('c03c64'))
    d.polygon(star_poly(cx, cy, 9.5, 0, .5), fill=rgb('7c1c4c'))
    d.polygon(star_poly(cx - 1, cy - 1, 8.5, 0, .5), fill=rgb('f07c88'))
    a = np.array(s)
    if clip is not None:
        a[~clip] = 0
    im.alpha_composite(Image.fromarray(a, 'RGBA'))


def envelope(k):
    """0 sealed, 1 flap lifting, 2 open. 131x79 with the paper resting on the bottom edge."""
    im = Image.new('RGBA', (131, 79))
    d = ImageDraw.Draw(im)
    top = (16, 15, 14)[k]
    cr, cs, fold = rgb('fff4dc'), rgb('fbe6c8'), rgb('d4ac98')
    d.rectangle((0, top, 130, 78), fill=INK)
    d.rectangle((1, top + 1, 129, 77), fill=cr)
    n = noise(70, 17, 9, 131, 79)
    a = np.array(im)
    paper = np.all(a[..., :3] == cr, 2)
    a[paper & (n > .64)] = (*cs, 255)
    im = Image.fromarray(a, 'RGBA')
    d = ImageDraw.Draw(im)
    d.rectangle((3, top + 3, 127, 75), outline=rgb('f0c890'))
    d.line((1, 77, 54, 51), fill=fold)
    d.line((129, 77, 75, 51), fill=fold)
    d.line((1, 77, 129, 77), fill=rgb('e4c4a8'))
    yy = np.mgrid[0:79, 0:131][0]
    jag = 41 + (np.arange(131) // 3 % 2) * 2 - (np.arange(131) % 7 == 0)
    if k == 0:
        d.line([(0, 16), (56, 45), (72, 45), (130, 16)], fill=INK)
        d.line([(3, 19), (56, 47)], fill=rgb('e4c4a8'))
        d.line([(127, 19), (72, 47)], fill=rgb('e4c4a8'))
        seal(im, 64, 50)
        return im
    d.polygon([(0, top), (130, top), (76, 44), (54, 44)], fill=rgb('7c6cb8'))            # star-printed lining
    for x, y in ((36, 24), (50, 31), (64, 34), (80, 30), (94, 25), (58, 22), (74, 22)):
        d.polygon(star_poly(x, y, 2.6, 0, .45), fill=rgb('b0a0e0'))
    d.line([(0, top), (54, 44), (76, 44), (130, top)], fill=INK)
    if k == 1:
        d.polygon([(0, 15), (130, 15), (78, 28), (52, 28)], fill=INK)
        d.polygon([(4, 15), (126, 15), (78, 26), (52, 26)], fill=cr)
        d.polygon([(30, 21), (100, 21), (78, 26), (52, 26)], fill=cs)
        d.line((0, 15, 130, 15), fill=INK)
        d.ellipse((50, 23, 79, 31), fill=INK)
        d.ellipse((51, 24, 78, 30), fill=rgb('d8486c'))
        d.line((55, 25, 72, 25), fill=rgb('ff94a4'))
    else:
        d.rectangle((1, 15, 129, 20), fill=rgb('4c3c84'))
        d.line([(0, 14), (54, 44), (76, 44), (130, 14)], fill=INK)
        d.polygon([(0, 14), (130, 14), (80, 2), (50, 2)], fill=INK)
        d.polygon([(6, 13), (124, 13), (79, 3), (51, 3)], fill=cr)
        d.polygon([(22, 13), (108, 13), (78, 6), (52, 6)], fill=rgb('7c6cb8'))
        for x in (44, 57, 70, 84):
            d.polygon(star_poly(x, 10, 2.4, 0, .45), fill=rgb('b0a0e0'))
        d.rounded_rectangle((50, 0, 79, 4), 2, fill=INK)
        d.rounded_rectangle((51, 1, 78, 3), 1, fill=rgb('d8486c'))
        d.line((0, 14, 130, 14), fill=INK)
    seal(im, 64, 50, yy > jag[None, :])
    return im


CELLS = dict(roomA=(427, 0, 427, 240), roomB=(427, 240, 427, 240), **{f'fire{i}': (427 + 74 * i, 480, 74, 42) for i in range(4)}, grate=(427, 522, 70, 32),
             mouth0=(497, 523, 18, 18), mouth1=(515, 523, 18, 18), hand0=(463, 556, 37, 17), hand1=(500, 556, 37, 17), **{f'letter{i}': (729 + 131 * i, 508, 131, 79) for i in range(3)})


def build():
    at = lambda im, x, y, w, h: im.crop((x, y, x + w, y + h))
    p = dict(roomA=room(0), roomB=room(1), grate=grate(), mouth0=at(room(0, 1), 189, 69, 18, 18), mouth1=at(room(0, 2), 189, 69, 18, 18),
             hand0=at(room(0, 0, 'open'), 157, 113, 37, 17), hand1=at(room(0, 0, 'point'), 157, 113, 37, 17), **{f'fire{i}': fire(i) for i in range(4)}, **{f'letter{i}': envelope(i) for i in range(3)})
    s = Image.new('RGBA', (1200, 800))
    for k, (x, y, w, h) in CELLS.items():
        assert p[k].size == (w, h), (k, p[k].size)
        s.paste(p[k], (x, y), p[k])
    return s


def play(s, ms, talk, received):
    """drawGrandpa branch of GrandpaStory.draw, at 1x."""
    c = lambda k: s.crop((CELLS[k][0], CELLS[k][1], CELLS[k][0] + CELLS[k][2], CELLS[k][1] + CELLS[k][3]))
    im = c('roomB' if ms % 300 < 150 else 'roomA')
    im.alpha_composite(c(f'fire{ms % 400 // 100}'), (317, 74))
    im.alpha_composite(c('grate'), (320, 75))
    if talk:
        im.alpha_composite(c(f'mouth{ms % 400 // 200}'), (189, 69))
    if received:
        im.alpha_composite(c('hand0'), (157, 113))
        if ms % 600 < 300:
            im.alpha_composite(c('hand1'), (157, 113))
    return im.convert('RGB')


def main():
    new, ref = build(), Image.open(REF).convert('RGBA')
    new.save(f'{ART}/sheets/jojacorps_grandpa_only.png')
    q = {k: v for k, v in CELLS.items()}
    report(new, ref, q)
    a, b = room(0), new.crop((427, 0, 854, 240))
    for k, (x, y) in dict(mouth0=(189, 69), hand0=(157, 113), hand1=(157, 113)).items():      # overlay borders must melt into the room
        cx, cy, w, h = CELLS[k]
        o, r = np.array(new.crop((cx, cy, cx + w, cy + h)))[..., :3], np.array(b.crop((x, y, x + w, y + h)))[..., :3]
        e = np.zeros((h, w), bool)
        e[0] = e[-1] = e[:, 0] = e[:, -1] = True
        if k != 'mouth0':
            print(f'  {k} border pixels equal to room (letter area excluded):', int((o == r).all(2)[e].sum()), '/', int(e.sum()))
        else:
            print(f'  {k} border pixels equal to room:', int((o == r).all(2)[e].sum()), '/', int(e.sum()))
    g = 6
    c1 = Image.new('RGB', (427 * 2 + g * 3, 240 + g * 2), '#6a8f5a')
    c1.paste(ref.crop((427, 0, 854, 240)), (g, g))
    c1.paste(new.crop((427, 0, 854, 240)), (427 + g * 2, g))
    c1.resize((c1.width * 2, c1.height * 2), 0).save(f'{ART}/compare/sheet_Grandpa_room_ref_vs_new.png')
    c2 = Image.new('RGB', (700, 110 * 2 + g * 3), '#6a8f5a')
    for i, s in enumerate((ref, new)):
        t = s.crop((427, 480, 1122, 590))
        c2.paste(t, (3, g + i * (110 + g)), t)
    c2.resize((2100, c2.height * 3), 0).save(f'{ART}/compare/sheet_Grandpa_parts_ref_vs_new.png')
    play(new, 100, False, False).resize((1281, 720), 0).save(f'{ART}/compare/sheet_Grandpa_ingame.png')
    face = Image.new('RGB', (4 * 64 * 6, 60 * 6))
    for i, f in enumerate((play(new, 100, False, False), play(new, 0, True, False), play(new, 200, True, True), play(new, 400, True, True))):
        face.paste(f.crop((156, 56, 236, 131)).resize((384, 360), 0), (i * 384, 0))
    face.save(f'{ART}/compare/sheet_Grandpa_face_x5.png')
    fr = [play(new, t * 100, t >= 12, t >= 24) for t in range(36)]
    p = fr[0].quantize(256, dither=0)
    fr = [f.quantize(palette=p, dither=0).resize((854, 480), 0) for f in fr]
    fr[0].save(f'{ART}/compare/sheet_Grandpa_ingame.gif', save_all=True, append_images=fr[1:], duration=100, loop=0)


if __name__ == '__main__':
    main()
