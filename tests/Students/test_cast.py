"""Matched school and faculty shots from the Windows renderer."""
import sys, os, subprocess, re, unittest
from pathlib import Path
from PIL import Image, ImageChops
ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'Verification/CastV15'
class Cast(unittest.TestCase):
    def test_views(self):
        version=os.environ['HP2_CAST_VIEW']
        exe=Path(os.environ['HP2_TEST_PLAYER'])
        folder=OUT/version
        folder.mkdir(exist_ok=True,parents=True)
        args=[str(exe),'-popupwindow','-screen-fullscreen','0','-screen-width','800','-screen-height','600',
              '-logFile',str(folder/'player.log'),'--school-preview',str(folder),'--cast-review','--config-dir',str(folder/'config')]
        if version=='original':args.append('--cast-original')
        result=subprocess.run(args,cwd=exe.parent,timeout=240,env=dict(os.environ,HP2_CAMPAIGN_SAVE_DIR=str(folder/'profile')))
        log=(folder/'player.log').read_text(encoding='utf-8-sig',errors='replace')
        rows=re.findall(r'^PORTRAIT (\w+) (\w+) (True|False)',log,re.M)
        print(folder,len(rows))
        self.assertEqual(result.returncode,0)
        self.assertIn('SCHOOL END count=82 errors=0',log)
        self.assertEqual(len(rows),82)
        if version.startswith('hair'):
            # Behind the jaw we should see the inside of the hair shell.
            # Keep the test below the cheeks and above the shirt collar.
            with Image.open(folder/'Hermione-20.png') as image:
                rgb=image.convert('RGB')
                bg=rgb.getpixel((0,0))
                for side,box in [('left',(134,324,149,347)),('right',(242,324,257,347))]:
                    colors=rgb.crop(box).getcolors(1000)
                    holes=sum(n for n,c in colors if c==bg)
                    hair=sum(n for n,(r,g,b) in colors if r>g>b and r-g>18 and b<100)
                    print(side,'background',holes,'hair',hair)
                    with self.subTest(inside=side):
                        self.assertLess(holes,10)
                        self.assertGreater(hair,290)
        for label,mesh,original in rows:
            self.assertEqual(original=='True',version=='original')
            for side in (0,1,20,21,22):
                with self.subTest(label=label,side=side),Image.open(folder/f'{label}-{side}.png') as frame:
                    self.assertEqual(frame.size,(384,480))
                    self.assertGreater(len(frame.getcolors(200000)),80)
                    if version.startswith('after') and side==22:
                        with Image.open(OUT/'before'/f'{label}-22.png') as old:
                            diff=ImageChops.difference(old.convert('RGB'),frame.convert('RGB')).convert('L')
                            self.assertGreater(sum(diff.histogram()[6:]),50)
if __name__=='__main__':unittest.main(verbosity=2)
