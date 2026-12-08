"""Run a MechanicsQA route against the current Windows player.

Usage:
  python hp2_campaign/tools/run_mechanics_route.py <run> --route <file>
      (--slot <campaign-slot-N.json> | --map <Name> [--state GStateXXX])
      [--timeout 180]

The route is copied to an isolated profile so the game never reads the
repository copy. Screenshots written next to it are copied to
Builds/Verification/Routes/<run>/.
"""
import argparse
import os
import shutil
import subprocess
import tempfile
from pathlib import Path

CAMPAIGN = Path(__file__).resolve().parents[1]
VERIFY = CAMPAIGN / "Builds" / "Verification"
EXE = CAMPAIGN / "Builds" / "Windows" / "Campaign.exe"


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("run")
    parser.add_argument("--route", type=Path, required=True)
    parser.add_argument("--slot", type=Path)
    parser.add_argument("--slot-number", type=int, default=6)
    parser.add_argument("--map")
    parser.add_argument("--state", default="GState000")
    parser.add_argument("--timeout", type=int, default=180)
    parser.add_argument("--flag", action="append", default=[])
    args = parser.parse_args()

    out = VERIFY / "Routes" / args.run
    out.mkdir(parents=True, exist_ok=True)
    profile = Path(tempfile.gettempdir()) / ("hp2-mech-" + args.run)
    if profile.exists():
        shutil.rmtree(profile)
    profile.mkdir(parents=True)
    route = profile / "route.input"
    shutil.copyfile(args.route, route)
    env = dict(os.environ)
    env["HP2_CAMPAIGN_SAVE_DIR"] = str(profile)
    env["HP2_MECH_QA_FILE"] = str(route)

    log = out / "player.log"
    cmd = [str(EXE), "--game-data", str(CAMPAIGN / "GameData")]
    if args.slot:
        target = profile / ("campaign-slot-%d.json" % args.slot_number)
        shutil.copyfile(args.slot, target)
        cmd += ["--load-slot", str(args.slot_number)]
    elif args.map:
        cmd += ["--map", str(CAMPAIGN / "GameData" / "Maps" / (args.map + ".unr")),
                "--play-map", "--game-state", args.state]
    else:
        raise SystemExit("either --slot or --map is required")
    cmd += ["--verify-scenes", "--trace-cutscene-lines", *args.flag,
            "-screen-fullscreen", "0", "-screen-width", "960", "-screen-height", "540",
            "-logFile", str(log)]
    print("launch:", " ".join(cmd), flush=True)
    try:
        result = subprocess.run(cmd, env=env, timeout=args.timeout)
        code = result.returncode
    except subprocess.TimeoutExpired:
        code = "timeout"
    (out / "exit.txt").write_text(str(code), encoding="utf-8")
    for image in profile.glob("*.png"):
        shutil.copyfile(image, out / image.name)
    if log.exists():
        text = log.read_text(encoding="utf-8", errors="replace")
        print(text[-3000:], flush=True)
    print("exit:", code, "output:", out, flush=True)
    return 0 if code == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
