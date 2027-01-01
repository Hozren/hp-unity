"""The direct light mask belongs to the receiver, independently of the camera."""
import json
import subprocess
import sys
import unittest
from PIL import Image, ImageStat
import test_light as suite


class Receivers(unittest.TestCase):
    def test_static_visibility(self):
        suite.Trial.setUpClass()
        batch=suite.Trial.batch
        name=batch.name+"-receivers"
        folder=batch/name
        route=batch/"receivers.input"
        slot=batch/"receivers.json"
        slot.write_text(json.dumps(dict(mapPath="Entryhall_hub.unr",state="GState020",currentState="GState020",health=100)))
        commands=["waitr 1","debug","waitr .2","debuglight","debug","waitr .4","hallcheck 1"]
        for i in range(11):
            commands += [f"hallview {-28+i*.75} -5.15 3.35 -16.96 -4.6 3.22 60","waitr .09",f"shot arch{i}"]
            commands += [f"hallview {-44+i} 1 -18 -39 6 -9 66","waitr .09",f"shot windows{i}"]
            commands += [f"hallview {-33+i*.6} 1.2 -48 -30 -.61 -65.8 55","waitr .09",f"shot hall{i}"]
        commands += ["hallcheck 0"]
        for i in range(11):
            commands += [f"hallview {-33+i*.6} 1.2 -48 -30 -.61 -65.8 55","waitr .1",f"shot color{i}"]
        route.write_text("\n".join(commands+["hallcheck 0","waitr .4","stop"])+"\n")
        with (batch/"receivers.txt").open("w") as report:
            subprocess.run([sys.executable,"tools/run_route.py",name,str(slot),
                            "--flag=--config-dir", "--flag="+str(slot.parent/name/"config"),"--input",str(route),
                            "--output",str(batch),"--require-build",suite.Trial.stamp,
                            "--width","1280","--height","720","--timeout","120"],
                           cwd=suite.ROOT,timeout=150,check=True,stdout=report,stderr=subprocess.STDOUT)
            log=(folder/"player.log").read_text(encoding="utf-8-sig")
            self.assertIn("Trial lighting 1 enabled=True",log)
            self.assertIn("DRV CMD stop ",log)
            self.assertNotRegex(log,r"Exception:|Shader error|DRV BLOCK|Assertion failed")
            for scene in ("arch","windows","hall"):
                values=[]
                for i in range(11):
                    with Image.open(folder/f"{scene}{i}.png") as im:
                        values.append(round(ImageStat.Stat(im.convert("RGB").crop((636,356,644,364))).mean[0],2))
                print(scene,values,file=report)
                print(scene,values)
                with self.subTest(scene=scene):
                    self.assertGreater(min(values),20)
                    self.assertLess(max(values)-min(values),25)
            levels=[]
            for i in range(11):
                with Image.open(folder/f"color{i}.png") as im:
                    levels.append(round(ImageStat.Stat(im.convert("L").crop((632,352,648,368))).mean[0],2))
            print("hall luminance",levels,file=report)
            print("hall luminance",levels)
            self.assertGreater(min(levels),10)
            self.assertLess(max(abs(a-b) for a,b in zip(levels,levels[1:])),8)


if __name__=="__main__":
    unittest.main()
