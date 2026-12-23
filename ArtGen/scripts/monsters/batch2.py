from mon import *
import batch1 as b1

# ---- DOI bien the: them mao rieng
def bat_variant(name, pal, crest):
    s = b1.bat(name, pal)
    for i in range(16):
        if i == 4: continue
        f = s.frame(i); e = (10, 10, 9, 10)[i % 4]; c = f.copy()
        for x, y, q in crest(i % 4): c.putpixel((x, e+y), rgba(q))
        s.im.paste(c, (i % 4*16, i//4*24))
    return s.save()
def ice(k):
    return [(7, -3, INK), (8, -3, INK), (6, -2, INK), (7, -2, "ffffff"), (8, -2, "a8e4ff"), (9, -2, INK), (6, -1, INK), (7, -1, "ffffff"), (8, -1, "a8e4ff"), (9, -1, INK),
            (6, 0, INK), (7, 0, "d4f4ff"), (8, 0, "78bcf0"), (9, 0, INK), (7, 1, "d4f4ff"), (8, 1, "78bcf0"), (7, 2, "a8e4ff"), (8, 2, "78bcf0")]
def fire(k):
    d = (0, 1, 0, -1)[k]
    p = [(7+d, -3, "ff8a3c"), (7, -2, "ffc84a"), (8, -2, "ff8a3c"), (6, -1, "ff8a3c"), (7, -1, "fff0a0"), (8, -1, "ffc84a"), (9, -1, "e8483c"),
         (6, 0, "ff8a3c"), (7, 0, "fff0a0"), (8, 0, "fff0a0"), (9, 0, "e8483c"), (7, 1, "ffc84a"), (8, 1, "ffc84a"), (7, 2, "ff8a3c"), (8, 2, "ff8a3c")]
    return p
def crown(k):
    g, y, d = "ffd25a", "fff0b0", "d8842c"
    return [(5, 0, g), (7, -1, y), (8, -1, g), (10, 0, d), (5, 1, g), (6, 1, y), (7, 0, y), (8, 0, g), (7, 1, g), (8, 1, g), (9, 1, d), (10, 1, d), (6, 2, d), (7, 2, "5af0e0"), (8, 2, "2cb0c0"), (9, 2, d)]

BUG_A = dict(B="8490b4", b="586088", Y="ff8a5a", l="c8d4ec", T="ffd8a0", t="d89c5c", H="7c3048", h="a84860", E="fff4c8")

# ---- CUA bien the
ROCK_L = """
......KKK.......
....KKLLMKK.....
...KLLMOMMDK....
..KLLMMOMMDDKK..
.KLLMMOYOMMDDDK.
.KLMMMMOMMMDODK.
KLLMOMMOMMMOODDK
KLMMOOMMOMOYODDK
KMMOYOMMOOOMODDK
KMMMOMMMMOMMDDDK
KDMMMMDDDDDDDdDK
.KdddddddddddDK.
..KKKKKKKKKKKK.."""
ROCK_I = """
....KK...KK.....
...KgIK.KIiK....
...KIiK.KIiKKK..
..KKIiKKKIiKIiK.
.KLKIiKLMIiKIiK.
.KLLKKMMMKKMKKK.
KLLMMMMMMMMMDDDK
KLKKMMMKKMMDDDDK
KKIiKMKIiKMDDKKK
KKIiKMKIiKMDKIiK
KDKKDDDKKDDDDKKK
.KdddddddddddDK.
..KKKKKKKKKKKK.."""
LAVA = dict(b1.CR, L="7c6470", M="54444e", D="3c3040", d="30283a", O="ff7a2c", Y="ffe06a", V="54444e", v="3c3040", G="ff7a2c", g="ff7a2c", C="d884e8", R="a050c0", r="6c3490", p="f4c0f8")
IRI = dict(b1.CR, L="a88cd8", M="7458b0", D="543c8c", d="402c70", g="ffffff", I="9cf4f0", i="38b4c8", V="7458b0", v="543c8c", G="9cf4f0", C="b4e85c", R="78b83c", r="488434", p="e4ffa0")
def crab_variant(name, rock, pal):
    keep = b1.ROCK, b1.TOP; b1.ROCK = rock; b1.TOP = "\n".join(rock.strip("\n").split("\n")[:11])
    try: s = b1.crab(name, pal)
    finally: b1.ROCK, b1.TOP = keep
    chunks(s, 120, [(pal["L"], pal["M"], pal["D"]), (pal["p"], pal["C"], pal["R"]), (pal["L"], pal["M"], pal["d"]), (pal["p"], pal["C"], pal["r"])])
    return s.save()

# ---- RUOI: mat do to, minh xanh la anh kim
FL = dict(G="4cb878", g="2c7c68", R="f0506c", W="ffd8dc", P="ffb070", T="e8f0ff", t="a8b4e0")
FLS = {"4cb878": ("a0f0a0", "2c7c68"), "f0506c": ("ff8a94", "a82c5c")}
F_DOWN = """
......KK
.....KgG
.....KGG
....KgGG
....KGGG
....KKKK
...KRRRK
..KRWRRR
..KRRRRR
..KRRRRK
...KRRKP
....KKPP
.....K.K"""
F_UP = """
.....KKK
....KRRG
...KRRRG
...KRRRG
....KKKK
....KGGG
...KGGGG
...KgggG
...KGGGG
...KgggG
....KGGG
....KKgG
......KK"""
F_SIDE = """
..........KKK...
.KKKK....KRRRK..
KGGgGKKKKRRWRRK.
KGgGGgGGgRRRRRK.
KGGgGGgGGKRRRKPK
.KKGGgGGGGKKKPPK
...KKKKKKKK..KK.
...K..K..K......"""
FW2 = ["""
.KKK........KKK.
KTTTK......KTTTK
KTtTTK....KTTtTK
KTTtTTK..KTTtTTK
.KTTtTK..KTtTTK.
..KKTTTKKTTTKK..
....KKKKKKKK....""", """
................
................
KKKKK......KKKKK
KTTTTKK..KKTTTTK
KTtttTTKKTTtttTK
.KTTTTTKKTTTTTK.
..KKKKKKKKKKKK..""", """
................
................
................
....KKK..KKK....
..KKTTTKKTTTKK..
.KTttTKKKKTttTK.
KTTTKK....KKTTTK"""]
def fly():
    s = Sheet("Fly")
    dn, up, sd = shade(mir(F_DOWN, FL), FLS, 1), shade(mir(F_UP, FL), FLS, 1), shade(art(F_SIDE, FL), FLS, 1)
    for i, k in enumerate((0, 1, 2, 1)):
        w = art(FW2[k], FL); sw = art("\n".join(b1.SW[k]), FL)
        s.set(i, cell((w, 0, 8), (dn, 0, 10))); s.set(8+i, cell((w, 0, 10), (up, 0, 9)))
        r = cell((sd, 0, 14), (sw, 1, 9)); s.set(4+i, r); s.set(12+i, flip(r))
    chunks(s, 120, [("a0f0a0", "4cb878", "2c7c68"), ("ff8a94", "f0506c", "a82c5c"), ("ffffff", "e8f0ff", "a8b4e0"), ("a0f0a0", "4cb878", "2c7c68")])
    return s.save()

# ---- SAU: sau la mong hong, ken la
GR = dict(G="b8dc5c", g="6ca848", Y="ffe27a", H="ffa0a8", E="ffffff", P="f07888", C="d89c50", c="a8683c")
GRS = {"b8dc5c": ("e4f890", "88bc4c"), "ffa0a8": ("ffd0cc", "e07088"), "d89c50": ("f8cc80", "a8683c")}
G_DOWN = """
......KK
.....KGG
....KGGG
....KGYG
....Kggg
...KGGGG
...KGGYG
...KKggg
...KGGGG
..KGGGYG
..KKgggg
..K.KKKK
...KHHHH
..KHHHHH
..KHKEHH
..KHKKHP
...KHHHH
....KKKK"""
G_UP = """
...K....
....KKKK
...KHHHH
..KHHHHH
..KHHHHH
...KKKKK
...KGGGG
..KGGGYG
..KKgggg
..KGGGGG
...KGGYG
...KKggg
...KGGGG
....KGYG
.....KGG
......KK"""
G_SIDE = ["""
...........K..K.
.KKK.KKK.KKKHHKK
KGGGKGGGKGKHHHHK
KGYGKGYGKGKHHKHK
KGGGKGGGKGKHHEHK
KgggKgggKgKHHHHK
.KPKKKPKKKPKKKK.
..K...K...K.....""","""
.....KKK...K..K.
....KGGGK.KKHHKK
.KKKKGYGKKKHHHHK
KGGGKGGGKGKHHKHK
KGYGKgggKGKHHEHK
KgggKKKKKgKHHHHK
.KPKK...KKPKKKK.
..K.......K....."""]
COC = """
.....KKK
....KCCC
...KCcCC
...KCCcC
..KCCCCc
..KCcCCC
..KCCcCC
..KCCCCc
..KCcCCC
..KCCcCC
..KCCCCc
...KcCCC
...KCcCC
....KCCc
.....KKK"""
def side(k):
    """Sau nhin ngang: 3 dot tron + dau, dot giua cong len khi co nguoi."""
    im = Image.new("RGBA", (16, 10)); px = im.putpixel
    def ball(cx, cy, rx, ry, c):
        m = Image.new("RGBA", (16, 10))
        for y in range(10):
            for x in range(16):
                if ((x-cx)/rx)**2+((y-cy)/ry)**2 <= 1: m.putpixel((x, y), rgba(c))
        im.alpha_composite(outline(m))
    seg = ((2.4, 5.4, 1.9, 2.2), (5.8, 5.2, 2.2, 2.4)) if k == 0 else ((3, 5.6, 1.9, 2.0), (5.9, 3.6, 2.1, 2.4))
    for s in seg: ball(*s, GR["G"])
    ball(8.6, 5.3 if k == 0 else 4.6, 2, 2.5, GR["G"]); ball(12.2, 4.8, 2.7, 2.9, GR["H"])
    for sx, sy, *_ in seg: px((round(sx), round(sy)), rgba(GR["Y"]))
    for x, y in ((13, 4), (13, 5)): px((x, y), rgba(INK))
    px((13, 4), rgba("ffffff")); px((12, 1), rgba(INK)); px((14, 0), rgba(INK)); px((14, 1), rgba(INK))
    for x in ((3, 6, 9, 12) if k == 0 else (3, 9, 12)): px((x, 8), rgba(GR["P"])); px((x, 9), rgba(INK))
    return im
def drop(text, idx): return "\n".join(r for i, r in enumerate(text.strip("\n").split("\n")) if i not in idx)
def grub():
    s = Sheet("Grub"); sh = lambda im: shade(im, GRS, 1)
    dn = [sh(mir(G_DOWN, GR)), sh(mir(drop(G_DOWN, (5, 8)), GR))]; up = [sh(mir(G_UP, GR)), sh(mir(drop(G_UP, (6, 9)), GR))]; sd = [sh(side(k)) for k in (0, 1)]
    for i in range(4):
        k = i % 2; s.set(i, cell((dn[k], 0, 24-dn[k].height))); s.set(8+i, cell((up[k], 0, 23-up[k].height)))
        r = cell((sd[k], 0, 13)); s.set(4+i, r); s.set(12+i, flip(r))
    base = cell((dn[0], 0, 6)); coc = cell((sh(mir(COC, GR)), 0, 8))
    for i, cut in enumerate((11, 14, 17)):
        c = Image.new("RGBA", (16, 24)); c.paste(coc.crop((0, 0, 16, cut)), (0, 0)); c.paste(base.crop((0, cut, 16, 24)), (0, cut)); s.set(16+i, outline_gap(c))
    s.set(19, coc)
    chunks(s, 120, [("e4f890", "b8dc5c", "6ca848"), ("ffd0cc", "ffa0a8", "e07088"), ("f8cc80", "d89c50", "a8683c"), ("e4f890", "b8dc5c", "6ca848")])
    return s.save()
def outline_gap(c): return c

# ---- MA: dom ma trum khan, sao tren tran, duoi khoi
GH = dict(G="a8ece0", g="68b8c8", S="ffe27a", E="ffffff", P="ff9cb4")
GHS = {"a8ece0": ("e8fff4", "68b8c8")}
CG = dict(G="6a5ca0", g="44386c", S="ff6a8a", E="ffe27a", P="ff6a8a")
CGS = {"6a5ca0": ("a090dc", "44386c")}
GF = """
.....KKK
...KKGGG
..KGGGGG
..KGGGGS
.KGGGGSS
.KGGGGGS
.KGKKGGG
.KGKEKGG
.KGKKKGG
.KGPPGGK
.KGGGGKK
KKGGGGGK
KGKGGGGG
KGKGGGGG
.KKGGGGG
..KGGGGG
...KGGGG
...KGGGG"""
GS = """
.....KKKKK......
...KKGGGGGKK....
..KGGGGGGGGGK...
..KGGGGGGGSGGK..
.KGGGGGGGSSSGK..
.KGGGGGGGGSGGK..
.KGGGGGGKKGGKK..
.KGGGGGGKEKGKK..
.KGGGGGGKKKGKK..
.KGGGGGGGPGGGK..
.KGGGGKKGGGKK...
.KGGGKGGKKGGK...
..KGGKGGGKGK....
..KGGGKKKGGK....
..KGGGGGGGGK....
..KGGGGGGGK.....
...KGGGGGGK.....
...KGGGGGK......"""
TAIL = ["....KGGGGGGK....\n.....KGGGGK.....\n......KGGK..KK..\n.......KGGKKGK..\n........KKGGK...\n..........KK....",
        "....KGGGGGGK....\n.....KGGGGK.....\n......KGGGK.....\n......KGGK......\n.......KGK......\n........K.......",
        "....KGGGGGGK....\n.....KGGGGK.....\n..KK..KGGK......\n..KGKKGGK.......\n...KGGKK........\n....KK.........."]
def ghost(name, pal, tones, dark=False):
    s = Sheet(name)
    back = GF.replace("S", "G").replace("KKG", "GGG") if False else None
    B = "\n".join(r if i < 3 or i > 10 else r[:2]+"G"*6 if r[1] == "K" else r[:3]+"G"*5 for i, r in enumerate(GF.strip("\n").split("\n")))
    B = B.replace("KKGGGGGK", "KKGGGGGG")
    for i, t in enumerate((0, 1, 2, 1)):
        up = (0, 1, 0, 1)[i] if False else 0
        tl = art(TAIL[t], pal)
        def make(top): return shade(cell((tl, 0, 18), (top, 0, 0)), tones)
        s.set(i, make(mir(GF, pal))); s.set(8+i, make(mir(B, pal))); r = make(art(GS, pal)); s.set(4+i, r); s.set(12+i, flip(r))
    full = np.array(s.frame(2))
    for k in range(4):                      # tan bien
        a = full.copy()
        for y in range(24):
            for x in range(16):
                r = np.hypot(x-10-k, y-6-k); keep = r > (3, 6, 8, 10)[k] and y > (0, 4, 8, 13)[k]
                if not keep: a[y, x] = 0
        im = Image.fromarray(a)
        for x, y in ((3, 4+k*2), (12, 9+k), (8, 3+k*3))[:k+1]: im.putpixel((x, y), rgba(pal["S"]))
        s.set(16+k, im)
    return s.save()

# ---- DAU LAU BAY: so thu co sung, lua tim trong mat
SK = dict(B="f0e4c8", H="a87c9c", V="d06aff", v="ffd0ff", C="a08c90")
SKS = {"f0e4c8": ("fffcf0", "c4a8a0"), "a87c9c": ("d4acc0", "745078")}
S_F = """
KK......
KHK.....
KHHKKKKK
.KKBBBBB
..KBBBBB
.KBBBBBB
.KBKKKBB
.KBKVVKB
.KBKVvKB
.KBBKKBB
..KBBBBK
..KKBBBB
...KBKBK
...KBKBK
....KKKK"""
S_B = """
KK......
KHK.....
KHHKKKKK
.KKBBBBB
..KBBBBB
.KBBBBBB
.KBBBBBB
.KBBBBBB
.KBBBBBB
.KBBBBBB
..KBBBBB
..KKBBBB
...KKBBB
....KKKK"""
S_S = """
..KK............
..KHKK..........
...KHHKKKK......
....KKBBBBKK....
...KBBBBBBBBK...
..KBBBBBBBBBBK..
..KBBBBBBKKKBK..
..KBBBBBKVVvKBK.
..KBBBBBKVvvKBBK
..KBBBBBBKKKBBKK
...KBBBBBBBBBBBK
....KKBBBBBBKBKK
.....KKBKBKBKBK.
......KBKBKBKK..
.......KKKKKK..."""
def skull():
    s = Sheet("Haunted Skull", 16, 16); hot = dict(SK, V="ffe27a", v="ffffff")
    for c, p in enumerate((SK, hot)):
        f, b, d = (shade(q, SKS, 1) for q in (mir(S_F, p), mir(S_B, p), art(S_S, p))); y = c
        s.set(c, cell((f, 0, 1-c+0), h=16)); s.set(4+c, cell((b, 0, 1), h=16)); r = cell((d, 0, 1-c), h=16); s.set(2+c, r); s.set(6+c, flip(r))
    chunks(s, 64, [("fffcf0", "f0e4c8", "c4a8a0"), ("d4acc0", "a87c9c", "745078"), ("fffcf0", "f0e4c8", "c4a8a0"), ("ffd0ff", "d06aff", "8c3cc0")])
    return s.save()

# ---- DAU SAT: mu tho lan, mat trong cua kinh (xam nhat vi code to mau)
MH = dict(M="a8aec4", R="e8ecf8", C="3c4470", E="8cf4ff", O="e0a050", P="8088a8", W="ffffff")
MHS = {"a8aec4": ("dce0f0", "747a9c"), "e0a050": ("ffd488", "a8683c")}
M_F = """
.....KKK
...KKMMM
..KMMMMM
..KMRMMM
.KMMMKKK
.KMMKCCC
.KMRKCEW
.KMMKCEE
.KMMKCCC
.KMMMKKK
..KMMMMM
..KKMRMM
...KKKKK"""
M_B = """
.....KKK
...KKMMM
..KMMMMM
..KMRMMM
.KMMMMKK
.KMMMKPP
.KMRMKPP
.KMMMKPP
.KMMMMKK
.KMMMMMM
..KMMMMM
..KKMRMM
...KKKKK"""
M_S = """
.....KKKKKK.....
...KKMMMMMMKK...
..KMMMMMMMMMMK..
..KMRMMMMMKKKK..
.KKKKMMMMKCCCCK.
.KPPKMMMMKCEWCK.
.KPPKMRMMKCEECK.
.KPPKMMMMKCCCCK.
.KKKKMMMMMKKKK..
.KMMMMMMMMMMMK..
..KMMMRMMMMMK...
..KKMMMMMMMKK...
...KKKKKKKKK...."""
FEET = {"f": ["...KOOK..KOOK...\n...KKKK..KKKK...", "...KKKK..KOOK...\n.........KKKK...", "...KOOK..KKKK...\n...KKKK........."],
        "s": ["....KOOKKOOK....\n....KKKKKKKK....", "..KOOK...KOOK...\n..KKKK....KKK...", ".....KOOOOK.....\n.....KKKKKK....."]}
def metal():
    s = Sheet("Metal Head", 16, 16)
    for i in range(4):
        k = (0, 1, 0, 2)[i]; dy = 1 if i % 2 == 0 else 0
        for r, top in ((0, mir(M_F, MH)), (2, mir(M_B, MH))): s.set(r*4+i, shade(cell((art(FEET["f"][k], MH), 0, 13+0+(1 if dy else 0)), (top, 0, dy), h=16) if dy else cell((art(FEET["f"][k], MH), 0, 14), (top, 0, 1), h=16), MHS, 1))
        q = shade(cell((art(FEET["s"][k], MH), 0, 14), (art(M_S, MH), 0, dy+0 if False else 1), h=16), MHS, 1); s.set(4+i, q); s.set(12+i, flip(q))
    chunks(s, 64, [("dce0f0", "a8aec4", "747a9c"), ("ffd488", "e0a050", "a8683c"), ("ffffff", "8cf4ff", "3c9cc0"), ("dce0f0", "a8aec4", "747a9c")])
    return s.save()

if __name__ == "__main__":
    bat_variant("Frost Bat", dict(P="5a84d0", L="98c8f8", C="e4f8ff", Y="ffe27a", W="d8ecff", w="88a8e0", F="ffffff"), ice)
    bat_variant("Lava Bat", dict(P="8c3048", L="c85058", C="ffc890", Y="fff0a0", W="ff8a3c", w="c04038", F="ffffff"), fire)
    bat_variant("Iridium Bat", dict(P="7038b0", L="a86ce8", C="f0b4ff", Y="8cf4f0", W="d868d8", w="8c3ca0", F="ffffff"), crown)
    b1.bug("Armored Bug", BUG_A); crab_variant("Lava Crab", ROCK_L, LAVA); crab_variant("Iridium Crab", ROCK_I, IRI)
    fly(); grub(); ghost("Ghost", GH, GHS); ghost("Carbon Ghost", CG, CGS); skull(); metal()
