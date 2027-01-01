"""Regression checks for shipped wall art and its inputs."""
from test_inventory import ROOT, INV, OLD, UNITY, rows, exports
from PIL import Image, ImageDraw, ImageOps
from datetime import datetime
import unittest
import numpy as np
from grand_staircase_frames import frame_thickness

OUT = ROOT/'Verification/PortraitRestoration'/datetime.now().strftime('%Y%m%d-%H%M%S-%f')
PANELS = UNITY/'Player/Resources/Portraits/GrandStaircase'
BASE = rows(INV/'Restoration/baseline.csv')

def contact(sources, name):
    sheet = Image.new('RGB',(1400,160*((len(sources)+9)//10)),'#231e1c')
    draw = ImageDraw.Draw(sheet)
    for i,path in enumerate(sources):
        with Image.open(path) as im:
            tile = ImageOps.contain(im.convert('RGB'),(134,134))
        x,y = i%10*140,i//10*160
        sheet.paste(tile,(x+(140-tile.width)//2,y))
        draw.text((x+5,y+134),str(i+1)+' '+path.stem[-15:],fill='white')
    sheet.save(OUT/name)

class Quality(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        OUT.mkdir(parents=True)
        print(OUT)
    def test_masters(self):
        art = rows(OLD/'artworks.csv')
        self.assertEqual(len(art),196)
        self.assertEqual([a['resource'] for a in BASE],[a['resource'] for a in art])
        self.assertEqual([a['clean_file'] for a in BASE],[a['clean_file'] for a in art])
        self.assertEqual(len({a['display_sha256'] for a in art}),196)
        self.assertEqual(len({a['replacement'] for a in art if a['replacement']}),24)
        contact([INV/a['display_file'] for a in art], 'review.jpg')
        small = [a['clean_file'] for a in art if min(map(int,a['display_size'].split('x')))<512]
        self.assertEqual(len(small),0,small[:3])
        for p in rows(OLD/'panels.csv'):
            with Image.open(PANELS/(p['resource']+'.png')) as im:
                self.assertEqual(max(im.size),2048)
                for a in [item for item in art if item['resource']==p['resource']]:
                    x,y,w,h = map(int,a['cell_xywh'].split())
                    inset = frame_thickness(w,h) + max(9,round(min(w,h)*.03))
                    with Image.open(INV/a['display_file']) as master:
                        expected=ImageOps.contain(master,(w-2*inset,h-2*inset),Image.Resampling.LANCZOS)
                    left,top=x+(w-expected.width)//2,y+(h-expected.height)//2
                    region=im.crop((left,top,left+expected.width,top+expected.height))
                    # The frame casts a narrow shadow along two edges.
                    diff=np.asarray(region.convert('RGB'),dtype=float)-np.asarray(expected)
                    self.assertLess(np.abs(diff[12:-12,12:-12]).mean(),1.0,a['clean_file'])
    def test_maps(self):
        textures = rows(INV/'textures.csv')
        active = {p['texture'] for p in rows(INV/'placements.csv') if p['id'] not in {r['placement_id'] for r in rows(OLD/'panels.csv')}}
        items = [t for t in textures if t['texture'] in active]
        renders = {}
        for path in (ROOT/'GameData/TexturesHD').glob('*.partPortraits.utx'):
            for key,image in exports(path,decode=True):
                name=path.name.split('.')[0].lower()+'.'+key
                renders[name]=OUT/(name+'.png')
                image.save(renders[name])
        contact([renders.get(t['texture'].lower(),INV/t['png']) for t in items],'maps.jpg')
        self.assertEqual(len(items),46)
        hd = {}
        for package in {n.split('.')[0].lower() for n in active}:
            for p in (ROOT/'GameData/TexturesHD').glob(package+'*.utx'):
                if p.stem.lower().split('.')[0]==package:
                    for key,size in exports(p):
                        if p.name.endswith('.partPortraits.utx') or package=='hpmodels':
                            hd[package+'.'+key] = size
        missing = []
        for t in items:
            n=t['texture'].lower()
            size=hd.get(n,hd.get(n+'_m','0x0'))
            if t['kind']!='skin':
                with Image.open(INV/t['png']) as src, Image.open(renders[n]) as restored:
                    ref=np.asarray(src.convert('RGB').resize((48,48)),dtype=float)
                    actual=np.asarray(restored.convert('RGB').resize((48,48)),dtype=float)
                    error=np.abs(ref-actual).mean()
                    self.assertLess(error,22,n)
                    self.assertLess(error,np.abs(ref-actual[::-1]).mean(),n)
            print(n,size)
            if min(map(int,size.split('x')))<512:
                missing.append(n)
        self.assertEqual(missing,[])
        key='aportraits.lsgone96_m'
        before=dict(exports(ROOT/'GameData/TexturesHD/HP_Portraits2.utx',include_masks=True))[key]
        after=dict(exports(ROOT/'GameData/TexturesHD/hp_portraits2.partPortraits.utx',include_masks=True))[key]
        self.assertEqual(after.size,(512,512))
        self.assertLess(np.abs(np.asarray(before.resize(after.size,Image.Resampling.NEAREST),dtype=float)-np.asarray(after)).mean(),3)

if __name__=='__main__':
    unittest.main()
