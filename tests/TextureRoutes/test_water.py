"""Fixed views of campaign liquids. Measure motion separately from scene contrast."""
from datetime import datetime
import json
import os
import hashlib
import subprocess
import sys
import unittest
from pathlib import Path
from PIL import Image, ImageChops, ImageStat

ROOT = Path(__file__).resolve().parents[2]
VIEWS = {
    "Adv1Willow": {"dragon":"35 -9 -45 40 -12.6 -49 60", "twin":"-71 -2 19 -66 -6 19 65"},
    "Adv8Forest": {"falls":"-128 -45 -43 -128 -46 -36 65", "river":"-128 -38 -37 -128 -42 -30 65"},
    "BeanRewardRoom": {"beans":"19 -23 -21.5 19 -26.3 -21.5 80"},
    "Adv3DungeonQuest": {"sewer":"-108 -7 -30 -108 -13.4 -29.8 65","gate":"-36 -69 -37 -36 -74 -37.4 65"},
    "Adv6Goyle": {"canal":"-127 -1 42 -132 -4 44 60", "pool":"-92 -5 -51 -92 -11.4 -50 65"},
    "Adv7SlythComRoom": {"snake":"-222 -6 1 -227 -9 1 65","jet":"-225 -7 1 -227 -8 1 65"},
    "Grandstaircase_hub": {"floor":"-200 30.7 42 -198.1 29.3 42.8 56","sink":"-202 32 41 -198 29.3 42 65"},
    "Adv12Chamber": {"drip":"0 1 -12 1 1 -16 60", "drops":"-4 1 -11 -5 1 -15.4 60"},
}

class WaterViews(unittest.TestCase):
    def test_views(self):
        batch = ROOT/"Verification/Water"/datetime.now().strftime("views-%m%d-%H%M%S")
        batch.mkdir(parents=True)
        print(batch,flush=True)
        player = Path(os.environ.get("HP2_TEST_PLAYER",ROOT/"Builds/Windows/Campaign.exe")).resolve()
        data = player.with_name("Campaign_Data")
        stamp = (data/"build-time.txt").read_text().strip()
        with (batch/"build.txt").open("w") as report:
            print(stamp,file=report)
            for path in (player,data/"Managed/Assembly-CSharp.dll",Path(__file__)):
                print(path.name,hashlib.sha256(path.read_bytes()).hexdigest(),file=report)
        sheet = Image.new("RGB",(960,270*8))
        for index,(scene,views) in enumerate(VIEWS.items()):
            with self.subTest(scene=scene):
                slot = batch/(scene+".json")
                state = "GState000" if scene=="Adv1Willow" else "GState020"
                if scene=="Grandstaircase_hub":
                    state="GState145"
                slot.write_text(json.dumps(dict(mapPath=scene+".unr",state=state,currentState=state,health=100)))
                route = batch/(scene+".input")
                commands = ["waitr 1"]
                for key,cam in views.items():
                    commands.extend(["hallview "+cam,"waitr .5","shot "+key,"waitr .73","shot "+key+"2","waitr .3"])
                route.write_text("\n".join(commands+["stop"])+"\n")
                name = batch.name+"-"+scene
                folder = batch/name
                with (batch/(scene+".txt")).open("w") as output:
                    subprocess.run([sys.executable,"tools/run_route.py",name,str(slot),"--input",str(route),
                        "--flag=--verify-npc-ground","--flag=--config-dir","--flag="+str(folder/"config"),
                        "--output",str(batch),"--require-build",stamp,"--width","960","--height","540",
                        "--timeout","90"],cwd=ROOT,check=True,stdout=output,stderr=subprocess.STDOUT,timeout=110)
                log=(folder/"player.log").read_text(encoding="utf-8-sig")
                self.assertTrue("DRV CMD stop " in log,scene)
                self.assertNotRegex(log,"Exception:|DRV BLOCK|Shader error|no source camera")
                if scene=="Adv1Willow":
                    self.assertTrue("WATER fountains=3 emitters=12" in log)
                for col,key in enumerate(views):
                    a,b=[Image.open(folder/(k+".png")).convert("RGB") for k in (key,key+"2")]
                    self.assertEqual(a.size,(960,540))
                    sheet.paste(a.resize((480,270)),(col*480,index*270))
                    sheet.save(batch/"views.png")
                    roi={"falls":(120,200,260,340),"river":(230,270,320,310),
                         "snake":(540,260,660,340),"canal":(430,360,510,420),
                         "twin":(340,254,400,284)}.get(key,(360,200,600,340))
                    contrast=ImageStat.Stat(a.crop(roi).convert("L")).stddev[0]
                    diff=ImageChops.difference(a,b).crop(roi).convert("L")
                    changed=sum(diff.histogram()[5:])/(diff.width*diff.height)
                    with (batch/"measurements.txt").open("a") as report:
                        print(scene,key,round(contrast,2),round(100*changed,3),file=report)
                    self.assertGreater(contrast,1,key)
                    if key not in ("drip","drops"):
                        self.assertGreater(changed,.03,key)
                    if key=="twin":
                        # The bright continuous stream should link the mouth to the basin.
                        strip=a.crop((437,139,464,226))
                        lit=sum(any(b>132 and b>r+28 and g>82 for r,g,b in
                                    (strip.getpixel((x,y)) for x in range(strip.width))) for y in range(strip.height))
                        self.assertGreater(lit,70)
                    if key=="beans":
                        self.assertLess(ImageStat.Stat(a.crop(roi).convert("L")).mean[0],210)
                    if key=="sink":
                        red,green,blue=ImageStat.Stat(a.crop((375,256,469,288))).mean
                        self.assertGreater(red,30)
                        self.assertLess(blue/red,2.4)

if __name__=="__main__":
    unittest.main()
