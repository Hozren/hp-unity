import datetime
import subprocess
import sys
from pathlib import Path

qa_dir = Path(__file__).resolve().parent
campaign = Path.cwd().resolve() / 'hp2_campaign'
verify_root = campaign / 'Builds' / 'Verification'
cases = {
    'grounds': ('Grounds_hub', 'GState040', 55),
    'grand': ('Grandstaircase_hub', 'GState040', 40),
    'spongify': ('Ch4Spongify', 'GState115', 40),
    'card': ('Ch6WizardCard', 'GState180', 45),
    'credits': ('Credits', 'GState180', 35),
}
stamp = datetime.datetime.now().strftime('%Y%m%d-%H%M%S')
lock = verify_root / '.campaign.lock'
handle = lock.open('xb')
try:
    for key in sys.argv[1:]:
        map_name, state, timeout = cases[key]
        for attempt in (1, 2):
            run = f'npc-animal-{key}-{stamp}-{attempt}'
            print('RUN', run, flush=True)
            result = subprocess.run([
                sys.executable, str(campaign / 'tools' / 'run_mechanics_route.py'), run,
                '--route', str(qa_dir / (key + '.input')), '--map', map_name,
                '--state', state, '--timeout', str(timeout),
            ])
            log = verify_root / 'Routes' / run / 'player.log'
            if log.exists():
                subprocess.run([sys.executable, str(qa_dir / 'verify.py'), key, str(log)])
            print('END RUN', run, result.returncode, flush=True)
finally:
    handle.close()
    lock.unlink()
