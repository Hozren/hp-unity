import argparse
import ctypes
from ctypes import wintypes
from pathlib import Path
import subprocess
import sys
import time

parser = argparse.ArgumentParser()
parser.add_argument("run")
parser.add_argument("key", choices=("yes", "no"))
parser.add_argument("fixture")
args = parser.parse_args()

qa = Path(__file__).resolve().parent
root = Path.cwd() / "hp2_campaign"
game_log = root / "Builds" / "Verification" / "Routes" / args.run / "player.log"
cmd = [sys.executable, str(root / "tools" / "run_mechanics_route.py"), args.run,
       "--route", str(qa / "trader.input"), "--slot", str(qa / args.fixture), "--timeout", "45"]
process = subprocess.Popen(cmd)
user = ctypes.windll.user32
callback_type = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
user.EnumWindows.argtypes = (callback_type, wintypes.LPARAM)
user.GetWindowThreadProcessId.argtypes = (wintypes.HWND, ctypes.POINTER(wintypes.DWORD))
user.IsWindowVisible.argtypes = (wintypes.HWND,)
kernel = ctypes.windll.kernel32
kernel.OpenProcess.restype = wintypes.HANDLE
kernel.OpenProcess.argtypes = (wintypes.DWORD, wintypes.BOOL, wintypes.DWORD)
kernel.QueryFullProcessImageNameW.argtypes = (wintypes.HANDLE, wintypes.DWORD, wintypes.LPWSTR, ctypes.POINTER(wintypes.DWORD))
kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
user.GetForegroundWindow.restype = wintypes.HWND
user.SetForegroundWindow.argtypes = (wintypes.HWND,)
user.PostMessageW.argtypes = (wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM)
user.keybd_event.argtypes = (wintypes.BYTE, wintypes.BYTE, wintypes.DWORD, ctypes.c_size_t)


def campaign_window():
    windows = []

    @callback_type
    def add(hwnd, _):
        if not user.IsWindowVisible(hwnd):
            return True
        pid = wintypes.DWORD()
        user.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
        handle = kernel.OpenProcess(0x1000, False, pid.value)
        if not handle:
            return True
        try:
            size = wintypes.DWORD(4096)
            image = ctypes.create_unicode_buffer(size.value)
            if kernel.QueryFullProcessImageNameW(handle, 0, image, ctypes.byref(size)):
                if Path(image.value) == root / "Builds" / "Windows" / "Campaign.exe":
                    windows.append(hwnd)
        finally:
            kernel.CloseHandle(handle)
        return True

    user.EnumWindows(add, 0)
    return windows[0] if len(windows) == 1 else None


while process.poll() is None:
    if game_log.exists() and "Vendor ready" in game_log.read_text(encoding="utf-8", errors="replace"):
        hwnd = campaign_window()
        if hwnd is not None:
            key = 0x0D if args.key == "yes" else 0x08
            user.SetForegroundWindow(hwnd)
            time.sleep(0.1)
            if user.GetForegroundWindow() == hwnd:
                user.keybd_event(key, 0, 0, 0)
                time.sleep(0.15)
                user.keybd_event(key, 0, 2, 0)
            else:
                user.PostMessageW(hwnd, 0x0100, key, 1)
                time.sleep(0.15)
                user.PostMessageW(hwnd, 0x0101, key, -1073741823)
            print(f"Vendor input {args.key} sent", flush=True)
            break
    time.sleep(.15)
sys.exit(process.wait())
