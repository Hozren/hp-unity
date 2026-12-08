"""Check cauldron placements in the Windows campaign player."""

import argparse
import csv
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
from itertools import product
import json
import os
from pathlib import Path
import subprocess


ROOT = Path(__file__).resolve().parents[1]
GRAND_STAIRCASE = "Grandstaircase_hub"
HERMIONE_SCENE = f"{GRAND_STAIRCASE}-Hermione"


def fixture(entry):
    return {
        "actor": entry["actor"],
        "kind": entry["kind"],
        "mesh": entry["mesh"],
        "position": {axis: float(entry[f"unity_{axis}_m"]) for axis in "xyz"},
        "rotation": {
            "x": -float(entry["pitch_rotator"]) * 360 / 65536,
            "y": float(entry["yaw_rotator"]) * 360 / 65536,
            "z": -float(entry["roll_rotator"]) * 360 / 65536,
        },
        "floor": float(entry["floor_unity_y_m"]),
    }


def verify(trial, scene, placements, output):
    directory = output / str(trial) / scene
    directory.mkdir(parents=True, exist_ok=True)
    hermione = scene == HERMIONE_SCENE
    map_name = GRAND_STAIRCASE if hermione else scene
    state = {HERMIONE_SCENE: "GState115", "Entryhall_hub": "GState040"}.get(scene, "GState020")
    rows = placements[map_name]
    if map_name == GRAND_STAIRCASE:
        rows = [row for row in rows if (row["actor"] == "HermioneCauldron0") == hermione]

    plan = directory / "plan.json"
    plan.write_text(json.dumps({
        "map": map_name,
        "rows": rows,
        "goldRoom": scene == GRAND_STAIRCASE,
        "brewAt": "CauldronMixing1" if scene == "Entryhall_hub" else "",
    }), encoding="utf-8")
    log = directory / "player.log"
    env = dict(os.environ, HP2_CAULDRON_QA_PLAN=str(plan))
    command = [
        str(ROOT / "Builds/Windows/Campaign.exe"), "-batchmode", "-force-d3d11", "-logFile", str(log),
        "--game-data", str(ROOT / "GameData"), "--map", map_name, "--game-state", state,
    ]
    try:
        player = subprocess.run(command, env=env, timeout=95)
    except subprocess.TimeoutExpired:
        return trial, scene, False, f"Timed out. See {log}"
    lines = log.read_text(encoding="utf-8", errors="replace").splitlines()
    passed = player.returncode == 0 and f"CAULDRON QA PASS {map_name} {len(rows)}" in lines
    return trial, scene, passed, str(log)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("scene", nargs="?", help="Run only this map or the Hermione scene")
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    parser.add_argument("--output", type=Path, default=ROOT / "Verification/CauldronAudit/Runtime" / stamp)
    args = parser.parse_args()
    placements = {}
    with (ROOT / "cauldron_placements.csv").open(encoding="utf-8-sig", newline="") as stream:
        for entry in csv.DictReader(stream):
            placements.setdefault(entry["map"], []).append(fixture(entry))

    scenes = sorted(set(placements) | {HERMIONE_SCENE})
    if args.scene:
        if args.scene not in scenes:
            parser.error(f"Unknown scene {args.scene}")
        scenes = [args.scene]
    with ThreadPoolExecutor(max_workers=3) as pool:
        results = list(pool.map(lambda case: verify(*case, placements, args.output.resolve()), product((1, 2), scenes)))
    for trial, scene, passed, log in results:
        print(trial, scene, "PASS" if passed else "FAIL", log)
    return 0 if all(result[2] for result in results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
