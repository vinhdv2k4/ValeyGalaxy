"""Check a redrawn sheet against the original and its cell map.
    python check_sheet.py new.png ref.png layout.json [--compare out.png --scale 2]
layout.json: {"cell name": [x, y, w, h], ...} with y counted from the top. Exit code 1 when a hard rule is broken."""
import argparse, json, sys
import numpy as np
from PIL import Image


def box(m):
    p = np.argwhere(m)
    return None if not len(p) else [int(v) for v in (*p.min(0)[::-1], *(p.max(0)[::-1] + 1))]


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for n in ('new', 'ref', 'layout'):
        ap.add_argument(n)
    ap.add_argument('--compare')
    ap.add_argument('--scale', type=int, default=2)
    o = ap.parse_args()
    new, ref = (Image.open(p).convert('RGBA') for p in (o.new, o.ref))
    cells = json.load(open(o.layout, encoding='utf8'))
    bad = []
    if new.size != ref.size:
        sys.exit(f'FAIL size {new.size}, expected {ref.size}')
    a, b = np.array(new), np.array(ref)
    A, B = a[..., 3] > 0, b[..., 3] > 0
    same = (np.all(a == b, 2) & (b[..., 3] == 255)).sum() / max(1, (b[..., 3] == 255).sum())
    print(f'size {new.size} ok | colours {len(np.unique(a[A][:, :3], axis=0))} | pixels identical to ref {same:.2%} | alpha values {np.unique(a[..., 3]).tolist()[:8]}')
    inside = np.zeros(A.shape, bool)
    for n, (x, y, w, h) in cells.items():
        inside[y:y + h, x:x + w] = True
        p, q = A[y:y + h, x:x + w], B[y:y + h, x:x + w]
        bp, bq = box(p), box(q)
        note = ''
        if q.any() and not p.any():
            note = 'EMPTY'
            bad.append(n)
        elif bp and bq and abs(bp[3] - bq[3]) > 1:
            note = 'bottom edge moved, check feet/anchor'
        print(f'  {n:14} overlap {(p & q).sum() / max(1, (p | q).sum()):5.0%} new {bp} ref {bq} {note}')
    out = int((A & ~inside).sum())
    print('pixels outside every cell:', out)
    if out:
        bad.append('outside')
    if o.compare:
        g = 8
        c = Image.new('RGB', (ref.width * 2 + g * 3, ref.height + g * 2), '#6a8f5a')
        c.paste(ref, (g, g), ref)
        c.paste(new, (ref.width + g * 2, g), new)
        c.resize((c.width * o.scale, c.height * o.scale), Image.NEAREST).save(o.compare)
    sys.exit(1 if bad else 0)


if __name__ == '__main__':
    main()
