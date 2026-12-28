"""Remove old painted/baked frames from portrait source textures.

The original exports are left untouched. The frame is identified as the
ornamental border outside the actual painting (strong, repeating colour
transitions), and only the inner artwork rectangle is kept. The detection works
on sustained low-gradient runs inward from every edge, so a frame's outer rim
or an isolated ornament peak cannot win. A conservative 10 % crop is used as a
fallback when no reliable opening is found.
"""

from __future__ import annotations

import numpy as np
from PIL import Image, ImageDraw


def is_framed(group: str, detail: str) -> bool:
    if group in ("hp2_used", "hp2_spare", "hp1_alt"):
        return True
    if group == "hp1_portraits" and detail != "Fatlady.png":
        return True
    return False


def _axis_profile(rgb: np.ndarray, axis: int) -> np.ndarray:
    gray = rgb @ np.array([0.299, 0.587, 0.114], dtype=np.float32)
    if axis == 0:
        edges = np.mean(np.abs(gray[:, 2:] - gray[:, :-2]), axis=0)
    else:
        edges = np.mean(np.abs(gray[2:, :] - gray[:-2, :]), axis=1)
    return np.r_[0.0, edges, 0.0]


def _find_inset(profile: np.ndarray, size: int) -> int:
    peak = float(profile[2:max(3, int(0.30 * size))].max())
    for fraction, run in ((0.20, 4), (0.30, 5), (0.45, 6)):
        threshold = max(5.0, fraction * peak)
        for i in range(3, int(0.28 * size) + 1):
            if i + run >= len(profile):
                break
            if np.all(profile[i:i + run] < threshold) and profile[max(2, i - 10):i].max() > threshold:
                return i
    return max(4, round(size * 0.10))


def remove_baked_frame(image: Image.Image):
    """Return (cleaned RGBA image, crop box in original pixel coordinates)."""
    rgba = image.convert("RGBA")
    rgb = np.asarray(rgba.convert("RGB"), dtype=np.float32)
    height, width = rgb.shape[:2]
    left = _find_inset(_axis_profile(rgb, 0), width)
    right = _find_inset(_axis_profile(rgb, 0)[::-1], width)
    top = _find_inset(_axis_profile(rgb, 1), height)
    bottom = _find_inset(_axis_profile(rgb, 1)[::-1], height)
    box = (left, top, width - right, height - bottom)
    if box[2] - box[0] < max(16, width * 0.45) or box[3] - box[1] < max(16, height * 0.45):
        box = (round(width * 0.10), round(height * 0.10),
               width - round(width * 0.10), height - round(height * 0.10))
    return rgba.crop(box), box


def remove_arched_frame(image: Image.Image):
    """Manual clean crop for the HP1 alternate ``glen88`` arched portrait.

    The automatic detector stops at the average height of the curved opening
    and consequently removes the top of the monk's head.  The arch opening is
    cropped explicitly from the 128x128 source; the two top corners outside the
    arch are filled by extending the adjacent painting background (the old
    gold arch must not survive into the clean library).  The crop keeps the
    original 7:9 aspect ratio of the clean image, so the hall layout is stable.
    """
    rgba = image.convert("RGBA")
    if rgba.size != (128, 128):
        raise ValueError(f"glen88 manual crop expects 128x128, got {rgba.size}")
    box = (22, 8, 106, 116)
    pixels = np.array(rgba.convert("RGB").crop(box), dtype=np.uint8)
    # Inner edge of the arched opening, in source coordinates. This polygon is
    # deliberately inset a couple of pixels from the old gold frame.
    opening = [
        (24, 116), (24, 45), (25, 39), (28, 31), (33, 25), (40, 19),
        (48, 14), (56, 11), (64, 10), (72, 11), (80, 14), (88, 19),
        (95, 25), (100, 31), (103, 39), (104, 45), (104, 116),
    ]
    mask = Image.new("L", (84, 108), 0)
    ImageDraw.Draw(mask).polygon(
        [(x - box[0], y - box[1]) for x, y in opening], fill=255,
    )
    inside = np.asarray(mask) > 0
    # The source's own sky/background family; used only where the arched
    # opening has no painted pixel in that row.
    background = np.array([72, 72, 88], dtype=np.float64)
    for y in range(pixels.shape[0]):
        row = inside[y]
        xs = np.where(row)[0]
        if len(xs) == 0:
            pixels[y, :] = background.astype(np.uint8)
            continue
        left, right = xs[0], xs[-1]
        left_color = pixels[y, left:min(left + 3, pixels.shape[1])].mean(axis=0)
        right_color = pixels[y, max(right - 2, 0):right + 1].mean(axis=0)
        pixels[y, :left] = left_color
        pixels[y, right + 1:] = right_color
    cleaned = Image.fromarray(pixels, "RGB").convert("RGBA")
    return cleaned, box
