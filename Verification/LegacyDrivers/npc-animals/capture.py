from pathlib import Path
import datetime
import subprocess
import sys

qa_dir = Path(__file__).resolve().parent
campaign = Path.cwd().resolve() / 'hp2_campaign'
verify_root = campaign / 'Builds' / 'Verification'
game = str(campaign / 'Builds' / 'Windows' / 'Campaign.exe')
game_data = str(campaign / 'GameData')
cases = {
    'spongify': ('Ch4Spongify', 'GState115', 11),
    'card': ('Ch6WizardCard', 'GState180', 18),
    'credits': ('Credits', 'GState180', 10),
    'privet': ('PrivetDr', 'GState000', 14),
}
stamp = datetime.datetime.now().strftime('%Y%m%d-%H%M%S')
lock = verify_root / '.campaign.lock'
handle = lock.open('xb')
try:
    for key in sys.argv[1:]:
        for attempt in (1, 2):
            run = f'npc-animal-capture-{key}-{stamp}-{attempt}'
            print('RUN', run, flush=True)
            if key == 'grand':
                subprocess.run([
                    sys.executable, str(campaign / 'tools' / 'run_mechanics_route.py'), run,
                    '--route', str(qa_dir / 'grand-alt.input'), '--map', 'Grandstaircase_hub',
                    '--state', 'GState040', '--timeout', '25',
                ])
                folder = verify_root / 'Routes' / run
            else:
                map_name, state, seconds = cases[key]
                folder = verify_root / 'Routes' / run
                folder.mkdir()
                args = [
                    game, '--game-data', game_data, '--map', map_name, '--play-map', '--game-state', state,
                    '--capture-frame', str(folder / 'camera.png'), '--capture-display', '--capture-after', str(seconds),
                    '--verify-scenes', '--trace-cutscene-lines',
                    '-screen-fullscreen', '0', '-screen-width', '960', '-screen-height', '540',
                    '-logFile', str(folder / 'player.log')
                ]
                try:
                    proc = subprocess.run(args, timeout=seconds + 20)
                    (folder / 'exit.txt').write_text(str(proc.returncode), encoding='utf-8')
                except subprocess.TimeoutExpired:
                    (folder / 'exit.txt').write_text('timeout', encoding='utf-8')
            log = folder / 'player.log'
            if key != 'privet' and log.exists():
                subprocess.run([sys.executable, str(qa_dir / 'verify.py'), key, str(log)])
finally:
    handle.close()
    lock.unlink()
