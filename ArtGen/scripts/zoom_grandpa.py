"""Face and hands enlarged: reference | new, as they look once the patches are pasted in the room."""
import os, sys
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sheet_grandpa import ART, REF, play
r, s = Image.open(REF).convert('RGBA'), Image.open(f'{ART}/sheets/jojacorps_grandpa_only.png')
b = Image.new('RGB', (4 * 400 + 30, 2 * 474 + 10), '#6a8f5a')
for j, q in enumerate((r, s)):
    for i, a in enumerate(((100, False, False), (0, True, False), (200, True, True), (400, True, True))):
        b.paste(play(q, *a).crop((156, 56, 236, 135)).resize((400, 395), 0), (i * 410, j * 484))
b.save(f'{ART}/compare/sheet_Grandpa_face_x5.png')
