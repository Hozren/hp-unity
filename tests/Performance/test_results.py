"""Audit P4 through P7 using the exact player on disk. Build a self-contained chart."""
from pathlib import Path
from PIL import Image,ImageStat,ImageChops
import csv,hashlib,json,math,re,statistics,unittest
from test_steps import ROOT,DATA,EXE,KEYS
from test_tuning import OUT
LABELS=['Всё выключено','Кэш материалов','Обновление теней','Объединение теней','Пространственный индекс',
        'Инстансинг теней','Hi-Z','Отсечение света','Jobs + Burst','Подготовленные карты','Кэш моделей',
        'Скиннинг на GPU','LOD','Текстуры по видимости','Всё включено','По умолчанию']
MASKS=[0]+[1<<i for i in range(len(KEYS))]+[8191,1095]

class Measurements(unittest.TestCase):
    def test_coverage(self):
        version=(DATA/'build-time.txt').read_text().strip()
        folders=[p.parent for p in sorted(OUT.glob('suite-*/build.txt')) if p.read_text().strip()==version]
        lines=['# Проверки Windows', '', version, '', '| Тест | Первый запуск | Второй запуск |','|---|---|---|']
        for label in ['defaults','revisit','settings','finish','soft','views','test_light',
                      'test_quality','test_switches','test_grand_details','test_local_shadows','test_bounce','maps','modeCache','stairs']:
            cases=[p for p in folders if (p/(label+'.txt')).exists()]
            self.assertGreaterEqual(len(cases),2,label)
            for folder in cases[-2:]:
                self.assertTrue((folder/(label+'.ok')).is_file(),folder)
                output=(folder/(label+'.txt')).read_text(errors='replace')
                self.assertIn('OK',output)
                if label=='maps':
                    expected={p.stem for p in (ROOT/'GameData/Maps').glob('*.unr')
                              if p.stem not in {'Entry','startup','Credits'}}
                    found={row.split()[0] for row in output.splitlines() if row.strip() and row.split()[0] in expected}
                    self.assertEqual(found,expected)
                    print('Maps',len(found),folder.name)
            links=' | '.join(f'[Журнал]({folder.name}/{label}.txt)' for folder in cases[-2:])
            lines.append(f'| {label} | {links} |')
        (OUT/'checks.md').write_text('\n'.join(lines)+'\n',encoding='utf-8')

    def test_values(self):
        version=(DATA/'build-time.txt').read_text().strip()
        digest={p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in [EXE,DATA/'Managed/Assembly-CSharp.dll',DATA/'resources.assets']}
        runs=[]
        rows=[]
        for mask,label in zip(MASKS,LABELS,strict=True):
            pattern='../Performance/final-*/version.json' if mask==1095 else f'releasem{mask}-*/version.json'
            cases=[f.parent for f in sorted(OUT.glob(pattern)) if json.loads(f.read_text())['build']==version]
            self.assertGreaterEqual(len(cases),2,label)
            pair=[]
            for case in cases[-2:]:
                self.assertTrue((case/'passed').is_file(),case)
                self.assertEqual(json.loads((case/'version.json').read_text()),dict(build=version,**digest))
                metrics=json.loads((case/'result.json').read_text())
                log=(case/case.name/'player.log').read_text(errors='replace')
                self.assertEqual(set(re.findall(r'PERF active=(\d+)',log)),{str(mask)})
                seen=set(re.findall('PERF used=([A-Za-z0-9]+)',log))
                features=dict(mask=mask,used=seen) if mask==1095 else json.loads((case/'features.json').read_text())
                self.assertEqual(set(features['used']),seen)
                if mask==8191:
                    self.assertEqual(set(re.findall('PERF used=([A-Za-z0-9]+)',log.split('PERF active=8191')[-1])),set(KEYS))
                self.assertEqual(features['mask'],mask)
                self.assertEqual(set(features['used']),{k for i,k in enumerate(KEYS) if (1<<i)&mask})
                self.assertNotRegex(log,r'Exception:|Shader error|Assertion failed|Invalid pass|out of bounds|Failed to create')
                self.assertIn("DRV MAP Entryhall_hub",log)
                with (case/'0.csv').open(encoding='utf-8-sig') as f:
                    frames=list(csv.DictReader(f))
                times=sorted(float(f['ms']) for f in frames)
                self.assertAlmostEqual(1000/statistics.mean(times),metrics['fps'],delta=.006)
                self.assertGreater(metrics['fps'],30)
                self.assertLess(metrics['travel'],10)
                self.assertLess(metrics['p95'],34)
                self.assertAlmostEqual(times[math.ceil(len(times)*.95)-1],metrics['p95'],delta=.006)
                frame=Image.open(case/case.name/'stair.png').convert('RGB')
                reference=Image.open(Path(__file__).with_name('native.png')).convert('RGB')
                self.assertEqual(frame.size,(1920,1080))
                diff=ImageChops.difference(frame,reference)
                detail=dict(mae=max(ImageStat.Stat(diff).mean),changed=sum(diff.convert('L').histogram()[12:]))
                if mask!=1095:self.assertEqual(detail,json.loads((case/'detail.json').read_text()))
                self.assertLess(detail['mae'],.15)
                self.assertLess(detail['changed'],2000)
                for name in ['prepare','draws','faces']:
                    metrics[name]=round(statistics.mean(float(f[name]) for f in frames),2)
                metrics.update(detail,mask=mask,label=label,folder=case.relative_to(OUT).as_posix())
                pair.append(metrics)
                runs.append(metrics)
            def both(k):return ' / '.join(str(x[k]) for x in pair)
            links=' · '.join(f"[{i+1}]({x['folder']}/{x['run']}/player.log)" for i,x in enumerate(pair))
            rows.append(f"| {label} | {both('fps')} | {both('p95')} | {both('travel')} | {both('changed')} | {links} |")
            print(mask,both('fps'),both('draws'),both('changed'))
        self.assertLess(runs[6]['draws'],runs[0]['draws']*.6)
        self.assertLess(runs[7]['draws'],runs[1]['draws']*.6)
        with (OUT/'measurements.csv').open('w',encoding='utf-8-sig',newline='') as f:
            writer=csv.DictWriter(f,fieldnames=list(runs[0]))
            writer.writeheader()
            writer.writerows(runs)
        page=Path(__file__).with_name('tuning.html.in').read_text(encoding='utf-8').replace('@@DATA@@',json.dumps(runs))
        (OUT/'index.html').write_text(page,encoding='utf-8')
        (OUT/'runs.md').write_text('# Отдельные переключатели и совместный запуск\n\n'+version+
            '\n\n[График](index.html) · [Все показатели](measurements.csv)\n\n'+
            '| Режим | FPS | P95, мс | Переход, с | Пиксели | Журналы |\n|---|---|---|---|---|---|\n'+'\n'.join(rows)+
            '\n\n'+ '\n\n'.join(f'{file} SHA-256 `{value}`' for file,value in digest.items())+'\n',encoding='utf-8')
    def test_verified_links(self):
        checked=0
        for path in [ROOT/'README.md',ROOT/'AGENTS.md',ROOT/'tests/CampaignLighting/README.md',Path(__file__).with_name('README.md'),
                     Path(__file__).with_name('Tuning.md'),OUT/'README.md',OUT/'runs.md',OUT/'checks.md']:
            for link in re.findall(r'\]\(([^)]+)\)',path.read_text(encoding='utf-8')):
                if '://' in link or link.startswith('#'):continue
                target=path.parent/link.split('#')[0].replace('%20',' ')
                with self.subTest(page=path.name,link=link):
                    self.assertTrue(target.exists(),target)
                checked+=1
        self.assertGreater(checked,60)
        print('Links',checked)
if __name__=='__main__':unittest.main(verbosity=2)
