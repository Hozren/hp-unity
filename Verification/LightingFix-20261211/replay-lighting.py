import argparse, concurrent.futures, hashlib, json, os, subprocess, tempfile
from pathlib import Path

campaign = Path.cwd().resolve() / 'hp2_campaign'
baseline = campaign / 'Verification/LightingAudit'
audit = campaign / 'Verification/LightingFix-20261211'
groups = ('Windows-20261210-231950', 'Windows-Campaign-20261210-231950',
          'Doors-20261210-231950', 'Horizontal-20261210-231950')
def capture_inputs(only_card_locks):
    card_locks = [('Inputs', audit, file) for file in sorted((audit / 'Inputs').rglob('plan.json'))]
    if only_card_locks:
        return card_locks
    return card_locks + [(series, baseline, file) for series in groups
                         for file in sorted((baseline / series).rglob('plan.json'))]


def run(item, player, output):
    series, source, file = item
    plan = json.loads(file.read_text(encoding='utf-8-sig'))
    state = file.parent.parent.name
    dest = audit / output / series / file.relative_to(source / series).parent
    dest.mkdir(parents=True, exist_ok=True)
    plan['output'] = str(dest)
    plan_file = dest / 'plan.json'
    plan_file.write_text(json.dumps(plan, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    cmd = [str(player), '-batchmode', '-force-d3d11', '-logFile', str(dest / 'player.log'),
           '--game-data', str(campaign / 'GameData'), '--map', plan['map'], '--game-state', state]
    with tempfile.TemporaryDirectory(prefix='hp2-light-fix-') as profile:
        env = dict(os.environ, HP2_MOVER_QA_PLAN=str(plan_file), HP2_CAMPAIGN_SAVE_DIR=profile,
                   HP2_MOVER_SEAMS=plan['map'], HP2_MOVER_ATTACHMENT_PROBE='1')
        try:
            code = subprocess.run(cmd, env=env, timeout=170, check=False).returncode
        except subprocess.TimeoutExpired:
            code = 'timeout'
    path = dest / 'observations.json'
    observed = json.loads(path.read_text(encoding='utf-8-sig')) if path.is_file() else {}
    counts = {key: (len(plan[key]), len(observed.get(key, []))) for key in ('panels','attachments','unresolved')}
    print(series, plan['map'], state, dest.name, code, counts, flush=True)
    return dict(series=series, map=plan['map'], state=state, result=str(dest.relative_to(audit)), code=code, counts=counts)

if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--player', type=Path, default=campaign / 'Builds/Windows/Campaign.exe')
    parser.add_argument('--card-locks-only', action='store_true')
    parser.add_argument('--output', default='after')
    args = parser.parse_args()
    player = args.player.resolve()
    stamp = player.parent / 'Campaign_Data/build-time.txt'
    managed = player.parent / 'Campaign_Data/Managed/Assembly-CSharp.dll'
    with managed.open('rb') as stream:
        digest = hashlib.file_digest(stream, 'sha256').hexdigest()
    print('Build:', stamp.read_text(encoding='utf-8-sig'), 'SHA256:', digest, flush=True)
    with concurrent.futures.ThreadPoolExecutor(max_workers=3) as pool:
        summaries = list(pool.map(lambda case: run(case, player, args.output), capture_inputs(args.card_locks_only)))
    (audit / args.output / 'run-summary.json').write_text(json.dumps(summaries, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    if any(row['code'] != 0 or any(a != b for a,b in row['counts'].values()) for row in summaries):
        raise SystemExit(1)
