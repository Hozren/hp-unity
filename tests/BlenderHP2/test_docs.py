import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


class DocsTest(unittest.TestCase):
    def test_links(self):
        for file in ("AGENTS.md", "README.md", "Verification/BlenderHP2/README.md"):
            path = ROOT / file
            targets = re.findall(r"\]\(([^)]+)\)", path.read_text(encoding="utf8"))
            if path.parent == ROOT:
                targets = [p for p in targets if "BlenderHP2" in p]
            self.assertTrue(targets)
            for target in targets:
                self.assertTrue((path.parent / target).is_file(), target)


if __name__ == "__main__":
    unittest.main()
