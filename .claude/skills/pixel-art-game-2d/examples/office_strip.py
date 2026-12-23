"""Office half of Minigames/jojacorps.png, part 2: the long row of desks (0,600,1200,180, shown at x4) and its overlays."""
import math, os
import numpy as np
from PIL import Image, ImageDraw
from office_room import S, SCREEN, SCREENL, CASE, ORANGE, INK, C, rgb, light_up, star_poly, word, art, planet

W, H = 1200, 200
YY, XX = np.mgrid[0:H, 0:W].astype(float)
P = 131                                                       # cubicle pitch
DX = [110 + P * k for k in range(9)]                          # left edge of each desk
LAMPS = (237, 489, 751, 1013)
WOOD = [rgb(c) for c in ('6c7098', '8c94bc', 'acb4d4', 'd8e0f4')]


def lit(im, mask, c, k):
    a = np.array(im)
    light_up(a, mask, rgb(c), k)
    return Image.fromarray(a, 'RGB')


def poly(pts):
    m = Image.new('1', (W, H))
    ImageDraw.Draw(m).polygon(pts, fill=1)
    return np.array(m)


def pin(d, x, y, w, h, c, lines, dark):
    d.rectangle((x - 1, y + 1, x + w - 1, y + h), fill=S[0])
    d.rectangle((x, y, x + w - 1, y + h - 1), fill=rgb(c))
    for i in range(lines):
        d.line((x + 2, y + 3 + i * 3, x + w - 3 - (i * 2) % 3, y + 3 + i * 3), fill=rgb(dark))
    d.point((x + w // 2, y), C['gold'])


def wall(d):
    d.rectangle((0, 0, W, H), fill=S[2])
    d.rectangle((0, 81, W, 169), fill=S[1])


def lobby(d):
    for j in range(20):
        for i in range(9):
            d.rectangle((i * 9 - 1, j * 9 - 3, i * 9 + 7, min(169, j * 9 + 5)), fill=(S[4], rgb('5c5c94'))[(i + j) % 2])
    d.rectangle((78, 0, 80, 169), fill=INK)
    d.line((78, 0, 78, 169), fill=S[5])
    d.rectangle((0, 0, 0, 169), fill=INK)
    # hanging company board
    d.rectangle((10, 3, 61, 21), fill=S[2])
    for x in (13, 54):
        d.line((x, 0, x, 2), fill=S[7])
    d.rounded_rectangle((8, -2, 59, 18), 2, fill=INK)
    d.rounded_rectangle((9, -2, 58, 17), 1, fill=rgb('34449c'))
    d.line((10, 17, 57, 17), fill=rgb('5c70cc'))
    planet(d, 19, 8, 4, ORANGE, rgb('d86050'), rgb('ffe0a8'))
    word(d, 31, 3, 'ORBIT', S[7])
    for y, w in ((10, 22), (12, 17), (14, 20)):
        d.line((31, y, 31 + w, y), fill=rgb('8ca4e8'))
    # door
    d.rectangle((9, 102, 50, 168), fill=INK)
    d.rectangle((10, 103, 49, 168), fill=rgb('3c84a4'))
    d.rectangle((12, 105, 47, 168), fill=INK)
    d.rectangle((13, 106, 46, 168), fill=S[3])
    d.line((13, 106, 13, 167), fill=S[5])
    d.line((13, 106, 46, 106), fill=S[5])
    d.rounded_rectangle((20, 112, 39, 127), 2, fill=INK)
    d.rectangle((21, 113, 38, 126), fill=rgb('54b4d4'))
    d.line((23, 119, 28, 114), fill=rgb('b0f0f4'), width=2)
    d.point([(32, 118), (35, 122)], S[7])
    d.rounded_rectangle((43, 132, 45, 143), 1, fill=S[7])
    d.rectangle((22, 151, 38, 164), fill=INK)
    for y in range(153, 164, 3):
        d.line((24, y, 36, y), fill=S[6])


def column(d):
    d.rounded_rectangle((83, 65, 95, 170), 3, fill=INK)
    d.rounded_rectangle((84, 66, 94, 169), 2, fill=S[5])
    d.rectangle((86, 72, 89, 168), fill=S[7])
    d.rectangle((90, 72, 91, 168), fill=S[6])
    d.line((85, 71, 93, 71), fill=S[4])
    d.line((85, 167, 93, 167), fill=S[4])


def pillar(d, x):
    d.rectangle((x, 75, x + 20, 170), fill=INK)
    d.rectangle((x + 1, 76, x + 19, 169), fill=S[5])
    d.rectangle((x + 1, 76, x + 4, 169), fill=S[4])
    d.rectangle((x + 11, 76, x + 17, 169), fill=S[6])
    d.rectangle((x + 14, 76, x + 16, 169), fill=S[7])
    for y in range(92, 169, 19):                               # riveted seams instead of the dotted shade
        d.line((x + 1, y, x + 19, y), fill=S[4])
        d.point([(x + 4, y + 3), (x + 15, y + 3)], S[2])
    d.rounded_rectangle((x - 1, 65, x + 20, 76), 1, fill=INK)
    d.rectangle((x, 66, x + 19, 75), fill=S[6])
    d.line((x, 66, x + 19, 66), fill=S[7])
    d.line((x, 75, x + 19, 75), fill=S[4])
    # watching camera: a round robot eye on an arm
    d.rectangle((x + 5, 70, x + 13, 73), fill=INK)
    d.line((x + 6, 71, x + 12, 71), fill=S[5])
    d.rectangle((x + 8, 60, x + 10, 71), fill=INK)
    d.line((x + 9, 61, x + 9, 70), fill=S[5])
    d.rectangle((x - 9, 59, x + 9, 61), fill=INK)
    d.line((x - 9, 60, x + 9, 60), fill=S[5])
    d.ellipse((x + 6, 57, x + 12, 63), fill=INK)
    d.ellipse((x + 7, 58, x + 11, 62), fill=S[6])
    d.ellipse((x - 20, 56, x - 8, 68), fill=INK)
    d.ellipse((x - 19, 57, x - 9, 67), fill=CASE[2])
    d.arc((x - 19, 57, x - 9, 67), 180, 290, fill=CASE[3])
    d.ellipse((x - 20, 60, x - 14, 67), fill=INK)
    d.ellipse((x - 19, 61, x - 15, 66), fill=rgb('e84860'))
    d.point((x - 18, 62), rgb('ffd0c8'))


def lamp(d, x):
    d.pieslice((x - 9, 1, x + 9, 17), 180, 360, fill=INK)
    d.pieslice((x - 8, 2, x + 8, 16), 180, 360, fill=S[4])
    d.arc((x - 8, 2, x + 8, 16), 190, 270, fill=S[6])
    d.line((x, 0, x, 1), fill=INK)
    d.line((x - 10, 9, x + 10, 9), fill=INK)
    d.pieslice((x - 6, 4, x + 6, 16), 0, 180, fill=rgb('fff4c8'))
    d.line((x - 5, 10, x + 5, 10), fill=rgb('ffffff'))


def desk(d, x, k):
    e = x + 91
    st = x + (28 if k != 8 else 27)
    d.rectangle((x - 1, 134, e, 171), fill=INK)
    d.rectangle((st - 1, 130, e, 135), fill=INK)
    d.rectangle((x, 135, e - 1, 138), fill=WOOD[2])            # low top, then the raised corner
    d.rectangle((st, 131, e - 1, 138), fill=WOOD[2])
    d.line((x, 139, e - 1, 139), fill=WOOD[3])
    d.line((x, 140, e - 1, 140), fill=WOOD[0])
    d.rectangle((x, 141, e - 1, 169), fill=WOOD[1])
    d.rectangle((x, 166, e - 1, 169), fill=WOOD[0])
    for q in (x + 30, x + 61):                                 # panels
        d.line((q, 142, q, 169), fill=WOOD[0])
        d.line((q + 1, 142, q + 1, 165), fill=WOOD[2])
    for dx, dy, l in ((6, 141, 9), (9, 141, 13), (12, 141, 6), (52, 141, 7), (55, 141, 11), (82, 141, 5)):    # drips
        d.line((x + dx, dy, x + dx, dy + l), fill=rgb('7c7cac'))
    d.point([(x + 14, 160), (x + 15, 161), (x + 15, 162), (x + 44, 151), (x + 45, 152)], WOOD[0])
    d.rectangle((x + 67, 154, x + 88, 168), fill=INK)          # brand plate
    d.rectangle((x + 68, 155, x + 87, 167), fill=rgb('34449c'))
    d.line((x + 68, 155, x + 87, 155), fill=rgb('5c70cc'))
    planet(d, x + 77, 161, 3.4, ORANGE, rgb('d86050'), rgb('ffe0a8'))


def crt(d, x, screen):
    """Side view monitor, screen towards the worker on the left."""
    d.polygon([(x + 75, 104), (x + 76, 104), (x + 87, 116), (x + 87, 132), (x + 75, 132)], fill=INK)
    d.polygon([(x + 75, 106), (x + 86, 117), (x + 86, 131), (x + 75, 131)], fill=CASE[1])
    for y in (122, 124, 126):
        d.line((x + 79, y, x + 83, y), fill=INK)
    d.rounded_rectangle((x + 44, 100, x + 75, 132), 2, fill=INK)
    d.rectangle((x + 45, 101, x + 74, 131), fill=CASE[2])
    d.rectangle((x + 45, 101, x + 74, 103), fill=CASE[3])
    d.rectangle((x + 48, 109, x + 74, 131), fill=CASE[1])
    d.line((x + 48, 108, x + 74, 108), fill=INK)
    for q in range(x + 56, x + 66, 3):
        d.line((q, 103, q, 106), fill=CASE[0])
    d.polygon(star_poly(x + 65, 121, 3.6, 0, .5), fill=CASE[0])
    d.rectangle((x + 45, 108, x + 48, 131), fill=INK)
    d.rectangle((x + 44, 109, x + 46, 130), fill=screen[0])
    d.line((x + 44, 109, x + 44, 130), fill=screen[1])
    if len(screen) > 2:                                        # a game is running
        for i, c in enumerate(screen[2:]):
            d.rectangle((x + 44, 111 + i * 4, x + 46, 112 + i * 4), fill=c)
    d.rectangle((x + 55, 132, x + 68, 135), fill=INK)
    d.line((x + 57, 133, x + 66, 133), fill=CASE[1])
    d.line([(x + 69, 134), (x + 76, 136), (x + 84, 135), (x + 88, 133)], fill=rgb('5c4cc0'))
    d.line([(x + 82, 133), (x + 88, 135)], fill=rgb('e0506c'))


def mouse(d, x):
    d.line([(x + 38, 134), (x + 46, 137), (x + 55, 136)], fill=INK)
    d.ellipse((x + 32, 131, x + 40, 137), fill=INK)
    d.ellipse((x + 33, 132, x + 39, 136), fill=CASE[2])
    d.line((x + 35, 132, x + 37, 132), fill=CASE[3])


OFF, TEAL, GAME = (S[0], S[1]), (SCREEN, SCREENL), (rgb('a084e8'), rgb('dcc8ff'), rgb('ffd84c'), rgb('ff8ca0'), rgb('68dc84'), rgb('ffd84c'))
VIOLET = (rgb('a084e8'), rgb('dcc8ff'))
SCREENS = [TEAL, GAME, TEAL, OFF, TEAL, VIOLET, TEAL, OFF, TEAL]

HEADS = dict(
    nap="""
.....kkkkkk.....
...kkhhhHHhkk...
..khhhhhhhHHhk..
.khhhhhhhhhhhhk.
.khhhhhhkkhhhhk.
khhhhhhkssskhhk.
khhhhhhkssssskk.
khhhhhksssssssk.
khhhhhkskssskSk.
.khhhhkskkkkspk.
.khdhhkppsssssk.
.kddhdksssskksk.
..kkddksssssSk..""",
    cap="""
.....kkkkkk.....
...kkccccCCkk...
..kcccccccCCck..
..kcccccccccckkk
..kkkkkkkkkkcCCk
..kbbkssssskkkk.
.kbbsksskkskk...
.kbssksswkssk...
.kbbksssskssSk..
..kbbssssssssk..
..kbbbbsbbbkk...
..kbbbbbkkkbk...
...kbbbbbbbbk...
....kkbbbbkk....
.....kkkkkk.....""",
    phones="""
.kkk.kkkkkk.....
khHkkhhHHhhkk...
khhkhhhhhhHHhk..
.kkuuhhhhhhhhhk.
..khhuuhhhhhhhk.
..khhkkukhhkhhk.
.kkhkuUukksskkk.
kUuukuuukkskwk..
kuuukuuuksskwsk.
.kkkhkkkssssssSk
....khhsspssssk.
....kkhksssskkk.
......kkssssk...
.......kkkkk....""",
    beanie="""
....kkk.........
...kwwwk........
...kwwwkkk......
...kkkcccCkk....
..kcccccccCCk...
.kccccccccccCk..
.kCcCcCcCcCcCk..
.kkkkkkkkkkkkk..
.khhksssskskk...
.khsskssswkssk..
.khsskssskkssSk.
.khhsspsssssssk.
..khssppsssssssk
..kksssssssssssk
...kksssssssssk.
....kssssssssk..
.....kkkkkkkk...""",
    think="""
....kkkkkkk.....
..kkhHHHhhhkk...
.khHhhhhhhhhhk..
.khhhhhhhhhhhhk.
khhhhhhkkkkhhhk.
khhhhkksssskkk..
khhkksssssssssk.
khkssksssssssSk.
.kkssksssssssssk
..kksssssssssSk.
..khsssssssskk..
...khhsssskkk...
....kkkksssk....
.......kkkk.....""",
    braid="""
.....kkkkkk.....
...kkhhhHHHkk...
..khhhhhhhHHhk..
.khhhhhhhhhhhhk.
.khhhhhkkkhhhhk.
.khhhkkssskkkhk.
.khhkssskkssskk.
.khhkssswwksssk.
.kphksssskkssSk.
.khhksppsssssk..
.kdhkksssskksk..
.khdk.kssssskk..
.kdhk..kkkkk....
..kdk...........""",
    skull="""
...kkkkkkkk...
..kwwwwwwWWk..
.kwwwwwwwwWWk.
.kwwwwwkkkwwk.
.kWwwwkkkkkwk.
.kWwwwkkkkkkk.
..kWwwwkkkwkk.
..kkWwwwwwkwk.
....kWwkwkwk..
....kkwkwkwk..
.....kkkkkk...""")


def head(d, style, x, y, h, skin, extra=None):
    p = dict(k=INK, w=S[7], W=S[6], h=rgb(h[0]), H=rgb(h[1]), d=rgb(h[2]), s=rgb(skin[0]), S=rgb(skin[1]), p=rgb('f08890'), b=rgb(h[0]))
    p.update(extra or {})
    art(d, x, y, HEADS[style], p)


def body(d, x0, x1, y, c, cl):
    d.rounded_rectangle((x0, y, x1, 142), 3, fill=INK)
    d.rounded_rectangle((x0 + 1, y + 1, x1 - 1, 142), 2, fill=c)
    d.line((x0 + 3, y + 1, x1 - 4, y + 1), fill=cl)


def seat(d, x):
    d.rounded_rectangle((x + 3, 121, x + 9, 140), 2, fill=INK)
    d.rounded_rectangle((x + 4, 122, x + 7, 140), 1, fill=S[3])
    d.line((x + 4, 124, x + 4, 138), fill=S[5])


def arm(d, pts, c, skin, fat=5):
    d.line(pts, fill=INK, width=fat)
    d.line(pts, fill=c, width=fat - 2)
    x, y = pts[-1]
    d.ellipse((x - 2, y - 2, x + 3, y + 2), fill=INK)
    d.rectangle((x - 1, y - 1, x + 2, y + 1), fill=skin)


# chewing cycle over 11 frames; blink / glance over 3
CHEW = [0, 1, 2, 1, 0, 1, 2, 1, 0, 3, 3]


def crew_back(d, st):
    """Seated people; the desk is painted after them."""
    x = DX[0]
    seat(d, x + 2)
    body(d, x + 8, x + 30, 128, rgb('e0a850'), rgb('ffd488'))
    x = DX[1]
    seat(d, x + 1)
    body(d, x + 7, x + 23, 129, rgb('b84c5c'), rgb('e87878'))
    x = DX[2]
    seat(d, x + 1)
    body(d, x + 7, x + 21, 129, rgb('5c74d0'), rgb('90a8f4'))
    seat(d, DX[3] + 4)
    x = DX[4]
    seat(d, x)
    body(d, x + 4, x + 23, 128, rgb('58a060'), rgb('90d47c'))
    x = DX[5]
    seat(d, x)
    body(d, x + 5, x + 22, 129, rgb('8c5cb0'), rgb('bc8cdc'))
    x = DX[7]
    seat(d, x + 4)
    body(d, x + 10, x + 25, 131, rgb('e07848'), rgb('ffac70'))


def crew_front(d, st):
    x = DX[0]                                                  # asleep on folded arms
    head(d, 'nap', x + 14, 121, ('38a094', '78dcc0', '246c78'), ('f4bc94', 'd88c78'))
    d.rounded_rectangle((x + 10, 132, x + 31, 137), 2, fill=INK)
    d.rounded_rectangle((x + 11, 133, x + 27, 136), 1, fill=rgb('e0a850'))
    d.line((x + 13, 133, x + 25, 133), fill=rgb('ffd488'))
    d.rectangle((x + 28, 134, x + 30, 136), fill=rgb('f4bc94'))
    for zx, zy, k in ((x + 30, 115, 1), (x + 35, 107, 1)):
        word(d, zx, zy, 'Z', S[6], k)
    x = DX[1]                                                  # moving the mouse
    q = st.get('point', 0)
    head(d, 'cap', x + 8, 115, ('6c4438', '9c6850', '4c3038'), ('e8a884', 'c47c6c'), dict(c=rgb('3c6cc0'), C=rgb('74a8ec')))
    d.line((x + 13, 134, x + 29, 134), fill=INK, width=5)
    d.line((x + 13, 134, x + 29, 134), fill=rgb('b84c5c'), width=3)
    d.line((x + 14, 133, x + 28, 133), fill=rgb('e87878'))
    d.ellipse((x + 34 + q, 131, x + 41 + q, 137), fill=INK)
    d.ellipse((x + 35 + q, 132, x + 40 + q, 136), fill=CASE[2])
    d.rectangle((x + 30, 132, x + 36 + q, 136), fill=INK)
    d.rectangle((x + 30, 133, x + 35 + q, 135), fill=rgb('e8a884'))
    d.line((x + 32, 133, x + 34 + q, 133), fill=rgb('ffd0ac'))
    x = DX[2]                                                  # typing
    q = st.get('type', 0)
    head(d, 'phones', x + 6, 116, ('e87ca8', 'ffb4cc', 'b04c88'), ('c88468', 'a0605c'), dict(u=S[2], U=S[5]))
    d.line((x + 11, 133, x + 17, 133), fill=INK, width=5)
    d.line((x + 11, 133, x + 17, 133), fill=rgb('5c74d0'), width=3)
    for hx, hy in ((x + 20, 132 + q), (x + 24, 133 - q)):
        d.rectangle((hx - 1, hy - 1, hx + 2, hy + 2), fill=INK)
        d.rectangle((hx - 1, hy, hx + 1, hy + 1), fill=rgb('c88468'))
        d.point((hx, hy), rgb('ecb090'))
    x = DX[4]                                                  # noodle break
    head(d, 'beanie', x + 6, 114, ('4c3868', '74589c', '342848'), ('f4bc94', 'd88c78'), dict(c=rgb('e85c5c'), C=rgb('ff9480')))
    sk = rgb('f4bc94')
    m = CHEW[st.get('chew', 0)]
    d.rectangle((x + 17, 126, x + 21, 128), fill=sk)
    if m == 0:
        d.line((x + 18, 127, x + 20, 127), fill=INK)
    elif m == 1:
        d.rectangle((x + 18, 126, x + 20, 127), fill=INK)
        d.line((x + 18, 128, x + 20, 128), fill=rgb('e0606c'))
    elif m == 2:
        d.rectangle((x + 18, 126, x + 20, 128), fill=INK)
        d.point((x + 19, 128), rgb('e0606c'))
    else:
        d.line((x + 19, 126, x + 21, 126), fill=rgb('ffe08c'))
        d.line((x + 20, 126, x + 20, 128), fill=rgb('ffe08c'))
    d.line((x + 12, 134, x + 22, 134), fill=INK, width=5)
    d.line((x + 12, 134, x + 22, 134), fill=rgb('58a060'), width=3)
    d.line((x + 13, 133, x + 21, 133), fill=rgb('90d47c'))
    q = st.get('cup', 0)                                       # cup + steam, 8x8 cell at (x+24, 130)
    d.rectangle((x + 24, 131 - q, x + 31, 137 - q), fill=INK)
    d.rectangle((x + 26, 132 - q, x + 30, 136 - q), fill=S[7])
    d.line((x + 26, 134 - q, x + 30, 134 - q), fill=ORANGE)
    d.rectangle((x + 24, 133 - q, x + 26, 135 - q), fill=sk)
    x = DX[5]                                                  # chin on hand, thinking
    head(d, 'think', x + 5, 117, ('c4bcd8', 'f0ecfc', '9088b0'), ('9c6454', '744454'))
    q = st.get('eyes', 0)
    d.rectangle((x + 14, 123, x + 17, 127), fill=rgb('9c6454'))
    d.line((x + 14, 123, x + 17, 123), fill=rgb('f0ecfc'))
    if q == 0:
        d.rectangle((x + 15, 125, x + 16, 126), fill=S[7])
        d.point((x + 16, 125), INK)
    elif q == 1:
        d.rectangle((x + 15, 125, x + 16, 126), fill=S[7])
        d.point((x + 15, 126), INK)
    else:
        d.line((x + 14, 126, x + 17, 126), fill=INK)
    d.polygon([(x + 13, 137), (x + 15, 129), (x + 21, 129), (x + 22, 137)], fill=INK)
    d.polygon([(x + 14, 137), (x + 16, 133), (x + 20, 133), (x + 21, 137)], fill=rgb('8c5cb0'))
    d.rectangle((x + 16, 130, x + 20, 132), fill=rgb('9c6454'))
    d.line((x + 16, 130, x + 19, 130), fill=rgb('c48c74'))
    d.rectangle((x + 29, 124, x + 35, 130), fill=INK)          # mug
    d.rectangle((x + 30, 125, x + 34, 129), fill=S[7])
    d.line((x + 34, 126, x + 34, 129), fill=S[6])
    d.rectangle((x + 35, 126, x + 37, 128), outline=INK)
    x = DX[7]                                                  # staring at a dead screen
    head(d, 'braid', x + 11, 119, ('ffcc60', 'fff0a8', 'd88c40'), ('f8c8a8', 'dc9484'))


def desk_things(d):
    x = DX[4]                                                  # empty cups
    for cx, cy in ((x + 34, 124), (x + 38, 125)):
        d.rectangle((cx - 1, cy - 1, cx + 3, cy + 6), fill=INK)
        d.rectangle((cx, cy, cx + 2, cy + 5), fill=S[7])
        d.line((cx, cy + 2, cx + 2, cy + 2), fill=ORANGE)
    d.rectangle((x + 1, 134, x + 6, 137), fill=INK)
    d.rectangle((x + 2, 135, x + 5, 136), fill=C['gold'])
    for cx, cy in ((x - 18, 163), (x - 9, 165)):               # litter by the desk
        d.rectangle((cx, cy - 1, cx + 6, cy + 3), fill=INK)
        d.rectangle((cx + 1, cy, cx + 5, cy + 2), fill=S[7])
        d.line((cx + 3, cy, cx + 3, cy + 2), fill=ORANGE)
    x = DX[3]                                                  # fired
    d.polygon([(x + 9, 151), (x + 50, 148), (x + 51, 160), (x + 10, 163)], fill=INK)
    d.polygon([(x + 10, 152), (x + 49, 149), (x + 50, 159), (x + 11, 162)], fill=rgb('d84c64'))
    d.line((x + 10, 152, x + 49, 149), fill=rgb('ff8c94'))
    word(d, x + 17, 153, 'LET GO', rgb('fff0e0'))


def skeleton(d):
    x = DX[8]
    d.rounded_rectangle((x - 7, 124, x - 1, 153), 2, fill=INK)
    d.rounded_rectangle((x - 6, 125, x - 3, 152), 1, fill=S[3])
    for i in range(4):                                         # ribs over the desk edge
        d.arc((x + 1 + i * 3, 125, x + 8 + i * 3, 137), 180, 330, fill=S[6])
    d.line((x + 1, 126, x + 13, 127), fill=S[7])
    head(d, 'skull', x + 12, 124, ('ffffff',) * 3, ('ffffff', 'ffffff'))
    d.line([(x + 4, 134), (x + 6, 141), (x + 8, 147)], fill=INK, width=3)
    d.line([(x + 4, 134), (x + 6, 141), (x + 8, 147)], fill=S[6])
    for q in ((x + 6, 152), (x + 8, 153), (x + 10, 151)):
        d.line((x + 8, 147, *q), fill=S[6])


def strip(**st):
    im = Image.new('RGB', (W, H), S[2])
    d = ImageDraw.Draw(im)
    wall(d)
    dist = np.min([np.hypot((XX - x) * .8, YY - 14) for x in LAMPS], 0)
    up = YY < 81
    for r, k in ((112, .07), (84, .08), (54, .09), (30, .13), (18, .18)):
        im = lit(im, (dist < r) & up, 'c8d4ff', k)
        if r > 80:
            im = lit(im, (dist < r + 24) & ~up, 'c8d4ff', k * .7)
    d = ImageDraw.Draw(im)
    word(d, 285, 14, 'DREAM LESS.', S[5], 2)
    word(d, 312, 32, 'DO MORE.', S[5], 2)
    planet(d, 394, 36, 6, S[5], S[4], S[6])
    word(d, 806, 18, 'HOME IS A DESK.', S[5], 2)
    planet(d, 940, 23, 6, S[5], S[4], S[6])
    d.rectangle((109, 80, W, 82), fill=INK)
    d.line((109, 81, W, 81), fill=S[4])
    d.rectangle((108, 81, 109, 169), fill=INK)
    d.rectangle((81, 159, W, 169), fill=INK)                   # skirting
    d.rectangle((81, 161, W, 167), fill=S[3])
    d.line((81, 161, W, 161), fill=S[4])
    # pinned notes, alternating pairs like the desks
    for k, x in enumerate(DX[:8]):
        if k in (0, 2, 4, 6):
            c = [('b84c6c', '4488a8', 'c8a048', '48986c'), ('8c5cb0', 'd87850', '4488a8', 'c8a048')][k == 4]
            pin(d, x + 7, 95, 9, 6, c[0], 1, '2a2d50')
            pin(d, x + 19, 91, 9, 6, c[1], 1, '2a2d50')
            pin(d, x + 10, 102, 7, 12, c[2], 3, '2a2d50')
            pin(d, x + 19, 99, 7, 12, c[3], 3, '2a2d50')
        else:
            c = ('8c5cb0', '48986c') if k == 7 else ('8490bc', '8490bc')
            pin(d, x + 11, 106, 9, 15, c[0], 3, '2a2d50')
            pin(d, x + 22, 106, 9, 15, c[1], 4, '2a2d50')
    for k, x in enumerate(DX):                                 # shadow behind and glow before each screen
        a = np.array(im)
        sh = poly([(x + 60, 101), (x + 78, 83), (x + 91, 83), (x + 91, 131), (x + 60, 131)])
        a[sh] = (a[sh] * .66).astype(np.uint8)
        im = Image.fromarray(a, 'RGB')
        if SCREENS[k] is not OFF:
            im = lit(im, poly([(x + 44, 109), (x + 24, 119), (x + 24, 131), (x + 44, 131)]), '58c8cc' if SCREENS[k] is TEAL else 'a084e8', .3)
    d = ImageDraw.Draw(im)
    crew_back(d, st)
    for k, x in enumerate(DX):
        desk(d, x, k)
        if SCREENS[k] is not OFF:
            for y0, y1, l in ((131, 138, x + 30),):
                a = np.array(im)
                light_up(a, (YY >= y0) & (YY <= y1) & (XX >= l) & (XX < x + 56 - (YY - 131)), SCREEN if SCREENS[k] is TEAL else VIOLET[0], .4)
                im = Image.fromarray(a, 'RGB')
                d = ImageDraw.Draw(im)
        if k != 1:
            mouse(d, x)
        crt(d, x, SCREENS[k])
    crew_front(d, st)
    desk_things(d)
    skeleton(d)
    for k in range(8):
        pillar(d, 201 + P * k)
    # floor
    for i in range(24):
        d.rectangle((i * 53.5 - 7.5, 171, i * 53.5 + 46, 180), fill=rgb('a8c4dc') if i % 2 else rgb('dce4f0'))
    d.line((0, 170, W, 170), fill=INK)
    d.rectangle((0, 171, W, 172), fill=S[4])
    lobby(d)
    column(d)
    for x in LAMPS:
        lamp(d, x)
    d.rectangle((0, 180, W, H), fill=S[3])                     # spare rows under the strip, never drawn by the code
    a = np.array(im)
    v = YY < 180
    for x0, k in ((1140, .86), (1160, .8), (1178, .74), (1190, .7)):      # the lights give up at the far end
        a[v & (XX >= x0)] = (a[v & (XX >= x0)] * k).astype(np.uint8)
    return Image.fromarray(a, 'RGB').convert('RGBA')


# name: (sheet x, y, w, h, strip x, strip y, state)
OVER = {**{f'point{i}': (350 + 14 * i, 581, 14, 9, 270, 131, dict(point=i)) for i in range(2)}, **{f'type{i}': (383 + 9 * i, 581, 9, 7, 391, 130, dict(type=i)) for i in range(2)},
        **{f'cup{i}': (403 + 8 * i, 582, 8, 8, 658, 130, dict(cup=i)) for i in range(2)}, **{f'chew{i}': (364 + 5 * i, 594, 5, 3, 651, 126, dict(chew=i)) for i in range(11)},
        **{f'eyes{i}': (343 + 6 * i, 593, 6, 5, 779, 123, dict(eyes=i)) for i in range(3)}}

if __name__ == '__main__':
    out = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), 'compare')
    im = strip()
    for i in range(3):
        im.crop((i * 400, 0, i * 400 + 400, 180)).resize((1600, 720), 0).save(f'{out}/s{i}.png')
    z = Image.new('RGB', (4 * 56, 2 * 44))
    for i, k in enumerate((0, 1, 2, 3, 4, 5, 7, 8)):
        z.paste(im.crop((DX[k] - 8, 102, DX[k] + 48, 146)).convert('RGB'), (i % 4 * 56, i // 4 * 44))
    z.resize((224 * 8, 88 * 8), 0).save(f'{out}/z_people.png')
    base = np.array(im)
    for k, (_, _, w, h, x, y, s) in OVER.items():
        q = np.any(np.array(strip(**s)) != base, 2)
        q[y:y + h, x:x + w] = False
        if q.sum():
            print(k, 'pixels changing outside the cell:', int(q.sum()), np.argwhere(q)[:4].tolist())
    print('strip overlays checked', len(OVER))
