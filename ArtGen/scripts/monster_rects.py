"""Khung sprite that ma prefab quai dang dung (doc .meta va prefab). Chay trong thu muc Assets."""
import re, glob, os
from PIL import Image
for p in sorted(glob.glob("Resources/Monsters/*.prefab")):
    s=open(p,encoding="utf8").read(); b=s[s.index("animationFrames:"):s.index("startingHealth")]
    refs=re.findall(r"fileID: (-?\d+), guid: (\w+)",b)
    m=[f for f in glob.glob("Content/Characters/Monsters/*.png.meta") if refs[0][1] in open(f,encoding="utf8").read(200)][0]
    t=open(m,encoding="utf8").read(); W,H=Image.open(m[:-5]).size
    spr={}
    for blk in re.split(r"\n    - serializedVersion: 2\n      name: ",t)[1:]:
        g=lambda k: re.search(k+r": (-?[\d.]+)",blk)
        name=blk.split("\n")[0]; x,y,w,h=[int(float(g(r"\b"+k)[1])) for k in ("x","y","width","height")]
        iid=re.search(r"internalID: (-?\d+)",blk)[1]; pv=re.search(r"pivot: (\{.*?\})",blk)[1]
        spr[iid]=(name,x,H-y-h,w,h,pv)
    ids=dict(re.findall(r"^      ([^:\n]+): (-?\d+)$",t,re.M)); inv={v:k for k,v in ids.items()}
    print(os.path.basename(p),(W,H),"sprites",len(spr))
    print("   ",[spr.get(i) or ("MISSING",inv.get(i)) for i,_ in refs])
