"""Summarize NPC ground traces by original map, script binding and Windows build."""

import argparse
from collections import defaultdict
import csv
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[1] / "Verification"
SCENE = re.compile(
    r"^Scene check (\S+) #(\d+) (start|finish) (\S+) frame=\d+ time=[\d.,]+ state=(\S+)"
)
CONTACT = re.compile(
    r"^NPCGROUND (\S+) (.*?) root=\([^)]+\) sole=(-?[\d.]+) support=(.*?) fall=([\d.]+)"
)
MAP_LOAD = re.compile(r"^(?:Opened campaign map|Campaign checkpoint) (\S+)\.unr (?:in )?\S+")
SLOT_LOAD = re.compile(r"^Loaded campaign slot \d+: (\S+)\.unr$")
SPAWN = re.compile(r"^NPC spawn (\S+) (\S+) class=(\S+)")
COMMANDS = {"walkto", "runto", "leadactor", "setonpatrolpointpath", "teleport", "pathwalkto", "pathrunto"}


def read_run(log, build):
    active = {}
    completed = []
    matched_build = False
    for line in log.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        if line.startswith("Campaign build "):
            matched_build = line.removeprefix("Campaign build ") == build
            if not matched_build:
                return []
        scene = SCENE.match(line)
        if scene:
            map_name, serial, event, source, state = scene.groups()
            key = (map_name.casefold(), serial)
            if event == "start":
                active[key] = (source.casefold(), state.casefold(), defaultdict(lambda: [0, 0, 0]))
            elif key in active:
                started_source, started_state, actors = active.pop(key)
                if started_source == source.casefold():
                    completed.append((key[0], started_source, started_state, actors, True))
        contact = CONTACT.match(line)
        if contact:
            name, action, sole, support, falling = contact.groups()
            for _, _, actors in active.values():
                sample = actors[name.casefold()]
                sample[1] += action == "waypoint-snap"
                sample[2] += action == "waypoint-unresolved"
                if support != "none" and float(falling) == 0:
                    floor = float(support.rsplit("@", 1)[1])
                    sample[0] += abs(floor - float(sole)) <= 0.01
    if not matched_build:
        return []
    started = [(map_name, source, state, actors, False)
               for (map_name, _), (source, state, actors) in active.items()]
    return completed + started


def ambient_coverage(logs, directory, build):
    spawned = defaultdict(set)
    grounded = defaultdict(set)
    variants = defaultdict(set)
    for log in logs:
        level = None
        actors = {}
        for line in log.read_text(encoding="utf-8-sig", errors="replace").splitlines():
            if line.startswith("Campaign build ") and line.removeprefix("Campaign build ") != build:
                break
            load = MAP_LOAD.match(line) or SLOT_LOAD.match(line) or SCENE.match(line)
            if load and load[1].casefold() != level:
                level = load[1].casefold()
                actors.clear()
            spawn = SPAWN.match(line)
            if spawn and level is not None:
                key = (level, spawn[1].casefold())
                actors[spawn[2].casefold()] = key
                spawned[key].add(log)
                variants[key].add(spawn[3])
            contact = CONTACT.match(line)
            if not contact or contact[1].casefold() not in actors or contact[4] == "none" or float(contact[5]) > 0:
                continue
            if abs(float(contact[3]) - float(contact[4].rsplit("@", 1)[1])) <= .01:
                grounded[actors[contact[1].casefold()]].add(log)

    with (directory / "ambient_routes.csv").open(encoding="utf-8-sig", newline="") as source, (
        directory / "ambient_coverage.csv"
    ).open("w", encoding="utf-8-sig", newline="") as output:
        writer = csv.writer(output)
        writer.writerow(("build", "map", "generator", "export_index", "group", "runs_with_spawn",
                         "runs_with_ground_sample", "observed_variants", "ground_sample_logs"))
        for row in csv.DictReader(source):
            if row["order"] != "0":
                continue
            key = (row["map"].casefold(), row["generator"].casefold())
            writer.writerow((build, row["map"], row["generator"], row["generator_export_index"], row["group"],
                             len(spawned[key]), len(grounded[key]), " | ".join(sorted(variants[key])),
                             " | ".join(str(log.relative_to(ROOT)) for log in sorted(grounded[key]))))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("build", help="Exact timestamp in 'Campaign build' log lines")
    args = parser.parse_args()
    index = defaultdict(dict)
    logs = sorted((ROOT / "Routes").glob("npc-ground-*/player.log"))
    for log in logs:
        for map_name, source, state, actors, completed in read_run(log, args.build):
            traces, finished = index[map_name, source, state].setdefault(log, (defaultdict(lambda: [0, 0, 0]), False))
            for name, counts in actors.items():
                for i, value in enumerate(counts):
                    traces[name][i] += value
            index[map_name, source, state][log] = (traces, finished or completed)

    directory = ROOT / "NpcGround"
    bindings = defaultdict(set)
    with (directory / "motions.csv").open(encoding="utf-8-sig", newline="") as source:
        for row in csv.DictReader(source):
            if row["command"].casefold() not in COMMANDS or not row["ground_candidates"]:
                continue
            binding = tuple(row[key] for key in ("map", "source", "scene_actor", "scene_export_index", "scene_group"))
            bindings[binding].update(actor.rsplit("#", 1)[0] for actor in row["ground_candidates"].split(" | "))

    with (directory / "coverage.csv").open("w", encoding="utf-8-sig", newline="") as output:
        writer = csv.writer(output)
        writer.writerow(("build", "map", "source", "scene_actor", "scene_export_index", "scene_group",
                         "actor", "started_runs", "completed_runs", "runs_with_ground_sample", "waypoint_snaps",
                         "unresolved_waypoints", "ground_sample_logs"))
        for binding, declared in sorted(bindings.items()):
            map_name, source, _, _, group = binding
            states = {token.casefold() for token in re.findall(r"GState\d+", group, re.I)}
            runs = {log: visit for (level, file, state), visits in index.items()
                    if (level, file) == (map_name.casefold(), source.casefold()) and (not states or state in states)
                    for log, visit in visits.items()}
            for actor in sorted(declared, key=str.casefold):
                samples = {log: actors[actor.casefold()] for log, (actors, _) in runs.items() if actor.casefold() in actors}
                grounded = [str(log.relative_to(ROOT)) for log, diagnostics in samples.items() if diagnostics[0]]
                writer.writerow((args.build, *binding, actor, len(runs), sum(finished for _, finished in runs.values()),
                                 len(grounded),
                                 sum(values[1] for values in samples.values()),
                                 sum(values[2] for values in samples.values()), " | ".join(grounded)))
    ambient_coverage(logs, directory, args.build)


if __name__ == "__main__":
    main()
