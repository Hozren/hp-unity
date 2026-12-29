"""List all enhanced-build texture packages with UModel and intersect with repo textures.

Outputs:
  external_textures.csv   package,class,name,serial_size
  texture_overlap.csv     enhanced_name,enhanced_package,repo_packages,repo_class,repo_u,repo_v
  overlap_by_package.csv  enhanced_package,textures,names_matching_original
"""
from __future__ import annotations

import csv
import json
import re
import subprocess
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parent
REPO = Path(r"D:\repos\hp_claude\hp2_campaign")
EXT = Path(r"D:\R.G. Catalyst\Harry Potter and the Chamber of Secrets _enchanced")
UMODEL = Path(r"D:\repos\hp_claude\tools\umodel\umodel_64.exe")
LIST_RE = re.compile(r"^\s*\d+\s+([0-9A-F]+)\s+([0-9A-F]+)\s+(\S+)\s+(.+?)\s*$")
TEXTURE_CLASSES = {"Texture", "FireTexture", "WetTexture", "IceTexture", "ScriptedTexture", "WaveTexture", "Shader", "AnimTexture", "FractalTexture", "CellularTexture"}


def leaf(name: str) -> str:
    return name.rsplit(".", 1)[-1].lower()


def main() -> int:
    ext_rows = []
    pkg_stats = []
    for pkg in sorted(EXT.joinpath("Textures").glob("*.utx")):
        proc = subprocess.run([str(UMODEL), "-list", str(pkg)], capture_output=True, text=True, errors="replace", timeout=300)
        out = proc.stdout + "\n" + proc.stderr
        count = 0
        for line in out.splitlines():
            m = LIST_RE.match(line)
            if not m:
                continue
            offset, size, cls, name = m.groups()
            if cls not in TEXTURE_CLASSES:
                continue
            ext_rows.append({"package": pkg.name, "class": cls, "name": name, "serial_size": int(size, 16)})
            count += 1
        pkg_stats.append({"package": pkg.name, "texture_exports": count, "load_ok": bool(re.search(r"Loading package:", out))})
        print(f"{pkg.name}: {count} texture exports", flush=True)
    (ROOT / "external_textures.csv").write_text("", encoding="utf-8")
    with (ROOT / "external_textures.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, ["package", "class", "name", "serial_size"])
        w.writeheader(); w.writerows(ext_rows)

    repo_rows = []
    with (REPO / "Verification" / "TextureAudit" / "textures.csv").open(encoding="utf-8-sig", newline="") as f:
        for r in csv.DictReader(f):
            repo_rows.append(r)
    repo_by_leaf = defaultdict(list)
    for r in repo_rows:
        repo_by_leaf[leaf(r["texture"])].append(r)

    ext_by_leaf = defaultdict(list)
    for r in ext_rows:
        ext_by_leaf[leaf(r["name"])].append(r)

    overlap_leafs = sorted(set(repo_by_leaf) & set(ext_by_leaf))
    overlap = []
    for lf in overlap_leafs:
        ext_pkgs = sorted({r["package"] for r in ext_by_leaf[lf]})
        repo_pkgs = sorted({r["package"] for r in repo_by_leaf[lf]})
        for ep in ext_pkgs:
            # collect the repo rows for this leaf, deduplicated by package
            seen = {}
            for rr in repo_by_leaf[lf]:
                seen.setdefault(rr["package"], rr)
            overlap.append({
                "enhanced_name": lf,
                "enhanced_package": ep,
                "repo_packages": ";".join(repo_pkgs),
                "repo_class": ";".join(sorted({rr["class"] for rr in repo_by_leaf[lf]})),
                "repo_u": ";".join(sorted({rr["u_size"] for rr in repo_by_leaf[lf]})),
                "repo_v": ";".join(sorted({rr["v_size"] for rr in repo_by_leaf[lf]})),
            })
    with (ROOT / "texture_overlap.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=list(overlap[0].keys())); w.writeheader(); w.writerows(overlap)

    # per enhanced package: how many of its exported texture leaves match an original name
    pkg_match = defaultdict(set)
    for r in ext_rows:
        lf = leaf(r["name"])
        if lf in repo_by_leaf:
            pkg_match[r["package"]].add(lf)
    overlap_pkgs = []
    for st in pkg_stats:
        p = st["package"]
        names = {leaf(r["name"]) for r in ext_rows if r["package"] == p}
        overlap_pkgs.append({"enhanced_package": p, "textures": st["texture_exports"], "distinct_names": len(names), "names_matching_original": len(pkg_match[p]), "match_pct": round(100.0 * len(pkg_match[p]) / len(names), 1) if names else 0})
    with (ROOT / "overlap_by_package.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=list(overlap_pkgs[0].keys())); w.writeheader(); w.writerows(overlap_pkgs)

    summary = {
        "external_texture_exports": len(ext_rows),
        "external_distinct_leaf_names": len(ext_by_leaf),
        "repo_texture_rows": len(repo_rows),
        "repo_distinct_leaf_names": len(repo_by_leaf),
        "overlap_distinct_names": len(overlap_leafs),
        "overlap_pct_of_repo_names": round(100.0 * len(overlap_leafs) / len(repo_by_leaf), 1),
        "overlap_pct_of_external_names": round(100.0 * len(overlap_leafs) / len(ext_by_leaf), 1),
        "overlap_by_enhanced_package": overlap_pkgs,
    }
    (ROOT / "external_catalog_summary.json").write_text(json.dumps(summary, indent=2), encoding="utf-8")
    print(json.dumps({k: v for k, v in summary.items() if k != "overlap_by_enhanced_package"}, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
