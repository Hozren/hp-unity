"""Toggle every water setting from pause, then reload the saved profile."""
import configparser
from datetime import datetime
import json
import os
from pathlib import Path
import subprocess
import sys
import unittest
from PIL import Image, ImageChops, ImageStat
from test_water import ROOT

KEYS="Ripples Flow Highlights Foam Tint Puddles Rain Contact Refraction Reflection Caustics Jets WetStone Mist".split()

class WaterMenu(unittest.TestCase):
    def test_menu(self):
        batch=ROOT/"Verification/Water"/datetime.now().strftime("menu-%m%d-%H%M%S-%f")
        batch.mkdir(parents=True)
        print(batch,flush=True)
        player=Path(os.environ.get("HP2_TEST_PLAYER",ROOT/"Builds/Windows/Campaign.exe")).resolve()
        stamp=(player.with_name("Campaign_Data")/"build-time.txt").read_text().strip()
        slot=batch/"start.json"
        slot.write_text(json.dumps(dict(mapPath="Grandstaircase_hub.unr",state="GState145",currentState="GState145",health=100)))
        config=batch/"Game.ini"
        config.write_text("[WinDrv.WindowsClient]\nEnhancedLighting=True\n")
        commands=["waitr .8","pause","waitr .3","settings sound","waitr .35","hover 0 0"]
        def key(k):
            commands.extend(["frontkey "+k,"waitr .12"])
        for k in ("Return","Tab shift","Tab shift","Return"):
            key(k)
        for page,count in enumerate((7,7)):
            commands.extend([f"shot before{page}","waitr .25"])
            for _ in range(count):
                key("Return")
                key("Tab")
            commands.extend([f"shot after{page}","waitr .25"])
            if not page:
                key("Return")
        commands.extend(["pause","waitr .3","stop"])
        route=batch/"menu.input"
        route.write_text("\n".join(commands)+"\n")
        for initial in (True,False):
            name=batch.name+("-disable" if initial else "-enable")
            with (batch/(name+".txt")).open("w") as report:
                subprocess.run([sys.executable,"tools/run_route.py",name,str(slot),"--input",str(route),
                    "--output",str(batch),"--flag=--config-dir","--flag="+str(batch),"--require-build",stamp,
                    "--width","1920","--height","1080","--timeout","90"],cwd=ROOT,stdout=report,
                    stderr=subprocess.STDOUT,timeout=110,check=True)
            folder=batch/name
            log=(folder/"player.log").read_text(encoding="utf-8-sig")
            self.assertTrue("DRV CMD stop " in log and "focus=water-Ripples" in log)
            self.assertNotRegex(log,"Exception:|Shader error|DRV BLOCK")
            states=[line[15:] for line in log.splitlines() if line.startswith("WATER settings ")]
            expected=[",".join(str(not initial if i<n else initial) for i in range(len(KEYS))) for n in range(len(KEYS)+1)]
            self.assertEqual(states,expected)
            ini=configparser.ConfigParser(strict=False)
            ini.read(config,encoding="utf-8-sig")
            for k in KEYS:
                self.assertEqual(ini.getboolean("HP2.Water",k),not initial,k)
            for page,count in enumerate((7,7)):
                a,b=[Image.open(folder/f"{s}{page}.png").convert("RGB") for s in ("before","after")]
                diff=ImageChops.difference(a,b)
                for i in range(count):
                    y=round((214+i*44)*1.8)
                    self.assertGreater(max(ImageStat.Stat(diff.crop((548,y,586,y+42))).mean),6,(page,i))
                b.thumbnail((960,540))
                b.save(batch/f"{name}-{page}.png")
        (batch/"passed").touch()

if __name__=="__main__":
    unittest.main()
