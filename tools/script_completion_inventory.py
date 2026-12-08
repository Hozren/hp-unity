"""Inventory external ``.int`` cutscene scripts in verification logs.

For every non-empty ``GameData/System/cutscenes/*.int`` script this tool
scans all ``*.log`` files under ``Builds/Verification`` and records how many
distinct logs completed the script on the same build.  Pairing follows
``verify_scene_runs.py``: a ``start`` is keyed by ``(level, actor#, script)``
and is completed by the next ``finish`` for the same ``(level, actor#)`` when
the script name matches.  A ``start`` that is replaced by another start for
the same actor, or left pending at the end of the log, counts as an unfinished
start.

Usage (defaults match the campaign tree):
  python hp2_campaign/tools/script_completion_inventory.py
  python hp2_campaign/tools/script_completion_inventory.py \\
      --root <dir> --cutscenes <dir> --maps <dir> --output <csv>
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

ROOT = Path(__file__).resolve().parent.parent
DEFAULT_LOG_ROOT = ROOT / "Builds" / "Verification"
DEFAULT_CUTSCENES = ROOT / "GameData" / "System" / "cutscenes"
DEFAULT_MAPS = ROOT / "GameData" / "Maps"
DEFAULT_OUTPUT = DEFAULT_LOG_ROOT / "ScriptCompletionInventory.csv"

HEADER = [
    "Script",
    "MaxDistinctLogsOnOneBuild",
    "LatestBuildWithCompletion",
    "ExampleLog",
    "SecondLogSameBuild",
    "MapsContainingScriptName",
    "TwoRunBuild",
    "UnfinishedStarts",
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
    """Return (build stamp, completed keys, all start keys) for one log.

    Keys are ``(level, script, occurrence)``.  Scripts are kept as printed in
    the log; callers normalise case when matching the manifest.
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
        actor = (level, ident)
        if phase == "start":
            visits[(level, script)] += 1
            key = (level, script, visits[(level, script)])
            starts.append(key)
            pending[actor] = key
        else:
            key = pending.pop(actor, None)
            if key is None or key[:2] != (level, script):
                continue  # unpaired completion, same rule as verify_scene_runs.py
            completed.add(key)
    return stamp, completed, starts


def scan_logs(root: Path, build: str | None = None):
    """Return per-script completion entries and unfinished-start counts.

    Script names are matched case-insensitively because the game logs some
    names with different capitalisation than the file on disk (for example
    ``02080Ch1Snailintro.int``).
    """
    completions: dict[str, list[tuple[str | None, Path]]] = defaultdict(list)
    unfinished: Counter[str] = Counter()
    logs_scanned = 0
    for path in sorted(root.rglob("*.log")):
        stamp, completed, starts = read_log(path)
        if build is not None and stamp != build:
            continue
        logs_scanned += 1
        for _level, script, _occ in completed:
            completions[script.lower()].append((stamp, path))
        for key in starts:
            if key not in completed:
                unfinished[key[1].lower()] += 1
    return completions, unfinished, logs_scanned


def canonical_cutscenes(folder: Path):
    """Return {lower-case script name: canonical file name} for non-empty scripts."""
    canonical = {}
    empty = []
    for path in sorted(folder.glob("*.int")):
        if path.stat().st_size == 0:
            empty.append(path.name)
            continue
        canonical[path.name.lower()] = path.name
    return canonical, empty


def map_index(maps_folder: Path):
    """Read maps once and return {lower-case stem: raw lower-case bytes}."""
    return {
        path.stem: path.read_bytes().lower()
        for path in sorted(maps_folder.glob("*.unr"))
    }


def maps_containing(script: str, maps: dict[str, bytes]) -> str:
    needle = script[:-4].lower().encode("latin-1")
    return " | ".join(name for name, data in maps.items() if needle in data)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=DEFAULT_LOG_ROOT,
                        help="verification tree to scan recursively")
    parser.add_argument("--cutscenes", type=Path, default=DEFAULT_CUTSCENES,
                        help="folder with external .int cutscene scripts")
    parser.add_argument("--maps", type=Path, default=DEFAULT_MAPS,
                        help="folder with .unr maps")
    parser.add_argument("--build",
                        help="only count logs with this exact Campaign build stamp")
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT,
                        help="CSV output path")
    args = parser.parse_args()

    root = args.root.resolve()
    if not root.is_dir():
        parser.error(f"not a directory: {root}")
    if not args.cutscenes.is_dir():
        parser.error(f"not a directory: {args.cutscenes}")
    if not args.maps.is_dir():
        parser.error(f"not a directory: {args.maps}")

    canonical, empty = canonical_cutscenes(args.cutscenes)
    completions, unfinished, logs_scanned = scan_logs(root, args.build)
    maps = map_index(args.maps)

    # Relative log paths are computed against the verification root, matching
    # the historical inventory format (for example ``WillowAudit-074934-A\player.log``).
    rows = []
    for lower, script in sorted(canonical.items(), key=lambda item: item[1]):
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
        rows.append([script, max_logs, latest or "", example, second,
                     maps_containing(script, maps), pair_build or "",
                     unfinished.get(lower, 0)])

    args.output.parent.mkdir(parents=True, exist_ok=True)
    with args.output.open("w", encoding="utf-8-sig", newline="") as output:
        writer = csv.writer(output)
        writer.writerow(HEADER)
        writer.writerows(rows)

    paired = sum(1 for row in rows if row[1] >= 2)
    one = sum(1 for row in rows if row[1] == 1)
    never_finished = sum(1 for row in rows if row[1] == 0 and row[7] > 0)
    no_runs = sum(1 for row in rows if row[1] == 0 and row[7] == 0)
    print(f"Logs scanned: {logs_scanned}")
    if args.build is not None:
        print(f"Build filter: {args.build}")
    print(f"External scripts: {len(rows)} (empty .int ignored: {len(empty)})")
    print(f"  2+ logs on one build: {paired}")
    print(f"  1 log on one build:   {one}")
    print(f"  never finished:       {never_finished}")
    print(f"  no runs:              {no_runs}")
    if empty:
        print("Empty .int files: " + ", ".join(empty))
    print(f"Wrote {args.output}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
