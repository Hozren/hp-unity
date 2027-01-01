"""Verify archived runs, including build identity, frame samples and relative links."""
import csv,hashlib,json,re,statistics,unittest
from pathlib import Path
HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[1]
OUT=ROOT/'Verification/Performance'
STAGES=['baseline','p0a','p0b','p0cache','p0d','p1a','p1fix','p1b','p2a','p2b','p3','final']

class Evidence(unittest.TestCase):
    def test_report(self):
        report=(OUT/'README.md').read_text(encoding='utf-8')
        rows=[]
        for step in STAGES:
            runs=sorted(OUT.glob(step+'-*/result.json'))
            if step=='final': runs=runs[-2:]
            self.assertEqual(len(runs),1 if step=='baseline' else 2)
            versions=[]
            for file in runs:
                case=file.parent
                r=json.loads(file.read_text())
                self.assertEqual(r['stage'],step)
                self.assertIn(case.name,report)
                self.assertTrue((case/'passed').exists())
                version=json.loads((case/'version.json').read_text())
                self.assertEqual(version['build'],r['stamp'])
                versions.append(version)
                target=case/('run' if step=='baseline' else case.name)
                log=(target/'player.log').read_text(errors='replace')
                self.assertIn('DRV MAP Entryhall_hub',log)
                with (case/'0.csv').open(encoding='utf-8-sig') as raw:
                    times=[float(row['ms']) for row in csv.DictReader(raw)]
                self.assertAlmostEqual(1000/statistics.mean(times),r['fps'],delta=.006)
                self.assertIn(str(r['fps']),report)
                self.assertIn(str(r['travel']),report)
                if step=='final':
                    for path in ('Campaign.exe','Campaign_Data/Managed/Assembly-CSharp.dll','Campaign_Data/resources.assets'):
                        binary=ROOT/'Builds/Windows'/path
                        self.assertEqual(hashlib.sha256(binary.read_bytes()).hexdigest(),version[binary.name])
                    self.assertIn('Travel prepared nearby map Entryhall_hub.unr',log)
                    self.assertNotIn('BENCH post scale=',log)
                    self.assertLess(r['travel'],10)
                    self.assertGreater(r['fps'],50)
                if step=='p3': self.assertIn('FSR1 supported=True',log)
                rows.append(r)
            self.assertEqual(versions[0],versions[-1])
        for stem in ('soft','views'):
            for i in (1,2):
                text=(OUT/f'{stem}-{i}.txt').read_text(encoding='utf-16')
                self.assertIn("OK",text.splitlines())
                directory=ROOT/'Verification/LightingTrial'/Path(text.splitlines()[0]).name
                hashes=(directory/'build.txt').read_text().splitlines()
                self.assertEqual(hashes[0],versions[0]['build'])
                for name in ('Campaign.exe','Assembly-CSharp.dll','resources.assets'):
                    self.assertIn(name+' '+versions[0][name],hashes)
                if stem=='views':
                    for scene in ('Ch6WizardCard','Grounds_hub','Adv11bSecrets'):
                        value=re.search(r'(?m)^'+scene+r' ([\d.]+) ',text)
                        self.assertIsNotNone(value)
                        self.assertIn(value.group(1),report)
        (OUT/'chart.html').write_text((HERE/'chart.html.in').read_text(encoding='utf-8').replace('@@DATA@@',json.dumps(rows)),encoding='utf-8')
        for doc in [OUT/'README.md',HERE/'README.md']:
            for path in re.findall(r'\]\(([^)]+)\)',doc.read_text(encoding='utf-8')):
                if '://' not in path:
                    self.assertTrue((doc.parent/path).is_file(),path)
        self.assertIn('Verification/Performance/README.md',(ROOT/'README.md').read_text(encoding='utf-8'))
if __name__=='__main__': unittest.main(verbosity=2)
