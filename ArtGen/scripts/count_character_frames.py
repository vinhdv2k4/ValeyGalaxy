"""Dem frame co hinh trong tung sheet nhan vat game dang dung. Chay trong thu muc Assets."""
import re, subprocess
from PIL import Image
import numpy as np
def cells(f, w, h):
    a = np.array(Image.open(f).convert("RGBA"))[..., 3] > 0
    return [i for i in range((a.shape[1]//w)*(a.shape[0]//h))
            if a[i//(a.shape[1]//w)*h:i//(a.shape[1]//w)*h+h, i%(a.shape[1]//w)*w:i%(a.shape[1]//w)*w+w].any()]
C = "Content/Characters/"
npcs = "Abigail Alex Caroline Clint Demetrius Elliott Emily Evelyn George Gus Haley Harvey Jas Jodi Kent Leah Lewis Linus Marnie Maru Pam Penny Pierre Robin Sam Sandy Sebastian Shane Vincent Willy Wizard Marlon Gunther Bouncer Maru_Hospital Shane_JojaMart Sam_JojaMart".split()
print("NPC frames / portraits")
for n in npcs:
    c = cells(C+n+".png", 16, 32)
    try: p = len(cells("Content/Portraits/"+n+".png", 64, 64))
    except FileNotFoundError: p = 0
    print(f"{n}: {len(c)} (walk {len([i for i in c if i<16])}, extra {len([i for i in c if i>=16])}) portrait {p}", end="; ")
print("\nANIMALS")
for n in ["White Chicken","BabyWhite Chicken","Duck","Rabbit","Dinosaur","White Cow","BabyWhite Cow","Goat","Sheep","ShearedSheep","Pig","Ostrich","cat","cat3","dog","dog3","horse"]:
    f=f"Content/Animals/{n}.png"; w=Image.open(f).width; s=16 if w==64 else 32
    print(n, s, len(cells(f,s,s)), end="; ")
print("\nMONSTERS")
sz={"Bat":(16,16),"Bug":(16,16),"Fly":(24,24),"Grub":(16,24),"Dust Spirit":(16,24),"Ghost":(16,24),"Green Slime":(16,24),"Big Slime":(32,32),"Lava Crab":(16,24),"Rock Crab":(16,24),"Metal Head":(16,16),"Stone Golem":(16,24),"Shadow Brute":(16,32),"Shadow Shaman":(16,24),"Skeleton":(16,32),"Squid Kid":(16,16),"Duggy":(16,24),"Mummy":(16,32),"Pepper Rex":(32,32),"Serpent":(32,32),"Haunted Skull":(16,16)}
for n,(w,h) in sz.items(): print(n, f"{w}x{h}", len(cells(C+"Monsters/"+n+".png",w,h)), end="; ")
print("\nBASE", len(cells(C+"Farmer/farmer_base.png",16,32)), "JUNIMO", len(cells(C+"Junimo.png",16,16)))
g={}
for f in subprocess.run(["git","ls-files","-z","*.png.meta"],capture_output=True).stdout.decode().split("\0"):
    if f: g[re.search(r"guid: (\w+)",open(f,encoding="utf8").read(400))[1]]=f[:-9]
s=open("Resources/Cutscenes/MilestoneSprites.asset",encoding="utf8").read()
print("MILESTONE", sorted({g[x].replace("Content/","") for x in re.findall(r"guid: (\w+)",s) if x in g}))
