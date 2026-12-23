"""Rest of TitleButtons.png: birds, star-dust puff, dancing star seeds, the visitor hidden behind the X of GALAXY."""
import math, random
import numpy as np
from PIL import Image, ImageDraw
from pix import rgb, star_poly
from sheet_intro import INK, C
from office_room import art
from title_logo import GOLD, NIGHT, LEAF, board

BIRD = """
.....kkkk.................
....kttTtkk...........kk..
...kttTTTttkkkkkkkkkkkyk..
.kkktkttttttttttttttttyyk.
kyyyttttttTTTTttttttkkkk..
.kkkkcctttttttttttkkk.....
....kcccccccttkkkk........
.....kkccccckk............
.......kkkkk.............."""


def bird(f):
    """Comet swallow flying left; wing goes up, level, down over 4 frames."""
    im = Image.new('RGBA', (26, 21))
    d = ImageDraw.Draw(im)
    p = dict(k=INK, t=rgb('3ca4c4'), T=rgb('84dce8'), c=rgb('fff0d0'), y=C['gold'])
    by = (8, 7, 6, 5)[f]
    wing = [[(9, by + 3), (16, by + 3), (19, by - 7), (15, by - 5)], [(9, by + 3), (16, by + 3), (21, by - 3), (15, by - 3)],
            [(9, by + 4), (16, by + 4), (21, by + 5), (17, by + 7)], [(9, by + 4), (16, by + 4), (18, by + 13), (13, by + 10)]][f]
    art(d, 0, by, BIRD, p)
    d.polygon(wing, fill=rgb('2874a4'), outline=INK)
    (x0, y0), (x1, y1), (x2, y2), _ = wing
    d.line([(x1 - 1, (y1 + y2) // 2), (x2 - 1, y2 + (1 if y2 < y0 else -1))], fill=rgb('84dce8'))
    return im


def puff(f):
    """Star dust: swells, opens into a ring, scatters."""
    im = Image.new('RGBA', (16, 16))
    d = ImageDraw.Draw(im)
    r = (1.5, 3, 5, 7, 7.5, 7.8, 0, 0)[f]
    pale, lil = rgb('fff8e0'), rgb('c8bcf0')
    if f < 6:
        for i in range(8):
            t = i * math.pi / 4 + f * .2
            q = max(1, r * .42)
            x, y = 7.5 + math.cos(t) * (r - q), 7.5 + math.sin(t) * (r - q)
            d.ellipse((x - q, y - q + 1, x + q, y + q + 1), fill=lil)
        for i in range(8):
            t = i * math.pi / 4 + f * .2
            q = max(1, r * .42)
            x, y = 7.5 + math.cos(t) * (r - q), 7.5 + math.sin(t) * (r - q)
            d.ellipse((x - q, y - q, x + q - 1, y + q - 1), fill=pale)
        if f < 4:
            d.ellipse((7.5 - r * .6, 7.5 - r * .6, 7.5 + r * .6, 7.5 + r * .6), fill=pale)
        else:
            h = (0, 0, 0, 0, 2.5, 5)[f]
            d.ellipse((7.5 - h, 7.5 - h, 7.5 + h, 7.5 + h), fill=(0, 0, 0, 0))
    for x, y in {5: ((1, 1), (14, 13)), 6: ((1, 2), (13, 1), (2, 13), (14, 12), (7, 0)), 7: ((0, 0), (15, 1), (1, 15), (15, 14))}.get(f, ()):
        d.point((x, y), C['gold'])
        if f == 6:
            d.point([(x + 1, y), (x, y + 1)], pale)
    return im


SEED = """
.......k.......
......kck......
.....kcCck.....
kkkkkkcCckkkkkk
kccCCCCCCcccccd
.kcCCccccccckk.
..kccekccekck..
..kcpkccckpck..
.kcccccmcccck..
.kcccccccccddk.
kcccddkkkdcccdk
kkkkk.....kkkkk"""


def dancer(kind, f):
    """Walking star seed. blue sways, orange throws its arms up, green hops and crouches (8 frames)."""
    base = dict(blue=('5cb8f0', 'b8ecff', '3878c8'), orange=('f8ac3c', 'ffe08c', 'c86c34'), green=('6cd058', 'c8f49c', '2c9454'))[kind]
    im = Image.new('RGBA', (16, 16))
    d = ImageDraw.Draw(im)
    c, l, k = (rgb(q) for q in base)
    if kind == 'green':
        cx, top, w, leg = ((8, 3, 0, 0), (8, 4, 1, 0), (8, 5, 1, 0), (8, 3, 0, 0), (8, 1, 0, 1), (8, 0, 0, 1), (8, 1, 0, 1), (8, 3, 0, 0))[f]
    else:
        cx, top, w, leg = ((8, 3, 0, 0), (7, 2, 0, 1), (8, 3, 0, 0), (9, 2, 0, 1))[f]
    cy = top + 6
    rot = {'blue': (0, -.2, 0, .2), 'orange': (0, .22, 0, -.22)}.get(kind, (0,) * 8)[f]
    d.polygon([(x, cy + (y - cy) * (1 - .14 * w)) for x, y in star_poly(cx - .5, cy, 7.6 + w * .4, rot, .62)], fill=INK)
    d.polygon([(x, cy + (y - cy) * (1 - .14 * w)) for x, y in star_poly(cx - .5, cy, 6 + w * .4, rot, .64)], fill=c)
    d.ellipse((cx - 4, cy - 2, cx + 3, cy + 4), fill=c)
    d.point([(cx - 2, cy - 2), (cx - 1, cy - 3), (cx - 3, cy - 1)], l)
    d.line((cx - 2, cy + 4, cx + 1, cy + 4), fill=k)
    d.point([(cx - 3, cy), (cx - 3, cy + 1), (cx + 1, cy), (cx + 1, cy + 1)], INK)
    d.point([(cx - 4, cy + 2), (cx + 2, cy + 2)], rgb('ff8ca0'))
    d.point((cx - 1, cy + 2), INK)
    a, b = ((cx - 3, 14), (cx + 1, 14)) if not leg else ((cx - 4, 13 if kind == 'green' else 14), (cx + 2, 13))
    for x, y in (a, b):                                      # feet stay on row 15 unless hopping
        d.rectangle((x, y - 1, x + 1, y), fill=INK)
        d.point((x, y - 1), k)
    d.line((cx - 1, max(0, top - 2), cx - 1, max(0, top - 1)), fill=LEAF[1])
    d.point((cx, max(0, top - 2)), LEAF[2])
    return im


VISITOR = """
......kk............kk......
.....kook..........kook.....
....koook..........koook....
....kopook.kkkkkk.koopok....
....kopookkwwwwwwkkoopok....
....kooookwggggggwkoooook...
...kkkkkwwggggggggwwkkkkk...
...kwwwwggoooooooogggwwwk...
..kwwggggooooooooooogggwwk..
..kwggggoooooooooooooggWwk..
..kwggGooooooooooooooogWwk..
..kwggooookkoooookkooogWwk..
..kwggoookeekoookeekoogWwk..
..kwggooookkoooookkooogWwk..
..kwggoowwwoookoowwwoogWwk..
..kwgggowwwwwkkwwwwwoggWwk..
...kwgggwwwwwwwwwwwwggWwk...
...kwwgggwwwwwwwwwwggWWwk...
....kwwWggggggggggggWWwk....
.....kkwwWWWWWWWWWWWwkk.....
.......kkkkkkkkkkkkkk......."""


def visitor(wave):
    """Fox in a space suit, waving. 42x68, feet on row 66."""
    im = Image.new('RGBA', (42, 68))
    d = ImageDraw.Draw(im)
    w, s, k = rgb('f4f0ff'), rgb('b8b0dc'), INK
    for x in (13, 22):                                       # legs and boots
        d.rectangle((x, 50, x + 7, 63), fill=k)
        d.rectangle((x + 1, 50, x + 6, 61), fill=w)
        d.rectangle((x + 5, 50, x + 6, 61), fill=s)
        d.rectangle((x - 1, 60, x + 8, 66), fill=k)
        d.rectangle((x, 61, x + 7, 65), fill=rgb('e87c4c'))
    d.rounded_rectangle((11, 32, 31, 53), 4, fill=k)
    d.rounded_rectangle((12, 33, 30, 52), 3, fill=w)
    d.rectangle((27, 35, 30, 50), fill=s)
    d.rectangle((15, 38, 25, 45), fill=k)
    d.rectangle((16, 39, 24, 44), fill=rgb('4c5cc8'))
    d.polygon(star_poly(20, 42, 2.8, 0, .5), fill=C['gold'])
    d.rectangle((12, 48, 30, 49), fill=rgb('e87c4c'))
    def arm(pts):
        d.line(pts, fill=k, width=8)
        d.ellipse((pts[-1][0] - 4, pts[-1][1] - 4, pts[-1][0] + 4, pts[-1][1] + 4), fill=k)
        d.line(pts, fill=w, width=5)
        x, y = pts[-1]
        d.ellipse((x - 3, y - 3, x + 3, y + 3), fill=rgb('e87c4c'))
    arm([(13, 36), (8, 42), (8, 48)])
    arm([(29, 36), (35, 32), (36 if wave else 34, 23 if wave else 26)])
    art(d, 7, 12, VISITOR, dict(k=k, w=w, W=s, g=rgb('5c74d8'), G=rgb('b8d8ff'), o=rgb('f08c4c'), p=rgb('f8b4a0'), e=k))
    return im


def hidden(f, x0=251, y0=26):
    """The X panel slides to the right over 3 frames, the visitor waves, then the light goes out."""
    panel = board().crop((x0, y0, x0 + 42, y0 + 68))
    im = Image.new('RGBA', (42, 68), (*rgb('140c34'), 255))
    d = ImageDraw.Draw(im)
    r = random.Random(5)
    for _ in range(26):
        d.point((r.randrange(2, 40), r.randrange(2, 66)), rgb(r.choice(('50489c', '8c84dc', 'fff4c8'))))
    d.rectangle((0, 63, 41, 67), fill=rgb('241850'))
    if f < 8:
        im.alpha_composite(visitor(f % 2))
    a = np.array(im)
    dim = {6: .55, 7: .25, 8: .5}.get(f, 1)
    a[..., :3] = (a[..., :3] * dim).astype(np.uint8)
    im = Image.fromarray(a, 'RGBA')
    d = ImageDraw.Draw(im)
    d.line((0, 0, 41, 0), fill=INK)
    d.line((0, 67, 41, 67), fill=NIGHT[4])
    for x in (0, 41):
        d.line((x, 0, x, 67), fill=GOLD[1])
    if f < 3:
        s = (10, 20, 31)[f]
        d.line((s - 1, 0, s - 1, 67), fill=INK)
        im.paste(panel.crop((0, 0, 42 - s, 68)), (s, 0))
    return im


CELLS = {**{f'bird{i}': (296 + 26 * i, 227, 26, 21) for i in range(4)}, **{f'puff{i}': (136 + 16 * i, 448, 16, 16) for i in range(8)}, **{f'blue{i}': (136 + 16 * i, 464, 16, 16) for i in range(4)},
         **{f'orange{i}': (200 + 16 * i, 464, 16, 16) for i in range(4)}, **{f'green{i}': (264 + 16 * i, 464, 16, 16) for i in range(8)}, **{f'hidden{i}': (42 * i, 491, 42, 68) for i in range(9)}}


def build():
    p = {}
    for k in CELLS:
        n, i = k[:-1], int(k[-1])
        p[k] = {'bird': bird, 'puff': puff, 'hidden': hidden}[n](i) if n in ('bird', 'puff', 'hidden') else dancer(n, i)
    return p
