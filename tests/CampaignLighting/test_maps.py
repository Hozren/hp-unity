"""Render every non-service package using the Windows campaign player."""
from concurrent.futures import ThreadPoolExecutor
import json
import os
import re
import subprocess
import sys
import unittest
from pathlib import Path
from PIL import Image, ImageStat
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"LightingTrial"))
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'Performance'))
import test_light as suite
from test_grand_details import Package, location

SKY={"BeanRewardRoom","Grounds_hub","Grounds_Night","Adv1Willow","Quidditch","Quidditch_Intro","Adv4Greenhouse","Adv8Forest","Adv9Aragog","Ch3Diffindo","PrivetDr","FlyingFordCutScene"}
SERVICE={"Entry","startup","Credits"}

class CampaignLighting(unittest.TestCase):
    maxDiff=300
    def test_maps(self):
        suite.Trial.setUpClass()
        batch=suite.Trial.batch
        maps=sorted(p.stem for p in (suite.ROOT/"GameData/Maps").glob("*.unr") if p.stem not in SERVICE)
        self.assertGreaterEqual(len(maps),39)
        if os.getenv("HP2_LIGHT_MAPS"):
            maps=os.environ["HP2_LIGHT_MAPS"].split(",")
        with ThreadPoolExecutor(max_workers=4) as pool:
            jobs={scene:pool.submit(self.render,batch,scene) for scene in maps}
            for scene,job in jobs.items():
                with self.subTest(map=scene):
                    job.result()

    def render(self,batch,scene):
        key=batch.name+"-"+scene
        folder=batch/key
        slot=batch/(scene+".json")
        state="GState020" if scene in ("Grandstaircase_hub","Entryhall_hub") else "GState000"
        slot.write_text(json.dumps(dict(mapPath=scene+".unr",state=state,currentState=state,health=100)))
        p=Package(suite.ROOT/"GameData/Maps"/(scene+".unr"))
        starts=[location(p,a) for a in p.exports if p.class_name(a).lower()=="playerstart"]
        start=next((s for s in starts if s),None)
        camera="waitr .2"
        if scene=="Grounds_hub":
            camera="hallview -55 3 6 -51 3 12 78"
        elif scene=="Ch6WizardCard":
            camera="hallview -30 22 2 -30 24 13 78"
        elif scene=="BeanRewardRoom":
            # The generic camera intersects Harry at this spawn. Look from
            # just beyond him across the open courtyard instead.
            camera="hallview 32 -17 -.88 6 -20 -.88 75"
        elif scene=="Grandstaircase_hub":
            # Use the same unobstructed wall as the staircase benchmark.
            camera="hallview -146 15 -17 -143 20 -5 63"
        elif scene=="Adv7SlythComRoom":
            # The player's camera frames the lit arch. The generic view faces a wall.
            camera="waitr .2"
        elif scene=="FlyingFordCutScene":
            # The spawn lies inside the robe. Advance on the same sight line.
            x,y,z=start
            camera=f"hallview {x+.72} {y+.326} {z+.96} {x+3} {y+.25} {z+4} 78"
        elif start:
            x,y,z=start
            camera=f"hallview {x} {y+.35} {z} {x+3} {y+.25} {z+4} 78"
        route=batch/(scene+".input")
        commands=(suite.HERE/"switch.input").read_text().format(camera=camera)
        if scene=="Ch6WizardCard":
            commands=commands.replace("shot trial\n","shot trial\nhallcheck 3\nwaitr .3\nshot beams\nhallcheck 5\nwaitr .3\nshot atlas\nhallcheck 0\n")
        if scene in SKY:
            commands=commands.replace("shot trial\n","shot trial\nhallcheck 12\nwaitr .3\nshot sky\nhallcheck 0\n")
        route.write_text(commands)
        if os.getenv("HP2_TEST_TUNING")=="1":
            from test_steps import KEYS
            config=batch/(scene+"-config")
            config.mkdir()
            (config/"Game.ini").write_text('[HP2.Performance]\n'+''.join(k+'=True\n' for k in KEYS))
        with (batch/(scene+".txt")).open("w") as report:
            subprocess.run([sys.executable,"tools/run_route.py",key,str(slot),"--input",str(route),
                "--flag=--verify-npc-ground","--flag=--config-dir","--flag="+str(batch/(scene+"-config")),"--output",str(batch),
                "--require-build",suite.Trial.stamp,"--width","800","--height","450","--timeout","130"],
                cwd=suite.ROOT,timeout=155,check=True,stdout=report,stderr=subprocess.STDOUT)
        log=(folder/"player.log").read_text(encoding="utf-8-sig")
        if os.getenv("HP2_TEST_TUNING")=="1":
            self.assertIn("PERF active=8191",log)
            self.assertIn("PERF used=CompiledMaps",log)
        self.assertIn("Loaded campaign slot 6: "+scene+".unr",log)
        self.assertIn("DRV CMD stop ",log)
        self.assertNotRegex(log,r"Exception:|Shader error|DRV BLOCK|Assertion failed|out of bounds|Invalid pass")
        self.assertEqual(re.findall(r"Trial lighting (\d) enabled=(\w+)",log),[("1","True"),("1","False")])
        for msg in ("HALL physical fixtures=","HALL field ","HALL lighting view=","HALL transport surfaces="):
            self.assertIn(msg,log)
        fixed=sum(p.class_name(a).lower() in ("lampwall","tablelamp") for a in p.exports)
        if fixed: self.assertIn(f"HALL fixed lamps={fixed}",log)
        self.assertNotRegex(log,r"LUMOSFIX BIND fixtures=\d+ missing=[1-9]")
        openings=len(re.findall(r"HALL pane \d+ center=",log))
        if openings:
            self.assertIn(f"HALL solar slices={openings} openings={openings}",log)
        if scene in SKY:
            self.assertIn("HALL directional",log)
        def frame(label):
            with Image.open(folder/(label+".png")) as im:
                return im.convert("RGB")
        box=(80,60,720,375)
        a,b,c=map(frame,("classic","trial","restored"))
        if scene=="Ch6WizardCard":
            self.assertGreater(sum(frame("beams").crop(box).convert("L").histogram()[8:]),500)
        if scene in ("Grounds_hub","Quidditch","BeanRewardRoom"):
            pixels=frame("sky").crop(box).convert("L").histogram()
            self.assertGreater(sum(pixels[8:]),500)
        if scene=="BeanRewardRoom":
            # Same stone surface, clear of the beans and the moving edge of the shadow.
            platform=(460,275,510,303)
            shade=ImageStat.Stat(frame("sky").crop((325,291,365,303)).convert("L")).mean[0]
            sunlight=ImageStat.Stat(frame("sky").crop(platform).convert("L")).mean[0]
            stone=ImageStat.Stat(b.crop(platform).convert("L")).mean[0]
            print("Bean platform shade / direct / final",round(shade,2),round(sunlight,2),round(stone,2),flush=True)
            self.assertGreater(sunlight,45)
            self.assertGreater(sunlight-shade,35)
            self.assertGreater(stone,60)
        mean=ImageStat.Stat(b.crop(box).convert("L"))
        change=suite.difference(a,b,box)
        residual=suite.difference(a,c,box)
        print(scene,start,round(mean.mean[0],2),round(mean.stddev[0],2),round(change,2),round(residual,2),flush=True)
        self.assertGreater(mean.mean[0],10)
        self.assertLess(mean.mean[0],205)
        self.assertGreater(mean.stddev[0],4)
        self.assertGreater(change,1)
        if start: self.assertLess(residual,max(4,change*.65))

if __name__=="__main__":
    unittest.main()
