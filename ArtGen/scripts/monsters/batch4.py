from mon import *
import batch3 as b3
from PIL import ImageDraw
import math

# ---- CHUOT CHUI: mui sao hong, vuot kem, mu dat
DG = dict(F="8a5c74", P="ff9cb0", C="f8e8c8", W="ffffff", S="a87050", s="744440", n="ff6a90")
DGS = {"8a5c74": ("b88498", "5c3c5c"), "a87050": ("d09868", "744440"), "f8e8c8": ("ffffff", "c8a090")}
D_F = """
....KKKK
...KFFFF
..KFFFFF
..KFFFFF
..KFKKFF
..KFFFPn
..KFFPnP
KKKFFFPn
KCCKFFFP
KCFCKFKK
KFFFKFWW
.KFFKFKK
..KFFFFF
..KFFFFF"""
SOIL = "...KKSSSSSSKK...\n.KKSSsSSsSSSsKK.\nKSSSSSSSsSSSSSSK\nKsSSsSSSSSSsSSsK\n.KKKKKKKKKKKKKK."
CRACK = ["................\n................\n......KKKK......\n....KKsSSsKK....\n.....KKKKKK.....", "................\n.....KKKKK......\n...KKSSsSSKK....\n..KSsSSSSsSSK...\n...KKKKKKKKK...."]
def duggy():
    s = Sheet("Duggy"); s.im = Image.new("RGBA", (64, 96)); mole = shade(mir(D_F, DG), DGS, 1); soil = shade(art(SOIL, DG), DGS, 1)
    def out(dy, claw=0, mouth=False):
        m = mole.copy()
        if mouth:
            for x in range(6, 10): m.putpixel((x, 11), rgba(INK)); m.putpixel((x, 12), rgba(DG["n"] if x in (7, 8) else INK))
        body = Image.new("RGBA", (16, 24)); body.paste(m, (0, 6+dy))
        a = np.array(body)
        if claw:                                         # mot vuot vung len
            sl = slice(0, 4) if claw < 0 else slice(12, 16); part = a[13+dy:18+dy, sl].copy(); a[13+dy:18+dy, sl] = 0; a[9+dy:14+dy, sl] = part
        a[20:] = 0; body = Image.fromarray(a); body.alpha_composite(soil, (0, 18)); return body
    s.set(0, cell((shade(art(CRACK[0], DG), DGS, 1), 0, 18))); s.set(1, cell((shade(art(CRACK[1], DG), DGS, 1), 0, 18)))
    s.set(2, out(7)); s.set(3, out(2))
    s.set(4, out(0, -1, True)); s.set(5, out(1)); s.set(6, out(0, 1, True)); s.set(7, out(1))
    s.set(8, out(5)); s.set(9, out(10))
    for x, y in ((3, 13), (12, 11), (13, 14)):
        f = s.frame(2); f.putpixel((x, y), rgba(DG["S"])); s.set(2, f)
    chunks(s, 72, [("b88498", "8a5c74", "5c3c5c"), ("ffffff", "f8e8c8", "c8a090"), ("d09868", "a87050", "744440"), ("ffc0cc", "ff9cb0", "d86080")])
    s.im = s.im.crop((0, 0, 64, 95)); return s.save()

# ---- XAC UOP: bang vai kem, vong tran vang ngoc lam
MU = dict(W="f0dcb8", w="b8907c", G="f0b040", T="4ce0d8", Y="9cfff0", D="583c5c")
MUS = {"f0dcb8": ("fff8e4", "d0b098"), "f0b040": ("ffe08c", "b87038")}
MU_F = """
.....KKK
...KKWWW
..KWWWww
..KwwWWW
..KGGGGG
..KGGGGT
..KWWWWW
..KKKKKK
..KKYYKK
..KKKKKK
..KWWwww
...KWWWW
...KKKKK
..KWWWWW
.KWWwwwW
.KwKWWWw
KWWKWWWW
KWwKwwWW
KwWKWWww
KWWKWWWW
KWWKGGGG
KwwKGGGT
KWWKWWWW
.KKKWWww"""
MU_B = """
.....KKK
...KKWWW
..KWWWww
..KwwWWW
..KGGGGG
..KGGGGG
..KWWWWW
..KWWwww
..KwwWWW
..KWWWWW
..KWWwww
...KWWWW
...KKKKK
..KWWWWW
.KWWwwwW
.KwKWWWw
KWWKWWWW
KWwKwwWW
KwWKWWww
KWWKWWWW
KWWKGGGG
KwwKGGGG
KWWKWWWW
.KKKWWww"""
MU_S = """
.....KKKKK......
...KKWWWWWK.....
..KWWwwWWWWK....
..KwwWWWWwwK....
..KGGGGGGGGK....
..KGGGGGGGTK....
..KWWWWWWWWK....
..KWWwKKKKKK....
..KwwWKKKYYK....
..KWWWKKKKKK....
..KWWwwWWWWK....
...KWWWWWwK.....
....KKKKKK......
...KWWWWWKKKKKK.
..KWWwwWKWWwWWWK
..KwWWWWKWWwWWwK
..KWWWWWWKKKKKK.
..KWwwWWWK......
...KWWWwwK......
...KwWWWWK......
...KGGGGGK......
...KGGGGGK......
...KWWwWWK......
...KwWWWwK......"""
MU_L = dict(f=["...KWWK..KWWK...\n...KwwK..KwwK...\n..KWWWK..KWWWK..\n..KKKKK..KKKKK..", "...KWWK..KWWK...\n..KWWWK..KwwK...\n..KKKKK..KWWWK..\n.........KKKKK..", "...KWWK..KWWK...\n...KwwK..KWWWK..\n..KWWWK..KKKKK..\n..KKKKK........."],
            s=["....KWWKWK......\n....KwwKwK......\n....KWWWKWK.....\n....KKKKKKK.....", "...KWWKKWWK.....\n..KwwK..KwwK....\n..KWWWK.KWWWK...\n..KKKKK.KKKKK...", ".....KWWWK......\n.....KwwwK......\n.....KWWWWK.....\n.....KKKKKK....."])
MPILE = """
......KKKKK.....
....KKGGGTGK....
...KWWWWWWWWK...
..KWwwWKWWwWKK..
.KWWWWKwwWWWKWK.
KwWWwwWWWWwwWWWK
KWWwWWWWwWWWWwWK
.KKKKKKKKKKKKKK."""
def mummy():
    s = Sheet("Mummy", 16, 32); b3.PAL[0] = MU
    b3.walker(s, (mir(MU_F, MU), art(MU_S, MU), mir(MU_B, MU)), MU_L, MUS, 0, 1)
    # dai bang long bay sau lung
    for i in range(16):
        im = s.frame(i); r = i//4; k = i % 2; x0 = {0: 14, 1: 1, 2: 14, 3: 14}[r]; d = -1 if x0 == 1 else 1
        for n, (dx, dy) in enumerate(((0, 0), (d if k else 0, 1), (d if k else 0, 2), (0, 3))):
            x, y = min(15, max(0, x0+dx)), 24+dy
            if r != 1 and r != 3 and im.getpixel((x, y))[3] == 0: im.putpixel((x, y), rgba(MU["W" if n < 3 else "w"]))
        s.set(i, im)
    f = s.frame(0); pile = cell((shade(art(MPILE, MU), MUS, 1), 0, 24), h=32); pa = np.array(pile)
    for i, dy in enumerate((3, 9, 15)):
        c = b3.down(f, dy, 30); a = pa.copy(); a[:(30, 28, 27)[i]] = 0; c.alpha_composite(Image.fromarray(a)); s.set(16+i, c)
    s.set(19, pile); return s.save()

# ---- KHUNG LONG OT: than do, mao la xanh, bung kem
RX = dict(R="e04c50", V="6cc054", v="3c8850", C="ffe0a8", c="e8b078", W="fff4d8", O="ff9a3c", Y="ffe88c")
RXS = {"e04c50": ("ff8468", "a02c58"), "6cc054": ("b4ec74", "3c8850"), "ffe0a8": ("fff8dc", "e8b078")}
R_F = """
..............KK
............KKVV
.........KKKVVVV
........KVVKKVVV
.......KKVVVVKVV
......KRKKKVVKKV
.....KRRRRRKKRRR
....KRRRRRRRRRRR
....KRRRRRRRRRRR
....KRRKKKRRRRRR
....KRRKWKRRRRRR
....KRRKKKRRRRRR
....KRRKKKRRRRRR
....KRRRRRRRRRRR
...KRRRRRRRRRKRR
...KRRCCCCCCCCCC
...KRCCCCCCCCCCC
...KRCKWKCCKWKCC
....KRCKCCCCKCCC
.....KKRRRRRRRRR
....KKRRRRRRRRRR
..KKRRRRCCCCCCCC
.KRRKRRCCCCCCCCC
.KRRKRRCcccccccc
.KRKRRRCCCCCCCCC
..KKRRRCCCCCCCCC
...KRRRCcccccccc
...KRRRRCCCCCCCC"""
R_FL = ["...KKRRRRRKK....\n...KRRRRRRRK....\n...KWKKWKKWK....", "...KKRRRRRKK....\n...KWKKWKKWK....\n................"]
def ell(d, x0, y0, x1, y1, c): d.ellipse((x0, y0, x1, y1), fill=rgba(c))
def rex_side(k, mouth=0):
    """k: 0..3 buoc di. mouth: 0 ngam, 1 ha."""
    bob = 0 if k % 2 == 0 else -1; lay = []
    def new(): im = Image.new("RGBA", (32, 32)); return im, ImageDraw.Draw(im)
    def leg(x, dy, back):
        im, d = new(); d.rectangle((x, 22, x+(3 if back else 4), 28+dy), fill=rgba("a02c58" if back else RX["R"])); d.rectangle((x, 28+dy, x+4, 29+dy), fill=rgba("a02c58" if back else RX["R"]))
        im = outline(im)
        for q in (x+1, x+3): im.putpixel((q, 29+dy), rgba(RX["W"]))
        return im
    sw = (0, 2, 0, -2)[k]; up = (0, -1, 0, 0)[k]; uq = (0, 0, 0, -1)[k]
    lay += [leg(12-sw, uq, True), leg(20+sw//2, up, True)]
    im, d = new(); t = (0, 1, 0, -1)[k]
    d.polygon([(9, 14+bob), (3, 13+t), (1, 9+t), (1, 15+t), (4, 20+t), (10, 24+bob)], fill=rgba(RX["R"])); lay.append(outline(im))
    im, d = new(); ell(d, 6, 11+bob, 23, 26+bob, RX["R"]); ell(d, 15, 9+bob, 24, 22+bob, RX["R"]); im = outline(im); a = np.array(im)
    for y in range(32):
        for x in range(32):
            if tuple(a[y, x]) == rgba(RX["R"]) and ((x-16)/7)**2+((y-26-bob)/5.2)**2 < 1: a[y, x] = rgba(RX["c"] if (y+bob) % 3 == 0 else RX["C"])
    lay.append(Image.fromarray(a))
    for x, y, h in ((6, 14, 3), (10, 12, 4), (14, 10, 4)):     # la gai lung
        im, d = new(); d.polygon([(x-1, y+bob+1), (x-1, y-h+bob), (x+2, y-1+bob), (x+2, y+bob+1)], fill=rgba(RX["V"])); lay.insert(-1, outline(im))
    lay += [leg(8+sw, up, False), leg(17-sw//2, uq, False)]
    im, d = new(); hb = bob
    d.rounded_rectangle((16, 4+hb, 26, 14+hb), 3, fill=rgba(RX["R"])); d.rounded_rectangle((20, 8+hb, 30, 14+hb), 2, fill=rgba(RX["R"]))
    if mouth: d.rounded_rectangle((19, 16+hb, 28, 18+hb), 1, fill=rgba(RX["C"])); d.rectangle((18, 13+hb, 21, 18+hb), fill=rgba(RX["R"]))
    im = outline(im); px = lambda x, y, c: im.putpixel((x, y+hb), rgba(c))
    for x in range(21, 31):
        for y in (12, 13, 14):
            if im.getpixel((x, y+hb)) == rgba(RX["R"]): px(x, y, RX["C"])
    if mouth:
        for x in range(22, 28): px(x, 15, "ff9a3c")
        for x in (23, 26, 28): px(x, 15, RX["W"])
    else:
        for x in (24, 28): px(x, 14, RX["W"])
        for x in range(21, 30): px(x, 13, INK) if x < 23 else None
    for x, y in ((21, 7), (22, 7), (21, 8), (22, 8), (21, 9), (22, 9)): px(x, y, INK)
    px(22, 7, "ffffff"); px(28, 10, INK); lay.append(im)
    im, d = new(); d.polygon([(17, 5+hb), (12, 3+hb), (15, 2+hb), (17, 0+hb+1), (20, 2+hb), (24, 2+hb), (21, 5+hb)], fill=rgba(RX["V"])); lay.append(outline(im))
    o = Image.new("RGBA", (32, 32)); [o.alpha_composite(l) for l in lay]; return shade(o, RXS, 2)
def rex():
    s = Sheet("Pepper Rex", 32, 32); top = mir(R_F, RX, 16)
    back = top.copy(); a = np.array(back)                     # nhin sau: xoa mat, dan duoi
    for y in range(6, 28):
        for x in range(32):
            if tuple(a[y, x]) in (rgba(RX["C"]), rgba(RX["c"]), rgba(RX["W"])) or (tuple(a[y, x]) == rgba(INK) and 6 <= x <= 25 and 8 < y < 19): a[y, x] = rgba(RX["R"])
    back = Image.fromarray(a); d = ImageDraw.Draw(back)
    tail = outline(shade(art("....RRRR....\n...RRRRRR...\n...RRRRRR...\n...RRRRRR...\n....RRRR....\n....RRRR....\n.....RR.....\n............", RX, 12), {}, 1))
    leaf = outline(art("............\n....VVVV....\n...VVVVVV...\n....VVVV....\n.....VV.....\n............", RX, 12))
    back.alpha_composite(leaf, (10, 9)); back.alpha_composite(tail, (10, 19))
    def front(tp, k, jaw=0):
        im = Image.new("RGBA", (32, 32)); l, r = {0: (0, 0), 1: (1, 0), 2: (0, 0), 3: (0, 1)}[k]; dy = 1 if k % 2 == 0 else 0
        fl = art(R_FL[l], RX); fr = flip(art(R_FL[r], RX)); im.alpha_composite(fl, (0, 28)); im.alpha_composite(fr, (16, 28)); im.alpha_composite(tp, (0, dy))
        if jaw:
            q = ImageDraw.Draw(im); q.rectangle((9, 17+dy, 22, 20+dy), fill=rgba(INK)); q.rectangle((11, 18+dy, 20, 19+dy), fill=rgba("ff9a3c" if jaw == 1 else "a02c58"))
            for x in (10, 13, 18, 21): im.putpixel((x, 17+dy), rgba(RX["W"]))
            if jaw == 1:
                for x in (14, 15, 16, 17): im.putpixel((x, 18+dy), rgba(RX["Y"]))
        return shade(im, RXS, 2)
    for k in range(4):
        s.set(k, front(top, k)); s.set(8+k, front(back, k)); q = rex_side(k); s.set(4+k, q); s.set(12+k, flip(q))
    s.set(16, front(top, 0, 1)); s.set(17, front(top, 0)); s.set(19, front(top, 0, 2))
    b = shade(art("................................\n....KK..............KK..........\n...KWK.............KWWK.KK......\n..KWWK..............KWWKWK......\n..KWK................KWWK.......\n..KWK...............KWKWWK......\n..KWWK..K...........KK.KWWK.....\n...KWWKKWK..............KK......\n....KKWWK.......................\n......KK........................", RX, 32), {"fff4d8": ("ffffff", "d8b8a0")}, 1); s.set(18, cell((b, 0, 0), h=32, w=32))
    fire = rex_side(0, 1); fd = ImageDraw.Draw(fire)
    for x, y, c in ((29, 16, "ffe88c"), (30, 15, "ff9a3c"), (30, 17, "ff9a3c"), (31, 16, "ff6a3c"), (30, 16, "ffe88c")): fire.putpixel((x, y), rgba(c))
    s.set(20, fire); s.set(21, rex_side(0)); s.set(23, rex_side(0, 1)); s.set(24, front(back, 0)); s.set(25, front(back, 1)); s.set(27, front(back, 0)); s.set(28, flip(fire)); s.set(29, flip(rex_side(0)))
    return s.save()

# ---- RAN BAY: rong bien tim, vay xanh, rau vang (nhin tu tren, dau huong len)
def serpent_frame(k, n=10):
    ph = k/n*2*math.pi; pts = []
    for i in range(24):
        y = 8+i; amp = .5+i*.17; pts.append((15.5+amp*math.sin(i*.42-ph), y, max(1.0, 4.1-i*.13)))
    im = Image.new("RGBA", (32, 32)); d = ImageDraw.Draw(im)
    def fin(i, sz, c):
        x, y, r = pts[i]; f = sz+(1 if math.sin(ph+i) > 0 else 0)
        for sgn in (-1, 1): d.polygon([(x+sgn*(r-1), y-2), (x+sgn*(r+f), y+1), (x+sgn*(r+f-1), y+4), (x+sgn*(r-1), y+2)], fill=rgba(c))
    fin(5, 5, "4cc8dc"); fin(13, 3, "4cc8dc"); x, y, r = pts[-1]
    y = min(y, 29); d.polygon([(x, y-3), (x-3, y), (x, y+1), (x+3, y)], fill=rgba("4cc8dc"))
    im = outline(im); b = Image.new("RGBA", (32, 32)); bd = ImageDraw.Draw(b)
    for x, y, r in pts: 
        if y+r <= 30: bd.ellipse((x-r, y-r, x+r, y+r), fill=rgba("8850c8"))
    b = outline(b); im.alpha_composite(b)
    im = shade(im, {"8850c8": ("b484f0", "5c3498"), "4cc8dc": ("a0f4f0", "3088b0")}, 1)
    for i in range(3, 22, 3):                               # vay vang doc song lung
        x, y, r = pts[i]
        for dx in ((0, 1) if r > 2 else (0,)): im.putpixel((round(x-.5)+dx, round(y)), rgba("ffd25a"))
    # rau
    w = math.sin(ph)
    for sgn in (-1, 1):
        for i in range(9): im.putpixel((round(15.5+sgn*(4.5+i*.9)), round(6+i*.7+1.6*math.sin(i*.8+ph*sgn))), rgba("ffd25a" if i % 4 else "f0982c"))
    head = shade(mir("..KK....\n..KHK...\n...KHKKK\n....KBBB\n...KBBBB\n..KBBBBB\n..KEEBBB\n..KEKBBB\n..KBBBBB\n...KBBBB\n....KKKK", dict(B="8850c8", H="ffd25a", E="a0fff0")), {"8850c8": ("b484f0", "5c3498"), "ffd25a": ("fff0a8", "f0982c")}, 1)
    im.alpha_composite(head, (8, 0)); im.putpixel((15, 3), rgba("ffd25a")); im.putpixel((16, 3), rgba("ffd25a")); return im
def serpent():
    s = Sheet("Serpent", 32, 32)
    for k in range(10): s.set(k, serpent_frame(k))
    base = np.array(serpent_frame(0)); B = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]])/16
    for k in range(5):
        im = Image.new("RGBA", (32, 32)); cols = (("d0a0ff", "a0fff0"), ("b070f0", "70e0e8"), ("8c50d0", "50b8d0"), ("6c3cac", "3c90b0"), ("54308c", "306c90"))[k]
        for y in range(32):
            for x in range(32):
                if base[y, x, 3] and B[y % 4, x % 4] >= (0, .25, .5, .72, .9)[k]: im.putpixel((x, y), rgba(cols[(x+y)//5 % 2]))
        s.set(10+k, im)
    return s.save()

# ---- SLIME LON: cung ho slime tai mem, trong bung co bong khi (code to mau)
G = dict(K="30303c", D="74748a", M="a0a0b2", L="c8c8d4", H="ffffff", S="565668")
def big(w, h, base, ear):
    im = Image.new("RGBA", (32, 32)); cx = 15.5; top = base-h+1
    for y in range(top, base+1):
        t = (y-top+.5)/h; half = w/2*(1-max(0, 1-t/.5)**2.4*.55)
        for x in range(math.ceil(cx-half), math.floor(cx+half)+1):
            u = (x-cx)/(w/2); q = -u*.7-(t-.42)*1.15; c = "L" if q > .36 else "M" if q > -.42 else "D"
            if y >= base-1: c = "D" if (x//3) % 2 else "S"
            im.putpixel((x, y), rgba(G[c]))
    d = ImageDraw.Draw(im); e = round(w*.27)
    for sgn in (-1, 1):
        x = round(cx+sgn*e); d.rounded_rectangle((x-2, top-ear, x+2, top+3), 2, fill=rgba(G["L"])); d.line((x+2, top-ear+2, x+2, top+1), fill=rgba(G["M"]))
    im = outline(im, G["K"]); d = ImageDraw.Draw(im)
    hx, hy = round(cx-w*.3), top+round(h*.18); d.rectangle((hx, hy, hx+3, hy+1), fill=rgba(G["H"])); d.rectangle((hx-1, hy+2, hx, hy+4), fill=rgba(G["H"]))
    ey = top+round(h*.42)                                   # mat to, mieng rong
    for x in (9, 20): d.rectangle((x, ey, x+2, ey+3), fill=rgba("20202c")); d.rectangle((x, ey, x+1, ey), fill=rgba(G["H"]))
    d.line((13, ey+5, 18, ey+5), fill=rgba("20202c")); d.point([(12, ey+4), (19, ey+4)], fill=rgba("20202c")); d.point([(14, ey+6), (17, ey+6)], fill=rgba(G["H"]))
    for x, y, r in ((24, base-6, 1), (7, base-4, 1), (22, base-3, 0)): d.ellipse((x-r, y-r, x+r, y+r), fill=rgba(G["L"])); 
    return im
def bigslime():
    s = Sheet("Big Slime", 32, 32)
    for i, a in enumerate(((29, 17, 29, 4), (28, 18, 28, 5), (27, 19, 27, 5), (26, 19, 26, 5), (25, 20, 25, 4), (26, 19, 26, 5), (27, 19, 27, 5), (28, 18, 29, 4))): s.set(i, big(*a))
    return s.save()

def fireball():
    s = Sheet("Fireball", 8, 8); T = [".rr.....\n.ror.r..\nrooorr..\nroyyor..\nroywyor.\nroyyyor.\n.royor..\n..rrr...", "...rr...\n.r.ror..\nrrorooor\n.royyor.\n.oywyor.\nroyyyor.\n.rooor..\n..rrr..."]
    T = [t.replace("rrorooor", "rrrooor.") for t in T]; c = dict(r="e8483c", o="ff9a3c", y="ffe27a", w="ffffff")
    for i in range(16): m = art(T[(i+i//4) % 2], c, 8); s.set(i, flip(m) if i % 3 == 0 else m)
    return s.save()

if __name__ == "__main__":
    for f in (duggy, mummy, rex, serpent, bigslime, fireball): print(f().name)
