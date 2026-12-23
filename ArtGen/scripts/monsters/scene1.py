"""GIF 5 quai chay dung nhip code + anh so sanh cu | moi."""
from mon import *
from PIL import ImageDraw, ImageFont
import random
F = ImageFont.truetype("C:/Windows/Fonts/arialbd.ttf", 18)
def load(n, w, h, ref=False):
    im = Image.open((REF if ref else ART/"sheets/monsters")/f"{n}.png").convert("RGBA"); c = im.width//w
    return [im.crop((i % c*w, i//c*h, i % c*w+w, i//c*h+h)) for i in range(c*(im.height//h))]
def tint(im, col): a = np.array(im).astype(float); a[..., :3] *= np.array(col)/255; return Image.fromarray(a.astype("uint8"))
def ground(w, h):
    r = random.Random(4); im = Image.new("RGBA", (w, h), rgba("6a5a78")); d = ImageDraw.Draw(im)
    for y in range(0, h, 16):
        for x in range(0, w, 16):
            if (x//16+y//16) % 2: d.rectangle((x, y, x+15, y+15), fill=rgba("665674"))
    for _ in range(w*h//130):
        x, y = r.randrange(w), r.randrange(h); d.line((x, y, x+r.randrange(1, 4), y), fill=rgba(r.choice(("5a4c68", "766686"))))
    return im
def main():
    S, BA, BU, DU, CR = load("Green Slime", 16, 24), load("Bat", 16, 24), load("Bug", 16, 16), load("Dust Spirit", 16, 24), load("Rock Crab", 16, 24)
    W, H, STEP, N = 240, 132, 40, 120
    bg = ground(W, H); out = []
    def put(im, s, x, y): im.alpha_composite(s, (round(x), round(y)))
    def slime(im, x, y, ms, col, jump=False):
        if jump and ms % 2400 >= 1600: k = 16+(ms % 2400-1600)//200; fr = 0; f = 23
        else: fr = ms//175 % 4; k = fr; f = 27 if jump else 22
        put(im, tint(S[k], col), x, y); put(im, S[f], x, y-(0 if fr % 3 == 0 else 1))
    for i in range(N):
        ms = i*STEP; im = bg.copy(); u = i/N
        slime(im, 12, 14, ms, (110, 235, 90)); slime(im, 12, 48, ms, (90, 200, 250), True); slime(im, 12, 82, ms, (255, 105, 85))
        put(im, BA[4], 46, 10)
        for y, dx in ((44, 0), (82, 9)): put(im, BA[(ms//80+dx) % 4], 46+3*math.sin(u*2*math.pi+dx) if False else 46, y)
        for k, row in enumerate((0, 4, 8, 12)): put(im, BU[row+i % 4], 82+(k % 2)*24, 22+(k//2)*36)
        for k in range(3): put(im, DU[(ms//175+k) % 4], 136, 10+k*36)
        put(im, CR[0], 164, 10)
        for k, row in enumerate((0, 4, 8, 12)): put(im, CR[row+1+ms//175 % 3], 164+((k+1) % 3)*24, 10+((k+1)//3)*36)
        put(im, CR[16+ms//175 % 4], 212, 46)
        put(im, CR[[0, 0, 0, 1, 2, 3, 1, 2, 3][ms//175 % 9]], 188, 82)
        out.append(im.convert("RGB").resize((W*4, H*4), 0))
    pal = out[0].quantize(128, dither=0); out = [f.quantize(palette=pal, dither=0) for f in out]
    out[0].save(ART/"compare/monsters_1.gif", save_all=True, append_images=out[1:], duration=STEP, loop=0)
    # so sanh
    rows = [("Slime", "Green Slime", 16, 24, (0, 1, 2, 17, 18)), ("Dơi", "Bat", 16, 24, (0, 1, 2, 4)), ("Bọ", "Bug", 16, 16, (0, 4, 8, 12)), ("Bụi than", "Dust Spirit", 16, 24, (0, 1, 2, 3)), ("Cua đá", "Rock Crab", 16, 24, (0, 1, 5, 9, 16))]
    k = 5; o = Image.new("RGB", (1010, 40+len(rows)*130), (90, 84, 112)); d = ImageDraw.Draw(o)
    d.text((120, 10), "Cũ", font=F, fill="white"); d.text((570, 10), "Mới", font=F, fill="white")
    for r, (lab, n, w, h, idx) in enumerate(rows):
        y = 40+r*130; d.text((8, y+50), lab, font=F, fill="white")
        for x0, ref in ((110, True), (560, False)):
            fr = load(n, w, h, ref)
            for q, i in enumerate(idx):
                c = fr[i]
                if n == "Green Slime":
                    c = tint(c, (110, 235, 90)); g = load(n, w, h, ref)[22 if i < 4 else 23]; c.alpha_composite(g, (0, 0), (0, 0) if i % 3 == 0 or i > 4 else (0, 1))
                c = c.resize((w*k, h*k), 0); o.paste(c, (x0+q*88, y+(120-h*k)), c)
    o.save(ART/"compare/monsters_1_cu_moi.png")

if __name__ == "__main__": main()
