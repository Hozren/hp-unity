"""Run independent, named spell regressions against the Windows player."""
import argparse
import concurrent.futures
import csv
import datetime
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
CASES = json.loads((HERE/'cases.json').read_text())
PLAYER = Path(os.getenv('HP2_TEST_PLAYER', ROOT/'Builds/Windows/Campaign.exe')).resolve()
ROUTES = ROOT/'Verification/Routes'


def route(c):
    lines = ['wait .75', f"learn {c['spell']}"]
    if 'actions' in c:
        lines += c['actions']
    else:
        if c['target'] == 'Ectoblob1':
            # Dispatcher21 sends this event in the campaign. A fresh slot
            # does not have the corridor puzzle in the archived active state.
            lines += ['trigger EctoblobGrow', 'wait 1.5', 'targets Ectoblob']
        if c['map'] == 'Adv4Greenhouse' and c['target'] == 'SpiderLarge0':
            lines += ['tp -5.04 -1.8 -9.73', 'wait .8']
        if c['target'] == 'InvisibleSpawn0':
            # The original shot is fired before gravity settles the player.
            lines += ['shot before', 'tp '+c['origin'], 'spawners']
        else:
            lines += ['tp '+c['origin'], 'wait .35', 'pos']
        trigger = {('Adv11aCorridor','SpiderLarge0'): 'Spider1',
                   ('Ch4Spongify','Imp1'): 'Imps1',
                   ('Ch4Spongify','SpiderLarge3'): 'Spider2'}.get((c['map'], c['target']))
        if trigger:
            lines += ['trigger '+trigger, 'wait 1.4']
        if c['target'] == 'SpongifyPad0':
            lines += ['aim SpongifyPad0', 'shot gated', 'trigger StalagA', 'wait .45']
        if c['target'] != 'InvisibleSpawn0':
            lines += ['shot before']
        lines += ['aim '+c['target'], 'wait 2.5', 'shot after']
    return '\n'.join(lines+['wait .2', 'stop'])+'\n'


def play(batch, name):
    c = CASES[name]
    folder = batch/name
    folder.mkdir()
    slot = dict(mapPath=c['map']+'.unr', state=c['state'], currentState=c['state'], health=100)
    (folder/'start.json').write_text(json.dumps(slot))
    (folder/'actions.input').write_text(route(c))
    cmd = [sys.executable, str(ROOT/'tools/run_mechanics_route.py'), batch.name+'-'+name,
           '--slot', str(folder/'start.json'), '--route', str(folder/'actions.input'),
           '--exe', str(PLAYER), '--timeout', '160', '--flag=-popupwindow']
    result = subprocess.run(cmd, cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    if result.returncode:
        (folder/'error.txt').write_bytes(result.stdout)
    return name


def effects(c):
    t = c['target']
    patterns = {
        'firecrab': f'Spell 22 hit {t} (Crab)',
        'orangesnail': f'Spell 22 hit {t} (Snail)',
        'spiderlarge': f'Forest spider {t} Rictusempra hit',
        'imp': f'Flipendo stunned {t}',
        'diffindo': f'Diffindo removed {t}:',
        'spikyplant': f'{t} fired 10 spikes (Wilting)',
        'chest': f'Dropped item {t}/',
        'bronze': f'Spell 13 hit {t} (Cauldron)',
        'ecto': f'Skurge cleared {t},',
        'spongify': f'Spongify enabled {t} for 30.00s',
        'gridmover': f'GridMover {t} reached',
        'invisiblespawn': f'Dropped item {t}/0 (Jellybean)',
        'bowtruckle': f'Dropped item {t}/bark (WiggentreeBark)',
    }
    return next(value for prefix,value in patterns.items() if t.lower().startswith(prefix))


def check(c, log):
    t = c['target']
    if 'actions' in c:
        states = re.findall(rf'^LUMOSFIX STATE name={t} .*? lit=(\d+) .*?active_flames=(\d+)', log, re.M)
        on = ('1', '3' if t == 'CandlesWallTripleCandle17' else '1')
        off = ('0', '0')
        expected = [off,on,off] if t in ('CandlesPlainCandle0','WoodFireplaceLogs0') else [on,off,on]
        if states != expected:
            return f'expected lit/flames {expected}, observed {states}'
        return ''
    if t == 'SpongifyPad0':
        _, gated, log = log.partition('MECH AIM SpongifyPad0 hit=False')
        _, triggered, log = log.partition('MECH CMD trigger StalagA ')
        if not gated or not triggered:
            return 'expected inactive pad before StalagA'
    events = [f'MECH CMD aim {t} pos=', f"Scripted spell {c['spell']} aimed at {t}",
              f'MECH AIM {t} hit=True', effects(c)]
    for event in events:
        _, found, log = log.partition(event)
        if not found:
            return 'missing '+event
    return ''


def assess(batch, name):
    c = CASES[name]
    folder = ROUTES/(batch.name+'-'+name)
    def read(file):
        path = folder/file
        return path.read_text(encoding='utf-8-sig', errors='replace') if path.exists() else ''
    log = read('player.log')
    errors = []
    if read('exit.txt').strip() != '0' or (batch/name/'error.txt').exists():
        errors.append('runner exit '+(read('exit.txt').strip() or 'missing'))
    stamp = (batch/'build.txt').read_text(encoding='utf-8-sig').strip()
    # MechanicsQA may attach before MapPath is assigned. The loader names
    # the actual map after activation, independently of the state trace.
    for marker in ['Campaign build '+stamp, f"Loaded campaign slot 6: {c['map']}.unr"]:
        if marker not in log.splitlines():
            errors.append('missing '+marker)
    states = re.findall(r'^MECH MAP \S* state=(\S+)$', log, re.M)
    if not states or states[0] != c['state']:
        errors.append(f"expected {c['state']}, observed {states}")
    if read('route.input') != route(c) or 'MECH CMD stop ' not in log:
        errors.append('wrong or incomplete route')
    if re.search(r'\w+Exception:|^MECH UNKNOWN|^ERROR:', log, re.M):
        errors.append('runtime error')
    issue = check(c, log)
    if issue:
        errors.append(issue)
    if (batch/'changed.txt').exists():
        errors.append('build changed')
    return [name, 'FAIL' if errors else 'PASS', '; '.join(errors)]


def hashes():
    return {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in
            (PLAYER, PLAYER.parent/'Campaign_Data/Managed/Assembly-CSharp.dll')}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--only', nargs='+', choices=CASES)
    parser.add_argument('--jobs', type=int, default=4)
    parser.add_argument('--recheck', type=Path)
    args = parser.parse_args()
    if args.recheck:
        batch = args.recheck.resolve()
        names = json.loads((batch/'selection.json').read_text())
    else:
        names = list(dict.fromkeys(args.only or CASES))
        batch = ROOT/'Verification/SpellRoutes'/datetime.datetime.now().strftime('spelltests-%Y%m%d-%H%M%S')
        batch.mkdir(parents=True)
        (batch/'selection.json').write_text(json.dumps(names, indent=2))
        (batch/'build.txt').write_bytes((PLAYER.parent/'Campaign_Data/build-time.txt').read_bytes())
        before = hashes()
        (batch/'sha256.json').write_text(json.dumps(before, indent=2))
        print(batch, flush=True)
        with concurrent.futures.ThreadPoolExecutor(args.jobs) as pool:
            jobs = [pool.submit(play, batch, name) for name in names]
            for job in concurrent.futures.as_completed(jobs):
                print(*assess(batch, job.result()), flush=True)
        if hashes() != before:
            (batch/'changed.txt').write_text('Player changed during run')
    rows = [assess(batch, name) for name in names]
    report = 'rechecked.csv' if args.recheck else 'results.csv'
    with (batch/report).open('w', encoding='utf8', newline='') as stream:
        writer = csv.writer(stream, lineterminator='\n')
        writer.writerow(['test','status','errors'])
        writer.writerows(rows)
    passed = sum(row[1]=='PASS' for row in rows)
    print(batch.name, passed, '/', len(rows))
    return int(passed != len(rows))


if __name__ == '__main__':
    raise SystemExit(main())
