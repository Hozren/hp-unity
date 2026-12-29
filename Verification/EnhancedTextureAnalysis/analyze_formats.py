"""Parse formats/dimensions for all repo and enhanced .utx packages.

Outputs texture_formats.csv, format_summary.json, changed_package_overlap.csv.
Uses the same reader as utx_texture_info.py (ported from the Unity port).
"""
from __future__ import annotations

import csv
import json
import sys
from collections import Counter, defaultdict
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from utx_texture_info import iter_package_textures  # noqa: E402

ROOT = Path(__file__).resolve().parent
REPO = Path(r"D:\repos\hp_claude\hp2_campaign")
EXT = Path(r"D:\R.G. Catalyst\Harry Potter and the Chamber of Secrets _enchanced")
CLASSES = {"Texture", "FireTexture", "WetTexture", "IceTexture", "ScriptedTexture", "WaveTexture", "Shader"}


def support(row: dict) -> str:
    fmt = row.get("format") or 0
    comp = row.get("comp_format")
    src = row.get("source_texture")
    if src not in (None, 0):
        return "redirect"
    if fmt == 0 and comp in (None, 0):
        return "palette"
    if row.get("version") == 115 and comp == 7:
        return "dxt5-v115-comp7"
    return "compressed-other"


def scan(folder: Path, source: str) -> list[dict]:
    rows = []
    for pkg in sorted(folder.glob("*.utx")):
        try:
            tex = iter_package_textures(str(pkg), CLASSES)
        except Exception as exc:  # noqa: BLE001
            print(f"ERROR {source} {pkg.name}: {type(exc).__name__}: {exc}", file=sys.stderr)
            continue
        for r in tex:
            r = dict(r)
            r["source_texture"] = r.pop("source", None)
            r["source"] = source
            r["texture"] = r.pop("name")
            r["support"] = support(r)
            r["flags"] = ";".join(r.get("flags", []))
            r.pop("package", None)
            r["package_file"] = pkg.name
            rows.append(r)
            print(f"{source} {pkg.name}: {len(tex)} texture rows", file=sys.stderr)
    return rows


def main() -> int:
    ext_rows = scan(EXT / "Textures", "enhanced")
    repo_rows = scan(REPO / "GameData" / "Textures", "repo")
    columns = ["source", "package_file", "version", "class", "texture", "serial", "format", "comp_format",
               "palette", "source", "usize", "vsize", "ubits", "vbits", "flags", "support"]
    columns = ["source", "package_file", "version", "class", "texture", "serial", "format", "comp_format",
               "palette", "source_texture", "usize", "vsize", "ubits", "vbits", "flags", "support"]
    with (ROOT / "texture_formats.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, columns, extrasaction="ignore"); w.writeheader(); w.writerows(ext_rows + repo_rows)

    summary = {
        "repo": {"rows": len(repo_rows), "support": dict(Counter(r["support"] for r in repo_rows)),
                 "formats": dict(Counter(str(r.get("format")) for r in repo_rows)),
                 "comp_formats": dict(Counter(str(r.get("comp_format")) for r in repo_rows))},
        "enhanced": {"rows": len(ext_rows), "support": dict(Counter(r["support"] for r in ext_rows)),
                     "formats": dict(Counter(str(r.get("format")) for r in ext_rows)),
                     "comp_formats": dict(Counter(str(r.get("comp_format")) for r in ext_rows))},
    }

    # Identify same-name packages that are byte-identical to the repo, using the earlier comparison.
    identical = set()
    with (ROOT / "textures_compare.csv").open(encoding="utf-8") as f:
        for r in csv.DictReader(f):
            if r["repo_sha256"] and r["repo_sha256"] == r["ext_sha256"]:
                identical.add(r["name"].lower())
    summary["identical_packages"] = len(identical)

    ext_by_leaf = defaultdict(list)
    for r in ext_rows:
        ext_by_leaf[r["texture"].rsplit(".", 1)[-1].lower()].append(r)
    repo_by_leaf = defaultdict(list)
    for r in repo_rows:
        repo_by_leaf[r["texture"].rsplit(".", 1)[-1].lower()].append(r)

    changed_overlap = []
    for lf in sorted(set(ext_by_leaf) & set(repo_by_leaf)):
        cand = [r for r in ext_by_leaf[lf] if r["package_file"].lower() not in identical]
        if not cand:
            continue
        repo_dim = max(((r.get("usize") or 0) * (r.get("vsize") or 0), r.get("usize"), r.get("vsize")) for r in repo_by_leaf[lf])
        best_ext = max(cand, key=lambda r: (r.get("usize") or 0) * (r.get("vsize") or 0))
        ext_area = (best_ext.get("usize") or 0) * (best_ext.get("vsize") or 0)
        changed_overlap.append({
            "texture": lf,
            "enhanced_packages": ";".join(sorted({r["package_file"] for r in cand})),
            "enhanced_formats": ";".join(sorted({str(r.get("format")) + "/" + str(r.get("comp_format")) for r in cand})),
            "enhanced_support": ";".join(sorted({r["support"] for r in cand})),
            "enhanced_usize": best_ext.get("usize"),
            "enhanced_vsize": best_ext.get("vsize"),
            "repo_packages": ";".join(sorted({r["package_file"].rsplit(".", 1)[0] for r in repo_by_leaf[lf]})),
            "repo_usize": repo_dim[1], "repo_vsize": repo_dim[2],
            "area_ratio": round(ext_area / repo_dim[0], 2) if repo_dim[0] else None,
            "resolution": "higher" if ext_area > repo_dim[0] else ("same" if ext_area == repo_dim[0] else "lower"),
        })
    with (ROOT / "changed_package_overlap.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, list(changed_overlap[0].keys())); w.writeheader(); w.writerows(changed_overlap)
    summary["changed_or_new_packages"] = {
        "distinct_overlapping_names": len(changed_overlap),
        "resolution_counts": dict(Counter(r["resolution"] for r in changed_overlap)),
        "support_counts_of_best_enhanced": dict(Counter(r["enhanced_support"] for r in changed_overlap)),
    }
    (ROOT / "format_summary.json").write_text(json.dumps(summary, indent=2), encoding="utf-8")
    print(json.dumps(summary, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
