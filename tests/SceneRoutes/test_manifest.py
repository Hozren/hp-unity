"""Read map properties to select a valid load state and audit the scene manifest."""
from collections import defaultdict
import csv
from pathlib import Path
import re
import sys
import struct
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT/"Verification/EnhancedTextureAnalysis"))
from utx_texture_info import Package, Reader, read_name


def properties(pkg, actor, placement=False):
    r = Reader(pkg.data, actor["offset"])
    if actor["flags"] & 0x02000000:
        node = r.compact()
        r.compact()
        r.pos += 12
        if node:
            r.compact()
    while r.pos < actor["offset"] + actor["size"]:
        key = pkg.names[r.compact()]
        if key == "None":
            break
        info = r.u8()
        kind, code = info & 15, (info >> 4) & 7
        if kind == 10:
            r.compact()
        size = (1,2,4,12,16)[code] if code < 5 else (r.u8,r.u16,r.i32)[code-5]()
        if kind == 3:
            continue
        if info & 128:
            i = r.u8()
            if i >= 128:
                r.u8()
            if i >= 192:
                r.u16()
        end = r.pos + size
        if placement and key=="Location" and size==12:
            x,y,z = struct.unpack_from("<fff",pkg.data,r.pos)
            yield key, (y*.0254,z*.0254,x*.0254)
        if placement and key=="Rotation" and size==12:
            yield key, struct.unpack_from("<iii",pkg.data,r.pos)
        if kind == 13:
            yield key, read_name(r,pkg.version)
        if kind == 6:
            yield key, pkg.names[r.compact()]
        r.pos = end


def scenes():
    with (ROOT/"Verification/EmbeddedSceneManifest.csv").open(encoding="utf-8-sig") as src:
        targets = {row["Map"]+".unr."+row["CutSceneActor"] for row in csv.DictReader(src)}
    for level in sorted({s.split(".")[0] for s in targets}):
        pkg = Package(ROOT/"GameData/Maps"/(level+".unr"))
        world = next(a for a in pkg.exports if pkg.class_name(a) == "Level")
        r = Reader(pkg.data, world["offset"])
        if pkg.names[r.compact()] != "None":
            raise ValueError(level)
        count, capacity = r.i32(), r.i32()
        members = {r.compact() for _ in range(count)}
        for index, actor in enumerate(pkg.exports,1):
            script = level+".unr."+actor["name"]
            if script not in targets:
                continue
            props = defaultdict(str)
            props["member"] = index in members
            for key, value in properties(pkg,actor,placement=True):
                if isinstance(value,tuple):
                    props[key] = value
                else:
                    props[key] += value+"\n"
            states = re.findall(r"GState\d{3}",props["Group"],re.I)
            state = next((s for s in states if s not in props["ExcludeGameStates"]),
                         "GState020" if level.endswith("_hub") else "GState000")
            yield level, "GState"+state[-3:], script, props


class Manifest(unittest.TestCase):
    def test_willow_destinations(self):
        pkg = Package(ROOT/"GameData/Maps/Adv1Willow.unr")
        names = {a["name"].lower() for a in pkg.exports}
        for actor in pkg.exports:
            if pkg.class_name(actor).lower() in ("cutmark","interpolationpoint","cutcamerapos","patrolpoint"):
                names.update(value.lower() for key,value in properties(pkg,actor) if key=="CutName")
        self.assertIn("firstcarsplinepoint",names)
        self.assertIn("lastcarsplinepoint",names)
        print("EndCarPoint in named map destinations:", "endcarpoint" in names)
        self.assertEqual(next(p["FileName"].strip() for _,_,s,p in scenes()
                              if s=="Adv1Willow.unr.CutScene0"),"00050WhompFree")

    def test_threads(self):
        seen = set()
        overrides = 0
        for level, state, script, p in scenes():
            if script=="Adv11aCorridor.unr.CutScene1":
                self.assertEqual(p["FileName"].strip(),"17130RockFall",list(p.keys()))
            self.assertNotIn(script, seen)
            seen.add(script)
            self.assertTrue(p["aThreadScripts"],script)
            self.assertNotIn(state,p["ExcludeGameStates"],script)
            self.assertTrue(p["member"],script)
            overrides += bool(p["FileName"].strip())
            print(script,state,p["Location"],p["FileName"].strip() or "-")
        self.assertEqual(len(seen),228)
        self.assertEqual(overrides,17)


if __name__ == "__main__":
    unittest.main()
