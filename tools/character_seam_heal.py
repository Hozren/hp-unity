"""Heal narrow UV-seam lines on character textures before installing HD overrides.

Source atlases contain thin seams where the front torso mirrors or wraps:
male students' Tex0 at u=0.6465, female students' Tex1 at u=0.5176 and
Hermione's Tex1 at the u=0/1 image wrap. Real-ESRGAN sharpens these 1-px lines
into a visible dark stripe through the navel, so only the affected band is
replaced with clean cloth from just inside the island. RGB only; alpha is kept.

The coordinates were measured from the skhp2_genmale1Mesh / skhp2_genfemale1Mesh
UV dumps and the student atlases in Verification/SeamFix/uv-dump.tsv.
"""
import re
import numpy as np
from PIL import Image

MALE_STUDENT_TEX0 = re.compile(r"^skhp2_genmale1_[0-7]Tex0$")
MALE_STUDENT_TEX1 = re.compile(r"^skhp2_genmale1_[0-7]Tex1$")
FEMALE_STUDENT_TEX1 = re.compile(r"^skhp2_genfemale1_[0-7]Tex1$")
HERMIONE_TEX1 = "skhermioneTex1"


def _smoothstep(t):
    t = np.clip(t, 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _vertical_weight(height, y0, y1, feather=10):
    w = np.ones(height, dtype=np.float32)
    feather = max(1, int(feather))
    if y0 > 0:
        w[:y0] = 0.0
        w[y0:y0 + feather] = _smoothstep(np.arange(feather, dtype=np.float32) / feather)
    if y1 < height:
        w[y1:] = 0.0
        w[max(y1 - feather, 0):y1] = _smoothstep(
            np.arange(feather, 0, -1, dtype=np.float32) / feather
        )
    return w


def _band_shift(rgb, x0, y0, y1, band, feather, shift, vfeather=10):
    """Replace columns [x0, x0+band) by clean cloth shifted from the interior.

    The last `feather` columns blend back to the original so there is no hard
    horizontal edge where the replacement ends.
    """
    height, width, _ = rgb.shape
    x0 = int(round(x0))
    y0 = max(0, int(round(y0)))
    y1 = min(height, int(round(y1)))
    if not (0 <= x0 and x0 + band + feather + shift < width):
        return rgb
    src = rgb[y0:y1, x0:x0 + band + feather + shift].astype(np.float32)
    dst = rgb[y0:y1, x0:x0 + band + feather].astype(np.float32)
    replacement = src[:, shift:shift + band + feather].copy()
    # Feather the replacement into the original at its right edge.
    t = np.arange(feather, dtype=np.float32) / max(1, feather - 1)
    replacement[:, band:band + feather] = (
        replacement[:, band:band + feather] * (1.0 - t)[None, :, None]
        + dst[:, band:band + feather] * t[None, :, None]
    )
    weight = _vertical_weight(height, y0, y1, vfeather)[y0:y1]
    weight = weight[:, None, None]
    if weight.shape[0] != replacement.shape[0]:
        raise ValueError("vertical mask mismatch")
    rgb[y0:y1, x0:x0 + band + feather] = np.clip(
        dst * (1.0 - weight) + replacement * weight + 0.5, 0, 255
    ).astype(np.uint8)
    return rgb


def _wrap_blend(rgb, y0, y1, half, anchor, vfeather=10):
    """Heal a u=0/1 image-edge seam by blending a narrow band across the wrap."""
    height, width, _ = rgb.shape
    y0 = max(0, int(round(y0)))
    y1 = min(height, int(round(y1)))
    src = rgb[y0:y1].astype(np.float32)
    # Clean reference colors on each side of the seam.
    left = src[:, width - anchor:, :].mean(axis=1, keepdims=True)
    right = src[:, :anchor, :].mean(axis=1, keepdims=True)
    new = src.copy()
    for d in range(-half, half + 1):
        x = d % width
        t = (d + half) / (2.0 * half)
        new[:, x, :] = left[:, 0, :] * (1.0 - t) + right[:, 0, :] * t
    weight = _vertical_weight(height, y0, y1, vfeather)[y0:y1]
    # Fade the horizontal blend in at the band edges so the pattern resumes.
    xs = [d % width for d in range(-half, half + 1)]
    hw = np.ones(2 * half + 1, dtype=np.float32)
    edge = np.arange(half)
    ramp = _smoothstep(edge.astype(np.float32) / max(1, half - 1))
    hw[:half] = ramp
    hw[half + 1:] = ramp[::-1]
    for i, x in enumerate(xs):
        w = (weight * hw[i])[:, None]
        rgb[y0:y1, x] = np.clip(
            src[:, x, :] * (1.0 - w) + new[:, x, :] * w + 0.5, 0, 255
        ).astype(np.uint8)
    return rgb


def _band_lerp(rgb, x0, y0, y1, half, anchor, feather, vfeather=10):
    """Blend a band centred on a seam between the clean cloth on both sides.

    Used for the female cardigan where the two UV islands meet inside the
    atlas. A linear colour transition removes the dark border without shifting
    neighbouring ribs or touching anything outside the narrow band.
    """
    height, width, _ = rgb.shape
    x0 = int(round(x0))
    y0 = max(0, int(round(y0)))
    y1 = min(height, int(round(y1)))
    if not (x0 - half - anchor - 2 >= 0 and x0 + half + anchor + 2 < width):
        return rgb
    src = rgb[y0:y1].astype(np.float32)
    left = src[:, x0 - half - anchor - 2:x0 - half - 2, :].mean(axis=1, keepdims=True)
    right = src[:, x0 + half + 2:x0 + half + anchor + 2, :].mean(axis=1, keepdims=True)
    x_start, x_end = x0 - half, x0 + half + 1
    xs = np.arange(x_start, x_end)
    t = (xs - x_start).astype(np.float32) / max(1, x_end - 1 - x_start)
    target = left * (1.0 - t)[None, :, None] + right * t[None, :, None]
    # Fade the replacement in/out at both ends of the band.
    hw = np.ones(len(xs), dtype=np.float32)
    ramp = _smoothstep(np.arange(feather, dtype=np.float32) / max(1, feather - 1))
    hw[:feather] = ramp
    hw[-feather:] = ramp[::-1]
    weight = _vertical_weight(height, y0, y1, vfeather)[y0:y1, None, None] * hw[None, :, None]
    region = src[:, x_start:x_end, :]
    rgb[y0:y1, x_start:x_end] = np.clip(
        region * (1.0 - weight) + target * weight + 0.5, 0, 255
    ).astype(np.uint8)
    return rgb


def heal_character_texture(image, texture_name):
    """Return a copy of an RGBA HD character texture with its front seam healed."""
    if not (
        MALE_STUDENT_TEX0.match(texture_name)
        or MALE_STUDENT_TEX1.match(texture_name)
        or FEMALE_STUDENT_TEX1.match(texture_name)
        or texture_name == HERMIONE_TEX1
    ):
        return image
    array = np.asarray(image.convert("RGBA"), dtype=np.uint8).copy()
    rgb = array[:, :, :3]
    height, width = rgb.shape[:2]
    if width != 1024 or height != 1024:
        # The measurements are defined for the x4 1024x1024 character sheets.
        return image
    if MALE_STUDENT_TEX0.match(texture_name):
        # Front torso is mirrored at the left edge of its island (u=0.6465).
        # Rows v=0.4238..0.5527; the dark 1-px border sits 2..10 px inside.
        y0 = (1.0 - 0.5527) * height - 10
        y1 = (1.0 - 0.4238) * height + 10
        _band_shift(rgb, 0.6465 * width, y0, y1, band=12, feather=8, shift=14)
    elif MALE_STUDENT_TEX1.match(texture_name):
        # The visible male sweater/cardigan is the coloured panel that wraps
        # at the left/right image edges: the mesh's mat1 front UVs span
        # u=0.002..0.998. The cable-knit cardigan (Ravenclaw) shows the same
        # wrap seam. Heal the full cardigan panel height, rows v=0.07..0.43.
        y0 = (1.0 - 0.43) * height - 10
        y1 = (1.0 - 0.07) * height + 10
        _wrap_blend(rgb, y0, y1, half=8, anchor=8, vfeather=12)
    elif FEMALE_STUDENT_TEX1.match(texture_name):
        # Cardigan front is two islands meeting at u=0.5176; the dark border
        # lies just right of the join, rows v=0.084..0.4629.
        y0 = (1.0 - 0.4629) * height - 10
        y1 = (1.0 - 0.0840) * height + 10
        _band_lerp(rgb, 0.5176 * width, y0, y1, half=6, anchor=4, feather=4)
    elif texture_name == HERMIONE_TEX1:
        # Cardigan front wraps at the left/right image border (u=0/1),
        # rows v=0.0566..0.3652.
        y0 = (1.0 - 0.3652) * height - 10
        y1 = (1.0 - 0.0566) * height + 10
        _wrap_blend(rgb, y0, y1, half=8, anchor=8, vfeather=10)
    array[:, :, :3] = rgb
    return Image.fromarray(array, "RGBA")
