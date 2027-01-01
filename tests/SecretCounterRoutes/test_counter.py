"""Windows regression for the visible pause-menu secret counter."""
from datetime import datetime
import hashlib
import os
from pathlib import Path
import re
import subprocess
import sys
import unittest

from PIL import Image

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
PLAYER = Path(os.environ.get("HP2_TEST_PLAYER", ROOT / "Builds/Windows/Campaign.exe")).resolve()
DATA = PLAYER.with_name("Campaign_Data")


def ink(image):
    # Top right 220x220, label only. Exclude the keyhole and gold frame.
    left = image.width - 220
    text = image.convert("RGB").crop((left + 120, 87, left + 176, 103))
    return {i for i, (r, g, b) in enumerate(text.get_flattened_data())
            if r > 170 and g > 145 and b > 95}


def reference(name):
    with Image.open(HERE / (name + ".png")) as image:
        return ink(image)


def similarity(a, b):
    return len(a & b) / max(1, len(a | b))


class SecretCounter(unittest.TestCase):
    def test_reject_empty_and_wrong_numbers(self):
        labels = [reference(name) for name in ("zero", "one", "four")]
        for i, expected in enumerate(labels):
            self.assertGreater(len(expected), 60)
            for wrong in [set(), *labels[:i], *labels[i+1:]]:
                self.assertLess(similarity(expected, wrong), .95)

    def play(self, phase, slot, discoveries, frames):
        name = self.batch + "-" + phase
        folder = ROOT / "Verification/Routes" / name
        route = HERE / (phase + ".input")
        subprocess.run([sys.executable, "tools/run_route.py", name, str(slot),
                        "--input", str(route), "--exe", str(PLAYER), "--timeout", "120",
                        "--require-build", self.stamp, "--width", "960", "--height", "540"],
                       cwd=ROOT, check=True, timeout=150)
        log = (folder / "player.log").read_text(encoding="utf-8-sig")
        self.assertIn("Campaign build " + self.stamp, log)
        self.assertIn("Loaded campaign slot 6: Entryhall_hub.unr", log)
        self.assertNotRegex(log, r"Exception:|DRV BLOCK|Assertion failed")
        self.assertEqual(re.findall(r"^DRV CMD (.*?) pos=", log, re.M),
                         route.read_text().splitlines())
        self.assertIn("DRV CMD stop ", log)
        self.assertEqual(re.findall(r"Secret area found SecretAreaMarker(\d+) ", log), discoveries)
        if phase == "route":
            self.assertIn("Campaign checkpoint Entryhall_hub.unr GState020", log)
        for shot, expected in frames.items():
            with Image.open(folder / (shot + ".png")) as image:
                self.assertEqual(image.size, (960, 540))
                score = similarity(ink(image), reference(expected))
            self.report.write(f"{phase}/{shot} expected={expected}/12 IoU={score:.4f}\n")
            self.assertGreaterEqual(score, .95, f"{shot}: expected {expected}/12")
        return folder / "campaign-slot-6.json"

    def test_pause_counter(self):
        self.batch = datetime.now().strftime("secrets-%Y%m%d-%H%M%S-%f")
        folder = ROOT / "Verification/SecretCounter" / self.batch
        folder.mkdir(parents=True)
        print(folder, flush=True)
        with (folder / "results.log").open("w", encoding="utf-8") as self.report:
            try:
                self.stamp = (DATA / "build-time.txt").read_text(encoding="utf-8-sig").strip()
                self.report.write(self.stamp + "\n")
                dll = DATA / "Managed/Assembly-CSharp.dll"
                for path in (PLAYER, dll, DATA / "resources.assets"):
                    with path.open("rb") as stream:
                        self.report.write(f"{path.name} {hashlib.file_digest(stream, 'sha256').hexdigest()}\n")
                saved = self.play("route", HERE / "slot.json", ["7", "11", "4", "6"],
                                  {"zero": "zero", "one": "one", "four": "four"})
                self.play("reload", saved, [], {"restored": "four"})
                self.assertEqual((DATA / "build-time.txt").read_text(encoding="utf-8-sig").strip(),
                                 self.stamp)
            except Exception as exc:
                self.report.write(f"FAIL {exc}\n")
                raise
            self.report.write("PASS\n")


if __name__ == "__main__":
    unittest.main(verbosity=2)
