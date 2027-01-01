"""One camera, uncapped frame timings, then two frames outside the timed interval."""
import csv
import hashlib
import json
import math
import os
import subprocess
import sys
import time
import unittest
from datetime import datetime
from pathlib import Path
from PIL import Image, ImageChops, ImageStat
from test_water import ROOT, VIEWS
sys.path.append(str(ROOT/"Builds/WaterTools"))
import psutil

def players():
    return [p.pid for p in psutil.process_iter(["name"]) if p.info["name"]=="Campaign.exe"]

class WaterQuality(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.batch=ROOT/"Verification/Water"/datetime.now().strftime("quality-%m%d-%H%M%S-%f")
        cls.batch.mkdir(parents=True)
        print(cls.batch,flush=True)
        player=Path(os.environ.get("HP2_TEST_PLAYER",ROOT/"Builds/Windows/Campaign.exe")).resolve()
        data=player.with_name("Campaign_Data")
        cls.stamp=(data/"build-time.txt").read_text().strip()
        with (cls.batch/"build.txt").open("w") as report:
            print(cls.stamp,file=report)
            for path in (player,data/"Managed/Assembly-CSharp.dll",data/"resources.assets",Path(__file__)):
                print(path.name,hashlib.sha256(path.read_bytes()).hexdigest(),file=report)

    def measure(self,scene,key,rect):
        config=self.batch/(key+"-profile")
        config.mkdir()
        options=os.getenv("HP2_WATER_OPTIONS","").replace(",","\n")
        shadows=os.getenv("HP2_WATER_SHADOWS","medium")
        level={"medium":2,"low":1,"off":0}[shadows]
        (config/"Game.ini").write_text(f"[WinDrv.WindowsClient]\nEnhancedLighting=True\nShadowQuality={level}\n[HP2.Water]\n"+options+"\n")
        slot=self.batch/(key+".json")
        state="GState000" if scene=="Adv1Willow" else "GState020"
        if scene=="Grandstaircase_hub":
            state="GState145"
        slot.write_text(json.dumps(dict(mapPath=scene+".unr",state=state,currentState=state,health=100)))
        route=self.batch/(key+".input")
        route.write_text(f"waitr 1\nhallview {VIEWS[scene][key]}\nshadowbench {shadows} 0 3 6\nshot first\nwaitr .73\nshot second\nwaitr .4\nstop\n")
        folder=self.batch/(self.batch.name+"-"+key)
        limit=time.monotonic()+240
        while players() and time.monotonic()<limit:
            time.sleep(1)
        self.assertFalse(players(),"Another player is still running")
        overlap=False
        with (self.batch/(key+".txt")).open("w") as out:
            proc=subprocess.Popen([sys.executable,"tools/run_route.py",folder.name,str(slot),"--input",str(route),
                "--flag=--verify-npc-ground","--flag=--config-dir","--flag="+str(config),"--output",str(self.batch),
                "--require-build",self.stamp,"--width","1920","--height","1080","--timeout","120"],
                cwd=ROOT,stdout=out,stderr=subprocess.STDOUT)
            while proc.poll() is None:
                if len(players())>1:
                    overlap=True
                time.sleep(.5)
            self.assertEqual(proc.returncode,0)
        log=(folder/"player.log").read_text(encoding="utf-8-sig")
        self.assertTrue("DRV CMD stop " in log and f"BENCH 0 {shadows} 1920x1080 cameras=1 vsync=0" in log,key)
        self.assertNotRegex(log,r"Exception:|Shader error|DRV BLOCK|Assertion failed")
        with (config/"0.csv").open(encoding="utf-8-sig") as src:
            times=sorted(float(r["ms"]) for r in csv.DictReader(src))
        self.assertGreater(len(times),60)
        self.assertGreaterEqual(sum(times),5999)
        a,b=[Image.open(folder/(name+".png")).convert("RGB").crop(rect) for name in ("first","second")]
        diff=ImageChops.difference(a,b).convert("L")
        changed=100*sum(diff.histogram()[5:])/(a.width*a.height)
        fps=1000*len(times)/sum(times)
        p95,p99=[times[math.ceil(q*len(times))-1] for q in (.95,.99)]
        result=dict(fps=fps,p95=p95,p99=p99,worst=max(times),over33=sum(t>33.33 for t in times),
                    over50=sum(t>50 for t in times),motion=changed,contrast=ImageStat.Stat(a.convert("L")).stddev[0])
        result["overlap"]=overlap
        print(key,result,flush=True)
        (self.batch/(key+"-metrics.json")).write_text(json.dumps(result,indent=2))
        self.assertGreater(result["contrast"],3)
        if os.getenv("HP2_WATER_STATIC")=="1":
            self.assertLess(changed,3,"Classic water should stay still")
        else:
            self.assertGreater(changed,3,"No visible water motion")
        self.assertFalse(overlap,"Concurrent players invalidate timings")
        self.assertGreaterEqual(fps,75)
        self.assertLessEqual(p95,16.7)
        self.assertLessEqual(p99,25)
        self.assertLessEqual(result["over33"],2)

    def test_fountain(self):
        self.measure("Adv1Willow","twin",(680,508,800,568))

    def test_falls(self):
        self.measure("Adv8Forest","falls",(240,400,520,680))

    def test_puddle(self):
        self.measure("Grandstaircase_hub","floor",(720,400,1200,680))

if __name__=="__main__":
    unittest.main()
