"""A fixed patch above the candle must stay lit while the camera crosses the arch."""
import json
import subprocess
import sys
import unittest
from PIL import Image, ImageStat
import test_light as suite


class Door(unittest.TestCase):
    def test_window(self):
        suite.Trial.setUpClass()
        batch = suite.Trial.batch
        name = batch.name + "-arch"
        folder = batch / name
        slot = batch / "arch.json"
        world = dict(position=dict(x=-27.97,y=-5.83,z=5.63), rotation=dict(w=1),
            entries=[dict(path=":Hp2.Spells.LumosLightFixtures#0",
                          data=json.dumps(dict(names=["CandlesTableSingleCandle10"],lit=[False])))])
        slot.write_text(json.dumps(dict(mapPath="Entryhall_hub.unr", state="GState020",
                                        currentState="GState020", health=100, world=world)))
        route = batch / "arch.input"
        commands = ["waitr 1","debug","waitr .2","debuglight","debug","waitr .4"]
        for i in range(13):
            x = -28 + .75*i
            commands += [f"hallview {x} -5.15 3.35 -16.96 -4.6 3.22 60",
                         "waitr .08",f"shot view{i:02}"]
        route.write_text("\n".join(commands+["waitr .4","stop"])+"\n")
        with (batch / "arch.txt").open("w") as report:
            subprocess.run([sys.executable, "tools/run_route.py", name, str(slot),
                            "--flag=--config-dir", "--flag="+str(slot.parent/name/"config"), "--input",
                            str(route), "--output", str(batch),
                            "--require-build", suite.Trial.stamp, "--width", "1280", "--height", "720",
                            "--timeout", "120"], cwd=suite.ROOT, timeout=150, check=True,
                           stdout=report, stderr=subprocess.STDOUT)
            log = (folder / "player.log").read_text(encoding="utf-8-sig")
            self.assertIn("Trial lighting 1 enabled=True", log)
            self.assertIn("LUMOSFIX TOGGLE name=CandlesTableSingleCandle10 lit=0", log)
            self.assertIn("DRV CMD stop ", log)
            self.assertNotRegex(log, r"Exception:|Shader error|DRV BLOCK|Assertion failed")
            values = []
            for i in range(13):
                with Image.open(folder / f"view{i:02}.png") as im:
                    r = round(125 / (11.04-.75*i))
                    y = ImageStat.Stat(im.convert("L").crop((640-r,360-r,640+r,360+r))).mean[0]
                    values.append(round(y,2))
            print(values, file=report)
            print(values)
            self.assertGreater(min(values), 6)
            self.assertLess(max(abs(a-b) for a,b in zip(values,values[1:])), 8)


if __name__ == "__main__":
    unittest.main()
