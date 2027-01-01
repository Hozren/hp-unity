"""Check the staircase lamps, pedestal fires and armour under changing view angles."""
import json
import re
import subprocess
import sys
import unittest
from PIL import Image, ImageStat
import test_light as suite

MAPS = {"Entryhall_hub":4, "Grandstaircase_hub":10, "Adv4Greenhouse":2, "PrivetDr":10}
CLOSE = {
    "Adv4Greenhouse": "6.39 .05 -8.63 6.39 .05 -5.63 42",
    "PrivetDr": "-18.25 5.04 20.63 -18.25 5.04 25.13 42",
    "Grandstaircase_hub": "-132.69 45.26 -12.61 -132.69 45.26 -11.18 42",
}
VIEWS = {
    "stairs": "-26 -4.8 -17.9 -43 1 -17.9 55",
    "lamp": "-42 2.7 -16 -46.13 2.7 -14.04 40",
    "fire": "-22 -4.6 -14 -17.34 -5.4 -10.97 46",
    "hallfire": "-45 1 -44 -47.94 1 -49.34 48",
    "arch": "-39 1 -18 -39 6 -9 66",
    "crest": "-39 1 -18 -27 6 -18 60",
}
for i in range(7):
    VIEWS[f"knight{i}"] = f"-46.9 1 {-25.47+.7*i} -50.5 .8 -23.37 50"


for i in range(5):
    VIEWS[f"turn{i}"] = f"-48 1 -31.8 -50.5 {1+(i-2)*1.45} -23.37 60"


class Props(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        suite.Trial.setUpClass()
        cls.batch = suite.Trial.batch

    def check_map(self, scene):
        name = self.batch.name+"-"+scene
        folder = self.batch / name
        route = self.batch / (scene+".input")
        slot = self.batch / (scene+".json")
        slot.write_text(json.dumps(dict(mapPath=scene+".unr",state="GState020",currentState="GState020",health=100)))
        commands = ["waitr 1"]
        if scene=="Entryhall_hub":
            commands += ["debug","waitr .2","debuglight","debug","waitr .4"]
            for label,view in VIEWS.items():
                commands += ["hallview "+view,"waitr .15","shot "+label]
        else:
            commands += ["cam "+CLOSE[scene],"waitr .3","shot lamp"]
        route.write_text("\n".join(commands+["waitr .4","stop"])+"\n")
        with (self.batch / (scene+".txt")).open("w") as report:
            subprocess.run([sys.executable,"tools/run_route.py",name,str(slot),
                            "--flag=--config-dir", "--flag="+str(slot.parent/name/"config"),"--input",str(route),
                            "--output",str(self.batch),"--require-build",suite.Trial.stamp,
                            "--width","1280","--height","720","--timeout","120"],
                           cwd=suite.ROOT,timeout=150,check=True,stdout=report,stderr=subprocess.STDOUT)
            log = (folder/"player.log").read_text(encoding="utf-8-sig")
            self.assertIn("DRV CMD stop ", log)
            self.assertNotRegex(log,r"Exception:|Shader error|DRV BLOCK|Assertion failed")
            if scene=="Entryhall_hub":
                self.assertIn("Trial lighting 1 enabled=True",log)
                def mean(label,box):
                    with Image.open(folder/(label+".png")) as im:
                        return ImageStat.Stat(im.convert("RGB").crop(box)).mean
                # Follow the chest in screen space while pitching at a fixed position.
                turn=[]
                for i in range(5):
                    y=round(360+624*(i-2)*1.45/8.79)
                    turn.append(mean(f"turn{i}",(627,y-17,653,y+17))[2])
                print("turn",turn,"fire core",mean("fire",(605,180,672,248)),
                      "stairs",mean("stairs",(400,400,880,530)),file=report)
                self.assertLess(max(turn)-min(turn),10)
                r,g,b=mean("fire",(605,180,672,248))
                self.assertGreater(r,190)
                self.assertGreater(g,.48*r)
                self.assertGreater(g-b,45)
                self.assertGreater(mean("stairs",(400,400,880,530))[0],42)
                # Sample masonry away from the emissive glass and flame.
                for label,box,minimum,maximum in [
                    ("stairs",(400,400,880,530),75,125),
                    ("stairs",(520,492,760,565),34,85),
                    ("fire",(800,220,875,345),178,230),
                    ("fire",(955,360,1080,480),106,175),
                    ("fire",(330,593,425,620),33,95)]:
                    sample=mean(label,box)
                    print("spill",label,box,sample,file=report)
                    with self.subTest(surface=box):
                        self.assertGreater(sample[0],minimum)
                        self.assertLess(sample[0],maximum)
                        self.assertGreater(sample[0],sample[2]+7)
                samples=[mean(f"knight{i}",(590,280,690,390)) for i in range(7)]
                print(samples,file=report)
                blue=[rgb[2] for rgb in samples]
                self.assertLess(max(blue)-min(blue),15)
                for label,shadow,wall in [
                    ("knight0",(501,250,528,352),(447,250,480,352)),
                    ("knight6",(812,250,835,352),(865,250,895,352))]:
                    contrast=mean(label,wall)[0]-mean(label,shadow)[0]
                    print(label,"shadow contrast",contrast,file=report)
                    self.assertGreater(contrast,10)
                for label,stone,wall in [
                    ("arch",(595,130,611,180),(632,130,648,180)),
                    ("crest",(557,325,573,341),(531,325,547,341))]:
                    delta=mean(label,stone)[0]-mean(label,wall)[0]
                    print(label,"stone delta",delta,file=report)
                    self.assertLess(abs(delta),35)
                self.assertGreater(mean("arch",(412,210,481,291))[2],70)
                self.assertEqual(log.count("SCENE FIRE "),4)
                for area in [(800,220,875,345),(544,314,680,380)]:
                    r,g,b=mean("fire",area)
                    print("fire",area,r,g,b,file=report)
                    # Amber light raises green along with red on the stone.
                    self.assertGreater(r-b,35)
                    self.assertGreater(g-b,12)
                    self.assertGreater(r-g,12)
            with Image.open(folder/"lamp.png") as im:
                box=(614,152,733,225) if scene=="Entryhall_hub" else (570,325,710,395)
                glass=ImageStat.Stat(im.convert("RGB").crop(box))
                r,g,b=glass.mean
                print(scene,"glass",r,g,b,file=report)
                if scene=="Entryhall_hub":
                    self.assertGreater(g,185)
                    self.assertLess(g,214)
                    self.assertGreater(glass.stddev[1],5)
                self.assertGreater(r,145)
                self.assertGreater(r-b,55)
            lamps=set(re.findall(r"SCENE LAMP (LampEntrance\d+)",log))
            self.assertEqual(len(lamps),MAPS[scene])
            self.assertEqual(lamps,set(re.findall(r"LUMOSFIX SOURCE (LampEntrance\d+)",log)))
            if scene=="Entryhall_hub":
                self.assertEqual(len(set(re.findall(r"LUMOSFIX SOURCE (FireHP2_bigtorch\d+)",log))),4)

    def test_inventory(self):
        sys.path.insert(0,str(suite.ROOT/"Verification/EnhancedTextureAnalysis"))
        from utx_texture_info import Package
        found = {}
        with (self.batch/"inventory.txt").open("w") as report:
            for path in sorted((suite.ROOT/"GameData/Maps").glob("*.unr")):
                pkg = Package(path)
                actors = [e["name"] for e in pkg.exports if pkg.class_name(e).lower()=="lampentrance"]
                print(path.name,len(actors),*actors,file=report)
                if actors:
                    found[path.stem]=len(actors)
        self.assertEqual(found,MAPS)

    def test_entry(self):
        self.check_map("Entryhall_hub")

    def test_other_maps(self):
        for name in list(MAPS)[1:]:
            with self.subTest(scene=name):
                self.check_map(name)


if __name__=="__main__":
    unittest.main()
