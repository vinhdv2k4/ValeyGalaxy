"""Xem sheet goc co luoi va so o (chi de hoc bo cuc, khong chep hinh)."""
import sys
from mon import *
from PIL import ImageDraw
RES = REF.parents[2]/"Resources/Monsters/Sheets"
SIZES = {"Fly":(16,24),"Grub":(16,24),"Ghost":(16,24),"Carbon Ghost":(16,24),"Metal Head":(16,16),"Stone Golem":(16,24),"Shadow Brute":(16,32),"Shadow Shaman":(16,24),"Skeleton":(16,32),"Squid Kid":(16,16),"Duggy":(16,24),"Mummy":(16,32),"Pepper Rex":(32,32),"Serpent":(32,32),"Big Slime":(32,32),"Haunted Skull":(16,16),"Frost Bat":(16,24),"Lava Bat":(16,24),"Iridium Bat":(16,24),"Armored Bug":(16,16),"Lava Crab":(16,24),"Iridium Crab":(16,24),"Fireball":(16,16)}
if __name__ == "__main__":
    k = 4; ims = []
    for n in sys.argv[2:]:
        w, h = SIZES[n]; s = Image.open(REF/f"{n}.png").convert("RGBA"); b = Image.new("RGBA", s.size, (120, 112, 130, 255)); b.alpha_composite(s)
        b = b.resize((s.width*k, s.height*k), 0); d = ImageDraw.Draw(b)
        for x in range(0, s.width+1, w): d.line((x*k, 0, x*k, b.height), fill="yellow")
        for y in range(0, s.height+1, h): d.line((0, y*k, b.width, y*k), fill="yellow"); d.text((2, y*k), str(y//h*(s.width//w)), fill="white")
        ims.append(b)
    o = Image.new("RGB", (sum(i.width+10 for i in ims), max(i.height for i in ims)), (30, 30, 30)); x = 0
    for i in ims: o.paste(i.convert("RGB"), (x, 0)); x += i.width+10
    o.save(sys.argv[1]); print(o.size)
