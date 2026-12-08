"""Build one coverage table from the two scene inventories.

Reads ``ScriptCompletionInventory.csv`` (external ``.int`` scripts) and
``EmbeddedSceneInventory.csv`` (map-embedded ``Map.unr.CutSceneN`` scripts)
and writes ``SceneRunCoverage.csv`` with an explicit status per script:

  PAIRED          two or more distinct logs completed the script on one build
  ONE-RUN         exactly one log on its best build
  NEVER-FINISHED  starts exist but no start/finish pair completed
  NO-RUNS         listed from the map manifest, never seen in a log

Usage:
  python hp2_campaign/tools/scene_run_coverage.py
"""
from __future__ import annotations

import argparse
import csv
from pathlib import Path

WORK = Path(__file__).resolve().parent.parent
DEFAULT_ROOT = WORK / "Builds" / "Verification"
DEFAULT_OUTPUT = DEFAULT_ROOT / "SceneRunCoverage.csv"

HEADER = [
    "Kind", "Script", "Map", "Status", "MaxDistinctLogsOnOneBuild",
    "TwoRunBuild", "ExampleLog", "SecondLogSameBuild",
    "LatestBuildWithCompletion", "UnfinishedStarts", "Notes",
]


def status_of(max_logs: int, unfinished: int) -> str:
    if max_logs >= 2:
        return "PAIRED"
    if max_logs == 1:
        return "ONE-RUN"
    if unfinished > 0:
        return "NEVER-FINISHED"
    return "NO-RUNS"


def note_for(kind: str, script: str, map_name: str, status: str, max_logs: int,
             pair_build: str, latest: str, unfinished: int,
             example_log: str, second_log: str) -> str:
    notes = []
    if script == "18040HouseCup.int":
        if status == "NEVER-FINISHED":
            notes.append("GreatHall_G changes to Credits (GState180) before the finish event")
    elif script.startswith("00308Quidditch"):
        if status == "PAIRED":
            notes.append("quidditch league run; pair evidence replaces the stale "
                         "0 in the 2026-12-06 08:28 inventory")
        elif status == "NO-RUNS":
            notes.append("no map reference and no scene check in any log "
                         "(unreferenced variant)")
    elif script.startswith("00307QuidditchCam") or script == "TEMPQuidCup.int":
        notes.append("no map reference and no scene check in any log")
    if kind == "int" and status == "NO-RUNS" and not notes:
        notes.append("no scene check in any log"
                     + (" and no map reference" if map_name.startswith("(") else ""))
    if script.lower() == "changetogstate100yesbeanroom.int":
        notes.append("ceremony transition to BeanRewardRoom; separate from completing Ch3Diffindo")
    if script == "Ch3DiffindoEnd.int" and pair_build == "2026-12-06 05:41:41 +01:00":
        notes.append("DiffindoFinal-3/4 cover the final star and exit to Grounds_hub at "
                     "GState090; full challenge route still unverified")
    if script == "Ch3Diffindo.unr.CutScene9":
        if pair_build == "2026-12-07 23:23:42 +01:00":
            notes.append("stage3 bridge-return and bridge-window lower and cross the bridge "
                         "and collect ChallengeStar4; the window run has a frame after crossing")
        elif pair_build == "2026-12-08 00:43:11 +01:00":
            notes.append("stage3 scale-headless and scale-walk lower and cross the bridge and collect "
                         "ChallengeStar4; scale-walk also moves the cage to GridMover4 z=78.84")
        if latest == "2026-12-08 01:22:45 +01:00":
            notes.append("stage3 scale-verify crosses the bridge, collects ChallengeStar4 and saves "
                         "GridMover4 at z=78.84; ElevatorMover3 remains at key 0, y=1.63")
        elif latest == "2026-12-08 01:25:17 +01:00":
            notes.append("stage3 elevator-ab crosses the bridge and collects ChallengeStar4; the cage "
                         "push leaves the elevator at key 0, and direct GCageKey1 raises it to key 1")
        if latest == "2026-12-08 01:22:45 +01:00":
            notes.append("windowed runs near ChallengeStar4 have no playback log for NewMusicTrigger5; "
                         "its music cue and SFX still need verification")
        elif latest == "2026-12-08 01:25:17 +01:00":
            notes.append("stage3 audio-bridge records no music near ChallengeStar4 before QA input; "
                         "direct Trap02 and Bean02 controls log music and SFX playback")
    if script == "Ch3Diffindo.unr.CutScene11" and latest == "2026-12-08 01:25:17 +01:00":
        notes.append("stage3 elevator-ab completes this scene after a direct GCageKey1 QA trigger; "
                     "the natural snapshot contains Trigger47 but no ChristaTrigger0 relay")
    if script == "Ch3Diffindo.unr.CutScene11" and pair_build == "2026-12-08 01:41:43 +01:00":
        notes.append("stage3 star10-capture and star10-repeat use direct GCageKey1, pass the elevated "
                     "platform and collect ChallengeStar10; automatic activation remains unverified")
    if script == "Ch3Diffindo.unr.CutScene0" and pair_build == "2026-12-08 01:41:43 +01:00":
        notes.append("two stage3 book2 controls send PulleyDoorDis directly, collect ChallengeStar5 and "
                     "activate SavePoint2 by walking; cutting DiffindoRope15 remains unverified")
    if script == "Ch3Diffindo.unr.CutScene10" and pair_build == "2026-12-08 01:41:43 +01:00":
        notes.append("stage3 controls send Collapse directly and finish the scene; center and repeat "
                     "collect ChallengeStar0 after the jump; normal rope activation remains unverified")
    if script == "13060SpongeEnd.int":
        if pair_build == "2026-12-07 23:23:42 +01:00":
            notes.append("stage4-spongify A/B enter Ch4Spongify at GState140; "
                         "lesson input still unverified")
        elif pair_build == "2026-12-08 03:00:02 +01:00":
            notes.append("both runs use a control placement near the classroom and reach "
                         "Ch4Spongify at GState140 after a 0/9 lesson; lesson input is unverified")
    if script in ("13040SpongeIntro.int", "13060SpongeEnd.int", "Ch4SpongifyIntro.int"):
        pair = (example_log, second_log)
        if all("codex-stage4-current-sponge-lesson-" in log for log in pair):
            notes.append("both cited runs use a control placement near the classroom, learn "
                         "Spongify after a 0/9 lesson, and reach Ch4Spongify at GState140")
        elif script == "Ch4SpongifyIntro.int" and all("mount-ch4-high-final-" in log for log in pair):
            notes.append("both cited runs start from a Ch4Spongify save")
    if script == "11040BitOfGoyle.int":
        pair = (example_log, second_log)
        if all("codex-stage4-current-g100-to-adv6-" in log for log in pair):
            notes.append("both cited runs use a control placement on the Grandstaircase before "
                         "entering the cutscene trigger on foot, then walk to Adv6Goyle")
        elif all("codex-stage4-qa-background-g100-ron-to-adv6-" in log for log in pair):
            notes.append("both cited runs walk from the landing to the bathroom trigger and onward to "
                         "Adv6Goyle without QA placement; the upstream door was opened in a control run")
        elif all("codex-stage4-qa-background-g100-linked-" in log for log in pair):
            notes.append("both cited runs link the staircase entrance, Nick, Ron's jump and Adv6Goyle "
                         "in one run; dragondis is the only direct QA event")
    if script == "Grandstaircase_hub.unr.CutScene49" and "-g100-stairs-" in example_log:
        notes.append("completion of the stair dispatcher scene does not verify arrival on the upper landing")
    if script == "14050Riddle.int" and status == "NEVER-FINISHED":
        notes.append("DiaryForestWindows-A/B and stage5-diary-A/B travel from Sepia_Hallway "
                     "through Transition to Entryhall_hub at GState150 before a scene finish is logged")
    if script == "15040HagArrest.int" and latest == "2026-12-07 23:23:42 +01:00":
        notes.append("stage5 diary replays use QA commands to position the player and start the scene; "
                     "the natural walk to the forest requires its own verification")
    if script in ("Adv8ForrestDitchRon.int", "Adv8Forest.unr.CutScene0", "Adv8Forest.unr.CutScene2"):
        if latest == "2026-12-08 00:43:11 +01:00":
            notes.append("stage5-forest-A/B use QA position changes and both reach Adv9Aragog "
                         "at GState150; continuous traversal remains unverified")
        elif latest == "2026-12-08 00:32:27 +01:00" and script == "Adv8ForrestDitchRon.int":
            notes.append("earlier stage5 forest runs finish the intro on different builds and block "
                         "at the same walk before Adv9Aragog")
    if script == "15060Adv9bLair.int" and latest == "2026-12-08 00:43:11 +01:00":
        notes.append("stage5-aragog-A completes the intro, then respawns during combat and "
                     "ends without victory or GState160; stage5-aragog-B ends during the intro")
    if script == "15070RonRescue.int" and latest == "2026-12-06 07:41:26 +01:00":
        notes.append("stage5-aragog-A/B on 2026-12-08 00:43:11 +01:00 miss the victory, "
                     "rescue and GState160 assertions")
    if script == "Adv7SlythComRoom.unr.CutScene7" and latest == "2026-12-07 23:23:42 +01:00":
        notes.append("stage4 Adv7 replay sends PlatCutScene explicitly through the QA driver")
    if script == "Adv7SlythComRoom.unr.CutScene7" and pair_build == "2026-12-08 03:01:49 +01:00":
        notes.append("both runs walk from the SavePoint0 area and hit spellTrigger25 to start the platforms")
    if script == "12060Adv7EctoStreamCut.int" and pair_build == "2026-12-08 03:01:49 +01:00":
        notes.append("both runs reload the same upper corridor save, walk into position and hit spellTrigger19")
    if script == "12060GirlsKickOutGoyle.int" and pair_build == "2026-12-08 03:01:49 +01:00":
        notes.append("both runs begin the approach with a control placement near the dormitory")
    if script == "12060SnapeCaughtYou.int" and pair_build == "2026-12-08 03:01:49 +01:00":
        notes.append("both runs send CallSnape through the QA driver and log ResetLevel acknowledgment")
    if script == "Adv6Goyle.unr.CutScene0" and latest == "2026-12-08 03:01:49 +01:00":
        notes.append("the barn door replays use control placements and hit Padlock1")
        if pair_build == latest:
            notes.append("two replays walk through the barn, jump to collect the ingredient "
                         "and return to Grandstaircase_hub at GState115")
    if script in ("Adv6Goyle.unr.CutScene3", "Adv6Goyle.unr.CutScene4") and pair_build == "2026-12-08 03:01:49 +01:00":
        gargoyle = "gargoyle8" if script.endswith("3") else "gargoyle9"
        notes.append(f"the paired replays aim at {gargoyle} after a control placement; "
                     "the connecting stair route remains unverified")
    if script == "12020Trans2Goyle.int" and pair_build == "2026-12-08 03:01:49 +01:00":
        notes.append("both runs walk to the trigger after the Grandstaircase level-start scene "
                     "and save GState120 with skGoyleMesh")
    if script == "Entryhall_hub.unr.CutScene49" and pair_build == "2026-12-08 03:01:49 +01:00":
        notes.append("both runs walk down from the Entryhall arrival and save "
                     "Adv7SlythComRoom at GState130")
    if script == "Adv7SlythComRoom.unr.CutScene15" and pair_build == "2026-12-08 03:01:49 +01:00":
        notes.append("both runs walk from the map arrival onto the turning-room plate")
    if script == "12060Adv7BridgeFallCut.int" and pair_build == "2026-12-08 03:01:49 +01:00":
        notes.append("both runs use a control placement past the turning-room wall, then walk "
                     "to the scene and activate SavePoint0")
    if script == "Adv7SlythComRoom.unr.CutScene6" and pair_build == "2026-12-08 03:01:49 +01:00":
        notes.append("both runs walk from the ectoplasm switch and cast Lumos at gargoyle4; "
                     "the repeat also opens the hatch and lands near SavePoint0")
    if script == "Adv7SlythComRoom.unr.CutScene8" and pair_build == "2026-12-08 03:01:49 +01:00":
        notes.append("both runs walk from the far bank, cast Lumos at gargoyle6 and descend the ramp")
    if script in ("12060DracoNotHeir.int", "12060GoyleBackToHarry.int") and pair_build == "2026-12-08 03:01:49 +01:00":
        notes.append("both runs walk from BlockBack5 to the dormitory, then leave in Harry's form")
    if script in ("12080TransitionF.int", "13020GoToSponge.int") and pair_build == "2026-12-08 03:01:49 +01:00":
        notes.append("both runs walk out of Adv7 as Harry, pass through Transition and save in Entryhall")
    if status == "PAIRED" and pair_build and latest and pair_build != latest:
        notes.append(f"pair is on an earlier build ({pair_build}); the latest "
                     f"build ({latest}) has one log")
    if status == "NEVER-FINISHED":
        notes.append(f"{unfinished} start(s), no paired finish")
    if status == "NO-RUNS" and kind == "embedded":
        notes.append("listed from map aThreadScripts; no scene check in any log")
    return "; ".join(notes)


def read_rows(path: Path, kind: str):
    rows = []
    with path.open(encoding="utf-8-sig", newline="") as source:
        for row in csv.DictReader(source):
            max_logs = int(row["MaxDistinctLogsOnOneBuild"])
            unfinished = int(row.get("UnfinishedStarts") or 0)
            status = status_of(max_logs, unfinished)
            script = row["Script"]
            if kind == "int":
                map_name = row.get("MapsContainingScriptName") or "(not referenced by map)"
            else:
                map_name = row.get("Map") or script.split(".unr.", 1)[0]
            pair_build = row.get("TwoRunBuild", "")
            latest = row.get("LatestBuildWithCompletion", "")
            example_log = row.get("ExampleLog", "")
            second_log = row.get("SecondLogSameBuild", "")
            rows.append([
                kind, script, map_name, status, max_logs, pair_build,
                example_log, second_log,
                latest, unfinished,
                note_for(kind, script, map_name, status, max_logs, pair_build,
                         latest, unfinished, example_log, second_log),
            ])
    return rows


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=DEFAULT_ROOT)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    args = parser.parse_args()

    rows = []
    rows += read_rows(args.root / "ScriptCompletionInventory.csv", "int")
    rows += read_rows(args.root / "EmbeddedSceneInventory.csv", "embedded")
    rows.sort(key=lambda row: (row[0], row[2], row[1]))

    args.output.parent.mkdir(parents=True, exist_ok=True)
    with args.output.open("w", encoding="utf-8-sig", newline="") as target:
        writer = csv.writer(target)
        writer.writerow(HEADER)
        writer.writerows(rows)

    counts = {}
    for row in rows:
        counts[(row[0], row[3])] = counts.get((row[0], row[3]), 0) + 1
    for kind in ("int", "embedded"):
        print(kind)
        for status in ("PAIRED", "ONE-RUN", "NEVER-FINISHED", "NO-RUNS"):
            print(f"  {status:15} {counts.get((kind, status), 0)}")
    print(f"Wrote {args.output}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
