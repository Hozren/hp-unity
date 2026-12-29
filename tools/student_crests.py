"""House-crest replacement for the generic student robe textures.

The 32 ``skhp2_gen{male,female}1_<variant>Tex{0,1}`` sheets carry a tiny
(about 15x18 px) baked house crest in the Tex1 sheet.  The crest is much
smaller than the rest of the texture, so plain AI upscaling still leaves it
mushy.  These helpers remove the old crest from the source before upscaling
and stamp a clean, upright house crest cut from the game's own house banners
(``tools/crest_assets``, no flag cloth) back on the finished x4 texture, at
the old patch position.

Variant groups: 0/1 Gryffindor, 2/3 Slytherin, 4/5 Hufflepuff, 6/7 Ravenclaw.
Only Tex1 carries the crest; Tex0 is a face/hair/hand sheet.
"""
from collections import deque
from pathlib import Path

import numpy as np
from PIL import Image

ASSET_DIR = Path(__file__).resolve().parent / "crest_assets"
HOUSES = ("gryffindor", "slytherin", "hufflepuff", "ravenclaw")

# Old bright crest bbox (inclusive, 256x256 source coordinates).  The crest is
# the only bright/colourful blob in this area; the neighbouring trim is a
# separate connected component.
CREST_BOX = {
    "male": {
        0: (25, 193, 39, 210), 1: (25, 193, 39, 210),
        2: (24, 194, 40, 210), 3: (24, 194, 40, 210),
        4: (25, 194, 38, 209), 5: (25, 194, 38, 209),
        6: (25, 193, 39, 210), 7: (25, 193, 39, 210),
    },
    "female": {
        0: (148, 192, 162, 211), 1: (148, 192, 162, 211),
        2: (147, 193, 163, 212), 3: (147, 193, 163, 212),
        4: (148, 192, 161, 211), 5: (148, 192, 161, 211),
        6: (147, 192, 161, 211), 7: (147, 192, 161, 211),
    },
}

# Sampling offset (dx, dy) used to clone clean robe cloth.  Above the male
# crest sits the house-coloured trim, so male samples diagonally up-right into
# the robe; the female crest has plain robe directly above it.
CLOTH_OFFSET = {"male": (14, -24), "female": (0, -24)}


def house_for_variant(variant):
    return HOUSES[int(variant) // 2]


def box_for(gender, variant):
    return CREST_BOX[gender][int(variant)]


def _components(mask):
    h, w = mask.shape
    seen = np.zeros_like(mask, dtype=bool)
    result = []
    for y in range(h):
        for x in range(w):
            if not mask[y, x] or seen[y, x]:
                continue
            queue = deque([(y, x)])
            seen[y, x] = True
            points = []
            while queue:
                cy, cx = queue.popleft()
                points.append((cy, cx))
                for dy in (-1, 0, 1):
                    for dx in (-1, 0, 1):
                        ny, nx = cy + dy, cx + dx
                        if 0 <= ny < h and 0 <= nx < w and mask[ny, nx] and not seen[ny, nx]:
                            seen[ny, nx] = True
                            queue.append((ny, nx))
            ys = np.array([p[0] for p in points])
            xs = np.array([p[1] for p in points])
            result.append((len(points), xs, ys))
    return result


def _bright_mask(rgb):
    rgb = rgb.astype(np.int16)
    mx = rgb.max(axis=2)
    mn = rgb.min(axis=2)
    return (mx > 80) | ((mx - mn) > 50)


def _crest_masks(rgb, gender, variant):
    """Return (crest blob, large trim blob, window) in global coordinates."""
    x0, y0, x1, y1 = box_for(gender, variant)
    pad = 5
    wx0, wy0 = max(0, x0 - pad), max(0, y0 - pad)
    wx1, wy1 = min(rgb.shape[1], x1 + pad + 1), min(rgb.shape[0], y1 + pad + 1)
    sub = _bright_mask(rgb[wy0:wy1, wx0:wx1])
    mask = np.zeros(rgb.shape[:2], dtype=bool)
    trim = np.zeros(rgb.shape[:2], dtype=bool)
    cx, cy = (x0 + x1) / 2.0, (y0 + y1) / 2.0
    best = None
    pieces = _components(sub)
    for size, xs, ys in pieces:
        if size < 40:
            continue
        dist = (xs.mean() + wx0 - cx) ** 2 + (ys.mean() + wy0 - cy) ** 2
        if best is None or dist < best[0]:
            best = (dist, xs, ys)
    if best is not None:
        _, xs, ys = best
        mask[ys + wy0, xs + wx0] = True
    # Other large bright blobs are the house-coloured trim; keep them intact.
    for size, xs, ys in pieces:
        if size < 40:
            continue
        if best is not None and xs is best[1] and ys is best[2]:
            continue
        trim[ys + wy0, xs + wx0] = True
    return mask, trim, (wx0, wy0, wx1, wy1)


def _dilate(mask, radius):
    out = mask.copy()
    for _ in range(radius):
        grown = out.copy()
        grown[1:] |= out[:-1]
        grown[:-1] |= out[1:]
        grown[:, 1:] |= out[:, :-1]
        grown[:, :-1] |= out[:, 1:]
        grown[1:, 1:] |= out[:-1, :-1]
        grown[1:, :-1] |= out[:-1, 1:]
        grown[:-1, 1:] |= out[1:, :-1]
        grown[:-1, :-1] |= out[1:, 1:]
        out = grown
    return out


def clean_crest(rgba, gender, variant):
    """Return ``rgba`` with the old crest replaced by cloned robe cloth."""
    array = np.array(rgba)
    rgb = array[..., :3]
    mask, trim, (wx0, wy0, wx1, wy1) = _crest_masks(rgb, gender, variant)
    if not mask.any():
        raise ValueError(f"crest not found: {gender} v{variant}")
    # Erase the crest, its dark outline and any stray bright crest pixels in
    # the small bounding box, but never the neighbouring large trim blob.
    x0, y0, x1, y1 = box_for(gender, variant)
    footprint = np.zeros(mask.shape, dtype=bool)
    footprint[y0 - 2:y1 + 3, x0 - 2:x1 + 3] = True
    stray = footprint & _bright_mask(rgb)
    erase = (_dilate(mask, 2) | stray) & ~trim
    filled = array.copy()
    dx, dy = CLOTH_OFFSET[gender]
    ys, xs = np.nonzero(erase)
    filled[ys, xs, :3] = rgb[ys + dy, xs + dx]
    return Image.fromarray(filled, "RGBA")


def _premultiplied_resize(image, size):
    source = np.asarray(image.convert("RGBA"), dtype=np.float32) / 255.0
    premultiplied = np.empty_like(source)
    premultiplied[..., :3] = source[..., :3] * source[..., 3:4]
    premultiplied[..., 3] = source[..., 3]
    prem = Image.fromarray(np.clip(premultiplied * 255.0 + 0.5, 0, 255).astype(np.uint8), "RGBA")
    return prem.resize(size, Image.Resampling.LANCZOS)


def overlay_crest(image, house, gender, variant, scale=4):
    """Stamp the clean crest on an upscaled RGBA sheet (in place copy)."""
    crest = Image.open(ASSET_DIR / f"{house}.png").convert("RGBA")
    # Character UVs are used unchanged from Unreal, while Unity's V axis is
    # opposite to the stored texture rows, so the whole character sheet is
    # displayed vertically mirrored.  The crest assets are stored in game
    # orientation (cut from the upright banners); flip them top-to-bottom when
    # stamping so they read upright on the robe (a 180-degree rotation would
    # also mirror them horizontally).
    crest = crest.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    x0, y0, x1, y1 = box_for(gender, variant)
    # Fit the (wide) banner crest into the old patch footprint by width, with
    # a small +2 px source growth for legibility.  Fitting by height would
    # make the ribbon+shield overlap the house-coloured trim beside the patch.
    target_width = int(round((x1 - x0 + 1 + 2) * scale))
    target_height = int(round(target_width * crest.height / crest.width))
    rr = _premultiplied_resize(crest, (target_width, target_height))
    pix = np.asarray(rr, dtype=np.float32) / 255.0
    alpha = pix[..., 3:4]
    rgb = np.where(alpha > 1e-4, pix[..., :3] / np.maximum(alpha, 1e-4), 0.0)
    result = np.array(image.convert("RGBA"))
    # Centre of the old crest in HD coordinates (pixel boundaries).
    center_x = (x0 + x1 + 1) * 0.5 * scale
    center_y = (y0 + y1 + 1) * 0.5 * scale
    left = int(round(center_x - target_width / 2.0))
    top = int(round(center_y - target_height / 2.0))
    h, w = result.shape[:2]
    if left < 0 or top < 0 or left + target_width > w or top + target_height > h:
        raise ValueError("crest placement outside texture")
    region = result[top:top + target_height, left:left + target_width].astype(np.float32) / 255.0
    region[..., :3] = rgb * alpha + region[..., :3] * (1.0 - alpha)
    region[..., 3:4] = alpha + region[..., 3:4] * (1.0 - alpha)
    result[top:top + target_height, left:left + target_width] = np.clip(
        region * 255.0 + 0.5, 0, 255).astype(np.uint8)
    return Image.fromarray(result, "RGBA")
