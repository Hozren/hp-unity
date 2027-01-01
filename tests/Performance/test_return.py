"""Load a real neighbouring map and revisit the staircase with the resident model cache."""
import json,subprocess,sys,unittest
from datetime import datetime
from PIL import Image,ImageChops,ImageStat
from test_steps import ROOT,EXE,DATA,KEYS
from test_tuning import OUT

class Return(unittest.TestCase):
    def test_revisit(self):
        stamp=(DATA/'build-time.txt').read_text().strip()
        name=datetime.now().strftime('return-%m%d-%H%M%S-%f')
        case=OUT/name
        case.mkdir()
        print(case,flush=True)
        (case/'Game.ini').write_text('[WinDrv.WindowsClient]\nEnhancedLighting=True\n[HP2.Performance]\n'+''.join(k+'=True\n' for k in KEYS))
        slot=case/'start.json'
        slot.write_text(json.dumps(dict(mapPath='Grandstaircase_hub.unr',state='GState020',currentState='GState020',health=100)))
        route=case/'route.input'
        route.write_text("""waitr 1
hallview -146 15 -17 -143 20 -5 63
waitr .5
shot first
waitr .4
tp -117.08 17.40 -12.22
waitr .5
hold -115.15 17.40 -15.95
waitmap Entryhall_hub 40
waitr 2
trigger ChangeLevelGStaircase
waitmap Grandstaircase_hub 40
waitr 1
hallview -146 15 -17 -143 20 -5 63
waitr .5
shot return
waitr .4
stop
""")
        with (case/'launch.txt').open('w') as out:
            subprocess.run([sys.executable,'tools/run_route.py',name,str(slot),'--exe',str(EXE),
                '--input',str(route),'--output',str(case),'--flag=--config-dir','--flag='+str(case),
                '--require-build',stamp,'--width','1920','--height','1080','--timeout','115'],cwd=ROOT,
                stdout=out,stderr=subprocess.STDOUT,check=True,timeout=130)
        folder=case/name
        log=(folder/'player.log').read_text(errors='replace')
        self.assertNotRegex(log,'Exception:|Shader error|DRV BLOCK|DRV MAP TIMEOUT')
        self.assertIn('DRV MAP Grandstaircase_hub',log)
        self.assertIn('PERF model cache reused',log.split('DRV MAP Entryhall_hub')[-1])
        self.assertGreaterEqual(log.count('PERF used=CompiledMaps'),3)
        a,b=[Image.open(folder/(k+'.png')).convert('RGB') for k in ('first','return')]
        self.assertGreater(max(ImageStat.Stat(b).stddev),8)
        err=max(ImageStat.Stat(ImageChops.difference(a,b)).mean)
        print('MAE',err,'Reused',log.count('PERF model cache reused'))
        self.assertLess(err,1)
        (case/'passed').touch()
if __name__=='__main__':unittest.main(verbosity=2)
