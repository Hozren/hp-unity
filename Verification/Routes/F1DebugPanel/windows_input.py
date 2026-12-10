"""Replay real F1, mouse and keyboard input against the Windows player."""
import argparse
import ctypes as c
from ctypes import wintypes as w
import json
import os
from pathlib import Path
import subprocess
import time

from PIL import ImageGrab

ROOT = Path(__file__).resolve().parents[3]
EXE = ROOT / "Builds/Windows/Campaign.exe"
UI = c.windll.user32
UI.SetProcessDPIAware()
UI.GetForegroundWindow.restype = w.HWND
UI.GetWindowThreadProcessId.argtypes = (w.HWND, c.POINTER(w.DWORD))
UI.GetClientRect.argtypes = (w.HWND, c.POINTER(w.RECT))
UI.ClientToScreen.argtypes = (w.HWND, c.POINTER(w.POINT))
UI.SetForegroundWindow.argtypes = (w.HWND,)
UI.PostMessageW.argtypes = (w.HWND, w.UINT, w.WPARAM, w.LPARAM)
UI.VkKeyScanW.argtypes = (w.WCHAR,)
UI.VkKeyScanW.restype = c.c_short


def wait_for(predicate, description, timeout=25):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        result = predicate()
        if result:
            return result
        time.sleep(.05)
    raise RuntimeError(description)


def window(pid):
    found = []
    callback_type = c.WINFUNCTYPE(w.BOOL, w.HWND, w.LPARAM)

    @callback_type
    def check(handle, _):
        owner, rect = w.DWORD(), w.RECT()
        UI.GetWindowThreadProcessId(handle, c.byref(owner))
        if owner.value == pid and UI.IsWindowVisible(handle):
            UI.GetClientRect(handle, c.byref(rect))
            if rect.right >= 500:
                found.append(handle)
        return True

    UI.EnumWindows(check, 0)
    return found[0] if found else None


def bounds(handle):
    rect, point = w.RECT(), w.POINT()
    UI.GetClientRect(handle, c.byref(rect))
    UI.ClientToScreen(handle, c.byref(point))
    return point.x, point.y, rect.right, rect.bottom


def press(code, modifier=None, duration=.07):
    if modifier:
        UI.keybd_event(modifier, 0, 0, 0)
    UI.keybd_event(code, 0, 0, 0)
    time.sleep(duration)
    UI.keybd_event(code, 0, 2, 0)
    if modifier:
        UI.keybd_event(modifier, 0, 2, 0)
    time.sleep(.09)


class Run:
    def __init__(self, output, map_name, state, use_slot, fixture_path):
        self.output = output
        output.mkdir(parents=True, exist_ok=False)
        self.log = output / "player.log"
        self.input = output / "route.input"
        self.inbox = output / "mechanics.input"
        self.commands = output / "commands.json"
        self.result = output / "commands-result.json"
        self.mark = 0
        config, slots = output / "config", output / "slots"
        config.mkdir()
        slots.mkdir()
        (config / "Game.ini").write_text(
            "[WinDrv.WindowsClient]\nWindowedViewportX=1200\nWindowedViewportY=800\n"
            "StartupFullscreen=False\nBorderlessFullscreen=False\n", encoding="utf-8")
        (config / "User.ini").write_text("[Engine.PlayerPawn]\nMyAutoAim=1\n", encoding="utf-8")
        if use_slot or fixture_path:
            fixture = json.loads(fixture_path.read_text(encoding="utf-8-sig")) if fixture_path else {
                "mapPath": str(ROOT / "GameData/Maps" / (map_name + ".unr")),
                "state": state, "currentState": state, "health": 73,
                "spells": [1, 4, 13, 22, 20], "wiggenwellPotions": 2, "wiggenBark": 4,
                "flobberMucus": 3, "housePoints": [25, 32, 47, 52],
            }
            if fixture_path:
                fixture["mapPath"] = str(ROOT / "GameData/Maps" / Path(fixture["mapPath"]).name)
            original = json.dumps(fixture, indent=2) + "\n"
            (output / "start-slot.json").write_text(original, encoding="utf-8")
            (slots / "campaign-slot-1.json").write_text(original, encoding="utf-8")
            route = ["--load-slot", "1"]
        else:
            route = ["--map", map_name, "--game-state", state, "--play-map"] if map_name else []
        env = os.environ.copy()
        env.update(HP2_CAMPAIGN_SAVE_DIR=str(slots), HP2_MECH_QA_FILE=str(self.inbox))
        args = [str(EXE), "--config-dir", str(config), "-logFile", str(self.log), *route]
        self.process = subprocess.Popen(args, cwd=EXE.parent, env=env)
        self.record(["launch", *route])

    def record(self, command):
        with self.input.open("a", encoding="utf-8") as stream:
            stream.write(json.dumps(command, ensure_ascii=False) + "\n")

    def text(self):
        return self.log.read_text(encoding="utf-8", errors="replace") if self.log.exists() else ""

    def focus(self):
        if UI.GetForegroundWindow() != self.handle:
            UI.keybd_event(0x12, 0, 0, 0)
            UI.SetForegroundWindow(self.handle)
            UI.keybd_event(0x12, 0, 2, 0)
            time.sleep(.15)
        if UI.GetForegroundWindow() != self.handle:
            raise RuntimeError("Campaign is not the foreground window")

    def action(self, command):
        operation, *args = command
        self.record(command)
        if operation == "wait_log":
            wait_for(lambda: args[0] in self.text()[self.mark:], args[0], args[1] if len(args) > 1 else 25)
        elif operation == "log_mark":
            self.mark = len(self.text())
        elif operation == "absent_log":
            if args[0] in self.text()[self.mark:]:
                raise RuntimeError("Unexpected log entry: " + args[0])
        elif operation == "wait":
            time.sleep(float(args[0]))
        elif operation == "key":
            self.focus()
            press(int(args[0], 0), duration=args[1] if len(args) > 1 else .35)
        elif operation == "type":
            self.focus()
            press(0x41, modifier=0x11)
            for char in args[0]:
                layout = UI.VkKeyScanW(char)
                if layout < 0:
                    raise ValueError(f"No keyboard mapping for {char!r}")
                press(layout & 0xFF, modifier=0x10 if layout & 0x100 else None)
        elif operation in ("click", "wheel"):
            self.focus()
            left, top, _, _ = bounds(self.handle)
            UI.SetCursorPos(left + args[0], top + args[1])
            time.sleep(.1)
            if operation == "click":
                UI.mouse_event(2, 0, 0, 0, 0)
                time.sleep(.07)
                UI.mouse_event(4, 0, 0, 0, 0)
            else:
                UI.mouse_event(0x800, 0, 0, args[2], 0)
            time.sleep(.2)
        elif operation == "snapshot":
            left, top, width, height = bounds(self.handle)
            box = (left, top, left + width, top + height)
            ImageGrab.grab(box, all_screens=True).save(self.output / (args[0] + ".png"))
        elif operation == "game":
            temporary = self.inbox.with_suffix(".tmp")
            temporary.write_text("\n".join(args) + "\n", encoding="utf-8")
            temporary.replace(self.inbox)
            wait_for(lambda: not self.inbox.exists(), "Game did not consume the route")
        elif operation == "close":
            UI.PostMessageW(self.handle, 0x10, 0, 0)
        else:
            raise ValueError(operation)

    def run(self):
        try:
            self.handle = wait_for(lambda: window(self.process.pid), "No Campaign window")
            (self.output / "ready.txt").write_text(str(bounds(self.handle)), encoding="utf-8")
            while self.process.poll() is None:
                if not self.commands.is_file():
                    time.sleep(.08)
                    continue
                commands = json.loads(self.commands.read_text(encoding="utf-8-sig"))
                self.commands.unlink()
                try:
                    for command in commands:
                        self.action(command)
                    result = {"ok": True}
                except (RuntimeError, ValueError) as error:
                    result = {"ok": False, "error": str(error)}
                self.result.write_text(json.dumps(result), encoding="utf-8")
        finally:
            if self.process.poll() is None:
                self.process.terminate()
            (self.output / "exit.txt").write_text(str(self.process.wait(12)) + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("output", type=Path)
    parser.add_argument("--map", dest="map_name")
    parser.add_argument("--state", default="GState000")
    parser.add_argument("--slot", action="store_true")
    parser.add_argument("--fixture", type=Path)
    options = parser.parse_args()
    Run(options.output.resolve(), options.map_name, options.state, options.slot, options.fixture).run()
