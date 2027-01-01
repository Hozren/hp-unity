#!/usr/bin/env python3
"""Paint crisp FrontEnd checkboxes, slider parts and save-slot frames.

The FrontEnd buttons deliberately use the original ready-made 128x64 game art
from Unity/Assets/Scripts/Player/Resources/FrontEnd (buttonUp.png,
buttonDown.png).  Our generated button plates looked foreign and had stripe
artifacts, so this script no longer writes buttonUp, buttonDown or buttonHover.
The remaining controls are drawn from geometry at 4x supersampling, so their
bevels, borders and check marks stay crisp at 1080p and above.
"""

from __future__ import annotations

import argparse
import math
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont


ROOT = Path(__file__).resolve().parents[1]
UIHD = ROOT / "Unity/Assets/StreamingAssets/UIHD/FrontEnd"
PREVIEW = ROOT / "Verification/UiControls/control-assets-preview.png"
SS = 4


def rgb(value: tuple[int, int, int]) -> np.ndarray:
    return np.array(value, dtype=np.float32)


def paint_button(style: str) -> Image.Image:
    """Draw a 512x256 button plate (4x logical 128x64) at 4x supersampling."""
    width, height = 512, 256
    w, h = width * SS, height * SS
    y = (np.arange(h, dtype=np.float32) + 0.5)[:, None] / SS
    yr = y[:, 0]
    x = (np.arange(w, dtype=np.float32) + 0.5)[None, :] / SS
    xr = x[0]

    hover = style == "hover"
    pressed = style == "down"

    # Dark violet body with a soft, saturated core like the original
    # FrontEnd plates.  The body is not black: it keeps the game's magic glow.
    base_top = rgb((27, 24, 54) if not pressed else (17, 15, 35))
    base_bottom = rgb((21, 18, 42) if not pressed else (14, 12, 29))
    t = np.clip((yr - 16.0) / 197.0, 0.0, 1.0).reshape(-1, 1)[:, :, None]
    body = base_top[None, None, :] * (1.0 - t) + base_bottom[None, None, :] * t
    canvas = np.broadcast_to(body, (h, w, 3)).astype(np.float32).copy()
    dx = (x - 256.0) / 245.0
    dy = (y - 133.0) / 150.0
    glow = np.exp(-(dx * dx + dy * dy) * 1.1)
    amplitude = 1.0 if hover else (0.62 if not pressed else 0.40)
    canvas += (glow * amplitude)[:, :, None] * rgb((54, 39, 165))[None, None, :]

    # Side rails with a thin inner glint.
    rail = rgb((62, 52, 108) if hover else ((44, 37, 82) if not pressed else (32, 27, 60)))
    canvas[:, (xr >= 3.0) & (xr < 6.0), :] = rail
    canvas[:, (xr >= width - 6.0) & (xr < width - 3.0), :] = rail
    canvas[:, ((xr >= 6.0) & (xr < 8.0)) | ((xr >= width - 8.0) & (xr < width - 6.0)), :] *= 0.78

    # Top: a thin lavender glint that fades into the body over a few pixels.
    # A wide bright slab read as a separate "crystal lid", so the highlight is
    # deliberately confined to the top of the 9-slice border.
    if pressed:
        top_first, top_last, glint = (70, 59, 108), (38, 32, 66), (86, 74, 124)
    elif hover:
        top_first, top_last, glint = (132, 114, 188), (78, 64, 126), (178, 160, 234)
    else:
        top_first, top_last, glint = (116, 98, 166), (64, 53, 108), (156, 138, 212)
    bevel = (yr >= 4.0) & (yr < 16.0)
    k = np.clip((yr[bevel] - 4.0) / 12.0, 0.0, 1.0).reshape(-1, 1)[:, :, None]
    canvas[bevel] = rgb(top_first)[None, None, :] * (1.0 - k) + rgb(top_last)[None, None, :] * k
    canvas[(yr >= 2.0) & (yr < 4.0), :, :] = rgb(glint)
    fade = (yr >= 16.0) & (yr < 24.0)
    k = np.clip((yr[fade] - 16.0) / 8.0, 0.0, 1.0).reshape(-1, 1)[:, :, None]
    canvas[fade] = rgb(top_last)[None, None, :] * (1.0 - k) + base_top[None, None, :] * k

    # Bottom: a dark groove, exactly one thin violet rim (gold on hover), a
    # dark edge and the black outer line.  This keeps the 9-slice bottom crisp.
    groove = (yr >= 213.0) & (yr < 237.0)
    k = np.clip((yr[groove] - 213.0) / 24.0, 0.0, 1.0).reshape(-1, 1)[:, :, None]
    first = rgb((20, 18, 40) if not pressed else (14, 12, 28))
    last = rgb((6, 6, 11))
    canvas[groove] = first[None, None, :] * (1.0 - k) + last[None, None, :] * k
    rim = (yr >= 237.0) & (yr < 248.0)
    k = np.clip((yr[rim] - 237.0) / 11.0, 0.0, 1.0).reshape(-1, 1)[:, :, None]
    if pressed:
        rim_first, rim_last = (30, 26, 60), (40, 35, 78)
    elif hover:
        rim_first, rim_last = (58, 48, 104), (92, 74, 128)
    else:
        rim_first, rim_last = (38, 33, 76), (56, 50, 108)
    canvas[rim] = rgb(rim_first)[None, None, :] * (1.0 - k) + rgb(rim_last)[None, None, :] * k
    if hover:
        canvas[(yr >= 245.0) & (yr < 247.0), :, :] = rgb((188, 150, 82))
    canvas[(yr >= 248.0) & (yr < 252.0), :, :] = rgb((20, 18, 40) if not pressed else (15, 14, 30))
    canvas[(yr >= 252.0), :, :] = rgb((7, 7, 13))

    # Black outer edge.
    canvas[:, (xr < 2.0) | (xr >= width - 2.0), :] = rgb((8, 8, 15))
    canvas = np.clip(canvas, 0, 255).astype(np.uint8)
    image = Image.fromarray(canvas, "RGB").resize((width, height), Image.Resampling.LANCZOS)
    return image.convert("RGBA")


def paint_checkbox(checked: bool) -> Image.Image:
    """Draw a transparent 96x96 checkbox, displayed at 24x24 logical pixels."""
    size = 96
    canvas = Image.new("RGBA", (size * SS, size * SS), (0, 0, 0, 0))
    draw = ImageDraw.Draw(canvas)

    def box(values: tuple[float, float, float, float]) -> tuple[int, int, int, int]:
        return tuple(int(round(value * SS)) for value in values)

    # Soft contact shadow, then the gold rim and the recessed brown face.
    draw.rounded_rectangle(box((4, 5, 92, 94)), radius=13 * SS, fill=(0, 0, 0, 105))
    draw.rounded_rectangle(box((2, 2, 94, 94)), radius=13 * SS, fill=(204, 167, 98, 255))
    draw.rounded_rectangle(box((3, 3, 93, 93)), radius=12 * SS, outline=(242, 216, 158, 210), width=max(1, SS))
    draw.rounded_rectangle(box((8, 8, 88, 88)), radius=9 * SS, fill=(25, 20, 14, 255))

    face = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    face_draw = ImageDraw.Draw(face)
    top = (84, 65, 39, 255) if checked else (66, 52, 32, 255)
    bottom = (44, 33, 19, 255)
    for yy in range(8 * SS, 89 * SS):
        t = (yy - 8 * SS) / max(1, 80 * SS)
        color = tuple(int(top[i] * (1 - t) + bottom[i] * t) for i in range(3)) + (255,)
        face_draw.line((8 * SS, yy, 88 * SS, yy), fill=color)
    mask = Image.new("L", canvas.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle(box((8, 8, 88, 88)), radius=9 * SS, fill=255)
    canvas.alpha_composite(Image.composite(face, Image.new("RGBA", canvas.size), mask))

    draw = ImageDraw.Draw(canvas)
    draw.rounded_rectangle(box((8, 8, 88, 88)), radius=9 * SS, outline=(15, 12, 9, 230), width=2 * SS)
    draw.rounded_rectangle(box((11, 11, 85, 85)), radius=6 * SS, outline=(131, 99, 57, 120), width=SS)
    if checked:
        points = [box((24, 49, 0, 0))[:2], box((42, 67, 0, 0))[:2], box((73, 30, 0, 0))[:2]]
        draw.line(points, fill=(35, 25, 12, 230), width=18 * SS, joint="curve")
        draw.line(points, fill=(255, 241, 201, 255), width=11 * SS, joint="curve")
        for point in points:
            draw.ellipse((point[0] - 5 * SS, point[1] - 5 * SS, point[0] + 5 * SS, point[1] + 5 * SS),
                         fill=(255, 241, 201, 255))
    return canvas.resize((size, size), Image.Resampling.LANCZOS)


def paint_slider() -> Image.Image:
    """Draw the 700x64 slider bar, displayed as 175x16 logical pixels."""
    width, height = 700, 64
    w, h = width * SS, height * SS
    image = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)

    def box(x0: float, y0: float, x1: float, y1: float) -> tuple[int, int, int, int]:
        return tuple(int(round(value * SS)) for value in (x0, y0, x1, y1))

    draw.rounded_rectangle(box(1, 2, 700, 64), radius=10 * SS, fill=(0, 0, 0, 112))
    draw.rounded_rectangle(box(0, 0, 700, 63), radius=10 * SS, fill=(15, 14, 12, 255))
    draw.rounded_rectangle(box(3, 3, 697, 60), radius=8 * SS, fill=(142, 104, 56, 255))
    draw.rounded_rectangle(box(4, 4, 696, 59), radius=7 * SS, outline=(223, 174, 94, 210), width=SS)
    draw.rounded_rectangle(box(8, 8, 692, 55), radius=5 * SS, fill=(24, 20, 12, 255))

    track = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    track_draw = ImageDraw.Draw(track)
    top = (139, 229, 59)
    bottom = (27, 143, 31)
    for yy in range(16 * SS, 48 * SS):
        t = (yy - 16 * SS) / max(1, 32 * SS - 1)
        color = tuple(int(top[i] * (1 - t) + bottom[i] * t) for i in range(3)) + (255,)
        track_draw.line((11 * SS, yy, 689 * SS, yy), fill=color)
    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).rounded_rectangle(box(11, 16, 689, 47), radius=3 * SS, fill=255)
    image.alpha_composite(Image.composite(track, Image.new("RGBA", (w, h)), mask))

    draw = ImageDraw.Draw(image)
    draw.rounded_rectangle(box(11, 16, 689, 47), radius=3 * SS, outline=(11, 72, 20, 210), width=2 * SS)
    draw.rounded_rectangle(box(15, 18, 685, 21), radius=2 * SS, fill=(211, 255, 166, 195))
    draw.rounded_rectangle(box(15, 42, 685, 45), radius=2 * SS, fill=(14, 97, 23, 170))
    return image.resize((width, height), Image.Resampling.LANCZOS)


def paint_knob() -> Image.Image:
    """Draw the 52x80 slider knob, displayed as 13x20 logical pixels."""
    width, height = 52, 80
    w, h = width * SS, height * SS
    image = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)

    def box(x0: float, y0: float, x1: float, y1: float) -> tuple[int, int, int, int]:
        return tuple(int(round(value * SS)) for value in (x0, y0, x1, y1))

    draw.rounded_rectangle(box(2, 3, 51, 80), radius=9 * SS, fill=(0, 0, 0, 120))
    draw.rounded_rectangle(box(1, 1, 51, 78), radius=8 * SS, fill=(19, 16, 12, 255))
    draw.rounded_rectangle(box(4, 4, 48, 75), radius=6 * SS, fill=(164, 117, 58, 255))

    face = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    face_draw = ImageDraw.Draw(face)
    for yy in range(11 * SS, 69 * SS):
        t = (yy - 11 * SS) / max(1, 58 * SS - 1)
        top, bottom = (198, 148, 79), (86, 59, 29)
        color = tuple(int(top[i] * (1 - t) + bottom[i] * t) for i in range(3)) + (255,)
        face_draw.line((11 * SS, yy, 41 * SS, yy), fill=color)
    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).rounded_rectangle(box(11, 11, 41, 68), radius=4 * SS, fill=255)
    image.alpha_composite(Image.composite(face, Image.new("RGBA", (w, h)), mask))

    draw = ImageDraw.Draw(image)
    draw.rounded_rectangle(box(4, 4, 48, 75), radius=6 * SS, outline=(242, 203, 129, 200), width=SS)
    draw.rounded_rectangle(box(11, 11, 41, 68), radius=4 * SS, outline=(52, 36, 18, 220), width=SS)
    draw.rounded_rectangle(box(18, 16, 34, 62), radius=3 * SS, fill=(74, 50, 25, 150))
    draw.line((26 * SS, 20 * SS, 26 * SS, 58 * SS), fill=(211, 168, 96, 160), width=SS)
    draw.rounded_rectangle(box(8, 14, 11, 66), radius=1 * SS, fill=(255, 224, 160, 95))
    return image.resize((width, height), Image.Resampling.LANCZOS)


def paint_slot_frame(pressed: bool) -> Image.Image:
    """Draw the 672x612 save-slot frame, displayed as 168x153 logical pixels.

    The in-game card draws a preview and a dark info strip over the interior,
    so the visible part is the outer stone border and its carved frieze.
    """
    width, height = 672, 612
    w, h = width * SS, height * SS
    # 4 target pixels per logical pixel, then SS supersampling on top.
    scale = 4.0 * SS
    x = (np.arange(w, dtype=np.float32) + 0.5)[None, :] / scale
    y = (np.arange(h, dtype=np.float32) + 0.5)[:, None] / scale
    canvas = np.zeros((h, w, 3), dtype=np.float32)
    t = np.clip((y - 10.0) / 133.0, 0.0, 1.0)
    canvas[:] = (np.array((23, 31, 56), np.float32)[None, None, :] * (1.0 - t[:, :, None])
                 + np.array((7, 9, 20), np.float32)[None, None, :] * t[:, :, None])

    def band(x0, y0, x1, y1, first, last, vertical=True):
        mask = (x >= x0) & (x < x1) & (y >= y0) & (y < y1)
        if vertical:
            k = np.clip((y - y0) / max(1e-6, y1 - y0), 0.0, 1.0)
        else:
            k = np.clip((x - x0) / max(1e-6, x1 - x0), 0.0, 1.0)
        k = np.broadcast_to(k, (h, w))
        first_arr = np.array(first, np.float32)
        last_arr = np.array(last, np.float32)
        canvas[mask] = first_arr[None, :] * (1.0 - k[mask, None]) + last_arr[None, :] * k[mask, None]

    # Black outer edge around the carved stone.
    canvas[(x < 1.2) | (x >= 166.8) | (y < 1.2) | (y >= 151.8)] = (5, 7, 11)
    # Stone frame: lighter top, darker bottom, side bevels.
    band(1.2, 1.2, 166.8, 8.6, (151, 190, 197), (64, 96, 104))
    band(1.2, 144.4, 166.8, 151.8, (88, 122, 130), (34, 53, 61))
    band(1.2, 8.6, 8.6, 144.4, (118, 158, 165), (52, 80, 88), vertical=False)
    band(159.4, 8.6, 166.8, 144.4, (54, 82, 90), (106, 144, 152), vertical=False)

    # Carved frieze: repeated dark slots along the top and bottom stone bands.
    for index in range(15):
        left = 10.0 + index * 10.6
        if left + 2.6 > 160.0:
            break
        if index % 3 == 2:
            canvas[(x >= left) & (x < left + 2.6) & (y >= 3.2) & (y < 5.8)] = (25, 39, 45)
            canvas[(x >= left) & (x < left + 2.6) & (y >= 145.8) & (y < 148.4)] = (17, 29, 35)
        else:
            canvas[(x >= left) & (x < left + 2.6) & (y >= 3.0) & (y < 6.8)] = (25, 39, 45)
            canvas[(x >= left) & (x < left + 2.6) & (y >= 145.0) & (y < 148.8)] = (17, 29, 35)
            canvas[(x >= left + 3.4) & (x < left + 4.2) & (y >= 3.6) & (y < 6.2)] = (116, 154, 161)
    # Side rivets.
    for index in range(7):
        center = 17.0 + index * 19.0
        r2 = (x - 4.9) ** 2 + (y - center) ** 2
        canvas[r2 < 1.15] = (141, 180, 188)
        canvas[(r2 >= 1.15) & (r2 < 1.95)] = (30, 46, 54)
        r2 = (x - 163.1) ** 2 + (y - center) ** 2
        canvas[r2 < 1.15] = (124, 162, 170)
        canvas[(r2 >= 1.15) & (r2 < 1.95)] = (26, 41, 49)

    # Corner blocks and their small gold-toned inset.
    for cx, fill in ((0.0, (72, 104, 112)), (160.0, (58, 88, 96))):
        canvas[(x >= cx + 1.2) & (x < cx + 8.6) & (y >= 1.2) & (y < 8.6)] = fill
        canvas[(x >= cx + 1.2) & (x < cx + 8.6) & (y >= 144.4) & (y < 151.8)] = (46, 70, 78)
        canvas[(x >= cx + 3.6) & (x < cx + 6.2) & (y >= 3.6) & (y < 6.2)] = (168, 143, 96)
        canvas[(x >= cx + 3.6) & (x < cx + 6.2) & (y >= 146.8) & (y < 149.4)] = (132, 110, 72)

    # Inner shadow, a thin warm inner line, and a dark edge into the interior.
    inner = (x >= 8.6) & (x < 10.6) & (y >= 8.6) & (y < 144.4) | \
            (y >= 8.6) & (y < 10.6) & (x >= 8.6) & (x < 159.4) | \
            (y >= 142.4) & (y < 144.4) & (x >= 8.6) & (x < 159.4) | \
            (x >= 157.4) & (x < 159.4) & (y >= 8.6) & (y < 144.4)
    canvas[inner] = (10, 13, 20)
    line = (x >= 9.6) & (x < 10.4) & (y >= 9.6) & (y < 143.4) | \
           (y >= 9.6) & (y < 10.4) & (x >= 9.6) & (x < 158.4) | \
           (y >= 142.6) & (y < 143.4) & (x >= 9.6) & (x < 158.4) | \
           (x >= 157.6) & (x < 158.4) & (y >= 9.6) & (y < 143.4)
    canvas[line] = (126, 104, 68) if not pressed else (92, 76, 52)
    if pressed:
        canvas *= 0.82
    image = Image.fromarray(np.clip(canvas, 0, 255).astype(np.uint8), "RGB")
    return image.resize((width, height), Image.Resampling.LANCZOS).convert("RGBA")


def save_preview(images: dict[str, Image.Image]) -> None:
    PREVIEW.parent.mkdir(parents=True, exist_ok=True)
    sheet = Image.new("RGBA", (1320, 1340), (21, 22, 37, 255))
    draw = ImageDraw.Draw(sheet)
    try:
        font = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 20)
    except OSError:
        font = ImageFont.load_default()
    draw.text((24, 16), "FrontEnd controls - original buttons + redrawn checkbox/slider/frames", font=font, fill=(242, 222, 164))
    button_dir = ROOT / "Unity/Assets/Scripts/Player/Resources/FrontEnd"
    button_up = Image.open(button_dir / "buttonUp.png").convert("RGBA")
    button_down = Image.open(button_dir / "buttonDown.png").convert("RGBA")
    draw.text((24, 52), "buttonUp - original game asset, used as-is", font=font, fill=(210, 214, 232))
    sheet.alpha_composite(button_up.resize((512, 256), Image.Resampling.LANCZOS), (24, 82))
    draw.text((570, 52), "buttonHover", font=font, fill=(210, 214, 232))
    draw.text((570, 82), "not generated: uses buttonUp", font=font, fill=(160, 170, 198))
    draw.text((24, 380), "buttonDown - original game asset, used as-is", font=font, fill=(210, 214, 232))
    sheet.alpha_composite(button_down.resize((512, 256), Image.Resampling.LANCZOS), (24, 410))
    draw.text((570, 380), "CheckBoxOff", font=font, fill=(210, 214, 232))
    sheet.alpha_composite(images["CheckBoxOff"].resize((144, 144), Image.Resampling.LANCZOS), (570, 410))
    draw.text((746, 380), "CheckBoxOn", font=font, fill=(210, 214, 232))
    sheet.alpha_composite(images["CheckBoxOn"].resize((144, 144), Image.Resampling.LANCZOS), (746, 410))
    draw.text((24, 700), "HP2Slider", font=font, fill=(210, 214, 232))
    sheet.alpha_composite(images["HP2Slider"].resize((700, 64), Image.Resampling.LANCZOS), (24, 730))
    draw.text((746, 690), "HP2SliderKnob", font=font, fill=(210, 214, 232))
    sheet.alpha_composite(images["HP2SliderKnob"].resize((78, 120), Image.Resampling.LANCZOS), (746, 720))
    draw.text((24, 850), "Buttons are the ready-made original 128x64 game textures; checkboxes are 96x96 RGBA at a 24x24 layout.", font=font, fill=(160, 170, 198))
    draw.text((24, 882), "Slider assets are 4x logical 175x16 and 13x20, so they are no longer stretched to the wrong aspect.", font=font, fill=(160, 170, 198))
    draw.text((24, 930), "buttonThumbUp / buttonThumbDown - save-slot frame at 4x logical 168x153", font=font, fill=(210, 214, 232))
    sheet.alpha_composite(images["buttonThumbUp"].resize((336, 306), Image.Resampling.LANCZOS), (24, 964))
    sheet.alpha_composite(images["buttonThumbDown"].resize((336, 306), Image.Resampling.LANCZOS), (386, 964))
    draw.text((24, 1290), "The preview and info strip cover the frame interior in game, leaving the border and frieze.", font=font, fill=(160, 170, 198))
    sheet.convert("RGB").save(PREVIEW, optimize=True)
    print("preview", PREVIEW)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=UIHD, help="target directory for the PNG assets")
    parser.add_argument("--preview", action="store_true", help="also write a contact sheet")
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    images = {
        "CheckBoxOff": paint_checkbox(False),
        "CheckBoxOn": paint_checkbox(True),
        "HP2Slider": paint_slider(),
        "HP2SliderKnob": paint_knob(),
        "buttonThumbUp": paint_slot_frame(False),
        "buttonThumbDown": paint_slot_frame(True),
    }
    for name, image in images.items():
        target = args.out / f"{name}.png"
        image.save(target, optimize=True)
        print(name, image.size, target)
    if args.preview:
        save_preview(images)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
