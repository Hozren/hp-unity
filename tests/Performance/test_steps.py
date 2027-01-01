"""Windows 1080p high preset, isolated campaign profile, fixed staircase view and real portal."""
import csv,json,hashlib,math,re,statistics,subprocess,sys,time,unittest,os
from datetime import datetime
from pathlib import Path
from PIL import Image,ImageChops,ImageStat
ROOT=Path(__file__).resolve().parents[2]
EXE=Path(os.getenv('HP2_TEST_PLAYER',ROOT/'Builds/Windows/Campaign.exe'))
DATA=EXE.parent/'Campaign_Data'
OUT=ROOT/'Verification/Performance'
KEYS=["MaterialCache","ShadowEvents","ShadowMerge","SpatialIndex","Instancing","HiZ","LightCull","GeometryJobs","CompiledMaps","ModelCache","GpuSkin","MeshLod","TextureStream"]
mask=int(os.getenv("HP2_MASK","-1"))
if mask>=0: OUT=ROOT/'Verification/Tuning'
stage=os.environ.get('HP2_STEP','final')
class Step(unittest.TestCase):
    def test_route(self):
        name=stage+'-'+datetime.now().strftime('%m%d-%H%M%S-%f')
        case=OUT/name
        case.mkdir(parents=True)
        print(case,flush=True)
        stamp=(DATA/'build-time.txt').read_text().strip()
        hashes={p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in (EXE,DATA/'Managed/Assembly-CSharp.dll',DATA/'resources.assets')}
        (case/'version.json').write_text(json.dumps(dict(build=stamp,**hashes),indent=2))
        (case/'Game.ini').write_text('[WinDrv.WindowsClient]\nEnhancedLighting=True\nShadowQuality=3\nBounceQuality=3\nShaftQuality=3\nReflectionQuality=3\n')
        if mask>=0:
            with (case/'Game.ini').open('a') as ini:
                ini.write('[HP2.Performance]\n')
                for i,key in enumerate(KEYS):
                    ini.write(f'{key}={bool(mask & (1<<i))}\n')
        slot=case/'start.json'
        slot.write_text(json.dumps(dict(mapPath='Grandstaircase_hub.unr',state='GState020',currentState='GState020',health=100)))
        route=case/'commands.input'
        route.write_text("""waitr 1
hallview -146 15 -17 -143 20 -5 63
shadowbench high 0 2 5
shot stair
waitr .3
tp -117.08 17.40 -12.22
waitr .5
hold -115.15 17.40 -15.95
waitmap Entryhall_hub 70
waitr 1
hallview -21.65 -6.65 -12.15 -19 -6.9 -13 50
waitr .6
shot hall
waitr .3
stop
""")
        log=case/name/'player.log'
        with (case/'launch.txt').open('w') as out:
            proc=subprocess.Popen([sys.executable,'tools/run_route.py',name,str(slot),'--exe',str(EXE),'--input',str(route),'--output',str(case),
                '--flag=--config-dir','--flag='+str(case),'--require-build',stamp,'--width','1920','--height','1080','--timeout','95'],cwd=ROOT,stdout=out,stderr=subprocess.STDOUT)
            start=time.monotonic()
            events=[]
            while proc.poll() is None:
                if log.exists():
                    lines=re.findall('Map loading screen (?:shown|hidden)',log.read_text(errors='replace'))
                    for event in lines[len(events):]:
                        events.append((event,round(time.monotonic()-start,3)))
                        print(events[-1],flush=True)
                time.sleep(.04)
        text=log.read_text(errors='replace')
        self.assertIn("BENCH 0 high 1920x1080 cameras=1 vsync=0 profile=1",text)
        with (case/'0.csv').open(encoding='utf-8-sig') as stream:
            times=sorted(float(row['ms']) for row in csv.DictReader(stream))
        self.assertGreater(sum(times),4990)
        result=dict(stage=stage,run=name,stamp=stamp,fps=round(1000/statistics.mean(times),2),
                    p95=round(times[math.ceil(len(times)*.95)-1],2),low1=round(1000/statistics.mean(times[-math.ceil(len(times)*.01):]),2),
                    load=round(events[1][1]-events[0][1],3) if len(events)>=2 else None,
                    travel=round(events[3][1]-events[2][1],3) if len(events)>=4 else None)
        print(result,flush=True)
        (case/'result.json').write_text(json.dumps(result,indent=2))
        self.assertEqual(proc.returncode,0)
        self.assertNotRegex(text,'Exception:|Shader error|DRV MAP TIMEOUT|DRV BLOCK|Travel via .* failed')
        self.assertIn('DRV MAP Entryhall_hub',text)
        self.assertIsNotNone(result['travel'])
        mode=os.getenv('HP2_TEST_SCALE')
        if mode:
            self.assertIn('BENCH post scale=0.80 mode='+mode,text)
            if mode=='fsr':
                self.assertIn('BENCH FSR1 supported=True EASU RCAS',text)
        if stage=='final':
            self.assertIn('Travel prepared nearby map Entryhall_hub.unr',text)
            self.assertLess(result['travel'],10)
            self.assertLess(result['p95'],30)
            self.assertGreater(result['fps'],50)
        for shot in ['stair','hall']:
            image=Image.open(case/name/(shot+'.png')).convert('RGB')
            self.assertEqual(image.size,(1920,1080))
            self.assertGreater(max(ImageStat.Stat(image).stddev),8)
            image.thumbnail((640,360))
            image.save(case/(shot+'.png'))
            ref=Path(__file__).parent/(shot+'.png')
            self.assertTrue(ref.is_file())
            if ref.exists():
                diff=ImageStat.Stat(ImageChops.difference(image,Image.open(ref).convert('RGB')))
                print(shot,'MAE',diff.mean)
                self.assertLess(max(diff.mean),6)
        if mask>=0:
            active=re.findall('PERF active=([0-9]+)',text)
            used=set(re.findall('PERF used=([A-Za-z0-9]+)',text))
            required={key for i,key in enumerate(KEYS) if mask & (1<<i)}
            print('features',sorted(used))
            (case/'features.json').write_text(json.dumps(dict(mask=mask,used=sorted(used))))
            self.assertGreaterEqual(len(active),2)
            self.assertEqual(set(active),{str(mask)})
            self.assertEqual(used,required)
            ref=Image.open(Path(__file__).with_name('native.png')).convert('RGB')
            full=Image.open(case/name/'stair.png').convert('RGB')
            error=ImageChops.difference(full,ref)
            changed=sum(error.convert('L').histogram()[12:])
            mae=max(ImageStat.Stat(error).mean)
            print("native",mae,changed)
            (case/'detail.json').write_text(json.dumps(dict(mae=mae,changed=changed)))
            self.assertLess(mae,.15)
            self.assertLess(changed,2000)
        (case/'passed').touch()
if __name__=='__main__':unittest.main(verbosity=2)
