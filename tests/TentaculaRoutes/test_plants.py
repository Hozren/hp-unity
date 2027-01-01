import csv
import datetime
import json
import os
import re
import subprocess
import sys
import unittest
from pathlib import Path
from PIL import Image, ImageChops, ImageStat

ROOT = Path(__file__).resolve().parents[2]
BATCH = 'plants-' + datetime.datetime.now().strftime('%Y%m%d-%H%M%S')
with (ROOT/'ObjectInventory/SpellAudit/diffindo_tentacula_states.csv').open() as f:
    PLANTS = list(csv.DictReader(f))


class Plants(unittest.TestCase):
    def encounter(self, scene, state, actor, origin):
        folder = ROOT/'Verification/Tentacula'/BATCH/scene
        folder.mkdir(parents=True)
        slot = folder/'start.json'
        slot.write_text(json.dumps(dict(mapPath=scene+'.unr', state=state, currentState=state, health=100)))
        rows = {r['actor']: r for r in PLANTS if r['map'] == scene}
        x,y,z = map(float, rows[actor]['location_uu'].split())
        route = folder/'actions.input'
        commands = ['wait 2.1', 'plants', 'learn 19', 'capturestep .025 12', 'tp '+origin,
                    f'lookat {y*.0254} {z*.0254+.55} {x*.0254}']
        for i in range(21):
            if i in (8,18):
                commands.append('capturestep .025 12')
            commands.append(f'plants {actor} frame{i}')
        commands += ['health', 'wait .4', 'plants '+actor+' rest']
        if scene == 'Ch3Diffindo':
            commands += ['tp 12.96 -5.45 -66', 'wait .6', 'aim Tentacula1 limb 4', 'wait 1.5',
                         'plants Tentacula1 cut', 'save', 'wait .3', 'aim Tentacula1', 'wait 1',
                         'plants Tentacula1 stun', 'tp 12.96 -5.45 -57.6', 'wait .3',
                         'aim Tentacula1 limb 0', 'wait .8',
                         'plants Tentacula1 protected', 'wait 9', 'plants Tentacula1 wake',
                         'aim Tentacula1 limb 0', 'wait 1.5', 'plants Tentacula1 bare',
                         'tp 12.96 -5.45 -61.76', 'wait .35', 'health']
        else:
            limb = 3 if scene == 'Adv6Goyle' else 4
            commands += [f'aim {actor} limb {limb}', 'wait 1.5', f'plants {actor} cut']
            if scene == 'Adv4Greenhouse':
                commands += ['tp -32.21 -8.74 44.9', 'wait .55', 'plants Tentacula0 approach']
            else:
                commands += [f'tp {y*.0254} {z*.0254+.6} {x*.0254-4.5*float(rows[actor]["Scale"])}',
                             'wait .55', f'plants {actor} approach']
            commands += [f'tp {y*.0254} {z*.0254+.55} {x*.0254}', 'wait .3', 'health']
        commands += ['wait .3', 'stop']
        route.write_text('\n'.join(commands)+'\n')
        name = BATCH+'-'+scene
        out = ROOT/'Verification/Routes'/name
        print(out, flush=True)
        subprocess.run([sys.executable, 'tools/run_mechanics_route.py', name, '--slot', str(slot),
                        '--route', str(route), '--timeout','120'], cwd=ROOT, check=True,
                       env=dict(os.environ, HP2_MECH_SKIP_INTRO='1'), stdout=subprocess.DEVNULL)
        log = (out/'player.log').read_text(errors='replace')
        self.assertTrue('MECH CMD stop' in log, out)
        self.assertFalse(re.search(r'\w+Exception:', log), out)
        start = log.split('MECH CMD learn')[0]
        self.assertEqual(set(rows), set(re.findall(r'PLANT (Tentacula\d+) active=', start)))
        for key,row in rows.items():
            with self.subTest(plant=key):
                sockets = {2:[0,4], 3:[0,3,5], 4:[0,2,4,6]}[int(row['NumLimbs'])]
                found = re.findall(
                    rf'PLANT {key} limb (\d+) active=True clip=Idle anchor=Attach_0\1 '
                    r'root=\([^,]+, ([^,]+), [^)]+\) head=\([^,]+, ([^,]+), [^)]+\) hp=100', start)
                self.assertCountEqual(sockets, [int(i) for i,_,_ in found])
                for i,base,tip in found:
                    self.assertGreater(float(tip)-float(base), 1.3*float(row['Scale']), i)

        encounter = log.split('MECH CMD learn 19')[1].split('MECH CMD health')[0]
        attacks = re.findall(rf'PLANT {actor} limb (\d+) active=True clip=attack .*gap=([\d.]+)', encounter)
        front = '3' if scene == 'Adv6Goyle' else '4'
        self.assertEqual({front}, {i for i,_ in attacks})
        self.assertGreater(max(float(gap) for _,gap in attacks), .8*float(rows[actor]['Scale']))
        raw = int(rows[actor]['LimbDamageToHarry'])
        damage = int(raw*1.2)
        self.assertEqual([(str(damage),str(raw),str(100-damage))],
                         re.findall(r'Harry damaged (\d+) \(raw (\d+)\), health (\d+)', encounter))
        self.assertEqual(str(100-damage), re.findall(r'MECH HEALTH (\d+)', log)[0])
        self.check_bite(out, scene)

        def poses(label):
            sample = log.split(f'MECH CMD plants {actor} {label} pos=')[1].split('MECH CMD')[0]
            self.assertIn(f'PLANT {actor} active=True', sample)
            return dict(re.findall(rf'PLANT {actor} limb (\d+) active=True clip=(\w+)', sample))

        self.assertIn(f'MECH AIM {actor} limb {front} hit=True', log)
        self.assertEqual({'Adv8Forest':{'0','2','6'}, 'Adv6Goyle':{'0','5'}}.get(scene,{'0'}),
                         set(poses('cut')))
        if scene == 'Ch3Diffindo':
            self.assertEqual(2, log.count('MECH AIM Tentacula1 limb 0 hit=True'))
            for label in ('stun','protected'):
                self.assertIn(poses(label), [{'0':'stun'}, {'0':'Stunned'}])
            self.assertEqual({'0':'Idle'}, poses('wake'))
            self.assertEqual({}, poses('bare'))
            self.assertIn('Harry damaged 18 (raw 15), health 58', log)
            self.assertEqual(['76','58'], re.findall(r'MECH HEALTH (\d+)',log))
            self.check_load(folder, out, name)
        else:
            approach = log.split(f'MECH CMD plants {actor} approach')[1]
            position = re.search(rf'PLANT {actor} active=True .*?root=\([^,]+, [^,]+, ([^)]+)\)', approach)
            self.assertIsNotNone(position)
            if scene == 'Adv4Greenhouse':
                self.assertLess(float(position[1]), x*.0254-.1)
            else:
                self.assertAlmostEqual(float(position[1]), x*.0254, delta=.01)
            self.assertIn("raw "+rows[actor]['BulbDamageToHarry']+")", approach)

    def check_load(self, folder, out, name):
        route = folder/'load.input'
        route.write_text('wait 1\nplants Tentacula1 loaded\nhealth\nwait .3\nstop\n')
        subprocess.run([sys.executable, 'tools/run_mechanics_route.py', name+'-load',
                        '--slot', str(out/'campaign-slot-6.json'), '--route', str(route),
                        '--timeout','120'], cwd=ROOT, check=True, stdout=subprocess.DEVNULL,
                       env=dict(os.environ, HP2_MECH_SKIP_INTRO='1'))
        log = (out.with_name(name+'-load')/'player.log').read_text(errors='replace')
        self.assertTrue('MECH CMD stop' in log)
        self.assertEqual(['0'], re.findall(r'PLANT Tentacula1 limb (\d+) active=True', log))
        self.assertEqual(['76'], re.findall(r'MECH HEALTH (\d+)', log))

    def check_bite(self, out, scene):
        # Compare the open jaw beside Harry and require it to close again.
        box = {'Adv8Forest': (405,270,555,420), 'Adv6Goyle': (440,370,520,404)}.get(
            scene, (450,341,510,368))
        def crop(path):
            with Image.open(path) as frame:
                self.assertEqual(frame.size, (960,540))
                return frame.crop(box).convert('RGB')
        reference = crop(Path(__file__).parent/'reference'/(scene+'.png'))
        def error(frame):
            return sum(ImageStat.Stat(ImageChops.difference(frame, reference)).mean)/3
        errors = []
        for i in range(21):
            errors.append(error(crop(out/f'frame{i}.png')))
        rest = error(crop(out/'rest.png'))
        print(scene, 'jaw MAE', min(errors), 'rest', rest, flush=True)
        self.assertLess(min(errors), 9)
        self.assertGreater(rest, min(errors)+6)

    def test_forest(self):
        self.encounter('Adv8Forest','GState150','Tentacula0','-76.87 -21.67 -119.15')

    def test_goyle(self):
        self.encounter('Adv6Goyle','GState110','Tentacula3','-15.97 23.8 11.8')

    def test_greenhouse(self):
        self.encounter('Adv4Greenhouse','GState090','Tentacula0','-32.21 -8.74 46.7')

    def test_diffindo(self):
        self.encounter('Ch3Diffindo','GState095','Tentacula1','12.96 -5.45 -64.45')


if __name__ == '__main__':
    unittest.main()
