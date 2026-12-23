"""So 4 sheet trong Resources voi ban goc da sao luu: kich thuoc, alpha, .meta."""
import sys
from pathlib import Path
from PIL import Image
import numpy as np
game, art = Path(sys.argv[1]), Path(__file__).resolve().parents[1]
for n in ("Startup/TitleButtons", "Startup/TitleClouds", "Cutscenes/Intro", "Cutscenes/jojacorps"):
    new, old = game/"Assets/Resources"/f"{n}.png", art/"backup/Resources"/f"{n}.png"
    a, b = Image.open(new), Image.open(old)
    al = np.unique(np.array(a.convert("RGBA"))[..., 3])
    meta = Path(f"{new}.meta").read_bytes() == Path(f"{old}.meta").read_bytes()
    print(n, a.size, "size", a.size == b.size, "meta same", meta, "alpha levels", len(al), "changed", new.read_bytes() != old.read_bytes())
b = np.array(Image.open(game/"Assets/Resources/Startup/TitleButtons.png").convert("RGBA"))
for y in (252, 279):
    s = b[y:y+27, 296:362]
    print("BACK", y)
    for r in range(27): print("".join("." if p[3]==0 else {(0x26,0x28,0x6c):"n",(0x34,0x38,0x88):"m",(0x48,0x4c,0xa4):"N",(0x64,0x64,0xbc):"M"}.get(tuple(p[:3]),"#") for p in s[r]))
