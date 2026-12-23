from mon import *
from batch2 import FEET

def down(im, dy, base):
    """Ha than xuong dy px, phan duoi mat dat (hang base) bi khuat."""
    o = Image.new("RGBA", im.size); o.paste(im.crop((0, 0, im.width, im.height-dy)), (0, dy)); 
    a = np.array(o); a[base+1:] = 0; return Image.fromarray(a)
def walker(s, tops, legs, tones, y, wide=2, over=None):
    """tops: front/side/back; legs: f/s moi loai 3 the (dung, chan A, chan B). Than nhun 1px o frame dung."""
    ly = y+tops[0].height
    for i in range(4):
        k = (0, 1, 0, 2)[i]; dy = 1 if i % 2 else 0          # buoc: than nhac 1px
        for r, top, l in ((0, tops[0], "f"), (2, tops[2], "f"), (1, tops[1], "s")):
            lg = art(legs[l][k], PAL[0])
            im = shade(cell((lg, 0, s.h-lg.height), (top, 0, s.h-lg.height-top.height+(0 if dy else 0)-dy+1), h=s.h), tones, wide)
            if over: im = over(im, r, i)
            s.set(r*4+i, im)
            if r == 1: s.set(12+i, flip(im) if not over else over(flip(im), 3, i) if over is None else flip(im))
PAL = [None]

# ---- NGUOI DA: da reu xep, phu hieu lam sang tren nguc
GO = dict(S="9088a8", V="8cc85c", C="7cf0f4", c="38a0b8")
GOS = {"9088a8": ("bcb4d0", "645c80"), "8cc85c": ("b8e87c", "5a9850")}
GO_F = """
....KKKK
...KVVSS
...KSVSS
...KSSSS
...KKKKS
...KCCKS
...KKKSS
.KKKKKKK
KSVKSSSS
KSSKSSSC
KSSKSSCC
KSSKSSSC
KSSKSSSS
KSSSKSSS
KSSSKSSS
.KKKKKKK"""
GO_B = """
....KKKK
...KVVVV
...KSVVS
...KSSSS
...KSSSS
...KSSSS
...KKSSS
.KKKKKKK
KSVKVVSS
KSSKSVVS
KSSKSSSS
KSSKSSSS
KSSKSSSS
KSSSKSSS
KSSSKSSS
.KKKKKKK"""
GO_S = """
....KKKKKK......
...KVVVSSSK.....
...KSVSSSSSK....
...KSSSSSSSK....
...KSSSSKKKK....
...KSSSSKCCK....
...KKSSSKKKK....
....KKKKKKKK....
...KVSSSSSSK....
...KSSKKKKSK....
...KSKSSSSKK....
...KSKSSSSKK....
...KSKSVSSKK....
...KKSSSSSSK....
....KSSSSSSK....
....KKKKKKKK...."""
GO_L = dict(f=["...KSSK..KSSK...\n...KSSK..KSSK...\n..KSSSK..KSSSK..\n..KKKKK..KKKKK..", "...KSSK..KSSK...\n..KSSSK..KSSK...\n..KKKKK..KSSSK..\n.........KKKKK..", "...KSSK..KSSK...\n...KSSK..KSSSK..\n..KSSSK..KKKKK..\n..KKKKK........."],
            s=["....KSSKSSK.....\n....KSSKSSK.....\n....KSSSKSSK....\n....KKKKKKKK....", "...KSSKKSSK.....\n..KSSK..KSSK....\n..KSSSK.KSSSK...\n..KKKKK.KKKKK...", ".....KSSSK......\n.....KSSSK......\n.....KSSSSK.....\n.....KKKKKK....."])
PILE = """
.....KKKKK......
...KKSSSSSKK....
..KSVVSSKSSSK...
..KSSVSKSSSSSK..
.KKKSSSKSSSSSK..
KSSSKKKKKSSSKKK.
KSVVSSKSSKKKSSSK
KSSVSSKSSSSKSSSK
KSSSSKKSSSSKSVSK
.KKKKKKKKKKKKKK."""
def golem():
    s = Sheet("Stone Golem"); PAL[0] = GO
    walker(s, (mir(GO_F, GO), art(GO_S, GO), mir(GO_B, GO)), GO_L, GOS, 0, 1)
    stand, pile = s.frame(0), cell((shade(art(PILE, GO), GOS, 1), 0, 14)); ps = np.array(pile)
    s.set(16, pile)
    lit = pile.copy()
    for x in (5, 6, 9, 10): lit.putpixel((x, 18), rgba(GO["C"]))
    s.set(17, lit)
    for i, (dy, cut) in enumerate(((11, 17), (8, 18), (6, 19), (4, 20), (2, 21))):
        c = down(stand, dy, 23); a = ps.copy(); a[:cut] = 0; c.alpha_composite(Image.fromarray(a)); s.set(18+i, c)
    s.set(23, stand); chunks(s, 144, [("bcb4d0", "9088a8", "645c80"), ("b8e87c", "8cc85c", "5a9850"), ("ffffff", "7cf0f4", "38a0b8"), ("bcb4d0", "9088a8", "645c80")])
    return s.save()

# ---- QUY BONG TOI: vai to, sung cong, khan rach, mat hong
SB = dict(B="4c4488", H="d8c8e8", M="ff6ab0", T="ffffff", C="a83c78", c="742858", F="6c60b0")
SBS = {"4c4488": ("6c64b0", "342c64"), "d8c8e8": ("ffffff", "a090c0"), "a83c78": ("d05c98", "742858"), "6c60b0": ("9088d0", "4c4488")}
SB_F = """
..KK....
.KHK....
.KHHKKKK
..KKBBBB
..KBBBBB
..KBKKBB
..KBMMKB
..KBBMBB
..KBBBBB
..KKKTKT
.KKBKKKK
KBBBKBBB
KBBBBBBB
KBBKBBBB
KBKKBBBB
KBKKBBBB
KBBKCCCC
KBBKCCCC
KFFKKCCC
KFFFKCCC
KFFFKCCC
.KKKKCKC
....KK.K"""
SB_B = """
..KK....
.KHK....
.KHHKKKK
..KKBBBB
..KBBBBB
..KBBBBB
..KBBBBB
..KBBBBB
..KBBBBB
..KKBBBB
.KKBKKKK
KBBBCCCC
KBBCCCCC
KBBKCCCC
KBKKCCCC
KBKKCCCC
KBBKCCCC
KBBKCCCC
KFFKCCCC
KFFFKCCC
KFFFKCCC
.KKKKCKC
....KK.K"""
SB_S = """
....KK..........
...KHK..........
...KHHKKKKK.....
....KKBBBBBK....
...KBBBBBBBBK...
...KBBBBBBKKK...
...KBBBBBKMMK...
...KBBBBBBMBK...
...KBBBBBBBBK...
...KKBBBBKTKT...
...KKKBBBBKK....
..KCBBBBBBBK....
..KCBBKKKKBBK...
.KCCKBBBBKBBK...
.KCCKBBBBKBBK...
.KCCKBBBKBBBK...
.KCCCKBBKBBKK...
.KCCCKBBKCCCK...
..KCCKFFFKCCK...
..KCCKFFFKCCK...
..KCCKKKKKCCK...
...KCKCCKCKK....
....K.KK.K......"""
SB_L = dict(f=["...KBBK..KBBK...\n...KBBK..KBBK...\n..KFFFK..KFFFK..\n..KKKKK..KKKKK..", "...KBBK..KBBK...\n..KFFFK..KBBK...\n..KKKKK..KFFFK..\n.........KKKKK..", "...KBBK..KBBK...\n...KBBK..KFFFK..\n..KFFFK..KKKKK..\n..KKKKK........."],
            s=["....KBBKBBK.....\n....KBBKBBK.....\n....KFFFKFFK....\n....KKKKKKKK....", "...KBBKKBBK.....\n..KBBK..KBBK....\n..KFFFK.KFFFK...\n..KKKKK.KKKKK...", ".....KBBBK......\n.....KBBBK......\n.....KFFFFK.....\n.....KKKKKK....."])
def brute():
    s = Sheet("Shadow Brute", 16, 32); PAL[0] = SB
    walker(s, (mir(SB_F, SB), art(SB_S, SB), mir(SB_B, SB)), SB_L, SBS, 0, 1)
    for i in range(16):                                  # 16-31: gong minh, mat ruc sang
        a = np.array(s.frame((i//4)*4 if i//4 < 4 else 0)); m = (a == rgba(SB["M"])).all(-1); a[m] = rgba("ffe27a" if i % 2 else "ffb0d8")
        s.set(16+i, Image.fromarray(a) if i % 4 in (0, 3) else down(Image.fromarray(a), 1, 31))
    return s.save()

# ---- THAY PHAP: mat na cu trang khuyet, ao choang la, truong ngoc
SH = dict(W="f4e8d0", Y="ffc84a", O="f0884c", F="5cb8a0", R="5c3c98", r="ffd25a", H="4c4488", P="a86c48", o="ff7ac8", w="ffffff")
SHS = {"f4e8d0": ("ffffff", "c8a8a0"), "5c3c98": ("8460c8", "40286c"), "5cb8a0": ("98e8c8", "387c78")}
SH_F = """
KK......
KFK.KKKK
KFFKWWWW
.KFWWWWW
..KWKKKW
..KKYYYK
..KKYKYK
..KKYYYK
..KWKKKO
..KWWWWO
...KKWWK
...KKKKK
..KRRRRR
..KRRRRr
.KRRKRRR
.KRRKRRr
.KHHKRRR
..KKRRRr
...KRRRR
..KRRRRR
..KrrrRR
...KKKrr"""
SH_B = """
KK......
KFK.KKKK
KFFKFFFF
.KFFFFFF
..KFFFFF
..KFFFFF
..KFFFFF
..KFFFFF
..KFFFFF
..KFFFFF
...KKFFF
...KKKKK
..KRRRRR
..KRRRRR
.KRRKRRR
.KRRKRRR
.KRRKRRR
..KKRRRR
...KRRRR
..KRRRRR
..KrrrRR
...KKKrr"""
SH_S = """
KK..............
KFKKKKKKK.......
KFFFFFWWWK......
.KFFFFWWWWK.....
..KFFFWWKKKK....
..KFFFWKYYYK....
..KFFFWKYKYKK...
..KFFFWKYYYKOK..
..KFFFWWKKKOOK..
...KFFWWWWKKK...
....KKKKKKK.....
...KRRRRRRK.....
...KRRRRRRRK....
...KRRKKKRRK....
...KRRKRRKHHK...
...KRRKRRRKHK...
...KRRRKKKKK....
...KRRRRRRRK....
...KRRRRRRRK....
..KRRRRRRRRK....
..KrrRRRrrRK....
...KKrrrKKrK...."""
SH_L = dict(f=["....KKK..KKK....\n....KKK..KKK....", "....KKK..KKK....\n.........KKK....", "....KKK..KKK....\n....KKK........."], s=["....KKK.KKK.....\n....KKK.KKK.....", "...KKK...KKK....\n...KKK...KKK....", ".....KKKK.......\n.....KKKKK......"])
STAFF = "KKK\nKoK\nKKK\n.P.\n.P.\n.P.\n.P.\n.P.\n.P.\n.P."
def shaman():
    s = Sheet("Shadow Shaman"); PAL[0] = SH
    st = Image.new("RGBA", (3, 13))
    for y, r in enumerate(("KKK", "KoK", "KKK") + (".P.",)*10):
        for x, c in enumerate(r):
            if c != ".": st.putpixel((x, y), rgba(INK if c == "K" else SH[c]))
    hot = st.copy(); hot.putpixel((1, 1), rgba("ffffff"))
    for p in ((0, 1), (2, 1), (1, 0), (1, 2)): hot.putpixel(p, rgba("ff7ac8"))
    def over(im, r, i, q=st, dy=0):
        im = im.copy(); x = {0: 13, 1: 13, 2: 0}[r]; im.alpha_composite(q, (x, 11-(i % 2)-dy)); return im
    walker(s, (mir(SH_F, SH), art(SH_S, SH), mir(SH_B, SH)), SH_L, SHS, 0, 1, over)
    for i in range(4): s.set(16+i, over(shade(cell((art(SH_L["f"][0], SH), 0, 22), (mir(SH_F, SH), 0, 0+(i % 2))), SHS, 1), 0, 0, (st, hot, hot, st)[i], (1, 3, 4, 2)[i]))
    return s.save()

# ---- BO XUONG: tho mo cu, mu den, khan do
SN = dict(B="f0e8d0", N="f0a840", L="fff8b0", V="6ce8f0", R="d84860", P="4c5c94", O="885048", d="b0a098")
SNS = {"f0e8d0": ("fffcf0", "bcacac"), "f0a840": ("ffd478", "b86c38"), "d84860": ("ff7c80", "982c50"), "4c5c94": ("7080b8", "343c6c"), "885048": ("b07860", "5c3440")}
SN_F = """
.....KKK
...KKNNN
..KNNNKL
..KNNNKL
.KKKKKKK
..KBBBBB
..KBKKBB
..KBKVKB
..KBKKBB
..KKBBBK
...KBBBB
...KBKBK
...KKKKK
..KRRRRR
.KBKRRRR
.KBKKKKK
KBK.KBBB
KBK.KKKB
KBK.KBBB
KBK..KKB
.KBK.KBB
.KBKKPPP
..KKKPPP
....KPPK"""
SN_B = """
.....KKK
...KKNNN
..KNNNNN
..KNNNNN
.KKKKKKK
..KBBBBB
..KBBBBB
..KBBBBB
..KBBBBB
..KKBBBB
...KKBBB
...KKKKK
...KKKKK
..KRRRRR
.KBKRRRR
.KBKKKRR
KBK.KBRR
KBK.KKRR
KBK.KBKR
KBK..KKB
.KBK.KBB
.KBKKPPP
..KKKPPP
....KPPK"""
SN_S = """
....KKKKK.......
..KKNNNNNKK.....
.KNNNNNNNKLK....
.KNNNNNNNKLK....
.KKKKKKKKKKKK...
..KBBBBBBBBBK...
..KBBBBBBKKBK...
..KBBBBBKVKBK...
..KBBBBBBKKBKK..
..KKBBBBBBBBBK..
...KKBBBKBKBK...
.....KBBBBBBK...
.....KKKKKKK....
..KKRRRRRRK.....
.KRRRRRRRRK.....
.KRKKBKBBK......
..K.KBKBKK......
....KKBKBBK.....
....KBKBKK......
....KKBKBK......
.....KBKK.......
....KPBPPK......
....KPKPPK......
....KPPPPK......"""
SN_L = dict(f=["....KBK..KBK....\n....KBK..KBK....\n...KOOK..KOOK...\n...KKKK..KKKK...", "....KBK..KBK....\n...KOOK..KBK....\n...KKKK..KOOK...\n.........KKKK...", "....KBK..KBK....\n....KBK..KOOK...\n...KOOK..KKKK...\n...KKKK........."],
            s=["....KBKBK.......\n....KBKBK.......\n....KOOOOK......\n....KKKKKK......", "...KBK.KBK......\n..KBK...KBK.....\n..KOOK..KOOK....\n..KKKK..KKKK....", ".....KBK........\n.....KBK........\n.....KOOK.......\n.....KKKK......."])
def skeleton():
    s = Sheet("Skeleton", 16, 32); PAL[0] = SN
    f, sd, b = mir(SN_F, SN), art(SN_S, SN), mir(SN_B, SN)
    # khan bay lech de khong doi xung cung
    walker(s, (f, sd, b), SN_L, SNS, 0, 1)
    chunks(s, 128, [("fffcf0", "f0e8d0", "bcacac"), ("ff7c80", "d84860", "982c50"), ("ffd478", "f0a840", "b86c38"), ("fffcf0", "f0e8d0", "bcacac")])
    s.set(17, Image.new("RGBA", (16, 32))); 
    s.at(shade(art("....KKKK........\n..KKNNNNKK......\n.KKKKKKKKKK.....\n..KBKVKBBK......\n..KBBKBBK.......\n...KKKKK........", SN), SNS, 1), 16, 128)
    s.at(shade(art("..........KK....\n.....KKKKKBBK...\n..KKKBBBBBBK....\n.KBBBBKKKKBK....\n..KBBK....K.....\n.KBKK...........\n..K.............", SN), SNS, 1), 32, 130)
    s.at(shade(art(".....KBK........\n.....KBK........\n.....KOOK.......\n.....KKKK.......", SN), SNS, 1), 48, 130)
    arm = shade(art("..KK\n.KBK\nKBK.\nKBK.\nKBK.", SN, 4), SNS, 1)
    for i in range(4):                                   # 20-23: vung tay nem xuong
        a = np.array(s.frame((0, 1, 0, 3)[i])); a[17:27, 0:3] = 0; im = Image.fromarray(a)
        bone = shade(art("KK.KK\nKBKBK\n.KBK.\nKBKBK\nKK.KK", SN, 5), SNS, 1)
        ax, ay = ((0, 9), (0, 9), (0, 15), (0, 17))[i]; im.alpha_composite(arm, (ax, ay+2)); 
        if i < 2: im.alpha_composite(bone, (0, ay-3-i))
        s.set(20+i, im)
    return s.save()

# ---- MUC BAY: muc lua ma phong, xuc tu ngan
SQ = dict(P="f07868", C="ffd078", E="ffffff", O="ff9c3c", Y="fff0a0", D="a83c5c")
SQS = {"f07868": ("ffb090", "b84468")}
Q_F = """
.....KKK
...KKPPP
..KPPPPP
..KPPPPP
.KPPPPPP
.KPKKPPP
.KPKEKPP
.KPKKKPP
.KCCPPPP
..KPPPPP
..KKPPPP"""
Q_B = """
.....KKK
...KKPPP
..KPPPPP
..KPPPPP
.KPPPPDP
.KPPPPPP
.KPDPPPP
.KPPPPPD
.KPPPDPP
..KPPPPP
..KKPPPP"""
Q_S = """
.....KKKKKK.....
...KKPPPPPPKK...
..KPPPPPPPPPPK..
..KPPPPPPPPPPK..
.KPPPPPPPPPPPPK.
.KPPDPPPPPKKPPK.
.KPPPPPPPPKEKPK.
.KPDPPPPPPKKKPK.
.KPPPPDPPPPCCPK.
..KPPPPPPPPPPK..
..KKPPPPPPPPKK.."""
QT = ["..KPKPPKKPPKPK..\n.KPK.KPKKPK.KPK.\n.KK..KKKKKK..KK.", "..KPKPPKKPPKPK..\n..KPKKPKKPKKPK..\n...KK.KKKK.KK...", ]
def squid():
    s = Sheet("Squid Kid", 16, 16)
    def frame(top, k, mouth, side=False):
        dy = (0, 1, 1, 0)[k]; im = shade(cell((art(QT[k % 2], SQ), 0, 11+dy), (top, 0, dy+(0)), h=16), SQS, 1); px = lambda x, y, c: im.putpixel((x, y+dy), rgba(c))
        if mouth:
            xs = (11, 12) if side else (7, 8)
            if k == 1:                                    # chop mat
                for x in ((10, 11, 12) if side else (3, 4, 5, 10, 11, 12)):
                    for y in (5, 6, 7): px(x, y, SQ["P"])
                    px(x, 6, INK)
            if k < 2: [px(x, 9, INK) for x in xs]
            if k == 2: [px(x, y, c) for x in xs for y, c in ((8, INK), (9, "ff9c3c"))]
            if k == 3:
                for x in xs: px(x, 8, INK); px(x, 9, "fff0a0"); px(x, 10, "ff9c3c")
                px(xs[0]-1, 9, INK); px(xs[1]+1, 9, INK)
        return im
    for k in range(4):
        s.set(k, frame(mir(Q_F, SQ), k, True)); s.set(8+k, frame(mir(Q_B, SQ), k, False))
        r = frame(art(Q_S, SQ), k, True, True); s.set(4+k, r); s.set(12+k, flip(r))
    base = np.array(s.frame(8))
    for k in range(6):                                     # no tung
        im = Image.new("RGBA", (16, 16)); r = (6, 6.5, 5, 6.5, 7, 7.5)[k]
        for y in range(16):
            for x in range(16):
                d = np.hypot(x-7.5, y-7.5); an = np.degrees(np.arctan2(y-7.5, x-7.5)) % 60
                if k < 2 and d <= r and not (k == 1 and abs(an-30) < 9 and d > 1.5): im.putpixel((x, y), rgba(SQ["P"] if d > 3 else SQ["O"]))
                if k == 2 and d <= r: im.putpixel((x, y), rgba("fff0a0" if d < 3 else "ff9c3c"))
                if k == 3 and 3 < d <= r: im.putpixel((x, y), rgba("ffd078" if d < 5 else "f07868"))
                if k >= 4 and abs(d-r+.8) < (1.1 if k == 4 else .7) and abs(an-30) > (12 if k == 4 else 20): im.putpixel((x, y), rgba("ffb090" if k == 4 else "b84468"))
        s.set(16+k, im if k > 1 else shade(outline(im), SQS, 1))
    return s.save()

if __name__ == "__main__":
    for f in (golem, brute, shaman, skeleton, squid): print(f().name)
