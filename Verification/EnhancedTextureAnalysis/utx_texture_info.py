"""Minimal UE2 package/texture header reader for HP2 .utx files.

Ported from Unity/Assets/Scripts/Packages/UnrealPackage.cs and
Unity/Assets/Scripts/Geometry/SurfaceTextures.cs (read-only).  Produces
package,class,name,usize,vsize,format,comp_format,palette,source,version,serial.
"""
from __future__ import annotations

import struct
import sys

TAG = 0x9E2A83C1


class Reader:
    def __init__(self, data: bytes, pos: int = 0):
        self.data = data
        self.pos = pos

    def u8(self) -> int:
        v = self.data[self.pos]
        self.pos += 1
        return v

    def u16(self) -> int:
        v = struct.unpack_from("<H", self.data, self.pos)[0]
        self.pos += 2
        return v

    def u32(self) -> int:
        v = struct.unpack_from("<I", self.data, self.pos)[0]
        self.pos += 4
        return v

    def i32(self) -> int:
        v = struct.unpack_from("<i", self.data, self.pos)[0]
        self.pos += 4
        return v

    def compact(self) -> int:
        first = self.u8()
        value = first & 0x3F
        more = (first & 0x40) != 0
        shift = 6
        while more:
            nxt = self.u8()
            value |= (nxt & 0x7F) << shift
            more = (nxt & 0x80) != 0
            shift += 7
            if shift > 28:
                raise ValueError("bad compact")
        return -value if (first & 0x80) else value


def read_name(r: Reader, version: int) -> str:
    if version < 64:
        end = r.data.index(0, r.pos)
        raw = r.data[r.pos:end]
        r.pos = end + 1
        return raw.decode("latin1")
    count = r.compact()
    wide = count < 0
    nbytes = (-count * 2) if wide else count
    if nbytes < 0:
        raise ValueError("bad name length")
    raw = r.data[r.pos:r.pos + nbytes]
    r.pos += nbytes
    text = raw.decode("utf-16le" if wide else "latin1")
    return text.rstrip("\0")


class Package:
    def __init__(self, path: str):
        self.path = path
        with open(path, "rb") as f:
            self.data = f.read()
        r = Reader(self.data)
        if r.u32() != TAG:
            raise ValueError("not an Unreal package")
        self.version = r.u16()
        self.licensee = r.u16()
        r.u32()
        names_count = r.i32(); names_off = r.i32()
        exports_count = r.i32(); exports_off = r.i32()
        imports_count = r.i32(); imports_off = r.i32()
        r.pos = names_off
        self.names = []
        for _ in range(names_count):
            self.names.append(read_name(r, self.version))
            r.u32()
        r.pos = imports_off
        self.imports = []
        for _ in range(imports_count):
            cp = r.compact(); cn = r.compact(); outer = r.i32(); nm = r.compact()
            self.imports.append((cp, cn, outer, nm))
        r.pos = exports_off
        self.exports = []
        for _ in range(exports_count):
            class_index = r.compact(); super_index = r.compact(); outer = r.i32()
            name = self.name_ref(r, r.compact())
            flags = r.u32(); size = r.compact()
            offset = r.compact() if size != 0 else 0
            self.exports.append({"class_index": class_index, "super_index": super_index, "outer": outer,
                                 "name": name, "flags": flags, "size": size, "offset": offset})
        if self.version == 115:
            self.version_115_extra = True

    def name_ref(self, r: Reader, index: int) -> str:
        if index < 0 or index >= len(self.names):
            raise ValueError(f"bad name ref {index}")
        return self.names[index]

    def class_name(self, e: dict) -> str:
        ci = e["class_index"]
        if ci > 0:
            return self.exports[ci - 1]["name"]
        if ci < 0:
            imp = self.imports[-ci - 1]
            return self.name_ref(Reader(b"", 0), imp[3]) if False else self.names[imp[3]]
        return "Class"

    def read_texture(self, e: dict) -> dict | None:
        start = e["offset"]
        if start < 0 or start + e["size"] > len(self.data):
            return None
        r = Reader(self.data, start)
        end = start + e["size"]
        try:
            if self.version == 115:
                r.compact()
            info = _parse_header(self, r)
            if info is None:
                return None
            return info
        except Exception as exc:  # noqa: BLE001 - report malformed header
            return {"error": f"{type(exc).__name__}: {exc}"}


def _parse_header(pkg: Package, r: Reader) -> dict | None:
    out = {"format": None, "comp_format": None, "palette": None, "source": None,
           "usize": None, "vsize": None, "ubits": None, "vbits": None}
    while True:
        idx = r.compact()
        name = pkg.names[idx]
        if name == "None":
            return out
        info = r.u8()
        ptype = info & 15
        if ptype == 10:
            r.compact()
        size_code = (info >> 4) & 7
        if size_code == 0:
            size = 1
        elif size_code == 1:
            size = 2
        elif size_code == 2:
            size = 4
        elif size_code == 3:
            size = 12
        elif size_code == 4:
            size = 16
        elif size_code == 5:
            size = r.u8()
        elif size_code == 6:
            size = r.u16()
        else:
            size = r.i32()
        if ptype == 3:
            if (info & 128) != 0:
                out.setdefault("flags", []).append(name)
            continue
        if (info & 128) != 0:
            arr_index = r.u8()
            if arr_index >= 128:
                r.u8()
            if arr_index >= 192:
                r.u16()
        prop_end = r.pos + size
        if prop_end > len(r.data):
            raise ValueError("property out of range")
        if name == "Palette":
            out["palette"] = r.compact()
        elif name == "SourceTexture":
            out["source"] = r.compact()
        elif name == "Format":
            out["format"] = r.u8()
        elif name == "CompFormat":
            out["comp_format"] = r.u8()
        elif name in ("USize", "VSize", "UBits", "VBits"):
            raw = r.data[r.pos:prop_end]
            if len(raw) >= 4:
                out[name.lower()] = int.from_bytes(raw[:4], "little", signed=True)
            elif len(raw) == 2:
                out[name.lower()] = int.from_bytes(raw, "little")
            elif len(raw) == 1:
                out[name.lower()] = raw[0]
        r.pos = prop_end


def iter_package_textures(path: str, texture_classes: set[str]):
    pkg = Package(path)
    rows = []
    for e in pkg.exports:
        cls = pkg.class_name(e)
        if cls not in texture_classes:
            continue
        info = pkg.read_texture(e)
        row = {"package": path, "class": cls, "name": e["name"], "serial": e["size"], "version": pkg.version}
        if info:
            row.update(info)
        rows.append(row)
    return rows


if __name__ == "__main__":
    if len(sys.argv) < 2:
        print("usage: utx_texture_info.py <package.utx>")
        raise SystemExit(2)
    for row in iter_package_textures(sys.argv[1], {"Texture", "FireTexture", "WetTexture", "IceTexture", "ScriptedTexture", "WaveTexture", "Shader"}):
        print(row)
