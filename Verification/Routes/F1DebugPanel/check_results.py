"""Check results of the F1 debug routes against the logs and actual checkpoint."""
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent
FILES = ("state", "currentState", "health", "spells", "wiggenwellPotions", "wiggenBark", "flobberMucus",
         "bicornHorns", "boomslangSkins", "housePoints", "challenges", "wizardCards")


def player_log(run):
    assert (run / "exit.txt").read_text().strip() == "0"
    log = (run / "player.log").read_text(encoding="utf-8")
    assert "Campaign build " in log and "Exception:" not in log
    return log


def willow(run):
    log = player_log(run)
    first, second = log.split("Campaign debug applied 1 changes on Adv1Willow")[1:]
    assert "CURSOR free" in first and "CURSOR locked spellTrigger2" not in first and "RootCreakSound" not in first
    assert "CURSOR locked spellTrigger2" in second and "RootCreakSound" in second and "WillowReleaseAngliaSound" in second


def skurge(run):
    log = player_log(run)
    before, after = log.split("Campaign debug restored Ch2Skurge", 1)
    assert "Campaign debug applied 16 changes on Ch2Skurge" in before
    assert "MECH BEANS 123" in before and "MECH HEALTH 21" in before and "MECH BEANS 0" in before
    assert "Collected challenge star ChallengeStar0" in before
    assert "MECH HEALTH 46" in after and "MECH BEANS 123" in after
    assert "Collected final star FinalStar1" in after
    original = (run / "start-slot.json").read_bytes()
    final = run / "result-original-slot.json"
    if not final.exists():
        final.write_bytes((run / "slots/campaign-slot-1.json").read_bytes())
    assert original == final.read_bytes()
    debug = run / "result-debug-slot.json"
    if not debug.exists():
        copies = list((run / "slots/Debug").glob("*.json"))
        assert len(copies) == 1
        debug.write_bytes(copies[0].read_bytes())
    data = json.loads(debug.read_text(encoding="utf-8"))
    stats = {key: data[key] for key in FILES}
    stats["beans"] = len(data["pickedBeans"]) - data["vendors"]["spentBeans"]
    world = data["world"]["entries"]
    scene = json.loads(next(entry["data"] for entry in world if "CutsceneDirector" in entry["path"]))
    pickups = json.loads(next(entry["data"] for entry in world if "ChallengeStarPickups" in entry["path"]))
    stats.update(challengeStars=scene["stars"], challengeScore=scene["score"])
    assert (stats["health"], stats["beans"], stats["wiggenwellPotions"], stats["wiggenBark"],
            stats["flobberMucus"], stats["bicornHorns"], stats["boomslangSkins"]) == (46, 123, 7, 11, 12, 1, 2)
    assert stats["housePoints"] == [725, 155, 240, 399] and stats["wizardCards"] == [1]
    assert stats["challenges"] == [{"level": "Ch2Skurge", "score": 500}]
    assert stats["spells"] == [1, 4, 13, 22, 20]
    assert stats["challengeStars"] == 5 and 1400 <= stats["challengeScore"] <= 1434
    assert "ChallengeStar0" not in [star["name"] for star in pickups["stars"]]
    stats["originalSlotSHA256"] = hashlib.sha256(original).hexdigest()
    (run / "verified-save-fields.json").write_text(json.dumps(stats, indent=2) + "\n", encoding="utf-8")


def duel(run):
    log = player_log(run)
    assert "MECH MAP Duel01.unr state=GState010" in log
    blocked, enabled = log.split("Campaign debug applied 4 changes on Duel01", 1)[1].split(
        "Campaign debug applied 1 changes on Duel01", 1)
    assert "Duel shot opponent" in blocked and "Duel shot Harry" not in blocked
    assert "Duel shot Harry 25" in enabled and "Duel impact 25: Harry=100, opponent=50, damage=50" in enabled
    assert "Campaign debug restarted Duel01" in enabled


def chamber(run):
    log = player_log(run)
    assert "MECH MAP Adv12Chamber.unr state=GState170" in log
    blocked, enabled = log.split("Campaign debug applied 2 changes on Adv12Chamber", 1)[1].split(
        "Campaign debug applied 1 changes on Adv12Chamber", 1)
    assert "MECH CMD aimrelease" in blocked and "Sword spell fired" not in blocked
    assert "Sword spell fired with charge" in enabled
    assert "Harry died by debug command; restoring campaign checkpoint" in enabled


if __name__ == "__main__":
    import sys

    scenarios = {"Willow": willow, "Skurge": skurge, "Duel": duel, "Chamber": chamber}
    names = sys.argv[1:] or [f"{scenario}-{number}" for scenario in scenarios for number in (1, 2)]
    for name in names:
        scenarios[name.split("-")[0]](ROOT / name)
        print(name, "PASS")
