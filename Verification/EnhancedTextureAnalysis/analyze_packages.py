"""Compare HP2 texture packages in the repo with the Enhanced Mod build.

Read-only analysis: computes hashes, locates package-name references in the
repo's maps/system/scripts, and writes CSV/JSON artefacts next to this file.
"""
from __future__ import annotations

import csv
import hashlib
import json
import os
import re
import sys
from collections import defaultdict
from pathlib import Path

REPO = Path(r"D:\repos\hp_claude\hp2_campaign")
ORIG = Path(r"D:\repos\hp_claude\hp2_orig")
EXT = Path(r"D:\R.G. Catalyst\Harry Potter and the Chamber of Secrets _enchanced")
OUT = Path(__file__).resolve().parent


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def describe(path: Path) -> dict | None:
    if not path.is_file():
        return None
    return {"bytes": path.stat().st_size, "sha256": sha256(path)}


def compare_dir(sub: str, pattern: str) -> list[dict]:
    names = set()
    for root in (REPO / "GameData", ORIG, EXT):
        d = root / sub
        if d.is_dir():
            names.update(p.name for p in d.iterdir() if p.is_file() and p.suffix.lower() == pattern)
    rows = []
    for name in sorted(names, key=str.lower):
        row = {"name": name}
        for label, root in (("repo", REPO / "GameData"), ("orig", ORIG), ("ext", EXT)):
            d = describe(root / sub / name)
            if d:
                row[f"{label}_bytes"] = d["bytes"]
                row[f"{label}_sha256"] = d["sha256"]
            else:
                row[f"{label}_bytes"] = ""
                row[f"{label}_sha256"] = ""
        rows.append(row)
    return rows


def write_csv(name: str, rows: list[dict]) -> None:
    if not rows:
        return
    keys = list(rows[0].keys())
    with (OUT / name).open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, keys)
        w.writeheader()
        w.writerows(rows)


def build_reference_index() -> dict[str, list[str]]:
    """Return package-base-name -> files that contain that ASCII token."""
    index: dict[str, list[str]] = defaultdict(list)
    token = re.compile(rb"[A-Za-z_][A-Za-z0-9_]{2,}")
    search_roots = [REPO / "GameData" / "Maps", REPO / "GameData" / "System",
                    REPO / "GameData" / "Textures", REPO / "Unity" / "Assets"]
    skip_ext = {".png", ".jpg", ".dds", ".meta", ".cs", ".md", ".json", ".asset", ".prefab", ".unity", ".mat", ".controller", ".anim", ".fbx", ".wav", ".ogg", ".mp3", ".txt", ".csv", ".py", ".dll", ".exe", ".so", ".pdb", ".log", ".shader", ".cginc", ".hlsl"}
    files = []
    for root in search_roots:
        if not root.exists():
            continue
        for dirpath, dirnames, filenames in os.walk(root):
            dirnames[:] = [d for d in dirnames if d not in {"Library", "Temp", "obj", "Logs", "Builds", "bin", "UserSettings"}]
            for fn in filenames:
                p = Path(dirpath) / fn
                if p.suffix.lower() in skip_ext:
                    continue
                try:
                    if p.stat().st_size > 400 * 1024 * 1024:
                        continue
                except OSError:
                    continue
                files.append(p)
    for p in files:
        try:
            data = p.read_bytes()
        except OSError:
            continue
        found = {m.group().decode("ascii", "ignore") for m in token.finditer(data)}
        for t in found:
            index[t.lower()].append(str(p.relative_to(REPO)))
    return index


def main() -> int:
    tex = compare_dir("Textures", ".utx")
    maps = compare_dir("Maps", ".unr")
    system = compare_dir("System", ".u")
    write_csv("textures_compare.csv", tex)
    write_csv("maps_compare.csv", maps)
    write_csv("system_compare.csv", system)

    repo_names = {r["name"].lower() for r in tex if r["repo_bytes"] != ""}
    ext_rows = [r for r in tex if r["ext_bytes"] != ""]
    ext_only = [r for r in ext_rows if r["name"].lower() not in repo_names]
    same = [r for r in tex if r["repo_bytes"] != "" and r["ext_bytes"] != "" and r["repo_sha256"] == r["ext_sha256"]]
    changed = [r for r in tex if r["repo_bytes"] != "" and r["ext_bytes"] != "" and r["repo_sha256"] != r["ext_sha256"]]

    index = build_reference_index()
    refs = []
    for r in ext_only:
        base = Path(r["name"]).stem.lower()
        used_by = index.get(base, [])
        refs.append({"name": r["name"], "ext_bytes": r["ext_bytes"], "referenced_by": ";".join(sorted(used_by))})
    write_csv("ext_only_references.csv", refs)

    referenced_ext_only = [r for r in refs if r["referenced_by"]]
    referenced_texture_bases = sorted({Path(r["name"]).stem.lower() for r in tex if r["ext_bytes"] != ""})
    ext_only_refs_in_maps = sorted({Path(r["name"]).stem.lower() for r in refs if any(x.startswith("GameData/Maps/") for x in r["referenced_by"].split(";"))})
    ext_only_refs_in_system = sorted({Path(r["name"]).stem.lower() for r in refs if any(x.startswith("GameData/System/") for x in r["referenced_by"].split(";"))})

    summary = {
        "repo_texture_utx": len(repo_names),
        "repo_texture_bytes": sum(r["repo_bytes"] for r in tex if r["repo_bytes"] != ""),
        "ext_texture_utx": len(ext_rows),
        "ext_texture_bytes": sum(r["ext_bytes"] for r in ext_rows if r["ext_bytes"] != ""),
        "same_name": len(same),
        "same_name_but_bytes_differ": [r["name"] for r in changed],
        "ext_only_count": len(ext_only),
        "ext_only_bytes": sum(r["ext_bytes"] for r in ext_only),
        "ext_only_referenced_by_repo": len(referenced_ext_only),
        "ext_only_referenced_names": [r["name"] for r in referenced_ext_only],
        "ext_only_referenced_in_maps": ext_only_refs_in_maps,
        "ext_only_referenced_in_system": ext_only_refs_in_system,
        "maps_repo_vs_orig": {
            "same": sum(1 for r in maps if r["repo_sha256"] and r["repo_sha256"] == r["orig_sha256"]),
            "diff": [r["name"] for r in maps if r["repo_sha256"] and r["orig_sha256"] and r["repo_sha256"] != r["orig_sha256"]],
            "repo_vs_ext_diff": [r["name"] for r in maps if r["repo_sha256"] and r["ext_sha256"] and r["repo_sha256"] != r["ext_sha256"]],
            "repo_vs_ext_same": sum(1 for r in maps if r["repo_sha256"] and r["ext_sha256"] and r["repo_sha256"] == r["ext_sha256"]),
        },
        "system_repo_vs_orig": {
            "same": sum(1 for r in system if r["repo_sha256"] and r["repo_sha256"] == r["orig_sha256"]),
            "diff": [r["name"] for r in system if r["repo_sha256"] and r["orig_sha256"] and r["repo_sha256"] != r["orig_sha256"]],
            "repo_vs_ext_diff": [r["name"] for r in system if r["repo_sha256"] and r["ext_sha256"] and r["repo_sha256"] != r["ext_sha256"]],
            "repo_vs_ext_same": sum(1 for r in system if r["repo_sha256"] and r["ext_sha256"] and r["repo_sha256"] == r["ext_sha256"]),
        },
    }
    (OUT / "summary.json").write_text(json.dumps(summary, indent=2, ensure_ascii=False), encoding="utf-8")
    print(json.dumps(summary, indent=2, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main())
