"""Dung hang nut va nut Quay lai tu sheet da cai, theo dung toa do trong StartupTitleParts.cs (1920x1080)."""
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import numpy as np
game, art = Path(sys.argv[1]), Path(__file__).resolve().parents[1]
s = Image.open(game/"Assets/Resources/Startup/TitleButtons.png").convert("RGBA")
W, H, N = 1920, 1080, 3
font = ImageFont.truetype("C:/Windows/Fonts/arialbd.ttf", 26)
out = Image.new("RGBA", (W, 640), (90, 150, 210, 255))
def row(y0, lit=None, grey=()):
    for place, col in enumerate((0, 1, 3)):
        k = 3.25 if place == lit else 3
        im = s.crop((col*74, 245 if place == lit else 187, col*74+74, (245 if place == lit else 187)+58))
        im = im.resize((round(74*k), round(58*k)), Image.NEAREST)
        if place in grey:
            a = np.array(im).astype(float); a[..., :3] *= .66; im = Image.fromarray(a.astype("uint8"))
        cx = W/2 + 246*place - (246*N-24)/2 + 111
        out.alpha_composite(im, (round(cx-im.width/2), round(y0+87-im.height/2)))
        if y0 == 20: print("sign", place, "x", cx-111, "..", cx+111)
row(20, lit=0); row(220, grey=(1,))
for i, lit in enumerate((False, True)):
    x, y = 700+i*280, 450
    y0 = 279 if lit else 252
    b = s.crop((296, y0, 362, y0+27)).resize((198, 81), Image.NEAREST)
    d = ImageDraw.Draw(b)
    d.rectangle((15, 18, 15+147-1, 18+21-1), fill=(72,76,164) if lit else (38,40,108))
    d.rectangle((15, 39, 15+147-1, 39+24-1), fill=(100,100,188) if lit else (52,56,136))
    w = d.textlength("Quay lại", font=font)
    d.text((88.5-w/2, 27), "Quay lại", font=font, fill=(255,255,255) if lit else (255,236,180))
    out.alpha_composite(b, (x, y))
out.crop((500, 0, 1420, 560)).save(art/"compare/check_menu_layout.png")
