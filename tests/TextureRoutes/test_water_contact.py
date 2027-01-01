"""Walk through the GState145 puddle. Move the actor out of frame to isolate the ring."""
from datetime import datetime
import json
import os
from pathlib import Path
import subprocess
import sys
import unittest
from PIL import Image,ImageChops,ImageStat
from test_water import ROOT,VIEWS
from test_water_menu import KEYS

class Contact(unittest.TestCase):
    def test_steps(self):
        batch=ROOT/"Verification/Water"/datetime.now().strftime("steps-%m%d-%H%M%S-%f")
        batch.mkdir(parents=True)
        print(batch,flush=True)
        player=Path(os.environ.get("HP2_TEST_PLAYER",ROOT/"Builds/Windows/Campaign.exe")).resolve()
        stamp=(player.with_name("Campaign_Data")/"build-time.txt").read_text().strip()
        scene="Grandstaircase_hub"
        slot=batch/"start.json"
        slot.write_text(json.dumps(dict(mapPath=scene+".unr",state="GState145",currentState="GState145",health=100)))
        route=batch/"walk.input"
        route.write_text("\n".join(["waitr 1.5","hallview "+VIEWS[scene]["floor"],"waitr .5",
          "tp -199.15 30.4 42.75","wait .4","walk -197.75 30.37 42.8","wait .19","tp -121.09 17.34 -9.60",
          "wait .08","shot near","wait .16","shot far","wait 1.1","shot still","wait .3","stop"])+"\n")
        for active in (False,True):
            key=batch.name+("-on" if active else "-off")
            config=batch/(key+"-config")
            config.mkdir()
            (config/"Game.ini").write_text("[WinDrv.WindowsClient]\nEnhancedLighting=False\n[HP2.Water]\n"+
                "".join(f"{k}={k in ('Puddles','Highlights') or (active and k=='Contact')}\n" for k in KEYS))
            with (batch/(key+".txt")).open("w") as output:
                subprocess.run([sys.executable,"tools/run_route.py",key,str(slot),"--input",str(route),
                    "--flag=--verify-npc-ground","--flag=--config-dir","--flag="+str(config),"--output",str(batch),
                    "--require-build",stamp,"--width","960","--height","540","--timeout","60"],
                    cwd=ROOT,check=True,stdout=output,stderr=subprocess.STDOUT,timeout=80)
            folder=batch/key
            log=(folder/"player.log").read_text(encoding="utf-8-sig")
            self.assertTrue("DRV ARRIVED walk" in log and "DRV CMD stop " in log)
            self.assertNotRegex(log,r"Exception:|DRV BLOCK|Shader error")
            near,far,still=[Image.open(folder/(name+".png")).convert("RGB").crop((300,215,600,335))
                            for name in ("near","far","still")]
            self.assertGreater(ImageStat.Stat(still.convert("L")).stddev[0],1)
            values=[sum(ImageChops.difference(a,still).convert("L").histogram()[5:]) for a in (near,far)]
            with (batch/"pixels.txt").open("a") as out:
                print(active,values,file=out)
            if active:
                self.assertGreater(max(values),150)
            else:
                self.assertLess(max(values),50)

if __name__=="__main__":
    unittest.main()
