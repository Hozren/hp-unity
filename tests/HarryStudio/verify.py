import hashlib, os, re, subprocess, unittest
from pathlib import Path
from datetime import datetime

root=Path(__file__).resolve().parents[2]
art=root/'Art/HarryStudio'
report=root/'Verification/HarryStudio'
out=report/datetime.now().strftime('%Y%m%d-%H%M%S-%f')
blender=os.getenv('BLENDER_EXE','C:/Program Files/Blender Foundation/Blender 4.5/blender.exe')

class Studio(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        out.mkdir(parents=True)
        print(out)
        with (out/'sha256.txt').open('w',encoding='utf8') as f:
            for folder in (art,Path(__file__).parent,root/'tools/BlenderHP2'):
                for p in sorted(folder.iterdir()):
                    if p.is_file() and '_session_' not in p.name and p.suffix not in ('.rgba','.blend1'):
                        with p.open('rb') as fp:
                            print(hashlib.file_digest(fp,'sha256').hexdigest(),p.relative_to(root),file=f)

    def test_model_sources(self):
        paths=subprocess.check_output(['git','ls-files','--','Art/HarryStudio/*.blend',
            'Art/Faculty/*.blend','Art/Students/*.blend','Verification/*.blend',
            'Verification/*.bytes'],cwd=root,text=True).splitlines()
        self.assertCountEqual(paths,['Art/HarryStudio/Harry_HD_v16.blend',
            'Art/Faculty/Faculty.blend','Art/Students/Students.blend'])
        for path in paths:
            self.assertGreater((root/path).stat().st_size,1024,path)

    def test_docs(self):
        for p in (root/'README.md',root/'AGENTS.md',art/'README.md',Path(__file__).with_name('README.md'),report/'README.md',root/'Verification/HarryGame/README.md',root/'Verification/Drape/README.md',root/'Verification/Drape12/README.md'):
            doc=p.read_text(encoding='utf8')
            links=re.findall(r'\]\(([^)]+)\)',doc)
            if p.parent==root:links=[s for s in links if 'HarryStudio' in s]
            self.assertTrue(links,p)
            for s in links:self.assertTrue((p.parent/s).is_file(),s)
        self.assertIn('python tests/HarryStudio/verify.py',Path(__file__).with_name('README.md').read_text(encoding='utf8'))
        self.assertIn('Harry_HD_v16.blend --python-exit-code 1 -P Art/HarryStudio/export_game.py',(art/'README.md').read_text(encoding='utf8'))

    def check_scene(self,script):
        log=out/(script.stem+'.log')
        with log.open('wb') as fp:
            result=subprocess.run([blender,'--factory-startup','-b',art/'Harry_HD_v16.blend','--python-exit-code','1','-P',script],stdout=fp,stderr=subprocess.STDOUT,timeout=120)
        self.assertEqual(result.returncode,0,log)
        self.assertIn(b'OK',log.read_bytes().splitlines(),log)

    def test_shoulders(self):
        self.check_scene(Path(__file__).with_name('test_shoulders.py'))

    def test_portrait(self):
        self.check_scene(Path(__file__).with_name('test_portrait.py'))

    def test_drape(self):
        self.check_scene(Path(__file__).with_name('test_drape.py'))

    def test_trim(self):
        self.check_scene(Path(__file__).with_name('test_trim.py'))

    def test_shape(self):
        self.check_scene(Path(__file__).with_name('test_hood.py'))

    def test_uniform(self):
        self.check_scene(art/'test_uniform.py')

if __name__=='__main__':
    unittest.main(verbosity=2)
