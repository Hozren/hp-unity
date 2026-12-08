"""Paths and portable save fixtures for the Windows route runners."""

import json
from pathlib import Path, PureWindowsPath
import shutil

CAMPAIGN = Path(__file__).resolve().parents[1]
GAME_DATA = CAMPAIGN / "GameData"
VERIFICATION = CAMPAIGN / "Verification"
PLAYER = CAMPAIGN / "Builds" / "Windows" / "Campaign.exe"


def prepare_slot(source, initial_slot, runtime_slot):
    shutil.copyfile(source, initial_slot)
    saved = json.loads(initial_slot.read_text(encoding="utf-8-sig"))
    map_path = saved["mapPath"]
    if Path(map_path).is_file():
        saved["mapPath"] = str(Path(map_path).resolve())
    else:
        local_map = GAME_DATA / "Maps" / PureWindowsPath(map_path).name
        if not local_map.is_file():
            raise FileNotFoundError(f"Map from {source} is unavailable: {map_path}")
        saved["mapPath"] = str(local_map)
    runtime_slot.write_text(json.dumps(saved, ensure_ascii=False), encoding="utf-8")


def copy_frames(profile, output):
    for image in profile.glob("*.png"):
        shutil.copyfile(image, output / image.name)
