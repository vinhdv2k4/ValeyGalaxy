"""Ham dung chung cho sheet quai: ve bang ban do pixel, alpha chi 0 hoac 255."""
from pathlib import Path
from PIL import Image
import numpy as np
ART = Path(__file__).resolve().parents[2]
_GAME = next(p for p in (ART.parent, ART.parents[1]/"ValeyGalaxy-menu") if (p/"Assets/Resources/Monsters/Sheets").exists())
REF = _GAME / "Assets/Content/Characters/Monsters"
INK = "2a1c4a"

def rgba(h): return tuple(int(h[i:i+2], 16) for i in (0, 2, 4)) + (255,)

def art(text, pal, w=16):
    """Chuoi nhieu dong -> anh; '.' trong suot, 'K' vien."""
    rows = [r for r in text.strip("\n").split("\n")]
    im = Image.new("RGBA", (w, len(rows)))
    for y, r in enumerate(rows):
        assert len(r) == w, (len(r), r)
        for x, c in enumerate(r):
            if c != ".": im.putpixel((x, y), rgba(INK if c == "K" and "K" not in pal else pal[c]))
    return im

def cell(*layers, h=24, w=16):
    """layers: (anh, x, y). Bao loi neu hinh tran khoi o."""
    im = Image.new("RGBA", (w, h))
    for s, x, y in layers:
        b = s.getbbox()
        if b is None: continue
        assert x+b[0] >= 0 and y+b[1] >= 0 and x+b[2] <= w and y+b[3] <= h, ("tran o", x, y, b)
        c = s.crop(b); im.alpha_composite(c, (x+b[0], y+b[1]))
    return im

def flip(im): return im.transpose(Image.FLIP_LEFT_RIGHT)

def outline(im, colour=INK):
    a = np.array(im); m = a[..., 3] > 0; p = np.pad(m, 1)
    n = p[:-2, 1:-1] | p[2:, 1:-1] | p[1:-1, :-2] | p[1:-1, 2:]
    a[n & ~m] = rgba(colour); return Image.fromarray(a)

class Sheet:
    def __init__(self, name, w=16, h=24):
        self.name, self.w, self.h = name, w, h
        self.size = Image.open(REF/f"{name}.png").size
        self.im = Image.new("RGBA", self.size); self.cols = self.size[0]//w
    def set(self, i, im): self.im.paste(im, (i % self.cols*self.w, i//self.cols*self.h))
    def at(self, im, x, y): self.im.paste(im, (x, y))
    def frame(self, i):
        x, y = i % self.cols*self.w, i//self.cols*self.h
        return self.im.crop((x, y, x+self.w, y+self.h))
    def save(self):
        a = np.array(self.im); assert set(np.unique(a[..., 3])) <= {0, 255}
        assert self.im.size == self.size
        self.im.save(ART/f"sheets/monsters/{self.name}.png"); return self

def mir(text, pal, n=8):
    """Ve nua trai, tu lat sang phai (cho hinh nhin thang)."""
    rows = text.strip("\n").split("\n")
    for r in rows: assert len(r) == n, (len(r), r)
    return art("\n".join(r+r[::-1] for r in rows), pal, n*2)

def shade(im, tones, wide=2):
    """Danh khoi tu dong, sang tu tren trai. tones: {goc: (sang, toi)}."""
    a = np.array(im); h, w = a.shape[:2]; o = a.copy(); ink = rgba(INK)
    edge = lambda x, y: not (0 <= x < w and 0 <= y < h) or a[y, x, 3] == 0 or tuple(a[y, x]) == ink
    for y in range(h):
        for x in range(w):
            for base, (lo, dk) in tones.items():
                if tuple(a[y, x]) == rgba(base):
                    if edge(x, y+1) or any(edge(x+k, y) for k in range(1, wide+1)): o[y, x] = rgba(dk)
                    elif edge(x, y-1) or edge(x-1, y): o[y, x] = rgba(lo)
    return Image.fromarray(o)

def chunks(s, y, cols):
    """4 manh vo 8x8 o o cuoi sheet."""
    maps = (".KKKK...\nKlBBBK..\nKBBBdK..\n.KKKK...", "..KKK...\n.KlBdK..\n.KBdK...\n..KK....", ".KKK....\nKlBBK...\nKBBdK...\nKBdK....\n.KK.....", "..KKKK..\n.KlBBdK.\n..KBBdK.\n...KKK..")
    for i, (l, b, d) in enumerate(cols): s.at(art(maps[i], dict(l=l, B=b, d=d), 8), i % 2*8, y+i//2*8)

def stack(*parts):
    """Ghep (anh, x, y) tren khung lon de xep than + chan."""
    return parts
