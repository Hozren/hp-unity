#!/usr/bin/env python3
"""Launch the Windows player in main-menu mode with an isolated save profile.

Unlike run_route.py this does not pass --load-slot: the FrontEnd main menu is
shown, and HerbWalkQA runs in its opt-in menu mode (HERB_QA_MENU=1) so that
shot/wait/stop/frontkey commands can exercise the main menu, New Game / Load
Game pages and settings opened from the menu.

python tools/run_menu_route.py <run-name> --input <route.input> [--seed-slot N=PATH]
"""

from __future__ import annotations

import argparse
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from route_files import GAME_DATA, PLAYER, VERIFICATION, copy_frames, prepare_slot


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", help="run name, also the output folder")
    parser.add_argument("--input", type=Path, required=True, help="route input file")
    parser.add_argument("--exe", type=Path, default=PLAYER)
    parser.add_argument("--output", type=Path, default=VERIFICATION / "Routes")
    parser.add_argument("--timeout", type=int, default=120)
    parser.add_argument("--width", type=int, default=1920, help="player window width")
    parser.add_argument("--height", type=int, default=1080, help="player window height")
    parser.add_argument("--seed-slot", action="append", default=[], metavar="N=PATH",
                        help="seed campaign slot N with a slot JSON (repeatable)")
    parser.add_argument("--flag", action="append", default=[], help="extra player flag, repeatable")
    parser.add_argument("--assert-regex", action="append", default=[], help="required regex in player log, repeatable")
    parser.add_argument("--require-build", help="expected timestamp from Campaign_Data/build-time.txt")
    args = parser.parse_args()

    if not args.run or args.run in (".", "..") or Path(args.run).name != args.run:
        parser.error("run name must be a single directory name")
    if not args.input.is_file():
        parser.error(f"route input file does not exist: {args.input}")
    if not args.exe.is_file():
        parser.error(f"player executable does not exist: {args.exe}")
    if args.require_build:
        metadata = args.exe.with_name(f"{args.exe.stem}_Data") / "build-time.txt"
        installed = metadata.read_text(encoding="utf-8-sig").strip()
        if installed != args.require_build:
            parser.error(f"expected build {args.require_build}; installed build is {installed}")

    args.output.mkdir(parents=True, exist_ok=True)
    out = args.output.resolve() / args.run
    profile = Path(tempfile.gettempdir()) / ("hp2-menu-" + args.run)
    if profile.exists():
        parser.error(f"run profile already exists: {profile}. Use a new run name.")
    try:
        out.mkdir(parents=True)
        profile.mkdir()
    except FileExistsError:
        parser.error("run output or profile already exists; use a new run name")

    seeded = []
    for seed in args.seed_slot:
        number, _, source = seed.partition("=")
        if not number.isdigit() or int(number) < 1 or int(number) > 6 or not source:
            parser.error(f"seed-slot must be N=PATH with N in 1..6: {seed}")
        source_path = Path(source)
        if not source_path.is_file():
            parser.error(f"seed slot file does not exist: {source_path}")
        prepare_slot(source_path, out / f"initial-slot-{number}.json", profile / f"campaign-slot-{number}.json")
        seeded.append(number)

    env = dict(os.environ)
    env["HP2_CAMPAIGN_SAVE_DIR"] = str(profile)
    env["HERB_QA_MENU"] = "1"
    route = profile / "route.input"
    saved_input = out / "route.input"
    shutil.copyfile(args.input, saved_input)
    shutil.copyfile(saved_input, route)
    env["HERB_QA_FILE"] = str(route)

    log = out / "player.log"
    cmd = [
        str(args.exe),
        "--game-data", str(GAME_DATA),
        *args.flag,
        "-screen-fullscreen", "0",
        "-screen-width", str(args.width),
        "-screen-height", str(args.height),
        "-logFile", str(log),
    ]
    print("launch:", " ".join(cmd), flush=True)
    try:
        result = subprocess.run(cmd, env=env, timeout=args.timeout)
        code = result.returncode
    except subprocess.TimeoutExpired:
        code = "timeout"

    copy_frames(profile, out)
    for number in seeded:
        target = profile / f"campaign-slot-{number}.json"
        if target.exists():
            shutil.copyfile(target, out / f"campaign-slot-{number}.json")

    missing = list(args.assert_regex)
    if log.is_file():
        text = log.read_text(encoding="utf-8", errors="replace")
        stamp = next((line for line in text.splitlines() if line.startswith("Campaign build ")), "")
        if stamp:
            (out / "build.txt").write_text(stamp + "\n", encoding="utf-8")
        if args.require_build and stamp != f"Campaign build {args.require_build}":
            print(f"Expected build {args.require_build}; player reported {stamp or 'no build stamp'}.", flush=True)
            code = "build-mismatch"
        missing = [pattern for pattern in args.assert_regex if re.search(pattern, text, re.M) is None]
        print(text[-2500:], flush=True)
    (out / "exit.txt").write_text(str(code), encoding="utf-8")
    if missing:
        (out / "missing-assertions.txt").write_text("\n".join(missing) + "\n", encoding="utf-8")
    else:
        (out / "missing-assertions.txt").unlink(missing_ok=True)
    print(f"exit: {code} missing: {missing} output: {out}", flush=True)
    return 0 if code == 0 and not missing else 1


if __name__ == "__main__":
    raise SystemExit(main())
