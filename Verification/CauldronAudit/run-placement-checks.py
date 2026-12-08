import csv
import concurrent.futures
import json
import os
from pathlib import Path
import subprocess
import sys

root = Path.cwd()
output = root / "Builds/Verification/CauldronAudit/Runtime"
with (root / "cauldron_placements.csv").open(encoding="utf-8-sig", newline="") as stream:
    entries = list(csv.DictReader(stream))

def vec(x,y,z):
    return dict(x=x,y=y,z=z)

def row(r):
    return dict(actor=r["actor"],kind=r["kind"],mesh=r["mesh"],
                position=vec(*(float(r[f"unity_{axis}_m"]) for axis in "xyz")),
                rotation=vec(*((-1 if axis!="yaw" else 1)*float(r[f"{axis}_rotator"])*360/65536 for axis in ("pitch","yaw","roll"))),
                floor=float(r["floor_unity_y_m"]))

def run(run_number, name):
    directory = output / str(run_number) / name
    directory.mkdir(parents=True, exist_ok=True)
    plan = directory / "plan.json"
    state = "GState115" if name.endswith("-Hermione") else "GState040" if name=="Entryhall_hub" else "GState020"
    is_hermione = name.endswith("-Hermione")
    name = name.removesuffix("-Hermione")
    plan.write_text(json.dumps(dict(map=name, rows=[row(r) for r in entries if r["map"]==name and (name!="Grandstaircase_hub" or (r["actor"]=="HermioneCauldron0")==is_hermione)],
                                    goldRoom=name=="Grandstaircase_hub" and not is_hermione, brewAt="CauldronMixing1" if name=="Entryhall_hub" else "")), encoding="utf-8")
    log = directory / "player.log"
    env = dict(os.environ, HP2_CAULDRON_QA_PLAN=str(plan))
    command=[str(root/"Builds/Windows/Campaign.exe"), "-batchmode", "-force-d3d11", "-logFile", str(log),
             "--game-data", str(root/"GameData"), "--map", name, "--game-state", state]
    try:
        p=subprocess.run(command,env=env,timeout=95)
        text=log.read_text(encoding="utf-8",errors="replace")
        passed=p.returncode==0 and "CAULDRON QA PASS " + name in text
        messages=[line for line in text.splitlines() if "InvalidOperationException" in line or "CAULDRON QA PASS" in line]
        return run_number,name,passed," | ".join(messages) or str(p.returncode)
    except subprocess.TimeoutExpired:
        return run_number,name,False,"timeout"

if __name__ == "__main__":
    names=sorted({r["map"] for r in entries} | {"Grandstaircase_hub-Hermione"})
    if len(sys.argv)>1:
        names=[sys.argv[1]]
    with concurrent.futures.ThreadPoolExecutor(max_workers=3) as pool:
        results=list(pool.map(lambda args: run(*args), ((n,m) for n in (1,2) for m in names)))
    for result in results:
        print(*result, flush=True)
    if not all(result[2] for result in results):
        raise SystemExit(1)


