from concurrent.futures import ThreadPoolExecutor
from datetime import datetime
from pathlib import Path
import csv
import json
import os
import re
import subprocess
import sys

verify = Path(__file__).resolve().parent
campaign = verify.parents[1]
stamp = datetime.now().strftime("%Y%m%d-%H%M%S-%f")
suite = verify / ("loot-" + stamp)
suite.mkdir()
build_stamp = (campaign / "Builds" / "Windows" / "Campaign_Data" / "build-time.txt").read_text(encoding="utf-8-sig").strip()
(suite / "build-time.txt").write_text(build_stamp + "\n", encoding="utf-8")
if sys.argv[1:] == ["--final"]:
    for group in ((), ("--mass",), ("--save-cycle",), ("--all-maps",), ("--visual", "fountain", "iron-chest", "brew")):
        subprocess.run([sys.executable, __file__, *group], cwd=campaign, check=True)
    raise SystemExit(0)
if sys.argv[1:] == ["--all-maps"]:
    raise SystemExit(subprocess.run([sys.executable, str(campaign / "verify_windows.py"),
        "--output", str(suite), "--workers", "2"], cwd=campaign).returncode)
routes = {
    "fountain": ("Adv1Willow", "GState000", ["tp 39 -9.7 -45.5", "beans", "aim spellTrigger3", "wait 1.5",
                    "lookat 39 -10.6 -49", "shot fountain", "tp 38.51 -11.8 -49.09", "wait .5", "beans", "stop"]),
    "iron-chest": ("Adv3DungeonQuest", "GState060", ["tp -8.1 -51.6 -50.9", "aim ChestIron3", "wait 3.8",
                      "targets BarkSpawn", "castall BarkSpawn [ChestIron3%2F5]", "wait 2", "shot iron-chest", "wait .3", "stop"]),
    "invisible": ("Ch2Skurge", "GState070", ["tp -34.4 6.65 -8.1", "spawners", "aim InvisibleSpawn0", "wait 2.3",
                     "shot invisible", "wait .3", "stop"]),
    "bowtruckle": ("Ch3Diffindo", "GState095", ["tp -6.7 6 -54", "aim Bowtruckle0", "wait 1.8",
                      "shot bowtruckle", "wait .3", "stop"]),
    "jar": ("Duel01", "GState090", ["beans", "trigger HarryWonDuel", "wait 5", "beans", "shot jar", "wait .3", "stop"]),
}
routes["iron-chest"] = ("Adv3DungeonQuest", "GState060", [
    "tp -12.4 -49.8 -50.9", "aim ChestIron3", "wait 6", "targets BarkSpawn",
    "cut BarkSpawn", "cut MucusSpawn", "wait 1.5", "tp -12.4 -49.8 -50.9",
    "lookat -10.64 -50.4 -50.9", "shot iron-chest", "wait .3", "stop"])
routes["fountain"] = ("Adv1Willow", "GState000", [
    "tp 39 -9.7 -45.5", "beans", "aim spellTrigger3", "wait .8",
    "lookat 39 -10.6 -49", "shot fountain", "tp 38.51 -11.6 -49.09",
    "wait .4", "beans", "wait .3", "stop"])
routes["cauldron-card"] = ("Adv3DungeonQuest", "GState060", [
    "tp -61.5 -11.8 -15", "aim bronzecauldron0", "wait 4",
    "tp -45.8 -11.8 -10.18", "aim ChestIron1", "wait 7", "shot cauldron-card", "wait .3", "stop"])
routes["brew"] = ("Entryhall_hub", "GState090", [
    "tp -91.5 1.2 10.56", "lookat -92.09 2.5 10.56", "pos", "shot cauldron", "wait 2", "shot bottle",
    "wait 4", "pos", "move 0 -0.5 0.3", "wait .5", "pos", "shot after-brew", "wait .4", "stop"])
routes["brew-grounded"] = ("Entryhall_hub", "GState090", [
    "tp -91.5 3.2 10.56", "lookat -92.09 2.5 10.56", "wait 1.2", "pos",
    "shot cauldron", "wait 5", "pos", "move 0 -0.5 0.3", "wait .5", "pos", "shot after-brew", "wait .4", "stop"])
routes["gnome"] = ("Ch3Diffindo", "GState095", [
    "tp 1.64 -6.1 -37.17", "wait 5", "gnomes", "beans", "stop"])
routes["cauldron-display"] = ("Entryhall_hub", "GState090", [
    "tp -90.35 2.72 11.9", "lookat -91.8 2.1 9.6", "wait 1", "shot alcove", "wait .4",
    "tp 5.15 -11.92 -122.15", "lookat 3.65 -12.35 -119.8", "wait 1", "shot classroom", "wait .4", "stop"])
with (campaign / "loot_actors.csv").open(encoding="utf-8-sig") as inventory:
    triggers = {}
    mass_maps = {}
    cauldrons = []
    for actor in csv.DictReader(inventory):
        if actor["kind"] == "item_trigger":
            triggers.setdefault(actor["map"], set()).add(actor["tag"])
        if actor["kind"] in ("chest", "cauldron", "spawner", "enemy_bark_drop"):
            base = "Chest" if actor["kind"] == "chest" else actor["class"]
            mass_maps.setdefault(actor["map"], set()).add(base)
        if actor["kind"] == "mixing_cauldron" and "bMixingEnabled=True" in actor["notes"]:
            cauldrons.append(actor)
for map_name, tags in triggers.items():
    routes["tags-" + map_name] = (map_name, {
        "Adv1Willow": "GState000", "Ch1Rictusempra": "GState030", "Ch3Diffindo": "GState095",
        "Ch7Gryffindor": "GState180", "Grounds_hub": "GState080",
    }[map_name], ["trigger " + tag for tag in sorted(tags)] + ["wait 1", "stop"])

visual = "--visual" in sys.argv[1:]
names = [name for name in sys.argv[1:] if name != "--visual"] or list(routes)
if names == ["--mass"]:
    names = []
    for map_name, prefixes in mass_maps.items():
        if map_name == "Adv1Willow":
            continue
        name = "all-" + map_name
        routes[name] = (map_name, {
            "Grounds_hub": "GState080", "Grandstaircase_hub": "GState080", "Entryhall_hub": "GState090",
            "Adv3DungeonQuest": "GState060", "Ch2Skurge": "GState070", "Ch3Diffindo": "GState095",
            "Ch4Spongify": "GState130", "Adv6Goyle": "GState110", "Adv8Forest": "GState140",
            "Adv4Greenhouse": "GState090", "Adv7SlythComRoom": "GState120",
        }.get(map_name, "GState000"), ["cut " + prefix for prefix in sorted(prefixes)] + ["wait 9", "stop"])
        names.append(name)
brew_positions = {}
if names[0] == "--brew-maps":
    selected_maps = set(names[1:])
    names = []
    stages = {
        "Adv12Chamber": "GState170", "Adv8Forest": "GState140", "Entryhall_hub": "GState090",
        "Grandstaircase_hub": "GState090", "Grounds_hub": "GState080", "Grounds_Night": "GState080",
    }
    for cauldron in cauldrons:
        map_name, actor = cauldron["map"], cauldron["actor"]
        if selected_maps and map_name not in selected_maps:
            continue
        if map_name == "Entryhall_hub" and actor == "CauldronMixing1":
            continue
        name = f"brew-map-{map_name}-{actor}"
        x, y, z = [float(cauldron[f"unity_{axis}_m"]) for axis in "xyz"]
        direction = -1 if map_name == "Grounds_hub" and actor == "CauldronMixing8" else 1
        brew_positions[name] = dict(x=x + direction * .57, y=y + .8, z=z)
        routes[name] = (map_name, stages[map_name], [
            f"lookat {x:.3f} {y+.35:.3f} {z:.3f}", "wait 2", "pos",
            "wait 4", "pos", "stop"])
        names.append(name)
print("Verification output", suite, flush=True)

def run(case):
    map_name, state, lines = routes[case]
    repeat = True
    for attempt in range(1, 3 if repeat else 2):
        name = f"loot-{stamp}-{case}-{attempt}"
        route = suite / f"{case}-{attempt}.input"
        route.write_text("\n".join(lines) + "\n", encoding="utf-8")
        folder = verify / "Routes" / name
        folder.mkdir()
        active_input = folder / "pending.input"
        active_input.write_bytes(route.read_bytes())
        (folder / "route.input").write_bytes(route.read_bytes())
        log = folder / "player.log"
        exe = campaign / "Builds" / "Windows" / "Campaign.exe"
        environment = dict(os.environ, HP2_MECH_QA_FILE=str(active_input), HP2_CAMPAIGN_SAVE_DIR=str(folder))
        args = [str(exe), "-force-d3d11", "--game-data", str(campaign / "GameData"),
            "--verify-scenes", "--trace-cutscene-lines", "-logFile", str(log)]
        args.extend(("-screen-fullscreen", "0", "-screen-width", "960", "-screen-height", "540") if visual else ("-batchmode",))
        if case.startswith("brew") or case == "gnome":
            fixture = {
                "mapPath": str(campaign / "GameData" / "Maps" / (map_name + ".unr")),
                "state": state, "currentState": state, "health": 100,
            }
            if case.startswith("brew"):
                fixture.update(wiggenBark=1, flobberMucus=1)
                environment["HP2_PAWN_PROBE"] = "1"
                if case in brew_positions:
                    fixture["world"] = {
                        "position": brew_positions[case],
                        "rotation": {"w": 1},
                        "entries": [{"path": ":Hp2.Cutscenes.CutsceneDirector#0",
                                     "data": json.dumps({"actors": [], "usedViews": []})}],
                    }
            else:
                fixture["pickedBeans"] = [f"fixture/{i}" for i in range(40)]
            (folder / "campaign-slot-6.json").write_text(json.dumps(fixture), encoding="utf-8")
            args.extend(("--load-slot", "6"))
        else:
            args.extend(("--map", map_name, "--game-state", state))
        try:
            exit_code = subprocess.run(args, cwd=campaign, env=environment, timeout=40).returncode
        except subprocess.TimeoutExpired:
            exit_code = "timeout"
        (folder / "exit.txt").write_text(str(exit_code), encoding="utf-8")
        content = log.read_text(encoding="utf-8", errors="replace") if log.exists() else ""
        useful = [line for line in content.splitlines() if re.search(
            r"^(Campaign build|MECH AIM|MECH BEANS|MECH POS|Dropped item|Triggered item|No clearance|No model|Collected|.*Exception:|Scene check.*(HarryWins|Duel.*Wins)|MECH (?:TARGET|CASTALL).+BarkSpawn|Wiggenwell mixed|Dropped card|Gnome stole|PAWNFLOOR CauldronMixing)", line)]
        print(f"{name} exit={exit_code} ({len(useful)} observations)\n" + "\n".join(
            [line for line in useful if line.startswith(("No clearance", "No model"))] if case.startswith("all-") else useful[:55]), flush=True)

def save_cycle():
    cases = [
        ["tp -12.4 -49.8 -50.9", "aim ChestIron3", "wait 6.2", "tp -81.0 -49.0 -67.82", "wait 3", "stop"],
        ["targets BarkSpawn", "cut BarkSpawn", "wait 1.5", "stop"],
    ]
    for attempt in (1, 2):
        saved = json.dumps({
            "mapPath": str(campaign / "GameData" / "Maps" / "Adv3DungeonQuest.unr"),
            "state": "GState060", "currentState": "GState060", "health": 100,
        })
        for phase, lines in enumerate(cases, start=1):
            folder = verify / "Routes" / f"loot-{stamp}-save-{attempt}-{phase}"
            folder.mkdir()
            route = folder / "pending.input"
            route.write_text("\n".join(lines) + "\n", encoding="utf-8")
            (folder / "route.input").write_bytes(route.read_bytes())
            slot = folder / "campaign-slot-6.json"
            slot.write_text(saved, encoding="utf-8")
            log = folder / "player.log"
            env = dict(os.environ, HP2_MECH_QA_FILE=str(route), HP2_CAMPAIGN_SAVE_DIR=str(folder))
            args = [str(campaign / "Builds" / "Windows" / "Campaign.exe"), "-batchmode", "-force-d3d11",
                "--game-data", str(campaign / "GameData"), "--load-slot", "6", "--verify-scenes", "-logFile", str(log)]
            code = subprocess.run(args, cwd=campaign, env=env, timeout=60).returncode
            (folder / "exit.txt").write_text(str(code), encoding="utf-8")
            text = log.read_text(encoding="utf-8")
            assert code == 0 and ("Campaign build " + build_stamp) in text, folder
            if phase == 1:
                assert "SavePoint SavePoint2 saved at" in text, folder
                saved = slot.read_text(encoding="utf-8-sig")
                entries = json.loads(saved)["world"]["entries"]
                drops = next(json.loads(x["data"])["items"] for x in entries if "DroppedItemCheckpoint" in x["path"])
                assert {"ChestIron3/4", "ChestIron3/5"} <= {item["id"] for item in drops}, folder
                print("Saved both child generators:", slot, flush=True)
            else:
                assert "MECH TARGET BarkSpawn [ChestIron3%2F5]" in text, folder
                assert "Dropped item ChestIron3/5/0 (WiggentreeBark)" in text, folder
                print("Restored child generator delivered bark:", log, flush=True)

if names == ["--save-cycle"]:
    save_cycle()
else:
    with ThreadPoolExecutor(max_workers=1 if visual else 2) as executor:
        list(executor.map(run, names))
