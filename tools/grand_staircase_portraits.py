"""Build a unique-painting set for Grandstaircase_hub.

Reads the existing painting inventory and all imported external portrait packs,
assigns every available non-Lockhart artwork to exactly one visible portrait in
the Grand Staircase, composes 67 replacement wall panels and writes:

  * overlay PNGs under Assets/Scripts/Player/Resources/Portraits/GrandStaircase
  * generated C# placement data for the Unity runtime
  * audit CSV files plus a contact sheet under Verification/PortraitOverhaul

The original HP2 packages and the external packs are never modified.
"""

from __future__ import annotations

import csv
import hashlib
import math
import re
import shutil
from collections import defaultdict
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageOps

from grand_staircase_frames import STYLE_NAMES, draw_slot
from restore_paintings import ART, SLOTS
from portrait_cleaning import is_framed, remove_arched_frame, remove_baked_frame


ROOT = Path(__file__).resolve().parents[1]
INV = ROOT / "PaintingInventory"
CLEAN_LIBRARY = INV / "CleanPortraits"
UPSCALED_LIBRARY = INV / "CleanPortraitsUpscaled"
UPSCALE_MODEL = "Real-ESRGAN x4plus (ncnn-vulkan)"
EXPECTED_UPSCALES = 5

# Full-painting crops for sources where the automatic frame detector stopped
# inside the artwork. These are applied after layout matching (the four
# paintings stay in their already verified slots) and before upscaling.
MANUAL_FULL_CROPS = {
    "GrandStaircase.GrandPortraits.PortraitRm_256_1B/5": (11, 13, 69, 116),
    "BitOGoyle.walls.PortWall2_BG/3": (18, 8, 86, 99),
    "GrandStaircase.GrandPortraits.PortraitRm_256_B/2": (11, 16, 86, 96),
    "HP_Portraits2.APortraits.CastleA128.png": (12, 13, 116, 117),
    "HP_Portraits2.APortraits.Stowe104.png": (18, 17, 111, 110),
}
UNITY = ROOT / "Unity" / "Assets"
RESOURCES = UNITY / "Scripts" / "Player" / "Resources" / "Portraits" / "GrandStaircase"
DATA_CS = UNITY / "Scripts" / "Preview" / "GrandStaircasePortraitData.cs"
AUDIT = ROOT / "Verification" / "PortraitOverhaul"
MAP = "Grandstaircase_hub"


def read_csv(path: Path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def write_csv(path: Path, rows: list[dict], fields=None):
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=fields or list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)


def rgba_hash(image: Image.Image) -> str:
    image = image.convert("RGBA")
    digest = hashlib.sha256()
    digest.update(f"{image.width}x{image.height}:RGBA:".encode())
    digest.update(image.tobytes())
    return digest.hexdigest()


def load_rgba(path: Path) -> Image.Image:
    return Image.open(path).convert("RGBA")


panels = [row for row in read_csv(INV / "UniqueAudit" / "panels.csv")
          if row["map"] == MAP and row["scope"] == "decorative" and row["source"] == "world"]
placements = {row["id"]: row for row in read_csv(INV / "placements.csv")}
artworks = read_csv(INV / "UniqueAudit" / "artworks.csv")
atlas_slots = {row["id"]: row for row in read_csv(INV / "atlas_slots.csv")}

if len(panels) != 67:
    raise RuntimeError(f"Expected 67 decorative world panels, got {len(panels)}")

interactive_art = {
    art
    for row in read_csv(INV / "UniqueAudit" / "panels.csv")
    if row["map"] == MAP and row["scope"] == "interactive"
    for art in row["artworks"].split(";")
    if art
}

pool = []


def add_pool(image: Image.Image, group: str, source: str, detail: str) -> None:
    source_image = image.convert("RGBA")
    source_size = source_image.size
    source_sha = rgba_hash(source_image)
    frame_removed = is_framed(group, detail)
    processing = "frame_removed_crop" if frame_removed else "copy"
    crop_box = (0, 0, source_image.width, source_image.height)
    if group == "hp1_alt" and detail == "glen88.png":
        # The old frame is arched; the generic detector stops below the arch
        # apex and used to cut off the monk's head. Keep the full arched
        # portrait and fill the two top corners with its own background.
        source_image, crop_box = remove_arched_frame(source_image)
        processing = "frame_removed_arch_crop"
    elif frame_removed:
        source_image, crop_box = remove_baked_frame(source_image)
    image = source_image
    clean_stem = detail.replace("/", "__").replace(":", "_")
    clean_stem = re.sub(r"\.(png|jpg|jpeg)$", "", clean_stem, flags=re.IGNORECASE)
    clean_stem = re.sub(r"[^A-Za-z0-9._-]+", "_", clean_stem).strip("_")
    clean_name = f"{group}__{clean_stem}"[:150]
    pool.append(
        {
            "group": group,
            "source": source,
            "detail": detail,
            "image": image,
            "width": image.width,
            "height": image.height,
            "rgba_sha256": rgba_hash(image),
            "source_size": source_size,
            "source_rgba_sha256": source_sha,
            "crop_box": crop_box,
            "frame_removed": frame_removed,
            "processing": processing,
            "clean_image": image,
            "clean_width": image.width,
            "clean_height": image.height,
            "clean_rgba_sha256": rgba_hash(image),
            "upscaled": False,
            "upscale_model": "",
            "clean_name": clean_name,
        }
    )


def hp2_art_image(row: dict) -> tuple[Image.Image, str]:
    aliases = row["aliases"].split(" / ")
    if row["art_id"].startswith("single:"):
        for alias in aliases:
            path = INV / "png" / (alias + ".png")
            if path.is_file():
                return load_rgba(path), alias + ".png"
        raise FileNotFoundError("No single artwork file for " + row["art_id"])
    slot = atlas_slots[aliases[0]]
    image = load_rgba(INV / slot["png"])
    left, top = int(slot["left_px"]), int(slot["top_px"])
    width, height = int(slot["width_px"]), int(slot["height_px"])
    return image.crop((left, top, left + width, top + height)), slot["id"]


def raw_hp2_art_image(art: dict) -> Image.Image:
    """Load the untrimmed source texture for a manual full-artwork crop."""
    if art["source"].startswith("atlas:"):
        slot = atlas_slots[art["detail"]]
        image = load_rgba(INV / slot["png"])
        left, top = int(slot["left_px"]), int(slot["top_px"])
        width, height = int(slot["width_px"]), int(slot["height_px"])
        return image.crop((left, top, left + width, top + height))
    if art["source"].startswith("single:"):
        return load_rgba(INV / "png" / art["detail"])
    raise RuntimeError("Manual full crop expects an HP2 source: " + art["source"])


for row in artworks:
    if row["status"] == "used" and row["protected"] == "no" and row["art_id"] not in interactive_art:
        image, detail = hp2_art_image(row)
        add_pool(image, "hp2_used", row["art_id"], detail)
    elif row["status"] == "spare":
        image, detail = hp2_art_image(row)
        add_pool(image, "hp2_spare", row["art_id"], detail)

external_sources = [
    ("poa", INV / "External" / "PoA" / "wall_portraits", 32),
    ("hp1_portraits", INV / "External" / "PhilosophersStone" / "portraits", 19),
    ("hp1_alt", INV / "External" / "PhilosophersStone" / "alternate_versions", 7),
    ("hp5_hp6_static", INV / "External" / "HP5_HP6" / "portraits", 9),
]
for group, folder, expected in external_sources:
    files = sorted(folder.glob("*.png"))
    if len(files) != expected:
        raise RuntimeError(f"{folder}: expected {expected} PNGs, got {len(files)}")
    for path in files:
        add_pool(load_rgba(path), group, str(path.relative_to(INV)).replace("\\", "/"), path.name)

animated_files = sorted((INV / "External" / "HP5_HP6" / "animated_portraits").glob("*/frame_01.png"))
if len(animated_files) != 17:
    raise RuntimeError(f"Expected 17 animated first frames, got {len(animated_files)}")
for path in animated_files:
    add_pool(load_rgba(path), "hp5_hp6_motion",
             str(path.relative_to(INV)).replace("\\", "/"), path.parent.name + "/frame_01")

if len(pool) != 196:
    raise RuntimeError(f"Expected a 196-artwork pool, got {len(pool)}")
if len({item["rgba_sha256"] for item in pool}) != 196:
    duplicates = defaultdict(list)
    for item in pool:
        duplicates[item["rgba_sha256"]].append(item["detail"])
    raise RuntimeError("Duplicate artwork pixels in pool: " +
                       repr({k: v for k, v in duplicates.items() if len(v) > 1}))
def panel_cells(width: int, height: int, count: int):
    if count == 1:
        return [(0, 0, width, height)]
    if width == height:
        if count == 3:
            split = round(width * 0.586)
            half = height // 2
            return [(0, 0, split, height), (split, 0, width - split, height - half),
                    (split, half, width - split, half)]
        if count == 4:
            halfw, halfh = width // 2, height // 2
            return [(0, 0, halfw, halfh), (halfw, 0, width - halfw, halfh),
                    (0, halfh, halfw, height - halfh), (halfw, halfh, width - halfw, height - halfh)]
    else:
        if count == 3:
            half = height // 2
            return [(0, 0, width, half), (0, half, width // 2, height - half),
                    (width // 2, half, width - width // 2, height - half)]
        if count == 4:
            halfw, halfh = width // 2, height // 2
            return [(0, 0, halfw, halfh), (halfw, 0, width - halfw, halfh),
                    (0, halfh, halfw, height - halfh), (halfw, halfh, width - halfw, height - halfh)]
    raise RuntimeError("Unsupported panel layout")


atlas_panels = sorted(
    [row for row in panels if row["kind"] == "atlas"],
    key=lambda row: (-int(row["frame_appearances"]), row["panel_id"]),
)
fourth_panels = {row["panel_id"] for row in atlas_panels[:11]}

panel_builds = []
slots = []
for panel in sorted(panels, key=lambda row: row["panel_id"]):
    placement = placements[panel["placement_id"]]
    mn = list(map(float, placement["bounds_min_uu"].split()))
    mx = list(map(float, placement["bounds_max_uu"].split()))
    normal_uu = list(map(float, placement["normal_uu"].split()))
    center_uu = list(map(float, placement["center_uu"].split()))
    dx, dy, dz = abs(mx[0] - mn[0]), abs(mx[1] - mn[1]), abs(mx[2] - mn[2])
    if abs(normal_uu[0]) > 0.5:
        horizontal_uu = dy
    elif abs(normal_uu[1]) > 0.5:
        horizontal_uu = dx
    else:
        raise RuntimeError("Unexpected non-wall normal on " + panel["panel_id"])
    width_m, height_m = horizontal_uu * 0.0254, dz * 0.0254
    center = (center_uu[1] * 0.0254, center_uu[2] * 0.0254, center_uu[0] * 0.0254)
    normal = (normal_uu[1], normal_uu[2], normal_uu[0])
    if panel["kind"] == "portrait":
        count, width, height = 1, 256, 256
    else:
        count = 4 if panel["panel_id"] in fourth_panels else 3
        if abs(horizontal_uu - dz) < 1:
            width, height = 512, 512
        elif height_m > width_m:
            width, height = 256, 512
        else:
            raise RuntimeError("Unexpected wide painting panel " + panel["panel_id"])
    build = {
        "panel": panel,
        "placement": placement,
        "width": width,
        "height": height,
        "count": count,
        "cells": panel_cells(width, height, count),
        "center": center,
        "normal": normal,
        "physical_width": width_m,
        "physical_height": height_m,
        "slots": [],
    }
    panel_builds.append(build)
    for index, (cx, cy, cw, ch) in enumerate(build["cells"]):
        slot = {"build": build, "index": index, "rect": (cx, cy, cw, ch),
                "target_aspect": ch / cw, "art": None}
        build["slots"].append(slot)
        slots.append(slot)

if len(slots) != 196:
    raise RuntimeError(f"Expected 196 new portrait slots, got {len(slots)}")

# Assign by closest aspect ratio, starting with the most elongated slots. This
# keeps full portraits visible instead of cropping or shrinking them into tiny
# landscape cells.
unused = set(range(len(pool)))
for slot in sorted(slots, key=lambda item: -item["target_aspect"]):
    def score(index):
        art = pool[index]
        return (abs(math.log((art["height"] / art["width"]) / slot["target_aspect"])), index)
    chosen = min(unused, key=score)
    unused.remove(chosen)
    slot["art"] = pool[chosen]
if unused:
    raise RuntimeError("Unassigned artworks remain")

# The old HP_Portraits2 "Mona" was too small (65x53 in the atlas crop) and
# looked blurry with a cut frame. Replace exactly that slot, in place, with a
# clean 512x512 public-domain Wikimedia reproduction. Keep every other slot
# assignment unchanged. The remaining base-art item simply leaves the hall.
mona_path = INV / "External" / "Wikimedia" / "MonaLisa" / "MonaLisa_512.jpg"
if not mona_path.is_file():
    raise FileNotFoundError(mona_path)
mona_image = load_rgba(mona_path)
mona_art = {
    "group": "wikimedia_mona_lisa",
    "source": "Wikimedia Commons",
    "detail": "MonaLisa_512.jpg",
    "image": mona_image,
    "width": mona_image.width,
    "height": mona_image.height,
    "rgba_sha256": rgba_hash(mona_image),
    "source_size": mona_image.size,
    "source_rgba_sha256": rgba_hash(mona_image),
    "crop_box": (0, 0, mona_image.width, mona_image.height),
    "frame_removed": False,
    "processing": "copy_public_domain",
    "clean_image": mona_image,
    "clean_width": mona_image.width,
    "clean_height": mona_image.height,
    "clean_rgba_sha256": rgba_hash(mona_image),
    "upscaled": False,
    "upscale_model": "",
    "clean_name": "wikimedia_mona_lisa__MonaLisa_512",
}
replaced = 0
for slot in slots:
    if slot["art"]["source"] == "atlas:5110ba1b5c534c86":
        slot["art"] = mona_art
        replaced += 1
if replaced != 1:
    raise RuntimeError(f"Expected to replace one low-resolution Mona crop, replaced {replaced}")

# Eight source crops are not portraits at all: six are narrow strips cut off by
# the original atlas texture edges (a sliver of a head or only a frame), and two
# more are similarly incomplete/barely legible fragments. Replace those slots
# in place with complete public-domain reproductions from Wikimedia Commons.
BROKEN_FRAGMENT_REPLACEMENTS = {
    "atlas:f71475a7f2b31555": "Girl_with_a_Pearl_Earring.jpg",
    "atlas:c6d2fc49b00e5b14": "Lady_with_an_Ermine.jpg",
    "atlas:d80eda3ae8c6bddc": "The_Laughing_Cavalier.jpg",
    "atlas:0ceccbfb181bec40": "The_Blue_Boy.jpg",
    "atlas:ec5e3edec5573ed9": "Van_Gogh_Self-portrait_with_Felt_Hat.jpg",
    "atlas:b9af38b876c733d1": "The_Astronomer.jpg",
    "atlas:57997a2a0b6a4068": "Petrus_Christus_Portrait_of_a_Young_Woman.jpg",
    "atlas:c1f18f9934c5f129": "Girl_with_a_Red_Hat.jpg",
}
WIKIMEDIA_PORTRAITS = INV / "External" / "Wikimedia" / "Portraits"
for source_id, filename in BROKEN_FRAGMENT_REPLACEMENTS.items():
    path = WIKIMEDIA_PORTRAITS / filename
    if not path.is_file():
        raise FileNotFoundError(path)
    source_image = load_rgba(path)
    source_size = source_image.size
    scale = min(1.0, 640.0 / max(source_image.size))
    if scale < 1.0:
        source_image = source_image.resize(
            (max(1, round(source_image.width * scale)), max(1, round(source_image.height * scale))),
            Image.Resampling.LANCZOS,
        )
    replacement = {
        "group": "wikimedia_portrait",
        "source": "Wikimedia Commons/Portraits",
        "detail": filename,
        "image": source_image,
        "width": source_image.width,
        "height": source_image.height,
        "rgba_sha256": rgba_hash(source_image),
        "source_size": source_size,
        "source_rgba_sha256": rgba_hash(load_rgba(path)),
        "crop_box": (0, 0, source_size[0], source_size[1]),
        "frame_removed": False,
        "processing": "resize_long_side_640",
        "clean_image": source_image,
        "clean_width": source_image.width,
        "clean_height": source_image.height,
        "clean_rgba_sha256": rgba_hash(source_image),
        "upscaled": False,
        "upscale_model": "",
        "clean_name": "wikimedia_portrait__" + re.sub(r"\.(png|jpg|jpeg)$", "", filename, flags=re.IGNORECASE),
    }
    matches = [slot for slot in slots if slot["art"]["source"] == source_id]
    if len(matches) != 1:
        raise RuntimeError(f"Expected exactly one slot for {source_id}, got {len(matches)}")
    matches[0]["art"] = replacement

# The HP2 atlases also contain the same painting more than once (with slightly
# different crops), very small faces, cut-off atlas strips and a dress-only
# decorative decal. Kept artwork quality is not enough: a hall must not show
# the same picture twice. The mapping below replaces each such leftover with
# a visually different, high-resolution public-domain painting from the Art
# Institute of Chicago's open-access collection.
AIC_PORTRAITS = INV / "External" / "AIC" / "Portraits"
aic_replacements = read_csv(INV / "External" / "AIC" / "replacements.csv")
if len(aic_replacements) != 49:
    raise RuntimeError(f"Expected 49 AIC replacements, got {len(aic_replacements)}")
for row in aic_replacements:
    source_id = row["source_id"]
    filename = row["aic_file"]
    path = AIC_PORTRAITS / filename
    if not path.is_file():
        raise FileNotFoundError(path)
    source_image = load_rgba(path)
    source_size = source_image.size
    scale = min(1.0, 640.0 / max(source_image.size))
    if scale < 1.0:
        source_image = source_image.resize(
            (max(1, round(source_image.width * scale)), max(1, round(source_image.height * scale))),
            Image.Resampling.LANCZOS,
        )
    replacement = {
        "group": "aic_portrait",
        "source": "Art Institute of Chicago (public domain)",
        "detail": filename,
        "image": source_image,
        "width": source_image.width,
        "height": source_image.height,
        "rgba_sha256": rgba_hash(source_image),
        "source_size": source_size,
        "source_rgba_sha256": rgba_hash(load_rgba(path)),
        "crop_box": (0, 0, source_size[0], source_size[1]),
        "frame_removed": False,
        "processing": "resize_long_side_640",
        "clean_image": source_image,
        "clean_width": source_image.width,
        "clean_height": source_image.height,
        "clean_rgba_sha256": rgba_hash(source_image),
        "upscaled": False,
        "upscale_model": "",
        "clean_name": "aic_portrait__" + re.sub(r"\.(png|jpg|jpeg)$", "", filename, flags=re.IGNORECASE),
    }
    matches = [slot for slot in slots if slot["art"]["source"] == source_id]
    if len(matches) != 1:
        raise RuntimeError(f"Expected exactly one slot for AIC replacement {source_id}, got {len(matches)}")
    matches[0]["art"] = replacement

# The automatic frame detector can stop inside a painting, cutting a head or
# the side of the composition. Re-crop these four known cases from the raw
# source after the layout has been matched, so the verified hall arrangement
# stays unchanged while the clean library receives the full paintings.
manual_full_count = 0
for slot in slots:
    art = slot["art"]
    box = MANUAL_FULL_CROPS.get(art["detail"])
    if not box:
        continue
    raw = raw_hp2_art_image(art)
    corrected = raw.crop(box)
    art["clean_image"] = corrected
    art["clean_width"], art["clean_height"] = corrected.size
    art["clean_rgba_sha256"] = rgba_hash(corrected)
    art["crop_box"] = box
    art["processing"] = "manual_full_art_crop"
    art["image"] = corrected
    art["width"], art["height"] = corrected.size
    art["rgba_sha256"] = rgba_hash(corrected)
    art["upscaled"] = False
    art["upscale_model"] = ""
    manual_full_count += 1
if manual_full_count != len(MANUAL_FULL_CROPS):
    raise RuntimeError(
        f"Expected {len(MANUAL_FULL_CROPS)} manual full crops, applied {manual_full_count}"
    )

# Optional AI-upscaled derivatives live next to the untouched clean library.
# Only selected files are present in CleanPortraitsUpscaled; they are used for
# the final panels while the clean source remains the record of the original.
upscaled_count = 0
for slot in slots:
    art = slot["art"]
    upscaled_path = UPSCALED_LIBRARY / (art["clean_name"] + ".png")
    if not upscaled_path.is_file():
        continue
    if art.get("upscaled"):
        continue
    upscaled = load_rgba(upscaled_path)
    if upscaled.size != (art["clean_width"] * 4, art["clean_height"] * 4):
        raise RuntimeError(
            f"Upscaled image {upscaled_path.name} is {upscaled.size}, expected "
            f"{(art['clean_width'] * 4, art['clean_height'] * 4)}"
        )
    art["image"] = upscaled
    art["width"], art["height"] = upscaled.size
    art["rgba_sha256"] = rgba_hash(upscaled)
    art["upscaled"] = True
    art["upscale_model"] = UPSCALE_MODEL
    upscaled_count += 1
if upscaled_count != EXPECTED_UPSCALES:
    raise RuntimeError(f"Expected {EXPECTED_UPSCALES} upscaled pilot images, applied {upscaled_count}")

used_artworks = [slot["art"] for slot in slots]
if len({item["rgba_sha256"] for item in used_artworks}) != 196:
    raise RuntimeError("The 196 hall assignments are not pixel-unique")


# Preserve Unity GUIDs and all original clean images. Display masters are keyed
# by the historical file name, even where the painting itself was replaced.
RESOURCES.mkdir(parents=True, exist_ok=True)
baseline = read_csv(ART / "baseline.csv")
if [a["clean_name"] + ".png" for a in used_artworks] != [a["clean_file"] for a in baseline]:
    raise ValueError("Review restoration mappings after changing portrait order")
AUDIT.mkdir(parents=True, exist_ok=True)

runtime_rows = []
art_rows = []
panel_rows = []
style_counter = 0
for build_index, build in enumerate(sorted(panel_builds, key=lambda item: item["panel"]["panel_id"])):
    panel = build["panel"]
    number = panel["panel_id"].rsplit("/", 1)[-1]
    resource = "GRS_" + number
    scale = 2048 // max(build["width"], build["height"])
    canvas = Image.new("RGBA", (build["width"]*scale, build["height"]*scale))
    used_art = []
    used_styles = []
    for slot in build["slots"]:
        style_index = style_counter % len(STYLE_NAMES)
        style_counter += 1
        slot["frame_style"] = style_index
        art = slot["art"]
        master = ART / "Masters" / (art["clean_name"] + ".png")
        with Image.open(master) as image:
            if min(image.size) < 512:
                raise ValueError(master)
            art["master_size"] = "%dx%d" % image.size
            art["master_sha"] = rgba_hash(image.convert("RGBA"))
            art["master_path"] = master.relative_to(INV).as_posix()
            art["cell"] = tuple(n*scale for n in slot["rect"])
            draw_slot(canvas, art["cell"], image, style_index)
        used_art.append(slot["art"])
        used_styles.append(style_index)
    target = RESOURCES / (resource + ".png")
    canvas.save(target)
    center = build["center"]
    normal = build["normal"]
    runtime_rows.append({
        "panel_id": panel["panel_id"],
        "placement_id": panel["placement_id"],
        "resource": resource,
        "surface": int(build["placement"]["surface"]),
        "center": center,
        "normal": normal,
        "width_m": build["physical_width"],
        "height_m": build["physical_height"],
    })
    panel_rows.append({
        "panel_id": panel["panel_id"],
        "placement_id": panel["placement_id"],
        "old_texture": panel["texture"],
        "old_frame_appearances": panel["frame_appearances"],
        "new_portraits": build["count"],
        "resource": resource,
        "canvas_px": "%dx%d" % canvas.size,
        "physical_width_m": f"{build['physical_width']:.6f}",
        "physical_height_m": f"{build['physical_height']:.6f}",
        "center_unity": " ".join(f"{v:.6f}" for v in center),
        "normal_unity": " ".join(f"{v:.3f}" for v in normal),
        "artworks": ";".join(art["source"] for art in used_art),
        "frame_styles": ";".join(STYLE_NAMES[style] for style in used_styles),
    })
    for art, style_index in zip(used_art, used_styles):
        pos = len(art_rows)+1
        replacement = SLOTS.index(pos) if pos in SLOTS else None
        art_rows.append({
            "display_file": art["master_path"],
            "display_size": art["master_size"],
            "display_sha256": art["master_sha"],
            "cell_xywh": " ".join(map(str,art["cell"])),
            "replacement": f"academy{replacement//6+1}.png#{replacement%6+1}" if replacement is not None else "",
            "panel_id": panel["panel_id"],
            "resource": resource,
            "group": art["group"],
            "source": art["source"],
            "detail": art["detail"],
            "size_px": f"{art['width']}x{art['height']}",
            "clean_size_px": f"{art['clean_width']}x{art['clean_height']}",
            "rgba_sha256": art["rgba_sha256"],
            "original_size_px": f"{art['source_size'][0]}x{art['source_size'][1]}",
            "crop_ltrb": " ".join(str(value) for value in art["crop_box"]),
            "frame_removed": "yes" if art["frame_removed"] else "no",
            "processing": art["processing"],
            "upscaled": "yes" if art["upscaled"] else "no",
            "upscale_model": art["upscale_model"],
            "frame_style": STYLE_NAMES[style_index],
            "clean_file": art["clean_name"] + ".png",
        })

if len(runtime_rows) != 67:
    raise RuntimeError(f"Expected 67 runtime entries, got {len(runtime_rows)}")
if len(art_rows) != 196 or len({row["rgba_sha256"] for row in art_rows}) != 196:
    raise RuntimeError(f"Expected 196 unique clean paintings, got {len(art_rows)}")
style_totals = {name: sum(1 for row in art_rows if row["frame_style"] == name) for name in STYLE_NAMES}
if any(count != 49 for count in style_totals.values()):
    raise RuntimeError(f"Frame styles are not balanced: {style_totals}")
for value in (style_counter,):
    if value != 196:
        raise RuntimeError(f"Expected 196 frame assignments, got {value}")

# Publish the frame-less paintings themselves as a reusable project library.
if len({art["clean_name"] for art in used_artworks}) != 196:
    raise RuntimeError("Clean-library file names are not unique")
CLEAN_LIBRARY.mkdir(parents=True, exist_ok=True)
clean_rows = []
for art in used_artworks:
    target = CLEAN_LIBRARY / (art["clean_name"] + ".png")
    if not target.exists() or rgba_hash(load_rgba(target)) != art["clean_rgba_sha256"]:
        art["clean_image"].save(target)
    clean_rows.append({
        "clean_file": art["clean_name"] + ".png",
        "group": art["group"],
        "source": art["source"],
        "detail": art["detail"],
        "source_size_px": f"{art['source_size'][0]}x{art['source_size'][1]}",
        "crop_ltrb": " ".join(str(value) for value in art["crop_box"]),
        "clean_size_px": f"{art['clean_width']}x{art['clean_height']}",
        "frame_removed": "yes" if art["frame_removed"] else "no",
        "processing": art["processing"],
        "source_rgba_sha256": art["source_rgba_sha256"],
        "clean_rgba_sha256": art["clean_rgba_sha256"],
        "upscaled": "yes" if art["upscaled"] else "no",
        "upscale_model": art["upscale_model"],
    })
write_csv(CLEAN_LIBRARY / "manifest.csv", clean_rows)


def f(value: float) -> str:
    return f"{value:.6f}f"


lines = [
    "// <auto-generated>",
    "// Built by tools/grand_staircase_portraits.py. Do not edit by hand.",
    "// </auto-generated>",
    "using UnityEngine;",
    "",
    "namespace Hp2.Preview",
    "{",
    "    internal static class GrandStaircasePortraitData",
    "    {",
    "        internal readonly struct Entry",
    "        {",
    "            internal readonly string Resource;",
    "            internal readonly int Surface;",
    "            internal readonly Vector3 Center;",
    "            internal readonly Vector3 Normal;",
    "            internal readonly float Width, Height;",
    "",
    "            internal Entry(string resource, int surface, Vector3 center, Vector3 normal, float width, float height)",
    "            {",
    "                Resource = resource;",
    "                Surface = surface;",
    "                Center = center;",
    "                Normal = normal;",
    "                Width = width;",
    "                Height = height;",
    "            }",
    "        }",
    "",
    "        internal static readonly Entry[] Entries =",
    "        {",
]
for row in runtime_rows:
    c, n = row["center"], row["normal"]
    lines.append(
        f'            new Entry("{row["resource"]}", {row["surface"]}, new Vector3({f(c[0])}, {f(c[1])}, {f(c[2])}), '
        f'new Vector3({f(n[0])}, {f(n[1])}, {f(n[2])}), {f(row["width_m"])}, {f(row["height_m"])}),'
    )
lines += ["        };", "    }", "}", ""]
DATA_CS.write_text("\n".join(lines), encoding="utf-8-sig")

write_csv(AUDIT / "artworks.csv", art_rows)
write_csv(AUDIT / "panels.csv", panel_rows)
write_csv(AUDIT / "runtime_entries.csv", runtime_rows)

groups = defaultdict(int)
for item in used_artworks:
    groups[item["group"]] += 1
summary = [
    f"source artwork pool: {len(pool)}",
    f"panels replaced: {len(runtime_rows)}",
    f"new visible portraits: {len(art_rows)}",
    "original pool by source: " + ", ".join(f"{k}={groups[k]}" for k in sorted(groups)),
    f"display masters: {len(art_rows)} (min side 512), including {len(SLOTS)} new paintings",
    "frame styles: " + ", ".join(f"{k}={v}" for k, v in style_totals.items()),
    f"upscaled pilot images: {sum(1 for item in used_artworks if item['upscaled'])} ({UPSCALE_MODEL})",
    f"clean library: {CLEAN_LIBRARY} ({len(clean_rows)} PNGs, manifest.csv)",
]
(AUDIT / "summary.txt").write_text("\n".join(summary) + "\n", encoding="utf-8")

# Contact sheet of the generated replacement panels.
thumb_width, thumb_height, columns = 330, 360, 4
sheet = Image.new("RGB", (columns * thumb_width, math.ceil(len(runtime_rows) / columns) * (thumb_height + 28)),
                  (27, 24, 22))
draw = ImageDraw.Draw(sheet)
for index, row in enumerate(runtime_rows):
    x = (index % columns) * thumb_width
    y = (index // columns) * (thumb_height + 28)
    image = Image.open(RESOURCES / (row["resource"] + ".png")).convert("RGBA")
    image.thumbnail((thumb_width - 16, thumb_height - 8))
    wall = Image.new("RGBA", image.size, (104, 72, 54, 255))
    wall.alpha_composite(image)
    sheet.paste(wall.convert("RGB"), (x + (thumb_width - image.width) // 2, y + 4))
    draw.text((x + 6, y + thumb_height + 4), row["resource"] + "  " + row["panel_id"].rsplit("/", 1)[-1],
              fill=(235, 228, 216))
sheet.save(AUDIT / "replacement_contact.png")

print("\n".join(summary))
print("Unity resources:", RESOURCES)
print("Generated C#:", DATA_CS)
