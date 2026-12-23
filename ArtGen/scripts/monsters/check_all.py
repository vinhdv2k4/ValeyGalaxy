from mon import *
from ref_grid import SIZES
S = dict(SIZES, **{"Green Slime": (16, 24), "Bat": (16, 24), "Bug": (16, 16), "Dust Spirit": (16, 24), "Rock Crab": (16, 24)})
bad = 0
for n, (w, h) in S.items():
    f = ART/f"sheets/monsters/{n}.png"
    if not f.exists(): print("THIEU", n); bad += 1; continue
    A, B = (np.array(Image.open(p).convert("RGBA")) for p in (REF/f"{n}.png", f)); c = A.shape[1]//w; N = A.shape[0]//h*c
    g = lambda m, i: m[i//c*h:i//c*h+h, i % c*w:i % c*w+w]
    blank = [i for i in range(N) if (g(A, i)[..., 3] > 0).any() != (g(B, i)[..., 3] > 0).any()]
    ft = lambda m: np.where(m[..., 3] > 60)[0].max()
    foot = {i: int(ft(g(B, i))-ft(g(A, i))) for i in range(min(N, 16)) if (g(A, i)[..., 3] > 60).any() and (g(B, i)[..., 3] > 0).any() and abs(ft(g(B, i))-ft(g(A, i))) > 2}
    clip = [i for i in range(min(N, 20)) if (g(B, i)[0, :, 3] > 0).any() and not (tuple(g(B, i)[0][g(B, i)[0, :, 3] > 0][0]) in (rgba(INK), rgba("30303c")))]
    both = (A[..., 3] > 0) & (B[..., 3] > 0); same = (A[both] == B[both]).all(1).mean()*100
    ok = A.shape == B.shape and set(np.unique(B[..., 3])) <= {0, 255}; bad += not ok
    print(f"{n:15} {'OK ' if ok else 'LOI'} trung {same:.2f}% o lech {blank} chan lech>2 {foot} cham mep tren {clip}")
print("loi:", bad, "tong sheet:", len(S))
