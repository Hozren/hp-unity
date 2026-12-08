"""Verify Ch3Diffindo route evidence for stage 3 acceptance.

Usage:
  python hp2_campaign/tools/check_ch3_route.py <player.log> [<player.log> ...]

Each log must show both snail triggers, the open gate, the first star and the
first save point. When passed multiple logs, they must come from the same build.
With --scale-from, check a saved scale-room run against its starting slot.
"""
import argparse
import json
import re
import sys
from pathlib import Path, PureWindowsPath

KEYS = {
    "gate_trigger_25": re.compile(r"entered Trigger25 \(RR01\)", re.I),
    "gate_trigger_26": re.compile(r"entered Trigger26 \(RR01\)", re.I),
    "gate_open": re.compile(r"^Mover Mover88 \(Gate01\) reached key 1\b", re.I | re.M),
    "star": re.compile(r"^Collected challenge star ChallengeStar13\b", re.I | re.M),
    "savepoint": re.compile(r"^SavePoint SavePoint0 saved at \(", re.I | re.M),
}
SCALE_CAGE_REACHED = re.compile(r"^GridMover GridMover4 reached \([^)]+, ([\d.-]+)\)$", re.M)
SCALE_SAVE = re.compile(r"^DRV CMD save pos=\(", re.M)


def scale_state(path):
    slot = json.loads(path.read_bytes())
    if PureWindowsPath(slot["mapPath"]).stem.casefold() != "ch3diffindo":
        raise ValueError(f"{path} is on a different map")
    entries = {entry["path"]: entry["data"] for entry in slot["world"]["entries"]}
    movers = json.loads(entries[":Hp2.Preview.MapElevators#0"])["platforms"]
    lift = next(mover for mover in movers if mover["name"] == "ElevatorMover3")
    cage = json.loads(entries["/GridMover4#0:Hp2.Spells.GridSpellMovers#0"])
    return lift, cage["position"]["z"]


def check_scale(path, text, baseline):
    pushes = list(SCALE_CAGE_REACHED.finditer(text))
    saved = SCALE_SAVE.search(text)
    if not pushes or not saved or saved.start() < pushes[-1].end():
        print("Missing cage movement or the final QA save command.")
        return False
    old_lift, old_cage_z = scale_state(baseline)
    lift, cage_z = scale_state(path.with_name("campaign-slot-6.json"))
    logged_z = float(pushes[-1].group(1))
    if abs(cage_z - old_cage_z) < 0.1 or abs(cage_z - logged_z) > 0.05:
        print(f"Stale or mismatched save: initial cage z={old_cage_z:.2f}, saved={cage_z:.2f}, logged={logged_z:.2f}")
        return False
    print(f"Cage z: {old_cage_z:.2f} -> {cage_z:.2f}")
    old_y, new_y = old_lift["position"]["y"], lift["position"]["y"]
    print(f"Elevator key: {old_lift['current']} -> {lift['current']}, "
          f"goal={lift['goal']}, y={old_y:.2f} -> {new_y:.2f}, moving={lift['moving']}")
    return (lift["current"] != old_lift["current"] and new_y > old_y + 0.05
            and lift["current"] == lift["goal"] and not lift["moving"] and not lift["pending"])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("logs", nargs="+", type=Path)
    parser.add_argument("--scale-from", type=Path, metavar="STARTING_SLOT",
                        help="verify the cage and elevator from the run directory's slot 6")
    args = parser.parse_args()
    failed = False
    paths = [path.resolve() for path in args.logs]
    if len(set(paths)) != len(paths):
        raise SystemExit("Pass a different log for each run.")
    stamps = set()
    for path in paths:
        text = path.read_text(encoding="utf-8", errors="replace")
        build = re.search(r"^Campaign build (.+)$", text, re.M)
        commands = re.findall(r"^DRV CMD (.+?) pos=", text, re.M)
        last_pos = re.findall(r"DRV (?:POS|BLOCK|ARRIVED|STATUS)[^\n]*", text)
        blocked = "DRV BLOCK" in text
        print("==", path)
        print("build:", build.group(1) if build else "MISSING")
        print("commands:", len(commands), "last:", commands[-1] if commands else "none")
        print("blocked:", blocked, "last position:", last_pos[-1] if last_pos else "none")
        if args.scale_from:
            try:
                if not check_scale(path, text, args.scale_from):
                    failed = True
            except (OSError, KeyError, ValueError, StopIteration, TypeError) as error:
                print(f"Could not compare scale-room snapshots: {error}", file=sys.stderr)
                failed = True
        else:
            for name, pattern in KEYS.items():
                hits = len(pattern.findall(text))
                print(f"{name}: {hits}")
                if hits == 0:
                    failed = True
        if build:
            stamps.add(build.group(1))
        if not build or blocked:
            failed = True
    if len(stamps) > 1:
        print("The logs are from different builds.", file=sys.stderr)
        failed = True
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
