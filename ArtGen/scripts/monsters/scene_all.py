"""GIF ca dan quai: lan luot 4 huong + dong tac rieng; va bang cu | moi."""
from mon import *
from ref_grid import SIZES
from scene1 import ground, tint
from PIL import ImageDraw, ImageFont
import math
F = ImageFont.truetype("C:/Windows/Fonts/arialbd.ttf", 15); SZ = dict(SIZES, **{"Green Slime": (16, 24), "Bat": (16, 24), "Bug": (16, 16), "Dust Spirit": (16, 24), "Rock Crab": (16, 24)})
def load(n, ref=False):
    w, h = SZ[n]; im = Image.open((REF if ref else ART/"sheets/monsters")/f"{n}.png").convert("RGBA"); c = im.width//w
    return [im.crop((i % c*w, i//c*h, i % c*w+w, i//c*h+h)) for i in range(c*(im.height//h))]
VN = [("Slime", "Green Slime"), ("Slime lớn", "Big Slime"), ("Dơi", "Bat"), ("Dơi băng", "Frost Bat"), ("Dơi lửa", "Lava Bat"), ("Dơi tím", "Iridium Bat"), ("Đầu lâu", "Haunted Skull"),
      ("Bọ", "Bug"), ("Bọ giáp", "Armored Bug"), ("Ruồi", "Fly"), ("Sâu", "Grub"), ("Bụi than", "Dust Spirit"), ("Mực bay", "Squid Kid"), ("Chuột chũi", "Duggy"),
      ("Cua đá", "Rock Crab"), ("Cua lửa", "Lava Crab"), ("Cua tinh thể", "Iridium Crab"), ("Đầu sắt", "Metal Head"), ("Người đá", "Stone Golem"), ("Ma", "Ghost"), ("Ma đen", "Carbon Ghost"),
      ("Quỷ bóng tối", "Shadow Brute"), ("Thầy pháp", "Shadow Shaman"), ("Bộ xương", "Skeleton"), ("Xác ướp", "Mummy"), ("Khủng long ớt", "Pepper Rex"), ("Rắn bay", "Serpent")]
FR = {n: load(n) for _, n in VN}; STEP, N = 80, 112           # 112*80 = 8960 ms, moi huong 28 buoc = 2240 ms
def pick(n, t):
    d = t//28; k = t//2 % 4; f = FR[n]
    if n == "Green Slime":
        j = t % 28 >= 18; i = min(16+(t % 28-18)//2, 19) if j else k; c = ((110, 235, 90), (90, 200, 250), (255, 105, 85), (190, 120, 255))[d]
        im = tint(f[i], c); g = f[23 if j else 22]; o = Image.new("RGBA", (16, 24)); o.alpha_composite(im); o.alpha_composite(g.crop((0, 1, 16, 24)) if i % 3 and i < 4 else g); return o
    if n == "Big Slime": return tint(f[k], ((110, 235, 90), (64, 224, 208), (255, 80, 80), (170, 90, 240))[d])
    if "Bat" in n: return f[4] if d == 3 else f[t % 4]
    if n == "Haunted Skull": return f[d*2+(t//3 % 2)]
    if n == "Dust Spirit": return f[k]
    if n == "Serpent": return f[(t//1) % 10]
    if n == "Duggy": q = t % 28; return f[(0, 0, 1, 1, 2, 3)[q]] if q < 6 else f[4+(q-6)//3] if q < 18 else f[8] if q < 21 else f[9] if q < 24 else Image.new("RGBA", (16, 24))
    if "Crab" in n: return f[16+k] if d == 3 else (f[d*4] if t % 28 < 8 else f[d*4+1+k % 3])
    if n == "Grub" and d == 3: return f[min(16+t % 28//3, 19)]
    if n == "Stone Golem" and d == 3: return f[min(16+max(0, t % 28-6), 23)]
    if n == "Mummy" and d == 3: q = t % 28; return f[min(16+q//2, 19)] if q < 18 else f[max(16, 19-(q-18)//2)]
    if n == "Shadow Shaman" and d == 3: return f[16+k]
    if n == "Skeleton" and d == 3: return f[20+k]
    if n == "Bug" or n == "Armored Bug" or n == "Fly": return f[d*4+t % 4]
    return f[d*4+k]
if __name__ == "__main__":
    CW, CH, COL, Z = 40, 42, 7, 4; W, H = CW*COL, CH*4; bg = ground(W, H); out = []
    lab = Image.new("RGBA", (W*Z, H*Z)); ld = ImageDraw.Draw(lab)
    for i, (v, _) in enumerate(VN): x = (i % COL*CW+CW/2)*Z; ld.text((x, (i//COL*CH+CH-5)*Z), v, font=F, fill="white", anchor="mm", stroke_width=2, stroke_fill=(42, 28, 74))
    for t in range(N):
        im = bg.copy()
        for i, (_, n) in enumerate(VN): s = pick(n, t); im.alpha_composite(s, (i % COL*CW+(CW-s.width)//2, i//COL*CH+CH-9-s.height))
        im = im.resize((W*Z, H*Z), 0); im.alpha_composite(lab); out.append(im.convert("RGB"))
    st = Image.new("RGB", (W*Z, H*Z*2)); st.paste(out[3], (0, 0)); st.paste(out[95], (0, H*Z)); pal = st.quantize(256, dither=0)
    out = [f.quantize(palette=pal, dither=0) for f in out]; out[0].save(ART/"compare/monsters_all.gif", save_all=True, append_images=out[1:], duration=STEP, loop=0)
    st.save(ART/"compare/_all_preview.png")
    k = 3; o = Image.new("RGB", (1240, 30+9*110), (90, 84, 112)); d = ImageDraw.Draw(o)      # bang cu | moi
    for i, (v, n) in enumerate(VN):
        x, y = i % 3*413, 30+i//3*110; d.text((x+8, y+4), v, font=F, fill="white"); w, h = SZ[n]
        if i < 3: d.text((x+110, 6), "cũ", font=F, fill="white"); d.text((x+300, 6), "mới", font=F, fill="white")
        idx = (0, 1) if w == 32 else (0, 2, 4) if n == "Haunted Skull" else (3, 4, 6) if n == "Duggy" else (0, 2, 4) if "Bat" in n else (0, 1, 2) if n == "Dust Spirit" else (0, 1, 16) if n == "Green Slime" else (1, 5, 16) if "Crab" in n else (0, 4, 8)
        for x0, ref in ((x+10, True), (x+212, False)):
            fr = load(n, ref)
            for q, a in enumerate(idx): c = fr[a].resize((w*k, h*k), 0); o.paste(c, (x0+q*(w*k+10), y+106-h*k), c)
    o.save(ART/"compare/monsters_all_cu_moi.png")
