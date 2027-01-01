"""Reproduce collar gaps and rear-panel breakthrough in the actual Windows player."""
from test_player import ROOT,EXE,DATA,hashes
import subprocess,os,re,unittest,json
from datetime import datetime
from PIL import Image
import numpy as np
base=ROOT/'Verification/Fit17'
out=base/datetime.now().strftime('poses-%Y%m%d-%H%M%S')
class Fit(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        global out
        if 'HP2_FIT_FRAMES' in os.environ:
            out=ROOT/os.environ['HP2_FIT_FRAMES']
        else:
            out.mkdir(parents=True)
            print(out,flush=True)
            (out/'version.json').write_text(json.dumps(hashes()))
            subprocess.run([str(EXE),'-screen-fullscreen','0','-screen-width','800','-screen-height','600',
                '-logFile',str(out/'player.log'),'--school-preview',str(out),'--fit-audit','--config-dir',str(out/'config')],
                cwd=EXE.parent,env=dict(os.environ,HP2_CAMPAIGN_SAVE_DIR=str(out/'profile')),timeout=240,check=True)
            if hashes()!=json.loads((out/'version.json').read_text()):raise RuntimeError('Player changed during capture')
        log=(out/'player.log').read_text(errors='replace')
        cls.jobs=re.findall(r'^FIT (\w+) (\w+) (16|32)',log,re.M)
        if len(cls.jobs)!=19 or 'errors=0' not in log:raise ValueError(cls.jobs)
        if len({mesh for _,mesh,_ in cls.jobs})!=19 or not {'Ginny','Harry','Ron'}.issubset({name for name,_,_ in cls.jobs}):
            raise ValueError('Incomplete roster')

    def frame(self,name,i):
        with Image.open(out/f'{name}-{i}.png') as im:
            self.assertEqual(im.size,(384,480))
            return np.asarray(im.convert('RGB'),dtype=np.int16)

    def test_neck(self):
        for name,mesh,count in self.jobs:
            for i in (30,31,32):
                im=self.frame(name,i)
                self.assertGreater(im.std(),15)
                if name=='Ginny' and i==31:
                    r,g,b=im.transpose(2,0,1)
                    skin=(r>130)&(r-g>24)&(g>b)
                    width=skin[245:285,119:265].sum(1)
                    print('Ginny throat px',min(width),max(width))
                    self.assertGreater(min(width),94)
                    # A continuous ivory collar must cover the base of the neck.
                    collar=(r>129)&(r-g<33)&(r>b)&(g>b)
                    self.assertTrue((collar[289:348,157:227].sum(0)>6).all())

    def test_train(self):
        for name,mesh,count in self.jobs:
            self.assertEqual(int(count),16 if name in ('TomRiddle','TomRiddleSepia','HagridYoung') else 32)
            samples=[]
            for gait in ((100,200) if count=='32' else (100,)):
                self.assertFalse(np.array_equal(self.frame(name,gait),self.frame(name,gait+12)))
                for i in range(gait,gait+32):
                    rgb=self.frame(name,i)[278:440,66:318]
                    back=self.frame(name,i+200)[278:440,66:318]
                    # Only consider pixels occupied by the rear panel in this pose.
                    mask=back[:,:,1]<80
                    # Drop antialiased outline pixels and the artificial upper
                    # cut of the isolated panel. Check only its solid interior.
                    mask=np.logical_and.reduce([np.roll(mask,k,axis=ax) for ax in (0,1) for k in range(-2,3)])
                    mask &= mask.cumsum(0)>12
                    self.assertGreater(mask.sum(),800)
                    # Trousers, hosiery and leather are warm or neutral. Omit
                    # blue wool at the sawtooth boundary of the isolated mesh.
                    diff=(np.max(abs(back-rgb),axis=2)>6)&(rgb[:,:,0]>=rgb[:,:,2])
                    # A shoe below the near tape may correctly obscure the far
                    # return of the robe in a three-quarter view. Stop at the
                    # visible near tape, never at the expected one (it may break).
                    r,g,b=rgb.transpose(2,0,1)
                    tape=((r>g+20)&(r>b+16))|((g>r+14)&(g>b+5))
                    diff &= tape.cumsum(0)<2
                    if (diff&mask).sum()>=35:
                        view=rgb.copy()
                        view[diff&mask]=(255,0,200)
                        Image.fromarray(view.astype('uint8')).save(out/f'{name}-{i}-diff.png')
                    samples.append((int((diff&mask).sum()),i))
            print(name,sorted(samples,reverse=True)[:4],flush=True)
            with self.subTest(actor=name):self.assertLess(max(samples)[0],35)
if __name__=='__main__':unittest.main(verbosity=2)
