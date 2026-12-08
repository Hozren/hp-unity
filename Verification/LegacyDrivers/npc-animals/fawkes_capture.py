import os
import datetime
from pathlib import Path
import shutil
import subprocess

qa = Path(__file__).resolve().parent
campaign = Path.cwd().resolve() / 'hp2_campaign'
verify = campaign / 'Builds' / 'Verification'
player = campaign / 'Builds' / 'Windows' / 'Campaign.exe'
stamp = datetime.datetime.now().strftime('%Y%m%d-%H%M%S')
lock = verify / '.campaign.lock'
handle = lock.open('xb')
try:
    for attempt in (1, 2):
        run = f'npc-animal-fawkes-{stamp}-{attempt}'
        output = verify / 'Routes' / run
        output.mkdir()
        profile = qa / run
        profile.mkdir()
        route = profile / 'fawkes.input'
        shutil.copyfile(qa / 'fawkes.input', route)
        env = dict(os.environ)
        env['HP2_CAMPAIGN_SAVE_DIR'] = str(profile)
        env['HP2_MECH_QA_FILE'] = str(route)
        try:
            result = subprocess.run([
                str(player), '--game-data', str(campaign / 'GameData'), '--map', 'Adv12Chamber',
                '--play-map', '--game-state', 'GState170', '--capture-frame', str(output / 'fawkes.png'),
                '--capture-display', '--capture-after', '80', '--verify-scenes', '--trace-cutscene-lines',
                '-screen-fullscreen', '0', '-screen-width', '960', '-screen-height', '540',
                '-logFile', str(output / 'player.log'),
            ], env=env, timeout=96)
            (output / 'exit.txt').write_text(str(result.returncode), encoding='utf-8')
        except subprocess.TimeoutExpired:
            (output / 'exit.txt').write_text('timeout', encoding='utf-8')
        log = (output / 'player.log').read_text(encoding='utf-8', errors='replace')
        print(run, 'ambient=' + str('Fawkes Fawkes0 loop: Fawkes_eerie_music_loop' in log),
              'flap=' + str('Fawkes_wing_flap audio=True' in log), flush=True)
finally:
    handle.close()
    lock.unlink()
