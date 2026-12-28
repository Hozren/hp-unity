"""Extract the new portrait paintings from Order of the Phoenix and Half-Blood Prince.

HP5/HP6 store textures as FSH files inside MRTS archives. This script reads the
archives in place, decodes the needed DXT1 textures and writes only the new
portraits into this folder. The source games are never modified.
"""

from __future__ import annotations

import csv
import hashlib
import math
import os
import re
import shutil
import struct
import subprocess
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


HERE = Path(__file__).resolve().parent
OOTP = Path(os.environ.get("HP5_ROOT", "D:/R.G. Catalyst/Harry Potter and the Order of the Phoenix"))
HBP = Path(os.environ.get("HP6_ROOT", "D:/R.G. Catalyst/Harry Potter and the Half-Blood Prince/pc"))

# Only genuinely new portraits were selected. OOTP/HBP reuse almost all of their
# other painted portraits from PoA (and each other); those duplicates, frames,
# windows, interiors, landscapes and the DXT5 wall trim are deliberately skipped.
SELECTION = {
    "OOTP": {
        "wt_tp_painting_g1_greylady_cm.fsh": ("OOTP_GreyLady.png", "Grey Lady portrait"),
        "wt_tp_painting_g2_fatfriar_cm.fsh": ("OOTP_FatFriar.png", "Fat Friar portrait"),
        "wt_tp_painting_g3_bloodybaron_cm.fsh": ("OOTP_BloodyBaron.png", "Bloody Baron portrait"),
        "wt_tp_painting_g4_nhnick_cm.fsh": ("OOTP_NearlyHeadlessNick.png", "Nearly Headless Nick portrait"),
        "wt_tp_painting_mrsblack_cm.fsh": ("OOTP_MrsBlack.png", "Mrs Black portrait"),
        "wt_pan_shepherdess_01.fsh": ("OOTP_Shepherdess.png", "Complete single-frame shepherdess painting"),
    },
    "HBP": {
        "wt_tp_painting26_cm.fsh": ("HBP_Painting26.png", "Bust portrait with coat of arms"),
        "wt_tp_painting27_cm.fsh": ("HBP_Painting27.png", "Bust portrait with coat of arms"),
        "wt_tp_painting28_cm.fsh": ("HBP_Painting28.png", "Bust portrait with coat of arms"),
    },
}

ANIMATED_GROUPS = (
    "bubbles",
    "bubbles_a",
    "carpet",
    "carpet_a",
    "cart",
    "couple",
    "flowerknight",
    "girls",
    "knight",
    "motherandbaby",
    "nod",
    "posey",
    "reader",
    "skeleton",
    "sleeping",
    "swing",
    "witch",
)
ANIMATED_LAYERS = ("eyebrow", "staring_eye")
FPS = 8

LIVING_SHEETS = (
    "wt_pan_basilfronsac_cm.fsh",
    "wt_pan_boristhebewildered.fsh",
    "wt_pan_damaradodderidge.fsh",
    "wt_pan_edwardrabnott.fsh",
    "wt_pan_elizabethburke.fsh",
    "wt_pan_fatlady_cm.fsh",
    "wt_pan_georgevonrheticus_cm.fsh",
    "wt_pan_giffordabbot.fsh",
    "wt_pan_googlestump_cm.fsh",
    "wt_pan_percivalpratt.fsh",
    "wt_pan_temeretusshanks_cm.fsh",
    "wt_pan_timothythetimid_cm.fsh",
    "wt_pan_vindictusviridian.fsh",
)

LIVING_LAYERS = (
    ("OOTP", "wt_pan_bg_beardedchap_cm.fsh", "beardedchap_background.png", "beardedchap background layer"),
    ("OOTP", "wt_pan_fg_beardedchapface_cm.fsh", "beardedchap_face_layer.png", "beardedchap foreground layer"),
    ("HBP", "wt_pan_beardedchap_01_cm.fsh", "beardedchap_hbp_01.png", "HBP beardedchap component"),
    ("HBP", "wt_pan_empty_cm.fsh", "wt_pan_empty_cm.png", "empty living-portrait state"),
)


def parse_mrts(blob: bytes) -> list[tuple[str, int, int]]:
    """Return (name, offset, size) entries from all PRGA/AGRP groups."""
    result = []
    position = 8
    while position + 12 <= len(blob):
        kind = blob[position:position + 4]
        if kind not in (b"PRGA", b"AGRP"):
            break
        group_size = struct.unpack_from("<I", blob, position + 4)[0]
        endian = ">" if kind == b"AGRP" else "<"
        count = (group_size - 0x1C) // 0x28
        if count < 0 or position + 0x1C + count * 0x28 > len(blob):
            break
        for index in range(count):
            record = position + 0x1C + index * 0x28
            offset, size, name_pos = struct.unpack_from(endian + "III", blob, record + 0x18)
            if name_pos >= len(blob):
                continue
            name_end = blob.find(b"\0", name_pos)
            if name_end < 0:
                continue
            result.append((blob[name_pos:name_end].decode("utf-8", "replace"), offset, size))
        position += group_size
    return result


def candidate_archives(root: Path):
    return (
        sorted(root.rglob("*.str"))
        + sorted(root.rglob("*.str.ffs"))
        + sorted(root.rglob("*.str.shd"))
    )


def collect_pan_entries(root: Path) -> dict[str, tuple[bytes, str, str]]:
    """Index colour `wt_pan_*` textures; nm/sm/bm maps are not artwork."""
    result: dict[str, tuple[bytes, str, str]] = {}
    for archive in candidate_archives(root):
        blob = archive.read_bytes()
        if blob[:4] != b"MRTS":
            continue
        for name, offset, size in parse_mrts(blob):
            basename = name.replace("\\", "/").rsplit("/", 1)[-1].lower()
            if not basename.startswith("wt_pan_") or not basename.endswith(".fsh"):
                continue
            if basename.endswith(("_nm.fsh", "_sm.fsh", "_bm.fsh")):
                continue
            if basename not in result and offset + size <= len(blob):
                result[basename] = (blob[offset:offset + size], archive.relative_to(root).as_posix(), name)
    return result


def find_textures(root: Path, wanted: set[str], label: str) -> dict[str, tuple[bytes, str, str, list[str]]]:
    """Find archive entries with the requested basename."""
    found: dict[str, tuple[bytes, str, str, list[str]]] = {}
    for archive in candidate_archives(root):
        blob = archive.read_bytes()
        if blob[:4] != b"MRTS":
            continue
        for name, offset, size in parse_mrts(blob):
            basename = name.replace("\\", "/").rsplit("/", 1)[-1].lower()
            if basename not in wanted or offset + size > len(blob):
                continue
            relative = archive.relative_to(root).as_posix()
            if basename in found:
                found[basename][3].append(relative)
                continue
            found[basename] = (blob[offset:offset + size], relative, name, [relative])
    missing = wanted - set(found)
    if missing:
        raise FileNotFoundError(f"{label}: missing textures {sorted(missing)}")
    return found


def decode_fsh(blob: bytes) -> tuple[Image.Image, int]:
    """Decode the primary SHPI/FSH record (DXT1, DXT3, ARGB32 or 8-bit)."""
    if blob[:4] != b"SHPI":
        raise ValueError("not a SHPI/FSH texture")
    _, count, _ = struct.unpack_from("<II4s", blob, 4)
    if count < 1:
        raise ValueError("empty SHPI directory")
    name, offset = struct.unpack_from("<4sI", blob, 16)
    del name
    if offset + 16 > len(blob):
        raise ValueError("truncated FSH record")
    record_type = blob[offset]
    record_size = int.from_bytes(blob[offset + 1:offset + 4], "little")
    width, height = struct.unpack_from("<HH", blob, offset + 4)
    payload = blob[offset + 16:offset + record_size]
    if record_type == 0x60:       # DXT1 / BC1
        image = Image.frombytes("RGBA", (width, height), payload, "bcn", 1)
    elif record_type == 0x61:     # DXT3 / BC2
        image = Image.frombytes("RGBA", (width, height), payload, "bcn", 2)
    elif record_type == 0x62:     # DXT5 / BC3
        image = Image.frombytes("RGBA", (width, height), payload, "bcn", 3)
    elif record_type == 0x7D:     # ARGB32, stored BGRA
        image = Image.frombytes("RGBA", (width, height), payload[:width * height * 4], "raw", "BGRA")
    elif record_type == 0x7B:     # 8-bit palettized, palette in a sibling 0x2A record
        palette = None
        cursor = offset + record_size
        next_offset = min(
            [other for _, other in struct.iter_unpack("<4sI", blob[16:16 + count * 8]) if other > offset]
            or [len(blob)]
        )
        while cursor + 16 <= next_offset:
            size = int.from_bytes(blob[cursor + 1:cursor + 4], "little")
            if blob[cursor] == 0x2A:
                palette = blob[cursor + 16:cursor + size][:1024]
                break
            if size < 16:
                break
            cursor += size
        if not palette:
            raise ValueError("palettized FSH has no 0x2A palette")
        indices = payload[:width * height]
        rgba = bytearray(width * height * 4)
        for index, palette_index in enumerate(indices):
            rgba[index * 4:index * 4 + 4] = palette[palette_index * 4:palette_index * 4 + 4]
        image = Image.frombytes("RGBA", (width, height), bytes(rgba))
    else:
        raise ValueError(f"unsupported FSH record type {record_type:#04x}")
    return image, record_type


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
    sheet = Image.new(
        "RGB",
        (columns * cell_width, math.ceil(len(rows) / columns) * (cell_height + 30)),
        (36, 34, 32),
    )
    draw = ImageDraw.Draw(sheet)
    for index, row in enumerate(rows):
        x = (index % columns) * cell_width
        y = (index // columns) * (cell_height + 30)
        image = Image.open(HERE / row["output_path"]).convert("RGBA")
        image.thumbnail((cell_width - 14, cell_height - 8))
        background = Image.new("RGBA", image.size, (82, 76, 70, 255))
        background.alpha_composite(image)
        sheet.paste(background.convert("RGB"), (x + (cell_width - image.width) // 2, y + 4))
        draw.text((x + 6, y + cell_height + 4), row["asset_name"][:-4][:28], font=label, fill=(238, 230, 218))
    sheet.save(path)


manifest = []
output_dir = HERE / "portraits"
output_dir.mkdir(exist_ok=True)
for old in output_dir.glob("*.png"):
    old.unlink()
for game, root in (("OOTP", OOTP), ("HBP", HBP)):
    selection = SELECTION[game]
    found = find_textures(root, set(selection), game)
    for source_name, (output_name, note) in sorted(selection.items()):
        blob, archive, internal_name, copies = found[source_name]
        image, record_type = decode_fsh(blob)
        image = image.convert("RGBA")
        target = output_dir / output_name
        image.save(target)
        manifest.append(
            {
                "game": game,
                "asset_name": output_name,
                "output_path": target.relative_to(HERE).as_posix(),
                "width_px": image.width,
                "height_px": image.height,
                "independent_portrait": "yes",
                "source_archive": archive,
                "source_texture": internal_name,
                "fsh_record_type": f"{record_type:#04x}",
                "copies_found": len(copies),
                "rgba_sha256": sha256_rgba(image),
                "output_file_sha256": sha256_file(target),
                "notes": note,
            }
        )

pan_entries = {
    "OOTP": collect_pan_entries(OOTP),
    "HBP": collect_pan_entries(HBP),
}


def best_candidate(candidates):
    """Pick the largest decoded version; game order breaks equal-size ties."""
    best = None
    for game, basename, entry in candidates:
        blob, archive, internal_name = entry
        image, record_type = decode_fsh(blob)
        image = image.convert("RGBA")
        area = image.width * image.height
        if best is None or area > best["area"]:
            best = {
                "area": area,
                "game": game,
                "asset_name": basename,
                "image": image,
                "record_type": record_type,
                "archive": archive,
                "source_texture": internal_name,
            }
    if best is None:
        raise RuntimeError("No candidate texture found")
    return best


# Complete painted frame sequences. These are the moving portraits; the game
# cross-fades or cycles the frames. `_alt` is a duplicate copy of frame 01.
animated_root = HERE / "animated_portraits"
if animated_root.exists():
    shutil.rmtree(animated_root)
animated_root.mkdir()
animation_manifest = []

for group in ANIMATED_GROUPS:
    numbers = set()
    for game in pan_entries:
        for basename in pan_entries[game]:
            if group == "swing":
                match = re.fullmatch(rf"wt_pan_{group}(\d+)(?:_alt)?\.fsh", basename)
            else:
                match = re.fullmatch(rf"wt_pan_{group}_(\d+)(?:_alt)?\.fsh", basename)
            if match:
                numbers.add(int(match.group(1)))
    if not numbers:
        raise RuntimeError("No frames for animated group " + group)
    group_dir = animated_root / group
    group_dir.mkdir()
    for number in sorted(numbers):
        if group == "swing":
            canonical = f"wt_pan_{group}{number:02d}.fsh"
            alternate = f"wt_pan_{group}{number:02d}_alt.fsh"
        else:
            canonical = f"wt_pan_{group}_{number:02d}.fsh"
            alternate = f"wt_pan_{group}_{number:02d}_alt.fsh"
        candidates = [
            (game, canonical, pan_entries[game][canonical])
            for game in pan_entries
            if canonical in pan_entries[game]
        ]
        if not candidates:
            candidates = [
                (game, alternate, pan_entries[game][alternate])
                for game in pan_entries
                if alternate in pan_entries[game]
            ]
        chosen = best_candidate(candidates)
        image = chosen["image"]
        target = group_dir / f"frame_{number:02d}.png"
        image.save(target)
        animation_manifest.append(
            {
                "group": group,
                "frame": f"{number:02d}",
                "asset_name": target.name,
                "output_path": target.relative_to(HERE).as_posix(),
                "width_px": image.width,
                "height_px": image.height,
                "source_game": chosen["game"],
                "source_archive": chosen["archive"],
                "source_texture": chosen["source_texture"],
                "fsh_record_type": f"{chosen['record_type']:#04x}",
                "rgba_sha256": sha256_rgba(image),
                "output_file_sha256": sha256_file(target),
                "notes": "moving portrait frame",
            }
        )


# Detail layers (eyebrows and an eye) which are overlaid on larger living
# portraits. They are not standalone finished paintings.
layer_manifest = []
layer_root = animated_root / "_layers"
layer_root.mkdir()
for group in ANIMATED_LAYERS:
    keys = set()
    for game in pan_entries:
        for basename in pan_entries[game]:
            match = re.fullmatch(rf"wt_pan_{group}_(\d+)(_alt)?\.fsh", basename)
            if match:
                keys.add((int(match.group(1)), bool(match.group(2))))
    output_dir = layer_root / group
    output_dir.mkdir()
    seen_hashes = set()
    for number, is_alt in sorted(keys):
        names = [
            f"wt_pan_{group}_{number:02d}{'_alt' if is_alt else ''}.fsh"
        ]
        candidates = [
            (game, names[0], pan_entries[game][names[0]])
            for game in pan_entries
            if names[0] in pan_entries[game]
        ]
        chosen = best_candidate(candidates)
        image = chosen["image"]
        digest = sha256_rgba(image)
        if digest in seen_hashes:
            continue
        seen_hashes.add(digest)
        output_name = f"{group}_{number:02d}{'_alt' if is_alt else ''}.png"
        target = output_dir / output_name
        image.save(target)
        layer_manifest.append(
            {
                "group": group,
                "asset_name": output_name,
                "output_path": target.relative_to(HERE).as_posix(),
                "width_px": image.width,
                "height_px": image.height,
                "source_game": chosen["game"],
                "source_archive": chosen["archive"],
                "source_texture": chosen["source_texture"],
                "fsh_record_type": f"{chosen['record_type']:#04x}",
                "rgba_sha256": digest,
                "output_file_sha256": sha256_file(target),
                "notes": "detail layer for a living portrait",
            }
        )


# Individual living portraits are sprite sheets: the face, eyes and hands are
# separate pieces at the top, with the headless body/scene beneath. They need
# the game's material composition and therefore are not counted as static
# finished paintings.
living_root = HERE / "living_portrait_sheets"
living_layers_root = HERE / "living_portrait_layers"
for folder in (living_root, living_layers_root):
    if folder.exists():
        shutil.rmtree(folder)
    folder.mkdir()
living_manifest = []
for basename in LIVING_SHEETS:
    candidates = [
        (game, basename, pan_entries[game][basename])
        for game in pan_entries
        if basename in pan_entries[game]
    ]
    if not candidates:
        raise RuntimeError(f"Missing living-portrait sheet {basename!r}")
    chosen = best_candidate(candidates)
    image = chosen["image"]
    target = living_root / (basename[:-4] + ".png")
    image.save(target)
    living_manifest.append(
        {
            "kind": "sprite_sheet",
            "asset_name": target.name,
            "output_path": target.relative_to(HERE).as_posix(),
            "width_px": image.width,
            "height_px": image.height,
            "source_game": chosen["game"],
            "source_archive": chosen["archive"],
            "source_texture": chosen["source_texture"],
            "fsh_record_type": f"{chosen['record_type']:#04x}",
            "rgba_sha256": sha256_rgba(image),
            "output_file_sha256": sha256_file(target),
            "notes": "face/eye/hand pieces plus body scene; requires material composition",
        }
    )
for game, basename, output_name, note in LIVING_LAYERS:
    blob, archive, internal_name = pan_entries[game][basename]
    image, record_type = decode_fsh(blob)
    image = image.convert("RGBA")
    target = living_layers_root / output_name
    image.save(target)
    living_manifest.append(
        {
            "kind": "layer",
            "asset_name": output_name,
            "output_path": target.relative_to(HERE).as_posix(),
            "width_px": image.width,
            "height_px": image.height,
            "source_game": game,
            "source_archive": archive,
            "source_texture": internal_name,
            "fsh_record_type": f"{record_type:#04x}",
            "rgba_sha256": sha256_rgba(image),
            "output_file_sha256": sha256_file(target),
            "notes": note,
        }
    )


def write_manifest(path: Path, rows: list[dict]) -> None:
    with path.open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)


manifest.sort(key=lambda row: (row["game"], row["asset_name"]))
write_manifest(HERE / "manifest.csv", manifest)
write_manifest(HERE / "animated_portraits_manifest.csv", animation_manifest)
write_manifest(HERE / "animation_layers_manifest.csv", layer_manifest)
write_manifest(HERE / "living_portraits_manifest.csv", living_manifest)

contact_sheet(manifest, HERE / "portraits_contact.png", columns=4, cell_width=255, cell_height=255)

animated_groups = {
    group: sorted((animated_root / group).glob("frame_*.png"))
    for group in ANIMATED_GROUPS
}
animated_contact_rows = [
    {
        "asset_name": group + ".mp4",
        "output_path": frames[0].relative_to(HERE).as_posix(),
    }
    for group, frames in animated_groups.items()
]
contact_sheet(animated_contact_rows, HERE / "animated_portraits_contact.png", columns=5, cell_width=215, cell_height=300)
contact_sheet(living_manifest, HERE / "living_portraits_contact.png", columns=5, cell_width=230, cell_height=315)

ffmpeg = shutil.which("ffmpeg")
video_rows = []
for group, frames in animated_groups.items():
    numbers = [int(frame.stem.split("_")[-1]) for frame in frames]
    if numbers != list(range(1, len(frames) + 1)):
        raise RuntimeError(f"Non-contiguous frames in {group}: {numbers}")
    gif_path = animated_root / f"{group}.gif"
    images = [Image.open(frame).convert("RGBA") for frame in frames]
    images[0].save(
        gif_path,
        save_all=True,
        append_images=images[1:],
        duration=round(1000 / FPS),
        loop=0,
        disposal=2,
        optimize=False,
    )
    mp4_path = animated_root / f"{group}.mp4"
    if ffmpeg:
        result = subprocess.run(
            [
                ffmpeg,
                "-y",
                "-loglevel",
                "error",
                "-framerate",
                str(FPS),
                "-start_number",
                "1",
                "-i",
                str(animated_root / group / "frame_%02d.png"),
                "-vf",
                "pad=ceil(iw/2)*2:ceil(ih/2)*2",
                "-c:v",
                "libx264",
                "-preset",
                "medium",
                "-crf",
                "18",
                "-pix_fmt",
                "yuv420p",
                "-movflags",
                "+faststart",
                str(mp4_path),
            ],
            text=True,
            stdout=subprocess.PIPE,
            stderr=subprocess.STDOUT,
            check=False,
        )
        if result.returncode != 0:
            raise RuntimeError("ffmpeg failed for " + group + ": " + result.stdout[-1000:])
    video_rows.append(
        {
            "group": group,
            "frames": len(frames),
            "fps": FPS,
            "width_px": images[0].width,
            "height_px": images[0].height,
            "gif": gif_path.relative_to(HERE).as_posix(),
            "mp4": mp4_path.relative_to(HERE).as_posix() if ffmpeg else "",
        }
    )

write_manifest(HERE / "animated_summary.csv", video_rows)

gallery = [
    "<!doctype html>",
    '<html lang="ru"><head><meta charset="utf-8">',
    '<meta name="viewport" content="width=device-width,initial-scale=1">',
    "<title>Движущиеся портреты HP5 и HP6</title>",
    "<style>",
    "body{margin:0;padding:28px;background:#181614;color:#eee7dc;font:16px/1.45 system-ui,sans-serif}",
    "h1{font-size:26px;margin:0 0 8px}p{max-width:900px;color:#b9ad9e}",
    ".grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(230px,1fr));gap:18px;margin-top:24px}",
    ".card{background:#27231f;border:1px solid #3e352c;padding:12px;border-radius:8px}",
    ".card video{display:block;width:100%;height:300px;object-fit:contain;background:#0e0d0c}",
    ".card b{display:block;margin:10px 0 4px}.card a{color:#e3b77b;margin-right:12px}",
    "</style></head><body>",
    "<h1>Движущиеся портреты из Order of the Phoenix и Half-Blood Prince</h1>",
    f"<p>17 последовательностей, {sum(len(frames) for frames in animated_groups.values())} кадров. "
    f"Превью собраны на {FPS} fps; в игровых текстурах частота кадров не хранится. "
    "MP4 — H.264, рядом с каждым роликом лежит GIF.</p>",
    '<div class="grid">',
]
for row in video_rows:
    group = row["group"]
    poster = animated_groups[group][0].relative_to(HERE).as_posix()
    gallery.extend(
        [
            '<div class="card">',
            f'<video autoplay loop muted playsinline preload="metadata" poster="{poster}">'
            f'<source src="{row["mp4"]}" type="video/mp4"></video>',
            f"<b>{group}</b><span>{row['frames']} кадров · {row['width_px']}×{row['height_px']}</span><br>",
            f'<a href="{row["mp4"]}">MP4</a><a href="{row["gif"]}">GIF</a>',
            "</div>",
        ]
    )
gallery.extend(["</div></body></html>"])
(HERE / "animations.html").write_text("\n".join(gallery), encoding="utf-8")

print(
    "Wrote",
    len(manifest),
    "static portraits,",
    len(animation_manifest),
    "moving frames in",
    len(ANIMATED_GROUPS),
    "clips,",
    len(layer_manifest),
    "detail layers,",
    len(living_manifest),
    "living-portrait sheets/layers; ffmpeg:",
    bool(ffmpeg),
)
