"""Ensure test instructions, references and recorded runs can be opened."""
from pathlib import Path
import re
import unittest

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]


class Evidence(unittest.TestCase):
    def test_links(self):
        for folder in [HERE, HERE.parent/'Tentacula.Tests', ROOT/'Verification/Tentacula']:
            doc = folder/'README.md'
            links = re.findall(r'\]\(([^)]+)\)', doc.read_text(encoding='utf-8-sig'))
            self.assertTrue(links, doc)
            for link in links:
                with self.subTest(doc=doc, link=link):
                    self.assertTrue((folder/link).is_file(), link)


if __name__ == '__main__':
    unittest.main()
