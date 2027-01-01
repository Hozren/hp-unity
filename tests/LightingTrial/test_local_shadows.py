"""Exercise local shadows, video settings and persistence without F1."""
import json
import subprocess
import sys
import unittest
from PIL import Image, ImageChops, ImageStat
import test_light as suite


class Shadows(unittest.TestCase):
    def test_local(self):
        suite.Trial.setUpClass()
        batch=suite.Trial.batch
        config=batch/"config"
        config.mkdir()
        slot=batch/"shadow.json"
        names = [f"CandlesFloorSingleCandle{i}" for i in range(30,34)]+[f"WoodFireplaceLogs{i}" for i in range(3)]
        data = json.dumps(dict(names=names,lit=[True]*len(names)))
        world = dict(position=dict(x=-19,y=-6.6,z=-13), rotation=dict(w=1),
                     entries=[dict(path=":Hp2.Spells.LumosLightFixtures#0",data=data)])
        slot.write_text(json.dumps(dict(mapPath="Entryhall_hub.unr",state="GState000",
                                       currentState="GState000",health=100,world=world)))
        start=["waitr 1","tp -19 -6.6 -13","waitr .45",
               "hallview -24 -1 -13 -17.7 -6.15 -13 62","waitr .35"]
        frames=["shot near","tp -22 -6.6 -16","waitr .45","shot away",
                "tp -19 -6.6 -13","waitr .45","shot returned",
                "tp -34 -4 -18","waitr .45","hallview -38 1 -18 -30 -6 -18 63",
                "waitr .35","shot stairs","tp -28 -6.5 -18","waitr .45","shot clear"]
        frames += ["tp -9.25 -6.5 51","waitr .6","hallview -14 -3 51 -10 -7.5 51 66",
                   "waitr .4","shot hearth","tp -17 -6.7 52","waitr .6","shot logs",
                   "tp -48 -12.5 3.25","waitr .8","hallview -45 -7.5 3.25 -48 -13 3.25 60",
                   "waitr .4","shot candles","tp -40 -7 4","waitr .6","shot chest"]
        def menu(keys):
            result=["pause","waitr .25","settings sound","waitr .3"]
            for key in ["Return",*keys]:
                result+=["frontkey "+key,"waitr .18"]
            return result+["shot video","pause","waitr .35"]
        def run(label,commands):
            name=batch.name+"-"+label
            route=batch/(label+".input")
            route.write_text("\n".join(commands+["waitr .3","stop"])+"\n")
            with (batch/(label+".txt")).open("w") as report:
                subprocess.run([sys.executable,"tools/run_route.py",name,str(slot),"--input",str(route),
                                "--output",str(batch),"--require-build",suite.Trial.stamp,"--width","1280",
                                "--height","720","--flag=--config-dir","--flag="+str(config),"--timeout","120"],
                               cwd=suite.ROOT,timeout=150,check=True,stdout=report,stderr=subprocess.STDOUT)
            folder=batch/name
            log=(folder/"player.log").read_text(encoding="utf-8-sig")
            self.assertTrue("DRV CMD stop " in log)
            self.assertFalse(any(err in log for err in ("Exception:","Shader error","DRV BLOCK","Assertion failed","Invalid pass")))
            return folder
        # Backwards from display mode: Back, Water, Lighting quality, Enhanced lighting.
        quality=["Tab shift"]*3
        on=run("shadowOn",start+menu(quality+["Tab shift","Return"])+frames)
        self.assertTrue((config/"Game.ini").exists(),"Lighting was not saved in the video menu")
        self.assertIn(b"EnhancedLighting=True",(config/"Game.ini").read_bytes())
        off=run("shadowOff",start+["shot restored"]+menu(quality+["Return"]+["LeftArrow"]*3)+frames)
        self.assertIn(b"LocalShadows=False",(config/"Game.ini").read_bytes())
        reload=run("reload",start+["shot restored"])
        def image(folder,key):
            with Image.open(folder/(key+".png")) as im:
                return im.convert("L")
        def mean(im):
            return ImageStat.Stat(im).mean[0]
        with (batch/"shadows.txt").open("w") as report:
            for key,empty in (("hearth","logs"),("candles","chest")):
                shade=ImageChops.subtract(image(off,key),image(on,key))
                base=ImageChops.subtract(image(off,empty),image(on,empty))
                motion=ImageChops.subtract(shade,base)
                counts=[sum(im.histogram()[10:]) for im in (base,motion)]
                # Exclude the avatar, particle sprites and the chest lid.
                floor=(485,375,795,386) if key=="hearth" else (405,430,870,570)
                cast=sum(motion.crop(floor).histogram()[10:])
                print(key,counts,"floor",cast,file=report)
                with self.subTest(view=key):
                    self.assertGreater(counts[0],500)
                    self.assertGreater(counts[1],300)
                    self.assertGreater(cast,300)
            for original,restored in ((on,off),(off,reload)):
                err=mean(ImageChops.difference(image(original,"near"),image(restored,"restored")))
                print("reload",err,file=report)
                self.assertLess(err,4)
            for near,away in (("near","away"),("returned","away"),("stairs","clear")):
                shadow=ImageChops.subtract(image(off,near),image(on,near))
                static=ImageChops.subtract(image(off,away),image(on,away))
                moving=ImageChops.subtract(shadow,static)
                # Only count the cast silhouette on the floor, beyond the character.
                regions=[(700,540,865,685)] if near!="stairs" else [(430,615,590,717),(690,615,850,717)]
                for region in regions:
                    pixels=sum(moving.crop(region).histogram()[15:])
                    print("cast",region,pixels,file=report)
                    with self.subTest(cast=region):
                        self.assertGreater(pixels,300)
                stats=[sum(im.histogram()[15:]) for im in (shadow,static,moving)]
                print(near,stats,file=report)
                print(near,stats)
                with self.subTest(view=near):
                    self.assertGreater(stats[0],1000)
                    self.assertGreater(stats[1],500)
                    self.assertGreater(stats[2],300)


if __name__=="__main__":
    unittest.main()
