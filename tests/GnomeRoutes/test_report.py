"""Validate checked-in evidence separately from creating new game runs."""
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]
REPORT = ROOT/'Verification/Gnomes'


class Report(unittest.TestCase):
    def test_links(self):
        for folder in (ROOT/'tests/GnomeRoutes', ROOT/'tests/Gnome.Tests',REPORT):
            links = re.findall(r'\]\(([^)]+)\)',(folder/'README.md').read_text(encoding='utf-8-sig'))
            self.assertTrue(links,folder)
            for link in links:
                self.assertTrue((folder/link).is_file(),link)

    def test_recorded_runs(self):
        report = (REPORT/'README.md').read_text(encoding='utf-8-sig')
        stamp = re.search(r'Campaign build (.+)',report)[1].strip()
        groups = re.findall(r'\[(test\w+\.txt)\]\(\1\)',report)
        self.assertEqual(len(groups),3)
        for group in groups:
            summary = (REPORT/group).read_text(errors='replace')
            self.assertTrue(summary.rstrip().endswith('OK'),group)
            runs = re.findall(r'Verification[\\/]Routes[\\/](gnome-[^\r\n]+)',summary)
            self.assertEqual(len(runs),{'test7a.txt':7,'test7b.txt':10,'test8b.txt':17}[group])
            totals = {}
            for run in runs:
                folder = ROOT/'Verification/Routes'/run
                self.assertEqual((folder/'exit.txt').read_text().strip(),'0',run)
                self.assertEqual((folder/'build.txt').read_text().strip(),'Campaign build '+stamp,run)
                log = (folder/'player.log').read_text(errors='replace')
                self.assertTrue('MECH CMD stop' in log,run)
                if run.endswith(('test_greenhouse','test_forest','test_diffindo','test_grounds','test_goyle')):
                    drops = re.findall(r'Gnome ate GNOME\d+ Horklumps\d+ beans=([12])',log)
                    self.assertTrue(drops,run)
                    totals[run.split('-')[3]] = (len(drops),sum(map(int,drops)))
            if totals:
                self.assertEqual(len(totals),5)
                print(group,'(mushrooms, beans)',totals)


if __name__ == '__main__':
    unittest.main()
