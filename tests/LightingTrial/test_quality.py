"""Exercise image quality controls and hanging braziers in the Windows player."""
import json
import subprocess
import sys
import unittest
from PIL import Image, ImageChops, ImageStat
import test_light as suite


class LightingQuality(unittest.TestCase):
    def test_quality(self):
        self.check_quality(False)

    def test_grand(self):
        self.check_quality(True)

    def check_quality(self,grand):
        suite.Trial.setUpClass()
        batch=suite.Trial.batch
        names=["hanginglampGS"+str(i) for i in (0,2,3,4,5,6,7,8)]
        if grand:
            names=[f"LampEntrance{i}" for i in range(10)]
        def run(label,lit,commands):
            name=batch.name+"-"+label
            folder=batch/name
            config=batch/("shadowControl" if label=="shadowControl" else "settings" if lit else "cold")
            config.mkdir(exist_ok=True)
            ini=config/"Game.ini"
            if not ini.exists():
                ini.write_text("[WinDrv.WindowsClient]\nEnhancedLighting=True\n")
            slot=batch/(label+".json")
            world=dict(position=dict(x=-19,y=-7,z=-13),rotation=dict(w=1),entries=[
                dict(path=":Hp2.Spells.LumosLightFixtures#0",data=json.dumps(dict(names=names,lit=[lit]*len(names))))])
            scene,state=("Grandstaircase_hub.unr","GState020") if grand else ("Entryhall_hub.unr","GState000")
            if grand:
                world["position"]=dict(x=-121.09,y=17.88,z=-9.6)
            slot.write_text(json.dumps(dict(mapPath=scene,state=state,currentState=state,health=100,world=world)))
            route=batch/(label+".input")
            route.write_text("\n".join(["waitr 1",*commands,"waitr .35","stop"])+"\n")
            with (batch/(label+".txt")).open("w") as report:
                subprocess.run([sys.executable,"tools/run_route.py",name,str(slot),"--input",str(route),
                                "--flag=--config-dir","--flag="+str(config),"--output",str(batch),
                                "--require-build",suite.Trial.stamp,"--width","1280","--height","720","--timeout","150"],
                               cwd=suite.ROOT,timeout=180,check=True,stdout=report,stderr=subprocess.STDOUT)
            log=(folder/"player.log").read_text(encoding="utf-8-sig")
            self.assertIn("DRV CMD stop ",log)
            self.assertNotRegex(log,r"Exception:|Shader error|DRV BLOCK|Assertion failed")
            return folder,log

        def view(name,cam):
            return ["hallview "+cam,"waitr .4","shot "+name]
        hall=view("bowl","-26 -5 47 -33 -4.5 47 57")+view("tables","-24 -3 50 -32 -7 47 60")
        if grand:
            hall=view("upper","-138 40 -17 -134 44 -11 65")+view("lower","-139 16 -17 -131 18 -17 65")
        def menu(n):
            keys=["Return","Tab shift","Tab shift","Return"]
            for i in range(4):
                if i: keys+=["Tab"]
                keys+=["LeftArrow"]
            commands=["pause","waitr .3","settings sound","waitr .3"]
            for key in keys: commands+=["frontkey "+key,"waitr .16"]
            return commands+["shot menu"+str(n),"pause","waitr .45"]
        def scene(n):
            if grand:
                return view("steps"+str(n),"-138 40 -17 -134 44 -11 65")+view("light"+str(n),"-139 16 -17 -131 18 -17 65")
            return view("steps"+str(n),"-39 1 -18 -42.7 7 -26 66")+view("light"+str(n),"-24 -1 -13 -17.7 -6.15 -13 62")
        commands=hall+scene(3)
        if grand:
            commands+=["hallcheck 6","waitr .35","shot bounce","hallcheck 0","waitr .3"]
        for n in (2,1,0): commands+=menu(n)+scene(n)
        hot,log=run("quality",True,commands)
        cold,coldLog=run("unlit",False,hall)
        if grand:
            control=batch/"shadowControl"
            control.mkdir()
            (control/"Game.ini").write_text("[WinDrv.WindowsClient]\nEnhancedLighting=True\nShadowQuality=0\n")
            no_shadow,control_log=run("shadowControl",True,scene(3))
            self.assertIn("HALL quality shadows=0 bounce=3 shafts=3 reflections=3",control_log)
        def frame(folder,name):
            with Image.open(folder/(name+".png")) as im:
                return im.convert("L").crop((100,80,1180,660))
        with (batch/"quality-results.txt").open("w") as report:
            if grand:
                bounce=ImageStat.Stat(frame(hot,"bounce")).mean[0]
                print("bounce",bounce,file=report)
                self.assertGreater(bounce,.2)
                for key in ("steps3","light3"):
                    shade=ImageChops.subtract(frame(no_shadow,key),frame(hot,key))
                    pixels=sum(shade.histogram()[8:])
                    print("shadows",key,pixels,file=report)
                    with self.subTest(shadows=key):
                        self.assertGreater(pixels,1000)
            for name in (("upper","lower") if grand else ("bowl","tables")):
                diff=ImageChops.subtract(frame(hot,name),frame(cold,name))
                count=sum(diff.histogram()[12:])
                print(name,count,file=report)
                with self.subTest(name=name): self.assertGreater(count,10000)
            for name in names:
                self.assertIn("LUMOSFIX TOGGLE name="+name+" lit=0",coldLog)
            ini=(batch/"settings"/"Game.ini").read_bytes()
            for key in ("ShadowQuality","BounceQuality","ShaftQuality","ReflectionQuality"):
                self.assertIn((key+"=0").encode(),ini)
            for n in (3,2,1,0):
                self.assertIn(f"HALL quality shadows={n} bounce={n} shafts={n} reflections={n}",log)
                if n==0: continue
                self.assertIn(f"HALL quality shadows={n-1} bounce={n} shafts={n} reflections={n}",log)
                self.assertIn(f"HALL quality shadows={n-1} bounce={n-1} shafts={n} reflections={n}",log)
                self.assertIn(f"HALL quality shadows={n-1} bounce={n-1} shafts={n-1} reflections={n}",log)
                if n<3:
                    for y in (299,373,448,522):
                        with Image.open(hot/f"menu{n}.png") as first, Image.open(hot/f"menu{n-1}.png") as second:
                            area=(603,y-14,799,y+14)
                            delta=ImageChops.difference(first.convert("L").crop(area),second.convert("L").crop(area))
                            self.assertGreater(sum(delta.histogram()[15:]),150)
                for key in ("steps","light"):
                    diff=ImageChops.difference(frame(hot,key+str(n)),frame(hot,key+str(n-1)))
                    print(key,n,ImageStat.Stat(diff).mean[0],file=report)
                    self.assertGreater(sum(diff.histogram()[2:]),500)
            restored,log=run("restored",True,scene(0))
            self.assertIn("HALL quality shadows=0 bounce=0 shafts=0 reflections=0",log)
            for key in ("steps0","light0"):
                self.assertLess(ImageStat.Stat(ImageChops.difference(frame(hot,key),frame(restored,key))).mean[0],4)


if __name__=="__main__":
    unittest.main()
