import ctypes
from ctypes import wintypes
import itertools
from pathlib import Path
import shutil
import subprocess
import sys
import threading
import time
from types import SimpleNamespace

sys.path.insert(0, str(Path.cwd() / "tools"))
sys.dont_write_bytecode = True
import run_route


def keyboard_probe(player, log_path):
    user = ctypes.windll.user32
    user.GetForegroundWindow.restype = wintypes.HWND
    user.GetWindowThreadProcessId.argtypes = (wintypes.HWND, ctypes.POINTER(wintypes.DWORD))
    user.keybd_event.argtypes = (wintypes.BYTE, wintypes.BYTE, wintypes.DWORD, ctypes.c_size_t)

    def player_has_focus():
        foreground_pid = wintypes.DWORD()
        window = user.GetForegroundWindow()
        if window:
            user.GetWindowThreadProcessId(window, ctypes.byref(foreground_pid))
        return foreground_pid.value == player.pid

    report = log_path.with_name("keyboard-probe.txt")
    shutil.copyfile(__file__, log_path.with_name("keyboard-probe.py"))
    pulse_count = 0
    skipped = 0
    with report.open("w", encoding="utf-8", buffering=1) as output:
        output.write(f"Target Campaign PID {player.pid}. Input is restricted to its foreground window.\n")
        tracing = False
        keys = itertools.cycle((0x26, 0x25, 0x28, 0x27))
        while player.poll() is None:
            try:
                log = log_path.read_text(encoding="utf-8", errors="replace")
            except OSError:
                time.sleep(0.06)
                continue
            if "Spell lesson SpellLessonSpongifyTrigger round 1:" in log:
                break
            tracing = tracing or (
                "Spell lesson SpellLessonSpongifyTrigger round 1 requires" in log
                and "sm_bur_playful_01V2" in log
            )
            if not tracing:
                time.sleep(0.06)
                continue
            if not player_has_focus():
                skipped += 1
                time.sleep(0.06)
                continue
            key = next(keys)
            user.keybd_event(key, 0, 1, 0)
            try:
                time.sleep(0.031)
            finally:
                user.keybd_event(key, 0, 3, 0)
            pulse_count += 1
            time.sleep(0.037)
        output.write(f"Arrow presses {pulse_count}, checks without focus {skipped}.\n")


def start_with_probe(cmd, *, env):
    player = subprocess.Popen(cmd, env=env)
    log_path = Path(cmd[cmd.index("-logFile") + 1])
    worker = threading.Thread(target=keyboard_probe, args=(player, log_path), daemon=True)
    workers.append(worker)
    worker.start()
    return player


workers = []
run_route.subprocess = SimpleNamespace(Popen=start_with_probe, TimeoutExpired=subprocess.TimeoutExpired)
result = run_route.main()
for worker in workers:
    worker.join(timeout=2)
raise SystemExit(result)
