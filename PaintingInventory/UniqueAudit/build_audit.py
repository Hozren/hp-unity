"""Build the read-only uniqueness audit for HP2 wall portraits.

The inputs are the existing PaintingInventory catalog files. No game files are
modified. Run this script from any directory:

    python build_audit.py
"""

from __future__ import annotations

import collections
import csv
import hashlib
import json
import math
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
PNG_DIR = ROOT / "png"

# A full picture surface must display at least this fraction of its texture.
# Lower-area assignments are frame edges and other thin decorative strips.
FULL_SURFACE_AREA = 0.20

# Every Lockhart wall portrait is story/lesson content. This includes the
# unused reserve portrait, which must not be spent as generic decoration.
LOCKHART_TEXTURES = {
    "HP_Portraits2.APortraits.LockH_portrait_01",
    "HP_Portraits2.APortraits.LockH_portrait_02",
    "HP_Portraits2.APortraits.LockH_portrait_03",
    "rictusempra.Details.Lock_Back_RC",
    "rictusempra.Details.Lock_Front_RC",
    "rictusempra.Details.Lock_profile_RC",
    "rictusempra.Details.LockH_portrait_01_Rc",
    "Rictusempra.Details.LockH_portrait_02_Rc",
}


def is_lockhart(texture: str) -> bool:
    return texture in LOCKHART_TEXTURES


def read_csv(name: str) -> list[dict[str, str]]:
    with (ROOT / name).open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def write_csv(name: str, rows: list[dict], fields: list[str]) -> None:
    with (HERE / name).open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=fields, extrasaction="ignore")
        writer.writeheader()
        writer.writerows(rows)


textures = {row["texture"]: row for row in read_csv("textures.csv")}
placements = read_csv("placements.csv")
atlas_slots = read_csv("atlas_slots.csv")


def area(row: dict[str, str]) -> float:
    texture = textures[row["texture"]]
    if not row["uv_min_texels"]:
        return 0.0
    u0, v0 = map(float, row["uv_min_texels"].split())
    u1, v1 = map(float, row["uv_max_texels"].split())
    return abs((u1 - u0) * (v1 - v0)) / (
        int(texture["width_px"]) * int(texture["height_px"])
    )


def uv_rect(row: dict[str, str]) -> tuple[float, float, float, float]:
    u0, v0 = map(float, row["uv_min_texels"].split())
    u1, v1 = map(float, row["uv_max_texels"].split())
    return min(u0, u1), min(v0, v1), max(u0, u1), max(v0, v1)


def material_key(row: dict[str, str]) -> tuple:
    if row["source"] == "world":
        return ("world", row["id"])
    return (row["map"], row["actor"], row["texture"])


def roles_of(rows: list[dict[str, str]]) -> set[str]:
    return {
        role
        for row in rows
        for role in row["role"].split("|")
        if role
    }


def representative(rows: list[dict[str, str]]) -> dict[str, str]:
    # FPoly is the visible brush geometry. BSP projections on the same mover
    # can extend past that geometry, so prefer FPoly when both exist.
    for source in ("mover_fpoly", "world"):
        candidates = [row for row in rows if row["source"] == source]
        if candidates:
            return max(candidates, key=area)
    return max(rows, key=area)


# Exact crop identity for every marked atlas rectangle.
atlas_cells: dict[str, list[dict]] = collections.defaultdict(list)
cell_key: dict[str, str] = {}
cell_alias: dict[str, set[str]] = collections.defaultdict(set)
for slot in atlas_slots:
    atlas_cells[slot["texture"]].append(slot)
    image = Image.open(ROOT / slot["png"]).convert("RGBA")
    left, top = int(slot["left_px"]), int(slot["top_px"])
    width, height = int(slot["width_px"]), int(slot["height_px"])
    crop = image.crop((left, top, left + width, top + height))
    digest = hashlib.sha256(crop.tobytes()).hexdigest()[:16]
    cell_key[slot["id"]] = digest
    cell_alias[digest].add(slot["id"])


def atlas_art_id(slot: dict) -> str:
    return "atlas:" + cell_key[slot["id"]]


# Canonical names for identical standalone images across package-local copies.
standalone_alias: dict[str, set[str]] = collections.defaultdict(set)
for texture in textures.values():
    if texture["kind"] == "portrait":
        standalone_alias[texture["rgba_sha256"][:16]].add(texture["texture"])


def standalone_art_id(texture: dict[str, str]) -> str:
    return "single:" + texture["rgba_sha256"][:16]


# A panel is one material surface with a complete picture. Collapse BSP/FPoly
# copies of the same mover face by grouping on material_key.
surface_groups: dict[tuple, list[dict[str, str]]] = collections.defaultdict(list)
for row in placements:
    if textures[row["texture"]]["kind"] not in ("portrait", "atlas"):
        continue
    if area(row) < FULL_SURFACE_AREA:
        continue
    surface_groups[material_key(row)].append(row)


def frame_instances(row: dict[str, str]) -> list[tuple[str, str, int, int]]:
    """Return every portrait rectangle whose centre falls in the tiled UV area."""
    texture = textures[row["texture"]]
    if texture["kind"] != "atlas":
        # A standalone portrait can cover only part of its texture. Its
        # off-centre UV window is still one complete picture surface.
        return [(standalone_art_id(texture), texture["texture"], 0, 0)]
    width, height = int(texture["width_px"]), int(texture["height_px"])
    u0, v0, u1, v1 = uv_rect(row)
    x0, x1 = sorted((u0, u1))
    y0, y1 = sorted((-v1, -v0))
    rectangles = atlas_cells[texture["texture"]]
    result = []
    for slot in rectangles:
        cx = int(slot["left_px"]) + int(slot["width_px"]) / 2
        cy = int(slot["top_px"]) + int(slot["height_px"]) / 2
        art = atlas_art_id(slot)
        for kx in range(math.floor((x0 - cx) / width), math.floor((x1 - cx) / width) + 1):
            for ky in range(math.floor((y0 - cy) / height), math.floor((y1 - cy) / height) + 1):
                px, py = cx + kx * width, cy + ky * height
                if x0 - 1e-6 <= px <= x1 + 1e-6 and y0 - 1e-6 <= py <= y1 + 1e-6:
                    result.append((art, slot["id"], kx, ky))
    return result


panels: list[dict] = []
for key, rows in surface_groups.items():
    row = representative(rows)
    frames = frame_instances(row)
    if not frames:
        # An atlas trim can have no complete marked portrait rectangle in its
        # displayed UV region. Such a surface is not a portrait panel.
        continue
    roles = roles_of(rows)
    panels.append(
        {
            "panel_id": row["id"] if len(key) == 2 else f"{row['map']}/{row['actor']}/{row['texture']}",
            "placement_id": row["id"],
            "map": row["map"],
            "scope": "decorative" if roles == {"decoration"} else "interactive",
            "roles": "|".join(sorted(roles)),
            "texture": row["texture"],
            "kind": textures[row["texture"]]["kind"],
            "actor": row["actor"],
            "source": row["source"],
            "protected": "yes" if is_lockhart(row["texture"]) else "no",
            "protected_reason": "Lockhart: сюжетный портрет или грань механизма; замена запрещена"
            if is_lockhart(row["texture"])
            else "",
            "center_uu": row["center_uu"],
            "frame_appearances": len(frames),
            "unique_artworks": len({art for art, _, _, _ in frames}),
            "repeated_copies": len(frames) - len({art for art, _, _, _ in frames}),
            "artworks": ";".join(sorted({art for art, _, _, _ in frames})),
            "frames": frames,
        }
    )

panels.sort(key=lambda panel: (panel["map"], panel["panel_id"]))


def find_alias(art_id: str) -> str:
    if art_id.startswith("single:"):
        return " / ".join(sorted(standalone_alias[art_id[7:]]))
    return " / ".join(sorted(cell_alias[art_id[6:]]))


# Aggregate used art across panels.
art: dict[str, dict] = {}
for panel in panels:
    for art_id, _, _, _ in panel["frames"]:
        info = art.setdefault(
            art_id,
            {
                "art_id": art_id,
                "status": "used",
                "source": "standalone" if art_id.startswith("single:") else "atlas_cell",
                "protected": panel["protected"] == "yes",
                "frame_appearances": 0,
                "decorative_frames": 0,
                "interactive_frames": 0,
                "panel_ids": set(),
                "maps": set(),
                "decorative_panels": set(),
                "interactive_panels": set(),
            },
        )
        if panel["protected"] == "yes":
            info["protected"] = True
        info["frame_appearances"] += 1
        info[f"{panel['scope']}_frames"] += 1
        info["panel_ids"].add(panel["panel_id"])
        info["maps"].add(panel["map"])
        info[f"{panel['scope']}_panels"].add(panel["panel_id"])


# Unique original portraits which are not on any map. Some of these are
# occupied/empty companion states, so 27 is an upper bound for decorative use.
used_texture_names = {row["texture"] for row in placements}
used_standalone_hashes = {
    texture["rgba_sha256"]
    for texture in textures.values()
    if texture["kind"] == "portrait" and texture["texture"] in used_texture_names
}
spare_groups: dict[str, list[str]] = collections.defaultdict(list)
spare_duplicates_of_used = 0
for texture in textures.values():
    if texture["kind"] != "portrait" or texture["texture"] in used_texture_names:
        continue
    digest = texture["rgba_sha256"]
    if digest in used_standalone_hashes:
        spare_duplicates_of_used += 1
        continue
    spare_groups[digest].append(texture["texture"])

for digest, names in spare_groups.items():
    art_id = "single:" + digest[:16]
    # A spare can be identical to used standalone art via the full digest.
    if art_id in art:
        continue
    protected = any(is_lockhart(name) for name in names)
    art[art_id] = {
        "art_id": art_id,
        "status": "protected_unused" if protected else "spare",
        "source": "standalone",
        "protected": protected,
        "frame_appearances": 0,
        "decorative_frames": 0,
        "interactive_frames": 0,
        "panel_ids": set(),
        "maps": set(),
        "decorative_panels": set(),
        "interactive_panels": set(),
        "_names": names,
    }


def art_alias(info: dict) -> str:
    if "_names" in info:
        return " / ".join(sorted(info["_names"]))
    return find_alias(info["art_id"])


art_rows = []
for info in sorted(art.values(), key=lambda item: (-item["frame_appearances"], item["art_id"])):
    art_rows.append(
        {
            "art_id": info["art_id"],
            "status": info["status"],
            "source": info["source"],
            "protected": "yes" if info["protected"] else "no",
            "frames": info["frame_appearances"],
            "decorative_frames": info["decorative_frames"],
            "interactive_frames": info["interactive_frames"],
            "panels": len(info["panel_ids"]),
            "decorative_panels": len(info["decorative_panels"]),
            "interactive_panels": len(info["interactive_panels"]),
            "maps": len(info["maps"]),
            "aliases": art_alias(info),
        }
    )

used_art_count = sum(info["status"] == "used" for info in art.values())
spare_art_count = sum(info["status"] == "spare" for info in art.values())

scopes = {
    "all_unprotected_panels": lambda panel: panel["protected"] == "no",
    "decorative_unprotected_panels": lambda panel: panel["protected"] == "no"
    and panel["scope"] == "decorative",
    "interactive_unprotected_panels": lambda panel: panel["protected"] == "no"
    and panel["scope"] == "interactive",
    "decorative_standalone_unprotected_panels": lambda panel: panel["protected"] == "no"
    and panel["scope"] == "decorative"
    and panel["kind"] == "portrait",
    "decorative_atlas_unprotected_panels": lambda panel: panel["protected"] == "no"
    and panel["scope"] == "decorative"
    and panel["kind"] == "atlas",
}
scope_rows = []
for name, select in scopes.items():
    selected = [panel for panel in panels if select(panel)]
    frames = [frame for panel in selected for frame in panel["frames"]]
    unique_art = {frame[0] for frame in frames}
    scope_rows.append(
        {
            "scope": name,
            "panels": len(selected),
            "frame_appearances": len(frames),
            "unique_artworks_now": len(unique_art),
            "spare_unique_artworks": spare_art_count,
            "new_images_for_unique_panels": max(0, len(selected) - len(unique_art) - spare_art_count),
            "new_images_for_unique_frames": max(0, len(frames) - len(unique_art) - spare_art_count),
        }
    )


panel_rows = []
for panel in panels:
    panel_rows.append({key: value for key, value in panel.items() if key != "frames"})

write_csv(
    "panels.csv",
    panel_rows,
    [
        "panel_id",
        "placement_id",
        "map",
        "scope",
        "roles",
        "texture",
        "kind",
        "actor",
        "source",
        "protected",
        "protected_reason",
        "center_uu",
        "frame_appearances",
        "unique_artworks",
        "repeated_copies",
        "artworks",
    ],
)
write_csv(
    "artworks.csv",
    art_rows,
    [
        "art_id",
        "status",
        "source",
        "protected",
        "frames",
        "decorative_frames",
        "interactive_frames",
        "panels",
        "decorative_panels",
        "interactive_panels",
        "maps",
        "aliases",
    ],
)
write_csv(
    "uniqueness_targets.csv",
    scope_rows,
    [
        "scope",
        "panels",
        "frame_appearances",
        "unique_artworks_now",
        "spare_unique_artworks",
        "new_images_for_unique_panels",
        "new_images_for_unique_frames",
    ],
)

# Sanity checks which make accidental catalog drift visible.
material_instances = {
    material_key(row)
    for row in placements
}
full_surface_count = len(surface_groups)
panel_count = len(panels)
frame_count = sum(panel["frame_appearances"] for panel in panels)
assert len(placements) == 267
assert len(material_instances) == 189
assert full_surface_count == 175
assert panel_count == 175
assert frame_count == 486
assert used_art_count == 97
assert spare_art_count == 26
protected_panels = [panel for panel in panels if panel["protected"] == "yes"]
assert len(protected_panels) == 28
assert sum(panel["frame_appearances"] for panel in protected_panels) == 28
protected_used_art_count = sum(
    info["protected"] and info["status"] == "used" for info in art.values()
)
protected_unused_art_count = sum(info["status"] == "protected_unused" for info in art.values())
assert protected_used_art_count == 5
assert protected_unused_art_count == 1

write_csv(
    "protected_lockhart_panels.csv",
    protected_panels,
    [
        "panel_id",
        "placement_id",
        "map",
        "scope",
        "roles",
        "texture",
        "kind",
        "actor",
        "source",
        "center_uu",
        "frame_appearances",
        "protected",
        "protected_reason",
    ],
)

summary = {
    "raw_placement_rows": len(placements),
    "material_instances": len(material_instances),
    "full_picture_surfaces": full_surface_count,
    "picture_bearing_panels": panel_count,
    "frame_appearances": frame_count,
    "decorative_panels": sum(panel["scope"] == "decorative" for panel in panels),
    "decorative_frame_appearances": sum(
        panel["frame_appearances"] for panel in panels if panel["scope"] == "decorative"
    ),
    "interactive_panels": sum(panel["scope"] == "interactive" for panel in panels),
    "used_unique_artworks": used_art_count,
    "usable_unused_unique_artworks": spare_art_count,
    "protected_panels": len(protected_panels),
    "protected_frame_appearances": sum(panel["frame_appearances"] for panel in protected_panels),
    "protected_used_artworks": protected_used_art_count,
    "protected_unused_artworks": protected_unused_art_count,
    "all_unused_unique_artworks_including_protected": spare_art_count
    + protected_unused_art_count,
    "spare_texture_duplicates_of_used": spare_duplicates_of_used,
    "targets": scope_rows,
}
(HERE / "summary.json").write_text(
    json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
)


# A compact visual index of the unused, pixel-unique originals.
spare_infos = [info for info in art.values() if info["status"] == "spare"]
spare_infos.sort(key=lambda info: info["_names"][0].lower())
font = ImageFont.load_default()
columns, cell_width, cell_height, label_height = 7, 164, 142, 29
rows = math.ceil(len(spare_infos) / columns)
sheet = Image.new("RGB", (columns * cell_width, rows * (cell_height + label_height)), (35, 35, 35))
draw = ImageDraw.Draw(sheet)
for index, info in enumerate(spare_infos):
    texture_name = sorted(info["_names"])[0]
    x = (index % columns) * cell_width
    y = (index // columns) * (cell_height + label_height)
    image = Image.open(PNG_DIR / (texture_name + ".png")).convert("RGBA")
    image.thumbnail((cell_width - 12, cell_height - 8))
    background = Image.new("RGBA", image.size, (72, 72, 72, 255))
    background.alpha_composite(image)
    sheet.paste(background.convert("RGB"), (x + (cell_width - image.width) // 2, y + 4))
    draw.text((x + 5, y + cell_height + 4), texture_name.split(".")[-1], font=font, fill=(235, 235, 235))
    if len(info["_names"]) > 1:
        draw.text((x + 5, y + cell_height + 15), "+ pixel alias", font=font, fill=(180, 180, 180))
sheet.save(HERE / "available_spares.png")

print(json.dumps(summary, ensure_ascii=False, indent=2))
