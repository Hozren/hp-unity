import sys
import time
from pathlib import Path
import subprocess

lock = Path.cwd().resolve() / 'hp2_campaign' / 'Builds' / 'Verification' / '.campaign.lock'
deadline = time.monotonic() + 105
while lock.exists():
    if time.monotonic() >= deadline:
        raise SystemExit('Waiting for the preceding Fawkes runs to release the shared lock timed out')
    time.sleep(.3)
runner = Path(__file__).resolve().parent / 'launch.py'
raise SystemExit(subprocess.run([sys.executable, str(runner), 'grounds']).returncode)
