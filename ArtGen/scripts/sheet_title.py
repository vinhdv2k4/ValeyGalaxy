"""Assembles the complete TitleButtons.png (400x655) and builds previews."""
import json, os
import title_logo as L, title_studio as T, title_fun as F
from PIL import Image
from sheet_jojacorps import gif
ART = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CELLS = {**L.CELLS, **T.CELLS, **F.CELLS, 'spare0': (0, 559, 85, 69), 'spare1': (85, 559, 85, 69), 'spareP0': (171, 564, 111, 60), 'spareP1': (282, 564, 111, 60)}


def build():
    s = L.build()
    p = {**T.build(), **F.build()}
    p.update(spare0=p['dusk0'], spare1=p['dusk1'], spareP0=p['plate0'], spareP1=p['plate1'])
    for k, im in p.items():
        x, y, w, h = CELLS[k]
        assert im.size == (w, h), (k, im.size)
        t = Image.new('RGBA', s.size)
        t.paste(im, (x, y))
        s.alpha_composite(t)
    return s


def main():
    s = build()
    s.save(f'{ART}/sheets/TitleButtons.png')
    json.dump(CELLS, open(f'{ART}/sheets/TitleButtons.layout.json', 'w'), indent=1)
    c = lambda k: s.crop((CELLS[k][0], CELLS[k][1], CELLS[k][0] + CELLS[k][2], CELLS[k][1] + CELLS[k][3]))
    t = Image.new('RGBA', s.size, '#6a8f5a')
    t.alpha_composite(s)
    t.convert('RGB').resize((1200, 1965), 0).save(f'{ART}/compare/sheet_Title_full_x3.png')
    fr = []
    for i in range(60):                                       # logo with every surprise running, positions and timing from TitleMenu
        ms = i * 100
        m = Image.new('RGBA', (440, 215), (92, 172, 250, 255))
        def put(k, x, y):
            q = Image.new('RGBA', m.size)
            q.paste(c(k), (int(x) + 20, int(y) + 14))
            m.alpha_composite(q)
        put('logo', 0, 0)
        if ms >= 1000:
            put(f'hidden{min(8, (ms - 1000) // 200)}', 251, 26) if ms < 3400 else None
        for col, n, iv, x, y, delay in (('green', 8, 80, 80, 10, 200), ('orange', 4, 150, 178, 141, 400), ('blue', 4, 150, 294, 89, 600)):
            u = ms - 2800 - delay
            if u >= 0:
                put(f'{col}{u // iv % n}', x, y + 1)
            v = ms - 2800 - delay + 200
            if 0 <= v < 400:
                put(f'puff{v // 50}', x, y)
        b = (0, 1, 2, 3, 2, 1)[i % 6]
        put(f'bird{b}', 400 - i * 7, 160)
        fr.append(m)
    gif(fr, (880, 430), f'{ART}/compare/sheet_Title_surprises.gif', 100)
    b = Image.new('RGB', (42 * 9, 68 + 21 + 32 + 6), '#6a8f5a')
    for i in range(9):
        b.paste(c(f'hidden{i}'), (42 * i, 0))
    for n, k, w, y, x0 in (('bird', 4, 26, 70, 0), ('puff', 8, 16, 72, 120), ('blue', 4, 16, 95, 0), ('orange', 4, 16, 95, 70), ('green', 8, 16, 95, 140)):
        for i in range(k):
            q = c(f'{n}{i}')
            b.paste(q, (x0 + i * w, y), q)
    b.resize((b.width * 4, b.height * 4), 0).save(f'{ART}/compare/sheet_Title_small_things_x4.png')


if __name__ == '__main__':
    main()
