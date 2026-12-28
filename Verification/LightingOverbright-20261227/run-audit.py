import argparse
import concurrent.futures
import csv
import json
import os
import subprocess
import tempfile
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
CAMPAIGN = Path(__file__).resolve().parents[2]
AUDIT = CAMPAIGN / 'Verification/LightingOverbright-20261227'
PLAYER = CAMPAIGN / 'Builds/Windows/Campaign.exe'
TOOL = CAMPAIGN / 'tools/LightingRiskAudit/bin/Release/net9.0/LightingRiskAudit.dll'
STATES = {
    'Adv11aCorridor': 'GState000', 'Adv11bSecrets': 'GState000', 'Adv1Willow': 'GState000',
    'Adv3DungeonQuest': 'GState060', 'Adv4Greenhouse': 'GState000', 'Adv6Goyle': 'GState115',
    'Adv7SlythComRoom': 'GState130',
    'Adv8Forest': 'GState150', 'Ch1Rictusempra': 'GState000', 'Ch2Skurge': 'GState000',
    'Ch3Diffindo': 'GState090', 'Ch4Spongify': 'GState140', 'Ch6WizardCard': 'GState000',
    'Ch7Gryffindor': 'GState000', 'Entryhall_hub': 'GState020', 'Grandstaircase_hub': 'GState020',
    'GreatHall_G': 'GState000', 'Grounds_hub': 'GState000', 'Grounds_Night': 'GState000',
    'Quidditch': 'GState000', 'Quidditch_Intro': 'GState000', 'Adv9Aragog': 'GState000',
    'Duel04': 'GState000', 'Duel05': 'GState000',
}
FRAMES = {
    'Adv11aCorridor': ['Mover2'],
    'Adv1Willow': ['Mover1'],
    'Adv3DungeonQuest': ['Mover26', 'Mover27', 'Mover42', 'Mover68'],
    'Adv7SlythComRoom': ['Mover27'],
    'Ch3Diffindo': ['ElevatorMover1', 'Mover76', 'Mover77'],
    'Ch4Spongify': ['Mover91', 'Mover92'],
    'Ch6WizardCard': ['Mover30'],
    'Entryhall_hub': ['Mover4', 'Mover5'],
    'Grandstaircase_hub': ['ElevatorMover0', 'ElevatorMover3', 'Mover61', 'Mover15', 'Mover16',
                            'Mover26', 'Mover27'],
    'GreatHall_G': ['Mover19'],
    'Grounds_Night': ['Mover3'],
    'Grounds_hub': ['Mover28', 'Mover18', 'Mover26'],
    'Quidditch': ['Mover24', 'Mover0', 'Mover16'],
    'Quidditch_Intro': ['Mover4'],
    'Duel04': ['Mover1', 'Mover2'],
    'Duel05': ['Mover1', 'Mover2'],
}


def affected():
    result = defaultdict(list)
    with open(AUDIT / 'all-affected.csv', encoding='utf-8-sig') as stream:
        for row in csv.DictReader(stream):
            result[row['map']].append(row['mover'])
    return result


def run_plan(plan_file, state, timeout=170):
    plan = json.loads(plan_file.read_text(encoding='utf-8-sig'))
    out = Path(plan['output'])
    out.mkdir(parents=True, exist_ok=True)
    cmd = [str(PLAYER), '-batchmode', '-force-d3d11', '-logFile', str(out / 'player.log'),
           '--game-data', str(CAMPAIGN / 'GameData'), '--map', plan['map'], '--game-state', state]
    with tempfile.TemporaryDirectory(prefix='hp2-light-overbright-') as profile:
        env = dict(os.environ, HP2_MOVER_QA_PLAN=str(plan_file), HP2_CAMPAIGN_SAVE_DIR=profile,
                   HP2_MOVER_SEAMS=plan['map'], HP2_MOVER_ATTACHMENT_PROBE='1')
        try:
            code = subprocess.run(cmd, env=env, timeout=timeout, check=False).returncode
        except subprocess.TimeoutExpired:
            code = 'timeout'
    observations = json.loads((out / 'observations.json').read_text(encoding='utf-8-sig')) if (out / 'observations.json').is_file() else {}
    return dict(map=plan['map'], state=state, result=str(out.relative_to(AUDIT)), code=code,
                panels=len(observations.get('panels', [])),
                baked=[p['mover'] for p in observations.get('panels', []) if p.get('bakedAtlas')],
                shaders=sorted({s for p in observations.get('panels', []) for s in (p.get('shaders') or [])}),)


def make_and_run(case, phase, screenshots):
    map_name, movers, state, pass_no, tag = case
    out = AUDIT / phase / tag / map_name / state / f'pass-{pass_no}'
    out.mkdir(parents=True, exist_ok=True)
    plan_file = out / 'plan.json'
    subprocess.run(['dotnet', str(TOOL), '--plan', str(CAMPAIGN / 'GameData/Maps' / f'{map_name}.unr'),
                    ','.join(movers), str(out), state, 'single', 'true' if screenshots else 'false'],
                   check=True, stdout=subprocess.DEVNULL)
    return run_plan(plan_file, state)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--phase', required=True)
    parser.add_argument('--mode', choices=['all', 'frames'], required=True)
    parser.add_argument('--passes', type=int, default=2)
    parser.add_argument('--maps', nargs='*')
    parser.add_argument('--workers', type=int, default=2)
    args = parser.parse_args()
    source = affected() if args.mode == 'all' else FRAMES
    cases = []
    for map_name, movers in sorted(source.items()):
        if args.maps and map_name not in args.maps:
            continue
        state = STATES[map_name]
        for pass_no in range(1, args.passes + 1):
            cases.append((map_name, movers, state, pass_no, 'all' if args.mode == 'all' else 'frames'))
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.workers) as pool:
        results = list(pool.map(lambda case: make_and_run(case, args.phase, args.mode == 'frames'), cases))
    summary = AUDIT / args.phase / (args.mode + '-summary.json')
    summary.write_text(json.dumps(results, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(results, ensure_ascii=False, indent=2))
