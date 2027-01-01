"""Isolate the bounced component of the Spongify flash."""
import json
import subprocess
import sys
from PIL import Image, ImageStat
import unittest
import test_light as suite


class SpellBounce(unittest.TestCase):
    def test_flash(self):
        suite.Trial.setUpClass()
        batch = suite.Trial.batch
        name = batch.name + "-reflected"
        route = batch/"reflected.input"
        commands = (suite.HERE/"spell.input").read_text()
        route.write_text(commands.replace("shot before", "hallcheck 6\nwaitr .2\nshot before"))
        folder = batch / name
        slot = batch / "spell.json"
        slot.write_text(json.dumps(dict(mapPath="Entryhall_hub.unr", state="GState000",
                                        currentState="GState000", health=100)))
        with (batch / "spell.txt").open("w") as report:
            subprocess.run([sys.executable, "tools/run_route.py", name, str(slot),
                            "--flag=--config-dir", "--flag="+str(slot.parent/name/"config"), "--input",
                            str(route), "--output", str(batch),
                            "--require-build", suite.Trial.stamp, "--width", "1280", "--height", "720",
                            "--timeout", "120"], cwd=suite.ROOT, timeout=150, check=True,
                           stdout=report, stderr=subprocess.STDOUT)
            log = (folder / "player.log").read_text(encoding="utf-8-sig")
            self.assertIn("Trial lighting 1 enabled=True", log)
            self.assertTrue("Scripted spell 21 aimed at SpongifyPad1" in log)
            self.assertIn("DRV CMD stop ", log)
            self.assertNotRegex(log, r"Exception:|Shader error|DRV BLOCK|Assertion failed")
            values = []
            for key in ("before", "flight", "impact", "after"):
                with Image.open(folder / (key+".png")) as frame:
                    r,g,b = ImageStat.Stat(frame.convert("RGB").crop((800,35,1180,150))).mean
                    values.append(b)
            print("blue", values, file=report)
            print(values)
            self.assertGreater(max(values[1:3]), max(values[0], values[3]) + 1)
            self.assertAlmostEqual(values[0],values[3],delta=.5)


if __name__ == "__main__":
    unittest.main()
