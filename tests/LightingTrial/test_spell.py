"""A violet spell should light surrounding masonry outside its sprite."""
import json
import subprocess
import sys
from PIL import Image, ImageStat
import unittest
import test_light as suite


class Spell(unittest.TestCase):
    def test_flash(self):
        suite.Trial.setUpClass()
        batch = suite.Trial.batch
        name = batch.name + "-spell"
        folder = batch / name
        slot = batch / "spell.json"
        slot.write_text(json.dumps(dict(mapPath="Entryhall_hub.unr", state="GState000",
                                        currentState="GState000", health=100)))
        with (batch / "spell.txt").open("w") as report:
            subprocess.run([sys.executable, "tools/run_route.py", name, str(slot),
                            "--flag=--config-dir", "--flag="+str(slot.parent/name/"config"), "--input",
                            str(suite.HERE / "spell.input"), "--output", str(batch),
                            "--require-build", suite.Trial.stamp, "--width", "1280", "--height", "720",
                            "--timeout", "120"], cwd=suite.ROOT, timeout=150, check=True,
                           stdout=report, stderr=subprocess.STDOUT)
            log = (folder / "player.log").read_text(encoding="utf-8-sig")
            self.assertIn("Trial lighting 1 enabled=True", log)
            self.assertIn("Scripted spell 21 aimed at SpongifyPad1", log)
            self.assertIn("DRV CMD stop ", log)
            self.assertNotRegex(log, r"Exception:|Shader error|DRV BLOCK|Assertion failed")
            values = []
            for key in ("before", "flight", "impact", "after"):
                with Image.open(folder / (key+".png")) as frame:
                    r,g,b = ImageStat.Stat(frame.convert("RGB").crop((800,35,1180,150))).mean
                    values.append(b-g)
            print("blue minus green", values, file=report)
            print(values)
            self.assertGreater(max(values[1:3]), max(values[0], values[3]) + 1)


if __name__ == "__main__":
    unittest.main()
