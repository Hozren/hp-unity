"""Snape's cutscene must return the Slytherin guards to their patrols."""
import json
import math
import os
import re
import unittest
from unittest.mock import patch
from player import Player


class ResetLevel(Player):
    def check_posts(self, slot):
        posts = {"GFemSly9": (47, -4112), "GMaleSly1": (52, 21768),
                 "GFemSly14": (44, 0), "GMaleSly5": (45, 432)}
        entries = slot["world"]["entries"]
        scene, = [json.loads(e["data"]) for e in entries if "CutsceneDirector" in e["path"]]
        patrols = scene["patrols"]["patrols"]
        self.assertCountEqual([p["ActorName"] for p in patrols], [*posts, "GOldMaleSly1"])
        by_name = {p["ActorName"]: p for p in patrols}
        for name, (point, yaw) in posts.items():
            patrol = by_name[name]
            self.assertEqual(patrol["RouteNames"], [f"PatrolPoint{point}"])
            self.assertFalse(patrol["Walking"])
            self.assertGreater(patrol["PauseRemaining"], 0)
            model, = [json.loads(e["data"]) for e in entries
                      if "/"+name+"#" in e["path"] and "CharacterModel#" in e["path"]]
            rot = model["rotation"]
            actual = math.degrees(2*math.atan2(rot["y"], rot["w"]))
            expected = "ReachHigh" if point in (44, 45) else "Idle"
            self.assertEqual(model["sequence"], expected, name)
            duration = 20 if point in (44, 45) else 100
            self.assertLess(patrol["PauseRemaining"], duration, name)
            self.assertGreater(patrol["PauseRemaining"], duration - 10, name)
            self.assertAlmostEqual(math.remainder(actual-yaw*360/65536, 360), 0, delta=.1, msg=name)
            self.assertTrue(model["loop"])
        return scene, by_name["GOldMaleSly1"]

    @patch.dict(os.environ, HP2_NPC_GROUND_TRACE="*")
    def test_disguise(self):
        slot = dict(mapPath="Adv7SlythComRoom.unr", state="GState140", currentState="GState140",
                    health=100, playerMesh="skGoyleMesh")
        route, log = self.play("Adv7SlythComRoom", "disguise", [
            "wait 1", "tp -237.90 -7.38 -47.90", "lookat -237.90 -7.40 -51.19",
            "wait 1.5", "shot disguised", "wait 2", "save", "wait .5"], slot)
        self.assertNotIn("NPC watch ", log)
        self.assertNotIn("NPC caught Harry", log)
        self.assertNotIn("start 12060SnapeCaughtYou.int", log)
        self.assertIn("NPCGROUND GOldMaleSly1 waypoint", log)
        saved = json.loads((route/"campaign-slot-6.json").read_text(encoding="utf-8-sig"))
        self.assertEqual(saved["playerMesh"], "skGoyleMesh")
        self.check_posts(saved)

    @patch.dict(os.environ, HP2_NPC_GROUND_TRACE="*")
    def test_watch(self):
        slot = dict(mapPath="Adv7SlythComRoom.unr", state="GState140", currentState="GState140",
                    health=100, playerMesh="skharryMesh")
        route, log = self.play("Adv7SlythComRoom", "watch", [
            "wait 1", "tp -237.90 -7.38 -47.90", "lookat -237.90 -7.40 -51.19",
            "wait 1.5", "shot watch", "wait 6", "shot caught", "wait 2", "save", "wait .5"],
            slot, fast_forward=False)
        self.assertNotIn("MECH TRIGGER", log)
        match = re.search(r"NPC watch GOldMaleSly1 heard=False distance=([\d.]+) line=PC_", log)
        self.assertIsNotNone(match, str(route))
        self.assertGreater(float(match[1]), 3)
        self.assertIn("NPC watch GMaleSly5 heard=True", log)
        pursuit = log.split("NPC watch GOldMaleSly1", 1)[1].split("NPC caught Harry", 1)[0]
        self.assertIn("NPCGROUND GOldMaleSly1 step", pursuit)
        self.assertIn("NPC caught Harry GOldMaleSly1 event=CallSnape", log)
        self.assertEqual(log.count("NPC caught Harry "), 1)
        self.assertEqual(log.count("start 12060SnapeCaughtYou.int"), 1)
        self.assertEqual(log.count("finish 12060SnapeCaughtYou.int"), 1)
        self.assertEqual(log.count("NPCGROUND GOldMaleSly1 teleport"), 1)
        saved = json.loads((route/"campaign-slot-6.json").read_text(encoding="utf-8-sig"))
        self.assertEqual(saved["currentState"], "GState140")
        self.check_posts(saved)

    @patch.dict(os.environ, HP2_NPC_GROUND_TRACE="*")
    def test_snape(self):
        route, log = self.play("Adv7SlythComRoom", "snape", [
            "wait 1", "trigger CallSnape", "wait .25", "shot returned",
            "wait 2", "shot walking", "save", "wait .5"], fast_forward=False)
        _, start, rest = log.partition("start 12060SnapeCaughtYou.int")
        self.assertTrue(start)
        scene_log, finish, after = rest.partition("finish 12060SnapeCaughtYou.int")
        self.assertTrue(finish)
        # Original map PatrolPoints 0, 47, 52, 44 and 45, in Unreal X,Y.
        starts = {"GOldMaleSly1": (-2015.476, -9367.084), "GFemSly9": (-1482.173, -11391.102),
                  "GMaleSly1": (-1422.026, -11437.174), "GFemSly14": (-1020.678, -7484.316),
                  "GMaleSly5": (-2509.356, -9278.518)}
        events = re.findall(r"NPCGROUND (\w+) teleport root=\(([-.\d]+), [^,]+, ([-.\d]+)\)", scene_log)
        guards = [(name, x, z) for name, x, z in events if name != "ProfSnape0"]
        self.assertCountEqual([name for name, _, _ in guards], starts.keys())
        for name, x, z in guards:
            ux, uy = starts[name]
            self.assertAlmostEqual(float(x), uy*.0254, delta=.01, msg=name)
            self.assertAlmostEqual(float(z), ux*.0254, delta=.01, msg=name)
            self.assertIn(f"NPCGROUND {name} waypoint", scene_log+after)
        self.assertIn("NPCGROUND GOldMaleSly1 step", after)
        slot = json.loads((route/"campaign-slot-6.json").read_text(encoding="utf-8-sig"))
        self.assertEqual(slot["currentState"], "GState130")
        scene, patrol = self.check_posts(slot)
        self.assertTrue(patrol["FreePatrol"])
        self.assertEqual(patrol["RouteNames"], [f"PatrolPoint{i}" for i in (0, 1, 46, 3, 4, 5, 6)])
        self.assertGreaterEqual(patrol["Next"], 1)
        self.assertEqual([m["ActorName"] for m in scene["walking"]["motions"]
                          if m["Id"] == patrol["Motion"]], ["GOldMaleSly1"])


if __name__ == "__main__":
    unittest.main()
