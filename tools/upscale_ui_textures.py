"""Build the pause/settings/folio UI HD pack with Real-ESRGAN x4plus-anime.

Low-resolution icons, badges, plates, the folio/card icons, fallback menu
tiles, the mouse cursor and the front-end settings controls are upscaled x4;
the tiny 13x12 check-box textures are resampled to x8 (AI x4 + Lanczos x2).
The already-large hgame pieces (FEBack, FETop/FEBottom, FET*/FEB* sides) are
copied at native resolution to avoid wasting memory on pixels that are already
above display resolution.

RGB uses edge bleed before the AI pass and the alpha channel is upscaled
separately (Lanczos) to avoid dark halos. A light blur tames over-sharp edges
and tiny alpha values are zeroed so runtime trimPadding finds the real bounds.
"""
import argparse
import csv
import hashlib
import json
import shutil
import subprocess
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

MENU_AI = [
    # pause menu buttons and status badges (19)
    "HP2MenuWPotion", "HP2MenuFMucus", "HP2MenuWBark", "HP2MenuJellybeans", "HP2MenuSecrets",
    "HP2GriffindorCrest", "HP2MenuChallenges", "HP2MenuWizardDuel", "HP2MenuFolioButtonIdle",
    "HP2MenuQuidditch", "HP2MenuQuit", "HP2MenuSoundOptions", "HP2Options", "HP2MenuBackToGame",
    "HP2Maps", "HP2ChallengeScore", "HP2confirmload", "HP2confirmYes", "HP2confirmYes_HighLight",
    # full-size house crests for the house-points page (replace the tiny SM sheets)
    "HP2HufflepuffCrest", "HP2RavenclawCrest", "HP2SlytherinCrest",
    # fallback menu background tiles
    "HP2TopLeft", "HP2TopMiddle", "HP2TopRight", "HP2BottomLeft", "HP2BottomMiddle", "HP2BottomRight",
    # folio/card icons, arrows and related card-UI pieces
    "HP2FolioGoldNormal", "HP2FolioGoldHilite", "HP2FolioSilverNormal", "HP2FolioSilverHilite",
    "HP2FolioBronzeNormal", "HP2FolioBronzeHilite", "HP2FolioLeftOver", "HP2FolioRightOver",
    "HP2CardFolio", "HP2GoldCardTimerEmpty", "HP2GoldCardTimerFull", "HP2MagicStrengthSlider",
    "HP2Slider", "HP2SliderBar", "HP2VendorBronzeCard", "HP2VendorSilverCard",
]
HGAME_NATIVE = ["FEBack", "FETop", "FETLeft", "FETRight", "FEBottom", "FEBLeft", "FEBRight"]
UWINDOW_AI = ["MouseCursor"]
FRONTEND_AI = [
    "Background", "buttonUp", "buttonDown", "buttonThumbUp", "buttonThumbDown",
    "CheckBoxOn", "CheckBoxOff", "HP2Slider", "HP2SliderKnob",
]
X8_NAMES = {"CheckBoxOn", "CheckBoxOff"}


def bleed(rgb, alpha, iterations=16):
    rgb = rgb.astype(np.float32)
    valid = alpha > 16
    out = rgb.copy()
    v = valid.copy()
    for _ in range(iterations):
        if v.all():
            break
        acc = np.zeros_like(out)
        cnt = np.zeros(v.shape, dtype=np.float32)
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                if dy == 0 and dx == 0:
                    continue
                sy = slice(max(0, dy), out.shape[0] + min(0, dy))
                sx = slice(max(0, dx), out.shape[1] + min(0, dx))
                ty = slice(max(0, -dy), out.shape[0] + min(0, -dy))
                tx = slice(max(0, -dx), out.shape[1] + min(0, -dx))
                vv = v[sy, sx]
                acc[ty, tx] += out[sy, sx] * vv[..., None]
                cnt[ty, tx] += vv
        fill = (~v) & (cnt > 0)
        if not fill.any():
            break
        out[fill] = acc[fill] / cnt[fill][:, None]
        v |= fill
    if not v.all():
        mean = rgb[valid].mean(axis=0) if valid.any() else np.array([128, 128, 128], dtype=np.float32)
        out[~v] = mean
    return np.clip(out + 0.5, 0, 255).astype(np.uint8)


def run_ai(exe, models, inputs, outputs):
    outputs.mkdir(parents=True, exist_ok=True)
    cmd = [
        str(exe), "-i", str(inputs), "-o", str(outputs), "-s", "4",
        "-n", "realesrgan-x4plus-anime", "-m", str(models), "-g", "0", "-j", "1:2:2",
    ]
    print("RUN", " ".join(cmd))
    subprocess.run(cmd, check=True)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--inventory", default=r"D:\repos\hp_claude\_out\ui_inventory")
    ap.add_argument("--frontend-source", default=r"D:\repos\hp_claude\hp2_campaign\Unity\Assets\Scripts\Player\Resources\FrontEnd")
    ap.add_argument("--work", default=r"D:\repos\hp_claude\_out\ui_hd")
    ap.add_argument("--output", default=r"D:\repos\hp_claude\hp2_campaign\Unity\Assets\StreamingAssets\UIHD")
    ap.add_argument("--exe", default=r"D:\repos\hp_claude\_out\upscale\realesrgan\realesrgan-ncnn-vulkan.exe")
    ap.add_argument("--models", default=r"D:\repos\hp_claude\_out\upscale\realesrgan\models")
    ap.add_argument("--manifest", default=r"D:\repos\hp_claude\hp2_campaign\Verification\UiUpscale\ui-hd-manifest.csv")
    args = ap.parse_args()

    inventory = Path(args.inventory)
    frontend_source = Path(args.frontend_source)
    work = Path(args.work)
    output = Path(args.output)
    for d in (work / "in", work / "out"):
        if d.exists():
            shutil.rmtree(d)
        d.mkdir(parents=True, exist_ok=True)
    if output.exists():
        shutil.rmtree(output)
    output.mkdir(parents=True, exist_ok=True)

    records = []
    sources = {}

    def add_source(package, name, src, factor, mode, model):
        im = Image.open(src).convert("RGBA")
        if mode == "native":
            target = output / package / (name + ".png")
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(src, target)
            records.append({
                "package": package, "texture": name, "mode": "native",
                "source_canvas": f"{im.width}x{im.height}",
                "output_canvas": f"{im.width}x{im.height}", "factor": 1, "model": "",
                "source": str(src), "output": str(target),
                "sha256": hashlib.sha256(target.read_bytes()).hexdigest(),
            })
            return
        bbox = im.getchannel("A").getbbox()
        crop = im.crop(bbox)
        arr = np.asarray(crop)
        rgb = bleed(arr[:, :, :3], arr[:, :, 3])
        key = f"{package}__{name}"
        Image.fromarray(rgb, "RGB").save(work / "in" / (key + ".png"))
        sources[key] = (im.size, bbox, crop, package, name, src, factor, mode, model)

    for name in MENU_AI:
        add_source("HP2_Menu", name, inventory / f"HP2_Menu__{name}.png", 4, "ai4", "realesrgan-x4plus-anime")
    for name in HGAME_NATIVE:
        add_source("hgame", name, inventory / f"hgame__{name}.png", 1, "native", "")
    for name in UWINDOW_AI:
        add_source("UWindow", name, inventory / f"UWindow__{name}.png", 4, "ai4", "realesrgan-x4plus-anime")
    for name in FRONTEND_AI:
        factor = 8 if name in X8_NAMES else 4
        add_source("FrontEnd", name, frontend_source / (name + ".png"), factor,
                   "ai4+lanczos2" if factor == 8 else "ai4", "realesrgan-x4plus-anime")

    run_ai(Path(args.exe), Path(args.models), work / "in", work / "out")

    for key, (canvas, bbox, crop, package, name, src, factor, mode, model) in sources.items():
        rgb_ai = Image.open(work / "out" / (key + ".png")).convert("RGB")
        rgb_ai = rgb_ai.resize((crop.width * factor, crop.height * factor), Image.Resampling.LANCZOS)
        rgb_ai = rgb_ai.filter(ImageFilter.GaussianBlur(0.5 if factor == 8 else 0.3))
        alpha = crop.getchannel("A").resize((crop.width * factor, crop.height * factor), Image.Resampling.LANCZOS)
        alpha = alpha.filter(ImageFilter.GaussianBlur(1.0 if factor == 8 else 0.6))
        a = np.asarray(alpha, dtype=np.uint8).copy()
        a[a < 8] = 0
        alpha = Image.fromarray(a, "L")
        full = Image.new("RGBA", (canvas[0] * factor, canvas[1] * factor), (0, 0, 0, 0))
        rgba = rgb_ai.convert("RGBA")
        rgba.putalpha(alpha)
        full.paste(rgba, (bbox[0] * factor, bbox[1] * factor))
        target = output / package / (name + ".png")
        target.parent.mkdir(parents=True, exist_ok=True)
        full.save(target)
        records.append({
            "package": package, "texture": name, "mode": mode,
            "source_canvas": f"{canvas[0]}x{canvas[1]}",
            "output_canvas": f"{full.width}x{full.height}",
            "factor": factor, "model": model,
            "source": str(src), "output": str(target),
            "sha256": hashlib.sha256(target.read_bytes()).hexdigest(),
        })

    manifest = Path(args.manifest)
    manifest.parent.mkdir(parents=True, exist_ok=True)
    with manifest.open("w", newline="", encoding="utf-8-sig") as f:
        w = csv.DictWriter(f, fieldnames=list(records[0].keys()))
        w.writeheader()
        w.writerows(records)
    print(json.dumps({"textures": len(records),
                      "ai": sum(1 for r in records if r["mode"] != "native"),
                      "native": sum(1 for r in records if r["mode"] == "native")}, ensure_ascii=False))


if __name__ == "__main__":
    main()
