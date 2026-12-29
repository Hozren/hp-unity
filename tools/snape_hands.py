"""Recolor Snape's hands in Tex1 to the new Tex0 face tone.

The reskin generator normalizes the new face to albedo (104,70,54) but leaves
Tex1 (robe, hands, shoes) untouched.  The hands are the only warm skin pixels
in Tex1 and occupy the island at x>=700, y<620.  Scale each hand pixel around
the old median (237,180,146), keeping the palm lines and highlights, with a
mild contrast boost around the new median.
"""
import argparse
import shutil
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
TEX = ROOT / "Unity" / "Assets" / "StreamingAssets" / "TexturesHD" / "HPModels" / "Skins.skProfSnapeTex1.png"
BACKUP = TEX.with_name("original-" + TEX.name)
TARGET = np.array([104.0, 70.0, 54.0])
CONTRAST = 2.0


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--texture", default=str(TEX))
    ap.add_argument("--contrast", type=float, default=CONTRAST)
    args = ap.parse_args()
    path = Path(args.texture)
    if not BACKUP.exists():
        shutil.copyfile(path, BACKUP)
    source = Image.open(BACKUP).convert("RGB")
    arr = np.asarray(source).astype(np.float32)
    r, g, b = arr[:, :, 0], arr[:, :, 1], arr[:, :, 2]
    mask = (r > 60) & (r > b * 1.03) & (r > g * 0.98) & (g >= b * 0.95)
    mask[:, :700] = False
    mask[620:, :] = False
    if mask.sum() < 50000:
        raise SystemExit(f"Hand mask too small: {int(mask.sum())} px")
    old_median = np.median(arr[mask], axis=0)
    out = arr.copy()
    rel = arr[mask] / old_median
    out[mask] = np.clip(TARGET + (rel - 1.0) * args.contrast * TARGET, 0, 255)
    Image.fromarray(out.astype(np.uint8)).save(path)
    print(f"hand pixels: {int(mask.sum())}, old median: {old_median.tolist()}, "
          f"target: {TARGET.tolist()}, contrast: {args.contrast}")


if __name__ == "__main__":
    main()
