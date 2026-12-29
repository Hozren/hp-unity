"""Build the HD blackboard pack and five content variants.

The HP2 prop mesh ``skBlackboard1`` uses the 128x128 texture
``HProps/Skins.skBlackboard1Tex0``.  All six placed boards share it.  We
upscale the original board x4 with Real-ESRGAN x4plus and put different chalk
faces (from HP2 DRTexSkin1 and HP3 Chalkboard_Image1/2) on the other boards,
keeping the original HP2 frame and UV layout.

Sources are the extracted originals under Verification/BlackboardHD.  The
output is a separate StreamingAssets/BoardHD pack, so TexturesHD and its
2400-file manifest are not touched.
"""
import argparse
import csv
import hashlib
import json
import shutil
import subprocess
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent.parent
VERIFY = ROOT / "Verification" / "BlackboardHD"

# The slate starts at (20, 28) and ends at (75, 107) on the 128x128 sheet.
FACE_BOX_128 = (20, 28, 75, 107)

# variant -> (label, source image, face crop in the source image, boards using it)
VARIANTS = {
    1: ("runes-notes", "drtex/drtex_blackboard2.png", (40, 61, 152, 212),
        "Grandstaircase_hub/Blackboard0"),
    2: ("herb-diagram", "drtex/drtex_blackboard4.png", (40, 61, 152, 212),
        "Grandstaircase_hub/Blackboard1"),
    3: ("crossed-wands", "drtex/drtex_blackboard7.png", (40, 61, 152, 212),
        "Grandstaircase_hub/Blackboard2"),
    4: ("hp3-tree", "hp3/hp3_chalk_image1_top.png", (14, 2, 111, 117),
        "Grandstaircase_hub/Blackboard3"),
    5: ("hp3-alchemy-circle", "hp3/hp3_chalk_image2_top.png", (14, 2, 111, 117),
        "Adv3DungeonQuest/Blackboard0"),
}


def run_ai(exe, models, inputs, outputs, model="realesrgan-x4plus"):
    outputs.mkdir(parents=True, exist_ok=True)
    cmd = [
        str(exe), "-i", str(inputs), "-o", str(outputs), "-s", "4",
        "-n", model, "-m", str(models), "-g", "0", "-j", "1:2:2",
    ]
    print("RUN", " ".join(cmd))
    subprocess.run(cmd, check=True)


def sha256(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--exe", default=r"D:\repos\hp_claude\_out\upscale\realesrgan\realesrgan-ncnn-vulkan.exe")
    ap.add_argument("--models", default=r"D:\repos\hp_claude\_out\upscale\realesrgan\models")
    ap.add_argument("--work", default=r"D:\repos\hp_claude\_out\blackboard_hd")
    ap.add_argument("--output", default=str(ROOT / "Unity" / "Assets" / "StreamingAssets" / "BoardHD"))
    ap.add_argument("--manifest", default=str(VERIFY / "board-hd-manifest.csv"))
    ap.add_argument("--preview", default=str(VERIFY / "boards-contact.png"))
    args = ap.parse_args()

    work = Path(args.work)
    for d in (work / "base_in", work / "base_out", work / "faces_in", work / "faces_out"):
        if d.exists():
            shutil.rmtree(d)
        d.mkdir(parents=True, exist_ok=True)
    output = Path(args.output)
    output.mkdir(parents=True, exist_ok=True)

    base_src = VERIFY / "source" / "blackboard1.png"
    shutil.copyfile(base_src, work / "base_in" / "blackboard1.png")
    for variant, (_, source, crop, _) in VARIANTS.items():
        im = Image.open(VERIFY / source).convert("RGB")
        im.crop(crop).save(work / "faces_in" / f"v{variant}.png")

    run_ai(Path(args.exe), Path(args.models), work / "base_in", work / "base_out")
    run_ai(Path(args.exe), Path(args.models), work / "faces_in", work / "faces_out")

    base = Image.open(work / "base_out" / "blackboard1.png").convert("RGB")
    if base.size != (512, 512):
        raise SystemExit(f"Unexpected base output size: {base.size}")
    target = tuple(v * 4 for v in FACE_BOX_128)
    target_size = (target[2] - target[0], target[3] - target[1])

    outputs = {}
    base_path = output / "skBlackboard1Tex0_0.png"
    base.save(base_path)
    outputs[0] = (base, base_path, base_src, "original / Entryhall_hub/Blackboard0", None)
    for variant, (label, source, crop, used_by) in VARIANTS.items():
        board = base.copy()
        face = Image.open(work / "faces_out" / f"v{variant}.png").convert("RGB")
        face = face.resize(target_size, Image.Resampling.LANCZOS)
        board.paste(face, target[:2])
        path = output / f"skBlackboard1Tex0_{variant}.png"
        board.save(path)
        outputs[variant] = (board, path, VERIFY / source, used_by, (label, crop))

    rows = []
    for variant, (board, path, source, used_by, face_info) in sorted(outputs.items()):
        rows.append({
            "variant": variant,
            "output": f"BoardHD/{path.name}",
            "source": str(source.relative_to(ROOT)).replace("\\", "/"),
            "face_crop": f"{face_info[1][0]},{face_info[1][1]},{face_info[1][2]},{face_info[1][3]}" if face_info else "",
            "source_size": f"{Image.open(source).width}x{Image.open(source).height}",
            "output_size": f"{board.width}x{board.height}",
            "model": "" if variant == 0 else "realesrgan-x4plus",
            "used_by": used_by if variant else "Entryhall_hub/Blackboard0; fallback for other maps",
            "sha256": sha256(path),
        })
    with Path(args.manifest).open("w", encoding="utf-8-sig", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=list(rows[0].keys()))
        writer.writeheader()
        writer.writerows(rows)

    preview = Path(args.preview)
    labels = {0: "0 · original", **{k: f"{k} · {v[0]}" for k, v in VARIANTS.items()}}
    thumb_w, thumb_h = 320, 390
    sheet = Image.new("RGB", (3 * thumb_w, 2 * thumb_h + 20), (28, 28, 28))
    draw = ImageDraw.Draw(sheet)
    try:
        font = ImageFont.truetype("C:/Windows/Fonts/arial.ttf", 19)
    except Exception:
        font = ImageFont.load_default()
    for i in sorted(outputs):
        board = outputs[i][0]
        crop = board.crop((14 * 4, 21 * 4, 81 * 4, 120 * 4))
        crop.thumbnail((300, 330), Image.Resampling.LANCZOS)
        x, y = (i % 3) * thumb_w + 10, (i // 3) * thumb_h + 38
        sheet.paste(crop, (x, y))
        draw.text((x, y - 28), labels[i], font=font, fill=(240, 240, 240))
    sheet.save(preview)
    print(json.dumps({"boards": len(rows), "output": str(output), "preview": str(preview),
                      "manifest": args.manifest}, ensure_ascii=False))


if __name__ == "__main__":
    main()
