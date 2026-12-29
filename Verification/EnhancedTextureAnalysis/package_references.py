"""Extract exact package imports (ClassName == 'Package') from map/System packages."""
from __future__ import annotations

import csv
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from utx_texture_info import Package  # noqa: E402

ROOT = Path(__file__).resolve().parent
REPO = Path(r"D:\repos\hp_claude\hp2_campaign\GameData")
EXT = Path(r"D:\R.G. Catalyst\Harry Potter and the Chamber of Secrets _enchanced")


def package_imports(path: Path) -> set[str]:
    pkg = Package(str(path))
    result = set()
    for _cp, cn, _outer, nm in pkg.imports:
        if pkg.names[cn] == "Package":
            result.add(pkg.names[nm])
    return result


def scan(root: Path, side: str) -> tuple[list[dict], list[str]]:
    rows = []
    all_names = set()
    for sub, pattern in (("Maps", "*.unr"), ("System", "*.u")):
        for path in sorted((root / sub).glob(pattern)):
            try:
                names = package_imports(path)
            except Exception as exc:  # noqa: BLE001
                print(f"ERROR {path}: {exc}", file=sys.stderr)
                continue
            all_names.update(names)
            rows.append({"side": side, "file": f"{sub}/{path.name}", "package_imports": ";".join(sorted(names))})
    return rows, sorted(all_names)


def main() -> None:
    repo_rows, repo_names = scan(REPO, "repo")
    ext_rows, ext_names = scan(EXT, "enhanced")
    with (ROOT / "package_references.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, ["side", "file", "package_imports"]); w.writeheader(); w.writerows(repo_rows + ext_rows)
    dr_repo = [n for n in repo_names if n.lower().startswith("drtex")]
    dr_ext = [n for n in ext_names if n.lower().startswith("drtex")]
    summary = {
        "repo": {"files": len(repo_rows), "referenced_packages": len(repo_names), "drtex_referenced": dr_repo},
        "enhanced": {"files": len(ext_rows), "referenced_packages": len(ext_names), "drtex_referenced": dr_ext},
    }
    (ROOT / "package_references_summary.json").write_text(json.dumps(summary, indent=2), encoding="utf-8")
    print(json.dumps(summary, indent=2))


if __name__ == "__main__":
    main()
