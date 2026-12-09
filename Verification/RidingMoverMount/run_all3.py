"""Third matrix: stationary ride on Grandstaircase ElevatorMover1 with motion
frames every 0.4 s, two runs sequentially, against the pinned player snapshot.
"""
import subprocess
import sys
from pathlib import Path

CAMPAIGN = Path(__file__).resolve().parents[2]
RUNNER = CAMPAIGN / "tools" / "run_route.py"
OLD = CAMPAIGN / "Builds" / "Verification" / "Routes"
HERE = Path(__file__).resolve().parent
BUILD = "2026-12-10 00:15:53 +01:00"
EXE = CAMPAIGN / "Builds" / "Verification" / "RidingMoverMount" / "player-snapshot" / "Campaign.exe"
SLOT = OLD / "codex-stage4-qa-background-adv6-save9-diary-second-stair-timed-board-1796717938/initial-slot-6.json"

CASES = [("ridefix-stillride-01", HERE / "elevator-still-ride.input"),
         ("ridefix-stillride-02", HERE / "elevator-still-ride.input")]


def main():
    for run, route in CASES:
        print(f"=== {run} ===", flush=True)
        result = subprocess.run(
            [sys.executable, str(RUNNER), run, str(SLOT), "--input", str(route),
             "--exe", str(EXE), "--require-build", BUILD, "--timeout", "600"],
            cwd=CAMPAIGN / "tools")
        print(f"=== {run} exit={result.returncode} ===", flush=True)
        if result.returncode != 0:
            return result.returncode
    print("ALL RUNS COMPLETE", flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
