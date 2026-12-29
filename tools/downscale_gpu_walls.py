"""Downscale GPU x4 wall outputs to the x2 size used by the game overrides.

The bundled realesrgan-ncnn-vulkan build produces scrambled output when run
with ``-s 2`` (content is shifted and wrapped), so walls are upscaled with
``-s 4`` and then reduced by half with Lanczos. The x4 output is checked to be
exactly four times the source before downscaling; any mismatch is reported and
skipped so a wrong/torn image never reaches StreamingAssets.
"""
import argparse
import json
from pathlib import Path

from PIL import Image


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--catalog", required=True)
    parser.add_argument("--source-dir", action="append",
                        help="directory with GPU x4 outputs; may be repeated")
    parser.add_argument("--output-dir", default="gpu_out_walls2_x2fix")
    args = parser.parse_args()
    catalog = Path(args.catalog)
    tasks = json.loads((catalog / "manifest.json").read_text(encoding="utf-8"))
    source_dirs = [catalog / name for name in (args.source_dir or ["gpu_out_walls2_x4"])]
    output_dir = catalog / args.output_dir
    output_dir.mkdir(parents=True, exist_ok=True)
    written, missing, bad = 0, [], []
    for task in tasks:
        if task["scope"] != "wall":
            continue
        identifier = task["id"]
        source_path = next(
            (directory / (identifier + ".png") for directory in source_dirs
             if (directory / (identifier + ".png")).exists()),
            None,
        )
        if source_path is None:
            missing.append(identifier)
            continue
        with Image.open(source_path) as image:
            rgb = image.convert("RGB")
            expected = (task["width"] * 4, task["height"] * 4)
            if rgb.size != expected:
                bad.append((identifier, rgb.size, expected))
                continue
            reduced = rgb.resize((task["out_width"], task["out_height"]), Image.Resampling.LANCZOS)
            reduced.save(output_dir / (identifier + ".png"), format="PNG")
            written += 1
    print(json.dumps({
        "written": written, "missing": len(missing), "bad_size": len(bad),
        "missing_examples": missing[:10], "bad_size_examples": bad[:5],
    }, ensure_ascii=False))


if __name__ == "__main__":
    main()
