"""Render each inventoried map using the local Windows player and record its result."""
import argparse
import csv
import hashlib
import re
import shutil
import struct
import subprocess
import tempfile
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parent
SAMPLES = {"PrivetDr", "Entryhall_hub", "Adv1Willow", "Ch1Rictusempra"}
FIELDS = ("Map", "Exit", "PngBytes", "Width", "Height", "Error", "AssemblySHA256")


def check_map(map_path, game_data, player, directory, output, digest, keep_frames=False):
    png = directory / (map_path.stem + ".png")
    log = directory / (map_path.stem + ".log")
    args = [str(player), "-batchmode", "-force-d3d11", "--game-data", str(game_data),
            "--map", map_path.stem, "--capture-frame", str(png), "-logFile", str(log)]
    try:
        code = subprocess.run(args, timeout=90).returncode
    except subprocess.TimeoutExpired:
        code = "timeout"
    lines = log.read_text(encoding="utf-8", errors="replace").splitlines() if log.exists() else []
    error = next((line for line in lines if re.search(r"\w+Exception:|Map not found|ERROR:", line)), "")
    width = height = size = 0
    if png.exists():
        size = png.stat().st_size
        with png.open("rb") as stream:
            header = stream.read(24)
        if len(header) == 24 and header[:8] == b"\x89PNG\r\n\x1a\n" and header[12:16] == b"IHDR":
            width, height = struct.unpack(">II", header[16:24])
    if not error and (code != 0 or width != 960 or height != 540):
        error = f"Unexpected exit or image dimensions ({code}, {width} x {height})"
    if not error and not any("Opened campaign map " + map_path.name in line for line in lines):
        error = "Requested map was not confirmed in the player log"
    if not error and not any("Direct3D 11" in line for line in lines):
        error = "D3D11 device was not confirmed in the player log"
    if log.exists():
        shutil.copyfile(log, output / log.name)
    if png.exists() and (keep_frames or error or map_path.stem in SAMPLES):
        shutil.copyfile(png, output / png.name)
    return map_path.name, code, size, width, height, error, digest


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game-data", type=Path, default=ROOT / "GameData")
    parser.add_argument("--player", type=Path, default=ROOT / "Builds/Windows/Campaign.exe")
    default_output = ROOT / "Verification" / "WindowsMaps" / datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    parser.add_argument("--output", type=Path, default=default_output)
    parser.add_argument("--workers", type=int, default=2)
    parser.add_argument("--keep-frames", action="store_true", help="Save every rendered map frame for visual review")
    args = parser.parse_args()
    if args.workers < 1:
        parser.error("--workers must be positive")
    player = args.player.resolve(strict=True)
    data = args.game_data.resolve(strict=True)
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    assembly = player.parent / (player.stem + "_Data") / "Managed/Assembly-CSharp.dll"
    digest = hashlib.sha256(assembly.read_bytes()).hexdigest()
    with (ROOT / "packages.csv").open(encoding="utf-8-sig", newline="") as stream:
        maps = [data / row["package"] for row in csv.DictReader(stream) if row["package"].lower().endswith(".unr")]
    if not maps:
        raise SystemExit("Map inventory is empty")
    with tempfile.TemporaryDirectory(prefix="hp2-map-sweep-") as tmp:
        with ThreadPoolExecutor(max_workers=args.workers) as pool:
            jobs = [pool.submit(check_map, p, data, player, Path(tmp), output, digest, args.keep_frames) for p in maps]
            rows = [job.result() for job in jobs]
    if digest != hashlib.sha256(assembly.read_bytes()).hexdigest():
        raise SystemExit("The player was rebuilt during verification. Re-run with a stable build.")
    with (output / "WindowsMaps.csv").open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(FIELDS)
        writer.writerows(rows)
    failed = [row for row in rows if row[5]]
    for row in failed:
        print(f"{row[0]}: {row[5]}")
    print(f"Rendered {len(rows) - len(failed)}/{len(rows)} maps with {digest}")
    return bool(failed)


if __name__ == "__main__":
    raise SystemExit(main())
