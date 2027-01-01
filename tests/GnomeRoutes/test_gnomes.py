import csv
import datetime
import json
import math
import os
from pathlib import Path
import re
import subprocess
import sys
import unittest
from PIL import Image, ImageChops, ImageStat

ROOT = Path(__file__).resolve().parents[2]
BATCH = 'gnome-' + datetime.datetime.now().strftime('%Y%m%d-%H%M%S')
SCENES = {'Adv4Greenhouse':'090','Adv6Goyle':'110','Adv8Forest':'150',
          'Ch3Diffindo':'095','Grounds_hub':'090'}
NO_FOOD = {'Ch1Rictusempra':'020','Adv3DungeonQuest':'060','Ch2Skurge':'070',
           'Adv7SlythComRoom':'130','Ch4Spongify':'140','Ch7Gryffindor':'145',
           'Grandstaircase_hub':'090'}


def placed():
    with (ROOT/'ObjectInventory/placed_actors.csv').open(encoding='utf-8-sig') as source:
        for row in csv.DictReader(source):
            if row['class'] in ('GNOME','Horklumps'):
                yield row['map'], row['actor'], tuple(map(float, row['location'].split()))


class Gnomes(unittest.TestCase):
    def test_inventory(self):
        actors = list(placed())
        food = [(scene,name,p) for scene,name,p in actors if name.lower().startswith('hork')]
        self.assertEqual(len(food), 121)
        self.assertEqual(len(actors)-len(food), 33)
        self.assertEqual(set(SCENES), {scene for scene,_,_ in food})
        for scene, name, pos in actors:
            if scene in SCENES and name.upper().startswith('GNOME'):
                d, target, at = min((math.dist(pos,p),n,p) for s,n,p in food if s == scene)
                print(scene, name, target, round(d), 'UU', at)
                self.assertGreater(d, 0)

    def play(self, scene, commands, saved=None):
        name = BATCH+'-'+scene+'-'+self._testMethodName+('-load' if saved else '')
        folder = ROOT/'Verification/Gnomes'/name
        folder.mkdir(parents=True)
        slot = folder/'start.json'
        state = 'GState'+(SCENES | NO_FOOD)[scene]
        if saved:
            slot = saved/'campaign-slot-6.json'
        else:
            slot.write_text(json.dumps(dict(mapPath=scene+'.unr',state=state,currentState=state,health=100)))
        route = folder/'actions.input'
        route.write_text('\n'.join(commands+['wait .3','stop'])+'\n')
        out = ROOT/'Verification/Routes'/name
        print(out, flush=True)
        subprocess.run([sys.executable,'tools/run_mechanics_route.py',name,'--slot',str(slot),
                        '--route',str(route),'--timeout','150'],cwd=ROOT,check=True,
                       env=dict(os.environ,HP2_MECH_SKIP_INTRO='1'),stdout=subprocess.DEVNULL)
        log = (out/'player.log').read_text(errors='replace')
        self.assertTrue('MECH CMD stop' in log, out)
        self.assertFalse(re.search(r'\w+Exception:', log), out)
        return out, log

    def test_without_mushrooms(self):
        for scene in NO_FOOD:
            with self.subTest(scene=scene):
                out, log = self.play(scene,['gnomes','wait .4','gnomes'])
                self.assertFalse('Gnome eating' in log,out)
                self.check_feet(log,scene)

    def check_feet(self, log, scene):
        actors = {name for s,name,_ in placed() if s == scene and name.startswith('GNOME')}
        samples = re.findall(r'MECH GNOME (GNOME\d+) .*soleGap=(-?[\d.]+)',log)
        self.assertEqual(actors, {name for name,_ in samples})
        for actor in actors:
            self.assertLess(min(abs(float(gap)) for name,gap in samples if name == actor),.15,actor)

    def forage(self, scene):
        out, log = self.play(scene,['gnomes','targets Hork']+['wait .5','gnomes']*14+['beans'])
        self.assertIn('MECH GNOME GNOME',log)
        self.check_feet(log,scene)
        meals = re.findall(r'Gnome ate (GNOME\d+) (Horklumps\d+) beans=(\d+)', log)
        self.assertTrue(meals, out)
        self.assertEqual(len(meals), len({m for g,m,n in meals}))
        for g,m,n in meals:
            self.assertIn(n, ('1','2'))
            self.assertTrue(f'Gnome eating {g} {m} clip=eatloop' in log, (g,m))
        self.assertGreaterEqual(log.count('(Jellybean) requested='),sum(int(n) for g,m,n in meals))

    def test_greenhouse(self): self.forage('Adv4Greenhouse')
    def test_forest(self): self.forage('Adv8Forest')
    def test_goyle(self): self.forage('Adv6Goyle')
    def test_diffindo(self): self.forage('Ch3Diffindo')
    def test_grounds(self): self.forage('Grounds_hub')

    def test_harry(self):
        # Enter the cloud trigger only when the meal begins. Otherwise spores
        # from neighbouring mushrooms randomly obscure the reference area.
        commands = ['wait .45','beans','shot approach','waitmeal GNOME0','capturestep .005 12',
                    'tp -26.1 -8.26 32.6','wait .01','lookat -28.7 -8.97 30.5',
                    'shot eating','gnomes','wait .23',
                    'gnomes','shot smaller','waitbean','wait .8','beans','shot pickup']
        out, log = self.play('Adv4Greenhouse',commands)
        meal = re.search(r'Gnome eating GNOME0 (\w+) clip=eatloop(.*?)Gnome ate GNOME0 \1 beans=(\d)',log,re.S)
        self.assertIsNotNone(meal,out)
        scales = [float(s) for s in re.findall(r'food=\w+ scale=([\d.]+)',meal[2])]
        self.assertGreater(scales[0], scales[-1])
        ids = re.findall(r'Dropped item (dropped_\w+) \(Jellybean\)',meal[2])
        self.assertEqual(len(ids),int(meal[3]))
        self.assertTrue(any('/'+key+', beans=' in log for key in ids),out)
        self.assertGreater(int(re.findall(r'MECH BEANS (\d+)',log)[-1]),0)
        def region(path):
            with Image.open(path) as image:
                self.assertEqual((960,540),image.size)
                return image.crop((434,230,485,285)).convert('RGB')
        cap = []
        for frame in ('eating.png','smaller.png'):
            actual = region(out/frame)
            reference = region(Path(__file__).parent/frame)
            error = sum(ImageStat.Stat(ImageChops.difference(reference,actual)).mean)/3
            self.assertLess(error,24,frame)
            pixels = (actual.getpixel((x,y)) for x in range(31,51) for y in range(3,27))
            cap.append(sum(r>145 and g>110 and b<g*.8 for r,g,b in pixels))
        print('visible yellow cap pixels',cap)
        self.assertGreater(cap[0],cap[1]+10)

    def test_flipendo(self):
        out, log = self.play('Adv4Greenhouse',['wait .45','learn 13','tp -26.9 -8.68 27.2',
                            'waitmeal GNOME0','aim GNOME0','wait 2','gnomes','shot knocked'])
        self.assertTrue('Gnome Flipendo knockdown GNOME0' in log,out)
        self.assertFalse('Gnome ate GNOME0' in log,out)
        self.assertTrue('knocked=True' in log,out)

    def test_cut(self):
        out, log = self.play('Adv4Greenhouse',['wait .45','learn 19','tp -26.86 -8.26 29.39',
                            'aim Horklumps4','wait 4','gnomes'])
        self.assertTrue('HORK cut actor=Horklumps4 ' in log,out)
        self.assertFalse('Gnome ate GNOME0 Horklumps4 ' in log,out)
        self.assertTrue('Gnome ate GNOME0 ' in log,out)

    def test_save(self):
        out, log = self.play('Adv4Greenhouse',['wait .45','waitmeal GNOME0','wait .12',
                            'save','wait 1','gnomes'])
        first = re.search(r'Gnome eating GNOME0 (\w+) clip=eatloop',log)[1]
        loaded, replay = self.play('Adv4Greenhouse',['wait 3','gnomes'],saved=out)
        self.assertEqual(1,replay.count('Gnome ate GNOME0 '+first+' '),loaded)
        self.assertNotIn('Gnome eating GNOME0 '+first+' ',replay)


if __name__ == '__main__':
    unittest.main()
