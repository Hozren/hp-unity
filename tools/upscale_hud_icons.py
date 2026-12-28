"""Upscale the remaining HUD icon textures with Real-ESRGAN x4plus-anime.

Sources come from tools/hud_inventory (exported by
Unity/Assets/Editor/HudTextureInventory.cs). The script only writes the named
textures and appends/updates their rows in the UI-HD manifest, so the existing
pause-menu HD pack stays untouched.

RGB uses edge bleed before the AI pass and alpha is upscaled separately with
Lanczos (same recipe as tools/upscale_ui_textures.py).
"""
import argparse
import csv
import hashlib
import json
import shutil
import subprocess
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter, ImageOps

NAMES = [
    "HP2Bicorn", "HP2boomslang", "HP2StarCounter", "HP2BigChallengeScore",
    "HP2EnemyHealthAragog", "HP2EnemyHealthBasilisk", "HP2EnemyHealthEmpty",
    "HP2EnemyHealthPeeves", "HP2EnemyHealthWizard",
    "HP2HealthBorder", "HP2HealthOrangeInside",
    "HP2_QuidBarEmpty", "HP2_QuidBarFull", "HP2_QuidBarGryf", "HP2_QuidBarHuff",
    "HP2_QuidBarRave", "HP2_QuidBarSlyth", "HP2QuidditchBarWhite",
    "HP2GriffindorCrestSm", "HP2HufflepuffCrestSm", "HP2RavenclawCrestSm", "HP2SlytherinCrestSm",
    "HP2Nimbus2001", "HP2QuidditchArmor", "HP2VendorBarLeft", "HP2VendorBarRight",
    "HP2VendorFMucus", "HP2VendorWBark", "HP2VendorWizDuel",
    "HP2SpellExpelliarmus", "HP2SpellExpelliarmusSelect",
    "HP2SpellMimblewimble", "HP2SpellMimbleWimbleSelect",
    "HP2SpellRictusempra", "HP2SpellRictusempraSelect",
]
FACTOR = 4
MODEL = "realesrgan-x4plus-anime"
# SnitchLeague.DrawScore draws these four with GUI.DrawTexture (no UV flip),
# unlike the rest of the HUD icons that go through DrawIcon. Keep them upright
# for that direct path.
DIRECT_DRAW = {"HP2GriffindorCrestSm", "HP2HufflepuffCrestSm", "HP2RavenclawCrestSm", "HP2SlytherinCrestSm"}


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
        "-n", MODEL, "-m", str(models), "-g", "0", "-j", "1:2:2",
    ]
    print("RUN", " ".join(cmd), flush=True)
    subprocess.run(cmd, check=True)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--inventory", default=r"D:\repos\hp_claude\_out\hud_inventory")
    ap.add_argument("--work", default=r"D:\repos\hp_claude\_out\hud_icons")
    ap.add_argument("--output", default=r"D:\repos\hp_claude\hp2_campaign\Unity\Assets\StreamingAssets\UIHD")
    ap.add_argument("--exe", default=r"D:\repos\hp_claude\_out\upscale\realesrgan\realesrgan-ncnn-vulkan.exe")
    ap.add_argument("--models", default=r"D:\repos\hp_claude\_out\upscale\realesrgan\models")
    ap.add_argument("--manifest", default=r"D:\repos\hp_claude\hp2_campaign\Verification\UiUpscale\ui-hd-manifest.csv")
    args = ap.parse_args()

    inventory = Path(args.inventory)
    work = Path(args.work)
    output = Path(args.output)
    for d in (work / "in", work / "out"):
        if d.exists():
            shutil.rmtree(d)
        d.mkdir(parents=True, exist_ok=True)

    sources = {}
    for name in NAMES:
        src = inventory / f"HP2_Menu__{name}.png"
        if not src.exists():
            raise SystemExit(f"missing HUD source: {src}")
        target = output / "HP2_Menu" / (name + ".png")
        if target.exists():
            raise SystemExit(f"refusing to overwrite existing HD texture: {target}")
        im = Image.open(src).convert("RGBA")
        bbox = im.getchannel("A").getbbox()
        crop = im.crop(bbox)
        arr = np.asarray(crop)
        rgb = bleed(arr[:, :, :3], arr[:, :, 3])
        Image.fromarray(rgb, "RGB").save(work / "in" / (name + ".png"))
        sources[name] = (im.size, bbox, crop, src)

    run_ai(Path(args.exe), Path(args.models), work / "in", work / "out")

    records = []
    for name, (canvas, bbox, crop, src) in sources.items():
        rgb_ai = Image.open(work / "out" / (name + ".png")).convert("RGB")
        rgb_ai = rgb_ai.resize((crop.width * FACTOR, crop.height * FACTOR), Image.Resampling.LANCZOS)
        rgb_ai = rgb_ai.filter(ImageFilter.GaussianBlur(0.3))
        alpha = crop.getchannel("A").resize((crop.width * FACTOR, crop.height * FACTOR), Image.Resampling.LANCZOS)
        alpha = alpha.filter(ImageFilter.GaussianBlur(0.6))
        a = np.asarray(alpha, dtype=np.uint8).copy()
        a[a < 8] = 0
        alpha = Image.fromarray(a, "L")
        full = Image.new("RGBA", (canvas[0] * FACTOR, canvas[1] * FACTOR), (0, 0, 0, 0))
        rgba = rgb_ai.convert("RGBA")
        rgba.putalpha(alpha)
        full.paste(rgba, (bbox[0] * FACTOR, bbox[1] * FACTOR))
        if name in DIRECT_DRAW:
            full = ImageOps.flip(full)
        target = output / "HP2_Menu" / (name + ".png")
        target.parent.mkdir(parents=True, exist_ok=True)
        full.save(target)
        records.append({
            "package": "HP2_Menu", "texture": name, "mode": "ai4",
            "source_canvas": f"{canvas[0]}x{canvas[1]}",
            "output_canvas": f"{full.width}x{full.height}",
            "factor": FACTOR, "model": MODEL,
            "source": str(src), "output": str(target),
            "sha256": hashlib.sha256(target.read_bytes()).hexdigest(),
        })

    manifest = Path(args.manifest)
    rows = []
    if manifest.exists():
        with manifest.open("r", newline="", encoding="utf-8-sig") as f:
            rows = list(csv.DictReader(f))
    new_keys = {("HP2_Menu", r["texture"]) for r in records}
    rows = [r for r in rows if (r["package"], r["texture"]) not in new_keys]
    rows.extend(records)
    fields = ["package", "texture", "mode", "source_canvas", "output_canvas", "factor", "model",
              "source", "output", "sha256"]
    with manifest.open("w", newline="", encoding="utf-8-sig") as f:
        w = csv.DictWriter(f, fieldnames=fields)
        w.writeheader()
        w.writerows(rows)

    print(json.dumps({"new_hud_icons": len(records), "manifest_rows": len(rows)}, ensure_ascii=False))


if __name__ == "__main__":
    main()
