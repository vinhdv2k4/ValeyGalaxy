"""Pixel-art helpers: no anti-aliasing, flat colour bands, 1px coloured outline. Needs Pillow and numpy."""
import math
import numpy as np
from PIL import Image, ImageDraw

BAYER = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16


def rgb(h):
    h = h.lstrip('#')
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def art(d, x, y, rows, pal):
    """Draw a pixel map: one letter per pixel, '.' is empty. Best tool for faces, hands and small animals."""
    for j, row in enumerate(rows.split()):
        for i, ch in enumerate(row):
            if ch != '.':
                d.point((x + i, y + j), pal[ch])


def outline(im, colour='2a1c4a'):
    """1px contour around the opaque area, clipped to the cell. Leave a 1px margin for it."""
    a = np.array(im)
    m = a[..., 3] > 0
    p = np.pad(m, 1)
    a[(p[:-2, 1:-1] | p[2:, 1:-1] | p[1:-1, :-2] | p[1:-1, 2:]) & ~m] = (*rgb(colour), 255)
    return Image.fromarray(a, 'RGBA')


def light_up(a, mask, colour, k):
    """Screen blend one flat step of light into the masked pixels of an RGB array."""
    a[mask, :3] = (255 - (255 - a[mask, :3]) * (1 - np.array(colour) / 255 * k)).astype(np.uint8)


def light_pools(im, lamps, colour, steps):
    """Banded lamp light. Uses the nearest lamp, so overlapping pools never double up.
    lamps [(x, y)], steps [(radius, strength)] from wide to narrow."""
    a = np.array(im)
    yy, xx = np.mgrid[0:im.height, 0:im.width]
    dist = np.min([np.hypot(xx - x, yy - y) for x, y in lamps], 0)
    for r, k in steps:
        light_up(a, dist < r, colour, k)
    return Image.fromarray(a, im.mode)


def shade(im, pts, k=(.74, .74, .82)):
    """Flat cast shadow: one cooler, darker step of whatever is underneath."""
    m = Image.new('1', im.size)
    ImageDraw.Draw(m).polygon(pts, fill=1)
    a, m = np.array(im), np.array(m)
    a[m, :3] = (a[m, :3] * np.array(k)).astype(np.uint8)
    return Image.fromarray(a, im.mode)


def star(x, y, r, rot=0.0, inner=.52):
    return [(x + math.sin(rot + i * math.pi / 5) * (r if i % 2 == 0 else r * inner),
             y - math.cos(rot + i * math.pi / 5) * (r if i % 2 == 0 else r * inner)) for i in range(10)]


def overlays(draw, over, base=None):
    """Cut overlay cells out of the full scene drawn in another state, so they line up by construction.
    draw(**state) -> RGBA scene; over {name: (x, y, w, h, state)}. Raises if a state changes pixels outside its cell."""
    base = np.array(base or draw())
    out = {}
    for name, (x, y, w, h, st) in over.items():
        im = draw(**st)
        diff = np.any(np.array(im) != base, 2)
        diff[y:y + h, x:x + w] = False
        if diff.any():
            raise ValueError(f'{name}: {int(diff.sum())} px change outside the cell, first at (y, x) {np.argwhere(diff)[0].tolist()}')
        out[name] = im.crop((x, y, x + w, y + h))
    return out


def gif(frames, path, ms=100, scale=2):
    """One shared palette for every frame, so colours cannot flicker."""
    f = [x.convert('RGB') for x in frames]
    pick = [f[i * (len(f) - 1) // 2] for i in range(3)]
    strip = Image.new('RGB', (f[0].width, f[0].height * 3))
    for i, x in enumerate(pick):
        strip.paste(x, (0, i * x.height))
    pal = strip.quantize(256, dither=0)
    f = [x.quantize(palette=pal, dither=0).resize((x.width * scale, x.height * scale), 0) for x in f]
    f[0].save(path, save_all=True, append_images=f[1:], duration=ms, loop=0)
