"""Exercise the actual pause controls and read saved values back in another process."""
import configparser, json, subprocess, unittest, sys
from datetime import datetime
from PIL import Image,ImageChops,ImageStat
from test_steps import ROOT,EXE,DATA,KEYS

class Options(unittest.TestCase):
    def test_menu(self):
        base=ROOT/'Verification/Tuning'/datetime.now().strftime("menu-%m%d-%H%M%S-%f")
        base.mkdir(parents=True)
        print(base,flush=True)
        slot=base/'start.json'
        slot.write_text(json.dumps(dict(mapPath='Grandstaircase_hub.unr',state='GState020',currentState='GState020',health=100)))
        ini=base/'Game.ini'
        ini.write_text('[WinDrv.WindowsClient]\nEnhancedLighting=True\n[HP2.Performance]\n'+''.join(f'{key}=False\n' for key in KEYS))
        stamp=(DATA/'build-time.txt').read_text().strip()
        for initial in (False,True):
            name=base.name+('-disable' if initial else '-enable')
            cmds=['waitr .6','pause','waitr .3','settings sound','waitr .3','hover 0 0']
            def press(key):
                cmds.extend(['frontkey '+key,'waitr .08'])
            for i in range(3): press('Tab')
            press('Return')
            for page,n in enumerate([7,6]):
                cmds+=['waitr .2','shot before'+str(page),'waitr .2']
                for i in range(n):
                    press('Return')
                    press('Tab')
                cmds+=['waitr .2','shot after'+str(page),'waitr .2']
                if page==0: press('Return')
            cmds+=['pause','waitr .2','stop']
            route=base/(name+'.input')
            route.write_text('\n'.join(cmds)+'\n')
            with (base/(name+'.txt')).open('w') as out:
                subprocess.run([sys.executable,'tools/run_route.py',name,str(slot),'--exe',str(EXE),
                    '--input',str(route),'--output',str(base),'--flag=--config-dir','--flag='+str(base),
                    '--require-build',stamp,'--width','1920','--height','1080','--timeout','65'],cwd=ROOT,
                    stdout=out,stderr=subprocess.STDOUT,check=True,timeout=85)
            folder=base/name
            log=(folder/'player.log').read_text(errors='replace')
            self.assertIn('PERF active='+str(8191 if initial else 0),log)
            self.assertNotRegex(log,'Exception:|Shader error|DRV BLOCK')
            settings=configparser.ConfigParser(strict=False)
            settings.read(ini,encoding='utf-8-sig')
            for key in KEYS:
                self.assertIn('focus=perf-'+key,log)
                self.assertEqual(settings.getboolean('HP2.Performance',key),not initial)
            for page,n in enumerate([7,6]):
                a,b=[Image.open(folder/(p+str(page)+'.png')).convert('RGB') for p in ('before','after')]
                self.assertEqual(a.size,(1920,1080))
                for i in range(n):
                    y=round((211+i*40)*1.8)
                    delta=ImageChops.difference(a,b).crop((548,y,586,y+42))
                    self.assertGreater(max(ImageStat.Stat(delta).mean),6,(i,page))
                b.thumbnail((960,540))
                b.save(base/(name+str(page)+'.png'))
        (base/'passed').touch()
if __name__=='__main__':unittest.main(verbosity=2)
