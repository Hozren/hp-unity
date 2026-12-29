"""Render and bake one animated loading-screen clip per spell.

The 3D studio is a dedicated runtime mode of the campaign player. For every
spell the live Harry model plays his Cast bone animation, the wand tip emits a
spell-specific particle field, and a soft glow uses the original fly-particle
palette without any spell glyph, icon or key sprite. The capture player is
started once per spell and writes fixed-step PNG frames; this script crossfades
the loop, encodes WebM/MP4, makes a poster, and copies the MP4 used at runtime
to StreamingAssets/LoadingClips.

Run from the hp2_campaign directory:

    python tools/bake_loading_clip.py

Only one spell:

    python tools/bake_loading_clip.py --spell Lumos --gif

The capture player must contain --render-loading-clip and --clip-spell support.
Until that mode is merged into the main player, the default executable is the
staged capture build under Builds/Staging/LoadingClip/Campaign.exe.
"""

import argparse
import hashlib
import math
import shutil
import subprocess
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

# (stable runtime file stem, spell name passed to the capture player, type id)
SPELLS = [
    ("01-Alohomora", "Alohomora", 1),
    ("04-Lumos", "Lumos", 4),
    ("13-Flipendo", "Flipendo", 13),
    ("19-Diffindo", "Diffindo", 19),
    ("20-Skurge", "Skurge", 20),
    ("21-Spongify", "Spongify", 21),
    ("22-Rictusempra", "Rictusempra", 22),
    ("23-Ecto", "Ecto", 23),
    ("25-DuelRictusempra", "DuelRictusempra", 25),
    ("26-DuelMimblewimble", "DuelMimblewimble", 26),
    ("27-DuelExpelliarmus", "DuelExpelliarmus", 27),
]


def parse():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--exe", type=Path, default=Path("Builds/Staging/LoadingClip/Campaign.exe"))
    p.add_argument("--output", type=Path, default=Path("Verification/LoadingClips"))
    p.add_argument("--runtime", type=Path, default=Path("Unity/Assets/StreamingAssets/LoadingClips"))
    p.add_argument("--no-runtime", action="store_true", help="do not copy MP4 clips into StreamingAssets")
    p.add_argument("--runtime-only", action="store_true", help="only republish existing clips and posters to StreamingAssets")
    p.add_argument("--width", type=int, default=1280)
    p.add_argument("--height", type=int, default=720)
    p.add_argument("--fps", type=int, default=30)
    p.add_argument("--seconds", type=float, default=6.5, help="captured seconds including loop tail")
    p.add_argument("--loop-seconds", type=float, default=6.0)
    p.add_argument("--fade", type=float, default=0.5, help="loop crossfade seconds")
    p.add_argument("--warmup", type=float, default=2.5)
    p.add_argument("--camera", default="0 1.0 5.2")
    p.add_argument("--target", default="0.62 1.0 0")
    p.add_argument("--fov", type=float, default=44.0)
    p.add_argument("--spell", action="append", help="spell name or id; may be repeated; default: all")
    p.add_argument("--ffmpeg", default="ffmpeg")
    p.add_argument("--keep-frames", action="store_true", help="keep captured and looped frame directories")
    p.add_argument("--gif", action="store_true", help="also create per-spell captioned preview GIFs")
    return p.parse_args()


def selected_spells(values):
    if not values:
        return list(SPELLS)
    wanted = {str(value).strip().casefold() for value in values}
    result = []
    for item in SPELLS:
        stem, name, spell_id = item
        if name.casefold() in wanted or str(spell_id) in wanted or stem.casefold() in wanted:
            result.append(item)
    missing = wanted - {name.casefold() for _, name, _ in result} - {str(i) for _, _, i in result} - {
        stem.casefold() for stem, _, _ in result}
    if missing or not result:
        raise SystemExit("unknown spell(s): " + ", ".join(sorted(missing or wanted)))
    return result


def read_caption(data_folder):
    text = "Загрузка игры"
    menu = data_folder / "System" / "HPMenu.rus"
    if menu.is_file():
        for raw in menu.read_text(encoding="utf-8-sig", errors="replace").splitlines():
            line = raw.strip()
            if line.lower().startswith("options_0058="):
                text = line.split("=", 1)[1].strip()
                break
    return text


def caption_overlay(data_folder, width, height):
    text = read_caption(data_folder)
    hscale = (4.0 / 3.0) / (width / height)
    size = max(8, round(24 * height / 480.0))
    font_path = next((p for p in (Path(r"C:\Windows\Fonts\times.ttf"),
                                  Path(r"C:\Windows\Fonts\timesbd.ttf")) if p.is_file()), None)
    font = ImageFont.truetype(str(font_path), size) if font_path else ImageFont.load_default()
    overlay = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    draw = ImageDraw.Draw(overlay)
    bbox = draw.textbbox((0, 0), text, font=font)
    cx = width / 2 - (width / 2 - width / 4) * hscale
    cy = height / 4.5
    draw.text((cx - (bbox[2] - bbox[0]) / 2 - bbox[0], cy - (bbox[3] - bbox[1]) / 2 - bbox[1]),
              text, font=font, fill=(255, 255, 255, 255))
    return overlay


def sha256(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def bake_one(args, root, exe, game_data, base_output, overlay, spell, ffmpeg):
    stem, name, spell_id = spell
    out = base_output / stem
    raw = out / "frames"
    looped = out / "frames_loop"
    out.mkdir(parents=True, exist_ok=True)
    for folder in (raw, looped):
        if folder.exists():
            shutil.rmtree(folder)
        folder.mkdir()

    log = out / "render.log"
    cmd = [
        str(exe), "--game-data", str(game_data), "--render-loading-clip", str(raw),
        "--clip-spell", name,
        "--clip-size", f"{args.width}x{args.height}", "--clip-fps", str(args.fps),
        "--clip-seconds", str(args.seconds), "--clip-warmup", str(args.warmup),
        "--clip-camera", args.camera, "--clip-target", args.target, "--clip-fov", str(args.fov),
        "-screen-fullscreen", "0", "-screen-width", str(args.width), "-screen-height", str(args.height),
        "-logFile", str(log),
    ]
    print("capture:", name, "->", out, flush=True)
    subprocess.run(cmd, cwd=root, check=True, timeout=300, stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT)
    frames = sorted(raw.glob("frame_*.png"))
    expected = math.ceil(args.seconds * args.fps)
    if len(frames) < expected:
        raise RuntimeError(f"{name}: expected {expected} captured frames, got {len(frames)}")
    loop_count = round(args.loop_seconds * args.fps)
    fade_count = round(args.fade * args.fps)
    if len(frames) < loop_count + fade_count:
        raise RuntimeError(f"{name}: not enough captured frames for the loop crossfade")

    images = [Image.open(p).convert("RGB") for p in frames[:loop_count + fade_count]]
    for index in range(loop_count):
        if index < fade_count:
            weight = index / max(1, fade_count)
            tail = np.asarray(images[loop_count + index], dtype=np.float32)
            head = np.asarray(images[index], dtype=np.float32)
            result = np.clip(tail * (1.0 - weight) + head * weight, 0, 255).astype(np.uint8)
            Image.fromarray(result).save(looped / f"frame_{index:04d}.png")
        else:
            images[index].save(looped / f"frame_{index:04d}.png")

    pattern = str(looped / "frame_%04d.png")
    base = [ffmpeg, "-y", "-loglevel", "error", "-framerate", str(args.fps), "-i", pattern]
    subprocess.run(base + ["-c:v", "libvpx-vp9", "-b:v", "0", "-crf", "28", "-pix_fmt", "yuv420p",
                           "-row-mt", "1", "-an", str(out / "loading-clip.webm")], check=True)
    subprocess.run(base + ["-c:v", "libx264", "-preset", "slow", "-crf", "19", "-pix_fmt", "yuv420p",
                           "-movflags", "+faststart", "-an", str(out / "loading-clip.mp4")], check=True)

    poster = Image.open(looped / "frame_0000.png").convert("RGBA")
    poster.alpha_composite(overlay)
    poster.convert("RGB").save(out / "loading-poster.png")
    if args.gif:
        preview = []
        for index in range(0, loop_count, 2):
            frame = Image.open(looped / f"frame_{index:04d}.png").convert("RGBA")
            frame.alpha_composite(overlay)
            frame = frame.resize((640, 360), Image.Resampling.LANCZOS).convert("RGB")
            preview.append(frame.convert("P", palette=Image.Palette.ADAPTIVE, colors=256))
        preview[0].save(out / "loading-preview-caption.gif", save_all=True, append_images=preview[1:],
                        duration=67, loop=0, disposal=2, optimize=False)

    if not args.keep_frames:
        shutil.rmtree(raw)
        shutil.rmtree(looped)
    print(f"baked {name}: {loop_count} loop frames ({args.loop_seconds:g}s at {args.fps} fps), "
          f"id {spell_id}", flush=True)


def contact_sheet(base_output):
    posters = []
    for stem, name, spell_id in SPELLS:
        poster = base_output / stem / "loading-poster.png"
        if poster.is_file():
            posters.append((name, spell_id, poster))
    if len(posters) < 2:
        return
    cols = 3
    tw, th, label_h = 480, 270, 34
    rows = (len(posters) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * tw, rows * (th + label_h)), (15, 15, 18))
    draw = ImageDraw.Draw(sheet)
    font_path = next((p for p in (Path(r"C:\Windows\Fonts\segoeui.ttf"),
                                  Path(r"C:\Windows\Fonts\arial.ttf")) if p.is_file()), None)
    font = ImageFont.truetype(str(font_path), 22) if font_path else ImageFont.load_default()
    for index, (name, spell_id, poster) in enumerate(posters):
        image = Image.open(poster).convert("RGB").resize((tw, th), Image.Resampling.LANCZOS)
        x, y = (index % cols) * tw, (index // cols) * (th + label_h)
        sheet.paste(image, (x, y))
        draw.text((x + 12, y + th + 3), f"{spell_id:02d}  {name}", font=font, fill=(232, 232, 232))
    sheet.save(base_output / "gallery-poster.png")


def publish_runtime(root, base_output, runtime, spells):
    runtime.mkdir(parents=True, exist_ok=True)
    expected = {f"{stem}.mp4" for stem, _, _ in SPELLS} | {f"{stem}.png" for stem, _, _ in SPELLS}
    for stale in list(runtime.glob("*.mp4")) + list(runtime.glob("*.png")):
        if stale.name not in expected:
            stale.unlink()
            meta = stale.with_name(stale.name + ".meta")
            if meta.exists():
                meta.unlink()
    for stem, name, _ in spells:
        for suffix in (".mp4", ".png"):
            source = base_output / stem / ("loading-clip.mp4" if suffix == ".mp4" else "loading-poster.png")
            if not source.is_file():
                raise RuntimeError(f"{name}: missing {source}")
            destination = runtime / f"{stem}{suffix}"
            shutil.copyfile(source, destination)
            print("runtime:", destination.relative_to(root), "sha256", sha256(destination), flush=True)


def main():
    args = parse()
    root = Path(__file__).resolve().parents[1]
    exe = (root / args.exe).resolve()
    base_output = (root / args.output).resolve()
    runtime = (root / args.runtime).resolve()
    game_data = root / "GameData"
    ffmpeg = args.ffmpeg
    spells = selected_spells(args.spell)
    base_output.mkdir(parents=True, exist_ok=True)
    overlay = caption_overlay(game_data, args.width, args.height)
    overlay.save(base_output / "caption-overlay.png")

    if args.runtime_only:
        if args.no_runtime:
            raise SystemExit("--runtime-only cannot be combined with --no-runtime")
        for stem, _, _ in spells:
            if not (base_output / stem / "loading-clip.mp4").is_file() or \
                    not (base_output / stem / "loading-poster.png").is_file():
                raise SystemExit(f"{stem}: baked clip and poster are required for --runtime-only")
        publish_runtime(root, base_output, runtime, spells)
    else:
        for spell in spells:
            bake_one(args, root, exe, game_data, base_output, overlay, spell, ffmpeg)
        if not args.no_runtime:
            publish_runtime(root, base_output, runtime, spells)

    contact_sheet(base_output)
    print("baked", len(spells), "spell clip(s) ->", base_output, flush=True)


if __name__ == "__main__":
    main()
