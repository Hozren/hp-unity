"""Rendered catalog of all class bindings, not just one representative per skeleton."""
import unittest,subprocess,hashlib,re,json,csv,os
from datetime import datetime
from pathlib import Path
from PIL import Image,ImageDraw,ImageChops
ROOT=Path(__file__).resolve().parents[2]
EXE=Path(os.getenv('HP2_TEST_PLAYER',ROOT/'Builds/Windows/Campaign.exe'))
DATA=EXE.parent/'Campaign_Data'
OUT=ROOT/'Verification/Students'/datetime.now().strftime('cast-%Y%m%d-%H%M%S')
def hashes():
    return {p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in (EXE,DATA/'Managed/Assembly-CSharp.dll',DATA/'resources.assets')}
class Cast(unittest.TestCase):
    def test_all(self):
        OUT.mkdir(parents=True)
        print(OUT,flush=True)
        catalog={v['mesh']:v for v in json.loads((ROOT/'Art/Students/catalog.json').read_text())}
        stamp=(DATA/'build-time.txt').read_text().strip()
        version=hashes()
        (OUT/'version.json').write_text(json.dumps(dict(stamp=stamp,**version),indent=2))
        args=[str(EXE),'-popupwindow','-screen-fullscreen','0','-screen-width','800','-screen-height','600',
              '-logFile',str(OUT/'player.log'),'--school-preview',str(OUT),'--config-dir',str(OUT/'config')]
        result=subprocess.run(args,cwd=EXE.parent,timeout=180,env=dict(os.environ,HP2_CAMPAIGN_SAVE_DIR=str(OUT/'profile')))
        log=(OUT/'player.log').read_text(encoding='utf-8-sig',errors='replace')
        self.assertIn('Campaign build '+stamp,log)
        rows=re.findall(r'^SCHOOL (\w+) (\w+) (-?\d+) (\d+) (True|False) (.*)$',log,re.M)
        self.assertTrue(rows,'No student renders')
        rows.sort(key=lambda r:(catalog[r[1]]['house']<0,r[1],r[0]))
        with (OUT/'students.csv').open('w',newline='') as report:
            writer=csv.writer(report)
            writer.writerow(['class','mesh','house','vertices','walk','materials'])
            writer.writerows(rows)
        for page in range(0,len(rows),18):
            sheet=Image.new('RGB',(6*176,3*236),(37,41,48))
            d=ImageDraw.Draw(sheet)
            for i,(name,mesh,house,vertices,walk,materials) in enumerate(rows[page:page+18]):
                x,y=i%6*176,i//6*236
                d.text((x+4,y+216),name,fill='white')
                with self.subTest(name=name):
                    spec=catalog[mesh]
                    self.assertEqual(int(vertices),spec['vertices'])
                    if 'lens' in spec['slots']:
                        self.assertIn('School/graphite',materials)
                        self.assertIn('School/lens',materials)
                    for side in (0,1):
                        shot=Image.open(OUT/f'{name}-{side}.png').convert('RGB')
                        self.assertEqual(shot.size,(384,480))
                        delta=ImageChops.difference(shot,Image.new('RGB',shot.size,shot.getpixel((1,1)))).convert('L')
                        self.assertGreater(sum(delta.histogram()[12:]),2500)
                        if side==0:sheet.paste(shot.resize((168,210)),(x+3,y+2))
                    self.assertNotIn('S_Pawn',materials)
                    self.assertNotIn('null',materials)
                    if walk=='True':
                        a=Image.open(OUT/f'{name}-2.png')
                        b=Image.open(OUT/f'{name}-3.png')
                        self.assertIsNotNone(ImageChops.difference(a,b).getbbox())
                    expected=spec['house']
                    if expected>=0:self.assertEqual(walk,'True')
                    match=re.fullmatch('G(?:OldMale|Male|Fem)(Gry|Sly|Huf|Rav)[1-4]',name)
                    if match:expected=['Gry','Sly','Huf','Rav'].index(match[1])
                    self.assertEqual(int(house),expected)
                    if expected>=0:
                        skirt=name in ('Hermione','Ginny','Duellist') or name.startswith('GFem')
                        if skirt:
                            self.assertNotIn('School/twill',materials)
                            for item in ('skirt','hem','rib','tights'):
                                self.assertIn('School/'+item,materials)
                            for gait,index in (('Walk',4),('Run',8)):
                                self.assertIn(f'PLEATS {name} {gait} ',log)
                                with Image.open(OUT/f'{name}-{index}.png') as a,Image.open(OUT/f'{name}-{index+2}.png') as b:
                                    self.assertIsNotNone(ImageChops.difference(a,b).getbbox())
                        else:self.assertIn('School/twill',materials)
                        for key in ('wool','crest'+house,'trim'+house,'knit'+house,'oxford' if skirt else 'leather'):
                            self.assertIn('School/'+key,materials)
            sheet.save(OUT/f'cast-{page//18}.png')
        girls=[r[0] for r in rows if r[0] in ('Hermione','Ginny','Duellist') or r[0].startswith('GFem')]
        self.assertEqual(len(girls),17)
        sheet=Image.new('RGB',(6*176,3*236),(37,41,48))
        d=ImageDraw.Draw(sheet)
        for i,name in enumerate(girls):
            x,y=i%6*176,i//6*236
            d.text((x+4,y+216),name,fill='white')
            with Image.open(OUT/f'{name}-0.png') as front:
                sheet.paste(front.resize((168,210)),(x+3,y+2))
                # Multiple charcoal pleats between the two lapels at mid-thigh.
                strip=front.convert('L').crop((175,274,209,298))
                lo,hi=strip.getextrema()
                self.assertGreater(hi-lo,14,name)
            phases=Image.new('RGB',(4*192,4*240))
            for j in range(16):
                with Image.open(OUT/f'{name}-{j+4}.png') as shot:
                    phases.paste(shot.resize((192,240)),(192*(j%4),240*(j//4)))
            phases.save(OUT/f'{name}-phases.png')
        sheet.save(OUT/'skirts.png')
        self.assertEqual(result.returncode,0)
        self.assertEqual(hashes(),version)
        self.assertIn(f'SCHOOL END count={len(rows)} errors=0',log)
        self.assertNotRegex(log,r'Exception:|Shader error|SCHOOL FAIL')
        self.assertEqual({r[1] for r in rows},set(catalog))
        self.assertEqual(sum(bool(re.fullmatch('G(?:OldMale|Male|Fem)(Gry|Sly|Huf|Rav)[1-4]',r[0])) for r in rows),28)
        print('PASS',len(rows),'variants',len(catalog),'meshes')
if __name__=='__main__':unittest.main(verbosity=2)
