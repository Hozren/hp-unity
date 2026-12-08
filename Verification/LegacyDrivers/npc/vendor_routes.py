import argparse
import ctypes
import json
from ctypes import wintypes
from pathlib import Path
import subprocess
import sys
import tempfile
import time

parser = argparse.ArgumentParser()
parser.add_argument("run")
parser.add_argument("key", choices=("yes", "no"))
parser.add_argument("fixture")
parser.add_argument("--route", default="trader.input")
parser.add_argument("--actor", default="GMaleSly2")
parser.add_argument("--save-at", nargs=3)
parser.add_argument("--verify-nimbus-save", action="store_true")
parser.add_argument("--close-after", action="store_true")
parser.add_argument("--require", action="append", default=[])
args = parser.parse_args()

qa = Path(__file__).resolve().parent
root = Path.cwd() / "hp2_campaign"
build = (root / "Builds/Windows/Campaign_Data/build-time.txt").read_text(encoding="utf-8-sig").strip()
args.require.append("Campaign build " + build)
game_log = root / "Builds" / "Verification" / "Routes" / args.run / "player.log"
cmd = [sys.executable, str(root / "tools" / "run_mechanics_route.py"), args.run,
       "--route", str(qa / args.route), "--slot", str(qa / args.fixture), "--timeout", "75"]
process = subprocess.Popen(cmd)
driver_route = Path(tempfile.gettempdir()) / ("hp2-mech-" + args.run) / "route.input"
capture_queued = False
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


def push(hwnd, yes):
    key = 0x0D if yes else 0x08
    user.SetForegroundWindow(hwnd)
    time.sleep(0.10)
    if user.GetForegroundWindow() == hwnd:
        user.keybd_event(key, 0, 0, 0)
        time.sleep(0.15)
        user.keybd_event(key, 0, 2, 0)
    else:
        user.PostMessageW(hwnd, 0x0100, key, 1)
        time.sleep(0.15)
        user.PostMessageW(hwnd, 0x0101, key, -1073741823)
    print(f"Vendor input {'yes' if yes else 'no'} sent", flush=True)


ready_marker = "Vendor ready " + args.actor + " "
purchase_marker = "Vendor purchase " + args.actor + " "
while process.poll() is None:
    log = game_log.read_text(encoding="utf8", errors="replace") if game_log.exists() else ""
    if ready_marker in log:
        if not capture_queued:
            staging = driver_route.with_name("next-route.input")
            commands = ["shot trade-offer-ready", "wait 12" if args.save_at else "wait 8", "beans", "shot trade-result"]
            if args.save_at:
                commands += ["tp " + " ".join(args.save_at), "wait 1", "shot trade-saved"]
            commands += ["wait 1", "stop"]
            staging.write_text("\n".join(commands) + "\n", encoding="ascii")
            staging.replace(driver_route)
            capture_queued = True
        if "trade-offer-ready.png" in log:
            hwnd = campaign_window()
            if hwnd is not None:
                push(hwnd, args.key == "yes")
                break
    time.sleep(.15)

if args.close_after:
    second_capture_queued = False
    while process.poll() is None:
        log = game_log.read_text(encoding="utf8", errors="replace") if game_log.exists() else ""
        if purchase_marker in log and ready_marker in log.split(purchase_marker, 1)[1]:
            if not second_capture_queued:
                staging = driver_route.with_name("next-route.input")
                staging.write_text(
                    "shot trade-offer-after-purchase\nwait 6\nbeans\nshot trade-result\nwait 1\nstop\n",
                    encoding="ascii",
                )
                staging.replace(driver_route)
                second_capture_queued = True
            if "trade-offer-after-purchase.png" in log:
                hwnd = campaign_window()
                if hwnd is not None:
                    push(hwnd, False)
                    break
        time.sleep(.15)

code = process.wait()
log = game_log.read_text(encoding="utf-8", errors="replace") if game_log.exists() else ""
missing = [part for part in args.require if part not in log]
if args.verify_nimbus_save:
    path = driver_route.with_name("campaign-slot-6.json")
    saved = json.loads(path.read_text(encoding="utf-8-sig"))
    vendor = saved.get("vendors") or {}
    expected = {"nimbus": True, "nimbusPurchased": True, "spentBeans": 700}
    if any(vendor.get(key) != value for key, value in expected.items()):
        missing.append(f"saved vendor values {expected}; got {vendor}")
    else:
        (game_log.parent / "nimbus-save-proof.json").write_text(
            json.dumps({key: vendor[key] for key in expected}, indent=2) + "\n", encoding="utf8")
if missing:
    for part in missing:
        print(f"Missing log marker: {part}")
    code = 1
sys.exit(code)


