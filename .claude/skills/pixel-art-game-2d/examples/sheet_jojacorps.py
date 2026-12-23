"""Assembles the complete Minigames/jojacorps.png replacement (1200x800) and checks it against the cells GrandpaStory.cs cuts."""
import os
import numpy as np
from PIL import Image
import sheet_grandpa as G
import office_room as R
import office_strip as T
import office_desk as D
from sheet_clouds import report
ART, OUT = G.ART, os.path.join(G.ART, 'compare')
CELLS = {**G.CELLS, 'office': (0, 0, 427, 240), 'desk': (0, 240, 427, 180), 'head': (20, 428, 232, 172), 'drawer': (264, 434, 163, 141), 'front': (550, 540, 163, 35), 'strip': (0, 600, 1200, 200),
         **{k: v[:4] for k, v in {**R.OVER, **T.OVER}.items()}}


def build():
    s = G.build()
    for k, im in dict(office=R.office(), desk=D.desk(), head=D.head(), drawer=D.drawer(), front=D.front(), strip=T.strip()).items():
        assert im.size == CELLS[k][2:], (k, im.size)
        s.paste(im, CELLS[k][:2])
    for draw, over in ((R.office, R.OVER), (T.strip, T.OVER)):
        for k, (sx, sy, w, h, x, y, st) in over.items():
            s.paste(draw(**st).crop((x, y, x + w, y + h)), (sx, sy))
    return s


def cut(s, x, y, w, h):
    return s.crop((x, y, x + w, y + h))


def put(im, sp, x, y):
    """alpha_composite that tolerates sprites hanging off the picture."""
    t = Image.new('RGBA', im.size)
    t.paste(sp, (int(x), int(y)))
    im.alpha_composite(t)


def office_at(s, ms):
    im = cut(s, 0, 0, 427, 240)
    for x, y, q in ((22, 211, (264 + ms % 500 // 250 * 19, 581, 19, 17)), (332, 215, (305 + ms % 600 // 200 * 12, 581, 12, 12)), (414, 211, (460 + ms % 400 // 200 * 13, 581, 13, 17)), (189, 81, (426 + ms % 800 // 400 * 16, 581, 16, 16))):
        put(im, cut(s, *q), x, y)
    return im


def strip_at(s, ms):
    im = cut(s, 0, 600, 1200, 180)
    for x, y, q in ((1080, 524, (350 + ms % 800 // 400 * 14, 581, 14, 9)), (1564, 520, (383 + ms % 400 // 200 * 9, 581, 9, 7)), (2632, 520, (403 + ms % 600 // 300 * 8, 582, 8, 8)),
                    (2604, 504, (364 + ms % 1100 // 100 * 5, 594, 5, 3)), (3116, 492, (343 + ms % 3000 // 1000 * 6, 593, 6, 5)), (3580, 540, (895, 735, 29, 36))):
        put(im, cut(s, *q), x // 4, y // 4)
    return im


def desk_at(s, ms, opened=0):
    pan = min(107, max(0, (ms - 2000) // 10))
    slide = max(0, min(60, (ms - 5000) // 8))
    im = Image.new('RGBA', (320, 180), (0, 0, 0, 255))
    put(im, cut(s, 550, 540, 56 + pan, 35), 261 - pan, 145)
    put(im, cut(s, 264, 434, 56 + pan, 141), 261 - pan, 4 + slide)
    if ms > 3000:
        put(im, cut(s, 729 + min(2, opened // 200) * 131, 508, 131, 79), 286 - pan, 32 + slide + min(30, opened // 4))
    put(im, cut(s, pan, 240, 320, 180), 0, 0)
    put(im, cut(s, 20, 428, 232, 172), 187 - pan * 2.5, 8)
    return im


def gif(fr, size, path, ms):
    fr = [f.convert('RGB') for f in fr]
    p = fr[0]
    q = Image.new('RGB', (p.width, p.height * 3))
    for i in range(3):
        q.paste(fr[i * (len(fr) - 1) // 2], (0, i * p.height))
    q = q.quantize(256, dither=0)
    fr = [f.quantize(palette=q, dither=0).resize(size, 0) for f in fr]
    fr[0].save(path, save_all=True, append_images=fr[1:], duration=ms, loop=0)


def pair(a, b, k, path, gap=6):
    im = Image.new('RGB', (a.width, a.height * 2 + gap), '#6a8f5a')
    im.paste(a, (0, 0), a)
    im.paste(b, (0, a.height + gap), b)
    im.resize((im.width * k, im.height * k), 0).save(path)


def main():
    new, ref = build(), Image.open(G.REF).convert('RGBA')
    new.save(f'{ART}/sheets/jojacorps.png')
    report(new, ref, CELLS)
    a, b = np.array(new)[..., 3], np.array(ref)[..., 3]
    print('alpha values', np.unique(a).tolist(), '| opaque in ref but empty in new:', int(((b > 0) & (a == 0)).sum()), '| the reverse:', int(((a > 0) & (b == 0)).sum()))
    m = np.zeros(a.shape, bool)
    for x, y, w, h in CELLS.values():
        m[y:y + h, x:x + w] = True
    print('pixels outside every cell:', int((a[~m] > 0).sum()))
    pair(office_at(ref, 0), office_at(new, 0), 3, f'{OUT}/sheet_Office_room_ref_vs_new.png')
    for i in range(2):
        q = (i * 600, 0, i * 600 + 600, 180)
        pair(strip_at(ref, 0).crop(q), strip_at(new, 0).crop(q), 3, f'{OUT}/sheet_Office_desks{i + 1}_ref_vs_new.png')
    c = Image.new('RGB', (320 * 3 + 12, 180 * 2 + 6), '#6a8f5a')
    for j, s in enumerate((ref, new)):
        for i, (ms, o) in enumerate(((1000, 0), (4500, 0), (6000, 500))):
            c.paste(desk_at(s, ms, o).convert('RGB'), (i * 326, j * 186))
    c.resize((c.width * 2, c.height * 2), 0).save(f'{OUT}/sheet_Office_letter_ref_vs_new.png')
    t = Image.new('RGBA', ref.size, '#6a8f5a')
    t.alpha_composite(new)
    t.convert('RGB').save(f'{OUT}/sheet_jojacorps_full.png')
    gif([office_at(new, i * 50) for i in range(48)], (854, 480), f'{OUT}/sheet_Office_room.gif', 50)
    f = [strip_at(new, i * 100).crop((i * 8, 0, i * 8 + 320, 180)) for i in range(110)]
    gif(f, (640, 360), f'{OUT}/sheet_Office_desks.gif', 100)
    gif([desk_at(new, 1500 + i * 100, max(0, i * 100 - 5500)) for i in range(70)], (640, 360), f'{OUT}/sheet_Office_letter.gif', 100)


if __name__ == '__main__':
    main()
