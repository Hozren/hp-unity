"""Single-player frame timings in Entryhall and Grandstaircase. Run serially, outside screenshot suites."""
import csv
import json
import math
import statistics
import subprocess
import sys
import unittest
import test_light as suite


class Performance(unittest.TestCase):
    def test_shadows(self):
        self.measure(False)

    def test_grand(self):
        self.measure(True)

    def measure(self,grand):
        suite.Trial.setUpClass()
        batch=suite.Trial.batch
        name=batch.name+"-bench"
        config=batch/"private"
        config.mkdir()
        (config/"Game.ini").write_text("[WinDrv.WindowsClient]\nEnhancedLighting=True\nShadowQuality=2\n"
                                       "BounceQuality=2\nShaftQuality=2\nReflectionQuality=2\n")
        slot=batch/"bench.json"
        scene,state=("Grandstaircase_hub.unr","GState020") if grand else ("Entryhall_hub.unr","GState000")
        slot.write_text(json.dumps(dict(mapPath=scene,state=state,currentState=state,health=100)))
        route=batch/"bench.input"
        cases=["sync","off","low","medium","high","frozen","maps","noField","medium","off"]
        commands=["waitr 1","tp -34 -4 -18","waitr .8","hallview -38 1 -18 -30 -6 -18 63"]
        if grand:
            commands=["waitr 1","hallview -146 15 -17 -143 20 -5 63"]
            cases=["sync","off","low","medium","high","climb","medium"]
        for index,mode in enumerate(cases):
            if mode=="climb":
                commands.append("hallview -139 15 -18 -132 19 -14 70")
            if grand and index==6:
                commands.append("hallview -138 40 -17 -134 44 -11 65")
            commands.append(f"shadowbench {mode} {index} {15 if not index else 1} {20 if mode=='climb' else 4}")
        route.write_text("\n".join(commands+["stop"])+"\n")
        with (batch/"launch.txt").open("w") as output:
            subprocess.run([sys.executable,"tools/run_route.py",name,str(slot),"--input",str(route),
                            "--flag=--config-dir","--flag="+str(config),"--output",str(batch),
                            "--require-build",suite.Trial.stamp,"--width","1920","--height","1080","--timeout","160"],
                           cwd=suite.ROOT,timeout=180,check=True,stdout=output,stderr=subprocess.STDOUT)
        log=(batch/name/"player.log").read_text(encoding="utf-8-sig")
        self.assertIn("Loaded campaign slot 6: "+scene,log)
        self.assertIn("DRV CMD stop ",log)
        if grand:
            self.assertIn("HALL solar slices=14 openings=14",log)
            self.assertIn("HALL physical fixtures=133",log)
        self.assertNotRegex(log,r"Exception:|Shader error|DRV BLOCK|Assertion failed")
        with (batch/"timing.csv").open("w",newline="") as out:
            writer=csv.writer(out)
            writer.writerow(["mode","frames","fps","median_ms","p95_ms","p99_ms","prepare_ms","faces","draws"])
            for index,mode in enumerate(cases):
                path=config/f"{index}.csv"
                self.assertTrue(path.exists(),mode)
                with path.open(encoding="utf-8-sig") as src:
                    rows=list(csv.DictReader(src))
                self.assertGreater(len(rows),30)
                times=sorted(float(r["ms"]) for r in rows)
                self.assertGreaterEqual(sum(times),19999 if mode=="climb" else 3999)
                if mode=="climb":
                    self.assertIn("BENCH travel=30",log)
                if grand and mode in ("medium","climb"):
                    with self.subTest(view=index):
                        self.assertLessEqual(times[math.ceil(.95*len(rows))-1],16.7)
                        self.assertLessEqual(times[math.ceil(.99*len(rows))-1],25)
                self.assertTrue(all(t>0 for t in times))
                self.assertIn(f"BENCH {index} {mode} 1920x1080 cameras=1 vsync={int(mode=='sync')} profile=1",log)
                def avg(key):
                    return statistics.mean(float(r[key]) for r in rows)
                result=[mode,len(rows),round(1000/statistics.mean(times),1),round(statistics.median(times),2),
                        round(times[math.ceil(.95*len(rows))-1],2),round(times[math.ceil(.99*len(rows))-1],2),
                        round(avg("prepare"),2),round(avg("faces")),round(avg("draws"))]
                writer.writerow(result)
                print(result)
                if mode in ("low","medium","high"):
                    with self.subTest(preset=mode,index=index):
                        self.assertLess(avg("draws"),5000)
                        self.assertLess(avg("faces"),450)
                self.assertEqual(avg("draws")>0,mode not in ("frozen","off"))
                self.assertEqual(avg("faces")>0,mode not in ("frozen","off"))
                self.assertEqual(avg("field")>0,mode not in ("maps","noField","off"))
                self.assertEqual(avg("lamps")>0,mode not in ("maps","off"))


if __name__=="__main__":
    unittest.main()
