"""Second verification matrix: Grandstaircase stair walking, ElevatorMover1
boarding and the Adv7 platform transfer, two runs each, sequentially.

The first matrix showed the plain g100 route is interrupted by the
10030NickFrozen scene on current builds, so g100-stair-ride.input lets the
scenes finish, teleports back onto the stair landing and repeats the exact
walk where earlier builds fell from y=22.68 to y=10.90.
"""
import subprocess
import sys
from pathlib import Path

CAMPAIGN = Path(__file__).resolve().parents[2]
RUNNER = CAMPAIGN / "tools" / "run_route.py"
ROUTES = CAMPAIGN / "Verification" / "Routes"
OLD = CAMPAIGN / "Builds" / "Verification" / "Routes"
HERE = Path(__file__).resolve().parent
BUILD = "2026-12-10 00:15:53 +01:00"
# Parallel agents keep rebuilding Builds/Windows; run against a private
# snapshot so every run in the matrix uses one pinned player.
EXE = CAMPAIGN / "Builds" / "Verification" / "RidingMoverMount" / "player-snapshot" / "Campaign.exe"

CASES = [
    # Grandstaircase moving flights walk (defect A)
    ("ridefix-g100ride-01", ROUTES / "codex-stage4-current-g100-stairs-middle-1796707546/initial-slot-6.json",
     HERE / "g100-stair-ride.input"),
    ("ridefix-g100ride-02", ROUTES / "codex-stage4-current-g100-stairs-middle-1796707546/initial-slot-6.json",
     HERE / "g100-stair-ride.input"),
    # Grandstaircase ElevatorMover1 timed board (defect A, moving stair)
    ("ridefix-elevator-01", OLD / "codex-stage4-qa-background-adv6-save9-diary-second-stair-timed-board-1796717938/initial-slot-6.json",
     OLD / "codex-stage4-qa-background-adv6-save9-diary-second-stair-timed-board-1796717938/route.input"),
    ("ridefix-elevator-02", OLD / "codex-stage4-qa-background-adv6-save9-diary-second-stair-timed-board-1796717938/initial-slot-6.json",
     OLD / "codex-stage4-qa-background-adv6-save9-diary-second-stair-timed-board-1796717938/route.input"),
    # Adv7 platform transfer attempt from a live platform slot (defect A)
    ("ridefix-transfer-01", ROUTES / "ridefix-adv7plat-01/campaign-slot-6.json",
     ROUTES / "codex-stage4-adv7-platform1-transfer-1796698354/route.input"),
    ("ridefix-transfer-02", ROUTES / "ridefix-adv7plat-01/campaign-slot-6.json",
     ROUTES / "codex-stage4-adv7-platform1-transfer-1796698354/route.input"),
]


def main():
    for run, slot, route in CASES:
        print(f"=== {run} ===", flush=True)
        result = subprocess.run(
            [sys.executable, str(RUNNER), run, str(slot), "--input", str(route),
             "--exe", str(EXE), "--require-build", BUILD, "--timeout", "600"],
            cwd=CAMPAIGN / "tools")
        print(f"=== {run} exit={result.returncode} ===", flush=True)
        if result.returncode != 0:
            print(f"STOPPING: {run} failed", flush=True)
            return result.returncode
    print("ALL RUNS COMPLETE", flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
