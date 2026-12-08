"""Run the standalone mover inventory probe in isolated Windows player processes."""

import argparse
import collections
import concurrent.futures
import csv
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile


CAMPAIGN = Path(__file__).resolve().parents[1]
INVENTORY = CAMPAIGN / "MoverInventory"
PLAYER = CAMPAIGN / "Builds" / "Windows" / "Campaign.exe"
SEAM = re.compile(r"^MOVERSEAM (\S+) (\S+) (.+)$")
SCENE_STATES = {
    "Adv3DungeonQuest": "GState060", "Adv6Goyle": "GState115", "Adv7SlythComRoom": "GState130",
    "Adv8Forest": "GState150", "Ch3Diffindo": "GState090", "Ch4Spongify": "GState140",
    "Entryhall_hub": "GState020", "Grandstaircase_hub": "GState100",
}
DISK_CASES = {
    "Entryhall_hub": ("Mover33", "StatueGregorySmarmy0", "StatueBase01"),
    "Adv7SlythComRoom": ("Mover49", "skStatueGregorySmarmy1", "SmarmyTrioCRotate"),
}


def read_csv(name):
    with (INVENTORY / name).open(encoding="utf-8-sig", newline="") as source:
        return list(csv.DictReader(source))


def write_json(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def case_plan(name, output, screenshots, panels, attachments, unresolved):
    return {
        "map": name,
        "output": str(output),
        "screenshots": screenshots,
        "panels": [
            {
                "mover": row["mover"],
                "mover_ref": int(row["export_ref"]),
                "review": row["review"],
                "unity_brush_path": row["unity_brush_path"],
                "visibility": row["visibility"],
                "best_wall_node": int(row["best_wall_node"] or -1),
                "point": {axis: float(row[f"best_{axis}_m"] or 0) for axis in "xyz"},
            }
            for row in panels if row["map"] == name and row["review"] != "no_wall_edge"
        ],
        "attachments": [
            {
                "mover": row["mover"],
                "mover_ref": int(row["mover_ref"]),
                "child": row["child"],
                "child_ref": int(row["child_ref"]),
                "child_class": row["child_class"],
                "status": row["status"],
            }
            for row in attachments if row["map"] == name
        ],
        "unresolved": [
            {
                "actor": row["actor"],
                "property": row["property"],
                "value": row["value"],
                "existing_tag_targets": row["existing_tag_targets"],
                "export_ref": int(row["export_ref"]),
            }
            for row in unresolved if row["map"] == name
        ],
    }


def seam_log(path):
    result = {}
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        found = SEAM.match(line)
        if found:
            _, mover, details = found.groups()
            result.setdefault(mover, []).append(dict(item.split("=", 1) for item in details.split() if "=" in item))
    return result


def run_case(player, output, name, attempt, state, screens, panels, attachments, unresolved, timeout):
    folder = output / name / state / f"pass-{attempt}"
    folder.mkdir(parents=True, exist_ok=False)
    config = case_plan(name, folder, screens, panels, attachments, unresolved)
    write_json(folder / "plan.json", config)
    logfile = folder / "player.log"
    with tempfile.TemporaryDirectory(prefix="hp2-mover-qa-") as profile:
        env = dict(os.environ, HP2_MOVER_QA_PLAN=str(folder / "plan.json"), HP2_CAMPAIGN_SAVE_DIR=profile,
                   HP2_MOVER_SEAMS=name, HP2_MOVER_ATTACHMENT_PROBE="1")
        command = [
            str(player), "-batchmode", "-force-d3d11", "-logFile", str(logfile),
            "--game-data", str(CAMPAIGN / "GameData"), "--map", name, "--game-state", state,
        ]
        try:
            exit_code = subprocess.run(command, env=env, timeout=timeout, check=False).returncode
        except subprocess.TimeoutExpired:
            exit_code = "timeout"

    observations_path = folder / "observations.json"
    observations = json.loads(observations_path.read_text(encoding="utf-8-sig")) if observations_path.is_file() else {}
    if logfile.exists():
        decisions = seam_log(logfile)
        for panel in observations.get("panels", ()):
            panel["runtime_seams"] = decisions.get(panel["mover"], [])
    result = {
        "map": name, "attempt": attempt, "state": state, "exit": exit_code, "folder": str(folder),
        "planned_panels": len(config["panels"]), "planned_attachments": len(config["attachments"]),
        "planned_unresolved": len(config["unresolved"]),
        **observations,
    }
    write_json(folder / "result.json", result)
    print(f"{name} {state} pass {attempt}: exit {exit_code}, "
          f"{len(result.get('panels', ()))} panels, {len(result.get('attachments', ()))} attachments", flush=True)
    return result


def missing_states(results, initial_matrix):
    candidates = collections.defaultdict(dict)
    observed = collections.defaultdict(set)
    for run in results:
        name = run["map"]
        for category in ("panels", "attachments"):
            for row in run.get(category, ()):
                case = (category, row["mover"], row.get("child", ""))
                if row["status"].endswith("_excluded_in_state"):
                    candidates[name][case] = set(row.get("otherStates") or ())
                else:
                    observed[name].add(case)
    followup = {}
    for name, cases in candidates.items():
        remaining = {case: states - initial_matrix[name] for case, states in cases.items() if case not in observed[name]}
        while remaining:
            counts = collections.Counter(state for states in remaining.values() for state in states)
            if not counts:
                break
            pick = min(counts, key=lambda state: (-counts[state], state))
            followup.setdefault(name, set()).add(pick)
            remaining = {case: states for case, states in remaining.items() if pick not in states}
    return followup


def write_summary(output, metadata, results):
    write_json(output / "runs.json", {"player": metadata, "runs": results})
    with (output / "inventory-results.csv").open("w", encoding="utf-8-sig", newline="") as target:
        writer = csv.writer(target)
        writer.writerow([
            "map", "state", "pass", "kind", "mover", "child", "status", "runtime_parent", "panels_with_lightmap",
            "runtime_seam_treatments", "closed_seam_weight", "open_seam_weight", "key_observations", "colliders",
            "restored_mover", "restored_endpoint", "build",
        ])
        for run in results:
            base = (run["map"], run["state"], run["attempt"])
            for row in run.get("panels", ()):
                treatments = "|".join(sorted({edge["treatment"] for edge in row.get("runtime_seams", ()) if "treatment" in edge}))
                writer.writerow([*base, "panel", row["mover"], "", row["status"], "", row["bakedAtlas"], treatments,
                                 row["closedSeamWeight"], row["openSeamWeight"] if row["openingObserved"] else "",
                                 "", int(row["hasBrushCollider"]), "", "", run.get("build", "")])
            for row in run.get("attachments", ()):
                writer.writerow([*base, "attachment", row["mover"], row["child"], row["status"], row.get("selectedParent", ""),
                                 "", "", "", "", len(row["poses"]), row["colliders"], row["restoredMover"],
                                 row["restoredEndpoint"], run.get("build", "")])
            for row in run.get("unresolved", ()):
                writer.writerow([*base, "unresolved_field", "", row["actor"], row["status"], row.get("selectedParent", ""),
                                 "", "", "", "", "", "", "", "", run.get("build", "")])


def run_disk_case(player, output, name, attempt, state, screens, attachment, trigger, timeout):
    folder = output / "disk-checkpoints" / name / state / f"pass-{attempt}"
    folder.mkdir(parents=True)
    expected = folder / "expected.json"
    result = {"map": name, "state": state, "pass": attempt, "mover": attachment["mover"], "child": attachment["child"], "phases": {}}
    with tempfile.TemporaryDirectory(prefix="hp2-mover-save-") as profile:
        saved = Path(profile) / "campaign-slot-6.json"
        for phase in ("write", "read"):
            if phase == "read" and (not saved.is_file() or not expected.is_file()):
                result["phases"][phase] = {"exit": "checkpoint_missing"}
                break
            phase_output = folder / phase
            phase_output.mkdir()
            config = case_plan(name, phase_output, screens, [], [attachment], [])
            config.update(checkpointPhase=phase, checkpointTrigger=trigger, checkpointExpected=str(expected))
            plan_file = phase_output / "plan.json"
            write_json(plan_file, config)
            log = phase_output / "player.log"
            env = dict(os.environ, HP2_MOVER_QA_PLAN=str(plan_file), HP2_CAMPAIGN_SAVE_DIR=profile)
            args = ["--map", name, "--game-state", state] if phase == "write" else ["--load-slot", "6"]
            command = [str(player), "-batchmode", "-force-d3d11", "-logFile", str(log),
                       "--game-data", str(CAMPAIGN / "GameData"), *args]
            try:
                exit_code = subprocess.run(command, env=env, timeout=timeout, check=False).returncode
            except subprocess.TimeoutExpired:
                exit_code = "timeout"
            observations = phase_output / "disk-observation.json"
            phase_result = {"exit": exit_code}
            if observations.is_file():
                phase_result.update(json.loads(observations.read_text(encoding="utf-8-sig")))
            result["phases"][phase] = phase_result
            if phase == "write" and saved.is_file():
                shutil.copy2(saved, folder / saved.name)
            print(f"{name} {state} disk checkpoint {phase} pass {attempt}: exit {exit_code}", flush=True)
    write_json(folder / "disk-result.json", result)
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path, help="New directory for results and isolated run logs")
    parser.add_argument("--player", type=Path, default=PLAYER)
    parser.add_argument("--map", action="append", default=[], help="Map filter, repeat to select several")
    parser.add_argument("--state", action="append", default=[], metavar="MAP=GSTATE", help="Choose a map's initial states, repeat for a state matrix")
    parser.add_argument("--passes", type=int, default=2)
    parser.add_argument("--jobs", type=int, default=2)
    parser.add_argument("--timeout", type=int, default=180)
    parser.add_argument("--screenshots", action="store_true")
    parser.add_argument("--no-state-retry", action="store_true", help="Skip follow-up states indicated by excluded actors")
    parser.add_argument("--disk-checkpoints", action="store_true", help="Also drive and restart the Entryhall and Adv7 checkpoints")
    parser.add_argument("--disk-checkpoints-only", action="store_true", help="Run only the representative disk checkpoint cases")
    args = parser.parse_args()
    player, output = args.player.resolve(), args.output.resolve()
    if not player.is_file():
        parser.error(f"player executable does not exist: {player}")
    if min(args.passes, args.jobs, args.timeout) < 1:
        parser.error("--passes, --jobs and --timeout must be positive")
    if output.exists():
        parser.error(f"output directory already exists: {output}")

    panels, attachments = read_csv("panels.csv"), read_csv("attachments.csv")
    unresolved = read_csv("unresolved_attachments.csv")
    maps = {row["map"] for row in panels if row["review"] != "no_wall_edge"} | {
        row["map"] for row in (*attachments, *unresolved)
    }
    states = collections.defaultdict(set)
    for option in args.state:
        name, _, state = option.partition("=")
        if name not in maps or not re.fullmatch(r"GState[0-9]+", state, re.IGNORECASE):
            parser.error(f"invalid map state: {option!r}")
        states[name].add("GState" + state[6:])
    requested = set(args.map)
    if requested - maps:
        parser.error(f"maps outside the inventory: {', '.join(sorted(requested - maps))}")
    maps = sorted(requested or maps)
    matrix = {name: states.get(name, {SCENE_STATES.get(name, "GState000")}) for name in maps}
    disk_names = sorted(set(maps) & DISK_CASES.keys())
    if args.disk_checkpoints_only and not disk_names:
        parser.error("the map filter selects no representative disk checkpoint case")
    player_data = player.parent / (player.stem + "_Data")
    files = {"player": player, "managed_assembly": player_data / "Managed" / "Assembly-CSharp.dll"}
    metadata = {}
    for key, path in files.items():
        if path.is_file():
            with path.open("rb") as source:
                metadata[key] = {"path": str(path), "sha256": hashlib.file_digest(source, "sha256").hexdigest()}
    stamp = player_data / "build-time.txt"
    if stamp.is_file():
        metadata["build"] = stamp.read_text(encoding="utf-8-sig").strip()

    output.mkdir(parents=True)
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.jobs) as pool:
        def run_matrix(batch):
            pending = [
                pool.submit(run_case, player, output, name, index, state, args.screenshots,
                            panels, attachments, unresolved, args.timeout)
                for index in range(1, args.passes + 1) for name, candidates in batch.items() for state in sorted(candidates)
            ]
            return [job.result() for job in concurrent.futures.as_completed(pending)]

        results = [] if args.disk_checkpoints_only else run_matrix(matrix)
        if results and not args.no_state_retry:
            results.extend(run_matrix(missing_states(results, matrix)))
        disk_results = []
        if args.disk_checkpoints or args.disk_checkpoints_only:
            jobs = []
            for name in disk_names:
                mover, child, trigger = DISK_CASES[name]
                attachment = next(row for row in attachments if (row["map"], row["mover"], row["child"]) == (name, mover, child))
                for state in sorted(matrix[name]):
                    for index in range(1, args.passes + 1):
                        jobs.append(pool.submit(run_disk_case, player, output, name, index, state, args.screenshots,
                                                attachment, trigger, args.timeout))
            disk_results.extend(job.result() for job in concurrent.futures.as_completed(jobs))
    results.sort(key=lambda run: (run["map"], run["state"], run["attempt"]))
    write_summary(output, metadata, results)
    if disk_results:
        disk_results.sort(key=lambda run: (run["map"], run["state"], run["pass"]))
        write_json(output / "disk-checkpoints.json", {"player": metadata, "runs": disk_results})
    complete = all(run["exit"] == 0 and len(run.get("panels", ())) == run["planned_panels"] and
                   len(run.get("attachments", ())) == run["planned_attachments"] and
                   len(run.get("unresolved", ())) == run["planned_unresolved"] for run in results)
    complete &= all(run["phases"]["write"]["exit"] == 0 and run["phases"]["read"]["exit"] == 0 and
                    run["phases"]["read"].get("matchesSavedPose") for run in disk_results)
    return 0 if complete else 1


if __name__ == "__main__":
    raise SystemExit(main())
