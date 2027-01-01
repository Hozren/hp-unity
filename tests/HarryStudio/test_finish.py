"""Fixed close-up and lighting diagnostics in the Entry Hall."""
import json,sys,unittest,subprocess,os
from pathlib import Path
from PIL import Image,ImageChops
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'LightingTrial'))
import test_light as light

class Finish(unittest.TestCase):
    def test_finish(self):
        light.Trial.setUpClass()
        batch=light.Trial.batch
        config=batch/'config'
        config.mkdir()
        if os.getenv("HP2_TEST_TUNING")=="1":
            sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"Performance"))
            from test_steps import KEYS
            (config/'Game.ini').write_text('[HP2.Performance]\n'+''.join(k+'=True\n' for k in KEYS))
        slot=batch/'start.json'
        world=dict(position=dict(x=-19,y=-6.6,z=-13),rotation=dict(w=1),entries=[])
        slot.write_text(json.dumps(dict(mapPath="Entryhall_hub.unr",state="GState000",currentState="GState000",health=100,world=world)))
        commands=['waitr 1','tp -19 -6.6 -13','waitr .7']
        commands.extend(['hallview -21.65 -6.65 -12.15 -19 -6.9 -13 50','waitr .4','shot portrait'])
        commands.extend(['hallview -20.02 -6.15 -12.83 -19 -6.27 -13 29','waitr .4','shot optics'])
        commands.extend(['hallview -16.3 -5.8 -13 -19 -7.0 -13 42','waitr .4','shot drape'])
        commands.extend(['hallview -17.86 -6.04 -13 -19 -6.23 -13 32','waitr .4','shot crown'])
        for name,z in [('north',-10.4),('south',-15.6)]:
            commands.extend([f'hallview -19 -6.45 {z} -19 -7.0 -13 46','waitr .35','shot '+name,
                'hallcheck 1','waitr .2','shot '+name+'Gloss','hallcheck 9','waitr .2','shot '+name+'Reflection','hallcheck 0'])
        commands.extend(['tp -23 -6.6 -16','waitr .6','shot empty','hallcheck 9','waitr .25','shot emptyReflection','waitr .25','stop'])
        path=batch/'lighting.input'
        path.write_text('\n'.join(commands)+'\n')
        name=batch.name+'-studio'
        folder=batch/name
        classic=os.getenv('HP2_HARRY_CLASSIC')=='1'
        with (batch/'runner.txt').open('w') as f:
            subprocess.run([sys.executable,'tools/run_route.py',name,str(slot),'--input',str(path),
                '--output',str(batch),'--flag=--config-dir','--flag='+str(config),'--flag=--studio-lighting',
                *(['--flag=-classicHarry'] if classic else []),
                '--require-build',light.Trial.stamp,'--width','1280','--height','720','--timeout','120'],
                cwd=light.ROOT,check=True,timeout=150,stdout=f,stderr=subprocess.STDOUT)
        log=(folder/'player.log').read_text(errors='replace')
        self.assertIn('HALL quality shadows=3 bounce=3 shafts=3 reflections=3',log)
        if os.getenv("HP2_TEST_TUNING")=="1": self.assertIn("PERF active=8191",log)
        if classic:self.assertNotRegex(log,r'HarryStudio V1[56]')
        else:self.assertIn('HarryStudio V16',log)
        self.assertIn('DRV CMD stop',log)
        self.assertNotRegex(log,r'Exception:|Shader error|DRV BLOCK|Assertion failed')
        def frame(name):
            with Image.open(folder/(name+'.png')) as im:
                self.assertEqual(im.size,(1280,720))
                return im.convert('RGB').crop((430,0,850,720))
        self.assertGreater(len(frame('portrait').getcolors(1000000)),500)
        self.assertGreater(len(frame('optics').getcolors(1000000)),500)
        if classic:return
        with (batch/'metrics.txt').open('w') as report:
            centre=frame('crown').crop((134,300,286,425))
            warm=sum(n for n,(r,g,b) in centre.getcolors(100000) if r>g*1.35 and r>b*1.3)
            print('Chestnut pixels',warm,file=report)
            self.assertGreater(warm,centre.width*centre.height*.60)
            back=frame('drape').convert('L')
            # Cross-sections of the lower back must show distinct light and dark folds.
            spans=[]
            for y in range(400,500,10):
                row=sorted(back.crop((155,y,265,y+1)).getpixel((i,0)) for i in range(110))
                spans.append(row[99]-row[10])
            print('Back 90-10 contrast',spans,file=report)
            self.assertGreaterEqual(sum(v>=4 for v in spans),7)
            for suffix,threshold,minimum in [('',16,4000),('Reflection',3,50)]:
                diff=ImageChops.difference(frame('south'+suffix),frame('empty'+suffix)).convert('L')
                count=sum(diff.histogram()[threshold:])
                print(suffix,count,minimum,file=report)
                self.assertGreater(count,minimum)
            for side in ('north','south'):
                gloss=frame(side+'Gloss').getchannel('B')
                self.assertGreater(sum(gloss.histogram()[65:]),100)

if __name__=='__main__':unittest.main(verbosity=2)
