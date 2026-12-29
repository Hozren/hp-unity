"""Convert raw RGBA dumps from DumpTextures into PNGs and build a contact sheet."""
from __future__ import annotations

import csv
import struct
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent
RAW = ROOT / "raw"
PNG = ROOT / "png"

# Classification kept in one place so the CSV and contact sheet agree.
ITEMS = [
    # category, texture, package, path (group.texture), mesh, slot, classes
    ("chest", "skwoodchestTex0", "HPModels", "Skins.skwoodchestTex0", "skwoodchestMesh", "0", "ChestWood"),
    ("chest", "skbronzechestTex0", "HPModels", "Skins.skbronzechestTex0", "skbronzechestMesh", "0", "chestbronze"),
    ("chest", "skgoldchestTex0", "HPModels", "Skins.skgoldchestTex0", "skbronzechestMesh (class skin)", "0", "ChestGold"),
    ("chest", "skironchestTex0", "HPModels", "Skins.skironchestTex0", "skironchestMesh", "0", "ChestIron"),
    ("cauldron", "skbronzecauldronTex0", "HPModels", "Skins.skbronzecauldronTex0", "skbronzecauldronMesh", "0", "bronzecauldron"),
    ("cauldron", "skhermioneCauldronTex0", "HPModels", "Skins.skhermioneCauldronTex0", "skhermioneCauldronMesh", "0", "HermioneCauldron"),
    ("cauldron", "skhermioneCauldronTex1", "HPModels", "Skins.skhermioneCauldronTex1", "skhermioneCauldronMesh", "1", "HermioneCauldron"),
    ("cauldron", "skhermioneCauldronTex2", "HPModels", "Skins.skhermioneCauldronTex2", "skhermioneCauldronMesh", "2", "HermioneCauldron"),
    ("cauldron", "skhermioneCauldronTex3", "HPModels", "Skins.skhermioneCauldronTex3", "skhermioneCauldronMesh", "3", "HermioneCauldron"),
    ("cauldron", "skhermioneCauldronTex4", "HPModels", "Skins.skhermioneCauldronTex4", "skhermioneCauldronMesh", "4", "HermioneCauldron"),
    ("cauldron", "skhermioneCauldronTex5", "HPModels", "Skins.skhermioneCauldronTex5", "skhermioneCauldronMesh", "5", "HermioneCauldron"),
    ("cauldron", "skCauldronSmallTex0", "HProps", "Skins.skCauldronSmallTex0", "skCauldronSmallMesh", "0", "CauldronSmall"),
    ("cauldron", "skCauldronStudentTex0", "HProps", "Skins.skCauldronStudentTex0", "skCauldronStudentMesh", "0", "CauldronStudent"),
    ("cauldron", "skCauldronTeacherTex0", "HProps", "Skins.skCauldronTeacherTex0", "skCauldronTeacherMesh", "0", "CauldronTeacher, CauldronMixing"),
]


def load_rgba(path: Path) -> Image.Image:
    data = path.read_bytes()
    width, height = struct.unpack_from("<ii", data, 0)
    pixels = data[8:]
    if len(pixels) != width * height * 4:
        raise ValueError(f"{path}: expected {width}x{height}x4 bytes, got {len(pixels)}")
    return Image.frombytes("RGBA", (width, height), pixels)


def main() -> None:
    PNG.mkdir(exist_ok=True)
    images: dict[str, Image.Image] = {}
    for path in sorted(RAW.glob("*.rgba")):
        image = load_rgba(path)
        images[path.stem] = image
        image.save(PNG / (path.stem + ".png"))

    # Contact sheet: 4 columns, dark background, nearest-neighbour upscale.
    cell_w, cell_h = 270, 245
    cols = 4
    rows = (len(ITEMS) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * cell_w, rows * cell_h), (28, 28, 30))
    draw = ImageDraw.Draw(sheet)
    try:
        font = ImageFont.truetype(r"C:\Windows\Fonts\arial.ttf", 17)
        small = ImageFont.truetype(r"C:\Windows\Fonts\arial.ttf", 13)
    except OSError:
        font = ImageFont.load_default()
        small = font

    for i, (category, name, package, _path, _mesh, _slot, _classes) in enumerate(ITEMS):
        image = images[name]
        x = (i % cols) * cell_w
        y = (i // cols) * cell_h
        side = min(200, cell_w - 16)
        scale = min(side / image.width, side / image.height)
        shown = image.resize((max(1, int(image.width * scale)), max(1, int(image.height * scale))), Image.Resampling.NEAREST)
        # Composite over a checker-ish mid-grey so RGBA/masked textures are visible.
        tile = Image.new("RGBA", shown.size, (70, 70, 74, 255))
        tile.alpha_composite(shown)
        sheet.paste(tile.convert("RGB"), (x + (cell_w - shown.width) // 2, y + 8))
        label_y = y + 214
        label = name
        if draw.textlength(label, font=font) > cell_w - 10:
            label = label[:26] + "…"
        draw.text((x + 8, label_y), label, fill=(240, 240, 240), font=font)
        draw.text((x + 8, label_y + 22), f"{category} · {package} · {image.width}×{image.height}", fill=(170, 170, 176), font=small)
    sheet.save(ROOT / "contact-sheet.png")

    # CSV with metadata and the target path of a future HD override, if any.
    hd_root = ROOT.parent.parent / "Unity" / "Assets" / "StreamingAssets" / "TexturesHD"
    with (ROOT / "textures.csv").open("w", newline="", encoding="utf-8-sig") as f:
        fields = ["category", "texture", "texture_path", "package", "width", "height", "mesh", "material_slot", "actor_classes",
                  "hd_override_dir", "hd_override_exists", "hd_file_png", "hd_file_masked",
                  "hd_target_opaque", "hd_target_masked", "source_raw"]
        writer = csv.DictWriter(f, fields)
        writer.writeheader()
        for category, name, package, path, mesh, slot, classes in ITEMS:
            image = images[name]
            override_dir = hd_root / package
            hd_png = override_dir / (path + ".png")
            hd_masked = override_dir / (path + "_m.png")
            writer.writerow({
                "category": category, "texture": name, "texture_path": path, "package": package,
                "width": image.width, "height": image.height, "mesh": mesh, "material_slot": slot,
                "actor_classes": classes, "hd_override_dir": str(override_dir.relative_to(ROOT.parent.parent)).replace("\\", "/"),
                "hd_override_exists": "yes" if hd_png.exists() or hd_masked.exists() else "no",
                "hd_file_png": str(hd_png.relative_to(ROOT.parent.parent)).replace("\\", "/") if hd_png.exists() else "",
                "hd_file_masked": str(hd_masked.relative_to(ROOT.parent.parent)).replace("\\", "/") if hd_masked.exists() else "",
                "hd_target_opaque": str(hd_png.relative_to(ROOT.parent.parent)).replace("\\", "/"),
                "hd_target_masked": str(hd_masked.relative_to(ROOT.parent.parent)).replace("\\", "/"),
                "source_raw": f"raw/{name}.rgba",
            })
    print(f"converted {len(images)} textures; contact sheet: {ROOT / 'contact-sheet.png'}")


if __name__ == "__main__":
    main()
