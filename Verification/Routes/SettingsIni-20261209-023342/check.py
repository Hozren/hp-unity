import argparse
import ctypes
import hashlib
import os
from pathlib import Path
import re
import shutil
import subprocess
import time
from ctypes import wintypes

from PIL import ImageGrab


ROOT = next(path for path in Path(__file__).resolve().parents if (path / "AGENTS.md").is_file())
EXE = ROOT / "Builds/Windows/Campaign.exe"
START_GAME = """; оставь этот комментарий
[Engine.Engine]
AudioDevice=ALAudio.ALAudioSubsystem
[WinDrv.WindowsClient]
WindowedViewportX=960
WindowedViewportY=540
FullscreenViewportX=1024
FullscreenViewportY=768
StartupFullscreen=False
BorderlessFullscreen=True
[ALAudio.ALAudioSubsystem]
MusicVolume = 0.52 ; custom mix
SoundVolume=0.64
[Unrelated.Section]
PluginKey=PreserveMe"""
START_USER = """[Engine.PlayerPawn]
DesiredFOV=94
DefaultFOV=94
MyAutoAim=1
bInvertMouse=False
MouseSensitivity=3
[Engine.HUD]
Crosshair=0
[HGame.Harry]
bMoveWhileCasting=True
[Engine.Input]
F3=SomeUnknownBinding"""

ui = ctypes.windll.user32
ui.SetProcessDPIAware()
ui.GetClientRect.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.RECT)]
ui.ClientToScreen.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.POINT)]
ui.GetWindowThreadProcessId.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.DWORD)]
ui.SetForegroundWindow.argtypes = [wintypes.HWND]
ui.GetForegroundWindow.restype = wintypes.HWND
ui.PostMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]


def check(condition, detail):
    if not condition:
        raise RuntimeError(detail)


def wait_for(predicate, detail, seconds=12):
    expires = time.monotonic() + seconds
    while time.monotonic() < expires:
        value = predicate()
        if value:
            return value
        time.sleep(0.10)
    raise RuntimeError(detail)


def log_content(path):
    return path.read_text(encoding="utf-8", errors="replace") if path.exists() else ""


def window(pid):
    result = []
    callback_type = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)

    @callback_type
    def collect(handle, unused):
        process = wintypes.DWORD()
        ui.GetWindowThreadProcessId(handle, ctypes.byref(process))
        if process.value == pid and ui.IsWindowVisible(handle):
            result.append(handle)
        return True

    ui.EnumWindows(collect, 0)
    return result[0] if result else None


def client(handle):
    rect = wintypes.RECT()
    check(ui.GetClientRect(handle, ctypes.byref(rect)), "Could not get client bounds")
    origin = wintypes.POINT()
    check(ui.ClientToScreen(handle, ctypes.byref(origin)), "Could not locate client area")
    return origin.x, origin.y, rect.right, rect.bottom


def click(handle, x, y):
    left, top, width, height = client(handle)
    scale = min(width, height) / 600
    client_x = round((width - 600 * scale) / 2 + x * scale)
    client_y = round((height - 600 * scale) / 2 + y * scale)
    if ui.GetForegroundWindow() != handle:
        ui.SetForegroundWindow(handle)
        time.sleep(.15)
    ui.SetCursorPos(left + client_x, top + client_y)
    time.sleep(.10)
    ui.mouse_event(0x0002, 0, 0, 0, 0)
    time.sleep(.07)
    ui.mouse_event(0x0004, 0, 0, 0, 0)
    time.sleep(.20)


def snapshot(handle, path):
    left, top, width, height = client(handle)
    ImageGrab.grab((left, top, left + width, top + height), all_screens=True).save(path)


def match_setting(path, key, value):
    return bool(re.search(rf"(?m)^{re.escape(key)}[ \t]*=[ \t]*{re.escape(str(value))}[ \t]*(?:;[^\r\n]*)?\r?$",
                          path.read_text(encoding="utf-8-sig")))


def run_player(directory, log, flags=()):
    log.unlink(missing_ok=True)
    env = os.environ.copy()
    env["HP2_CAMPAIGN_SAVE_DIR"] = str(directory / "slots")
    process = subprocess.Popen([str(EXE), "--config-dir", str(directory), "-logFile", str(log), *flags],
                               cwd=EXE.parent, env=env)
    try:
        wait_for(lambda: "Playing Front_End_Music" in log_content(log), f"Failed to start: {log}", 25)
        handle = wait_for(lambda: window(process.pid), "No player window")
        time.sleep(.5)
        return process, handle
    except Exception:
        if process.poll() is None:
            process.terminate()
        raise


def close(process, handle):
    if process.poll() is None:
        ui.PostMessageW(handle, 0x0010, 0, 0)
        process.wait(12)
    check(process.returncode == 0, f"Player exit {process.returncode}")


def run_case(directory, timeout_cancel, fullscreen):
    directory.mkdir(parents=True, exist_ok=True)
    game = directory / "Game.ini"
    user = directory / "User.ini"
    game.write_bytes(START_GAME.replace("\n", "\r\n").encode("utf-8-sig"))
    user.write_bytes(START_USER.encode("utf-8"))
    original_game = game.read_bytes()
    shutil.copyfile(game, directory / "Game.initial.ini")
    shutil.copyfile(user, directory / "User.initial.ini")
    process, handle = run_player(directory, directory / "edit.log")
    try:
        check(client(handle)[2:] == (960, 540), f"Startup window: {client(handle)}")
        check("INI settings: sound=0.64 music=0.52 sensitivity=0.6 invert=False fov=94"
              in log_content(directory / "edit.log"), "Initial settings did not load")

        click(handle, 300, 318)  # Main > Options (no slots)
        click(handle, 300, 292)  # Sound
        snapshot(handle, directory / "sound-before.png")
        click(handle, 332, 259)  # Sound volume
        click(handle, 397, 327)  # Music volume
        wait_for(lambda: not match_setting(game, "SoundVolume", "0.64") and
                 not match_setting(game, "MusicVolume", "0.52"), "Sound sliders did not write Game.ini")
        click(handle, 105, 561)  # Back
        click(handle, 300, 351)  # Controls
        click(handle, 407, 235)  # Sensitivity
        click(handle, 82, 294)  # Invert
        click(handle, 82, 348)  # Crosshair
        click(handle, 82, 401)  # Auto-aim
        wait_for(lambda: match_setting(user, "bInvertMouse", "True") and
                 match_setting(user, "Crosshair", "1") and match_setting(user, "MyAutoAim", "0") and
                 not match_setting(user, "MouseSensitivity", "3"), "Controls did not write User.ini")
        click(handle, 105, 561)
        click(handle, 300, 232)  # Video
        snapshot(handle, directory / "video-before.png")
        click(handle, 414, 456)  # FOV
        wait_for(lambda: not match_setting(user, "DesiredFOV", "94"), "FOV did not write User.ini")
        saved_audio = game.read_bytes()
        click(handle, 492, 306)  # Next resolution
        click(handle, 300, 383)  # Apply
        wait_for(lambda: client(handle)[2:] != (960, 540), "Video preview did not change client size")
        if timeout_cancel:
            wait_for(lambda: client(handle)[2:] == (960, 540), "Video preview did not time out", 15)
        else:
            click(handle, 105, 561)
            wait_for(lambda: client(handle)[2:] == (960, 540), "Video preview did not cancel")
        check(game.read_bytes() == saved_audio, "Rejected display settings wrote to Game.ini")
        if fullscreen:
            click(handle, 337, 245)
        click(handle, 492, 306)
        click(handle, 300, 383)
        wait_for(lambda: client(handle)[2:] != (960, 540), "Second video preview did not change client size")
        snapshot(handle, directory / "video-confirm.png")
        click(handle, 300, 333)  # Keep
        wait_for(lambda: game.read_bytes() != saved_audio, "Keep did not write Game.ini")
        size = client(handle)[2:]
        check(match_setting(game, "StartupFullscreen", str(fullscreen)), "Saved wrong screen mode")
        if not fullscreen:
            check(match_setting(game, "WindowedViewportX", size[0]) and
                  match_setting(game, "WindowedViewportY", size[1]), "Saved wrong window dimensions")
        else:
            check(match_setting(game, "WindowedViewportX", 960) and match_setting(game, "WindowedViewportY", 540),
                  "Fullscreen overwrote remembered window dimensions")
        check(game.read_bytes().startswith(b"\xef\xbb\xbf") and
              "оставь этот комментарий" in game.read_text(encoding="utf-8-sig") and
              b" ; custom mix\r\n" in game.read_bytes() and b"PluginKey=PreserveMe" in game.read_bytes(),
              "Game.ini lost its original bytes, comment or unrelated key")
        check(b"F3=SomeUnknownBinding" in user.read_bytes(), "User.ini lost the unknown binding")
        check(game.read_bytes() != original_game, "No changes to Game.ini")
    finally:
        close(process, handle)

    saved = (game.read_bytes(), user.read_bytes())
    def read_saved(path, key):
        return re.search(rf"(?m)^{key}[ \t]*=[ \t]*([^;\r\n]+)", path.read_text(encoding="utf-8-sig"))[1].strip()

    process, handle = run_player(directory, directory / "restart.log")
    try:
        check(client(handle)[2:] == size, f"Restart window size {client(handle)[2:]} expected {size}")
        log = log_content(directory / "restart.log")
        sound = float(read_saved(game, "SoundVolume"))
        music = float(read_saved(game, "MusicVolume"))
        sensitivity = float(read_saved(user, "MouseSensitivity")) / 5
        fov = int(read_saved(user, "DesiredFOV"))
        expected = f"sound={sound:.2f} music={music:.2f} sensitivity={sensitivity:g} invert=True fov={fov}"
        check(expected in log, f"Restart did not restore settings: {expected}")
        check("Crosshair=1 MyAutoAim=0 bMoveWhileCasting=True" in log, "Restart did not restore control options")
        click(handle, 300, 318)
        click(handle, 300, 292)
        snapshot(handle, directory / "sound-after-restart.png")
        check((game.read_bytes(), user.read_bytes()) == saved, "Opening settings rewrote saved INIs")
    finally:
        close(process, handle)

    (directory / "result.txt").write_text(
        f"resolution={size[0]}x{size[1]} fullscreen={fullscreen} timeout_cancel={timeout_cancel}\n"
        f"{expected}\n"
        f"assembly_sha256={hashlib.sha256((EXE.parent / 'Campaign_Data/Managed/Assembly-CSharp.dll').read_bytes()).hexdigest()}\n"
        "PASS: change, cancel, confirm, restart, unrelated values preserved\n", encoding="utf-8")


def check_defaults(directory):
    directory.mkdir(parents=True, exist_ok=True)
    game = directory / "Game.ini"
    user = directory / "User.ini"
    check(not game.exists() and not user.exists(), "Defaults check requires a fresh directory")
    log = directory / "defaults.log"
    process, handle = run_player(directory, log,
                                 ("-screen-fullscreen", "0", "-screen-width", "960", "-screen-height", "540"))
    try:
        check(client(handle)[2:] == (960, 540), "Command-line overrides did not take precedence")
        check("INI settings: sound=0.9 music=0.53 sensitivity=1 invert=False fov=90" in log_content(log),
              "Shipped defaults did not load")
        check(not game.exists() and not user.exists(), "Startup wrote to the config folder")
        click(handle, 300, 318)
        click(handle, 300, 292)
        click(handle, 332, 259)
        check(match_setting(game, "SoundVolume", "0.32"), "Could not create Game.ini")
        check(match_setting(game, "WindowedViewportX", "1280"), "Game.ini did not retain shipped defaults")
        click(handle, 105, 561)
        click(handle, 300, 351)
        click(handle, 82, 348)
        check(match_setting(user, "Crosshair", "1"), "Could not create User.ini")
        check(match_setting(user, "MouseSensitivity", "5"), "User.ini did not retain shipped defaults")
    finally:
        close(process, handle)
    (directory / "result.txt").write_text(
        "PASS: loaded defaults, honored CLI display overrides, created original INIs on first change\n",
        encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("directory", type=Path)
    parser.add_argument("--fullscreen", action="store_true")
    parser.add_argument("--defaults", action="store_true")
    args = parser.parse_args()
    if args.defaults:
        check_defaults(args.directory.resolve())
    else:
        run_case(args.directory.resolve(), args.fullscreen, args.fullscreen)
