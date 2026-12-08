import ctypes
from ctypes import wintypes
import json
import os
from pathlib import Path
import shutil
import subprocess
import time

root = Path.cwd() / "hp2_campaign"
exe = root / "Builds/ObjectiveHUD-20261208-192736/Campaign.exe"
user = ctypes.windll.user32
callback_type = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
user.EnumWindows.argtypes = (callback_type, wintypes.LPARAM)
user.GetWindowThreadProcessId.argtypes = (wintypes.HWND, ctypes.POINTER(wintypes.DWORD))
user.GetForegroundWindow.restype = wintypes.HWND
user.SetForegroundWindow.argtypes = (wintypes.HWND,)
user.IsWindowVisible.argtypes = (wintypes.HWND,)
user.keybd_event.argtypes = (wintypes.BYTE, wintypes.BYTE, wintypes.DWORD, ctypes.c_size_t)


def window_for(pid):
    windows = []
    @callback_type
    def collect(hwnd, _):
        actual = wintypes.DWORD()
        user.GetWindowThreadProcessId(hwnd, ctypes.byref(actual))
        if actual.value == pid and user.IsWindowVisible(hwnd):
            windows.append(hwnd)
        return True
    user.EnumWindows(collect, 0)
    return next(iter(windows), None)


def wait_until(condition, deadline, label, player):
    while time.monotonic() < deadline and player.poll() is None:
        if condition():
            return
        time.sleep(.15)
    raise RuntimeError(f"{label} did not appear (exit={player.poll()})")


def run(suffix):
    name = f"willow-objective-20261208-192736-{suffix}"
    out = root / "Builds/Verification/Routes" / name
    out.mkdir()
    profile = Path(__file__).parent / name
    profile.mkdir()
    slot = profile / "campaign-slot-6.json"
    slot.write_text(json.dumps({"mapPath":str(root / "GameData/Maps/Adv1Willow.unr"),
                               "state":"GState000", "currentState":"GState000",
                               "health":100, "objective":"PC_Hry_ObTxt_04"}), encoding="ascii")
    route = profile / "route.input"
    route.write_text("wait 1\npos\nwait 0.65\nshot gameplay\nwait 30\nstop\n", encoding="ascii")
    log = out / "player.log"
    env = os.environ | {"HP2_CAMPAIGN_SAVE_DIR":str(profile), "HP2_MECH_QA_FILE":str(route)}
    args = [str(exe), "--game-data", str(root / "GameData"), "--load-slot", "6",
            "--verify-scenes", "-screen-fullscreen", "0", "-screen-width", "960",
            "-screen-height", "540", "-logFile", str(log)]
    with subprocess.Popen(args, env=env) as player:
        try:
            wait_until((profile / "gameplay.png").exists, time.monotonic() + 65, "gameplay screenshot", player)
            hwnd = window_for(player.pid)
            if hwnd is None:
                raise RuntimeError("test window is unavailable")
            user.SetForegroundWindow(hwnd)
            time.sleep(.25)
            if user.GetForegroundWindow() != hwnd:
                raise RuntimeError("test window is not in the foreground")
            user.keybd_event(0x1B, 0, 0, 0)
            time.sleep(.15)
            user.keybd_event(0x1B, 0, 2, 0)
            time.sleep(.35)
            route.write_text("shot pause\nstop\n", encoding="ascii")
            player.wait(timeout=14)
            text = log.read_text(encoding="utf-8", errors="replace")
            assert "Campaign build 2026-12-08 19:27:43 +01:00" in text and player.returncode == 0
            assert "Loaded campaign slot 6: Adv1Willow.unr" in text
            for shot in ("gameplay.png", "pause.png"):
                shutil.copyfile(profile / shot, out / shot)
            (out / "exit.txt").write_text(str(player.returncode), encoding="ascii")
            print(out, flush=True)
        finally:
            if player.poll() is None:
                player.kill()


for suffix in ("C", "D"):
    run(suffix)
