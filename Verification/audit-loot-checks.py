from collections import Counter, defaultdict
from pathlib import Path
import csv
import hashlib
import math
import re

verify = Path(__file__).resolve().parent
campaign = verify.parents[1]
data = campaign / "Builds" / "Windows" / "Campaign_Data"
stamp = (data / "build-time.txt").read_text(encoding="utf-8-sig").strip()
assembly = hashlib.sha256((data / "Managed" / "Assembly-CSharp.dll").read_bytes()).hexdigest()
root = next(path for path in sorted(verify.glob("loot-*"), reverse=True)
            if (path / "WindowsMaps.csv").exists() and
            (path / "build-time.txt").read_text(encoding="utf-8-sig").strip() == stamp)

def rows(path):
    with path.open(encoding="utf-8-sig", newline="") as file:
        return list(csv.DictReader(file))

map_rows = rows(root / "WindowsMaps.csv")
assert len(map_rows) == 42 and all(
    row["Exit"] == "0" and not row["Error"] and row["AssemblySHA256"] == assembly for row in map_rows)

fixtures = {}
for log in sorted((verify / "Routes").glob("loot-*/player.log")):
    text = log.read_text(encoding="utf-8", errors="replace")
    if f"Campaign build {stamp}" in text:
        if re.search(r"-gnome-\d$", log.parent.name):
            continue  # The separate theft diagnostics can end during the startup scene.
        assert (log.parent / "exit.txt").read_text().strip() == "0", log
        assert not re.search(r"^.*(?:Exception:|No clearance for dropped |No model for dropped )", text, re.M), log
        fixtures[log.parent.name[28:]] = fixtures.get(log.parent.name[28:], []) + [(log, text)]

expected_triggers = {(r["map"], r["actor"]): r for r in rows(campaign / "loot_outputs.csv")
                     if r["kind"] == "item_trigger"}
trigger_counts = Counter()
trigger_report = []
mass_counts = defaultdict(list)
summary = []
for case, runs in fixtures.items():
    for log, text in runs:
        drops = re.findall(r"^Dropped item (\S+) \((\w+)\) requested=\(([^)]+)\) placed=\(([^)]+)\)", text, re.M)
        if case.startswith("tags-"):
            name = case.removeprefix("tags-").rsplit("-", 1)[0]
            for identity, item, requested, placed in drops:
                if not identity.startswith("SpawnThingy"):
                    continue
                actor = identity.removesuffix("/0")
                expected = expected_triggers[(name, actor)]
                target = tuple(float(expected["spawn_unity_" + axis + "_m"]) for axis in "xyz")
                actual = tuple(float(s) for s in placed.split(","))
                delta = math.dist(target, actual)
                assert item == expected["item_class"] and delta < .001, (log, identity, delta)
                trigger_counts[(name, actor)] += 1
                trigger_report.append((name, actor, item, *target, *actual, f"{delta:.6f}", str(log)))
        if case.startswith("all-"):
            name = case.removeprefix("all-").rsplit("-", 1)[0]
            assert drops, log
            mass_counts[name].append(len(drops))
        summary.append((case, len(drops), sum(d[2] != d[3] for d in drops),
                        len(list(log.parent.glob("*.png"))), str(log)))

assert len(trigger_counts) == len(expected_triggers) == 44 and set(trigger_counts.values()) == {2}, trigger_counts
assert len(mass_counts) == 19 and all(len(counts) == 2 for counts in mass_counts.values()), mass_counts

expected_log_text = {
    "fountain": ["MECH AIM spellTrigger3 hit=True", "Triggered item SpawnThingy0", "Triggered item SpawnThingy1"],
    "iron-chest": ["Dropped item ChestIron3/7", "Dropped item ChestIron3/5/0 (WiggentreeBark)",
                   "Dropped item ChestIron3/4/0 (FlobberwormMucus)"],
    "invisible": ["Collected Ch2Skurge/InvisibleSpawn0/0", "Collected Ch2Skurge/InvisibleSpawn0/1"],
    "bowtruckle": ["Dropped item Bowtruckle0/bark (WiggentreeBark)"],
    "jar": ["MECH BEANS 0", "MECH BEANS 10", "finish 120000Duel01HarryWins.int"],
    "cauldron-card": ["Dropped item bronzecauldron0/2", "Dropped item ChestIron1/0 (WCCronk)",
                      "Dropped card ChestIron1/0"],
    "brew": ["Wiggenwell mixed at CauldronMixing1: 1"],
}
for key, indicators in expected_log_text.items():
    passed = [log for name, runs in fixtures.items() if name.rsplit("-", 1)[0] == key
              for log, text in runs if all(indicator in text for indicator in indicators)]
    assert len(passed) >= 2, (key, passed)

for attempt in (1, 2):
    phase = fixtures[f"save-{attempt}-2"]
    assert len(phase) == 1 and "Dropped item ChestIron3/5/0 (WiggentreeBark)" in phase[0][1], phase

def write(name, header, records):
    with (root / name).open("w", encoding="utf-8-sig", newline="") as file:
        writer = csv.writer(file)
        writer.writerow(header)
        writer.writerows(records)

write("TriggerCoverage.csv", "Map Actor Type OriginalX OriginalY OriginalZ ActualX ActualY ActualZ PositionErrorMetres Log".split(), trigger_report)
write("LootRuns.csv", "Case Drops AdjustedPositions Screenshots Log".split(), summary)
print("Build", stamp, "rendered", len(map_rows), "maps; trigger checks", len(trigger_report))
print("Mass release checks", sum(map(sum, mass_counts.values())), "drops across", len(mass_counts), "maps twice")
print("Evidence", root)
