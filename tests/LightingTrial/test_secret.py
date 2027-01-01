"""The wall at ChestWood5 must darken when all four candles go out."""
import json
import re
import subprocess
import sys
import unittest
from PIL import Image, ImageStat
import test_light as suite


class Secret(unittest.TestCase):
    def test_wall(self):
        suite.Trial.setUpClass()
        batch = suite.Trial.batch
        names = ["CandlesFloorSingleCandle"+str(i) for i in range(30,34)]
        changed = set()
        readings = {}
        for lit, suffix in ((0,"-dark"),(1,"-single"),(4,"-lit")):
            name = batch.name + suffix
            folder = batch / name
            slot = batch / (name+".json")
            fixtures = dict(names=names, lit=[i < lit for i in range(4)])
            world = dict(position=dict(x=-41.15,y=-7.07,z=4.87), rotation=dict(w=1),
                         entries=[dict(path=":Hp2.Spells.LumosLightFixtures#0", data=json.dumps(fixtures))])
            slot.write_text(json.dumps(dict(mapPath="Entryhall_hub.unr", state="GState020",
                                            currentState="GState020", health=100, world=world)))
            with (batch / (name+".txt")).open("w") as report:
                subprocess.run([sys.executable, "tools/run_route.py", name, str(slot),
                                "--flag=--config-dir", "--flag="+str(slot.parent/name/"config"), "--input",
                                str(suite.HERE / "secret.input"), "--output", str(batch),
                                "--require-build", suite.Trial.stamp, "--width", "1280", "--height", "720",
                                "--timeout", "120"], cwd=suite.ROOT, timeout=150, check=True,
                               stdout=report, stderr=subprocess.STDOUT)
                log = (folder / "player.log").read_text(encoding="utf-8-sig")
                self.assertIn("Trial lighting 1 enabled=True", log)
                self.assertIn("DRV CMD stop ", log)
                self.assertNotRegex(log, r"Exception:|Shader error|DRV BLOCK|Assertion failed")
                for candle, value in re.findall(r"LUMOSFIX TOGGLE name=(CandlesFloorSingleCandle3[0-3]) lit=(\d)", log):
                    self.assertEqual(int(value), int(names.index(candle) < lit))
                    changed.add(candle)
                for mode in ("classic","trial"):
                    with Image.open(folder / (mode+".png")) as frame:
                        self.assertEqual(frame.size,(1280,720))
                        y = ImageStat.Stat(frame.convert("L").crop((515,230,765,380))).mean[0]
                        print(name,mode,y,flush=True)
                        print(mode,y,file=report)
                        self.assertTrue(0<y<255)
                        readings[lit,mode] = y
        self.assertEqual(changed,set(names))
        self.assertLess(readings[0,"trial"], 30)
        self.assertGreater(readings[4,"trial"], readings[0,"trial"] + 35)
        self.assertGreater(readings[1,"trial"], readings[0,"trial"] + 10)
        self.assertLess(readings[1,"trial"], readings[4,"trial"] - 10)
        for lit, baseline in ((0,110.16),(4,113.76)):
            self.assertAlmostEqual(readings[lit,"classic"], baseline, delta=2)


if __name__ == "__main__":
    unittest.main()
