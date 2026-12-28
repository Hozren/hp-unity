"""Extract selected portrait textures from the user's PoA installation.

The script leaves the PoA installation untouched and writes only the selected,
organised assets, a provenance manifest and contact sheets into this folder.
It uses the UModel copy already present in the HP2 workspace:

    python build_poa_pack.py

Override the source installation with HP3_ROOT if it moves.
"""

from __future__ import annotations

import csv
import hashlib
import math
import os
import re
import shutil
import subprocess
import tempfile
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


HERE = Path(__file__).resolve().parent
WORKSPACE = HERE.parents[2]
UMODEL = WORKSPACE.parent / "tools" / "umodel" / "umodel_64.exe"
POA = Path(os.environ.get("HP3_ROOT", r"D:\R.G. Catalyst\Harry Potter and the Prisoner of Azkaban"))

PACKAGES = {
    "interior": ("Textures/HP3_InteriorAccents.utx", "HP3_InteriorAccents"),
    "gameplay": ("Textures/HP3_Gameplay.utx", "HP3_Gameplay"),
    "menu": ("Textures/HP3_Menu.utx", "HP3_Menu"),
}


def export(package_key: str, destination: Path) -> Path:
    relative, package_name = PACKAGES[package_key]
    source = POA / relative
    if not source.is_file():
        raise FileNotFoundError(source)
    destination.mkdir(parents=True, exist_ok=True)
    result = subprocess.run(
        [str(UMODEL), "-export", "-png", f"-out={destination}", str(source)],
        text=True,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        check=False,
    )
    if result.returncode != 0:
        raise RuntimeError(result.stdout[-2000:])
    texture_dir = destination / package_name / "Texture"
    if not texture_dir.is_dir():
        raise RuntimeError("UModel did not create " + str(texture_dir))
    return texture_dir


def sha256_file(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def sha256_rgba(image: Image.Image) -> str:
    image = image.convert("RGBA")
    digest = hashlib.sha256()
    digest.update(f"{image.width}x{image.height}:RGBA:".encode())
    digest.update(image.tobytes())
    return digest.hexdigest()


def font(size: int = 14):
    for name in ("arial.ttf", "DejaVuSans.ttf"):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            pass
    return ImageFont.load_default()


def contact_sheet(rows: list[dict], path: Path, columns: int, cell_width: int, cell_height: int) -> None:
    label = font(14)
    rows_count = math.ceil(len(rows) / columns)
    sheet = Image.new(
        "RGB",
        (columns * cell_width, rows_count * (cell_height + 28)),
        (36, 34, 32),
    )
    draw = ImageDraw.Draw(sheet)
    for index, row in enumerate(rows):
        x = (index % columns) * cell_width
        y = (index // columns) * (cell_height + 28)
        image = Image.open(HERE / row["output_path"]).convert("RGBA")
        image.thumbnail((cell_width - 14, cell_height - 8))
        background = Image.new("RGBA", image.size, (82, 76, 70, 255))
        background.alpha_composite(image)
        sheet.paste(
            background.convert("RGB"),
            (x + (cell_width - image.width) // 2, y + 4),
        )
        label_text = row["asset_name"].replace("_SM", "").replace("Portrait", "P")
        draw.text((x + 5, y + cell_height + 3), label_text[:25], font=label, fill=(238, 230, 218))
    sheet.save(path)


# Full-size painted portraits. "independent" means a separate character image,
# not a crop of another selected portrait.
WALL_SOURCES = (
    ("interior", "Portrait_Tall_*.png", True, "128x256 full painted portrait"),
    ("interior", "Portrait_Square_*.png", True, "top 128 rows; source is 128x256"),
    ("gameplay", "PortraitPass_*.png", True, "square password portrait"),
)

GROUP_SOURCES = (
    ("empty_states", "interior", "EmptyPortait_*.png", False, "empty-portrait state image"),
    ("medallions", "menu", "Portrait_*.png", False, "oval badge derived from the same password art"),
    ("puzzle_cards", "gameplay", "PortraitPortal_*.png", False, "numbered password card; number is baked in"),
)

PASS_NAMES = {
    "Bertie": "Bertie Bott",
    "Bridget": "Bridget Wenlock",
    "Derwent": "Derwent Shimpling",
    "Glover": "Glover Hipworth",
    "Hesper": "Hesper Starkley",
    "Leopold": "Leopoldina Smethwyck",
    "Mopsus": "Mopsus",
    "Tilly": "Tilly Toke",
}


def note_for(name: str, group: str) -> str:
    if group == "wall_portraits":
        for short, full in PASS_NAMES.items():
            if name == f"PortraitPass_{short}.png":
                return full
        match = re.fullmatch(r"Portrait_Tall_(\d+)_SM.png", name)
        if match:
            return f"tall portrait {match.group(1)}"
        match = re.fullmatch(r"Portrait_Square_(\d+)_SM.png", name)
        if match:
            return f"square portrait {match.group(1)}"
    if group == "puzzle_cards" and name == "PortraitPortal_Dun.png":
        return "Dun; baked number 0"
    return ""


manifest: list[dict] = []
with tempfile.TemporaryDirectory(prefix="hp2_poa_") as temporary:
    exported = {
        key: export(key, Path(temporary) / key)
        for key in PACKAGES
    }

    wall_output_dir = HERE / "wall_portraits"
    wall_output_dir.mkdir(exist_ok=True)
    for old in wall_output_dir.glob("*.png"):
        old.unlink()
    for package_key, pattern, independent, group_note in WALL_SOURCES:
        group = "wall_portraits"
        expected = 17 if "Tall" in pattern else 7 if "Square" in pattern else 8
        paths = sorted(exported[package_key].glob(pattern))
        if len(paths) != expected:
            raise RuntimeError(f"{pattern}: expected {expected}, found {len(paths)}")
        output_dir = wall_output_dir
        for source in paths:
            image = Image.open(source).convert("RGBA")
            raw_hash = sha256_rgba(image)
            crop = "none"
            if "Square" in pattern:
                if image.size != (128, 256):
                    raise RuntimeError(f"Unexpected square source size: {source.name} {image.size}")
                image = image.crop((0, 0, 128, 128))
                crop = "0,0,128,128"
            target = output_dir / source.name
            image.save(target)
            manifest.append(
                {
                    "group": group,
                    "asset_name": source.name,
                    "output_path": target.relative_to(HERE).as_posix(),
                    "width_px": image.width,
                    "height_px": image.height,
                    "mode": image.mode,
                    "independent_art": "yes" if independent else "no",
                    "source_package": PACKAGES[package_key][0],
                    "source_texture": source.stem,
                    "crop_ltrb": crop,
                    "source_rgba_sha256": raw_hash,
                    "output_file_sha256": sha256_file(target),
                    "notes": note_for(source.name, group) or group_note,
                }
            )

    for group, package_key, pattern, independent, group_note in GROUP_SOURCES:
        paths = sorted(exported[package_key].glob(pattern))
        expected = {"empty_states": 3, "medallions": 8, "puzzle_cards": 8}[group]
        if len(paths) != expected:
            raise RuntimeError(f"{pattern}: expected {expected}, found {len(paths)}")
        output_dir = HERE / group
        output_dir.mkdir(exist_ok=True)
        for old in output_dir.glob("*.png"):
            old.unlink()
        for source in paths:
            image = Image.open(source).convert("RGBA")
            target = output_dir / source.name
            image.save(target)
            manifest.append(
                {
                    "group": group,
                    "asset_name": source.name,
                    "output_path": target.relative_to(HERE).as_posix(),
                    "width_px": image.width,
                    "height_px": image.height,
                    "mode": image.mode,
                    "independent_art": "yes" if independent else "no",
                    "source_package": PACKAGES[package_key][0],
                    "source_texture": source.stem,
                    "crop_ltrb": "none",
                    "source_rgba_sha256": sha256_rgba(image),
                    "output_file_sha256": sha256_file(target),
                    "notes": note_for(source.name, group) or group_note,
                }
            )

manifest.sort(key=lambda row: (row["group"], row["asset_name"]))

with (HERE / "manifest.csv").open("w", encoding="utf-8-sig", newline="") as stream:
    writer = csv.DictWriter(stream, fieldnames=list(manifest[0]))
    writer.writeheader()
    writer.writerows(manifest)

wall = [row for row in manifest if row["group"] == "wall_portraits"]
extras = [row for row in manifest if row["group"] != "wall_portraits"]
contact_sheet(wall, HERE / "wall_portraits_contact.png", columns=6, cell_width=180, cell_height=230)
contact_sheet(extras, HERE / "extras_contact.png", columns=4, cell_width=215, cell_height=190)

counts: dict[str, int] = {}
for row in manifest:
    counts[row["group"]] = counts.get(row["group"], 0) + 1
print("Wrote", len(manifest), "images:", counts)
print("Wall portraits marked independent:", sum(row["independent_art"] == "yes" for row in wall))
