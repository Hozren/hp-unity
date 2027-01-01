"""Entryhall window shafts must be an occluded light pass, switchable with F1."""
import subprocess
import json
import sys
import unittest
from PIL import Image, ImageChops, ImageStat
import test_light as suite

VIEWS={
    "side":"-35 5 -17 -42.7 7 -19 62",
    "stairs":"-39 1 -18 -42.7 7 -26 66",
    "cross":"-47 2 -13 -42 6 -21 64",
    "east":"-33 4 -18 -27 7 -25 66",
    "north":"-75 3 13 -79 6 7 66",
    "northEast":"-69 3 13 -64 6 7 66",
    "corner":"-75 3 -43 -81 6 -48 66",
    "south":"-68 3 -43 -64 6 -50 66",
    "southNear":"-66 4 -46 -64 6 -50 66",
    "cornerNear":"-77 4 -46 -81 6 -48 66",
    "lower":"4 -11 -104 11 -8 -108 66",
    "lowerFar":"4 -11 -130 11 -8 -134 66",
    "wall":"-28 -5.15 3.35 -16.96 -4.6 3.22 60",
}


class Shafts(unittest.TestCase):
    def test_volume(self):
        suite.Trial.setUpClass()
        batch=suite.Trial.batch
        name=batch.name+"-shafts"
        folder=batch/name
        slot=batch/"shaft.json"
        slot.write_text(json.dumps(dict(mapPath="Entryhall_hub.unr",state="GState020",currentState="GState020",health=100)))
        route=batch/"shafts.input"
        toggle=["debug","waitr .2","debuglight","debug","waitr .3"]
        commands=["waitr 1","hallview "+VIEWS["side"],"waitr .2","shot classic"]+toggle
        for view,cam in VIEWS.items():
            commands+=["hallview "+cam]
            if view=="side":
                commands+=["hallcheck 5","waitr .1","shot sideAtlas"]
            for mode,suffix in [(0,"On"),(3,"Mask"),(4,"Off")]:
                commands += [f"hallcheck {mode}","waitr .15","shot "+view+suffix]
        commands+=["hallcheck 0","hallview "+VIEWS["side"]]+toggle+["shot restored","waitr .4","stop"]
        route.write_text("\n".join(commands)+"\n")
        with (batch/"shafts.txt").open("w") as report:
            subprocess.run([sys.executable,"tools/run_route.py",name,str(slot),
                            "--flag=--config-dir", "--flag="+str(slot.parent/name/"config"),"--input",str(route),
                            "--output",str(batch),"--require-build",suite.Trial.stamp,"--width","1280",
                            "--height","720","--timeout","120"],cwd=suite.ROOT,timeout=150,
                           check=True,stdout=report,stderr=subprocess.STDOUT)
            log=(folder/"player.log").read_text(encoding="utf-8-sig")
            self.assertTrue("DRV CMD stop " in log)
            self.assertNotRegex(log,r"Exception:|Shader error|DRV BLOCK|Assertion failed")
            def frame(label):
                with Image.open(folder/(label+".png")) as im:
                    return im.convert("L").crop((70,110,1210,510))
            for view in VIEWS:
                mask=frame(view+"Mask")
                gain=ImageChops.subtract(frame(view+"On"),frame(view+"Off"))
                lit=sum(mask.histogram()[10:])
                print(view,lit,ImageStat.Stat(gain).mean[0],file=report)
                print(view,lit,ImageStat.Stat(gain).mean[0])
                with self.subTest(view=view):
                    if view=="wall":
                        self.assertEqual(lit,0)
                    else:
                        self.assertGreater(lit,500)
                        self.assertGreater(ImageStat.Stat(gain).mean[0],.15)
                        self.assertLess(ImageStat.Stat(gain).mean[0],30)
                    if view=="lower":
                        # Foreground masonry on the left must cut off the beam.
                        self.assertLess(mask.crop((0,0,380,350)).getextrema()[1],10)
            self.assertLess(ImageStat.Stat(ImageChops.difference(frame("classic"),frame("restored"))).mean[0],3)
            self.assertTrue("HALL shafts active=8" in log)
            self.assertTrue("HALL shafts restored=8" in log)


if __name__=="__main__":
    unittest.main()
