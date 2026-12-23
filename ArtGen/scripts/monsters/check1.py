from mon import *
for n, h in (("Green Slime", 24), ("Bat", 24), ("Bug", 16), ("Dust Spirit", 24), ("Rock Crab", 24)):
    a, b = (Image.open(p/f"{n}.png").convert("RGBA") for p in (REF, ART/"sheets/monsters"))
    A, B = np.array(a), np.array(b); f = lambda m, i: m[i//4*h:i//4*h+h, i % 4*16:i % 4*16+16, 3] > 0
    N = a.height//h*4; blank = [i for i in range(N) if f(A, i).any() != f(B, i).any()]
    foot = [i for i in range(min(N, 20)) if f(A, i).any() and f(B, i).any() and abs(np.where(f(A, i))[0].max()-np.where(f(B, i))[0].max()) > 1]
    both = (A[..., 3] > 0) & (B[..., 3] > 0); same = (A[both] == B[both]).all(1).mean()*100
    print(n, b.size, a.size == b.size, "alpha", np.unique(B[..., 3]), "o co/khong hinh khac nhau:", blank, "chan lech >1px:", foot, f"pixel trung ban cu {same:.1f}%", "mau", len(np.unique(B[B[..., 3] > 0], axis=0)))
