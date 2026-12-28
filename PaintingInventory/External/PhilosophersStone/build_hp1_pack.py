"""Extract selected wall portraits from the user's Philosopher's Stone game.

The game installation is read-only. The selected PNGs, contact sheets and a
provenance manifest are written into this folder.
"""

from __future__ import annotations

import csv
import hashlib
import math
import os
import subprocess
import tempfile
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


HERE = Path(__file__).resolve().parent
WORKSPACE = HERE.parents[2]
UMODEL = WORKSPACE.parent / "tools" / "umodel" / "umodel_64.exe"
HP1 = Path(os.environ.get("HP1_ROOT", "D:/R.G. Catalyst/Harry Potter and the Philosopher’s Stone"))

PACKAGES = {
    "portrait": "HP_portrait.utx",
    "portraits2": "HP_Portraits2.utx",
    "c": "HP_C.utx",
}

EMPTY = {"Henerick128", "RC_Purple_128"}
SCENERY = {"LNSC_Cas2_176", "LNSC_Castle_192"}

# These names exist in HP2's HP_Portraits2.utx too, but HP1 has materially
# different pictures under them. They are kept in a separate folder.
ALTERNATE_VERSIONS = {
    "BillM104",
    "Chad&LauravBill104",
    "glen88",
    "LS96",
    "Paul128",
    "PF104",
    "SP104",
}


def export(package: str, destination: Path) -> Path:
    source = HP1 / "Textures" / package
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
    texture_dir = destination / Path(package).stem / "Texture"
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
    sheet = Image.new("RGB", (columns * cell_width, rows_count * (cell_height + 28)), (36, 34, 32))
    draw = ImageDraw.Draw(sheet)
    for index, row in enumerate(rows):
        x = (index % columns) * cell_width
        y = (index // columns) * (cell_height + 28)
        image = Image.open(HERE / row["output_path"]).convert("RGBA")
        image.thumbnail((cell_width - 14, cell_height - 8))
        background = Image.new("RGBA", image.size, (82, 76, 70, 255))
        background.alpha_composite(image)
        sheet.paste(background.convert("RGB"), (x + (cell_width - image.width) // 2, y + 4))
        draw.text((x + 5, y + cell_height + 3), Path(row["asset_name"]).stem[:25], font=label, fill=(238, 230, 218))
    sheet.save(path)


manifest: list[dict] = []
with tempfile.TemporaryDirectory(prefix="hp2_hp1_") as temporary:
    exported = {
        key: export(package, Path(temporary) / key)
        for key, package in PACKAGES.items()
    }

    groups: dict[str, list[tuple[Path, str, str]]] = {
        "portraits": [],
        "alternate_versions": [],
        "scenery": [],
        "empty_states": [],
    }

    for source in sorted(exported["portrait"].glob("*.png")):
        if source.stem in SCENERY:
            groups["scenery"].append((source, "HP_portrait.utx", "landscape painting"))
        elif source.stem in EMPTY:
            groups["empty_states"].append((source, "HP_portrait.utx", "empty-portrait state"))
        else:
            groups["portraits"].append((source, "HP_portrait.utx", "character portrait"))

    fatlady = exported["c"] / "fatlady.png"
    if not fatlady.is_file():
        raise FileNotFoundError(fatlady)
    groups["portraits"].append((fatlady, "HP_C.utx", "Fatlady portrait renamed to ASCII"))

    for name in sorted(ALTERNATE_VERSIONS):
        source = exported["portraits2"] / (name + ".png")
        if not source.is_file():
            raise FileNotFoundError(source)
        groups["alternate_versions"].append(
            (source, "HP_Portraits2.utx", "HP1 alternative picture under a name also present in HP2")
        )

    for group, sources in groups.items():
        output_dir = HERE / group
        output_dir.mkdir(exist_ok=True)
        for old in output_dir.glob("*.png"):
            old.unlink()
        for source, package, note in sources:
            image = Image.open(source).convert("RGBA")
            output_name = "Fatlady.png" if source.stem == "fatlady" else source.name
            target = output_dir / output_name
            image.save(target)
            manifest.append(
                {
                    "group": group,
                    "asset_name": output_name,
                    "output_path": target.relative_to(HERE).as_posix(),
                    "width_px": image.width,
                    "height_px": image.height,
                    "mode": image.mode,
                    "independent_portrait": "yes"
                    if group in ("portraits", "alternate_versions")
                    else "no",
                    "source_package": "Textures/" + package,
                    "source_texture": source.stem,
                    "rgba_sha256": sha256_rgba(image),
                    "output_file_sha256": sha256_file(target),
                    "notes": note,
                }
            )

manifest.sort(key=lambda row: (row["group"], row["asset_name"]))
with (HERE / "manifest.csv").open("w", encoding="utf-8-sig", newline="") as stream:
    writer = csv.DictWriter(stream, fieldnames=list(manifest[0]))
    writer.writeheader()
    writer.writerows(manifest)

portrait_rows = [row for row in manifest if row["group"] in ("portraits", "alternate_versions")]
extra_rows = [row for row in manifest if row["group"] not in ("portraits", "alternate_versions")]
contact_sheet(portrait_rows, HERE / "portraits_contact.png", columns=6, cell_width=180, cell_height=205)
contact_sheet(extra_rows, HERE / "extras_contact.png", columns=4, cell_width=205, cell_height=220)

if len(portrait_rows) != 26:
    raise RuntimeError(f"Expected 26 independent portraits, found {len(portrait_rows)}")
print("Wrote", len(manifest), "images; independent portraits:", len(portrait_rows))
