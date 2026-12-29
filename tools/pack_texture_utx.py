"""Pack HD PNG overrides into Unreal Engine 2 .utx texture packages.

The HD override tree is ``TexturesHD/<Package>/<group.object>[ _m ].png``.
For every package directory this writes one or more ``<Package>.utx`` files
containing one Texture export per PNG, using DXT1 for opaque images and DXT5
for masked (``_m``) images.  Texture names are the original group-qualified
object paths, so ``walls.HWStone.png`` becomes the export ``walls.HWStone``
and ``walls.HWStone_m.png`` becomes ``walls.HWStone_m``.

DXT compression is delegated to DirectXTex ``texconv.exe`` (MIT licence):
  https://github.com/microsoft/DirectXTex/releases
Pass its path with --texconv or put it on PATH.

Packages larger than --max-part-size are split into <Package>.partNN.utx
files so no single blob exceeds GitHub's 100 MB file limit.  TextureOverrides
opens every part for a package; no manifest is needed.  Only the top DXT mip
is stored (Unity regenerates mips from the decoded RGBA pixels).
"""

from __future__ import annotations

import argparse
import os
import shutil
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

from PIL import Image


def compact(value: int) -> bytes:
    """Encode an Unreal compact signed integer."""
    negative = value < 0
    value = -value if negative else value
    first = value & 0x3F
    if value > 0x3F:
        first |= 0x40
    if negative:
        first |= 0x80
    out = bytearray([first])
    value >>= 6
    while value:
        byte = value & 0x7F
        value >>= 7
        if value:
            byte |= 0x80
        out.append(byte)
    return bytes(out)


def name_ref(names: dict[str, int], name: str) -> bytes:
    if name not in names:
        names[name] = len(names)
    return compact(names[name])


def encode_name(name: str) -> bytes:
    """UnrealPackage.ReadName v64+ format: signed count, bytes, then u32 flags."""
    try:
        raw = name.encode("ascii")
        return compact(len(raw) + 1) + raw + b"\0" + struct.pack("<I", 0)
    except UnicodeEncodeError:
        raw = name.encode("utf-16le")
        return compact(-(len(name) + 1)) + raw + b"\0\0" + struct.pack("<I", 0)


def property_list(names: dict[str, int], width: int, height: int, comp_format: int, masked: bool) -> bytes:
    def boolean(name: str, value: bool) -> bytes:
        # type 3 (BoolProperty), value stored in the info byte's top bit.
        # HP2's BoolProperty uses size code 5, so a zero size byte follows.
        return name_ref(names, name) + bytes([0xD3 if value else 0x53, 0x00])

    def byte_prop(name: str, value: int) -> bytes:
        # type 1, size code 0 (one byte).
        return name_ref(names, name) + b"\x01" + bytes([value & 0xFF])

    def int32_prop(name: str, value: int) -> bytes:
        # type 2, size code 2 (four bytes).
        return name_ref(names, name) + b"\x22" + struct.pack("<i", value)

    out = bytearray()
    out += boolean("bHasComp", True)
    if masked:
        out += boolean("bMasked", True)
    out += byte_prop("CompFormat", comp_format)
    out += byte_prop("UBits", max(0, width.bit_length() - 1))
    out += byte_prop("VBits", max(0, height.bit_length() - 1))
    out += int32_prop("USize", width)
    out += int32_prop("VSize", height)
    out += int32_prop("UClamp", width)
    out += int32_prop("VClamp", height)
    out += name_ref(names, "None")
    return bytes(out)


def texture_payload(names: dict[str, int], width: int, height: int, comp_format: int, blocks: bytes) -> bytes:
    """Build a Texture export payload understood by SurfaceTextures.ReadCompressed.

    Layout after the tagged properties:
      Compact(0)            palette-mip count (none; no low-res palette fallback)
      Compact(1)            nonempty compressed array marker
      Int32(0)              reserved value, ignored by the reader
      Compact(len(blocks))  compressed block byte count
      blocks
      Int32(width), Int32(height)
    """
    payload = bytearray()
    # Version 115 Texture exports start with an extra compact "skip" value
    # before the tagged property list (UnrealPackage/SurfaceTextures read it).
    payload += compact(0)
    payload += property_list(names, width, height, comp_format, comp_format == 7)
    payload += compact(0)
    payload += compact(1)
    payload += struct.pack("<i", 0)
    payload += compact(len(blocks))
    payload += blocks
    payload += struct.pack("<ii", width, height)
    return bytes(payload)


def build_package(entries: list[tuple[str, int, int, int, bytes]]) -> bytes:
    """Build a minimal version-115 Unreal package with Texture exports."""
    # Fixed table names, then export names as they appear.
    names: dict[str, int] = {}
    for name in (
        "None",
        "Core",
        "Class",
        "Texture",
        "bHasComp",
        "bMasked",
        "CompFormat",
        "UBits",
        "VBits",
        "USize",
        "VSize",
        "UClamp",
        "VClamp",
    ):
        names[name] = len(names)
    for name, _, _, _, _ in entries:
        names.setdefault(name, len(names))
    exports = [
        (name, texture_payload(names, width, height, comp_format, blocks))
        for name, width, height, comp_format, blocks in entries
    ]

    name_table = b"".join(encode_name(name) for name in names)
    import_table = (
        compact(names["Core"])
        + compact(names["Class"])
        + struct.pack("<i", 0)
        + compact(names["Texture"])
    )

    header_size = 4 + 2 + 2 + 4 + 6 * 4
    names_offset = header_size
    imports_offset = names_offset + len(name_table)
    exports_offset = imports_offset + len(import_table)

    # Export table needs serial offsets; compute table size with fixed-width
    # placeholders by iterating until stable (offsets only change compact widths).
    payload_offset = 0
    export_table = b""
    for _ in range(4):
        payloads_offset = exports_offset + len(export_table)
        cursor = payloads_offset
        rows = []
        for name, payload in exports:
            rows.append(
                compact(-1)  # ClassIndex: import 1 = Texture
                + compact(0)  # SuperIndex
                + struct.pack("<i", 0)  # OuterIndex
                + compact(names[name])
                + struct.pack("<I", 0)  # Flags
                + compact(len(payload))
                + compact(cursor)
            )
            cursor += len(payload)
        new_table = b"".join(rows)
        if new_table == export_table:
            payload_offset = payloads_offset
            break
        export_table = new_table
    else:
        raise RuntimeError("export table offsets did not converge")

    header = (
        struct.pack("<I", 0x9E2A83C1)
        + struct.pack("<HH", 115, 0)
        + struct.pack("<I", 0)
        + struct.pack("<ii", len(names), names_offset)
        + struct.pack("<ii", len(exports), exports_offset)
        + struct.pack("<ii", 1, imports_offset)
    )
    assert len(header) == header_size
    out = bytearray(header)
    out += name_table
    out += import_table
    out += export_table
    assert len(out) == payload_offset
    for _, payload in exports:
        out += payload
    return bytes(out)


def parse_dds(path: Path) -> tuple[int, int, bytes]:
    data = path.read_bytes()
    if len(data) < 128 or data[:4] != b"DDS ":
        raise ValueError(f"not a DDS file: {path}")
    height, width = struct.unpack_from("<II", data, 12)
    four_cc = data[84:88]
    blocks = data[128:]
    expected = ((width + 3) // 4) * ((height + 3) // 4) * (8 if four_cc == b"DXT1" else 16)
    if four_cc not in (b"DXT1", b"DXT5"):
        raise ValueError(f"unexpected DDS format {four_cc!r}: {path}")
    if len(blocks) != expected:
        raise ValueError(f"unexpected DDS payload size {len(blocks)} != {expected}: {path}")
    return width, height, blocks


def run_texconv(texconv: Path, files: list[Path], mapping: str, outdir: Path) -> None:
    chunk: list[str] = []
    length = 0
    limit = 24000  # stay well below the Windows command-line limit

    def flush() -> None:
        if not chunk:
            return
        command = [str(texconv), "-f", mapping, "-m", "1", "-y", "-o", str(outdir), *chunk]
        subprocess.run(command, check=True, stdout=subprocess.DEVNULL)
        chunk.clear()

    for path in files:
        text = str(path)
        if chunk and length + len(text) + 1 > limit:
            flush()
            length = 0
        chunk.append(text)
        length += len(text) + 1
    flush()


def pack_package(
    package_dir: Path,
    texconv: Path,
    out_root: Path,
    max_part_bytes: int,
) -> tuple[str, int, int, int]:
    package = package_dir.name
    pngs = sorted(p for p in package_dir.rglob("*.png") if p.is_file())
    if not pngs:
        return package, 0, 0, 0

    entries: list[tuple[str, int, int, int, bytes]] = []
    with tempfile.TemporaryDirectory(prefix="utx-") as tmp:
        tmp_path = Path(tmp)
        opaque = [p for p in pngs if not p.stem.lower().endswith("_m")]
        masked = [p for p in pngs if p.stem.lower().endswith("_m")]
        for files, mapping, comp_format in ((opaque, "BC1_UNORM", 5), (masked, "BC3_UNORM", 7)):
            if not files:
                continue
            run_texconv(texconv, files, mapping, tmp_path)
            for png in files:
                dds = tmp_path / (png.stem + ".dds")
                if not dds.is_file():
                    raise FileNotFoundError(f"texconv did not produce {dds}")
                width, height, blocks = parse_dds(dds)
                with Image.open(png) as image:
                    if image.size != (width, height):
                        raise ValueError(f"size mismatch for {png}: {image.size} != {(width, height)}")
                entries.append((png.stem, width, height, comp_format, blocks))
                dds.unlink()

    entries.sort(key=lambda item: item[0].lower())
    parts: list[list[tuple[str, int, int, int, bytes]]] = []
    part: list[tuple[str, int, int, int, bytes]] = []
    part_bytes = 0
    for entry in entries:
        size = len(entry[4]) + 512  # payload + a little metadata margin
        if part and part_bytes + size > max_part_bytes:
            parts.append(part)
            part = []
            part_bytes = 0
        part.append(entry)
        part_bytes += size
    if part:
        parts.append(part)

    for index, chunk in enumerate(parts):
        data = build_package(chunk)
        if index == 0 and len(parts) == 1:
            filename = f"{package}.utx"
        else:
            filename = f"{package}.part{index + 1:02d}.utx"
        (out_root / filename).write_bytes(data)

    total = sum(len(e[4]) for e in entries)
    return package, len(entries), total, len(parts)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--png-root", type=Path, default=Path("Unity/Assets/StreamingAssets/TexturesHD"))
    parser.add_argument("--out", type=Path, required=True, help="Directory for generated .utx packages")
    parser.add_argument("--texconv", type=Path, default=Path("texconv.exe"))
    parser.add_argument("--max-part-size", type=int, default=90_000_000)
    parser.add_argument("--package", action="append", help="Only pack this package directory (repeatable)")
    parser.add_argument("--dry-run", action="store_true")
    args = parser.parse_args()

    texconv = args.texconv
    if texconv.name == texconv and shutil.which(str(texconv)) is None and not texconv.is_file():
        parser.error("texconv.exe not found; pass --texconv or put it on PATH")
    if not texconv.is_file():
        parser.error(f"texconv not found: {texconv}")
    png_root = args.png_root.resolve()
    out_root = args.out.resolve()
    out_root.mkdir(parents=True, exist_ok=True)
    package_dirs = sorted(p for p in png_root.iterdir() if p.is_dir())
    if args.package:
        wanted = {name.lower() for name in args.package}
        package_dirs = [p for p in package_dirs if p.name.lower() in wanted]
    if not package_dirs:
        parser.error(f"no package directories under {png_root}")

    total_textures = 0
    total_bytes = 0
    for package_dir in package_dirs:
        if args.dry_run:
            count = len(list(package_dir.rglob("*.png")))
            print(f"{package_dir.name}: {count} PNGs")
            continue
        package, count, byte_count, part_count = pack_package(
            package_dir, texconv, out_root, args.max_part_size
        )
        total_textures += count
        total_bytes += byte_count
        print(
            f"{package}: {count} textures, {byte_count / 1048576:.1f} MiB DXT data, {part_count} part(s)",
            flush=True,
        )
    print(
        f"done: {total_textures} textures, {total_bytes / 1048576:.1f} MiB DXT data",
        flush=True,
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
