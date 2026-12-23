"""Step 1: contact sheets + colour/scale stats for the UI set. Read-only on Assets."""
import glob, os, sys
from collections import Counter
from PIL import Image, ImageDraw
R=os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
UI=os.path.join(R,'..','Assets','UI','Inventory')
def native(im):
    for k in (8,4,3,2):
        if im.width%k or im.height%k: continue
        s=im.resize((im.width//k,im.height//k),0)
        if s.resize(im.size,0).tobytes()==im.tobytes(): return k
    return 1
small=[]
for f in sorted(glob.glob(UI+'/*.png')):
    im=Image.open(f).convert('RGBA'); n=os.path.basename(f)[:-4]
    px=list(im.getdata()); c=Counter(p[:3] for p in px if p[3]); semi=sum(0<p[3]<255 for p in px)
    print(f"{n:28}{im.width}x{im.height} px-scale={native(im)} colours={len(c)} semi={semi} opaque={sum(c.values())*100//len(px)}% top="+' '.join('#%02x%02x%02x'%k for k,_ in c.most_common(6)))
    if max(im.size)<=130: small.append((n,im))
W=8; C=170; H=190
sh=Image.new('RGB',(W*C,(len(small)+W-1)//W*H),'#6a8f5a'); d=ImageDraw.Draw(sh)
for i,(n,im) in enumerate(small):
    k=max(1,min(160//im.width,160//im.height)); b=im.resize((im.width*k,im.height*k),0)
    x,y=i%W*C,i//W*H; sh.paste(b,(x+5,y+5),b); d.text((x+4,y+H-20),f"{n} {im.width}x{im.height}",fill='white')
sh.save(os.path.join(R,'compare','step1_ui_small.png'))
