import ctypes as ct
from ctypes import wintypes as wt
import importlib.util
import json
import os
from pathlib import Path
import subprocess
import sys
import time

from PIL import ImageChops, ImageGrab, ImageStat


OUTPUT = Path(sys.argv[1]).resolve()
ROOT = OUTPUT.parents[1]
PLAYER = ROOT / 'Builds/Windows/Campaign.exe'
DRIVER = ROOT / 'Verification/Routes/F1DebugPanel/windows_input.py'
spec = importlib.util.spec_from_file_location('windows_input_base', DRIVER)
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
ui = base.UI
ui.GetClipCursor.argtypes = (ct.POINTER(wt.RECT),)
ui.GetCursorPos.argtypes = (ct.POINTER(wt.POINT),)
ui.ShowWindow.argtypes = (wt.HWND, ct.c_int)
ui.SetWindowPos.argtypes = (wt.HWND, wt.HWND, ct.c_int, ct.c_int, ct.c_int, ct.c_int, wt.UINT)


def cursor_clip():
    bounds = wt.RECT()
    if not ui.GetClipCursor(ct.byref(bounds)):
        raise RuntimeError('GetClipCursor failed')
    return bounds.left, bounds.top, bounds.right, bounds.bottom


def cursor_pos():
    position = wt.POINT()
    ui.GetCursorPos(ct.byref(position))
    return position.x, position.y


def desktop_bounds():
    left, top, width, height = (ui.GetSystemMetrics(k) for k in (76, 77, 78, 79))
    return left, top, left + width, top + height


def run(name, health, target_x=None):
    out = OUTPUT / name
    out.mkdir()
    saves = out / 'slots'
    saves.mkdir()
    config = out / 'config'
    config.mkdir()
    fixture = {
        'mapPath': str(ROOT / 'GameData/Maps/Adv6Goyle.unr'),
        'state': 'GState110', 'currentState': 'GState110',
        'health': health, 'spells': [1, 4, 13, 22, 20], 'wiggenwellPotions': 2,
    }
    (out / 'initial-slot.json').write_text(json.dumps(fixture, indent=2) + '\n', encoding='utf-8')
    (saves / 'campaign-slot-1.json').write_text(json.dumps(fixture), encoding='utf-8')
    (config / 'Game.ini').write_text(
        '[WinDrv.WindowsClient]\nWindowedViewportX=960\nWindowedViewportY=600\n'
        'StartupFullscreen=False\nBorderlessFullscreen=False\n', encoding='utf-8')
    log = out / 'player.log'
    env = os.environ.copy()
    env['HP2_CAMPAIGN_SAVE_DIR'] = str(saves)
    for key in ('HP2_MECH_QA_FILE', 'HERB_QA_FILE'):
        env.pop(key, None)
    process = subprocess.Popen([
        str(PLAYER), '--load-slot', '1', '--config-dir', str(config), '-logFile', str(log),
        '-screen-fullscreen', '0', '-screen-width', '960', '-screen-height', '600',
    ], cwd=PLAYER.parent, env=env)

    def log_text():
        return log.read_text(encoding='utf-8', errors='replace') if log.exists() else ''

    def record(message):
        print(f'{name} {message}', flush=True)
        with (out / 'result.txt').open('a', encoding='utf-8') as stream:
            stream.write(message + '\n')

    def focus():
        if ui.GetForegroundWindow() != handle:
            ui.keybd_event(0x12, 0, 0, 0)
            ui.SetForegroundWindow(handle)
            ui.keybd_event(0x12, 0, 2, 0)
        base.wait_for(lambda: ui.GetForegroundWindow() == handle, 'Game must be focused')

    def check_lock(label):
        def locked():
            x, y, width, height = base.bounds(handle)
            left, top, right, bottom = cursor_clip()
            return (x <= left <= right <= x + width and y <= top <= bottom <= y + height)

        try:
            base.wait_for(locked, f'Expected confined cursor at {label}', 5)
        except RuntimeError:
            record(f'{label} cursor clip={cursor_clip()}, client={base.bounds(handle)}, cursor={cursor_pos()}, focused={ui.GetForegroundWindow() == handle}')
            capture('capture-failure')
            raise
        record(f'{label} cursor clip={cursor_clip()}, client={base.bounds(handle)}')

    def check_free(label):
        base.wait_for(lambda: cursor_clip() == desktop_bounds(), f'Expected free cursor at {label}', 5)
        record(f'{label} cursor clip={cursor_clip()}')

    def capture(label):
        left, top, width, height = base.bounds(handle)
        image = ImageGrab.grab((left, top, left + width, top + height), all_screens=True)
        image.save(out / f'{label}.png')
        return image.crop((width // 5, height // 5, width * 4 // 5, height * 3 // 4))

    def difference(before, after):
        return sum(ImageStat.Stat(ImageChops.difference(before, after)).mean) / 3

    try:
        handle = base.wait_for(lambda: base.window(process.pid), 'No Campaign window')
        focus()
        base.wait_for(lambda: 'Loaded campaign slot 1: Adv6Goyle.unr' in log_text(), 'Map did not load', 45)
        focus()
        record(f'Desktop {desktop_bounds()}, monitors={ui.GetSystemMetrics(80)}')
        check_lock('Before first click')
        base.press(0x1B)
        check_free('Escape pause')
        if target_x is not None:
            ui.SetWindowPos(handle, None, target_x, 80, 0, 0, 0x0005)
            base.wait_for(lambda: abs(base.bounds(handle)[0] - target_x) < 30, 'Game window did not move to the requested display')
        base.press(0x1B)
        check_lock('After resume')

        ui.ShowWindow(handle, 6)
        base.wait_for(lambda: ui.GetForegroundWindow() != handle, 'Game must lose focus')
        check_free('After minimize')
        ui.ShowWindow(handle, 9)
        focus()
        check_lock('After focus return')

        time.sleep(1.5)
        idle = capture('idle')
        ui.keybd_event(0x20, 0, 0, 0)
        time.sleep(.08)
        ui.keybd_event(0x20, 0, 2, 0)
        time.sleep(.12)
        space = capture('space')
        if health < 100:
            base.wait_for(lambda: 'Drank Wiggenwell potion: health=100, remaining=1' in log_text(),
                          'Space did not consume potion and heal player', 8)
            record('Space restored health to 100 and consumed one potion')
        else:
            if 'Drank Wiggenwell' in log_text():
                raise AssertionError('Space consumed a potion at full health')
            record(f'Space at full health, mean image difference {difference(idle, space):.2f}')

        time.sleep(.4)
        before_jump = capture('before-right-click')
        ui.mouse_event(0x0008, 0, 0, 0, 0)
        time.sleep(.08)
        ui.mouse_event(0x0010, 0, 0, 0, 0)
        time.sleep(.12)
        jump = capture('right-click')
        jump_difference = difference(before_jump, jump)
        record(f'Right-click mean image difference {jump_difference:.2f}')
        if jump_difference < 2.0 or (health == 100 and difference(idle, space) >= jump_difference / 2):
            raise AssertionError('Right-click jump was not distinguishable from the idle or Space frame')

        left, top, right, bottom = desktop_bounds()
        outside_x = right - 2 if base.bounds(handle)[0] < 0 else left + 2
        ui.SetCursorPos(outside_x, top + (bottom - top) // 2)
        cx, cy = cursor_pos()
        lx, ly, rx, ry = cursor_clip()
        if not (lx - 1 <= cx <= rx and ly - 1 <= cy <= ry):
            raise AssertionError(f'Cursor escaped to {(cx, cy)}, clip={(lx, ly, rx, ry)}')
        record(f'Pointer move across monitors clipped to {(cx, cy)}')
    finally:
        if process.poll() is None:
            if 'handle' in locals():
                ui.PostMessageW(handle, 0x10, 0, 0)
            try:
                process.wait(timeout=8)
            except subprocess.TimeoutExpired:
                process.terminate()
                process.wait(timeout=8)


run('full-health', 100, 80)
run('injured', 60, desktop_bounds()[0] + 80 if desktop_bounds()[0] < 0 else None)
