"""Run a MechanicsQA route against the current Windows player.

Usage:
  python hp2_campaign/tools/run_mechanics_route.py <run> --route <file>
      (--slot <campaign-slot-N.json> | --map <Name> [--state GStateXXX])
      [--timeout 180]

The route is copied to an isolated profile so the game never reads the
repository copy. Inputs, logs, saves and screenshots are stored under
Verification/Routes/<run>/.
"""
import argparse
import os
import shutil
import subprocess
import tempfile
from pathlib import Path

from route_files import GAME_DATA, PLAYER, VERIFICATION, copy_frames, prepare_slot


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("run")
    parser.add_argument("--route", type=Path, required=True)
    start = parser.add_mutually_exclusive_group(required=True)
    start.add_argument("--slot", type=Path)
    start.add_argument("--map")
    parser.add_argument("--slot-number", type=int, default=6)
    parser.add_argument("--exe", type=Path, default=PLAYER)
    parser.add_argument("--output", type=Path, default=VERIFICATION / "Routes",
                        help="Parent directory for per-run evidence")
    parser.add_argument("--state", default="GState000")
    parser.add_argument("--timeout", type=int, default=180)
    parser.add_argument("--flag", action="append", default=[])
    args = parser.parse_args()

    if not args.run or args.run in (".", "..") or Path(args.run).name != args.run:
        parser.error("run name must be a single directory name")
    if not args.route.is_file():
        parser.error(f"route file does not exist: {args.route}")
    if args.slot and not args.slot.is_file():
        parser.error(f"slot file does not exist: {args.slot}")
    out = args.output.resolve() / args.run
    try:
        out.mkdir(parents=True)
    except FileExistsError:
        parser.error(f"run output already exists: {out}")
    saved_input = out / "route.input"
    shutil.copyfile(args.route, saved_input)
    log = out / "player.log"
    with tempfile.TemporaryDirectory(prefix="hp2-mech-") as directory:
        profile = Path(directory)
        route = profile / "route.input"
        shutil.copyfile(saved_input, route)
        env = dict(os.environ, HP2_CAMPAIGN_SAVE_DIR=str(profile), HP2_MECH_QA_FILE=str(route))
        cmd = [str(args.exe), "--game-data", str(GAME_DATA)]
        slot = profile / f"campaign-slot-{args.slot_number}.json"
        if args.slot:
            prepare_slot(args.slot, out / f"initial-slot-{args.slot_number}.json", slot)
            cmd += ["--load-slot", str(args.slot_number)]
        else:
            cmd += ["--map", str(GAME_DATA / "Maps" / (args.map + ".unr")),
                    "--play-map", "--game-state", args.state]
        cmd += ["--verify-scenes", "--trace-cutscene-lines", *args.flag,
                "-screen-fullscreen", "0", "-screen-width", "960", "-screen-height", "540",
                "-logFile", str(log)]
        print("launch:", " ".join(cmd), flush=True)
        try:
            code = subprocess.run(cmd, env=env, timeout=args.timeout).returncode
        except subprocess.TimeoutExpired:
            code = "timeout"
        copy_frames(profile, out)
        if slot.is_file():
            shutil.copyfile(slot, out / slot.name)
    (out / "exit.txt").write_text(str(code), encoding="utf-8")
    if log.exists():
        text = log.read_text(encoding="utf-8", errors="replace")
        stamp = next((line for line in text.splitlines() if line.startswith("Campaign build ")), "")
        if stamp:
            (out / "build.txt").write_text(stamp + "\n", encoding="utf-8")
        print(text[-3000:], flush=True)
    print("exit:", code, "output:", out, flush=True)
    return 0 if code == 0 and log.is_file() else 1


if __name__ == "__main__":
    raise SystemExit(main())
