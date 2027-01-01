"""Camera regression in real campaign maps. Run from hp2_campaign."""
import hashlib,os,subprocess,unittest,re
from pathlib import Path
import numpy as np
from datetime import datetime
from PIL import Image, ImageStat
from test_inventory import ROOT, INV, OLD,rows
from test_quality import contact
from collections import defaultdict

EXE = Path(os.environ.get('HP2_TEST_PLAYER', ROOT/'Builds/Windows/Campaign.exe')).resolve()
DATA = EXE.parent/'Campaign_Data'
STAMP = (DATA/'build-time.txt').read_text(encoding='utf-8-sig').strip()

def camera(center,normal,distance):
    xyz = [a+distance*b for a,b in zip(center,normal)]+center
    return 'cam '+' '.join('%.4f'%v for v in xyz)+' 45'

class Player(unittest.TestCase):
    def test_maps(self):
        OUT = ROOT/'Verification/PortraitRestoration'/datetime.now().strftime('%Y%m%d-%H%M%S-%f')
        OUT.mkdir(parents=True)
        print(OUT,STAMP,flush=True)
        paths = [EXE,DATA/'Managed/Assembly-CSharp.dll',DATA/'resources.assets',*sorted((ROOT/'GameData/TexturesHD').glob('*.partPortraits.utx'))]
        with (OUT/'build.txt').open('w') as f:
            print(STAMP,file=f)
            for p in paths:
                with p.open('rb') as stream:
                    print(p.name,hashlib.file_digest(stream,'sha256').hexdigest(),file=f)
        removed = {p['placement_id'] for p in rows(OLD/'panels.csv')}
        cases = defaultdict(list)
        for p in rows(INV/'placements.csv'):
            if p['id'] not in removed:
                cases[p['map']].append(p)
        self.assertEqual(len(cases),10)
        images = []
        loaded=set()
        for name,ps in sorted(cases.items(),key=lambda item:item[0]!='Ch6WizardCard'):
            with self.subTest(map=name):
                folder=OUT/name
                folder.mkdir()
                commands=['wait 1']
                if name=='Ch6WizardCard':
                    # Avoid the exit trigger next to the default spawn point.
                    commands = ['tp -105.664 42 31.16','wait 3']
                shots={}
                if name=='Grandstaircase_hub':
                    for e in rows(OLD/'runtime_entries.csv'):
                        if int(e['surface']) in (885,886,887,888,880,911,914,923,902):
                            center,normal = [list(map(float,e[k].strip('()').split(','))) for k in ('center','normal')]
                            shots[e['resource']]=camera(center,normal,float(e['height_m'])*1.26)
                else:
                    p=next(p for p in ps if p['normal_uu'] and p['center_unity_m'] and
                           (name!='Ch7Gryffindor' or p['surface']=='2823'))
                    x,y,z=map(float,p['normal_uu'].split())
                    center=list(map(float,p['center_unity_m'].split()))
                    shots[name]=camera(center,[y,z,x],8.5 if name=='Ch1Rictusempra' else 4.6)
                    if name=='Ch2Skurge':
                        shots['Mover46']=camera([16.256,-3.2512,3.1496],[0,0,-1],4.4)
                for key,view in shots.items():
                    commands.extend([view,'wait 0.3','shot '+key,'wait 0.3'])
                route = folder/'route.input'
                (folder/'commands.txt').write_text('\n'.join(commands+['stop','']))
                route.write_text('\n'.join(commands+['stop','']))
                log=folder/'player.log'
                cmd=[str(EXE),'--game-data',str(ROOT/'GameData'),'--map',str(ROOT/'GameData/Maps'/(name+'.unr')),'--play-map','--game-state','GState000','--verify-scenes','--verify-npc-ground','-screen-fullscreen','0','-screen-width','1280','-screen-height','720','-logFile',str(log)]
                subprocess.run(cmd,env=dict(os.environ,HERB_QA_FILE=str(route),HP2_CAMPAIGN_SAVE_DIR=str(folder),HP2_HD_TEXTURES='1'),check=True,timeout=85)
                txt=log.read_text(encoding='utf8',errors='replace')
                loads={k.replace('/','.').lower():int(w) for k,w in re.findall(r'^HDTEX (\S+) (?:opaque|masked) (\d+)x',txt,re.M)}
                expected={p['texture'].lower() for p in ps}
                found={n:loads[n] for n in expected if n in loads}
                print(name,len(shots),found,'missing',expected-set(found),flush=True)
                (folder/'loads.txt').write_text(str(found))
                self.assertTrue(STAMP in txt,name)
                self.assertTrue('DRV CMD stop ' in txt,name)
                if name=='Ch6WizardCard':
                    self.assertFalse('Map loading screen shown' in txt,name)
                self.assertNotRegex(txt,r'Exception:|HDTEX .*failed|Assertion failed|PORTRAIT_OVERRIDE missing')
                if name=='Grandstaircase_hub':
                    self.assertIn('panels=67 portraits=196',txt)
                    self.assertIn('surfaces=67',txt)
                self.assertTrue(found,name)
                loaded.update(found)
                self.assertGreaterEqual(min(found.values()),512)
                for key in shots:
                    path=folder/(key+'.png')
                    images.append(path)
                    with Image.open(path) as im:
                        self.assertEqual(im.size,(1280,720))
                        self.assertGreater(ImageStat.Stat(im.crop((420,140,860,580)).convert('L')).stddev[0],3,key)
                        if key in ('GRS_885','GRS_886','GRS_887'):
                            # Front view, 45 degrees at 1.26 panel heights.
                            # Compare the repaired face itself against the independent art sheet.
                            tile={'GRS_885':0,'GRS_886':1,'GRS_887':2}[key]
                            x,y=512*(tile%2),512*(tile//2)
                            with Image.open(INV/'Restoration/academy1.png') as sheet:
                                ref=sheet.crop((x,y,x+512,y+512)).convert('L').resize((64,64))
                            top=394 if tile==0 else 49
                            actual=im.crop((329,top,605,top+276)).convert('L').resize((64,64))
                            correlation=np.corrcoef(np.asarray(actual).flatten(),np.asarray(ref).flatten())[0,1]
                            print(key,'correlation',correlation,flush=True)
                            self.assertGreater(correlation,.7,key)
        contact(images,OUT/'shots.jpg')
        expected={p['texture'].lower() for ps in cases.values() for p in ps}
        self.assertEqual(loaded,expected)

if __name__=='__main__':
    unittest.main()

