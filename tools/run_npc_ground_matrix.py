"""Run paired NPC scene diagnostics against the installed Windows build."""

import argparse
from concurrent.futures import ThreadPoolExecutor
import csv
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

from npc_ground_coverage import COMMANDS
from route_files import CAMPAIGN, GAME_DATA, PLAYER, VERIFICATION


MAP_STATES = {
    "Adv11aCorridor": "GState170",
    "Adv12Chamber": "GState170",
    "Adv1Willow": "GState010",
    "Adv7SlythComRoom": "GState120",
    "Adv8Forest": "GState150",
    "Adv9Aragog": "GState150",
    "GreatHall_G": "GState180",
    "Quidditch": "GState035",
    "Quidditch_Intro": "GState035",
    "Sepia_Hallway": "GState150",
}


def load_cases(args):
    with (VERIFICATION / "NpcGround/motions.csv").open(encoding="utf-8-sig", newline="") as source:
        cases = {}
        for row in csv.DictReader(source):
            command = row["command"].casefold()
            if not row["ground_candidates"] or command not in COMMANDS:
                continue
            level, script, group = row["map"], row["source"], row["scene_group"]
            if (args.map and level not in args.map) or (args.scene and script not in args.scene):
                continue
            states = re.findall(r"\bGState(\d+)\b", group, re.I)
            state = f"GState{states[0]}" if states else MAP_STATES.get(level, "GState000")
            cases.setdefault((level, script, state), set()).add(command)
    selected = [case for case, commands in cases.items()
                if ((not args.walking or commands != {"teleport"}) and
                    (not args.teleport_only or commands == {"teleport"}))]
    return sorted(selected)[:args.limit]


def execute(case, repeat, args, build):
    level, script, state = case
    scene_name = re.sub(r"[^A-Za-z0-9._-]", "_", script)
    run = f"npc-ground-matrix-{args.batch}-{level}-{scene_name}-{state}-{repeat}"
    out = VERIFICATION / "Routes" / run
    if out.exists():
        raise FileExistsError(f"Use a new --batch value. Route already exists: {out}")
    with tempfile.TemporaryDirectory(prefix="hp2-npc-check-") as directory:
        temporary = Path(directory)
        slot = temporary / "fixture.json"
        slot.write_text(json.dumps({
            "mapPath": str(GAME_DATA / "Maps" / f"{level}.unr"),
            "state": state,
            "currentState": state,
            "health": 100,
        }), encoding="utf-8")
        route = temporary / "fixture.input"
        route.write_text(
            f"wait .35\nspeed {args.speed}\nwaitdone 8\nscene {script}\nwait 1.5\nshot action-a\n"
            "wait 1.5\nshot action-b\nwaitdone 100\nshot after\nwait .5\nstop\n",
            encoding="ascii",
        )
        regex = rf"Scene check {re.escape(level)} #\d+ start {re.escape(script)}(?: |$)"
        command = [
            sys.executable, str(CAMPAIGN / "tools/run_route.py"), run, str(slot),
            "--input", str(route), "--timeout", str(args.timeout), "--require-build", build, "--exe", str(args.exe),
            "--flag=--verify-npc-ground", "--flag=--verify-scene-frames", f"--flag={out / 'frames'}",
            "--assert-regex", regex,
        ]
        with (temporary / "runner.log").open("w", encoding="utf-8") as console:
            code = subprocess.run(command, stdout=console, stderr=subprocess.STDOUT,
                                  env={**os.environ, "HP2_NPC_GROUND_TRACE": "*"}).returncode
        if code and not out.is_dir():
            print((temporary / "runner.log").read_text(encoding="utf-8", errors="replace"), file=sys.stderr)
        print(f"{run} exit={code}", flush=True)
        return code


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("batch", help="New label for output directories")
    parser.add_argument("--map", action="append", help="Run only this map, repeatable")
    parser.add_argument("--scene", action="append", help="Run only this exact source file, repeatable")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--walking", action="store_true", help="Scenes with walking, leading or patrol")
    mode.add_argument("--teleport-only", action="store_true", help="Scenes with teleports and no ground walking commands")
    parser.add_argument("--limit", type=int, help="Maximum number of scene cases before repeats")
    parser.add_argument("--jobs", type=int, default=2)
    parser.add_argument("--speed", type=float, default=3)
    parser.add_argument("--timeout", type=int, default=65)
    parser.add_argument("--exe", type=Path, default=PLAYER)
    args = parser.parse_args()
    if not re.fullmatch(r"[A-Za-z0-9_-]+", args.batch):
        parser.error("batch may contain only letters, numbers, hyphens, and underscores")
    args.exe = args.exe.resolve()
    build = (args.exe.with_name(args.exe.stem + "_Data") / "build-time.txt").read_text(encoding="utf-8-sig").strip()
    cases = load_cases(args)
    if not cases:
        parser.error("no matching ground motion cases")
    print(f"{build}: {len(cases)} scene cases, two runs each", flush=True)
    with ThreadPoolExecutor(max_workers=args.jobs) as pool:
        futures = [pool.submit(execute, case, repeat, args, build) for case in cases for repeat in ("a", "b")]
        results = [future.result() for future in futures]
    return int(any(results))


if __name__ == "__main__":
    raise SystemExit(main())
