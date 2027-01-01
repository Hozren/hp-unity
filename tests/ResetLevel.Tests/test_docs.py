import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


class ResetLevelDocs(unittest.TestCase):
    def test_links(self):
        for name in ("AGENTS.md", "STATUS.md", "PLAN.md", "NPC_INVENTORY.md", "goals/04-chapter4.md",
                     "tests/EnemyRoutes/README.md", "tests/ResetLevel.Tests/README.md",
                     "Verification/ResetLevel/README.md"):
            path = ROOT/name
            doc = path.read_text(encoding="utf-8-sig")
            if name in ("Verification/ResetLevel/README.md", "tests/ResetLevel.Tests/README.md"):
                links = re.findall(r"\]\(([^)]+)\)", doc)
            else:
                links = re.findall(r"\]\(([^)]*(?:ResetLevel|test_reset_level)[^)]*)\)", doc)
            self.assertTrue(links, name)
            for link in links:
                if link.endswith(".png"):  # Frames stay on the machine that ran the player.
                    continue
                self.assertTrue((path.parent/link).is_file(), (name, link))


if __name__ == "__main__":
    unittest.main()
