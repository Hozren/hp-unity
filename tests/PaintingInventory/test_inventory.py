import csv, re, unittest
from collections import Counter
import json
from datetime import datetime
from hashlib import sha256
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
INV = ROOT/'PaintingInventory'
OLD = ROOT/'Verification/PortraitOverhaul'
UNITY = ROOT/'Unity/Assets/Scripts'
OUT = ROOT/'Verification/PaintingInventory'/datetime.now().strftime('%Y%m%d-%H%M%S-%f')


def rows(path):
    with path.open(encoding='utf-8-sig', newline='') as f:
        return list(csv.DictReader(f))


import sys
sys.path.insert(0,str(ROOT/'tools'))
from painting_exports import exports


class Catalogue(unittest.TestCase):
    def test_inventory(self):
        OUT.mkdir()
        files = {*Path(__file__).parent.glob('test_*.py'),ROOT/'tools/painting_exports.py',
                 ROOT/'tools/restore_paintings.py',ROOT/'tools/grand_staircase_frames.py',
                 ROOT/'tools/grand_staircase_portraits.py',*list((INV/'Restoration').glob('*.*'))}
        def read(path):
            files.add(path)
            return rows(path)
        for r in read(INV/'sources.csv'):
            for base in [ROOT/'GameData', ROOT.parent/'hp2_orig']:
                p = base/r['file']
                files.add(p)
                with self.subTest(file=str(p)):
                    self.assertEqual(sha256(p.read_bytes()).hexdigest(), r['original_sha256'])
        code = UNITY/'Preview/GrandStaircasePortraitData.cs'
        files.add(code)
        entries = re.findall(r'new Entry\("(GRS_\d+)", (\d+),',code.read_text())
        panels = read(OLD/'panels.csv')
        self.assertCountEqual(entries, [(p['resource'],p['placement_id'].split('/')[-1]) for p in panels])
        removed = {p['placement_id'] for p in panels}
        placements = read(INV/'placements.csv')
        textures = read(INV/'textures.csv')
        self.assertEqual((len(textures),len(placements)),(102,267))
        self.assertTrue(removed <= {p['id'] for p in placements})
        self.assertEqual({p['texture'] for p in placements},{t['texture'] for t in textures if t['maps']})
        protected = {p['texture'] for p in read(INV/'UniqueAudit/protected_lockhart_panels.csv')}
        hd = {}
        previews = {}
        for package in sorted({t['texture'].split('.')[0] for t in textures}):
            for path in (ROOT/'GameData/TexturesHD').glob(package+'*.utx'):
                if path.stem.lower().split('.')[0] == package.lower():
                    files.add(path)
                    if path.name.endswith('.partPortraits.utx'):
                        for name, image in exports(path,decode=True):
                            if not name.endswith('_m'):
                                previews[package.lower()+'.'+name]=image
                    for name, size in exports(path):
                        key = package.lower()+'.'+name
                        if key not in hd or path.name.endswith('.partPortraits.utx'):
                            hd[key] = size
        self.assertTrue(hd)
        def check(path,size,digest=None):
            files.add(path)
            with Image.open(path) as im:
                self.assertEqual('%dx%d'%im.size,size,str(path))
                if digest:
                    self.assertEqual(sha256((b'' if path.parent.name=='png' else (size+':RGBA:').encode())+im.convert('RGBA').tobytes()).hexdigest(),digest,str(path))
        data = []
        def add(group,name,size,where,extra,path,other=None):
            data.append(dict(group=group,name=name,size=size,location=where,notes=extra,
                             image=path.relative_to(ROOT).as_posix(),panel=other.relative_to(ROOT).as_posix() if other else ''))
        for t in textures:
            name = t['texture']
            path = INV/t['png']
            size = t['width_px']+'x'+t['height_px']
            check(path,size,t['rgba_sha256'])
            active = [p for p in placements if p['texture']==name and p['id'] not in removed]
            where = ' | '.join(sorted({p['map']+' '+p['actor'] for p in active}))
            group = ('Локонс' if name in protected else 'Карты') if active else ('Архив' if t['maps'] else 'Запас')
            variants = ' '.join(s+hd[name.lower()+s] for s in ('','_m') if name.lower()+s in hd)
            add(group,name,size,where or t['maps'],t['kind']+' · '+t['roles']+' · HD '+(variants or '—'),path)
            if name.lower() in previews:
                preview=OUT/(name+'.png')
                previews[name.lower()].save(preview)
                data[-1]['master']=preview.relative_to(ROOT).as_posix()
        self.assertEqual(len(previews),43)
        art = read(OLD/'artworks.csv')
        self.assertEqual(len(set(a['clean_file'] for a in art)),196)
        self.assertEqual(Counter(a['resource'] for a in art),Counter({p['resource']:int(p['new_portraits']) for p in panels}))
        def panel(name):
            return UNITY/'Player/Resources/Portraits/GrandStaircase'/(name+'.png')
        for p in panels:
            check(panel(p['resource']),p['canvas_px'])
        for a in art:
            path = INV/('CleanPortraitsUpscaled' if a['upscaled']=='yes' else 'CleanPortraits')/a['clean_file']
            check(path,a['size_px'],a['rgba_sha256'])
            short = min(map(int,a['clean_size_px'].split('x')))
            group = 'Апскейл' if a['upscaled']=='yes' else 'До 64' if short<=64 else '65–96' if short<=96 else 'От 97'
            master = INV/a['display_file']
            check(master,a['display_size'],a['display_sha256'])
            add(group,path.stem,a['clean_size_px'],a['resource'],(a['replacement'] or a['group'])+' · '+a['display_size'],path,panel(a['resource']))
            data[-1].update(master=master.relative_to(ROOT).as_posix(),replacement=a['replacement'])
        data.sort(key=lambda d:min(map(int,d['size'].split('x'))))
        issues = {('GRS_885','83x64'):'Снизу слева виден только подбородок.',
                  ('GRS_886','97x67'):'Сверху слева срезаны глаза и лоб.',
                  ('GRS_887','93x60'):'Сверху слева срезана верхняя половина лица.'}
        for d in data:
            d['issue'] = issues.get((d['location'],d['size']),'')
            if d['issue']:
                self.assertTrue(d['replacement'])
                d['issue'] = 'Исправлено. Раньше — '+d['issue']+' '+d['notes']
        self.assertEqual(sum(bool(d['issue']) for d in data),3)
        template = Path(__file__).resolve().with_name('gallery.html')
        files.add(template)
        html = template.read_text(encoding='utf-8-sig').replace('const rows=DATA','const rows='+json.dumps(data))
        self.assertEqual(html.count('"image":'),298)
        (OUT/'index.html').write_text(html,encoding='utf8')
        with (OUT/'inventory.csv').open('w',encoding='utf-8-sig',newline='') as f:
            writer = csv.DictWriter(f,data[0])
            writer.writeheader()
            writer.writerows(data)
        selected = [d for d in data if d['group'] in ('До 64','65–96')]
        sheet = Image.new('RGB',(1000,220*((len(selected)+4)//5)),'#19191f')
        draw = ImageDraw.Draw(sheet)
        for i,d in enumerate(selected):
            x,y = i%5*200,i//5*220
            with Image.open(ROOT/d['image']) as im:
                scale = 174/max(im.size)
                thumb = im.resize(tuple(round(v*scale) for v in im.size),Image.Resampling.BILINEAR)
                sheet.paste(thumb,(x+100-thumb.width//2,y+90-thumb.height//2))
            draw.text((x+8,y+180),f"{i+1}  {d['location']}  {d['size']}",fill='white')
            draw.text((x+8,y+197),d['name'].split('__')[-1][-28:],fill='silver')
        sheet.save(OUT/'review.png')
        pairs = Image.new('RGB',(4*344,((len(selected)+3)//4)*206),'#1d1b1a')
        draw = ImageDraw.Draw(pairs)
        for i,d in enumerate(selected):
            x,y=i%4*344,i//4*206
            for offset,field in [(0,'image'),(166,'master')]:
                with Image.open(ROOT/d[field]) as im:
                    scale=156/max(im.size)
                    size=tuple(round(v*scale) for v in im.size)
                    thumb=im.convert('RGB').resize(size,Image.Resampling.LANCZOS)
                    pairs.paste(thumb,(x+offset+(164-thumb.width)//2,y+(164-thumb.height)//2))
            draw.text((x+6,y+167),f"{i+1:02}   {d['location']}   {d['size']}   >   {d['notes'].split()[-1]}",fill='#e9cc96')
            draw.text((x+6,y+183),d['name'][-47:],fill='#bfbbb4')
        pairs.save(OUT/'comparison.jpg',quality=94)
        for group in dict.fromkeys(d['group'] for d in data):
            subset = [d for d in data if d['group']==group]
            print(group,len(subset),Counter(d['notes'].split(' · ')[0] for d in subset),sum(d['notes'].endswith('—') for d in subset))
        print(OUT,len(entries),len(removed),len({p['map'] for p in placements}))
        (OUT/'result.txt').write_text(f'PASS {len(entries)} panels, {len(art)} artworks, {len(textures)} original textures, {len(placements)} placements.\n'+str(Counter(d['group'] for d in data)),encoding='utf8')
        (OUT/'sha256.txt').write_text(''.join(f'{sha256(p.read_bytes()).hexdigest()}  {p.relative_to(ROOT.parent)}\n' for p in sorted(files)),encoding='utf8')


if __name__ == '__main__':
    unittest.main()


