import re
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]


class Links(unittest.TestCase):
    def test_links(self):
        for doc in ("AGENTS.md","STATUS.md","PLAN.md","INVENTORY.md","Verification/SceneInventory/README.md",
                    "tests/SceneRoutes/README.md","tests/Scene.Tests/README.md","Verification/SceneRoutes/README.md",
                    "Verification/SceneRoutes/Contact.md"):
            path = ROOT/doc
            links = re.findall(r"\]\(([^)]+)\)",path.read_text(encoding="utf-8-sig"))
            if "SceneRoutes" not in doc and "Scene.Tests" not in doc:
                links = [link for link in links if "SceneRoutes" in link]
            self.assertTrue(links, doc)
            for link in links:
                target = path.parent/link
                if target.suffix==".png" and not target.exists():
                    self.assertIn("shot "+target.stem,target.with_name("route.input").read_text().splitlines())
                else:
                    self.assertTrue(target.exists(),target)


if __name__ == "__main__":
    unittest.main()
