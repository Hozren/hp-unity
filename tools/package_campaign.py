import argparse
import shutil
import subprocess
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile


ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "GameData"
WEB_BATCH_BYTES = 32 * 1024**2
RUNTIME_EXTENSIONS = {
    "Maps": {".unr"},
    "Music": {".ogg"},
    "System": {".u", ".ini", ".int", ".rus"},
    "Textures": {".utx"},
    "TexturesHD": {".utx"},
}


def runtime_files():
    paths = subprocess.check_output(
        ["git", "ls-files", "-z", "--", "GameData"], cwd=ROOT
    ).decode("utf-8").split("\0")
    for tracked in filter(None, paths):
        path = Path(tracked).relative_to("GameData")
        category, *parts = path.parts
        if not (
            path.as_posix() == "Sounds/AllDialog.uax"
            or len(parts) == 1 and path.suffix.lower() in RUNTIME_EXTENSIONS.get(category, ())
            or category == "System" and parts[0] == "cutscenes" and path.suffix.lower() == ".int"
        ):
            continue
        with (DATA / path).open("rb") as source:
            if source.read(42).startswith(b"version https://git-lfs.github.com/spec/v1"):
                raise ValueError(f"Fetch Git LFS content for {path}")
        yield path


def copy_data(paths, destination):
    for path in paths:
        target = destination / path
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(DATA / path, target)


def write_archive(destination, paths):
    with ZipFile(destination, "w", compression=ZIP_DEFLATED, compresslevel=9) as archive:
        for path in paths:
            if path.parts[0] == "Music":
                # The player uses these names to find the corresponding MP3 files over HTTP.
                archive.writestr(path.as_posix(), b"")
            else:
                archive.write(DATA / path, path.as_posix())


def package_web(paths, output):
    destination = output / "StreamingAssets" / "CampaignData"
    destination.mkdir(parents=True, exist_ok=True)
    music = destination / "Music"
    music.mkdir(exist_ok=True)

    def encode_track(path):
        subprocess.run([
            "ffmpeg", "-nostdin", "-loglevel", "error", "-y", "-i", str(DATA / path),
            "-map_metadata", "-1", "-c:a", "libmp3lame", "-q:a", "5",
            str(music / path.with_suffix(".mp3").name),
        ], check=True)

    with ThreadPoolExecutor(max_workers=4) as workers:
        for _ in workers.map(encode_track, (path for path in paths if path.parts[0] == "Music")):
            pass
    archives = []
    batch, size = [], 0

    def next_archive():
        name = f"data-{len(archives):02d}.zip"
        archives.append(name)
        return destination / name

    for path in paths:
        file_size = 0 if path.parts[0] == "Music" else (DATA / path).stat().st_size
        if batch and size + file_size > WEB_BATCH_BYTES:
            write_archive(next_archive(), batch)
            batch, size = [], 0
        if file_size > WEB_BATCH_BYTES:
            # Consecutive archives append to the same file in the browser.
            with (DATA / path).open("rb") as source:
                while chunk := source.read(WEB_BATCH_BYTES):
                    with ZipFile(next_archive(), "w", ZIP_DEFLATED, compresslevel=9) as archive:
                        archive.writestr(path.as_posix(), chunk)
            continue
        batch.append(path)
        size += file_size
    if batch:
        write_archive(next_archive(), batch)

    (destination / "archives.txt").write_text("\n".join(archives) + "\n", encoding="ascii")
    size = sum(path.stat().st_size for path in output.rglob("*") if path.is_file())
    if size > 1_000_000_000:
        raise ValueError(f"Web build is {size:,} bytes and exceeds the GitHub Pages site limit")
    return size


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("platform", choices=("windows", "web"))
    parser.add_argument("output", type=Path, help="Directory containing Campaign.exe or index.html")
    args = parser.parse_args()
    entry = "Campaign.exe" if args.platform == "windows" else "index.html"
    if not (args.output / entry).is_file():
        parser.error(f"{args.output / entry} does not exist")
    paths = list(runtime_files())
    if args.platform == "windows":
        copy_data(paths, args.output / "GameData")
    else:
        size = package_web(paths, args.output)
        print(f"GitHub Pages site: {size:,} bytes")
    print(f"Packaged {len(paths)} campaign data files")


if __name__ == "__main__":
    main()
