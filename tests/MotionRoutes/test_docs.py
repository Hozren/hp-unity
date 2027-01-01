from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]


class MotionDocs(unittest.TestCase):
    def test_links(self):
        for name in ("tests/Motion.Tests","tests/MotionRoutes","Verification/Motion"):
            folder = ROOT/name
            links = re.findall(r"\]\(([^)]+)\)", (folder/"README.md").read_text(encoding="utf-8-sig"))
            self.assertTrue(links)
            for link in links:
                self.assertTrue((folder/link).is_file(), link)
        for name in ("AGENTS.md","STATUS.md"):
            self.assertIn("(Verification/Motion/README.md)", (ROOT/name).read_text(encoding="utf-8-sig"))


if __name__ == "__main__":
    unittest.main()
