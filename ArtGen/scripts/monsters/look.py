"""Xem sheet moi phong to 6 lan, co luoi o."""
import sys
from mon import *
from PIL import ImageDraw
def sheet_view(name, w, h, k=5, bg="5a5470"):
    s = Image.open(ART/f"sheets/monsters/{name}.png"); b = Image.new("RGBA", s.size, rgba(bg)); b.alpha_composite(s)
    b = b.resize((s.width*k, s.height*k), 0); d = ImageDraw.Draw(b)
    for x in range(0, s.width+1, w): d.line((x*k, 0, x*k, b.height), fill=(120, 112, 150, 255))
    for y in range(0, s.height+1, h): d.line((0, y*k, b.width, y*k), fill=(120, 112, 150, 255))
    return b
if __name__ == "__main__":
    out = sys.argv[1]; ims = [sheet_view(a.split(":")[0], *map(int, a.split(":")[1].split("x"))) for a in sys.argv[2:]]
    o = Image.new("RGB", (sum(i.width+12 for i in ims), max(i.height for i in ims)), (30, 26, 44)); x = 0
    for i in ims: o.paste(i.convert("RGB"), (x, 0)); x += i.width+12
    o.save(out); print(o.size)
