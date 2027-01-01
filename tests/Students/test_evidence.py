"""Check animation samples and real-map routing of the latest two runs."""
import unittest, re, json, csv
from pathlib import Path
from PIL import Image,ImageChops
from test_player import ROOT,DATA,hashes

OUT=ROOT/'Verification/Students'
class Evidence(unittest.TestCase):
    def test_motion(self):
        runs=sorted(OUT.glob('cast-*/version.json'))[-2:]
        self.assertEqual(len(runs),2)
        for version in runs:
            self.assertEqual(json.loads(version.read_text()),dict(stamp=(DATA/'build-time.txt').read_text().strip(),**hashes()))
            folder=version.parent
            log=(folder/'player.log').read_text(encoding='utf-8-sig')
            with (folder/'students.csv').open() as f:
                names={row['class'] for row in csv.DictReader(f)}
            self.assertEqual(len(names),71)
            clips=re.findall(r'^MOTION (\w+) (\S+) (\S+)',log,re.M)
            self.assertEqual({name for name,_,_ in clips},names-{'HermioneInfimary'})
            for name,clip,delta in clips:
                with self.subTest(run=folder.name,name=name,clip=clip):
                    self.assertGreater(float(delta),.001)
                    with Image.open(folder/(name+'-2.png')) as a, Image.open(folder/(name+'-3.png')) as b:
                        self.assertIsNotNone(ImageChops.difference(a,b).getbbox())
            # The original V inversion puts black hair / robe pixels over faces.
            for name in ('Ron','Hermione','FredWeasley','Ginny','Crabbe','Percy'):
                with self.subTest(face=name,run=folder.name):
                    with Image.open(folder/(name+'-0.png')) as shot:
                        face=shot.convert('RGB').crop((178,77,206,104))
                        pixels=face.get_flattened_data() if hasattr(face,'get_flattened_data') else face.getdata()
                        warm=sum(r>125 and r>g*1.08 and g>b*1.04 for r,g,b in pixels)
                        print(name,warm)
                        self.assertGreater(warm,225)
            print(folder.name,len(names),len(clips))

    def test_knees(self):
        # In phase 0 both knees used to poke through at mid-skirt.
        for folder in sorted(OUT.glob('cast-*/version.json'))[-2:]:
            for name in ('Hermione','Ginny','GFemGry1','GFemGry2'):
                with self.subTest(run=folder.parent.name,actor=name):
                    with Image.open(folder.parent/(name+'-16.png')) as shot:
                        crop=shot.convert('RGB').crop((142,300,242,331))
                        pixels=crop.get_flattened_data() if hasattr(crop,'get_flattened_data') else crop.getdata()
                        visible=sum(39<r<90 and 4<r-g<16 and g>=b and r-b>=8 for r,g,b in pixels)
                        print(name,'mid-panel tights pixels',visible)
                        self.assertLess(visible,100)

    def test_route(self):
        runs=sorted((ROOT/'Verification/Routes').glob('studio-*-walk/player.log'))[-2:]
        self.assertEqual(len(runs),2)
        for p in runs:
            text=p.read_text(encoding='utf-8-sig')
            self.assertIn((DATA/'build-time.txt').read_text().strip(),text)
            for name,house in [('ron',0),('hermione',0),('Draco',1),('GeorgeWeasley',0),('FredWeasley',0)]:
                self.assertIn(f'SCHOOL fitted sk{name}Mesh house={house}',text)
            print(p.parent.name,text.count('SCHOOL fitted'))

    def test_docs(self):
        for path in ['README.md','AGENTS.md','Art/Students/README.md','tests/Students/README.md','Verification/Students/README.md']:
            p=ROOT/path
            links=re.findall(r'\]\(([^)]+)\)',p.read_text(encoding='utf8'))
            if p.parent==ROOT:links=[s for s in links if 'Students' in s]
            self.assertTrue(links,path)
            for link in links:self.assertTrue((p.parent/link).is_file(),link)
if __name__=='__main__':unittest.main(verbosity=2)
