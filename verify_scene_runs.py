"""Compare the scene scripts actually exercised by independent Campaign.exe runs."""
import argparse
import csv
import re
from collections import Counter
from pathlib import Path


EVENT = re.compile(
    r"^Scene check (\S+) #(\d+) (start|finish) (.+?) frame=(\d+) "
    r"time=([\d.,]+) state=(\S+) playerCaptures=(\d+)$"
)


def read_run(path):
    stamp = None
    scenes = {}
    visits = Counter()
    pending = {}
    problems = []
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        if line.startswith("Campaign build "):
            stamp = line.removeprefix("Campaign build ").strip()
        match = EVENT.match(line)
        if not match:
            continue
        level, ident, phase, script, frame, seconds, state, captures = match.groups()
        actor = (level, ident)
        if phase == "start":
            pair = (level, script)
            visits[pair] += 1
            key = (*pair, visits[pair])
            scenes[key] = [frame, state, "", "", ""]
            if actor in pending:
                problems.append(f"unfinished scene {pending[actor]}")
            pending[actor] = key
        else:
            key = pending.pop(actor, None)
            if key is None or key[:2] != (level, script):
                problems.append(f"unpaired completion for {script}, frame {frame}")
                continue
            scenes[key][2:] = [frame, state, captures]
    if not stamp or not scenes:
        raise ValueError(f"{path}: no build stamp or scene events; launch Campaign.exe with --verify-scenes")
    if problems:
        raise ValueError(f"{path}: " + ", ".join(problems))
    return stamp, scenes


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("logs", type=Path, nargs="+")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if len({p.resolve() for p in args.logs}) != len(args.logs) or len(args.logs) < 2:
        parser.error("supply at least two different player logs")
    runs = [read_run(p) for p in args.logs]
    if len({stamp for stamp, _ in runs}) != 1:
        parser.error("the runs must use the same build")
    keys = sorted(set().union(*(set(scenes) for _, scenes in runs)))
    with args.output.open("w", newline="", encoding="utf-8") as output:
        writer = csv.writer(output)
        writer.writerow(["Build", "Map", "Script", "Visit", "Run", "Log", "StartedFrame",
                         "StartedState", "FinishedFrame", "FinishedState", "PlayerCapturesAfter"])
        for level, script, occurrence in keys:
            for index, (stamp, scenes) in enumerate(runs):
                data = scenes.get((level, script, occurrence), [""] * 5)
                writer.writerow([stamp, level, script, occurrence, index + 1, args.logs[index],
                                 *data])


if __name__ == "__main__":
    main()
