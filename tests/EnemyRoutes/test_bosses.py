"""Campaign boss routes with separate assertions for combat and completion."""
import os
import re
import subprocess
import unittest
from PIL import Image, ImageStat

from player import Player, ROOT, OUT, PLAYER, STAMP

class Bosses(Player):
    def test_peeves_hub_voice(self):
        for nearby in (False, True):
            with self.subTest(nearby=nearby):
                commands = ["tp -9.190 7.14 -12.25", "lookat -9.19 7.25 -9.99"] if nearby else []
                route, log = self.play("Grandstaircase_hub", "peeves-near" if nearby else "peeves-entry",
                                       commands + ["wait .16", "pos", "peeves", "shot taunt"])
                self.assertIn("MECH PEEVES phase=AnnoyanceTaunt", log, route)
                voice = re.search(r"MECH PEEVES VOICE cue=PC_PVS_happy0[123]fx playing=True actor=Peeves1 "
                                  r"spatial=1.00 rolloff=Linear distance=([\d.]+) min=([\d.]+) "
                                  r"max=([\d.]+) throw=([\d.]+)", log, re.I)
                self.assertIsNotNone(voice, route)
                distance, reference, radius, throw = map(float, voice.groups())
                self.assertGreater(distance, 0)
                self.assertGreater(radius, reference)
                if nearby:
                    self.assertLess(distance, reference)
                else:
                    self.assertGreater(distance, max(radius, throw))

    def test_peeves(self):
        cmds=["wait .6","learn 20","tp -40.69 3.72 -37.36","wait 1.8","lookat -31.5 3.5 -36.05",
              "shot rail","health","wait 2.6","shot throw","health"]
        cmds += ["aim BossRailMove0","wait 1.3","peeves"]*9
        cmds += ["wait 2","shot victory","health"]
        route,log=self.play("Ch2Skurge","peeves",cmds)
        for event in ["Peeves encounter started","Peeves cast spellEcto","Peeves spellEcto hit Harry",
                      "MECH AIM BossRailMove0 hit=True","Peeves defeated:"]:
            self.assertTrue(event in log,f"{event} missing at {route}")
        self.assertGreaterEqual(log.count("MECH AIM BossRailMove0 hit=True"),5)

    def test_aragog(self):
        cmds=["wait 2","combatroll 0","learn 19","learn 22","shot lair","health",
              "castall AragogWebAnchor","wait 2","shot falling","wait 2","health","shot hunt"]
        cmds+=["aim Aragog0","wait .19"]*90
        cmds+=["wait 7","health","shot end"]
        route,log=self.play("Adv9Aragog","aragog",cmds)
        masks=re.findall(r"Aragog Diffindo anchor (\d+); severed=(\d+)",log)
        self.assertEqual(len({bit for bit,_ in masks}),8,masks)
        self.assertTrue("Aragog hunting at" in log,route)
        self.assertTrue("Aragog Rictusempra:" in log and "rearing=True" in log,route)
        self.assertTrue("Aragog defeated:" in log,route)

    def test_basilisk(self):
        cmds=["wait .7","tp .004 -9.8 .43","wait 2","swordstate","pos","shot sword","health","wait 4"]
        for i in range(60):
            cmds+=["swordshot","wait .55"]
            if i in (3,12,24,48):
                cmds+=["shot fight"+str(i),"health"]
        cmds+=["wait 3","shot end","health"]
        route,log=self.play("Adv12Chamber","basilisk",cmds)
        for phase in (1,2):
            self.assertTrue("Basilisk encounter started, phase "+str(phase) in log,route)
            hits=re.findall(rf"Basilisk sword impact, phase {phase}, hole -?\d+, damage (\d+), regional [\d.]+, health (\d+)",log)
            self.assertTrue(hits,route)
            self.assertEqual(int(hits[-1][1]),0,hits)
            self.assertTrue(f"Basilisk defeated phase={phase}" in log,route)

    def test_willow(self):
        route,log=self.play("Adv1Willow","roots",[
            "learn 13","wait .8","tp 20.8 -10.6 .53","lookat 1 -10 1","wait .5","health",
            "shot roots","wait 2","shot sweep","wait 5","health",
            "tp -10.31 -10.88 18.61","wait 1","tp -4.2 -11.6 10","wait .6",
            "lookat -3.854 -7.313 4.599","shot captive","aim spellTrigger2","wait 3","shot free"])
        self.assertTrue(re.search(r"Willow root \d hit .*damage=[1-9]",log),route)
        self.assertTrue("00049PreWhompFree" in log and "00050WhompFree" in log,route)
        self.assertTrue("MECH AIM spellTrigger2 hit=True" in log,route)
        with Image.open(route/"captive.png") as im:
            self.assertGreater(ImageStat.Stat(im.convert("L")).stddev[0],10)

    def test_walk_from_start(self):
        folder=OUT/"willow"
        folder.mkdir()
        game=ROOT/"GameData"
        cmd=[str(PLAYER),"--game-data",str(game),"--map",str(game/"Maps/Adv1Willow.unr"),
             "--play-map","--game-state","GState000","--verify-willow-route","--quit-after-willow",
             "--verify-willow-frames",str(folder),"-screen-fullscreen","0","-screen-width","960",
             "-screen-height","540","-logFile",str(folder/"player.log")]
        (folder/"launch.txt").write_text(subprocess.list2cmdline(cmd))
        result=subprocess.run(cmd,env=dict(os.environ,HP2_CAMPAIGN_SAVE_DIR=str(folder),
                              HP2_MECH_SKIP_INTRO="1"),timeout=320)
        self.assertEqual(result.returncode,0)
        log=(folder/"player.log").read_text(errors="replace")
        for event in ["Campaign build "+STAMP,"Willow input replay Aim","Willow input replay Hit",
                      "Willow input replay Rescue","Willow input replay reached Grounds_Night"]:
            self.assertTrue(event in log,event)
        self.assertNotIn("timed out",log[-500:])
        movement=re.findall(r"furthest bone .* moved ([\d.]+) m",log)
        self.assertGreater(max(map(float,movement),default=0),.1)
        with Image.open(folder/"RonTarget.png") as im:
            self.assertGreater(ImageStat.Stat(im.convert("L")).stddev[0],10)

if __name__=="__main__":
    unittest.main()
