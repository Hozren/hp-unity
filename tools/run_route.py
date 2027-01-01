"""Run one reproducible campaign route against a Windows player build.

Usage:
  python hp2_campaign/tools/run_route.py <run-name> <slot.json> [--input route.input] [--exe Campaign.exe] [--timeout 600]

The player is started with --load-slot 6 in an isolated save directory. When the
environment variable HERB_QA_FILE is set, HerbWalkQA consumes the input file with
commands such as ``nav``, ``rim``, ``pushpit``, ``walk``, ``hold`` and ``wait``.
The log, input and final save slots, route input, PNG frames and exit code
are stored in hp2_campaign/Verification/Routes/<run-name>/.
Use a new run name for every invocation, including repeats.
For a pair of runs, pass the same --require-build timestamp to both invocations.
"""
import argparse
import os
import re
import shutil
import subprocess
import tempfile
import time
from pathlib import Path

from route_files import GAME_DATA, PLAYER, VERIFICATION, copy_frames, prepare_slot

DRIVER_BLOCK = re.compile(rb"^DRV BLOCK .+ pos=", re.M)
DRIVER_RESPAWN = re.compile(rb"^DRV RESPAWN \(", re.M)


def run_watching_driver(cmd, env, timeout, log, watched_events):
    deadline = time.monotonic() + timeout
    offset = 0
    pending = b""
    with subprocess.Popen(cmd, env=env) as player:
        try:
            while (remaining := deadline - time.monotonic()) > 0:
                try:
                    exit_code = player.wait(timeout=min(0.5, remaining))
                except subprocess.TimeoutExpired:
                    exit_code = None
                try:
                    with log.open("rb") as stream:
                        stream.seek(offset)
                        chunk = stream.read()
                        offset = stream.tell()
                    complete, newline, tail = (pending + chunk).rpartition(b"\n")
                    pending = tail
                    for pattern, status in watched_events:
                        match = pattern.search(complete) if newline else None
                        if match:
                            line = complete[match.start():].split(b"\n", 1)[0]
                            print(line.decode("utf-8", errors="replace"), flush=True)
                            return status
                except FileNotFoundError:
                    pass
                if exit_code is not None:
                    return exit_code
            return "timeout"
        finally:
            if player.poll() is None:
                player.kill()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", help="run name, also the output folder")
    parser.add_argument("slot", type=Path, help="campaign-slot-6.json to load")
    parser.add_argument("--input", type=Path, help="route input file for HerbWalkQA")
    parser.add_argument("--exe", type=Path, default=Path(os.environ.get('HP2_TEST_PLAYER', PLAYER)).resolve())
    parser.add_argument("--output", type=Path, default=VERIFICATION / "Routes",
                        help="Parent directory for per-run evidence")
    parser.add_argument("--timeout", type=int, default=600)
    parser.add_argument("--width", type=int, default=960, help="player window width")
    parser.add_argument("--height", type=int, default=540, help="player window height")
    parser.add_argument("--slot-number", type=int, default=6)
    parser.add_argument("--flag", action="append", default=[], help="extra player flag, repeatable")
    parser.add_argument("--assert-regex", action="append", default=[], help="required regex in player log, repeatable")
    parser.add_argument("--require-build", help="expected timestamp from Campaign_Data/build-time.txt")
    parser.add_argument("--abort-on-driver-block", action="store_true",
                        help="stop this player when the QA driver clears its route after DRV BLOCK")
    parser.add_argument("--abort-on-respawn", action="store_true",
                        help="stop this player when an unexpected DRV RESPAWN clears the route")
    args = parser.parse_args()

    if not args.run or args.run in (".", "..") or Path(args.run).name != args.run:
        parser.error("run name must be a single directory name")
    if not args.slot.is_file():
        parser.error(f"slot file does not exist: {args.slot}")
    if args.input is not None and not args.input.is_file():
        parser.error(f"route input file does not exist: {args.input}")

    if args.require_build:
        metadata = args.exe.with_name(f"{args.exe.stem}_Data") / "build-time.txt"
        try:
            installed_build = metadata.read_text(encoding="utf-8-sig").strip()
        except OSError as error:
            parser.error(f"cannot read build metadata from {metadata}: {error}")
        if installed_build != args.require_build:
            parser.error(f"expected build {args.require_build}; installed build is {installed_build}")

    args.output.mkdir(parents=True, exist_ok=True)
    out = args.output.resolve() / args.run
    profile = Path(tempfile.gettempdir()) / ("hp2-route-" + args.run)
    if profile.exists():
        parser.error(f"run profile already exists: {profile}. Use a new run name.")
    try:
        out.mkdir(parents=True)
    except FileExistsError:
        parser.error(f"run output already exists: {out}. Use a new run name.")
    try:
        profile.mkdir()
    except FileExistsError:
        out.rmdir()
        parser.error(f"run profile already exists: {profile}. Use a new run name.")
    slot_name = f"campaign-slot-{args.slot_number}.json"
    initial_slot = out / f"initial-slot-{args.slot_number}.json"
    target = profile / slot_name
    prepare_slot(args.slot, initial_slot, target)

    env = dict(os.environ)
    env["HP2_CAMPAIGN_SAVE_DIR"] = str(profile)
    if args.input:
        route = profile / "route.input"
        saved_input = out / route.name
        shutil.copyfile(args.input, saved_input)
        shutil.copyfile(saved_input, route)
        env["HERB_QA_FILE"] = str(route)

    log = out / "player.log"
    missing_assertions = out / "missing-assertions.txt"
    cmd = [
        str(args.exe),
        "--game-data", str(GAME_DATA),
        "--load-slot", str(args.slot_number),
        "--verify-scenes",
        "--trace-cutscene-lines",
        *args.flag,
        "-screen-fullscreen", "0",
        "-screen-width", str(args.width),
        "-screen-height", str(args.height),
        "-logFile", str(log),
    ]
    print("launch:", " ".join(cmd), flush=True)
    watched_events = []
    if args.abort_on_driver_block:
        watched_events.append((DRIVER_BLOCK, "driver-blocked"))
    if args.abort_on_respawn:
        watched_events.append((DRIVER_RESPAWN, "driver-respawn"))
    if watched_events:
        code = run_watching_driver(cmd, env, args.timeout, log, watched_events)
    else:
        try:
            result = subprocess.run(cmd, env=env, timeout=args.timeout)
            code = result.returncode
        except subprocess.TimeoutExpired:
            code = "timeout"
    if target.exists():
        shutil.copyfile(target, out / slot_name)
    copy_frames(profile, out)
    missing = list(args.assert_regex)
    fresh_log = log.is_file()
    if fresh_log:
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
        missing_assertions.write_text("\n".join(missing) + "\n", encoding="utf-8")
    else:
        missing_assertions.unlink(missing_ok=True)
    if not fresh_log:
        print("No fresh player log was written.", flush=True)
    print("exit:", code, "missing:", missing, "output:", out, flush=True)
    return 0 if code == 0 and fresh_log and not missing else 1


if __name__ == "__main__":
    raise SystemExit(main())
