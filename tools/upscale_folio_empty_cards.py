"""Create HD overrides for the two empty wizard-card placeholder textures.

WizardCardFolio reads FEFolioPage.textureBigEmptyCard and
textureSmallEmptyCard, which resolve to hgame.WizCardMissingBigTexture
(256x256) and hgame.WizCardMissingSmallTexture (128x128).

Both are palette-masked textures: the transparent background must come from
the masked export (source-masked), not from the opaque RGBA export.  They are
flat vector-like art, so a 4x Lanczos resample with separate alpha smoothing
is cleaner than AI here: x4plus-anime adds a dark contour on this icon while
the Lanczos pass keeps the original gradients and softens the alpha edge.
The files are added to the existing UIHD pack without rebuilding the rest of it.
"""
import argparse
import csv
import hashlib
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / "tools"))
from upscale_ui_textures import bleed  # noqa: E402

ITEMS = ["WizCardMissingBigTexture", "WizCardMissingSmallTexture"]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--source", default=str(ROOT / "Verification" / "FolioHD" / "source-masked"))
    ap.add_argument("--output", default=str(ROOT / "Unity" / "Assets" / "StreamingAssets" / "UIHD" / "hgame"))
    ap.add_argument("--manifest", default=str(ROOT / "Verification" / "UiUpscale" / "ui-hd-manifest.csv"))
    args = ap.parse_args()

    source = Path(args.source)
    output = Path(args.output)
    output.mkdir(parents=True, exist_ok=True)

    prepared = {}
    for name in ITEMS:
        src = source / (name + ".png")
        im = Image.open(src).convert("RGBA")
        if im.getchannel("A").getbbox() == (0, 0, im.width, im.height):
            raise SystemExit(f"{src} is not masked (opaque); use the masked export")
        bbox = im.getchannel("A").getbbox()
        crop = im.crop(bbox)
        arr = np.asarray(crop)
        rgb = bleed(arr[:, :, :3], arr[:, :, 3])
        prepared[name] = (im, bbox, crop, rgb)

    manifest = Path(args.manifest)
    existing = []
    if manifest.exists():
        existing = list(csv.DictReader(manifest.open(encoding="utf-8-sig")))
    keep = [row for row in existing if row.get("texture") not in ITEMS]
    added = []
    for name in ITEMS:
        canvas, bbox, crop, rgb_source = prepared[name]
        rgb_ai = Image.fromarray(rgb_source, "RGB").resize(
            (crop.width * 4, crop.height * 4), Image.Resampling.LANCZOS)
        rgb_ai = rgb_ai.filter(ImageFilter.GaussianBlur(0.2))
        alpha = crop.getchannel("A").resize((crop.width * 4, crop.height * 4), Image.Resampling.LANCZOS)
        alpha = alpha.filter(ImageFilter.GaussianBlur(0.8))
        a = np.asarray(alpha, dtype=np.uint8).copy()
        a[a < 8] = 0
        alpha = Image.fromarray(a, "L")
        full = Image.new("RGBA", (canvas.width * 4, canvas.height * 4), (0, 0, 0, 0))
        rgba = rgb_ai.convert("RGBA")
        rgba.putalpha(alpha)
        full.paste(rgba, (bbox[0] * 4, bbox[1] * 4))
        target = output / (name + ".png")
        full.save(target)
        added.append({
            "package": "hgame", "texture": name, "mode": "lanczos4",
            "source_canvas": f"{canvas.width}x{canvas.height}",
            "output_canvas": f"{full.width}x{full.height}",
            "factor": 4, "model": "lanczos + alpha AA",
            "source": str(source / (name + ".png")), "output": str(target),
            "sha256": hashlib.sha256(target.read_bytes()).hexdigest(),
        })
    fields = ["package", "texture", "mode", "source_canvas", "output_canvas",
              "factor", "model", "source", "output", "sha256"]
    with manifest.open("w", encoding="utf-8-sig", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=fields)
        writer.writeheader()
        writer.writerows(keep + added)
    print(json.dumps({"added": len(added), "manifest_rows": len(keep) + len(added),
                      "files": [r["output"] for r in added]}, ensure_ascii=False))


if __name__ == "__main__":
    main()
