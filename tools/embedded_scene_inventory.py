"""Inventory map-embedded scripts (``Map.unr.CutSceneN``) against verification logs.

The main ``ScriptCompletionInventory.csv`` covers external ``.int`` scripts.
This tool combines two sources:

* every map cutscene that stores its own ``aThreadScripts`` threads
  (``EmbeddedSceneManifest.csv``, produced once from the original maps), so a
  cutscene that never ran is still listed as an explicit gap;
* every ``Scene check`` event in the logs, so completed runs are paired.

Pairing follows ``verify_scene_runs.py``: a ``start`` is keyed by
``(level, actor#, script)`` and is completed by the next ``finish`` for the
same ``(level, actor#)`` when the script matches.  A ``start`` that is never
paired is counted as an unfinished start.

Usage (defaults match the campaign tree):
  python hp2_campaign/tools/embedded_scene_inventory.py
  python hp2_campaign/tools/embedded_scene_inventory.py --root <dir> --output <csv>
"""
from __future__ import annotations

import argparse
import csv
import re
from collections import Counter, defaultdict
from datetime import datetime, timezone
from pathlib import Path

EVENT = re.compile(
    r"^Scene check (\S+) #(\d+) (start|finish) (.+?) frame=(\d+) "
    r"time=([\d.,]+) state=(\S+) playerCaptures=(\d+)$"
)
BUILD_PREFIX = "Campaign build "

WORK = Path(__file__).resolve().parent.parent
DEFAULT_ROOT = WORK / "Builds" / "Verification"
DEFAULT_MANIFEST = DEFAULT_ROOT / "EmbeddedSceneManifest.csv"
DEFAULT_OUTPUT = DEFAULT_ROOT / "EmbeddedSceneInventory.csv"

HEADER = [
    "Script",
    "Map",
    "MaxDistinctLogsOnOneBuild",
    "LatestBuildWithCompletion",
    "ExampleLog",
    "SecondLogSameBuild",
    "UnfinishedStarts",
    "TwoRunBuild",
]


def build_sort_key(stamp: str | None):
    """Sort build stamps chronologically when possible, empty first."""
    if not stamp:
        return datetime.min.replace(tzinfo=timezone.utc)
    try:
        parsed = datetime.fromisoformat(stamp)
    except ValueError:
        return datetime.min.replace(tzinfo=timezone.utc)
    return parsed if parsed.tzinfo else parsed.replace(tzinfo=timezone.utc)


def read_log(path: Path):
    """Return (build stamp, completed script keys, unfinished start counts).

    Only embedded scripts (names containing ``.unr.``) are kept.  Script names
    are returned as printed in the log; callers normalise case.
    """
    stamp = None
    visits: Counter[tuple[str, str]] = Counter()
    pending: dict[tuple[str, str], tuple[str, str, int]] = {}
    completed: set[tuple[str, str, int]] = set()
    starts: list[tuple[str, str, int]] = []

    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        if line.startswith(BUILD_PREFIX):
            stamp = line[len(BUILD_PREFIX):].strip()
            continue
        match = EVENT.match(line)
        if not match:
            continue
        level, ident, phase, script, _frame, _seconds, _state, _captures = match.groups()
        embedded = ".unr." in script
        actor = (level, ident)
        if phase == "start":
            # Track every start so actor pairing matches verify_scene_runs.py;
            # only embedded scripts are inventoried.
            visits[(level, script)] += 1
            key = (level, script, visits[(level, script)])
            if embedded:
                starts.append(key)
            pending[actor] = key
        else:
            key = pending.pop(actor, None)
            if key is None or key[:2] != (level, script):
                continue  # unpaired completion, same rule as verify_scene_runs.py
            if embedded:
                completed.add(key)
    return stamp, completed, starts


def collect(root: Path, build: str | None = None):
    """Scan all logs and return raw embedded completion data."""
    completions: dict[str, list[tuple[str | None, Path]]] = defaultdict(list)
    unfinished: Counter[str] = Counter()
    observed_name: dict[str, str] = {}
    logs_scanned = 0
    logs_with_embedded = 0

    for path in sorted(root.rglob("*.log")):
        stamp, completed, starts = read_log(path)
        if build is not None and stamp != build:
            continue
        logs_scanned += 1
        if completed or starts:
            logs_with_embedded += 1
        for _level, script, _occurrence in completed:
            lower = script.lower()
            observed_name.setdefault(lower, script)
            completions[lower].append((stamp, path))
        for key in starts:
            if key not in completed:
                unfinished[key[1].lower()] += 1
    return completions, unfinished, observed_name, logs_scanned, logs_with_embedded


def load_map_cutscenes(manifest_path: Path):
    """Return {lower-case ``Map.unr.Name``: canonical name} for embedded cutscenes."""
    canonical: dict[str, str] = {}
    with manifest_path.open(encoding="utf-8-sig", newline="") as source:
        for row in csv.DictReader(source):
            if row.get("HasEmbeddedThreads", "").lower() != "true":
                continue
            map_name = row["Map"]
            script = f"{map_name}.unr.{row['CutSceneActor']}"
            canonical[script.lower()] = script
    return canonical


def build_rows(canonical, completions, unfinished, observed_name, root: Path):
    rows = []
    scripts = {}
    for lower in set(canonical) | set(completions) | set(unfinished):
        scripts[lower] = canonical.get(lower) or observed_name.get(lower) or lower

    for lower, script in sorted(scripts.items(), key=lambda item: (item[1].split(".unr.", 1)[0], item[1])):
        entries = completions.get(lower, [])
        by_build: dict[str | None, set[Path]] = defaultdict(set)
        for stamp, path in entries:
            by_build[stamp].add(path)

        max_logs = max((len(paths) for paths in by_build.values()), default=0)
        latest = max((stamp for stamp, _ in entries), key=build_sort_key, default=None)
        pair_build = max(
            (stamp for stamp, paths in by_build.items() if len(paths) >= 2),
            key=build_sort_key,
            default=None,
        )
        shown_build = pair_build or latest
        shown_logs = sorted(by_build.get(shown_build, set()))
        example = str(shown_logs[0].relative_to(root)) if shown_logs else ""
        second = str(shown_logs[1].relative_to(root)) if len(shown_logs) > 1 else ""

        rows.append([
            script,
            script.split(".unr.", 1)[0],
            max_logs,
            latest or "",
            example,
            second,
            unfinished.get(lower, 0),
            pair_build or "",
        ])
    return rows


def print_summary(rows, canonical, observed_name, logs_scanned, logs_with_embedded):
    total = len(rows)
    paired = sum(1 for row in rows if row[2] >= 2)
    one = sum(1 for row in rows if row[2] == 1)
    never_finished = sum(1 for row in rows if row[2] == 0 and row[6] > 0)
    no_runs = sum(1 for row in rows if row[2] == 0 and row[6] == 0)
    maps = Counter(row[1] for row in rows)

    print(f"Logs scanned: {logs_scanned} (with embedded events: {logs_with_embedded})")
    print(f"Embedded scripts: {total} ({len(canonical)} present in maps, "
          f"{len(observed_name)} observed in logs)")
    print("Coverage on a single build:")
    print(f"  2+ logs:       {paired}")
    print(f"  1 log:         {one}")
    print(f"  never finished:{never_finished:>3} (started, no paired finish)")
    print(f"  no runs:       {no_runs:>3} (listed from map exports)")
    print("Maps:", len(maps))


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=DEFAULT_ROOT,
                        help="verification tree to scan recursively")
    parser.add_argument("--manifest", type=Path, default=DEFAULT_MANIFEST,
                        help="EmbeddedSceneManifest.csv with map cutscene actors")
    parser.add_argument("--build",
                        help="only count logs with this exact Campaign build stamp")
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT,
                        help="CSV output path")
    args = parser.parse_args()

    root = args.root.resolve()
    if not root.is_dir():
        parser.error(f"not a directory: {root}")
    if not args.manifest.is_file():
        parser.error(f"not a file: {args.manifest}")

    canonical = load_map_cutscenes(args.manifest)
    completions, unfinished, observed_name, logs_scanned, with_embedded = collect(root, args.build)
    rows = build_rows(canonical, completions, unfinished, observed_name, root)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    with args.output.open("w", encoding="utf-8-sig", newline="") as output:
        writer = csv.writer(output)
        writer.writerow(HEADER)
        writer.writerows(rows)

    if args.build is not None:
        print(f"Build filter: {args.build}")
    print_summary(rows, canonical, observed_name, logs_scanned, with_embedded)
    print(f"Wrote {args.output}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
