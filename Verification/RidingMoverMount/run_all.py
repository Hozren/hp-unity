"""Run the riding-movers / ledge-mount verification matrix sequentially.

Four routes x two runs against the fixed Windows build. Sequential on purpose:
the defects under test are frame-timing sensitive, so parallel players would
skew the evidence. run_route.py stores each run's log, slots and frames under
Verification/Routes/<run>/.
"""
import subprocess
import sys
from pathlib import Path

CAMPAIGN = Path(__file__).resolve().parents[2]
RUNNER = CAMPAIGN / "tools" / "run_route.py"
ROUTES = CAMPAIGN / "Verification" / "Routes"
OLD = CAMPAIGN / "Builds" / "Verification" / "Routes"
BUILD = "2026-12-09 23:52:03 +01:00"

CASES = [
    # (run name, slot, route input) - mounts (defect B)
    ("ridefix-mount-01", ROUTES / "mount-controls-final-01/campaign-slot-6.json",
     ROUTES / "mount-controls-final-01/route.input"),
    ("ridefix-mount-02", ROUTES / "mount-controls-final-02/campaign-slot-6.json",
     ROUTES / "mount-controls-final-02/route.input"),
    # Grandstaircase moving flights walk (defect A)
    ("ridefix-g100-01", ROUTES / "codex-stage4-current-g100-stairs-middle-1796707546/initial-slot-6.json",
     ROUTES / "codex-stage4-current-g100-stairs-middle-1796707546/route.input"),
    ("ridefix-g100-02", ROUTES / "codex-stage4-current-g100-stairs-middle-1796707546/initial-slot-6.json",
     ROUTES / "codex-stage4-current-g100-stairs-middle-1796707546/route.input"),
    # Adv7SlythComRoom loop platforms: board, ride, transfer (defect A)
    ("ridefix-adv7plat-01", ROUTES / "codex-stage4-adv7-platform0-aligned-board-1796698327/campaign-slot-6.json",
     ROUTES / "codex-stage4-adv7-platform0-aligned-board-1796698327/route.input"),
    ("ridefix-adv7plat-02", ROUTES / "codex-stage4-adv7-platform1-transfer-1796698354/campaign-slot-6.json",
     ROUTES / "codex-stage4-adv7-platform1-transfer-1796698354/route.input"),
    # Grandstaircase ElevatorMover1 timed board (defect A, moving stair)
    ("ridefix-elevator-01", OLD / "codex-stage4-qa-background-adv6-save9-diary-second-stair-timed-board-1796717938/initial-slot-6.json",
     OLD / "codex-stage4-qa-background-adv6-save9-diary-second-stair-timed-board-1796717938/route.input"),
    ("ridefix-elevator-02", OLD / "codex-stage4-qa-background-adv6-save9-diary-second-stair-timed-board-1796717938/initial-slot-6.json",
     OLD / "codex-stage4-qa-background-adv6-save9-diary-second-stair-timed-board-1796717938/route.input"),
]


def main():
    for run, slot, route in CASES:
        print(f"=== {run} ===", flush=True)
        result = subprocess.run(
            [sys.executable, str(RUNNER), run, str(slot), "--input", str(route),
             "--require-build", BUILD, "--timeout", "600"],
            cwd=CAMPAIGN / "tools")
        print(f"=== {run} exit={result.returncode} ===", flush=True)
        if result.returncode != 0:
            print(f"STOPPING: {run} failed", flush=True)
            return result.returncode
    print("ALL RUNS COMPLETE", flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
