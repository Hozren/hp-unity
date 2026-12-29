"""Compare UModel-exported PNGs of the two same-name changed packages."""
from __future__ import annotations

import csv
import hashlib
import math
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent
SAMPLES = ROOT / "samples" / "all"


def images(group: str) -> dict[str, Path]:
    base = SAMPLES / group
    result = {}
    for p in base.rglob("*.png"):
        result[p.stem.lower()] = p
    return result


def load(path: Path) -> np.ndarray:
    return np.asarray(Image.open(path).convert("RGBA"), dtype=np.float32)


def main() -> None:
    rows = []
    for pkg in ("HP_Quidditch", "AOLDemo_HP2"):
        repo = images(f"repo_{pkg}")
        ext = images(f"ext_{pkg}")
        common = sorted(set(repo) & set(ext))
        for name in common:
            a = load(repo[name])
            b = load(ext[name])
            same_shape = a.shape == b.shape
            identical = same_shape and np.array_equal(a, b)
            mse = float(np.mean((a - b) ** 2)) if same_shape else float("nan")
            psnr = (10 * math.log10(255.0 * 255.0 / mse)) if same_shape and mse > 0 else (float("inf") if same_shape else float("nan"))
            rows.append({
                "package": pkg, "texture": name,
                "repo_px": f"{a.shape[1]}x{a.shape[0]}", "ext_px": f"{b.shape[1]}x{b.shape[0]}",
                "identical": identical, "psnr_db": round(psnr, 2) if math.isfinite(psnr) else ("inf" if identical else ""),
                "mean_abs_diff": round(float(np.mean(np.abs(a - b))), 3) if same_shape else "",
                "repo_sha256": hashlib.sha256(repo[name].read_bytes()).hexdigest(),
                "ext_sha256": hashlib.sha256(ext[name].read_bytes()).hexdigest(),
            })
        print(f"{pkg}: repo={len(repo)} ext={len(ext)} common={len(common)} identical={sum(r['identical'] for r in rows if r['package']==pkg)}")
    with (ROOT / "changed_package_pixel_comparison.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, list(rows[0].keys()))
        w.writeheader(); w.writerows(rows)


if __name__ == "__main__":
    main()
