"""Shared pixel-art helpers for the intro. Everything is drawn at native 480x270, no anti-aliasing."""
import math, random
import numpy as np
from PIL import Image, ImageDraw

W, H = 480, 270
_B = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16 + 1 / 32
BAY = np.tile(_B, (H // 4 + 1, W // 4 + 1))[:H, :W]
DITHER = 0.0   # reference intro uses flat bands; raise towards 1 for a dithered look
BAY = .5 + (BAY - .5) * DITHER
YY, XX = np.mgrid[0:H, 0:W].astype(float)


def pal(s):
    return np.array([[int(h[i:i + 2], 16) for i in (0, 2, 4)] for h in s.split()], np.uint8)


def fine(p, k=3):
    """Insert k-1 in-between colours, for flat but gentle sky bands."""
    x = np.linspace(0, len(p) - 1, (len(p) - 1) * k + 1)
    return np.stack([np.interp(x, range(len(p)), p[:, c]) for c in range(3)], 1).round().astype(np.uint8)


def rgb(h):
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


# ---- one palette for the whole intro ----
NIGHT = fine(pal('0c0c2c 141650 1f2874 2f449a 4a6cc0 7aa4dc'))
DAWN = fine(pal('3a72ea 4a92f4 5cb2f6 72d2f2 9ce8ea d8f4d8 fff0c0'))
GALAXY = fine(pal('0c0c2c 141244 221c66 3a2c8c 5a44b0 8a5cc4 c474c8 f49cc0 ffd0a8 fff6cc'), 2)
GOLD = [rgb(c) for c in ('fff8d8', 'ffe58a', 'ffc04a', 'f0842c', 'a8443a')]
INK = rgb('1a1030')


def noise(seed, cx, cy, w=W, h=H):
    """Smooth value noise 0..1 with cells of cx*cy pixels."""
    g = np.random.default_rng(seed).random((int(h / cy) + 3, int(w / cx) + 3))
    y, x = np.mgrid[0:h, 0:w]
    fy, fx = y / cy, x / cx
    iy, ix = fy.astype(int), fx.astype(int)
    ty, tx = fy - iy, fx - ix
    ty, tx = ty * ty * (3 - 2 * ty), tx * tx * (3 - 2 * tx)
    a = g[iy, ix] * (1 - tx) + g[iy, ix + 1] * tx
    b = g[iy + 1, ix] * (1 - tx) + g[iy + 1, ix + 1] * tx
    return a * (1 - ty) + b * ty


def fbm(seed, c, octs=4):
    out, amp, tot = 0, 1, 0
    for i in range(octs):
        out = out + noise(seed + i, c / 2 ** i, c / 2 ** i) * amp
        tot += amp
        amp /= 2
    return out / tot


def ridge(seed, base, amp, cell=60, octs=4):
    out, a, tot = np.zeros(W), 1, 0
    for i in range(octs):
        out += noise(seed + i, max(2, cell / 2 ** i), 1, W, 1)[0] * a
        tot += a
        a /= 2
    return (base - amp * out / tot).astype(int)


def ramp(v, colours, dither=0.8):
    n = len(colours)
    i = np.round(np.clip(v, 0, 1) * (n - 1) + (BAY - 0.5) * dither)
    return colours[np.clip(i, 0, n - 1).astype(int)]


def img(a):
    return Image.fromarray(a.astype(np.uint8), 'RGB')


def tint(a, mask, colour, k):
    """Blend one flat step of colour into the masked pixels."""
    a[mask] = (a[mask] * (1 - k) + np.array(colour) * k).astype(np.uint8)


def light_up(a, mask, colour, k):
    """Screen blend: adds light, so gold over purple stays warm instead of going grey."""
    a[mask] = (255 - (255 - a[mask]) * (1 - np.array(colour) / 255 * k)).astype(np.uint8)


def glow(a, x, y, r, colour, k=0.22, steps=3, squash=1.0):
    """Stepped, dithered light: a few flat rings instead of a blurry gradient."""
    d = np.hypot(XX - x, (YY - y) / squash) / (r * .86)
    for i in range(steps):
        lim = 1 - i / steps
        light_up(a, d + (BAY - .5) * .16 < lim, GOLD[3] if i == 0 else colour, k * (.55 + .4 * i))


def stars(d, seed, n, t, ymax=H, cols=('50388a', '7a4c9f', 'b9a6e0', 'fff2c0')):
    r = random.Random(seed)
    c = [rgb(k) for k in cols]
    for i in range(n):
        x, y, z, ph = r.randrange(W), int(r.random() ** 1.3 * ymax), r.random(), r.randrange(24)
        if z < .62:
            d.point((x, y), c[0] if z < .3 else c[1])
        elif z < .93:
            d.point((x, y), c[1] if (t + ph) % 24 < 3 else c[2])
        else:
            on = (t + ph) % 24
            d.point((x, y), c[3])
            if on > 5:
                for q in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    d.point((x + q[0], y + q[1]), c[1])
            if 12 < on < 17:
                for q in ((2, 0), (-2, 0), (0, 2), (0, -2)):
                    d.point((x + q[0], y + q[1]), c[1])


def star_poly(x, y, r, rot=0.0, inner=.52):
    return [(x + math.sin(rot + i * math.pi / 5) * (r if i % 2 == 0 else r * inner),
             y - math.cos(rot + i * math.pi / 5) * (r if i % 2 == 0 else r * inner)) for i in range(10)]


def seed_star(d, x, y, r, rot=0.0):
    """The intro's hero object: a plump golden star seed."""
    d.polygon(star_poly(x, y, r + 2, rot, .58), fill=GOLD[4])
    d.polygon(star_poly(x, y, r, rot, .56), fill=GOLD[2])
    if r > 4:
        d.polygon(star_poly(x - r * .08, y - r * .1, r * .72, rot, .56), fill=GOLD[1])
        d.polygon(star_poly(x - r * .14, y - r * .16, r * .4, rot, .6), fill=GOLD[0])


def peak(d, r, cx, top, half, base, lit, shade, snow=None, snow_s=None, depth=0):
    """Mountain with a wandering ridge line: lit on the left, shaded on the right."""
    rx, le, re = cx, cx, cx
    hgt = base - top
    for y in range(top, base):
        f = (y - top) / hgt
        le = cx - half * f ** .92 + r.choice((-1, 0, 0, 1))
        re = cx + half * 1.08 * f ** .95 + r.choice((-1, 0, 0, 1))
        rx += r.choice((-1, 0, 0, 1, 1)) if (y // 7) % 2 else r.choice((-2, -1, 0, 0))
        rx = min(max(rx, le + 1), re - 1)
        d.line((le, y, rx, y), fill=lit)
        d.line((rx, y, re, y), fill=shade)
        if snow and y - top < depth:
            # jagged snow line: each column melts at its own height
            for x in range(int(le) + 1, int(re) + 1):
                tooth = abs((x * 1.0 + cx) % 9 - 4.5) / 4.5 + .55 * (abs((x + cx * 3) % 5 - 2.5) / 2.5)
                if y - top < depth * (.55 + .3 * tooth):
                    d.point((x, y), snow if x <= rx else snow_s)


def conifer(d, x, base, h, dark, mid, light):
    tiers = max(2, h // 6)
    for i in range(h):
        f = i / h
        saw = (f * tiers) % 1
        w = int((.18 + .82 * f) * h * .3 * (.55 + .45 * saw))
        y = base - h + i
        d.line((x - w, y, x + w, y), fill=dark)
        if w > 0:
            d.line((x - w, y, x - w // 3, y), fill=mid)
        if w > 1 and saw > .55:
            d.line((x - w, y, x - w + max(0, w // 3), y), fill=light)
    d.line((x, base, x, base + 1), fill=dark)


def bush(d, r, x, y, w, h, dark, mid, light, n=14):
    """Leafy mass from overlapping clumps, lit from the upper left."""
    pts = sorted(((r.uniform(-1, 1), r.uniform(-1, 1)) for _ in range(n * 3)), key=lambda p: p[1])
    pts = [p for p in pts if p[0] ** 2 + p[1] ** 2 < 1][:n]
    s = max(3, int(min(w, h) * .42))
    for px, py in pts:
        a, b = x + px * (w - s), y + py * (h - s)
        d.ellipse((a - s, b - s, a + s, b + s), fill=dark)
    for px, py in pts:
        a, b = x + px * (w - s) - 1, y + py * (h - s) - 2
        q = s * .72
        d.ellipse((a - q, b - q, a + q, b + q), fill=mid)
        for _ in range(int(s * 1.1)):
            u, v = a + r.uniform(-q, q * .2), b + r.uniform(-q, 0)
            if (u - a) ** 2 + (v - b) ** 2 < q * q:
                d.line((u, v, u + 1, v), fill=light)


def grass(d, r, x0, x1, yf, n, cols, h=(3, 7), sway=0):
    for _ in range(n):
        x = r.uniform(x0, x1)
        y = yf(int(min(max(x, 0), W - 1)))
        k = r.randint(*h)
        lean = r.choice((-2, -1, 1, 2)) + sway
        d.line((x, y + 1, x + lean * .4, y - k * .6), fill=r.choice(cols))
        d.line((x + lean * .4, y - k * .6, x + lean, y - k), fill=r.choice(cols))


def dissolve(a, k):
    """Stepped fade to black."""
    k = min(1, max(0, k))
    return a if k == 1 else (a * k).astype(np.uint8)



def leaves(d, r, x, y, w, h, cols, n=None):
    """Dense foliage: dark clumps covered with single leaves, brighter towards the upper left."""
    dark, mid, light, hi = cols
    s = max(3, int(min(w, h) * .42))
    clumps = []
    while len(clumps) < 16:
        p, q = r.uniform(-1, 1), r.uniform(-1, 1)
        if p * p + q * q < 1:
            clumps.append((x + p * (w - s), y + q * (h - s)))
    for a, b in clumps:
        d.ellipse((a - s, b - s, a + s, b + s), fill=dark)
    for a, b in sorted(clumps, key=lambda c: c[1]):
        d.ellipse((a - s + 1, b - s + 2, a + s - 1, b + s), fill=dark)
        for _ in range(int(s * s * .34)):
            u, v = r.uniform(-1, 1), r.uniform(-1, 1)
            if u * u + v * v > 1:
                continue
            k = -u * .5 - v + r.uniform(-.45, .45)
            c = hi if k > .95 else light if k > .35 else mid if k > -.45 else None
            if c is None:
                continue
            px, py, l = int(a + u * s), int(b + v * s), r.choice((-1, 1))
            d.line((px, py, px + l, py + 1), fill=c)
            d.line((px + l, py, px + l * 2, py + 1), fill=c)


def ball_tree(d, x, y, s, cols, trunk, shadow):
    """Small round tree seen from far away, with a cast shadow."""
    dark, mid, light = cols
    d.line((x, y, x + s * 1.5, y), fill=shadow)
    d.line((x + 1, y + 1, x + s * 1.2, y + 1), fill=shadow)
    d.rectangle((x - (s > 4), y - s, x, y), fill=trunk)
    cy = y - s * 1.7
    d.ellipse((x - s * .8, cy - s, x + s * .8, cy + s), fill=dark)
    d.ellipse((x - s * .8, cy - s, x + s * .4, cy + s * .45), fill=mid)
    if s > 3:
        d.ellipse((x - s * .55, cy - s * .75, x, cy - s * .15), fill=light)


def cumulus(d, seed, x, y, w, cols):
    """Puffy cloud on a flat base."""
    r = random.Random(seed)
    base, shade, light = cols
    puffs = []
    for i in range(int(w / 3.6)):
        q = i / (w / 3.6 - 1)
        env = math.sin(q * math.pi) ** .8
        rad = 2 + env * w * .085 * r.uniform(.7, 1.25)
        puffs.append((x + q * w, y - env * w * .15 * r.uniform(.2, 1.2), rad))
    d.polygon([(x - w * .14, y + 1), (x + w * .3, y - 4), (x + w, y - 3), (x + w * 1.08, y + 1), (x + w * .8, y + 3), (x + w * .1, y + 3)], fill=shade)
    for a, b, q in puffs:
        d.ellipse((a - q, b - q, a + q, min(b + q, y + 2)), fill=shade)
    for a, b, q in puffs:
        d.ellipse((a - q, b - q, a + q * .7, min(b + q * .55, y)), fill=base)
    for a, b, q in puffs:
        if q > 3:
            d.arc((a - q, b - q, a + q * .7, b + q * .6), 185, 285, fill=light)
            d.arc((a - q * .3, b - q * .3, a + q * .8, b + q * .7), 20, 110, fill=shade)
