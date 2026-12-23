"""Contact sheet of the motion plus size / frame-count / flicker checks."""
import glob, os
import numpy as np
from PIL import Image
O=os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))),'intro_v2')
sh=Image.new('RGB',(6*320,5*180))
for s in range(1,6):
    fs=sorted(glob.glob(f'{O}/frames/scene{s}/*.png')); n=len(fs)
    F=[np.array(Image.open(f)) for f in fs]
    assert all(f.shape==(270,480,3) for f in F)
    dif=[np.mean(np.any(F[i]!=F[i-1],axis=2))*100 for i in range(9,n-7)]
    g=Image.open(f'{O}/scene{s}.gif')
    print(f'scene{s}: {n} frames, gif {g.n_frames} {g.size}, colours<= {max(len(np.unique(f.reshape(-1,3),axis=0)) for f in F[::8])}, changed px/frame median {np.median(dif):.1f}% max {max(dif):.1f}% at frame {9+int(np.argmax(dif))}')
    for i in range(6): sh.paste(Image.fromarray(F[round((n-1)*(.06+.94*i/5.3)) if i<5 else n-7 if s<5 else n-1]).resize((320,180),0),(i*320,(s-1)*180))
sh.save(O+'/contact_sheet.png')
