"""Back up a game image with its .meta outside Assets, then replace only the image.
    python install_sheet.py new.png Assets/path/Image.png backup_dir
Run only after the user has approved the image. An existing backup is never overwritten."""
import filecmp, os, shutil, sys
from PIL import Image


def main(new, dst, backup):
    if Image.open(new).size != Image.open(dst).size:
        sys.exit('FAIL: size differs, nothing changed')
    if 'Assets' in os.path.abspath(backup).replace('\\', '/').split('/'):
        sys.exit('FAIL: backup folder must be outside Assets, nothing changed')
    parts = os.path.abspath(dst).replace('\\', '/').split('/')
    rel = parts[parts.index('Assets') + 1:] if 'Assets' in parts else parts[-1:]
    kept = os.path.join(backup, *rel)
    os.makedirs(os.path.dirname(kept), exist_ok=True)
    for ext in ('', '.meta'):
        if os.path.exists(dst + ext) and not os.path.exists(kept + ext):
            shutil.copy2(dst + ext, kept + ext)
            if not filecmp.cmp(dst + ext, kept + ext, shallow=False):
                sys.exit('FAIL: backup does not match, nothing changed')
    meta = open(dst + '.meta', 'rb').read() if os.path.exists(dst + '.meta') else None
    shutil.copyfile(new, dst)
    if meta is not None and open(dst + '.meta', 'rb').read() != meta:
        sys.exit('FAIL: .meta changed')
    print('replaced', dst, '| original kept at', kept)


if __name__ == '__main__':
    if len(sys.argv) != 4:
        sys.exit(__doc__)
    main(*sys.argv[1:])
