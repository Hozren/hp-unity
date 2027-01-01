"""Measure penumbra on a wall bracket and a stair lantern."""
import json,os
import subprocess
import sys
import unittest
from pathlib import Path
from PIL import Image,ImageStat,ImageChops
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"LightingTrial"))
import test_light as suite

class SoftShadows(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        suite.Trial.setUpClass()
        cls.batch=suite.Trial.batch

    def route(self,scene,views,quality):
        sceneName=scene
        scene+=str(quality)
        config=self.batch/(scene+"-config")
        config.mkdir()
        (config/"Game.ini").write_text(f"[WinDrv.WindowsClient]\nEnhancedLighting=True\nShadowQuality={quality}\n")
        if os.getenv("HP2_TEST_TUNING")=="1":
            sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"Performance"))
            from test_steps import KEYS
            with (config/"Game.ini").open("a") as settings:
                settings.write('[HP2.Performance]\n'+''.join(k+'=True\n' for k in KEYS))
        key=self.batch.name+"-"+scene
        folder=self.batch/key
        slot=self.batch/(scene+".json")
        slot.write_text(json.dumps(dict(mapPath=sceneName+".unr",state="GState020",currentState="GState020",health=100)))
        route=self.batch/(scene+".input")
        commands=["waitr 1"]
        for label,cam in views.items():
            commands+=["hallview "+cam,"waitr .33","shot "+label]
        route.write_text("\n".join(commands+["waitr .4","stop"])+"\n")
        with (self.batch/(scene+".txt")).open("w") as report:
            subprocess.run([sys.executable,"tools/run_route.py",key,str(slot),"--input",str(route),
                "--flag=--verify-npc-ground","--flag=--config-dir","--flag="+str(self.batch/(scene+"-config")),"--output",str(self.batch),
                "--require-build",suite.Trial.stamp,"--width","960","--height","540","--timeout","145"],
                cwd=suite.ROOT,timeout=170,check=True,stdout=report,stderr=subprocess.STDOUT)
        log=(folder/"player.log").read_text(encoding="utf-8-sig")
        if os.getenv("HP2_TEST_TUNING")=="1": self.assertIn("PERF active=8191",log)
        self.assertIn("DRV CMD stop ",log)
        self.assertIn(f"HALL quality shadows={quality}",log)
        self.assertNotRegex(log,r"Exception:|Shader error|DRV BLOCK|Assertion failed")
        def frame(key):
            with Image.open(folder/(key+".png")) as im:
                return im.convert("RGB")
        return frame,log

    def test_soft(self):
        views={
            "bracket":"-171 33 5.81 -167 33 5.81 52",
            "portraits":"-148 32 -15 -149 32.4 -10 55",
            "cross":"-148 32 -14 -148 31 -10 68"}
        off,_=self.route("Grandstaircase_hub",views,0)
        for quality in (3,2,1):
            on,_=self.route("Grandstaircase_hub",views,quality)
            self.check_edges(off,on,quality)

    def check_edges(self,off,on,quality):
        for label,box in [("bracket",(278,115,380,177)),("portraits",(300,103,389,235)),("cross",(370,345,555,427))]:
            with self.subTest(label=label,quality=quality):
                a=off(label).crop(box).convert("L")
                b=on(label).crop(box).convert("L")
                delta=ImageChops.subtract(a,b)
                delta.save(self.batch/(f"{label}-{quality}-delta.png"))
                w,h=delta.size
                edge=ImageChops.difference(delta.crop((0,0,w,h-2)),delta.crop((0,2,w,h)))
                jumps=sorted(edge.get_flattened_data())
                print(label,quality,ImageStat.Stat(delta).mean,delta.getextrema(),jumps[int(len(jumps)*.995)])
                limit=(14 if label=="bracket" else 8) if quality==3 else (19 if label=="bracket" else 10)
                self.assertLess(jumps[int(len(jumps)*.995)],limit)
                self.assertGreater(delta.getextrema()[1],10)

if __name__=="__main__":
    unittest.main()
