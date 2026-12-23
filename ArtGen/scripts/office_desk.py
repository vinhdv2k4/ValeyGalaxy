"""Office half of Minigames/jojacorps.png, part 3: the letter scene. Desk top, head silhouette, open drawer, drawer below."""
import math
import numpy as np
from PIL import Image, ImageDraw
from office_room import S, SCREEN, SCREENL, CASE, ORANGE, INK, C, rgb, star_poly, word, planet

NIGHT = rgb('0c0820')
TOP = [rgb(c) for c in ('8088b4', 'a4acd0', 'bcc4e0', 'eef2ff')]


def shadow(im, pts):
    """Flat cast shadow: one darker step of whatever is underneath."""
    m = Image.new('1', im.size)
    ImageDraw.Draw(m).polygon(pts, fill=1)
    a, m = np.array(im), np.array(m)
    a[m, :3] = (a[m, :3] * np.array((.74, .74, .82))).astype(np.uint8)
    return Image.fromarray(a, im.mode)


def desk():
    im = Image.new('RGBA', (427, 180), (*TOP[2], 255))
    d = ImageDraw.Draw(im)
    for x, y, w in ((10, 74, 60), (300, 70, 46), (396, 40, 24), (92, 60, 26), (290, 8, 14), (386, 76, 34), (250, 74, 30)):      # laminate streaks
        d.line((x, y, x + w, y), fill=TOP[1])
        d.line((x + 6, y + 1, x + w // 2, y + 1), fill=TOP[1])
    im = shadow(im, [(87, 6), (92, 0), (281, 0), (281, 61), (87, 61)])
    im = shadow(im, [(0, 0), (92, 0), (43, 54), (39, 54), (0, 45)])
    d = ImageDraw.Draw(im)
    # sheet of paper with the daydream doodle: a farmhouse under a star
    d.polygon([(0, 0), (90, 0), (42, 52), (38, 52), (0, 42)], fill=rgb('f8f8ff'))
    d.line([(0, 42), (38, 52), (42, 52), (90, 0)], fill=INK)
    d.rectangle((0, 0, 76, 33), fill=INK)
    d.rectangle((0, 0, 75, 32), fill=rgb('ffc8cc'))
    d.line((0, 32, 75, 32), fill=rgb('f0989c'))
    k = rgb('b85c80')
    d.line([(6, 26), (6, 14), (15, 6), (24, 14), (24, 26)], fill=k)
    d.line([(3, 16), (15, 5), (27, 16)], fill=k)
    d.rectangle((12, 18, 17, 26), outline=k)
    d.line((0, 27, 45, 27), fill=k)
    for x in (30, 35, 40):
        d.line((x, 21, x, 27), fill=k)
        d.point([(x - 1, 22), (x + 1, 23), (x - 1, 25)], k)
    d.line((28, 23, 43, 23), fill=k)
    d.polygon(star_poly(37, 9, 6, .2, .5), outline=k)
    for i, t in enumerate(('47', '16', '282', '470', '752')):
        word(d, 70 - 4 * len(t), 1 + i * 6 + (i > 1) + (i > 3), t, k)
    d.line((55, 13, 70, 13), fill=k)
    d.line((55, 25, 70, 25), fill=k)
    for x, y in ((8, 38), (14, 39), (20, 38), (17, 41), (26, 41), (31, 39), (12, 41)):      # eraser crumbs
        d.point([(x, y), (x + 1, y)], rgb('f49cb0'))
    im = shadow(im, [(0, 56), (18, 58), (16, 68), (0, 68)])
    d = ImageDraw.Draw(im)
    d.polygon([(0, 52), (17, 55), (15, 65), (0, 64)], fill=INK)
    d.polygon([(0, 53), (16, 56), (15, 60), (0, 59)], fill=rgb('ffb4c0'))
    d.polygon([(0, 60), (15, 61), (14, 64), (0, 63)], fill=rgb('d87c98'))
    # monitor foot
    im = shadow(im, [(126, 40), (248, 40), (248, 66), (126, 66)])
    d = ImageDraw.Draw(im)
    d.rounded_rectangle((128, 34, 247, 64), 3, fill=INK)
    d.rounded_rectangle((129, 35, 246, 62), 2, fill=CASE[1])
    d.rectangle((129, 38, 246, 45), fill=CASE[0])
    d.line((131, 60, 244, 60), fill=CASE[2])
    d.line((130, 46, 245, 46), fill=CASE[2])
    d.polygon(star_poly(187, 53, 5, 0, .5), fill=CASE[0])
    # monitor
    d.rounded_rectangle((92, -6, 287, 38), 3, fill=INK)
    d.rounded_rectangle((93, -6, 286, 37), 2, fill=CASE[2])
    d.rectangle((93, 0, 94, 35), fill=CASE[3])
    d.line((95, 36, 284, 36), fill=CASE[1])
    d.rectangle((285, 0, 286, 35), fill=CASE[1])
    d.rectangle((97, 0, 280, 31), fill=INK)
    d.rectangle((98, 0, 279, 24), fill=rgb('3c4ca8'))
    d.rectangle((98, 12, 279, 24), fill=rgb('4c60c4'))
    for x, y in ((172, 5), (196, 16), (214, 3), (224, 12), (185, 21), (232, 20), (166, 18), (205, 9)):
        d.point((x, y), rgb('b8c8ff'))
    planet(d, 214, 13, 5, ORANGE, rgb('d86050'), rgb('ffe0a8'))
    d.rectangle((98, 0, 162, 9), fill=INK)                     # open note window
    d.rectangle((98, 0, 161, 8), fill=S[6])
    d.rectangle((98, 0, 158, 5), fill=rgb('ffffff'))
    d.line((101, 1, 140, 1), fill=S[4])
    d.line((101, 3, 126, 3), fill=S[4])
    d.polygon([(178, 8), (178, 19), (181, 16), (184, 21), (186, 20), (184, 15), (187, 15)], fill=INK)      # pointer
    d.polygon([(179, 10), (179, 17), (181, 15), (184, 19), (183, 14), (185, 14)], fill=rgb('ffffff'))
    d.polygon([(239, 5), (244, 5), (246, 7), (253, 7), (253, 15), (239, 15)], fill=INK)                     # folder
    d.rectangle((240, 8, 252, 14), fill=C['gold'])
    d.line((240, 8, 252, 8), fill=rgb('ffe89c'))
    d.line((240, 6, 243, 6), fill=C['goldd'])
    word(d, 241, 18, 'TMP', S[7])
    d.rectangle((263, 5, 273, 15), fill=INK)                                                                # disk
    d.rectangle((264, 6, 272, 14), fill=S[5])
    d.rectangle((266, 6, 270, 8), fill=S[7])
    d.rectangle((266, 11, 270, 14), fill=SCREENL)
    word(d, 263, 18, 'D:-', S[7])
    d.rectangle((98, 25, 279, 31), fill=S[5])                                                               # task bar
    d.line((98, 25, 279, 25), fill=S[7])
    word(d, 99, 27, 'ORB', S[1])
    d.rectangle((117, 26, 141, 31), fill=rgb('ffffff'))
    word(d, 119, 27, 'NOTE', S[2])
    d.rectangle((258, 26, 279, 31), fill=S[4])
    word(d, 260, 27, '4:59', S[7])
    d.rectangle((275, 28, 277, 30), fill=C['gold'])
    for i, x in enumerate((249, 257, 265, 273)):
        d.rectangle((x, 34, x + 5, 36), fill=INK)
        d.line((x + 1, 35, x + 4, 35), fill=rgb('58f090') if i == 3 else CASE[1])
    # mouse and its cable
    d.line([(309, 0), (311, 4), (317, 6), (321, 9), (323, 15), (323, 23)], fill=INK, width=2)
    im = shadow(im, [(307, 27), (311, 24), (334, 24), (334, 62), (307, 62)])
    d = ImageDraw.Draw(im)
    d.rounded_rectangle((310, 22, 335, 59), 5, fill=INK)
    d.rounded_rectangle((311, 23, 334, 58), 4, fill=CASE[2])
    d.line((315, 23, 330, 23), fill=CASE[3])
    d.line((311, 27, 311, 54), fill=CASE[3])
    d.rectangle((311, 34, 334, 34), fill=INK)
    d.line((323, 23, 323, 34), fill=INK)
    d.rounded_rectangle((321, 26, 325, 31), 1, fill=INK)
    d.rectangle((322, 27, 324, 30), fill=ORANGE)
    d.rounded_rectangle((313, 47, 334, 58), 3, fill=CASE[1])
    d.rectangle((313, 47, 330, 51), fill=CASE[2])
    d.polygon(star_poly(322, 44, 4, 0, .5), fill=CASE[1])
    # pen
    im = shadow(im, [(333, 2), (337, 0), (368, 31), (366, 34)])
    d = ImageDraw.Draw(im)
    d.line((336, -1, 366, 30), fill=INK, width=5)
    d.line((336, -1, 366, 30), fill=rgb('4c60d8'), width=3)
    d.line((337, -1, 365, 28), fill=rgb('8ca4f8'))
    d.line((364, 28, 367, 31), fill=INK, width=2)
    # pencil
    im = shadow(im, [(371, 9), (374, 8), (374, 62), (371, 62)])
    d = ImageDraw.Draw(im)
    d.rectangle((373, 6, 379, 57), fill=INK)
    d.polygon([(373, 57), (379, 57), (376, 65)], fill=INK)
    d.rectangle((374, 7, 378, 9), fill=rgb('f88ca0'))
    d.rectangle((374, 10, 378, 12), fill=S[5])
    d.rectangle((374, 13, 378, 56), fill=C['gold'])
    d.line((374, 13, 374, 56), fill=rgb('ffe89c'))
    d.line((378, 13, 378, 56), fill=C['goldd'])
    d.polygon([(374, 57), (378, 57), (376, 62)], fill=rgb('f8d0a8'))
    d.arc((388, 14, 412, 36), 20, 330, fill=TOP[1], width=2)   # coffee ring
    # front edge and underside
    d.rectangle((0, 81, 426, 83), fill=TOP[3])
    d.line((0, 81, 426, 81), fill=TOP[1])
    d.rectangle((0, 84, 426, 92), fill=TOP[0])
    d.line((0, 84, 426, 84), fill=INK)
    d.line((0, 92, 426, 92), fill=INK)
    d.rectangle((0, 93, 426, 179), fill=NIGHT)
    for y, c in ((112, '100c2a'), (128, '161436'), (144, '1c1c42'), (160, '22244e')):
        d.rectangle((0, y, 255, 179), fill=rgb(c))
    d.rectangle((256, 93, 260, 179), fill=TOP[0])
    d.line((255, 93, 255, 179), fill=INK)
    d.line((260, 93, 260, 179), fill=INK)
    d.line((257, 94, 257, 179), fill=TOP[1])
    d.rectangle((424, 93, 426, 179), fill=TOP[0])
    d.line((424, 93, 424, 179), fill=INK)
    a = np.array(im)
    a[93:180, 261:424] = 0                                     # the hole the drawer shows through
    a[92, 261:424] = (*INK, 255)
    return Image.fromarray(a, 'RGBA')


def head():
    """Back of the player's head against the screen: tousled hair, ears, chair back."""
    im = Image.new('RGBA', (232, 172))
    d = ImageDraw.Draw(im)
    n, e = (*NIGHT, 255), (*rgb('2c2c64'), 255)
    hair = [(76, 118), (75, 98), (70, 88), (66, 86), (61, 78), (61, 68), (64, 65), (60, 56), (64, 50), (62, 42), (68, 34), (70, 24), (80, 17), (88, 9), (100, 5), (106, 1), (112, 4), (124, 0), (130, 3), (142, 2),
            (148, 6), (160, 6), (166, 12), (176, 17), (178, 25), (184, 34), (182, 40), (187, 50), (183, 58), (187, 66), (187, 78), (182, 86), (178, 88), (174, 98), (173, 118)]
    d.polygon(hair, fill=n)
    d.line(hair[7:30], fill=e, width=2)
    for q in ([(98, 16), (92, 26), (90, 38)], [(122, 12), (120, 24), (123, 34)], [(146, 14), (152, 24), (152, 36)], [(108, 44), (112, 56)], [(136, 46), (134, 58)], [(80, 44), (78, 56)], [(168, 42), (170, 54)]):
        d.line(q, fill=(*rgb('18163c'), 255), width=2)
    d.rounded_rectangle((0, 127, 231, 200), 9, fill=n)
    d.arc((0, 127, 18, 145), 180, 270, fill=e, width=2)
    d.arc((213, 127, 231, 145), 270, 360, fill=e, width=2)
    d.line((9, 127, 74, 127), fill=e, width=2)
    d.line((175, 127, 222, 127), fill=e, width=2)
    d.polygon([(76, 112), (173, 112), (176, 126), (180, 134), (68, 134), (73, 126)], fill=n)
    for q in ([(10, 137), (221, 137)], [(10, 137), (10, 171)], [(221, 137), (221, 171)]):
        d.line(q, fill=(*rgb('18163c'), 255))
    a = np.array(im)
    a[..., 3] = np.where(a[..., 3] > 0, 255, 0)
    return Image.fromarray(a, 'RGBA')


def handle(d, x, y):
    d.rounded_rectangle((x, y, x + 55, y + 8), 2, fill=INK)
    d.rounded_rectangle((x + 1, y + 1, x + 54, y + 7), 1, fill=S[6])
    d.line((x + 3, y + 2, x + 52, y + 2), fill=S[7])
    d.rectangle((x + 2, y + 5, x + 53, y + 7), fill=S[4])
    d.line((x + 3, y + 9, x + 54, y + 9), fill=TOP[0])


def drawer():
    im = Image.new('RGBA', (163, 141), (*TOP[0], 255))
    d = ImageDraw.Draw(im)
    d.rectangle((0, 0, 162, 87), fill=INK)
    d.rectangle((1, 0, 161, 86), fill=TOP[0])
    d.line((1, 0, 1, 86), fill=TOP[3])
    d.line((161, 0, 161, 86), fill=TOP[1])
    d.rectangle((3, 0, 159, 15), fill=S[1])
    d.line((3, 15, 159, 15), fill=INK)
    d.rectangle((15, 19, 148, 84), fill=INK)
    d.rectangle((16, 20, 147, 84), fill=S[2])                  # drawer floor with the side walls' shade
    d.rectangle((16, 20, 147, 26), fill=S[0])
    d.rectangle((16, 20, 20, 84), fill=S[1])
    d.rectangle((143, 27, 147, 84), fill=S[3])
    for y in (40, 58, 74):
        d.line((24, y, 24 + (y * 7) % 60 + 30, y), fill=S[1])
    d.rectangle((0, 86, 162, 90), fill=INK)
    d.rectangle((1, 87, 161, 89), fill=TOP[3])
    d.rectangle((1, 91, 161, 138), fill=TOP[2])
    d.line((1, 91, 1, 138), fill=TOP[3])
    d.line((161, 91, 161, 138), fill=TOP[1])
    d.rectangle((1, 135, 161, 138), fill=TOP[1])
    d.rectangle((0, 90, 0, 140), fill=INK)
    d.rectangle((162, 90, 162, 140), fill=INK)
    d.rectangle((0, 139, 162, 140), fill=INK)
    for x, y, w in ((14, 100, 22), (110, 128, 34), (124, 104, 20), (12, 126, 18)):
        d.line((x, y, x + w, y), fill=TOP[1])
    handle(d, 54, 109)
    return im


def front():
    im = Image.new('RGBA', (163, 35), (*TOP[2], 255))
    d = ImageDraw.Draw(im)
    d.rectangle((0, 0, 162, 4), fill=TOP[0])
    d.line((0, 0, 162, 0), fill=INK)
    d.line((0, 5, 162, 5), fill=INK)
    d.rectangle((1, 6, 161, 8), fill=TOP[3])
    d.line((1, 6, 1, 34), fill=TOP[3])
    d.line((161, 9, 161, 34), fill=TOP[1])
    d.line((0, 5, 0, 34), fill=INK)
    d.line((162, 5, 162, 34), fill=INK)
    d.line((18, 16, 44, 16), fill=TOP[1])
    d.line((120, 26, 146, 26), fill=TOP[1])
    handle(d, 54, 27)
    d.line((54, 34, 109, 34), fill=INK)
    return im
