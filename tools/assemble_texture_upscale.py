"""Merge AI upscale outputs with original alpha and install StreamingAssets overrides.

The manifest is produced by the texture-upscale catalog step. RGB comes from
the GPU/CPU workers; alpha is resampled from the original extracted RGBA and
recombined here so transparency is not lost or invented by the upscaler.
"""
import argparse
import csv
import json
from pathlib import Path

import numpy as np
from PIL import Image

from student_crests import overlay_crest
from character_seam_heal import heal_character_texture


def find_ai_output(task, catalog):
    identifier = task["id"]
    candidates = [catalog / "ai_out" / (identifier + ".png")]
    if task["scope"] == "character":
        candidates.append(catalog / "gpu_out_chars_x4" / (identifier + ".png"))
        candidates.append(catalog / "gpu_out_students_x4" / (identifier + ".png"))
    else:
        # Walls: CPU x4 output, or GPU x4 reduced to x2 by downscale_gpu_walls.py.
        # The ncnn build's own "-s 2" output is scrambled (shifted/wrapped), so
        # the old gpu_out_walls*_x2* directories are deliberately not read here.
        candidates.append(catalog / "gpu_out_walls2_x2fix" / (identifier + ".png"))
    return next((p for p in candidates if p.exists() and p.stat().st_size > 0), None)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--catalog", required=True)
    parser.add_argument("--streaming-assets", required=True)
    parser.add_argument("--report", required=True)
    args = parser.parse_args()
    catalog = Path(args.catalog)
    tasks = json.loads((catalog / "manifest.json").read_text(encoding="utf-8"))
    output_root = Path(args.streaming_assets) / "TexturesHD"
    completed, missing, bad_size = 0, [], []
    records = []
    for task in tasks:
        ai_path = find_ai_output(task, catalog)
        source_path = catalog / "source" / (task["id"] + ".png")
        if ai_path is None or not source_path.exists():
            missing.append(task["id"])
            continue
        with Image.open(ai_path) as ai_image, Image.open(source_path) as source_image:
            rgb = ai_image.convert("RGB")
            expected = (task["out_width"], task["out_height"])
            if rgb.size != expected:
                bad_size.append((task["id"], rgb.size, expected))
                continue
            # Real-ESRGAN shifts the average tone and contrast slightly. Match each
            # channel's statistics to the source so adjacent original textures keep
            # their relative brightness and the scene's baked mood is preserved.
            src_rgb = source_image.convert("RGB").resize(expected, Image.Resampling.LANCZOS)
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
            alpha = source_image.getchannel("A").resize(expected, Image.Resampling.LANCZOS)
            result = rgb.copy()
            result.putalpha(alpha)
            # Upscaling sharpens the atlas seams that already exist at the front
            # of the uniform (mirror axis / packed island edge / u=0 wrap).
            # Heal only those narrow bands so the HD cloth does not show a line
            # through the navel.
            result = heal_character_texture(result, task["texture"])
            if task.get("crest_house"):
                result = overlay_crest(
                    result, task["crest_house"], task["crest_gender"],
                    task["crest_variant"], scale=task["scale"],
                )
            package_dir = output_root / task["package"]
            package_dir.mkdir(parents=True, exist_ok=True)
            # The runtime keys overrides by the group-qualified object path inside
            # the package (for example walls.HWStone or Skins.skharryTex0).
            # Runtime keys overrides by the group-qualified object path inside
            # the package (walls.HWStone, Skins.skharryTex0).  Wall texture_ref
            # values include the package prefix; character ones do not.
            relative = task["texture_ref"]
            package_prefix = task["package"] + "."
            if relative.startswith(package_prefix):
                relative = relative[len(package_prefix):]
            filename = relative + ("_m.png" if task["masked"] else ".png")
            target = package_dir / filename
            result.save(target, format="PNG")
            records.append({
                "id": task["id"], "scope": task["scope"], "package": task["package"],
                "texture": task["texture"], "masked": task["masked"], "scale": task["scale"],
                "source_size": f"{task['width']}x{task['height']}",
                "output_size": f"{task['out_width']}x{task['out_height']}",
                "target": str(target.relative_to(output_root.parent)),
            })
            completed += 1
    report = Path(args.report)
    report.parent.mkdir(parents=True, exist_ok=True)
    with report.open("w", newline="", encoding="utf-8-sig") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(records[0].keys()) if records else [])
        if records:
            writer.writeheader()
            writer.writerows(records)
    print(json.dumps({
        "tasks": len(tasks), "completed": completed, "missing": len(missing),
        "bad_size": len(bad_size), "missing_examples": missing[:10], "bad_size_examples": bad_size[:5],
    }, ensure_ascii=False))


if __name__ == "__main__":
    main()
