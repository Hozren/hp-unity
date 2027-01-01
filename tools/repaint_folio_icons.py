#!/usr/bin/env python3
"""Redraw the folio series medallions and page arrows without AI edge jaggies.

The old 64x64 icons were upscaled by an AI pass and kept ragged, stepped
edges.  These versions are drawn from geometry at 4x supersampling and then
reduced with Lanczos, so the pentagon plate, gold ring and cream highlight
border stay smooth at 1080p and above.

Output (256x256 RGBA) replaces the UIHD/HP2_Menu assets in place; the original
texture dimensions (64x64 logical, trimmed by ReadIcon) are preserved. The
empty card backs (WizCardMissing*) are NOT generated here any more: the user
rejected the geometric redraw, and they are restored to their previous
Lanczos+alpha-AA versions by tools/upscale_folio_empty_cards.py.
"""

from __future__ import annotations

import argparse
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont


ROOT = Path(__file__).resolve().parents[1]
UIHD = ROOT / "Unity/Assets/StreamingAssets/UIHD/HP2_Menu"
PREVIEW = ROOT / "Verification/UiVisualPass/folio-icons-redraw-preview.png"
OUT = 256
SS = 4
RENDER = OUT * SS
SCALE = RENDER / 64.0

METALS = {
    "Gold": ((136, 90, 14), (206, 157, 42), (252, 210, 96)),
    "Silver": ((54, 74, 78), (120, 142, 140), (204, 220, 216)),
    "Bronze": ((90, 42, 8), (158, 84, 30), (218, 136, 68)),
}

X, Y = np.meshgrid(
    (np.arange(RENDER, dtype=np.float32) + .5) / SCALE,
    (np.arange(RENDER, dtype=np.float32) + .5) / SCALE,
)


def polygon_mask(points: list[tuple[float, float]]) -> np.ndarray:
    image = Image.new("L", (RENDER, RENDER), 0)
    ImageDraw.Draw(image).polygon([(x * SCALE, y * SCALE) for x, y in points], fill=255)
    return np.asarray(image, dtype=np.float32) / 255.0


def circle_mask(cx: float, cy: float, radius: float) -> np.ndarray:
    image = Image.new("L", (RENDER, RENDER), 0)
    ImageDraw.Draw(image).ellipse(
        ((cx - radius) * SCALE, (cy - radius) * SCALE, (cx + radius) * SCALE, (cy + radius) * SCALE),
        fill=255,
    )
    return np.asarray(image, dtype=np.float32) / 255.0


def shade(t: np.ndarray, dark, mid, light) -> np.ndarray:
    t = np.clip(t, 0.0, 1.0)[..., None]
    dark = np.asarray(dark, np.float32)
    mid = np.asarray(mid, np.float32)
    light = np.asarray(light, np.float32)
    low = dark + (mid - dark) * (t / .55)
    high = mid + (light - mid) * ((t - .55) / .45)
    return np.where(t <= .55, low, high)


def layer(canvas: Image.Image, rgb: np.ndarray, alpha: np.ndarray) -> None:
    rgba = np.dstack([np.clip(rgb, 0, 255), np.clip(alpha, 0, 1) * 255]).astype(np.uint8)
    canvas.alpha_composite(Image.fromarray(rgba, "RGBA"))


def paint_medallion(metal: str, hilite: bool) -> Image.Image:
    canvas = Image.new("RGBA", (RENDER, RENDER), (0, 0, 0, 0))
    ring_cx, ring_cy = 27.0, 38.5
    ring_out, ring_in = 19.0, 13.6
    dx, dy = X - ring_cx, Y - ring_cy
    dist = np.sqrt(dx * dx + dy * dy)
    # light from the upper-left
    facing = np.clip(.5 + .5 * (dx * -.55 + dy * -.83) / ring_out, 0.0, 1.0)

    outer = circle_mask(ring_cx, ring_cy, ring_out)
    inner = circle_mask(ring_cx, ring_cy, ring_in)
    ring = np.clip(outer - inner, 0.0, 1.0)
    ring_rgb = shade(facing, (112, 68, 12), (206, 143, 33), (255, 220, 112))
    rim = np.clip((dist - (ring_out - 1.0)) / 1.0, 0.0, 1.0)
    ring_rgb = ring_rgb * (1.0 - .55 * rim[..., None]) + np.array((76, 46, 9), np.float32) * (.55 * rim[..., None])
    glint = np.clip((facing - .80) / .20, 0.0, 1.0)
    ring_rgb += glint[..., None] * np.array((26, 24, 14), np.float32)
    layer(canvas, ring_rgb, ring)

    disc = np.clip(circle_mask(ring_cx, ring_cy, ring_in - .4), 0.0, 1.0)
    tone = np.clip(dist / ring_in, 0.0, 1.0)
    disc_rgb = np.array((38, 42, 86), np.float32) * (1 - tone[..., None] ** 1.1) + \
        np.array((12, 13, 32), np.float32) * tone[..., None] ** 1.1
    layer(canvas, disc_rgb, disc)

    # Five-sided plate: top edge, slanted right side, bottom point and left tip.
    plate = [(5.6, 32.2), (27.6, 32.2), (34.0, 49.4), (18.2, 61.4), (1.8, 47.2)]
    if hilite:
        centre = (17.8, 47.0)
        expanded = [(centre[0] + (x - centre[0]) * 1.105, centre[1] + (y - centre[1]) * 1.105) for x, y in plate]
        border = polygon_mask(expanded)
        border_rgb = shade(np.clip(.5 + .5 * ((X - 18) * -.55 + (Y - 48) * -.83) / 24, 0, 1),
                           (164, 164, 126), (204, 203, 156), (230, 228, 186))
        layer(canvas, border_rgb, border)

    dark, mid, light = METALS[metal]
    plate_mask = polygon_mask(plate)
    t = np.clip((((X - 18.0) * -.55 + (Y - 48.0) * -.83) + 10.0) / 30.0, 0.0, 1.0)
    plate_rgb = shade(t, dark, mid, light)

    # Bevel band: an inset copy of the plate, light on the upper-left edges
    # and dark on the lower-right, gives the metal its carved look.
    centre = (17.8, 47.0)
    inset = [(centre[0] + (x - centre[0]) * .915, centre[1] + (y - centre[1]) * .915) for x, y in plate]
    bevel = np.clip(plate_mask - polygon_mask(inset), 0.0, 1.0)
    side = np.clip(.5 + .5 * ((X - 18.0) * -.55 + (Y - 48.0) * -.83) / 22.0, 0.0, 1.0)
    bevel_light = np.asarray(light, np.float32) * .96 + np.array((20, 18, 12), np.float32)
    bevel_dark = np.asarray(dark, np.float32) * .72
    bevel_rgb = bevel_light[None, None, :] * side[..., None] + bevel_dark[None, None, :] * (1 - side[..., None])
    plate_rgb = plate_rgb * (1 - bevel[..., None]) + bevel_rgb * bevel[..., None]

    # Crisp thin outline around the plate keeps the silhouette readable.
    edge_inset = [(centre[0] + (x - centre[0]) * .975, centre[1] + (y - centre[1]) * .975) for x, y in plate]
    edge = np.clip(plate_mask - polygon_mask(edge_inset), 0.0, 1.0)
    plate_rgb = plate_rgb * (1 - .55 * edge[..., None]) + np.array((28, 24, 20), np.float32) * (.55 * edge[..., None])
    layer(canvas, plate_rgb, plate_mask)

    return canvas.resize((OUT, OUT), Image.Resampling.LANCZOS)


def paint_arrow(right: bool) -> Image.Image:
    """Gold page arrow (same 33x28 logical silhouette as the source)."""
    points = [(.6, 50.0), (17.2, 35.6), (17.2, 45.0), (32.4, 45.0),
              (32.4, 55.0), (17.2, 55.0), (17.2, 63.6)]
    if right:
        points = [(33.0 - x, y) for x, y in points]
    mask = polygon_mask(points)
    direction = 1.0 if right else -1.0
    t = np.clip(.5 + .5 * ((X - 16.5) * direction * .25 + (Y - 49.5) * -.95) / 14.0, 0.0, 1.0)
    rgb = shade(t, (150, 96, 14), (222, 164, 40), (255, 216, 102))
    # dark outline (thicker on the bottom/right, like the original glyph)
    outline = polygon_mask(points)
    core = polygon_mask([(16.5 + (x - 16.5) * .89, 49.5 + (y - 49.5) * .84) for x, y in points])
    edge = np.clip(outline - core, 0.0, 1.0)
    rgb = rgb * (1 - edge[..., None]) + np.array((14, 10, 6), np.float32) * edge[..., None]
    canvas = Image.new("RGBA", (RENDER, RENDER), (0, 0, 0, 0))
    layer(canvas, rgb, mask)
    return canvas.resize((OUT, OUT), Image.Resampling.LANCZOS)


def save_preview(images: dict[str, Image.Image]) -> None:
    PREVIEW.parent.mkdir(parents=True, exist_ok=True)
    sheet = Image.new("RGBA", (1320, 1045), (21, 22, 37, 255))
    draw = ImageDraw.Draw(sheet)
    try:
        font = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 18)
    except OSError:
        font = ImageFont.load_default()
    draw.text((24, 14), "Folio series medallions - geometric redraw (256x256, 4x supersampled)", font=font, fill=(242, 222, 164))
    names = ["GoldNormal", "GoldHilite", "SilverNormal", "SilverHilite", "BronzeNormal", "BronzeHilite"]
    for index, name in enumerate(names):
        x = 24 + (index % 3) * 300
        y = 78 + (index // 3) * 296
        draw.text((x, y - 26), name, font=font, fill=(210, 214, 232))
        sheet.alpha_composite(images[name], (x, y))
    draw.text((24, 660), "Page arrows - redraw (HP2FolioLeftOver / HP2FolioRightOver)", font=font, fill=(242, 222, 164))
    sheet.alpha_composite(images["LeftOver"], (24, 690))
    sheet.alpha_composite(images["RightOver"], (300, 690))
    draw.text((24, 1005), "Edges are antialiased instead of the jagged AI-upscale outline.", font=font, fill=(160, 170, 198))
    sheet.convert("RGB").save(PREVIEW, optimize=True)
    print("preview", PREVIEW)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=UIHD)
    parser.add_argument("--preview", action="store_true")
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    images = {}
    for metal in ("Gold", "Silver", "Bronze"):
        for variant, hilite in (("Normal", False), ("Hilite", True)):
            key = f"HP2Folio{metal}{variant}"
            images[f"{metal}{variant}"] = paint_medallion(metal, hilite)
    for name, right in (("HP2FolioLeftOver", False), ("HP2FolioRightOver", True)):
        images[name.replace("HP2Folio", "")] = paint_arrow(right)
    for name, image in images.items():
        target = args.out / f"HP2Folio{name}.png"
        image.save(target, optimize=True)
        print(target.name, image.size, target)
    if args.preview:
        save_preview(images)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
