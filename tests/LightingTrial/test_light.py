"""Check the F1 light switch and the rendered scene in isolated Windows sessions."""
from datetime import datetime
import hashlib
import os
import json
from pathlib import Path
import re
import subprocess
import sys
import unittest
from PIL import Image, ImageChops, ImageStat

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
PLAYER = Path(os.environ.get("HP2_TEST_PLAYER", ROOT / "Builds/Windows/Campaign.exe")).resolve()
DATA = PLAYER.with_name(PLAYER.stem + "_Data")
CASES = {
    "Entryhall_hub": (1, "hallview -48.4 0.5 10 -48.4 0.5 18 46"),
    "Grandstaircase_hub": (1, "hallview -146 15 -17 -143 20 -5 63"),
    "Adv1Willow": (1, "hallview -18 -5 5 0 -6 5 60"),
}


def difference(a, b, area):
    return sum(ImageStat.Stat(ImageChops.difference(a, b).crop(area)).mean)/3


class Trial(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.batch = ROOT / "Verification/LightingTrial" / datetime.now().strftime("light-%m%d-%H%M%S")
        cls.batch.mkdir(parents=True)
        print(cls.batch, flush=True)
        cls.stamp = (DATA / "build-time.txt").read_text().strip()
        with (cls.batch / "build.txt").open("w") as report:
            print(cls.stamp, file=report)
            for path in (PLAYER, DATA / "Managed/Assembly-CSharp.dll", DATA / "resources.assets"):
                print(path.name, hashlib.sha256(path.read_bytes()).hexdigest(), file=report)

    def check_scene(self, scene):
        profile, camera = CASES[scene]
        name = self.batch.name + "-" + scene
        folder = self.batch / name
        state = "GState000" if scene=="Adv1Willow" else "GState020"
        slot = self.batch / (scene + ".json")
        slot.write_text(json.dumps(dict(mapPath=scene+".unr", state=state, currentState=state, health=100)))
        route = self.batch / (scene + ".input")
        commands = (HERE / "switch.input").read_text().format(camera=camera)
        if profile == 1:
            atrium = "hallview -30 1.2 -48 -30 -0.61 -65.8 55"
            if scene=="Adv1Willow":
                atrium="hallview 7.46 -11.19 316.53 10.46 -11.29 320.53 78"
            if scene=="Grandstaircase_hub":
                atrium="hallview -138 40 -17 -134 44 -11 65"
            commands = commands.replace("shot game\n", "shot game\n"+atrium+"\nwaitr .3\nshot atriumOff\n")
            commands = commands.replace("shot trial\n", """shot trial
hallcheck 2
waitr .2
shot fillOnly
hallcheck 1
waitr .2
shot buffers
hallcheck 0
hallview -30 1.2 -48 -30 -0.61 -65.8 55
waitr .4
shot atrium
""".replace("hallview -30 1.2 -48 -30 -0.61 -65.8 55",atrium) + camera + "\nwaitr .2\n")
        if scene=="Grandstaircase_hub":
            commands=commands.replace("shot buffers\n","shot buffers\nhallcheck 5\nwaitr .3\nshot solar\n")
            probes={"high":"-165 48 -68 -171 50 -68 65","diagonal":"-170 50 -85 -166 53 -89 65",
                    "glass":"-204 40 -8 -206.77 42.63 -3.46 65"}
            captures="".join(f"hallview {cam}\nwaitr .3\nshot {key}\n" for key,cam in probes.items())
            commands=commands.replace("shot trial\n","shot trial\n"+captures+camera+"\nwaitr .3\n")
        route.write_text(commands)
        with (self.batch / (scene + ".txt")).open("w") as report:
            subprocess.run([sys.executable, "tools/run_route.py", name, str(slot),
                            "--flag=--config-dir", "--flag="+str(slot.parent/name/"config"), "--input", str(route),
                            "--output", str(self.batch), "--flag=--verify-npc-ground",
                            "--require-build", self.stamp, "--width", "1280", "--height", "720",
                            "--timeout", "120"], cwd=ROOT, timeout=150, check=True, stdout=report,
                           stderr=subprocess.STDOUT)
            log = (folder / "player.log").read_text(encoding="utf-8-sig")
            self.assertIn("Loaded campaign slot 6: "+scene+".unr", log)
            self.assertIn("DRV CMD stop ", log)
            self.assertNotRegex(log, r"Exception:|Shader error|DRV BLOCK|Assertion failed|doesn't have a float or range property")
            self.assertEqual(re.findall(r"Trial lighting (\d) enabled=(\w+)", log),
                             [(str(profile), "True"), (str(profile), "False")])
            def frame(key):
                with Image.open(folder / (key+".png")) as im:
                    self.assertEqual(im.size, (1280, 720))
                    return im.convert("RGB")
            a, b, c = map(frame, ("classic", "trial", "restored"))
            area = (70, 110, 1210, 340)
            change, residual = difference(a,b,area), difference(a,c,area)
            header = difference(frame("panel"), frame("checked"), (661, 28, 685, 52))
            print("change", change, "residual", residual, "F1", header, file=report)
            print(scene, change, residual, header, flush=True)
            self.assertGreater(header, 10)
            self.assertGreater(change, 3)
            self.assertLess(change, 75)
            self.assertLess(residual, change*.35)
            if profile == 1:
                self.assertRegex(log, r"HALL lighting view=QA view camera visibleProbes=[1-9]\d* HDR=True")
                if scene=="Grandstaircase_hub":
                    self.assertIn("LUMOSFIX BIND fixtures=133 missing=0",log)
                    self.assertIn("HALL transport surfaces=",log)
                    self.assertIn("HALL solar slices=14 openings=14",log)
                    red=frame("solar").getchannel("R")
                    for i in (0,1,*range(4,16)):
                        x,y=(i%4)*320,(i//4)*180
                        lit=sum(red.crop((x+62,y+30,x+290,y+150)).histogram()[25:])
                        print("pane",(3-i//4)*4+i%4,lit,file=report)
                        with self.subTest(pane=(3-i//4)*4+i%4):
                            self.assertGreater(lit,30)
                    for view in (b,frame("atrium")):
                        stats=ImageStat.Stat(view.convert("L").crop((90,110,1190,600)))
                        self.assertGreater(stats.mean[0],18)
                        self.assertLess(stats.mean[0],180)
                        self.assertGreater(stats.stddev[0],10)
                channels = ImageStat.Stat(frame("buffers").crop(area)).mean
                print("visibility, occlusion, finish", channels, file=report)
                print("buffers", channels, flush=True)
                self.assertGreater(channels[0], 1)
                self.assertGreater(channels[1], .1)
                self.assertGreater(channels[2], 5)
                extra = difference(frame("fillOnly"), b, (80, 120, 1200, 260))
                wide = difference(frame("atriumOff"), frame("atrium"), (90,120,1190,600))
                print("additional pass", extra, "atrium", wide, file=report)
                print("additional pass", extra, "atrium", wide, flush=True)
                self.assertGreater(extra, .5)
                self.assertGreater(wide, 3)
                self.assertGreater(ImageStat.Stat(frame("atrium")).stddev[0], 8)

    def test_entry(self):
        self.check_scene("Entryhall_hub")

    def test_grand(self):
        self.check_scene("Grandstaircase_hub")

    def test_willow(self):
        self.check_scene("Adv1Willow")


if __name__ == "__main__":
    unittest.main()
