import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


class PaintingDocs(unittest.TestCase):
    def test_links(self):
        for name in ('tests/PaintingInventory/README.md', 'Verification/PortraitRestoration/README.md',
                     'AGENTS.md', 'PaintingInventory/README.md', 'Verification/PortraitQuality/README.md',
                     'Verification/PortraitOverhaul/README.md', 'Verification/PaintingInventory/README.md'):
            path = ROOT/name
            links = re.findall(r'\]\(([^)]+)\)',path.read_text(encoding='utf-8-sig'))
            if name not in ('tests/PaintingInventory/README.md','Verification/PortraitRestoration/README.md'):
                links = [v for v in links if any(k in v for k in ('PortraitRestoration/', 'Restoration/Masters/', 'tests/PaintingInventory/'))]
            self.assertTrue(links,name)
            for link in links:
                self.assertTrue((path.parent/link).exists(),(name,link))

if __name__=='__main__':
    unittest.main()
