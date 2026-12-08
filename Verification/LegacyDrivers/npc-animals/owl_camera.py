import os
import datetime
from pathlib import Path
import shutil
import subprocess
import sys

qa = Path(__file__).resolve().parent
campaign = Path.cwd().resolve() / 'hp2_campaign'
verify = campaign / 'Builds' / 'Verification'
player = campaign / 'Builds' / 'Windows' / 'Campaign.exe'
stamp = datetime.datetime.now().strftime('%Y%m%d-%H%M%S')
lock = verify / '.campaign.lock'
handle = lock.open('xb')
try:
    for attempt, seconds in enumerate((7.6, 8.9), 1):
        run = f'npc-animal-spongify-owl-camera-{stamp}-{attempt}'
        output = verify / 'Routes' / run
        output.mkdir()
        profile = qa / run
        profile.mkdir()
        route = profile / 'camera.input'
        shutil.copyfile(qa / 'spongify-slotted.input', route)
        env = dict(os.environ)
        env['HP2_CAMPAIGN_SAVE_DIR'] = str(profile)
        env['HP2_MECH_QA_FILE'] = str(route)
        try:
            result = subprocess.run([
                str(player), '--game-data', str(campaign / 'GameData'), '--map', 'Ch4Spongify',
                '--game-state', 'GState115', '--capture-frame', str(output / 'hedwig-camera.png'),
                '--capture-display', '--capture-after', str(seconds), '--verify-scenes', '--trace-cutscene-lines',
                '-screen-fullscreen', '0', '-screen-width', '960', '-screen-height', '540',
                '-logFile', str(output / 'player.log'),
            ], env=env, timeout=20)
            (output / 'exit.txt').write_text(str(result.returncode), encoding='utf-8')
        except subprocess.TimeoutExpired:
            (output / 'exit.txt').write_text('timeout', encoding='utf-8')
        print(run, flush=True)
finally:
    handle.close()
    lock.unlink()
