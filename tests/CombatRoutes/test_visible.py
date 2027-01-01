"""Check visible features independently of random projectile hits."""
import unittest

from PIL import Image, ImageChops, ImageStat

import run


class EnemyFrames(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.batch = run.launch(["gryffindor", "goyle", "thorns", "aragog"],
                               prefix="visible")
        print(cls.batch, flush=True)

    def frame(self, case, shot):
        folder = run.ROOT / "Verification/Routes" / (self.batch.name + "-" + case)
        self.assertFalse((self.batch / "changed.txt").exists())
        self.assertFalse((self.batch / (case + ".error.txt")).exists())
        self.assertEqual((folder / "exit.txt").read_text().strip(), "0")
        stamp = (self.batch / "build.txt").read_text(encoding="utf-8-sig").strip()
        self.assertEqual((folder / "build.txt").read_text(encoding="utf-8-sig").strip(),
                         "Campaign build " + stamp)
        log = (folder / "player.log").read_text(errors="replace")
        self.assertIn("MECH CMD stop", log)
        self.assertNotRegex(log, r"(?m)^(?:MECH UNKNOWN|ERROR:)|\w+Exception:")
        with Image.open(folder / (shot + ".png")) as frame:
            self.assertEqual(frame.size, (960, 540))
            return frame.convert("RGB")

    def feature(self, frame, box, color, minimum):
        region = frame.crop(box)
        pixels = region.get_flattened_data() if hasattr(region, "get_flattened_data") else region.getdata()
        count = sum(color(*rgb) for rgb in pixels)
        print(self.id(), box, count, "required >=", minimum, flush=True)
        self.assertGreaterEqual(count, minimum, box)

    def test_small_crab(self):
        frame = self.frame("gryffindor", "crab-0-before")
        # Reddish shell on blue carpet.
        shell = lambda r, g, b: r > g + 6 and r > 24 and b > g and r < 120
        self.feature(frame, (433, 212, 470, 270), shell, 220)
        self.feature(frame, (470, 212, 508, 270), shell, 220)

    def test_large_crab(self):
        frame = self.frame("goyle", "large-crab-before")
        # Both purple claws against the brown wall.
        claw = lambda r, g, b: b > g + 5 and r > g + 3 and 25 < b < 145
        self.feature(frame, (405, 227, 457, 310), claw, 450)
        self.feature(frame, (504, 227, 555, 310), claw, 450)

    def test_thorns(self):
        frame = self.frame("thorns", "plant-before")
        self.feature(frame, (450, 257, 516, 303),
                     lambda r, g, b: g > 100 and g > r + 15 and g > b + 45, 500)
        self.feature(frame, (426, 246, 524, 304),
                     lambda r, g, b: r > 165 and r > g + 25 and g > b + 40, 55)

    def test_aragog(self):
        for shot, name in [("aragog-spit-before", "aragog-before.png"),
                           ("aragog-spit-sequence-one", "aragog-hunt.png")]:
            frame = self.frame("aragog", shot)
            with Image.open(run.HERE / name) as reference:
                for box in [(450, 191, 515, 245), (365, 188, 456, 249), (520, 187, 614, 252)]:
                    with self.subTest(shot=shot, box=box):
                        target = reference.crop(box).convert("RGB")
                        # The idle animation sways horizontally between captures.
                        x, y, right, bottom = box
                        errors = []
                        for dx in range(-5, 6):
                            sample = frame.crop((x + dx, y, right + dx, bottom))
                            diff = ImageChops.difference(sample, target)
                            errors.append(sum(ImageStat.Stat(diff).mean) / 3)
                        print(shot, box, "MAE", min(errors), "required < 3", flush=True)
                        self.assertLess(min(errors), 3)


if __name__ == "__main__":
    unittest.main()
