"""Vector-style frames and slot compositor for Grand Staircase portraits.

Four deterministic frame designs are rendered at 4x supersampling and
downsampled with Lanczos, so the mouldings stay crisp at panel resolution.
Everything outside the frame and the painting is transparent: the real hall
wall remains visible between the pictures.
"""

from __future__ import annotations

import math

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageOps

STYLE_NAMES = (
    "classic_gilt",
    "pearl_ornate",
    "walnut_gold",
    "champagne_deco",
)

STYLES = [
    {
        "name": "classic_gilt", "bead": "stud",
        "outer": ((58, 40, 22), (98, 71, 38), (42, 28, 16), (72, 51, 28), (28, 18, 10)),
        "main": ((244, 214, 148), (202, 163, 92), (112, 78, 38), (158, 119, 58), (74, 50, 24)),
        "bead": ((40, 28, 16), (232, 201, 134), (255, 240, 195), (126, 93, 50), (30, 20, 12)),
        "inner": ((255, 235, 178), (211, 170, 99), (109, 77, 39), (160, 121, 64), (48, 31, 16)),
    },
    {
        "name": "pearl_ornate", "bead": "pearl",
        "outer": ((72, 47, 22), (120, 86, 40), (49, 31, 14), (88, 61, 28), (32, 20, 8)),
        "main": ((255, 228, 164), (214, 173, 98), (118, 80, 36), (170, 128, 62), (74, 49, 22)),
        "bead": ((54, 34, 14), (238, 207, 142), (255, 247, 213), (129, 91, 42), (38, 24, 10)),
        "inner": ((255, 240, 190), (220, 178, 103), (107, 73, 32), (160, 121, 62), (44, 27, 12)),
    },
    {
        "name": "walnut_gold", "bead": None,
        "outer": ((118, 76, 43), (66, 41, 23), (32, 19, 10), (48, 29, 16), (24, 14, 8)),
        "main": ((114, 73, 41), (83, 53, 30), (44, 27, 15), (61, 39, 22), (30, 18, 10)),
        "bead": ((196, 160, 94), (150, 116, 63), (62, 44, 24), (111, 83, 45), (40, 27, 14)),
        "inner": ((236, 201, 127), (181, 140, 77), (82, 59, 32), (125, 95, 52), (34, 22, 12)),
    },
    {
        "name": "champagne_deco", "bead": "groove",
        "outer": ((110, 97, 72), (171, 152, 115), (62, 53, 38), (126, 110, 82), (44, 36, 26)),
        "main": ((238, 224, 188), (187, 166, 122), (107, 91, 64), (153, 135, 97), (68, 55, 37)),
        "bead": ((82, 68, 45), (192, 170, 124), (248, 235, 202), (121, 102, 73), (52, 42, 28)),
        "inner": ((241, 226, 188), (183, 160, 114), (108, 91, 63), (152, 131, 94), (64, 52, 34)),
    },
]

FRAME_PAD = 8
SUPERSAMPLE = 2


def frame_thickness(cell_width: int, cell_height: int) -> int:
    return max(9, round(min(cell_width, cell_height) * 0.070))


def _bevel_ring(draw, box, thickness, colors):
    if thickness <= 0:
        return
    x0, y0, x1, y1 = box
    edge, light, left, dark, right = colors
    draw.rectangle([x0, y0, x1, y1], fill=edge)
    draw.polygon([(x0, y0), (x1, y0), (x1 - thickness, y0 + thickness), (x0 + thickness, y0 + thickness)], fill=light)
    draw.polygon([(x0, y0), (x0 + thickness, y0 + thickness), (x0 + thickness, y1 - thickness), (x0, y1)], fill=left)
    draw.polygon([(x0, y1), (x0 + thickness, y1 - thickness), (x1 - thickness, y1 - thickness), (x1, y1)], fill=dark)
    draw.polygon([(x1, y0), (x1, y1), (x1 - thickness, y1 - thickness), (x1 - thickness, y0 + thickness)], fill=right)


def _rosette(draw, cx, cy, radius, colors):
    edge, light, mid, dark = colors
    draw.ellipse([cx - radius, cy - radius, cx + radius, cy + radius], fill=edge)
    inner = radius * 0.80
    draw.ellipse([cx - inner, cy - inner, cx + inner, cy + inner], fill=dark)
    for i in range(8):
        angle = i * math.pi / 4
        px = cx + math.cos(angle) * radius * 0.48
        py = cy + math.sin(angle) * radius * 0.48
        petal = radius * 0.27
        draw.ellipse([px - petal, py - petal, px + petal, py + petal], fill=mid if i % 2 else light)
    draw.ellipse([cx - radius * 0.24, cy - radius * 0.24, cx + radius * 0.24, cy + radius * 0.24], fill=light)


def render_frame_layer(art_width: int, art_height: int, thickness: int, style_index: int):
    """Return (RGBA layer, padding). The opening is left transparent."""
    style = STYLES[style_index]
    pad = FRAME_PAD
    layer_width = art_width + thickness * 2 + pad * 2
    layer_height = art_height + thickness * 2 + pad * 2
    scale = SUPERSAMPLE
    layer = Image.new("RGBA", (layer_width * scale, layer_height * scale), (0, 0, 0, 0))

    # Soft drop shadow in the wall plane.
    shadow = Image.new("L", layer.size, 0)
    shadow_draw = ImageDraw.Draw(shadow)
    shadow_draw.rectangle(
        [(pad + 3) * scale, (pad + 4) * scale,
         (pad + 3 + art_width + 2 * thickness) * scale - 1,
         (pad + 4 + art_height + 2 * thickness) * scale - 1],
        fill=125,
    )
    shadow = shadow.filter(ImageFilter.GaussianBlur(3.0 * scale))
    shadow_layer = Image.new("RGBA", layer.size, (14, 10, 8, 0))
    shadow_layer.putalpha(shadow)
    layer.alpha_composite(shadow_layer)

    draw = ImageDraw.Draw(layer)
    x0, y0 = pad * scale, pad * scale
    x1 = (pad + art_width + thickness * 2) * scale - 1
    y1 = (pad + art_height + thickness * 2) * scale - 1
    thickness_px = thickness * scale

    profile = {
        0: [(0.00, 0.18, "outer"), (0.18, 0.60, "main"), (0.60, 0.84, "bead"), (0.84, 1.00, "inner")],
        1: [(0.00, 0.15, "outer"), (0.15, 0.52, "main"), (0.52, 0.86, "bead"), (0.86, 1.00, "inner")],
        2: [(0.00, 0.18, "outer"), (0.18, 0.68, "main"), (0.68, 0.80, "bead"), (0.80, 1.00, "inner")],
        3: [(0.00, 0.16, "outer"), (0.16, 0.60, "main"), (0.60, 0.82, "bead"), (0.82, 1.00, "inner")],
    }[style_index]

    def inset_box(fraction):
        inset = round(thickness_px * fraction)
        return (x0 + inset, y0 + inset, x1 - inset, y1 - inset)

    for start, end, key in profile:
        outer = inset_box(start)
        band = round(thickness_px * end) - round(thickness_px * start)
        _bevel_ring(draw, outer, band, style[key])

    # A fine bright arris on the gilded profiles.
    middle = inset_box(0.20)
    if style_index in (0, 1):
        draw.rectangle(
            [middle[0] + round(thickness_px * 0.01), middle[1] + round(thickness_px * 0.01),
             middle[2] - round(thickness_px * 0.01), middle[3] - round(thickness_px * 0.01)],
            outline=(255, 233, 174), width=max(1, round(thickness_px * 0.02)),
        )
    if style_index == 3:
        for fraction in (0.30, 0.40):
            box = inset_box(fraction)
            draw.rectangle(box, outline=(78, 63, 42), width=max(1, round(thickness_px * 0.035)))
            box2 = inset_box(fraction + 0.045)
            draw.rectangle(box2, outline=(236, 222, 186), width=max(1, round(thickness_px * 0.025)))

    bead_start, bead_end = next((a, b) for a, b, key in profile if key == "bead")
    bx0, by0, bx1, by1 = inset_box(bead_start)
    band = round(thickness_px * (bead_end - bead_start))
    if style["bead"] == "pearl":
        radius = max(1.1 * scale, thickness_px * 0.080)
        step = max(2.8 * scale, round(radius * 3.2))
        for x in range(bx0 + round(radius), bx1 - round(radius) + 1, step):
            for yy in (by0 + band / 2, by1 - band / 2):
                draw.ellipse([x - radius, yy - radius, x + radius, yy + radius],
                             fill=style["bead"][1], outline=style["bead"][4], width=max(1, scale // 2))
                draw.ellipse([x - radius * 0.55, yy - radius * 0.55, x + radius * 0.15, yy + radius * 0.15],
                             fill=style["bead"][2])
        for y in range(by0 + round(radius) + band, by1 - round(radius) - band + 1, step):
            for xx in (bx0 + band / 2, bx1 - band / 2):
                draw.ellipse([xx - radius, y - radius, xx + radius, y + radius],
                             fill=style["bead"][1], outline=style["bead"][4], width=max(1, scale // 2))
                draw.ellipse([xx - radius * 0.55, y - radius * 0.55, xx + radius * 0.15, y + radius * 0.15],
                             fill=style["bead"][2])
    elif style["bead"] == "stud":
        radius = max(0.85 * scale, thickness_px * 0.042)
        step = max(3.0 * scale, round(thickness_px * 0.31))
        yy = (by0 + by1) / 2
        for x in range(bx0 + round(step * 0.7), bx1 - round(step * 0.4), step):
            for y in (yy - band * 0.17, yy + band * 0.17):
                draw.ellipse([x - radius, y - radius, x + radius, y + radius], fill=style["bead"][1])
        for y in range(by0 + round(step * 0.7), by1 - round(step * 0.4), step):
            for x in (yy - band * 0.17, yy + band * 0.17):
                draw.ellipse([x - radius, y - radius, x + radius, y + radius], fill=style["bead"][1])
    elif style["bead"] == "groove":
        inset = round(thickness_px * (bead_start + (bead_end - bead_start) * 0.46))
        draw.rectangle([x0 + inset, y0 + inset, x1 - inset, y1 - inset],
                       outline=style["bead"][4], width=max(1, round(thickness_px * 0.035)))
        box = inset_box(bead_start + (bead_end - bead_start) * 0.58)
        draw.rectangle(box, outline=style["bead"][2], width=max(1, round(thickness_px * 0.018)))

    # The concentric rings filled their whole bounding rectangles; clear the art opening.
    draw.rectangle([x0 + thickness_px, y0 + thickness_px, x1 - thickness_px, y1 - thickness_px],
                   fill=(0, 0, 0, 0))

    if style_index == 1:
        radius = thickness_px * 0.20
        for cx, cy in ((x0 + thickness_px * 0.36, y0 + thickness_px * 0.36),
                        (x1 - thickness_px * 0.36, y0 + thickness_px * 0.36),
                        (x0 + thickness_px * 0.36, y1 - thickness_px * 0.36),
                        (x1 - thickness_px * 0.36, y1 - thickness_px * 0.36)):
            _rosette(draw, cx, cy, radius,
                     (style["bead"][4], style["bead"][1], style["main"][1], style["outer"][4]))

    if style_index in (0, 3):
        radius = thickness_px * 0.10
        for cx, cy in ((x0 + thickness_px * 0.25, y0 + thickness_px * 0.25),
                        (x1 - thickness_px * 0.25, y0 + thickness_px * 0.25),
                        (x0 + thickness_px * 0.25, y1 - thickness_px * 0.25),
                        (x1 - thickness_px * 0.25, y1 - thickness_px * 0.25)):
            draw.ellipse([cx - radius, cy - radius, cx + radius, cy + radius], fill=style["main"][0])
            pin = radius * 0.45
            draw.ellipse([cx - pin, cy - pin, cx + pin, cy + pin], fill=style["outer"][4])

    if style_index == 0:
        # Carved dentils along the main gilded band.
        notch = thickness_px * 0.11
        step = thickness_px * 0.48
        band_lo, band_hi = inset_box(0.22), inset_box(0.56)
        for x in range(band_lo[0] + round(thickness_px * 0.55),
                       band_lo[2] - round(thickness_px * 0.45), round(step)):
            draw.rectangle([x, band_lo[1], x + notch, band_hi[1]], fill=style["main"][4])
            draw.rectangle([x, band_hi[3], x + notch, band_lo[3]], fill=style["main"][4])
        for y in range(band_lo[1] + round(thickness_px * 0.55),
                       band_lo[3] - round(thickness_px * 0.45), round(step)):
            draw.rectangle([band_lo[0], y, band_hi[0], y + notch], fill=style["main"][4])
            draw.rectangle([band_hi[2], y, band_lo[2], y + notch], fill=style["main"][4])

    # Contact shadow cast by the frame onto the painting.
    ix0, iy0, ix1, iy1 = x0 + thickness_px, y0 + thickness_px, x1 - thickness_px, y1 - thickness_px
    shade = round(thickness_px * 0.11)
    for i in range(shade):
        alpha = int(95 * (1 - i / max(1, shade)))
        color = (12, 8, 5, alpha)
        draw.line([(ix0 + i, iy0 + i), (ix1 - i, iy0 + i)], fill=color, width=1)
        draw.line([(ix0 + i, iy0 + i), (ix0 + i, iy1 - i)], fill=color, width=1)

    return layer.resize((layer_width, layer_height), Image.Resampling.LANCZOS)


def _backing_color(image: Image.Image):
    rgba = np.asarray(image.convert("RGBA"))
    opaque = rgba[rgba[..., 3] > 200][:, :3]
    if len(opaque) == 0:
        return (34, 26, 20, 255)
    color = np.median(opaque, axis=0)
    return (int(color[0]), int(color[1]), int(color[2]), 255)


def draw_slot(canvas: Image.Image, rect, art: Image.Image, style_index: int):
    """Fit a clean painting and its own frame, centred in one panel cell."""
    cx, cy, cw, ch = rect
    thickness = frame_thickness(cw, ch)
    margin = max(9, round(min(cw, ch) * 0.030))
    inner_w = cw - margin * 2 - thickness * 2
    inner_h = ch - margin * 2 - thickness * 2
    if inner_w < 24 or inner_h < 24:
        raise RuntimeError("Panel cell is too small for a frame and portrait")
    art = art.convert("RGBA")
    fit = ImageOps.contain(art, (inner_w, inner_h), Image.Resampling.LANCZOS)

    outer_w = fit.width + thickness * 2
    outer_h = fit.height + thickness * 2
    frame_x = cx + (cw - outer_w) // 2
    frame_y = cy + (ch - outer_h) // 2
    art_x = frame_x + thickness
    art_y = frame_y + thickness

    # An opaque canvas under the art hides transparent holes in the source
    # textures; it is exactly the painting rectangle, not a panel-sized backdrop.
    backed = Image.new("RGBA", fit.size, _backing_color(fit))
    backed.alpha_composite(fit)
    canvas.alpha_composite(backed, (art_x, art_y))

    layer = render_frame_layer(fit.width, fit.height, thickness, style_index)
    canvas.alpha_composite(layer, (frame_x - FRAME_PAD, frame_y - FRAME_PAD))
    return thickness
