"""Check floor contact after scripted moves without depending on the walking flag."""
import re
import csv
from collections import defaultdict
import unittest
from concurrent.futures import ThreadPoolExecutor
import test_scenes as routes


class Inventory(unittest.TestCase):
    def test_embedded_marks(self):
        # Check also threads shadowed by a FileName, which the motion index skips.
        directory = routes.ROOT/"Verification/NpcGround"
        walkers = set()
        with (directory/"actors.csv").open(encoding="utf-8-sig") as source:
            for row in csv.DictReader(source):
                if row["ground_candidate"]=="True":
                    walkers.update((row["map"],row[k].lower()) for k in ("actor","cutname") if row[k])
        with (directory/"motions.csv").open(encoding="utf-8-sig") as source:
            tested = {(row["map"],row["actor_alias"].lower(),row["arguments"].split()[0].lower())
                      for row in csv.DictReader(source)
                      if row["ground_candidates"] and row["command"].lower()=="flyto"}
        seen = set()
        for level,state,script,props in routes.scenes():
            for line in props["aThreadScripts"].splitlines():
                words = line.split("//")[0].strip().lower().split()
                if (len(words)==3 or len(words)==4 and words[3].startswith("*")) and words[1]=="flyto":
                    if (level,words[0]) in walkers:
                        seen.add((level,words[0],words[2]))
                        print(script,line.strip())
        self.assertTrue(seen)
        self.assertFalse(seen-tested)


class Contact(unittest.TestCase):
    play = routes.Scenes.play
    frame = routes.Scenes.frame
    setUpClass = classmethod(routes.Scenes.setUpClass.__func__)

    def test_card(self):
        folder,log = self.play("card","Adv1Willow","""speed 8
wait 1
scene Adv1Willow.unr.CutScene14
wait 60
shot card
hallview -71.53 -4.1 15.5 -71.53 -4.7 19.5 55
waitr .4
shot floor
waitdone 200""",isolated=True)
        card = self.frame(folder,"card")
        # At the end mark both trouser legs are above the shadow between the fountains.
        legs = sum(115<r<220 and r-g>20 and r-b>12
                   for x in range(375,425) for y in range(275,307)
                   for r,g,b in [card.getpixel((x,y))])
        self.assertGreater(legs,240)
        self.frame(folder,"floor")
        self.assertIn("Collected wizard card WCStarkey1",log)
        self.assertIn("finish Adv1Willow.unr.CutScene14",log)
        gaps = re.findall(r"^STAGE Harry0 .*still=True gap=([-\d.]+)",log,re.M)
        self.assertTrue(gaps)
        self.assertLess(max(map(float,gaps)),.08)

    def test_bedroom(self):
        with ThreadPoolExecutor(2) as pool:
            jobs = {state:pool.submit(self.bedroom,state,script) for state,script in
                    (("020","02020GoToDADA.int"),("080","08020GoToHerb.int"))}
            for state,job in jobs.items():
                with self.subTest(state=state):
                    job.result()

    def bedroom(self,state,script):
        prefix = "scene "+script+"\n" if state=="080" else ""
        folder,log = self.play("bedroom"+state,"Entryhall_hub",
            prefix+"wait 1.4\nshot start\nwait 1.6\nshot talk\nwait 1\nshot turn","GState"+state,isolated=bool(prefix))
        self.assertTrue("start "+script in log,script)
        for name in ("start","talk","turn"):
            image = self.frame(folder,name)
            if name == "start":
                # The camera follows Ron vertically. Compare the two heads
                # within the same shot so the camera tilt cancels out.
                def hair_top(left,right):
                    for y in range(110,210):
                        if sum(r>65 and g>24 and r>1.6*g and b<.75*g
                               for r,g,b in (image.getpixel((x,y)) for x in range(left,right))) >= 6:
                            return y
                    self.fail(f"Missing hair in {left}..{right} at {folder}")
                self.assertLess(abs(hair_top(110,255)-hair_top(280,420)),16,folder)
        for actor in ("ron","hermione"):
            mesh = re.findall(r"^SOLE "+actor+r"\d+ .*mesh=([-\d.]+)",log.split("start "+script)[1],re.I|re.M)
            self.assertTrue(mesh,actor)
            self.assertLess(max(abs(float(v)) for v in mesh),.08,actor)
            samples = re.findall(r"^STAGE "+actor+r"\d+ .*walk=True still=True gap=([-\d.]+)",log.split("start "+script)[1],re.I|re.M)
            self.assertGreaterEqual(len(samples),2,actor)
            self.assertLess(max(abs(float(v)) for v in samples),.08,actor)

    def test_marks(self):
        plans = defaultdict(list)
        defaults = {"Adv1Willow":"010","Adv9Aragog":"150","Adv12Chamber":"170","Quidditch_Intro":"030"}
        with (routes.ROOT/"Verification/NpcGround/motions.csv").open(encoding="utf-8-sig") as source:
            for row in csv.DictReader(source):
                if (not row["ground_candidates"] or row["command"].lower()!="flyto"
                        or not re.fullmatch(r"\S+(?:\s+\*\S*)?",row["arguments"].strip())):
                    continue
                level = row["map"]
                state = re.search(r"GState(\d+)",row["scene_group"],re.I)
                state = state[1] if state else defaults.get(level,"000")
                pair = row["actor_alias"]+"|flyto|"+row["arguments"].split()[0]
                plans[level,state].append((row["source"],pair))
        self.assertGreaterEqual(sum(map(len,plans.values())),16)
        with ThreadPoolExecutor(5) as pool:
            jobs = {key:pool.submit(self.play,"marks-"+level+state,level,"wait 1.6\nshot map",
                                    "GState"+state,True,";".join(dict.fromkeys(pair for _,pair in plans[key])))
                    for key in plans for level,state in [key]}
            with (self.batch/"marks.csv").open("w",newline="") as dest:
                writer = csv.writer(dest)
                writer.writerow(["map","state","script","command","result"])
                for key,job in jobs.items():
                    with self.subTest(key=key):
                        folder,log = job.result()
                        for script,pair in plans[key]:
                            match = re.search(r"^MARKCHECK "+re.escape(pair)+r" (.*)",log,re.M)
                            self.assertTrue(match,(pair,folder))
                            result = match[1]
                            writer.writerow([*key,script,pair,result])
                            print(key,script,pair,result,flush=True)
                            with self.subTest(script=script,pair=pair):
                                self.assertNotEqual(result,"unavailable")
                                gap = re.match(r"before=([-\d.]+) after=([-\d.]+)",result)
                                self.assertTrue(gap,result)
                                self.assertIn("grounded=True",result)
                                self.assertLess(abs(float(gap[2])),.01)


if __name__=="__main__":
    unittest.main()
