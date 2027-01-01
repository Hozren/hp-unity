"""Regression routes for joints, shadows, particles and floor placement."""
import json
import subprocess
import sys
import unittest
from pathlib import Path
from PIL import Image,ImageStat
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"LightingTrial"))
import test_light as suite

class LightingDetails(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        suite.Trial.setUpClass()
        cls.batch=suite.Trial.batch

    def route(self,scene,views):
        key=self.batch.name+"-"+scene
        folder=self.batch/key
        slot=self.batch/(scene+".json")
        slot.write_text(json.dumps(dict(mapPath=scene+".unr",state="GState020",currentState="GState020",health=100)))
        route=self.batch/(scene+".input")
        commands=["waitr 1","debug","waitr .25","debuglight","debug","waitr .45"]
        for label,cam in views.items():
            if isinstance(cam,list):
                commands+=cam
                continue
            commands+=["hallview "+cam,"waitr .33","shot "+label]
        route.write_text("\n".join(commands+["waitr .4","stop"])+"\n")
        with (self.batch/(scene+".txt")).open("w") as report:
            subprocess.run([sys.executable,"tools/run_route.py",key,str(slot),"--input",str(route),
                "--flag=--verify-npc-ground","--flag=--config-dir","--flag="+str(self.batch/(scene+"-config")),"--output",str(self.batch),
                "--require-build",suite.Trial.stamp,"--width","960","--height","540","--timeout","145"],
                cwd=suite.ROOT,timeout=170,check=True,stdout=report,stderr=subprocess.STDOUT)
        log=(folder/"player.log").read_text(encoding="utf-8-sig")
        self.assertIn("DRV CMD stop ",log)
        self.assertIn("Trial lighting 1 enabled=True",log)
        self.assertNotRegex(log,r"Exception:|Shader error|DRV BLOCK|Assertion failed")
        def frame(key):
            with Image.open(folder/(key+".png")) as im:
                return im.convert("RGB")
        return frame,log

    def test_greenhouse(self):
        frame,log=self.route("Adv4Greenhouse",{
            "rope":"-31 -0.2 80 -30.77 .01 83.48 46",
            "fire":"-32.5 .1 78 -30.25 .22 81.26 65",
            "floor":"-1.59 8 43.9 -1 3.5 44.5 80",
            "sun":["hallcheck 12","waitr .3","shot sunlight","hallcheck 0"],
            "wake":["tp -5.04 -1.8 -9.73","waitr .9"],
            "walk":"-10 -.5 -10 -10 -2.6 -9.72 75"})
        self.assertIn("HALL fixed lamps=24",log)
        with self.subTest(effect="fire"):
            colors=[g/r for r,g,b in frame("fire").crop((485,145,585,295)).getdata() if r>218 and b<130]
            stone=frame("fire").crop((375,179,412,287))
            red,_,blue=ImageStat.Stat(stone).mean
            self.assertGreater(red-blue,55)
            self.assertGreater(len(colors),300)
            self.assertGreater(sum(colors)/len(colors),.48)
        with self.subTest(effect="rope"):
            spark=frame("rope")
            def gold(box):
                return sum(r>205 and g>135 and b<135 for r,g,b in spark.crop(box).getdata())
            self.assertGreater(gold((285,218,440,316)),100)
            self.assertGreater(gold((520,218,680,316)),100)
            self.assertLess(gold((425,75,535,184)),100)
        with self.subTest(effect="spider"):
            warm=sum(r>g+9 and g>b+6 and b<60 for r,g,b in frame("walk").crop((90,100,840,452)).getdata())
            print("spider",warm)
            self.assertGreater(warm,6000)
        with self.subTest(effect="floor"):
            sun=frame("sunlight").crop((576,160,875,395)).convert("L")
            print("sun",ImageStat.Stat(sun).mean,ImageStat.Stat(sun).stddev)
            self.assertGreater(ImageStat.Stat(sun).mean[0],70)
            self.assertLess(ImageStat.Stat(sun).stddev[0],12)

    def test_dungeon(self):
        frame,log=self.route("Entryhall_hub",{
            "hall":"-72 -19 -47 -65 -14 -47 85",
            "layers":["hallcheck 1","waitr .3","shot buffers","hallcheck 0"],
            "west":"-48 -11 -81 -56 -7 -81 70",
            "east":"-33 -11 -81 -26 -7 -81 70",
            "base":["hallcheck 2","waitr .3","shot eastRaw","hallcheck 0"]})
        for label,box in [("west",(244,236,279,251)),("eastRaw",(688,232,713,246))]:
            with self.subTest(arch=label):
                pixels=frame(label).crop(box).getdata()
                cold=sum(r+2<b and r<20 for r,g,b in pixels)
                print(label,cold)
                self.assertLess(cold,25)

        for box in [(5,120,95,270),(731,115,949,392)]:
            mask=frame("buffers").crop(box).getchannel("R")
            self.assertLess(ImageStat.Stat(mask).mean[0],5)
            self.assertGreater(ImageStat.Stat(frame("hall").crop(box).convert("L")).stddev[0],3)

if __name__=="__main__":
    unittest.main()
