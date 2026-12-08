import ctypes
from ctypes import wintypes
import json
import os
from pathlib import Path
import shutil
import subprocess
import time

root = Path.cwd() / "hp2_campaign"
exe = root / "Builds/Windows/Campaign.exe"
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


def run(kind, suffix):
    map_name, state, objective = {
        "dorm": ("Entryhall_hub", "GState010", "PC_Hry_GoToGCR_01"),
        "willow": ("Adv1Willow", "GState000", "PC_Hry_ObTxt_04"),
        "cauldron": ("Grandstaircase_hub", "GState020", None),
    }[kind]
    name = f"global-hud-{kind}-20261208-193549-fixed-{suffix}"
    out = root / "Builds/Verification/Routes" / name
    out.mkdir()
    profile = Path(__file__).parent / name
    profile.mkdir()
    slot = profile / "campaign-slot-6.json"
    slot.write_text(json.dumps({"mapPath":str(root / "GameData/Maps" / f"{map_name}.unr"),
                               "state":state, "currentState":state, "health":100}), encoding="ascii")
    route = profile / "route.input"
    if kind == "dorm":
        inputs = "wait 1\nwaitdone 45\nwait 0.65\nshot gameplay\npause\nshot pause\npause\nstop\n"
    elif kind == "cauldron":
        inputs = ("wait 1\nwaitdone 45\nwait 0.65\nshot before-hint\ntp -130.721 10.23 -7.829\n"
                  "wait 0.35\nshot hint\nwait 5\nshot after-hint\nwait 0.25\nstop\n")
    else:
        inputs = "wait 1\npos\nwait 0.65\nshot gameplay\nwait 0.25\nstop\n"
    route.write_text(inputs, encoding="ascii")
    log = out / "player.log"
    driver = "HP2_MECH_QA_FILE" if kind == "willow" else "HERB_QA_FILE"
    env = os.environ | {"HP2_CAMPAIGN_SAVE_DIR":str(profile), driver:str(route)}
    args = [str(exe), "--game-data", str(root / "GameData"), "--load-slot", "6",
            "--verify-scenes", "-screen-fullscreen", "0", "-screen-width", "960",
            "-screen-height", "540", "-logFile", str(log)]
    with subprocess.Popen(args, env=env) as player:
        try:
            player.wait(timeout=60)
            text = log.read_text(encoding="utf-8", errors="replace")
            assert "Campaign build 2026-12-08 19:35:56 +01:00" in text and player.returncode == 0
            assert f"Loaded campaign slot 6: {map_name}.unr" in text
            if objective:
                assert f"Campaign objective {objective}" in text, "objective not assigned by level"
            shots = ("gameplay.png", "pause.png") if kind == "dorm" else ("gameplay.png",) if kind == "willow" else ("before-hint.png", "hint.png", "after-hint.png")
            for shot in shots:
                shutil.copyfile(profile / shot, out / shot)
            (out / "exit.txt").write_text(str(player.returncode), encoding="ascii")
            print(out, flush=True)
        finally:
            if player.poll() is None:
                player.kill()


for kind in ("dorm", "cauldron", "willow"):
    for suffix in ("A", "B"):
        run(kind, suffix)