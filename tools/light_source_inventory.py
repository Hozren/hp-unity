"""Inventory physical light fixtures from the read-only HProp placement audit.

This does not change game data. Flame sprites, particles, light shafts and
Engine light actors are deliberately outside the fixture list.
"""
from __future__ import annotations

import argparse
import csv
from collections import Counter
from pathlib import Path


GROUPS = {
    "candles": (
        "CandlesFloorSingleCandle",
        "CandlesFloorTrippleCandle",
        "CandlesFloorTrippleCandle_Sepia",
        "CandlesTableSingleCandle",
        "CandlesTableDoubleCandle",
        "CandlesWallSingleCandle",
        "CandlesWallTripleCandle",
        "CandlesPlainCandle",
    ),
    "torches": (
        "ArmTorch",
        "ArmTorchWithFire",
        "ArmTorch_Sepia",
        "NorrisTorch",
        "HogFrontTorch",
        "HogFrontTorch_WithFlame",
    ),
    "sconces": ("wallsconceCh",),
    "fireplaces": ("WoodFireplaceLogs",),
    "lamps": ("LampEntrance", "LampWall", "hanginglampGS", "tablelamp"),
    "chandeliers": ("ChandalierSingleTier", "ChandalierThreeTier"),
}
CLASS_TO_GROUP = {name: group for group, names in GROUPS.items() for name in names}


def read_csv(path: Path) -> list[dict[str, str]]:
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def write_csv(path: Path, fieldnames: list[str], rows: list[dict[str, object]]) -> None:
    with path.open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=fieldnames)
        writer.writeheader()
        writer.writerows(rows)


def main() -> None:
    root = Path(__file__).resolve().parents[1]
    parser = argparse.ArgumentParser()
    parser.add_argument("--placements", type=Path,
                        default=root / "Verification/StairObjects/prop_placements.csv")
    parser.add_argument("--attached", type=Path,
                        default=root / "ObjectInventory/attached_particle_actors.csv")
    parser.add_argument("--output", type=Path, default=root / "Verification/LightSources")
    args = parser.parse_args()

    placements = read_csv(args.placements)
    attached = read_csv(args.attached)
    flames_by_actor: dict[tuple[str, str], list[str]] = {}
    for row in attached:
        flames_by_actor.setdefault((row["map"], row["actor"]), []).append(row["particle"])

    actors: list[dict[str, object]] = []
    for row in placements:
        group = CLASS_TO_GROUP.get(row["class"])
        if group is None:
            continue
        flames = flames_by_actor.get((row["map"], row["actor"]), [])
        actors.append({
            "map": row["map"],
            "actor": row["actor"],
            "export_index": row["export_index"],
            "class": row["class"],
            "group": group,
            "mesh": row["mesh"],
            "attached_flames": ";".join(flames),
            "draw_scale": row["draw_scale"],
            "hidden": row["hidden"],
            "ue_x": row["ue_x"],
            "ue_y": row["ue_y"],
            "ue_z": row["ue_z"],
            "pitch": row["pitch"],
            "yaw": row["yaw"],
            "roll": row["roll"],
        })
    actors.sort(key=lambda row: (row["map"], row["group"], row["class"], row["actor"]))

    class_counts = Counter((str(row["group"]), str(row["class"])) for row in actors)
    by_class = [
        {"group": group, "class": name, "count": count}
        for (group, name), count in sorted(class_counts.items())
    ]

    map_counts = Counter((str(row["map"]), str(row["group"])) for row in actors)
    maps = sorted({row["map"] for row in actors})
    map_rows = []
    for map_name in maps:
        summary = {group: map_counts[(map_name, group)] for group in GROUPS}
        summary.update({"map": map_name, "total": sum(summary.values())})
        map_rows.append(summary)
    totals = {group: sum(map_counts[(map_name, group)] for map_name in maps) for group in GROUPS}
    totals.update({"map": "TOTAL", "total": sum(totals.values())})
    map_rows.append(totals)

    args.output.mkdir(parents=True, exist_ok=True)
    write_csv(args.output / "light_source_actors.csv", [
        "map", "actor", "export_index", "class", "group", "mesh", "attached_flames",
        "draw_scale", "hidden", "ue_x", "ue_y", "ue_z", "pitch", "yaw", "roll",
    ], actors)
    write_csv(args.output / "light_source_classes.csv", ["group", "class", "count"], by_class)
    write_csv(args.output / "light_source_maps.csv",
              ["map", *GROUPS.keys(), "total"], map_rows)

    print(f"Physical light fixtures: {len(actors)}")
    for group in GROUPS:
        print(f"  {group}: {totals[group]}")
    print(f"Wrote {args.output}")


if __name__ == "__main__":
    main()
