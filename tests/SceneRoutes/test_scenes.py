"""Exercise embedded threads using exact script names in the Windows player."""
from test_manifest import scenes
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import unittest
from PIL import Image, ImageStat

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
from verify_scene_runs import read_run


class Scenes(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.batch = ROOT / "Verification/SceneRoutes" / datetime.now().strftime("scenes-%y%m%d-%H%M%S")
        cls.batch.mkdir(parents=True)
        print(cls.batch, flush=True)
        cls.build = (ROOT / "Builds/Windows/Campaign_Data/build-time.txt").read_text(encoding="utf-8-sig").strip()

    def play(self, name, level, commands, state="GState000", isolated=False, marks=""):
        key = self.batch.name + "-" + name
        slot = self.batch / (name + ".json")
        route = slot.with_suffix(".input")
        slot.write_text(json.dumps(dict(mapPath=level+".unr", state=state, currentState=state, health=100)))
        route.write_text(commands+"\nwaitr .35\nstop\n")
        folder = self.batch / key
        with slot.with_suffix(".txt").open("w") as output:
            result = subprocess.run([sys.executable, "tools/run_route.py", key, str(slot), "--input", str(route),
                "--flag=--verify-npc-ground", *(["--flag=--verify-embedded-only"] if isolated else []),
                "--flag=--config-dir", "--flag="+str(self.batch/(name+"-config")),
                "--output", str(self.batch), "--require-build", self.build, "--width", "800", "--height", "450",
                "--timeout", "320"], cwd=ROOT, stdout=output, stderr=subprocess.STDOUT,
                env=dict(os.environ, HP2_NPC_HEADING_TRACE="*", HP2_SCENE_AUDIT="1",HP2_GROUND_MARKS=marks))
        log = (folder / "player.log").read_text(encoding="utf-8-sig", errors="replace")
        self.assertEqual(result.returncode, 0, folder)
        self.assertIn("DRV CMD stop ", log)
        self.assertFalse(re.findall(r"^.*(?:Exception:|DRV BLOCK|Assertion failed).*", log, re.M)[:3])
        return folder, log

    def frame(self, folder, name):
        with Image.open(folder / (name+".png")) as image:
            self.assertEqual(image.size, (800,450))
            self.assertGreater(ImageStat.Stat(image.convert("L")).stddev[0], 4, name)
            return image.convert("RGB")

    def test_intro(self):
        folder, log = self.play("opening", "PrivetDr", """speed 3
wait 6
shot crane
wait 11
shot street
wait 3
shot street2
hallview 31.14 1.6 -30 31.14 1.6 -25.31 55
waitr .4
shot house""")
        self.assertIn("start 00001PrivetIntro.int", log)
        for frame in ("crane", "street", "street2"):
            self.frame(folder, frame)
        with Image.open(folder/"house.png") as shot:
            self.assertEqual(shot.size,(800,450))
            self.assertLess(ImageStat.Stat(shot.convert("L").crop((420,130,460,240))).mean[0], 3)
        self.assertIn("STAGE ",log)
        self.assertFalse(re.findall(r"^STAGE (?:Hagrid0|ron0) .*",log,re.M))

    def test_ron(self):
        folder, log = self.play("return", "PrivetDr", """wait 3
shot ron-running
wait 4
shot ron-speaking""", "GState010")
        self.assertIn("start 00001PrivetIntroPart3.int", log)
        self.assertIn("STAGE ron0 ",log)
        self.assertNotIn("STAGE Hagrid0 ",log)
        for frame in ("ron-running", "ron-speaking"):
            self.frame(folder,frame)

    def test_willow(self):
        folder, log = self.play("willow", "Adv1Willow", """wait .6
tp -8.780 -11.918 18.740
wait .4
trigger RonFree
wait 2
shot release
wait 9
shot car
waitdone 100""", "GState010")
        self.assertIn("start 00050WhompFree.int",log)
        self.assertIn("finish 00050WhompFree.int",log)
        self.assertNotIn("DRV DONE TIMEOUT",log)
        self.assertNotIn("start Adv1Willow.unr.CutScene0 ",log)
        for name in ("release","car"):
            self.frame(folder,name)

    def test_embedded(self):
        maps = {}
        self.locations = {}
        exits = set()
        for level, state, script, props in scenes():
            self.locations[script] = props["Location"]
            if re.search(r"^\s*BaseCam FadeOut",props["aThreadScripts"],re.I|re.M):
                exits.add(script)
            # A level exit, death or an obsolete camera owner must not mask
            # an unrelated scene in the same map.
            separate = props["FileName"] or script in {
                "Adv11bSecrets.unr.CutScene9", "Adv1Willow.unr.CutScene14",
                "Adv1Willow.unr.CutScene17", "Adv4Greenhouse.unr.CutScene2"}
            suffix = "-"+script.split(".")[-1] if separate else ""
            dialogue = re.search(r"\b(Talk|Say|Think)\s",props["aThreadScripts"],re.I)
            timeout = 620 if script=="Grandstaircase_hub.unr.CutScene3" else 300 if dialogue else 95
            maps.setdefault((level,state,suffix), []).append((script,timeout))
        self.assertEqual(sum(map(len,maps.values())),228)
        # Keep the scripted fade, but do not leave a black screen for unrelated scenes.
        for key,cases in maps.items():
            if key[:2]!=("Grounds_Night","GState010"):
                cases.sort(key=lambda case:case[0] in exits)
        if os.getenv("HP2_SCENE_EXITS")=="1":
            focus = {("Grounds_Night","GState000",""),("Grandstaircase_hub","GState020",""),
                     ("Entryhall_hub","GState020","")}
            maps = {key:maps[key] for key in focus}
        selected = os.getenv("HP2_SCENE_MAPS")
        with ThreadPoolExecutor(6) as pool:
            jobs = {key:pool.submit(self.check_map, *key, scripts)
                    for key, scripts in sorted(maps.items(),key=lambda row:-sum(t for _,t in row[1]))
                    if not selected or key[0] in selected.split(",")}
            self.assertTrue(jobs)
            for level, job in jobs.items():
                with self.subTest(level=level):
                    job.result()

    def check_map(self, level, state, suffix, cases):
        route = ["speed 8", "wait 1"]
        scripts = dict(cases)
        for script,timeout in cases:
            if script in ("Grounds_hub.unr.CutScene9", "Adv4Greenhouse.unr.CutScene2"):
                x,y,z = self.locations[script]
                route.extend([f"tp {x} {y+.5} {z}", "wait .5"])
            route.extend(["scene "+script, "wait .3", "shot "+script, "wait .7", "shot "+script+"-b"])
            # The night patrol stays paused until the entrance scene releases Ron.
            if script=="Grounds_Night.unr.CutScene0":
                self.assertIn("Grounds_Night.unr.CutScene79", scripts)
                route.extend(["wait 165","shot patrol"])
            else:
                route.append(f"waitdone {timeout}")
        folder, log = self.play(level+"-"+state+suffix, level, "\n".join(route), state, isolated=True)
        _, events = read_run(folder/"player.log")
        done = {s for (m,s,_),data in events.items() if m==level and data[2]}
        missing = sorted(set(scripts)-done)
        print(level,len(done.intersection(scripts)),len(scripts),missing,flush=True)
        self.assertFalse(missing)
        self.assertFalse(re.findall(r"DRV DONE TIMEOUT.*|DRV SCENE .*False",log))
        self.assertEqual(len(list(folder.glob("*.unr.*.png"))),2*len(scripts))
        self.assertFalse([v for v in re.findall(r"NPCHEADING (\S+) dot=([-\d.]+)",log) if float(v[1])<0][:10])


if __name__ == "__main__":
    unittest.main()
