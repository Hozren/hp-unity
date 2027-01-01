"""Walk across the old shadow cutoff, then compare lit and extinguished logs."""
import json
import subprocess
import sys
import unittest
from PIL import Image, ImageStat
import test_light as suite


class Gallery(unittest.TestCase):
    def test_hearth_and_walk(self):
        suite.Trial.setUpClass()
        batch = suite.Trial.batch
        results = []
        for lit in (True,False):
            name = batch.name + ("-burning" if lit else "-cold")
            folder = batch/name
            slot = batch/(name+".json")
            data = dict(names=[f"WoodFireplaceLogs{i}" for i in range(3)],lit=[lit]*3)
            data["names"] += ["LampEntrance0","FireHP2_bigtorch0"]
            data["lit"] += [lit,lit]
            world = dict(position=dict(x=-27.97,y=-5.83,z=5.63),rotation=dict(w=1),
                         entries=[dict(path=":Hp2.Spells.LumosLightFixtures#0",data=json.dumps(data))])
            slot.write_text(json.dumps(dict(mapPath="Entryhall_hub.unr",state="GState020",
                                            currentState="GState020",health=100,world=world)))
            commands=["waitr 1","debug","waitr .2","debuglight","debug","waitr .6"]
            commands += ["hallview -41.35 10.5 53 -41.35 9.7 47.56 52","waitr .3","shot common"]
            for i,x in enumerate((-14,)):
                commands += [f"hallview {x} -6.2 51 -8 -7 51 52","waitr .25",f"shot hearth{i}"]
            commands += ["hallview -42 2.7 -16 -46.13 2.7 -14.04 40","waitr .2","shot lamp",
                         "hallview -22 -4.6 -14 -17.34 -5.4 -10.97 46","waitr .2","shot column"]
            if lit:
                for i in range(13):
                    z=-.6-i*.4
                    commands += [f"hallview -48 1 {z} -50.49 .78 -12.57 58","waitr .12",f"shot walk{i:02}"]
            route=batch/(name+".input")
            route.write_text("\n".join(commands+["waitr .3","stop"])+"\n")
            with (batch/(name+".txt")).open("w") as report:
                subprocess.run([sys.executable,"tools/run_route.py",name,str(slot),
                                "--flag=--config-dir", "--flag="+str(slot.parent/name/"config"),"--input",str(route),
                                "--output",str(batch),"--require-build",suite.Trial.stamp,
                                "--width","1280","--height","720","--timeout","120"],
                               cwd=suite.ROOT,timeout=150,check=True,stdout=report,stderr=subprocess.STDOUT)
                log=(folder/"player.log").read_text(encoding="utf-8-sig")
                self.assertIn("Trial lighting 1 enabled=True",log)
                self.assertIn("DRV CMD stop ",log)
                self.assertNotRegex(log,r"Exception:|Shader error|DRV BLOCK|Assertion failed")
                def mean(label,box):
                    with Image.open(folder/(label+".png")) as im:
                        return ImageStat.Stat(im.convert("RGB").crop(box)).mean
                core=mean("common",(640,319,674,388))
                print("common",core,file=report)
                self.assertGreater(core[1],100)
                self.assertGreater(core[0],core[2]+60)
                if lit:
                    levels=[round(mean(f"walk{i:02}",(629,341,651,366))[2],2) for i in range(13)]
                    print("armour",levels,file=report)
                else:
                    for actor in data["names"]:
                        self.assertIn("LUMOSFIX TOGGLE name="+actor+" lit=0",log)
                values=[mean("hearth0",b) for b in ((590,300,690,370),(540,440,740,490))]
                values += [mean("lamp",(614,152,733,225)),mean("column",(800,220,875,345)),
                           mean("column",(605,180,672,248))]
                print("hearth",values,file=report)
                results.append(values)
        self.assertLess(max(abs(a-b) for a,b in zip(levels,levels[1:])),6)
        for index,delta in [(2,80),(3,45),(4,95)]:
            self.assertGreater(results[0][index][0]-results[1][index][0],delta)
        self.assertGreater(results[0][0][1],90)
        self.assertGreater(results[0][1][0]-results[1][1][0],25)


if __name__=="__main__":
    unittest.main()
