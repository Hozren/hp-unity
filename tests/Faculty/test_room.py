import sys,subprocess,unittest,re,json
from datetime import datetime
from pathlib import Path
from PIL import Image,ImageChops,ImageDraw
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'Students'))
from test_player import ROOT,EXE,DATA,hashes
OUT=ROOT/'Verification/Faculty'/datetime.now().strftime('room-%Y%m%d-%H%M%S')
class Room(unittest.TestCase):
    def test_gallery(self):
        OUT.mkdir(parents=True)
        print(OUT,flush=True)
        stamp=(DATA/'build-time.txt').read_text().strip()
        version=hashes()
        (OUT/'version.json').write_text(json.dumps(dict(stamp=stamp,**version),indent=2))
        args=[str(EXE),'-screen-width','1088','-screen-height','720','-screen-fullscreen','0','-popupwindow','-logFile',str(OUT/'player.log'),'--faculty-room','--faculty-qa',str(OUT)]
        hd='--no-hd' not in sys.argv
        if hd:args.extend(['--game-data',str(ROOT/'GameData')])
        result=subprocess.run(args,cwd=EXE.parent,timeout=90)
        log=(OUT/'player.log').read_text(encoding='utf-8-sig',errors='replace')
        self.assertIn('Campaign build '+stamp,log)
        self.assertEqual(result.returncode,0)
        rows=re.findall(r'^FACULTY (\w+) (\d+) (.*)$',log,re.M)
        self.assertEqual(len(rows),11)
        for side in ('','-back'):
            sheet=Image.new('RGB',(6*210,2*370),(26,31,33))
            draw=ImageDraw.Draw(sheet)
            for i,(key,n,slots) in enumerate(rows):
                with Image.open(OUT/(key+side+'.png')) as im:
                    w,h=im.size
                    view=im.crop((w//2-210,0,w//2+210,h))
                    x=i%6*210;y=i//6*370
                    sheet.paste(view.resize((210,350)),(x,y))
                    draw.text((x+6,y+352),key,fill='white')
                    self.assertGreater(len(view.convert('L').getcolors()),30)
            sheet.save(OUT/('cast'+side+'.png'))
        specs={x['mesh']:x for x in json.loads((ROOT/'Art/Faculty/catalog.json').read_text())}
        self.assertEqual(set(specs),{'sk'+row[0]+'Mesh' for row in rows})
        shoes=Image.new('RGB',(4*320,3*240),(26,31,33))
        for j,(key,n,slots) in enumerate(rows):
            with self.subTest(key=key):
                spec=specs['sk'+key+'Mesh']
                if key=='ProfSnape':self.assertGreater(int(n),spec['vertices'])
                else:self.assertEqual(int(n),spec['vertices'])
                for part in spec['slots']:
                    if not part.isdecimal():self.assertIn('Faculty/'+part+'@',slots)
                self.assertEqual('Faculty/brass' in slots,spec['woman'])
                self.assertIn('Faculty/lining',slots)
                self.assertIn('Faculty/coat',slots)
                self.assertIn('Faculty/rubber',slots)
                widths=[int(s) for s in re.findall(r'sk\w+Tex\d+@(\d+)',slots)]
                self.assertTrue(widths)
                self.assertGreaterEqual(min(widths),256)
                self.assertGreaterEqual(max(widths),512 if key=='Filch' else 1024)
                self.assertIn('FACULTY MOTION '+key+' Walk',log)
                with Image.open(OUT/(key+'-0.png')) as a, Image.open(OUT/(key+'-1.png')) as b:
                    delta=ImageChops.difference(a.convert('RGB'),b.convert('RGB')).convert('L')
                    self.assertGreater(sum(delta.histogram()[12:]),1500)
                with Image.open(OUT/(key+'-shoes.png')) as view:
                    shoes.paste(view.resize((320,216)),(j%4*320,j//4*240))
                    ImageDraw.Draw(shoes).text((j%4*320+4,j//4*240+217),key,fill='white')
                    self.assertGreater(len(view.convert('L').getcolors()),30)
        shoes.save(OUT/'footwear.png')
        self.assertEqual(version,hashes())
        self.assertNotRegex(log,'Exception:|Shader error')
        self.assertIn('FACULTY END',log)
        with Image.open(OUT/'ProfSnape.png') as snape:
            for box in [(528,141,555,175),(511,300,547,324)]:
                patch=snape.convert('L').crop(box)
                mean=sum(i*n for i,n in enumerate(patch.histogram()))/(patch.width*patch.height)
                print('Snape',box,mean)
                self.assertTrue(25<mean<130)
        for slot in (0,1):
            if hd:self.assertRegex(log,rf'HDTEX HPModels/Skins\.skProfSnapeTex{slot} (opaque|masked) 1024x1024')
            self.assertIn(f'FACULTY embedded Snape{slot} 1024x1024',log)
        hands=Image.new('RGB',(4*310,6*226),(27,32,34))
        for i,(key,n,slots) in enumerate(rows):
            self.assertIn('Faculty/skin_',slots)
            if key in ('ProfDumbledore','dumbledore','ProfMcGonagall'):
                self.assertIn('Faculty/lens',slots)
                self.assertIn('Faculty/bronze' if key=='ProfMcGonagall' else 'Faculty/gilt',slots)
            if key!='ProfSprout':self.assertIn('Faculty/nail_',slots)
            for j,side in enumerate('LR'):
                with Image.open(OUT/f'{key}-hand{side}.png') as shot:
                    x=(2*(i%2)+j)*310;y=i//2*226
                    hands.paste(shot.resize((306,201)),(x,y))
                    ImageDraw.Draw(hands).text((x+5,y+202),key+' '+side,fill='white')
                    self.assertGreater(len(shot.convert('L').getcolors()),30,key)
        hands.save(OUT/'hands.png')
        for angle in ('hair','nape','sole'):
            sheet=Image.new('RGB',(4*368,3*262),(27,32,34))
            for i,(key,n,slots) in enumerate(rows):
                self.assertIn('Faculty/hair_',slots)
                with Image.open(OUT/f'{key}-{angle}.png') as shot:
                    x=i%4*368;y=i//4*262
                    sheet.paste(shot.resize((366,242)),(x,y))
                    ImageDraw.Draw(sheet).text((x+4,y+243),key,fill='white')
                    self.assertGreater(len(shot.convert('L').getcolors()),30,key)
            sheet.save(OUT/(angle+'.png'))
if __name__=='__main__':unittest.main(argv=[__file__],verbosity=2)
