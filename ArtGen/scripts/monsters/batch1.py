from mon import *
from PIL import ImageDraw
import math

# ---------------------------------------------------------------- SLIME: giot thach co chop xoan
G = dict(K="30303c", D="74748a", M="a0a0b2", L="c8c8d4", H="ffffff", S="565668")
def blob(w, h, base, ear=3, lean=0):
    """Khoi thach day bet, vai tron, hai tai mem lac lu (ear = chieu cao tai, lean = nghieng)."""
    im = Image.new("RGBA", (16, 24)); cx = 7.5; top = base-h+1
    for y in range(top, base+1):
        t = (y-top+.5)/h
        half = w/2*(1-max(0, 1-t/.55)**2.4*.62)
        for x in range(math.ceil(cx-half), math.floor(cx+half)+1):
            u = (x-cx)/(w/2); s = -u*.7-(t-.42)*1.15
            c = "L" if s > .34 else "M" if s > -.4 else "D"
            if y == base: c = "D" if (x % 4) else "S"
            im.putpixel((x, y), rgba(G[c]))
    e = max(2, round(w*.27))
    for side in (-1, 1):
        for k in range(ear):
            x = round(cx+side*e-.5)+round(lean*k/max(1, ear))
            for dx in (0, 1): im.putpixel((x+dx, top-1-k+(1 if ear < 2 else 0)), rgba(G["L" if side < 0 or dx == 0 else "M"]))
    hx, hy = round(cx-w*.3), top+max(1, round(h*.22))
    for dx, dy in ((0, 0), (1, 0), (0, 1)): im.putpixel((hx+dx, hy+dy), rgba(G["H"]))
    for bx, by in ((w*.3, 2), (w*.14, 1)): im.putpixel((round(cx+bx), base-round(by)-1), rgba(G["L"]))
    return outline(im, G["K"])

FACE = dict(K="241a3c", W="ffffff", R="ff5a5a", P="8a4a7a")
FACES = {
 22: (["KW..WK"], None),
}
def face(kind):
    im = Image.new("RGBA", (16, 24)); p = lambda x, y, c: im.putpixel((x, y), rgba(FACE[c]))
    if kind == "open":
        for x in (5, 9):
            for dx in (0, 1):
                for dy in range(3): p(x+dx, 16+dy, "K")
            p(x, 16, "W")
        p(7, 20, "K"); p(8, 20, "K")
    if kind == "squint":
        for x in (4, 5, 6, 9, 10, 11): p(x, 18, "K")
        p(7, 20, "K"); p(8, 20, "K")
    if kind == "hurt":
        for x, y in ((4, 16), (5, 17), (4, 18), (11, 16), (10, 17), (11, 18), (7, 20), (8, 20), (6, 21), (9, 21)): p(x, y, "K")
    if kind == "angry":
        for x, y in ((4, 15), (5, 16), (6, 17), (11, 15), (10, 16), (9, 17)): p(x, y, "K")
        for x in (4, 5, 10, 11): p(x, 17, "K"); p(x, 18, "R")
        for x in (6, 7, 8, 9): p(x, 20, "K")
        p(6, 21, "W"); p(9, 21, "W")
    return im

def tinted(im, col):
    a = np.array(im).astype(float); a[..., :3] *= np.array(col)/255; return Image.fromarray(a.astype("uint8"))

def slime():
    s = Sheet("Green Slime")
    walk = [blob(13, 8, 21, 2, 0), blob(12, 9, 20, 3, 1), blob(11, 10, 19, 3, 0), blob(12, 9, 20, 3, -1)]
    for i in range(16): s.set(i, walk[i % 4])
    for i, b in enumerate([blob(13, 8, 21, 2, 0), blob(14, 7, 21, 2, 0), blob(14, 6, 21, 2, 0), blob(12, 10, 20, 3, 0)]): s.set(16+i, b)
    # manh vang (8x8)
    for i, (w, h, x, y) in enumerate(((5, 4, 1, 1), (3, 3, 10, 1), (4, 4, 1, 9), (4, 3, 10, 9))):
        t = Image.new("RGBA", (8, 8)); d = ImageDraw.Draw(t); d.ellipse((1, 1, w, h), fill=rgba(G["M"])); t.putpixel((2, 2), rgba(G["L"]))
        s.at(outline(t, G["K"]), (0, 8, 0, 8)[i], 120+(0, 0, 8, 8)[i])
    P = dict(K=INK, r="ff6a8a", R="e0406e", w="ffd8e0", y="ffd25a", o="f0982c")
    s.at(art(".KK.KK..\nKwrKrrK.\nKrrrrRK.\nKrrrRRK.\n.KrRRK..\n..KRK...\n...K....\n........", P, 8), 16, 120)
    s.at(art("..KKK...\n..KyK...\n..KyK...\n..KoK...\n..KKK...\n..KoK...\n..KKK...\n........", P, 8), 24, 120)
    s.at(art("..KKK...\n.KKrKK..\n.KrrrK..\n.KKrKK..\n..KKK...\n........\n........", P, 8), 16, 128)
    for i, k in ((22, "open"), (23, "squint"), (26, "hurt"), (27, "angry")): s.set(i, face(k))
    # mam la / hoa sao, 8 goc nghieng
    tips = ((3, 9), (4, 8), (5, 7), (7, 7), (7, 7), (9, 7), (10, 8), (12, 9))
    for n, base in ((0, 28), (1, 36)):
        for i, (tx, ty) in enumerate(tips):
            c = Image.new("RGBA", (16, 24)); d = ImageDraw.Draw(c)
            d.line((7, 12, tx, ty+1), fill=rgba("4c4c5c"))
            if n == 0:
                for dx, dy, q in ((0, 0, "L"), (1, 0, "M"), (0, -1, "H"), (-1, 0, "L"), (0, 1, "D")): c.putpixel((tx+dx, ty+dy), rgba(G[q]))
            else:
                for dx, dy, q in ((0, -1, "ffe58a"), (-1, 0, "ffc04a"), (1, 0, "f0982c"), (0, 1, "f0982c"), (0, 0, "fff8d8")): c.putpixel((tx+dx, ty+dy), rgba(q))
            tip = Image.new("RGBA", (16, 24))
            for x, y in ((tx, ty), (tx+1, ty), (tx-1, ty), (tx, ty-1), (tx, ty+1)): tip.putpixel((x, y), c.getpixel((x, y)))
            o = outline(tip, G["K"] if n == 0 else INK); c.alpha_composite(o); s.set(base+i, c)
    for i, col in enumerate(((120, 235, 90), (90, 210, 250), (255, 110, 90))):
        b = blob(11, 8, 21, 2, 0); b = tinted(b, col); b.alpha_composite(face("open"), (0, 0)); s.at(b.crop((0, 8, 16, 24)), i*16, 264)
    return s.save()

# ---------------------------------------------------------------- DOI: tai to, canh ho phach
BAT = dict(P="6a4aa8", L="9a78d8", C="c8a8f0", Y="ffe27a", W="f0a04c", w="b85c48", F="ffffff")
B0 = """
KK............KK
KWK..K....K..KWK
KWWK.KK..KK.KWWK
KWWWKKPKKPKKWWWK
.KWWKLLPPPPKWWK.
.KWwwPPPPPPwwWK.
..KwwYYPPYYwwK..
...KKYKPPKYKK...
....KPPFFPPK....
.....KPCCPK.....
......KCCK......
.......KK......."""
B1 = """
.....K....K.....
.....KK..KK.....
.KKK.KPKKPK.KKK.
KWWWKLLPPPPKWWWK
KWWwwPPPPPPwwWWK
.KwwwYYPPYYwwwK.
..KKKYKPPKYKKK..
....KPPFFPPK....
.....KPCCPK.....
......KCCK......
.......KK......."""
B2 = """
.....K....K.....
.....KK..KK.....
.....KPKKPK.....
...KKLLPPPPKK...
..KWwPPPPPPwWK..
.KWWwYYPPYYwWWK.
.KWwKYKPPKYKwWK.
KWWwKPPFFPPKwWWK
KWwK.KPCCPK.KwWK
KWK...KCCK...KWK
.K.....KK.....K."""
BS = """
.....K....K.....
.....KKKKKK.....
....KWWwWWWK....
...KWWWwwWWWK...
...KWWwwwwWWK...
...KWWwwwwWWK...
...KwWWwwWWwK...
....KPPPPPPK....
....KPKPPKPK....
....KPPPPPPK....
.....KPKKPK.....
.....KK..KK....."""
def bat(name="Bat", pal=BAT):
    s = Sheet(name); f0 = cell((art(B0, pal), 0, 9)); f1 = cell((art(B1, pal), 0, 10)); f2 = cell((art(B2, pal), 0, 9)); z = cell((art(BS, pal), 0, 12))
    fly = [f0, f1, f2, f1]
    for i in range(16): s.set(i, fly[i % 4])
    s.set(4, z)
    D = ["........\n.KKK....\nKWWWK...\n.KKwWK..\n...KwK..\n....K...\n........\n........",
         "........\n..KKKK..\n.KLPPPK.\n.KPYKPK.\n.KPPPPK.\n..KKKK..\n........\n........",
         "........\n........\nKKK.....\nKWWKKK..\n.KwwwWK.\n..KKKK..\n........\n........",
         "........\n..K.....\n.KPK....\n.KPPK...\n..KPPK..\n...KK...\n........\n........"]
    for i, t in enumerate(D): s.at(art(t, pal, 8), i % 2*8, 96+i//2*8)
    return s.save()

# ---------------------------------------------------------------- BO: bo dom dom, vo man cham vang
BUG = dict(B="b04488", b="7c2c70", Y="ffd25a", l="dc74a8", T="c4f4f4", t="7cc4dc", H="4a3c88", h="6c5cb0", E="fff4c8")
DOWN = """
.....KKKKKK.....
...KKlBBBBBKK...
..KlBYBbbBYBbK..
..KBBBBbbBBBbK..
..KBYBBbbBBYbK..
..KKBBKKKKBBKK..
...KKKhHHHKKK...
....KhHHHHHK....
....KEKHHKEK....
....KEEHHEEK....
.....KKHHKK.....
....K..KK..K....
...K........K..."""
UP = """
...K........K...
....K..KK..K....
.....KKHHKK.....
....KKKKKKKK....
...KlBBbbBBBK...
..KlBYBbbBYBbK..
..KBBBBbbBBBbK..
..KBYBBbbBBYbK..
..KBBBBbbBBBbK..
...KbYBbbBYbK...
....KKbbbbKK....
...K..KKKK..K...
................"""
SIDE = """
...KKKKKK.......
..KlBBYBBK..KK..
.KlBBBBBBBKK..K.
.KBYBBBYBBKhHK..
.KBBBBBBBBKHHHK.
.KbbBYBBbbKHEKK.
..KbbbbbbKKHEKK.
...KKKKKKKKHHK..
....K.K.K.KKK...
...K..K..K......"""
SW = [["KKKK............","KTTTKK..........","KTTTTTKK........",".KtTTTTTK.......","..KKttTTTK......","....KKKKKK......"],
      ["................","................","KKKKK...........","KTTTTKKKK.......",".KtttTTTTK......","..KKKKKKKK......"],
      ["................","................","................","................","................","................"]]
FW = [["KKK..........KKK", "KTTKK......KKTTK", "KTTTTK....KTTTTK", ".KtTTTK..KTTTtK.", "..KttTTKKTTttK..", "...KKKKKKKKKK..."],
      ["................", "KKKK........KKKK", "KTTTKK....KKTTTK", ".KtTTTK..KTTTtK.", "..KKttTKKTttKK..", "....KKKKKKKK...."],
      ["................", "................", "................", ".KK..........KK.", "KTTKK......KKTTK", "KtttTK....KTtttK"]]
def bug(name="Bug", pal=BUG):
    s = Sheet(name, 16, 16)
    for i, k in enumerate((0, 1, 2, 1)):
        w = art("\n".join(FW[k]), pal); sw = art("\n".join(SW[k]), pal); dy = 0
        s.set(i, cell((w, 0, 0), (art(DOWN, pal), 0, 3), h=16))
        side = cell((art(SIDE, pal), 0, 5), (sw, 1, 1), h=16)
        s.set(4+i, side); s.set(12+i, flip(side))
        s.set(8+i, cell((w, 0, 2), (art(UP, pal), 0, 2), h=16))
    D = ["........\n.KKKK...\nKlBBbK..\nKBYBbK..\n.KKKK...\n........\n........\n........",
         "........\n.KKKK...\nKTTTtK..\n.KKtK...\n...K....\n........\n........\n........",
         "........\n..KKK...\n.KhHHK..\n.KHEKK..\n..KKK...\n........\n........\n........",
         "........\n.KK.....\n..KK....\n...KK...\n..KK....\n........\n........\n........"]
    for i, t in enumerate(D): s.at(art(t, pal, 8), i % 2*8, 64+i//2*8)
    return s.save()

# ---------------------------------------------------------------- BUI THAN: cuc bong muoi co tan lua
DS = dict(A="4c3c60", a="64547c", c="362a4c", E="fff4c8", O="ff9a3c", o="e8553c", Y="ffe27a")
def dust():
    s = Sheet("Dust Spirit")
    def puff(cy, rx, ry, spin, blink=False, spark=0):
        im = Image.new("RGBA", (16, 24)); cx = 7.5
        for y in range(24):
            for x in range(16):
                dx, dy = (x-cx)/rx, (y-cy)/ry; r = math.hypot(dx, dy); a = math.atan2(dy, dx)
                if r <= 1+.17*(math.cos(a*9+spin) > .25):
                    v = -dx*.6-dy*.9; im.putpixel((x, y), rgba(DS["a"] if v > .42 else DS["A"] if v > -.45 else DS["c"]))
        im = outline(im); ey = round(cy-1)
        for x, y, q in ((3, 3, "O"), (4, 4, "Y"), (5, 4, "O"), (6, 5, "o"), (11, 3, "O"), (10, 4, "o"), (12, -2, "o"), (11, -3, "O")):
            if im.getpixel((x, ey+y))[3] and im.getpixel((x, ey+y)) != rgba(INK): im.putpixel((x, ey+y), rgba(DS[q]))
        for x, outer in ((4, 4), (9, 11)):      # mat than hong, may xech
            for dx in (0, 1, 2):
                for dy in (0, 1): im.putpixel((x+dx, ey+dy), rgba(DS["Y" if dy == 0 else "O"]))
            im.putpixel((x+1, ey), rgba(DS["E"])); im.putpixel((outer, ey-1), rgba(INK)); im.putpixel((outer, ey), rgba(DS["Y"]))
            im.putpixel(((6 if x == 4 else 9), ey), rgba(INK))
        top = next(y for y in range(24) if im.getpixel((7, y))[3])
        for x, y, q in (((6, 2, "O"), (8, 1, "Y"), (7, 0, "o")), ((6, 1, "Y"), (7, 0, "O"), (9, 2, "o")), ((8, 2, "Y"), (7, 1, "O"), (8, 0, "o")), ((7, 0, "Y"), (6, 1, "o"), (9, 1, "O")))[spark]:
            im.putpixel((x, top+y), rgba(DS[q]))
        return im
    for i, f in enumerate((puff(17, 5.9, 4.9, 0, spark=0), puff(16, 5.3, 5.5, 1.6, spark=1), puff(15, 5.2, 5.6, 3.2, spark=2), puff(16, 5.6, 5.2, 4.8, spark=3))): s.set(i, f)
    D = [".KKKK...\nKaAAcK..\nKAEEAK..\nKAEKcK..\nKcAccK..\n.KKKK...\n........\n........",
         "........\n..KKK...\n.KaAcK..\n.KAAcK..\n..KKK...\n........\n........\n........",
         "........\n.KKK....\nKaAcK...\nKAOcK...\n.KKK....\n........\n........\n........",
         "........\n..KK....\n.KYOK...\n.KOoK...\n..KK....\n........\n........\n........"]
    for i, t in enumerate(D): s.at(art(t, DS, 8), i % 2*8, 24+i//2*8)
    return s.save()

# ---------------------------------------------------------------- CUA DA: tang da reu, tinh the vang
CR = dict(L="b4b0d0", M="8680ac", D="5e5688", d="463c70", G="ffe58a", g="f0a03c", V="8cc85c", v="4e9454",
          C="ff8a68", R="e0584e", r="a83850", W="ffffff", p="ffc4a0")
ROCK = """
.....KKKKK......
...KKLLLLMKK....
..KLLLLMMMMDK...
..KLLMMMKGKDDK..
.KLLMMMKGgKMDDK.
.KLMMMMKggKMDDK.
KLLMMDMMKKMMDDDK
KLMMDMMMMMMDDDdK
KMVVMMMDMMMDDDdK
KVVvVMDMMMDDVVdK
KDvVvDDDDDDVvddK
.KdddddddddddDK.
..KKKKKKKKKKKK.."""
TOP = "\n".join(ROCK.strip("\n").split("\n")[:11])
LEGS = {
 "down": ["""
.KKKKKKKKKKKKKK.
KCCKKWWKKWWKKCCK
KCRCKWKKKWKKCRCK
KRKRKCCCCCCKRKRK
.K.KCRCCCCRCK.K.
..KrKKRRRRKKrK..
..KK..KKKK..KK..""","""
.KKKKKKKKKKKKKK.
KCCKKWWKKWWKKKK.
KCRCKWKKKWKKCCKK
KRKRKCCCCCCKCRCK
.K.KCRCCCCRKRKRK
.KrKKKRRRRKrKK..
.KK...KKKK.KK...""","""
.KKKKKKKKKKKKKK.
.KKKKWWKKWWKKCCK
KKCCKWKKKWKKCRCK
KCRCKCCCCCCKRKRK
KRKRKRCCCCRCK.K.
..KKrKRRRRKKKrK.
...KK.KKKK...KK."""],
 "right": ["""
.KKKKKKKKKKKKKK.
..KRCCCCCKWWKWWK
..KRCCCCCKKWKKWK
.KRRKRCCCCCKKCCK
.KrKKrKRRRKKCRCK
.KK.KrKKrK.KRKRK
.....KK.KK..K.K.""","""
.KKKKKKKKKKKKKK.
..KRCCCCCKWWKWWK
..KRCCCCCKKWKKWK
..KRKRCCCCCKKCCK
.KrKKrKRRKKKCRCK
KrK.KrK.KrKKRKRK
.K...K...KK.K.K.""","""
.KKKKKKKKKKKKKK.
..KRCCCCCKWWKWWK
..KRCCCCCKKWKCCK
..KRRKCCCCCKCRCK
...KrKRRRRKKRKRK
...KrKrK.KrKK.K.
....K.K...K....."""],
 "up": ["""
.KKKKKKKKKKKKKK.
KCK.KRRRRRRK.KCK
KRCKRCCCCCCRKCRK
KKRKRCCCCCCRKRKK
...KRRCCCCRRK...
..KrKKRRRRKKrK..
..KK..KKKK..KK..""","""
.KKKKKKKKKKKKKK.
KCK.KRRRRRRK.KK.
KRCKRCCCCCCRKCK.
KKRKRCCCCCCRKRCK
...KRRCCCCRRKKRK
.KrKKKRRRRKrK.K.
.KK...KKKK.KK...""","""
.KKKKKKKKKKKKKK.
.KK.KRRRRRRK.KCK
.KCKRCCCCCCRKCRK
KCRKRCCCCCCRKRKK
KRKKRRCCCCRRK...
.K.KrKRRRRKKKrK.
...KK.KKKK...KK."""]}
BARE = """
....WW....WW....
...KWKK..KKWK...
...KKRK..KRKK...
KK.KpCCCCCCRK.KK
KCKpCCCCCCCCRKCK
KCRCCCRCCRCCCRCK
KRKRCCCCCCCCRKRK
.K.KRCKKKKCRK.K.
...KrRRRRRRrK..."""
BL = ["..KrKKrKKrKKrK..\n..KK.KK..KK.KK..", ".KrKKrK..KrKrK..\n.KK..KK..K.KK...", "..KrKKrKKrKKrK..\n..KK.KK..KK.KK..", "..KrKrK..KrKKrK.\n...KK.K..KK..KK."]
def crab(name="Rock Crab", pal=CR):
    s = Sheet(name); top = art(TOP, pal); rock = cell((art(ROCK, pal), 0, 11))
    for r, d in enumerate(("down", "right", "up", "left")):
        s.set(r*4, rock)
        for i in range(3):
            l = art(LEGS["right" if d == "left" else d][i], pal); l = flip(l) if d == "left" else l
            s.set(r*4+1+i, cell((l, 0, 17), (top, 0, 6 if i else 7)))
    for i in range(4): s.set(16+i, cell((art(BL[i], pal), 0, 22), (art(BARE, pal), 0, 13 if i % 2 == 0 else 12)))
    D = [".KKK....\nKLMMK...\nKMMDDK..\n.KDDdK..\n..KKK...\n........\n........\n........",
         "..KKK...\n.KCCRK..\nKCRKKK..\nKRK.....\n.K......\n........\n........\n........",
         ".KKKK...\nKVVvMK..\nKMDDdK..\n.KKKK...\n........\n........\n........\n........",
         "..KK....\n.KGGK...\n.KGgK...\n..KgK...\n...K....\n........\n........\n........"]
    for i, t in enumerate(D): s.at(art(t, pal, 8), i % 2*8, 120+i//2*8)
    return s.save()

if __name__ == "__main__":
    for f in (slime, bat, bug, dust, crab): print(f().name)
