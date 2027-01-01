"""World-space colour transfer in the Windows player."""
import json
import subprocess
import sys
import unittest
from PIL import Image, ImageChops, ImageStat
import test_light as suite

VIEWS = {
    "stairs": "-39 1 -18 -42.7 7 -26 66",
    "landing": "-37 4 -20 -42 0 -15 68",
    "lower": "4 -11 -104 11 -8 -108 66",
    "secret": "-40 -7.15 3.25 -50 -10.2 3.25 46",
    "lamp": "-42 2.7 -16 -46.13 2.7 -14.04 40",
    "fire": "-22 -4.6 -14 -17.34 -5.4 -10.97 46",
    "logs": "-14 -6.2 51 -8 -7 51 52",
}


class Bounce(unittest.TestCase):
    def test_transport(self):
        suite.Trial.setUpClass()
        batch = suite.Trial.batch
        results = {}
        for lit in (True, False):
            name = batch.name + ("-warm" if lit else "-cold")
            folder = batch/name
            slot = batch/(name+".json")
            names = [f"CandlesFloorSingleCandle{i}" for i in range(30,34)]
            names += ["LampEntrance0","FireHP2_bigtorch0"] + [f"WoodFireplaceLogs{i}" for i in range(3)]
            data = dict(names=names, lit=[lit]*len(names))
            world = dict(position=dict(x=-41.15,y=-7.07,z=4.87),rotation=dict(w=1),
                         entries=[dict(path=":Hp2.Spells.LumosLightFixtures#0",data=json.dumps(data))])
            slot.write_text(json.dumps(dict(mapPath="Entryhall_hub.unr",state="GState020",
                                            currentState="GState020",health=100,world=world)))
            commands=["waitr 1","debug","waitr .2","debuglight","debug","waitr .5"]
            for view,cam in VIEWS.items():
                commands+=["hallview "+cam]
                modes=[(6,"Diffuse")]
                if lit:
                    modes += [(0,"On"),(7,"Off"),(8,"Second"),(9,"Spec"),(10,"Shade")]
                if lit and view=="lower":
                    modes += [(3,"Direct")]
                if lit and view=="logs":
                    modes += [(11,"Neutral")]
                for mode,suffix in modes:
                    commands += [f"hallcheck {mode}","waitr .14","shot "+view+suffix]
            if lit:
                commands+=["hallview "+VIEWS["stairs"],"hallcheck 6","waitr .2","shot return",
                           "hallcheck 10","waitr .2","shot noSun"]
            route=batch/(name+".input")
            route.write_text("\n".join(commands+["hallcheck 0","waitr .3","stop"])+"\n")
            with (batch/(name+".txt")).open("w") as report:
                subprocess.run([sys.executable,"tools/run_route.py",name,str(slot),
                                "--flag=--config-dir", "--flag="+str(slot.parent/name/"config"),"--input",str(route),
                                "--output",str(batch),"--require-build",suite.Trial.stamp,"--width","1280",
                                "--height","720","--timeout","120"],cwd=suite.ROOT,timeout=150,check=True,
                               stdout=report,stderr=subprocess.STDOUT)
                log=(folder/"player.log").read_text(encoding="utf-8-sig")
                self.assertTrue("DRV CMD stop " in log)
                self.assertTrue("HALL transport surfaces=" in log)
                self.assertFalse(any(x in log for x in ("Exception:","Shader error","DRV BLOCK","Assertion failed","Kernel at index")))
                def frame(label):
                    with Image.open(folder/(label+".png")) as im:
                        return im.convert("RGB").crop((70,110,1210,530))
                def mean(im):
                    return ImageStat.Stat(im.convert("L")).mean[0]
                for view in VIEWS:
                    rgb=ImageStat.Stat(frame(view+"Diffuse")).mean
                    results[view,lit]=rgb
                    stats=[view,*[round(x,3) for x in rgb]]
                    if lit:
                        gain=mean(ImageChops.subtract(frame(view+"On"),frame(view+"Off")))
                        secondary=mean(frame(view+"Second"))
                        spec=mean(frame(view+"Spec"))
                        stats += [round(x,3) for x in (gain,secondary,spec,mean(ImageChops.subtract(frame(view+"Diffuse"),frame(view+"Shade"))))]
                        with self.subTest(view=view):
                            self.assertGreater(gain,.3)
                            self.assertGreater(secondary,.2)
                        if view=="stairs":
                            repeat=mean(ImageChops.difference(frame("stairsDiffuse"),frame("return")))
                            sun=mean(ImageChops.subtract(frame("return"),frame("noSun")))
                            stats += [repeat,sun]
                            with self.subTest(source="sun"):
                                self.assertLess(repeat,1)
                                self.assertGreater(sun,.05)
                        if view=="lower":
                            direct=frame("lowerDirect").convert("L")
                            spill=ImageChops.subtract(frame("lowerDiffuse"),frame("lowerShade")).convert("L")
                            shadow=direct.point(lambda v: 255 if v==0 else 0)
                            reached=sum(spill.histogram(mask=shadow)[2:])
                            stats.append(reached)
                            with self.subTest(source="shadow"):
                                self.assertGreater(reached,300)
                        if view=="logs":
                            neutral=ImageStat.Stat(frame("logsNeutral")).mean
                            stats += [neutral]
                            with self.subTest(source="albedo"):
                                self.assertGreater(rgb[0]-rgb[2],neutral[0]-neutral[2]+1)
                        if view=="lamp":
                            with self.subTest(source="metal"): self.assertGreater(spec,.01)
                    print(*stats,file=report)
                    print(lit,*stats)
        for view in ("secret","lamp","fire","logs"):
            with self.subTest(source=view):
                delta=[a-b for a,b in zip(results[view,True],results[view,False])]
                self.assertGreater(delta[0],.5)
                self.assertGreater(delta[0],delta[2]+.25)


if __name__=="__main__":
    unittest.main()
