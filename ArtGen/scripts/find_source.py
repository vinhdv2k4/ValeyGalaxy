"""Step 1: is each UI image a pixel-exact crop of a Content sheet? Read-only."""
import glob, os
from PIL import Image
R=os.path.dirname(os.path.dirname(os.path.abspath(__file__))); A=os.path.join(R,'..','Assets')
def clean(im):
    im=im.convert('RGBA'); return bytes(b for p in im.getdata() for b in (p if p[3] else (0,0,0,0)))
S={}
for p in ['TileSheets/tools','TileSheets/weapons','Maps/springobjects','LooseSprites/Cursors','LooseSprites/Cursors2','Maps/MenuTiles','LooseSprites/daybg','LooseSprites/JunimoNote']:
    f=f'{A}/Content/{p}.png'
    if os.path.exists(f):
        im=Image.open(f); S[p]=(im.width,im.height,clean(im))
    else: print('missing',p)
def find(im):
    w,h=im.size; b=clean(im); rows=[b[i*w*4:(i+1)*w*4] for i in range(h)]
    a=max(range(h),key=lambda r:len(set(rows[r])))
    for n,(W,H,d) in S.items():
        i=d.find(rows[a])
        while i>=0:
            if i%4==0:
                x,y=i//4%W,i//4//W-a
                if x+w<=W and 0<=y and y+h<=H and all(d[((y+r)*W+x)*4:((y+r)*W+x+w)*4]==rows[r] for r in range(h)): return f'{n} @({x},{y})'
            i=d.find(rows[a],i+1)
for f in sorted(glob.glob(A+'/UI/Inventory/*.png')):
    im=Image.open(f).convert('RGBA'); r=None
    for k in (1,2,4):
        if im.width%k==0 and im.height%k==0 and im.width//k>=4:
            s=im.resize((im.width//k,im.height//k),0)
            if k>1 and s.resize(im.size,0).tobytes()!=im.tobytes(): continue
            r=find(s)
            if r: r+=f' x{k}'; break
    print(f'{os.path.basename(f):36}{r or "no exact match"}')
