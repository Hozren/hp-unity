"""Upscale only chest and cauldron skin textures x4 for TexturesHD.

The four chests and four cauldrons without an existing HD override are
processed with Real-ESRGAN x4plus. RGB is tone-matched to the source exactly
like assemble_texture_upscale.py; alpha is restored from the original
opaque/masked dumps with Lanczos. HermioneCauldron already has x4 overrides
and is intentionally not touched by this script.
"""
from __future__ import annotations

import argparse
import csv
import hashlib
import shutil
import struct
import subprocess
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]
VERIFY = ROOT / "Verification" / "ChestAndCauldronTextures"
RAW = VERIFY / "raw"
STREAMING = ROOT / "Unity" / "Assets" / "StreamingAssets" / "TexturesHD"

# Only the eight textures that had no HD override before this pass.
ITEMS = [
    ("chest", "HPModels", "skwoodchestTex0"),
    ("chest", "HPModels", "skbronzechestTex0"),
    ("chest", "HPModels", "skgoldchestTex0"),
    ("chest", "HPModels", "skironchestTex0"),
    ("cauldron", "HPModels", "skbronzecauldronTex0"),
    ("cauldron", "HProps", "skCauldronSmallTex0"),
    ("cauldron", "HProps", "skCauldronStudentTex0"),
    ("cauldron", "HProps", "skCauldronTeacherTex0"),
]


def load_raw(path: Path) -> Image.Image:
    data = path.read_bytes()
    width, height = struct.unpack_from("<ii", data, 0)
    pixels = data[8:]
    if len(pixels) != width * height * 4:
        raise ValueError(f"{path}: expected {width}x{height}x4 bytes, got {len(pixels)}")
    return Image.frombytes("RGBA", (width, height), pixels)


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def run_ai(exe: Path, models: Path, inputs: Path, outputs: Path) -> None:
    cmd = [
        str(exe), "-i", str(inputs), "-o", str(outputs), "-s", "4",
        "-n", "realesrgan-x4plus", "-m", str(models), "-g", "0", "-j", "1:2:2",
    ]
    print("RUN", " ".join(cmd), flush=True)
    subprocess.run(cmd, check=True)


def over_grey(image: Image.Image) -> Image.Image:
    tile = Image.new("RGBA", image.size, (70, 70, 74, 255))
    tile.alpha_composite(image.convert("RGBA"))
    return tile.convert("RGB")


def make_preview() -> None:
    cell_w, cell_h = 405, 245
    cols, rows = 4, 2
    sheet = Image.new("RGB", (cols * cell_w, rows * cell_h), (28, 28, 30))
    draw = ImageDraw.Draw(sheet)
    try:
        font = ImageFont.truetype(r"C:\Windows\Fonts\arial.ttf", 16)
        small = ImageFont.truetype(r"C:\Windows\Fonts\arial.ttf", 12)
    except OSError:
        font = ImageFont.load_default()
        small = font
    for i, (_category, package, name) in enumerate(ITEMS):
        # Show both in the runtime/game orientation: raw dumps are opposite to
        # what SetPixelData displays, while HD files are already runtime-oriented.
        original = over_grey(load_raw(RAW / (name + ".rgba")).transpose(Image.Transpose.FLIP_TOP_BOTTOM))
        hd_path = STREAMING / package / ("Skins." + name + ".png")
        hd = over_grey(Image.open(hd_path))
        original = original.resize((180, 180), Image.Resampling.NEAREST)
        hd = hd.resize((180, 180), Image.Resampling.LANCZOS)
        x = (i % cols) * cell_w
        y = (i // cols) * cell_h
        draw.text((x + 10, y + 6), name, fill=(240, 240, 240), font=font)
        draw.text((x + 10, y + 26), "original", fill=(170, 170, 176), font=small)
        draw.text((x + 205, y + 26), "x4 Real-ESRGAN", fill=(170, 170, 176), font=small)
        sheet.paste(original, (x + 10, y + 44))
        sheet.paste(hd, (x + 205, y + 44))
    sheet.save(VERIFY / "hd-contact-sheet.png")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--exe", default=r"D:\repos\hp_claude\_out\upscale\realesrgan\realesrgan-ncnn-vulkan.exe")
    parser.add_argument("--models", default=r"D:\repos\hp_claude\_out\upscale\realesrgan\models")
    parser.add_argument("--work", default=r"D:\repos\hp_claude\_out\chest_cauldron_hd")
    parser.add_argument("--force", action="store_true", help="overwrite existing HD targets")
    args = parser.parse_args()

    work = Path(args.work)
    inputs = work / "input"
    outputs = work / "ai_out"
    for directory in (inputs, outputs):
        if directory.exists():
            shutil.rmtree(directory)
        directory.mkdir(parents=True, exist_ok=True)

    for _category, _package, name in ITEMS:
        image = load_raw(RAW / (name + ".rgba"))
        image.convert("RGB").save(inputs / (name + ".png"))

    run_ai(Path(args.exe), Path(args.models), inputs, outputs)

    rows = []
    for category, package, name in ITEMS:
        source = load_raw(RAW / (name + ".rgba"))
        masked_source = load_raw(RAW / (name + "_m.rgba"))
        expected = (source.width * 4, source.height * 4)
        ai_path = outputs / (name + ".png")
        with Image.open(ai_path) as ai_image:
            rgb = ai_image.convert("RGB")
        if rgb.size != expected:
            raise SystemExit(f"{name}: expected {expected}, got {rgb.size}")

        # Tone-match each channel to the original, as the world-texture pipeline does.
        src_rgb = source.convert("RGB").resize(expected, Image.Resampling.LANCZOS)
        ai_array = np.asarray(rgb, dtype=np.float32)
        src_array = np.asarray(src_rgb, dtype=np.float32)
        for channel in range(3):
            ai_mean = float(ai_array[..., channel].mean())
            ai_std = float(ai_array[..., channel].std())
            src_mean = float(src_array[..., channel].mean())
            src_std = float(src_array[..., channel].std())
            if ai_std > 1e-3:
                ai_array[..., channel] = (
                    (ai_array[..., channel] - ai_mean) * (src_std / ai_std) + src_mean
                )
        rgb = Image.fromarray(np.clip(ai_array + 0.5, 0, 255).astype(np.uint8), "RGB")
        # TextureSourceExport saves through Texture2D.SetPixelData -> EncodeToPNG,
        # so HD overrides must use the same vertical orientation as the runtime
        # original (the raw SurfaceTextures.Read buffer is opposite to PNG rows).
        rgb = rgb.transpose(Image.Transpose.FLIP_TOP_BOTTOM)

        targets = [
            ("opaque", STREAMING / package / ("Skins." + name + ".png"), source),
            ("masked", STREAMING / package / ("Skins." + name + "_m.png"), masked_source),
        ]
        for variant, target, alpha_source in targets:
            if target.exists() and not args.force:
                raise SystemExit(f"refusing to overwrite {target}; pass --force")
        for variant, target, alpha_source in targets:
            target.parent.mkdir(parents=True, exist_ok=True)
            result = rgb.copy()
            result.putalpha(alpha_source.getchannel("A").resize(expected, Image.Resampling.LANCZOS))
            result.save(target, format="PNG")
            rows.append({
                "category": category, "texture": name, "package": package, "scale": 4,
                "model": "realesrgan-x4plus", "variant": variant,
                "source_size": f"{source.width}x{source.height}",
                "output_size": f"{expected[0]}x{expected[1]}",
                "target": str(target.relative_to(ROOT)).replace("\\", "/"),
                "orientation": "runtime (vertical flip of raw SurfaceTextures dump)",
                "sha256": sha256(target),
            })

    manifest = VERIFY / "hd-manifest.csv"
    with manifest.open("w", newline="", encoding="utf-8-sig") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0].keys()))
        writer.writeheader()
        writer.writerows(rows)
    make_preview()
    print(f"wrote {len(rows)} HD files; manifest: {manifest}")


if __name__ == "__main__":
    main()
