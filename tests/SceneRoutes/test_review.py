"""Recheck recorded player evidence without starting another player."""
import csv
from collections import Counter, defaultdict
import os
import re
import math
import sys
import unittest
from PIL import Image, ImageChops, ImageStat
from test_manifest import ROOT, Package, properties, scenes
sys.path.insert(0,str(ROOT))
from verify_scene_runs import read_run


class Review(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.batch = ROOT/"Verification/SceneRoutes"/os.environ["HP2_SCENE_BATCH"]
        cls.runs = {}
        for folder in [cls.batch]+[cls.batch.parent/s for s in os.getenv("HP2_SCENE_RECHECK","").split(",") if s]:
            paths = list(folder.glob("*/player.log"))
            if not paths:
                raise ValueError(folder)
            for path in paths:
                key = path.parent.name[len(folder.name)+1:]
                cls.runs[key] = path

    def test_soles(self):
        # Record every measured pose. Require repeated evidence to distinguish
        # persistent hovering from one airborne frame of a stride.
        seen = set()
        failures = set()
        count = 0
        with (self.batch/"soles.csv").open("w",newline="") as out:
            writer = csv.writer(out)
            writer.writerow(["run","actor","frame","grounded","gap","mesh","clip","consecutive"])
            for key,path in self.runs.items():
                streak = Counter()
                for line in path.read_text(encoding="utf-8-sig",errors="replace").splitlines():
                    if line.startswith("STAGE ") and " still=False " in line:
                        streak[line.split()[1]] = 0
                    match = re.match(r"SOLE (\S+) frame=(\d+) grounded=(\w+) gap=(\S+) mesh=(\S+) clip=(.*)",line)
                    if not match:
                        continue
                    actor,frame,ground,gap,mesh,clip = match.groups()
                    seen.add((key,actor))
                    count += 1
                    streak[actor] = streak[actor]+1 if float(mesh)>.08 else 0
                    if streak[actor]>=3:
                        failures.add((key,actor,clip))
                    writer.writerow([key,*match.groups(),streak[actor]])
        print("stationary samples",count,"actor/run pairs",len(seen))
        self.assertTrue(count)
        self.assertFalse(failures)

    def test_frames(self):
        batch = self.batch
        files = {f.stem:f for path in self.runs.values() for f in path.parent.glob("*.unr.*.png")}
        blank, unchanged = [], []
        with (batch/"frames.csv").open("w",newline="") as out:
            writer = csv.writer(out)
            writer.writerow(["scene","frame_a","frame_b","contrast_a","contrast_b","mean_change"])
            for _,_,script,_ in scenes():
                images = []
                names = [files[script],files[script+"-b"]]
                for path in names:
                    with Image.open(path) as im:
                        self.assertEqual(im.size,(800,450))
                        images.append(im.crop((55,60,745,370)).convert("L").resize((172,78)))
                contrast = [ImageStat.Stat(i).stddev[0] for i in images]
                change = ImageStat.Stat(ImageChops.difference(*images)).mean[0]
                if max(contrast)<2:
                    blank.append(script)
                if change<.5:
                    unchanged.append(script)
                writer.writerow([script,*(os.path.relpath(p,batch) for p in names),*contrast,change])
        print("dark or flat pairs",blank,"little change",len(unchanged))
        self.assertFalse(blank)

    def test_objects(self):
        batch = self.batch
        poses = defaultdict(dict)
        for key,path in self.runs.items():
            level = key.split("-")[0]
            if level=="willow":
                level = "Adv1Willow"
            if level in ("opening","return"):
                level = "PrivetDr"
            for name,xyz,yaw in re.findall(r"^STAGE (\S+) frame=\d+ pos=\(([^)]+)\) yaw=(\S+) walk=False",
                                            path.read_text(encoding="utf-8-sig",errors="replace"),re.M):
                poses[level].setdefault(name, (tuple(map(float,xyz.split(","))),float(yaw)))
        failures = []
        count = 0
        with (batch/"objects.csv").open("w",newline="") as out:
            writer = csv.writer(out)
            writer.writerow(["map","actor","map_xyz","player_xyz","distance_m","yaw_error_deg"])
            for level,models in poses.items():
                pkg = Package(ROOT/"GameData/Maps"/(level+".unr"))
                for actor in pkg.exports:
                    name = actor["name"]
                    if name not in models or not name.lower().startswith((
                            "chair","table","bench","bookcase","birchtree","mapletree","plants",
                            "tools","candlesfloor","lampwall","torch","desk","bed","cauldron","wardrobe")):
                        continue
                    p = dict(properties(pkg,actor,placement=True))
                    if "Location" not in p:
                        continue
                    pos,yaw = models[name]
                    pitch,angle,_ = p.get("Rotation",(0,0,0))
                    distance = math.dist(pos,p["Location"])
                    error = abs((yaw-angle*360/65536+180)%360-180) if pitch==0 else None
                    writer.writerow([level,name,p["Location"],pos,distance,error])
                    count += 1
                    if not distance<.01 or (error is not None and not error<.15):
                        failures.append((level,name,distance,error))
        print("checked objects",count)
        self.assertGreater(count,100)
        self.assertFalse(failures[:20])

    def test_evidence(self):
        batch = self.batch
        with (ROOT/"npc_map_exports.csv").open(encoding="utf-8-sig") as src:
            people = {(r[0], r[2].lower()) for r in csv.reader(src) if r[-1]=="Персонаж"}
        completed, started, builds = set(),set(),set()
        sources = {}
        gaps, reverse, headings, placements = Counter(), Counter(), Counter(),set()
        for key,path in self.runs.items():
            text = path.read_text(encoding="utf-8-sig",errors="replace")
            level = key.split("-")[0]
            if level=="willow":
                level = "Adv1Willow"
            if level in ("opening","return"):
                level = "PrivetDr"
            if "Scene check " in text:
                build, events = read_run(path)
                builds.add(build)
                for (_,s,_),data in events.items():
                    started.add(s)
                    sources[s] = (os.path.relpath(path,batch),data[0],data[2])
                    if data[2]:
                        completed.add(s)
            for name, value in re.findall(r"NPCHEADING (\S+) dot=([-\d.]+)",text):
                headings[level, name, float(value)<0] += 1
            consecutive = Counter()
            for name, still, gap, dot, clip in re.findall(
                    r"^STAGE (\S+) .*?walk=(?:True|False) still=(\w+) gap=(\S+) dot=(\S+) clip=(.*)$", text,re.M):
                if (level,name.lower()) not in people and not name.lower().startswith("harry"):
                    continue
                placements.add((level,name))
                if still=="True" and gap!="na" and float(gap)>.20:
                    consecutive[name]+=1
                    gaps[level,name] = max(gaps[level,name],consecutive[name])
                else:
                    consecutive[name] = 0
                if float(dot)<-.5 and clip.lower().startswith(("walk","run")):
                    reverse[level,name,clip]+=1
        missing = []
        with (batch/"coverage.csv").open("w",newline="") as out:
            writer = csv.writer(out)
            writer.writerow(["script","state","result","tag","in_level","file","log","start","finish"])
            for level,state,s,p in scenes():
                result = "finish" if s in completed else "start" if s in started else "absent"
                writer.writerow([s,state,result,p["Tag"].strip(),p["member"],p["FileName"].strip(),*sources.get(s,())])
                if result!="finish":
                    missing.append(s)
        print("missing",len(missing),"placements",len(placements),"headings",sum(headings.values()))
        print("negative",[(k,n) for k,n in headings.items() if k[-1]])
        print("reverse",reverse.most_common())
        print("gaps",gaps.most_common())
        self.assertEqual(len(builds),1)
        self.assertTrue(placements and headings)
        self.assertFalse([k for k in headings if k[-1]])
        self.assertFalse([k for k,n in gaps.items() if n>=3])
        self.assertFalse([k for k,n in reverse.items() if n>=3])
        self.assertFalse(missing)


if __name__ == "__main__":
    unittest.main()
