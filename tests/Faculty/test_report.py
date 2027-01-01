import unittest, re, json
from test_room import ROOT,DATA,hashes
class Report(unittest.TestCase):
    def test_links(self):
        for path in ('AGENTS.md','README.md','tests/Faculty/README.md','Art/Faculty/README.md','Verification/Faculty/README.md'):
            p=ROOT/path
            links=re.findall(r'\]\(([^)]+)\)',p.read_text(encoding='utf8'))
            if p.parent==ROOT:links=[s for s in links if 'Faculty' in s]
            self.assertTrue(links,path)
            for link in links:self.assertTrue((p.parent/link).is_file(),link)
    def test_launch(self):
        cmd=(ROOT/'Art/Faculty/FacultyRoom.cmd').read_bytes()
        self.assertEqual(cmd,(ROOT/'Builds/Windows/FacultyRoom.cmd').read_bytes())
        self.assertIn(b'--faculty-room',cmd)
        self.assertIn(b'--game-data "%~dp0..\\..\\GameData"',cmd)
        self.assertNotIn(b'--faculty-qa',cmd)
        out=ROOT/'Verification/Faculty'
        stamp=(DATA/'build-time.txt').read_text().strip()
        versions=sorted(out.glob('room-*/version.json'))[-2:]
        self.assertEqual(len(versions),2)
        report=(out/'README.md').read_text(encoding='utf8')
        for version in versions:
            self.assertIn(version.parent.name,report)
            self.assertEqual(json.loads(version.read_text()),dict(stamp=stamp,**hashes()))
        for value in hashes().values():self.assertIn(value,report)
if __name__=='__main__':unittest.main(verbosity=2)
