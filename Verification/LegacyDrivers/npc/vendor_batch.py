import datetime
from pathlib import Path
import subprocess
import sys

qa = Path(__file__).resolve().parent
wrapper = qa / "vendor_routes.py"
stamp = datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
runs = [
    ("entry-buy", "yes", "trader-funded.json", "trader.input", "GMaleSly2",
        ("Vendor purchase GMaleSly2 item=FlobberwormMucus price=50 beans=200",
         "Vendor decline GMaleSly2 bought=1", "MECH BEANS 200"), True),
    ("entry-decline", "no", "trader-funded.json", "trader.input", "GMaleSly2",
        ("Vendor decline GMaleSly2 bought=0", "MECH BEANS 250"), False),
    ("entry-poor", "yes", "trader-empty.json", "trader.input", "GMaleSly2",
        ("Vendor insufficient beans GMaleSly2 price=50 beans=0", "MECH BEANS 0"), False),
    ("duel", "yes", "duel-trader-funded.json", "duel-trader.input", "DuelVendor0",
        ("Vendor purchase DuelVendor0 duel=Duel01 price=10 beans=15", "Campaign checkpoint Duel01.unr GState090"), False),
    ("stair-buy", "yes", "staircase-trader-funded.json", "staircase-trader.input", "GFemSly0",
        ("Vendor purchase GFemSly0 item=FlobberwormMucus price=50 beans=200", "Vendor decline GFemSly0 bought=1"), True),
    ("grounds-buy", "yes", "grounds-trader-funded.json", "grounds-trader.input", "FredWeasley1",
        ("Vendor purchase FredWeasley1 item=VendorNimbusBroom price=700 beans=25", "Collected vendor gear VendorNimbusBroom", "SavePoint SavePoint1 saved"), False),
]
filter_name = sys.argv[1] if len(sys.argv) > 1 else ""
repeats = int(sys.argv[2]) if len(sys.argv) > 2 else 2
status = 0
priority = ("entry-buy", "entry-decline", "entry-poor", "grounds-buy", "duel", "stair-buy")
for goal, selection, fixture, route, actor, required, close_after in sorted(runs, key=lambda row: priority.index(row[0])):
    if filter_name and filter_name != "all" and filter_name not in goal:
        continue
    for iteration in range(1, repeats + 1):
        run = f"npc-vendor-{goal}-{stamp}-{iteration}"
        cmd = [sys.executable, str(wrapper), run, selection, fixture, "--route", route, "--actor", actor]
        for marker in required:
            cmd += ["--require", marker]
        if close_after:
            cmd.append("--close-after")
        if goal == "grounds-buy":
            cmd += ["--save-at", "93.460", "-4.343", "62.623", "--verify-nimbus-save"]
        print("Starting", run, flush=True)
        result = subprocess.run(cmd)
        status |= result.returncode
        print(f"Vendor QA {run} exit={result.returncode}", flush=True)
        if result.returncode:
            break
sys.exit(status)

