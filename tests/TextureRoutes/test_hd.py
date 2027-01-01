"""Compare the same Entryhall save with HD overrides disabled and enabled."""
from datetime import datetime
import hashlib
import os
from pathlib import Path
import re
import subprocess
import sys
import unittest

from PIL import Image, ImageChops, ImageStat

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
DATA = ROOT / "Builds/Windows/Campaign_Data"


class Textures(unittest.TestCase):
    def test_hall(self):
        batch = ROOT / "Verification/TextureRoutes" / datetime.now().strftime("%Y%m%d-%H%M%S-%f")
        batch.mkdir(parents=True)
        stamp = (DATA / "build-time.txt").read_text(encoding="utf-8-sig").strip()
        print(batch, stamp, flush=True)
        frames = []
        with (batch / "metrics.txt").open("w") as report:
            for file in [DATA.parent / "Campaign.exe", DATA / "Managed/Assembly-CSharp.dll"]:
                print(file.name, hashlib.sha256(file.read_bytes()).hexdigest(), file=report)
            for enabled in (0, 1):
                name = batch.name + ("-hd" if enabled else "-off")
                subprocess.run([sys.executable, "tools/run_route.py", name,
                                str(HERE.parent / "SecretCounterRoutes/slot.json"),
                                "--output", str(batch), "--input", str(HERE / "hall.input"),
                                "--require-build", stamp, "--width", "1280", "--height", "720",
                                "--timeout", "120"], cwd=ROOT, check=True, timeout=150,
                               env=dict(os.environ, HP2_HD_TEXTURES=str(enabled)))
                folder = batch / name
                log = (folder / "player.log").read_text(encoding="utf-8-sig")
                self.assertIn("Loaded campaign slot 6: Entryhall_hub.unr", log)
                self.assertIn("DRV CMD stop ", log)
                self.assertNotRegex(log, r"Exception:|DRV BLOCK|HDTEX .*failed|Assertion failed")
                loads = re.findall(r"^HDTEX (\S+) (?:opaque|masked) (\d+)x(\d+) DXT[15]", log, re.M)
                models = sum(key.startswith("HPModels/") for key, _, _ in loads)
                pixels = sum(int(w)*int(h) for _, w, h in loads)
                print(name, len(loads), "models", models, "RGBA+mips MiB estimate",
                      round(pixels*4*4/3/2**20, 1), file=report)
                if enabled:
                    self.assertIn("HDTEX HPModels/Skins.skharryTex0 opaque 1024x1024", log)
                    self.assertGreater(len(loads) - models, 0)
                else:
                    self.assertNotIn("HDTEX ", log)
                with Image.open(folder / "stone.png") as frame:
                    self.assertEqual(frame.size, (1280, 720))
                    frames.append(frame.convert("RGB"))
            # Compare the upper wall in the fixed camera view.
            delta = ImageChops.difference(*frames).crop((240, 110, 1040, 340))
            mean = sum(ImageStat.Stat(delta).mean)/3
            print("upper scene mean absolute difference", mean, file=report)
            self.assertGreater(mean, 0.1)
            self.assertLess(mean, 20)


if __name__ == "__main__":
    unittest.main()
