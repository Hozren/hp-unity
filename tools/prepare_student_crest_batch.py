"""Prepare the HD manifest/source batch for all generic student robe sheets.

The four previously included ``skhp2_genmale1_0Tex*``/``skhp2_genfemale1_0Tex*``
student sheets only cover the Gryffindor variants.  The game uses the other
house variants (2/3 Slytherin, 4/5 Hufflepuff, 6/7 Ravenclaw) as well, so this
script replaces those 4 with all 32 generic student textures.

For every Tex1 sheet the tiny old crest is removed from both the opaque and the
masked source before upscaling; ``assemble_texture_upscale.py`` stamps the clean
house crest back on the x4 result.  Tex0 (faces/hair/hands) is copied untouched.
"""
import argparse
import csv
import json
import re
from pathlib import Path

from PIL import Image

from student_crests import box_for, clean_crest, house_for_variant

GENDERS = ("male", "female")
TEX_GENDERS = {"male": "m", "female": "f"}


def student_texture(gender, variant, tex):
    return f"skhp2_gen{gender}1_{variant}Tex{tex}"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--catalog", required=True)
    parser.add_argument("--source-u", required=True, help="masked=0 exports std_<g><v>t<tex>.png")
    parser.add_argument("--source-m", required=True, help="masked=1 exports std_<g><v>t<tex>_m.png")
    parser.add_argument("--start-id", type=int, default=226)
    args = parser.parse_args()
    catalog = Path(args.catalog)
    raw_u = Path(args.source_u)
    raw_m = Path(args.source_m)
    manifest_path = catalog / "manifest.json"
    tasks = json.loads(manifest_path.read_text(encoding="utf-8"))
    student_names = {
        student_texture(g, v, t) for g in GENDERS for v in range(8) for t in (0, 1)
    }
    kept = [
        t for t in tasks
        if not (t["scope"] == "character" and t["texture"] in student_names)
    ]
    removed = len(tasks) - len(kept)
    new_tasks = []
    local_start = args.start_id
    student_names_sorted = sorted(student_names)
    index = 0
    for texture in student_names_sorted:
        m = re.match(r"skhp2_gen(male|female)1_(\d)Tex(\d)", texture)
        gender, variant, tex = m.group(1), int(m.group(2)), int(m.group(3))
        tag = f"std_{TEX_GENDERS[gender]}{variant}t{tex}"
        number = local_start + index
        index += 1
        box = box_for(gender, variant) if tex == 1 else None
        house = house_for_variant(variant) if tex == 1 else None
        for suffix, raw_dir, raw_name, masked in (
            ("u", raw_u, tag + ".png", False),
            ("m", raw_m, tag + "_m.png", True),
        ):
            task_id = f"char_{number:04d}_{suffix}"
            with Image.open(raw_dir / raw_name) as image:
                rgba = image.convert("RGBA")
            if tex == 1:
                rgba = clean_crest(rgba, gender, variant)
            source = catalog / "source" / (task_id + ".png")
            source_rgb = catalog / "source_rgb" / (task_id + ".png")
            source.parent.mkdir(parents=True, exist_ok=True)
            source_rgb.parent.mkdir(parents=True, exist_ok=True)
            rgba.save(source, format="PNG")
            rgba.convert("RGB").save(source_rgb, format="PNG")
            task = {
                "id": task_id,
                "scope": "character",
                "package": "HPModels",
                "texture": texture,
                "texture_ref": "Skins." + texture,
                "masked": masked,
                "scale": 4,
                "width": rgba.width,
                "height": rgba.height,
                "out_width": rgba.width * 4,
                "out_height": rgba.height * 4,
                "source": f"source/{task_id}.png",
                "source_rgb": f"source_rgb/{task_id}.png",
                "final": task_id + ".png",
            }
            if tex == 1:
                task["crest_house"] = house
                task["crest_gender"] = gender
                task["crest_variant"] = variant
                task["crest_box"] = list(box)
            new_tasks.append(task)
    result = kept + new_tasks
    manifest_path.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    fields = ["id", "scope", "package", "texture", "masked", "scale", "width", "height",
              "out_width", "out_height"]
    with (catalog / "manifest.csv").open("w", newline="", encoding="utf-8-sig") as stream:
        writer = csv.DictWriter(stream, fieldnames=fields, extrasaction="ignore")
        writer.writeheader()
        writer.writerows(result)
    # Keep the export manifest in sync (64 new rows, 8 old student rows removed).
    export_path = catalog / "export.tsv"
    if export_path.exists():
        rows = [line for line in export_path.read_text(encoding="utf-8").splitlines()
                if line.strip() and not (line.split("\t")[0].startswith("char_")
                                         and line.split("\t")[2].split(".")[-1].lower()
                                         in {n.lower() for n in student_names})]
        for task in new_tasks:
            rows.append("\t".join((task["id"], task["package"], task["texture_ref"],
                                   "1" if task["masked"] else "0")))
        export_path.write_text("\n".join(rows) + "\n", encoding="utf-8")
    print(json.dumps({
        "removed_old_student_tasks": removed, "added_student_tasks": len(new_tasks),
        "manifest_tasks": len(result), "new_ids": [new_tasks[0]["id"], new_tasks[-1]["id"]],
    }, ensure_ascii=False))


if __name__ == "__main__":
    main()
