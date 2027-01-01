"""Replay combat regressions on Windows or evaluate a previously recorded batch."""
import argparse
import concurrent.futures
import csv
import datetime
import hashlib
import json
import os
import pathlib
import re
import subprocess
import sys

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[1]
CASES = json.loads((HERE / 'cases.json').read_text())
PLAYER = pathlib.Path(os.environ.get('HP2_TEST_PLAYER', ROOT / 'Builds/Windows/Campaign.exe')).resolve()


def play(job):
    batch, name = job
    case = CASES[name]
    run = batch.name + '-' + name
    start = ['--map', case['map'], '--state', case['state']]
    if name == 'aragog' and (batch / 'hunt.json').exists():
        start = ['--slot', str(batch / 'hunt.json')]
    cmd = [sys.executable, str(ROOT / 'tools/run_mechanics_route.py'), run,
           '--route', str(HERE / (name + '.input')), *start,
           '--exe', str(PLAYER), '--timeout', '150', '--flag=-popupwindow']
    result = subprocess.run(cmd, cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    if result.returncode:
        (batch / (name+'.error.txt')).write_bytes(result.stdout)
    print(run, result.returncode, flush=True)


def launch(names, prefix='combat'):
    batch = ROOT / 'Verification/CombatRoutes' / (prefix + datetime.datetime.now().strftime('-%Y%m%d-%H%M%S'))
    batch.mkdir(parents=True)
    if 'aragog' in names:
        slot = json.loads((HERE / 'aragog-hunt.json').read_text(encoding='utf-8-sig'))
        slot['mapPath'] = 'Adv9Aragog.unr'
        (batch / 'hunt.json').write_text(json.dumps(slot), encoding='utf8')
    (batch / 'tests.json').write_text(json.dumps(names, indent=2) + '\n')
    binaries = (PLAYER, PLAYER.parent / 'Campaign_Data/Managed/Assembly-CSharp.dll')
    (batch/'build.txt').write_bytes((PLAYER.parent/'Campaign_Data/build-time.txt').read_bytes())
    for binary in binaries:
        (batch / (binary.name+".sha256")).write_text(hashlib.sha256(binary.read_bytes()).hexdigest()+"\n")
    with concurrent.futures.ThreadPoolExecutor(max_workers=3) as pool:
        list(pool.map(play, [(batch, name) for name in names]))
    for binary in binaries:
        if hashlib.sha256(binary.read_bytes()).hexdigest() != (batch / (binary.name+".sha256")).read_text().strip():
            (batch / 'changed.txt').write_text('Player changed during suite')
    return batch



def check(name, folder, stamp, inputs=HERE):
    case = CASES[name]
    errors = []
    def read(file):
        path = folder / file
        return path.read_text(encoding='utf-8-sig', errors='replace').strip() if path.exists() else ''

    log = read('player.log')
    commands = (inputs / (name + '.input')).read_text(encoding='utf-8-sig').strip()
    if read('route.input') != commands:
        errors.append('wrong route')
    if read('exit.txt') != '0':
        errors.append('exit=' + (read('exit.txt') or 'missing'))
    if 'Campaign build ' + stamp not in log.splitlines():
        errors.append('build mismatch')
    if (folder / 'initial-slot-6.json').exists():
        if f"Loaded campaign slot 6: {case['map']}.unr" not in log.splitlines() or not re.search(
                rf"^MECH MAP \S* state={case['state']}$", log, re.M):
            errors.append('wrong slot start')
    elif f"MECH MAP {case['map']}.unr state={case['state']}" not in log.splitlines():
        errors.append('wrong start')
    if re.search(r'\w+Exception:|^MECH UNKNOWN|^DRV RESPAWN|^ERROR:', log, re.M):
        errors.append('driver or runtime error')
    if not re.search(r'^MECH CMD stop\b', log, re.M):
        errors.append('incomplete')
    hp = [int(x) for x in re.findall(r'^MECH HEALTH (\d+)$', log, re.M)]
    if len(hp) != commands.splitlines().count('health'):
        errors.append('missing HP readings')
    if case['event'] not in log:
        errors.append('missing ' + case['event'])
    # Map starts use a fresh, full-health profile. Account for every hit,
    # including those that occur before the first explicit health sample.
    current = 100
    hits = []
    confirmed = False
    for line in log.splitlines():
        damage = re.fullmatch(r'Harry damaged (\d+) \(raw (\d+)\), health (\d+)', line)
        if damage:
            amount, raw, remaining = map(int, damage.groups())
            if current - amount != remaining or remaining <= 0:
                errors.append('unexpected health transition: ' + line)
            current = remaining
            if raw == case['raw']:
                hits.append(amount)
                if amount != case['damage']:
                    errors.append('wrong damage: ' + line)
        sample = re.fullmatch(r'MECH HEALTH (\d+)', line)
        if sample:
            if int(sample[1]) != current:
                errors.append(f'expected HP {current}, got {sample[1]}')
            elif hits:
                confirmed = True
    if not hits:
        errors.append(f"no damage {case['damage']} (raw {case['raw']})")
    elif not confirmed:
        errors.append('HP loss not confirmed')
    return '/'.join(map(str, hp)), len(hits), errors


def evaluate(batch):
    stamp = (batch / 'build.txt').read_text(encoding='utf-8-sig').strip()
    selection = batch / 'tests.json'
    names = json.loads(selection.read_text()) if selection.exists() else list(CASES)
    passed = 0
    with (batch / 'results.csv').open('w', newline='', encoding='utf-8') as stream:
        writer = csv.writer(stream)
        writer.writerow(['test', 'status', 'health', 'hits', 'errors'])
        for name in names:
            folder = ROOT / 'Verification/Routes' / (batch.name + '-' + name)
            hp, hits, errors = check(name, folder, stamp)
            if (batch / (name + '.error.txt')).exists():
                errors.append('runner failure')
            if (batch / 'changed.txt').exists():
                errors.append('player changed during suite')
            status = 'FAIL' if errors else 'PASS'
            passed += not errors
            print(status, name, hp, *errors)
            writer.writerow([name, status, hp, hits, '; '.join(errors)])
    print(batch.name, passed, '/', len(names))
    return int(passed != len(names))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('batch', nargs='?', type=pathlib.Path, help='Recheck existing logs only')
    parser.add_argument('--only', nargs='+', choices=CASES, help='Run selected scenarios')
    parser.add_argument('--hunt', action='store_true', help='Compatibility flag. The damage test always starts in Hunt.')
    args = parser.parse_args()
    if args.batch and args.only:
        parser.error('--only is for new runs')
    names = list(dict.fromkeys(args.only or CASES))
    if args.hunt and (args.batch or 'aragog' not in names):
        parser.error('--hunt requires a new Aragog run')
    raise SystemExit(evaluate(args.batch or launch(names)))
