"""Serial 1080p timings for the busiest interior, exterior and windowless route."""
import csv
import json
import math
import statistics
import subprocess
import sys
import unittest
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"LightingTrial"))
import test_light as suite

VIEWS={"Ch6WizardCard":"-30 22 2 -30 24 13 78",
       "Grounds_hub":"-55 3 6 -51 3 12 78",
       "Adv11bSecrets":"-89 -50 -74 -86 -50 -70 78"}

class CampaignPerformance(unittest.TestCase):
    def test_views(self):
        suite.Trial.setUpClass()
        batch=suite.Trial.batch
        for scene,cam in VIEWS.items():
            with self.subTest(scene=scene):
                key=batch.name+"-"+scene
                config=batch/(scene+"-config")
                config.mkdir()
                (config/"Game.ini").write_text("[WinDrv.WindowsClient]\nEnhancedLighting=True\nShadowQuality=2\n"
                    "BounceQuality=2\nShaftQuality=2\nReflectionQuality=2\n")
                slot=batch/(scene+".json")
                slot.write_text(json.dumps(dict(mapPath=scene+".unr",state="GState000",currentState="GState000",health=100)))
                route=batch/(scene+".input")
                route.write_text(f"waitr 1\nhallview {cam}\nwaitr .5\nshot view\nshadowbench medium 0 5 5\nstop\n")
                with (batch/(scene+".txt")).open("w") as out:
                    subprocess.run([sys.executable,"tools/run_route.py",key,str(slot),"--input",str(route),
                        "--flag=--verify-npc-ground","--flag=--config-dir","--flag="+str(config),"--output",str(batch),
                        "--require-build",suite.Trial.stamp,"--width","1920","--height","1080","--timeout","120"],
                        cwd=suite.ROOT,timeout=150,check=True,stdout=out,stderr=subprocess.STDOUT)
                log=(batch/key/"player.log").read_text(encoding="utf-8-sig")
                self.assertIn("BENCH 0 medium 1920x1080 cameras=1 vsync=0 profile=1",log)
                self.assertIn("DRV CMD stop ",log)
                self.assertNotRegex(log,r"Exception:|Shader error|DRV BLOCK|Assertion failed")
                with (config/"0.csv").open(encoding="utf-8-sig") as src:
                    times=sorted(float(r["ms"]) for r in csv.DictReader(src))
                self.assertGreaterEqual(sum(times),4999)
                fps=1000/statistics.mean(times)
                p95=times[math.ceil(.95*len(times))-1]
                print(scene,round(fps,1),round(p95,2),flush=True)
                self.assertGreater(fps,30)

if __name__=="__main__":
    unittest.main()
