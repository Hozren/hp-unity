"""Check the local captures used by the lighting comparison and report."""
from pathlib import Path
import re
import unittest

REPORT = Path(__file__).resolve().parents[2] / "Verification/LightingTrial"


class Comparison(unittest.TestCase):
    def test_grand_corrections(self):
        html=(REPORT/"compare.html").read_text(encoding="utf-8-sig")
        current,=re.findall(r'const correctedBatch="(light-\d+-\d+)"',html)
        pairs=re.findall(r'data-correction="(light-\d+-\d+) (\w+)"',html)
        self.assertEqual([shot for _,shot in pairs],["torch","niche","tower","librarySun"])
        for previous,shot in pairs:
            self.assertNotEqual(current,previous)
            for batch in (previous,current):
                frame=REPORT/batch/(batch+"-details")/(shot+".png")
                self.assertTrue(frame.is_file(),frame)

    def test_grand_staircase(self):
        import csv
        report=(REPORT/"Grandstaircase.md").read_text(encoding="utf-8-sig")
        html=(REPORT/"compare.html").read_text(encoding="utf-8-sig")
        for link in re.findall(r"\]\(([^)]+)\)",report):
            self.assertTrue((REPORT/link).is_file(),link)
        runs=re.findall(r"\]\((light-\d+-\d+)/timing\.csv\)",report.split("## Что изменилось")[0])
        self.assertEqual(len(runs),2)
        self.assertNotEqual(*runs)
        images,=re.findall(r'const grandBatch="(light-\d+-\d+)"',html)
        lamps,=re.findall(r'const lampBatch="(light-\d+-\d+)"',html)
        hashes={(REPORT/name/"build.txt").read_bytes() for name in [images,lamps,*runs]}
        self.assertEqual(len(hashes),1)
        for batch,group,views in ((images,"Grandstaircase_hub",("classic","trial","atriumOff","atrium","solar")),
                                  (lamps,"quality",("upper","lower")),(lamps,"unlit",("upper","lower"))):
            for view in views:
                self.assertTrue((REPORT/batch/(batch+"-"+group)/(view+".png")).is_file(),view)
        table=[line for line in report.splitlines() if line.startswith("| ") and " / " in line]
        self.assertEqual(len(table),7)
        for i,name in enumerate(runs):
            with (REPORT/name/"timing.csv").open() as source:
                rows=list(csv.DictReader(source))
            self.assertEqual([r["mode"] for r in rows],"sync off low medium high climb medium".split())
            for row,line in zip(rows,table):
                values=line.strip("|").split("|")[1:]
                self.assertEqual([float(v.split(" / ")[i].replace(",",".")) for v in values],
                                 [float(row[k]) for k in ("fps","p95_ms","p99_ms")])
                if row["mode"] in ("medium","climb"):
                    self.assertLessEqual(float(row["p95_ms"]),16.7)
                    self.assertLessEqual(float(row["p99_ms"]),25)

    def test_performance_plan(self):
        root = REPORT.parents[1]
        doc = root/"docs"/"LightingPerformance.md"
        content = doc.read_text(encoding="utf-8-sig")
        links = re.findall(r"\]\(([^)]+)\)",content)
        self.assertGreaterEqual(len(links),5)
        for link in links:
            self.assertTrue((doc.parent/link).is_file(),link)
        self.assertIn("docs/LightingPerformance.md",(root/"PLAN.md").read_text(encoding="utf-8-sig"))

    def test_recorded_frame_times(self):
        plan = (REPORT.parents[1]/"docs/LightingPerformance.md").read_text(encoding="utf-8-sig")
        cached, baseline = plan.split("## Исходные замеры до оптимизации")
        for current, section in ((True,cached),(False,baseline)):
            with self.subTest(cached=current):
                self.check_frame_times(section,current)

    def check_frame_times(self,plan,current):
        import csv
        sources=re.findall(r"\]\(([^)]+/timing\.csv)\)",plan)
        self.assertEqual(len(sources),2)
        self.assertNotEqual(*sources)
        columns=[]
        for path in sources:
            with (REPORT.parents[1]/"docs"/path).open() as stream:
                rows=list(csv.DictReader(stream))
            self.assertEqual([row["mode"] for row in rows],
                             "sync off low medium high frozen maps noField medium off".split())
            columns.append(rows)
            for row in rows:
                if row["mode"] in ("low","medium","high"):
                    for key,limit in (("faces",450),("draws",5000)):
                        self.assertEqual(float(row[key])<limit,current,(path,key,row[key]))
        table=[line for line in plan.splitlines() if line.startswith("| ") and " / " in line and "p95" not in line]
        self.assertEqual(len(table),len(columns[0]))
        for line,left,right in zip(table,*columns):
            values=[v.strip().replace(",",".") for v in line.strip("|").split("|")]
            actual = [float(x) for x in values[1:3]+values[3].split(" / ")]
            expected = [float(row[key]) for key in ("fps","p95_ms") for row in (left,right)]
            self.assertEqual(actual,expected)

    def test_lighting_instructions(self):
        root = REPORT.parents[1]
        for source in ("AGENTS.md","STATUS.md","tests/LightingTrial/README.md"):
            doc = root/source
            links = re.findall(r"\]\(([^)]+)\)",doc.read_text(encoding="utf-8-sig"))
            for link in links:
                if "LightingTrial/" in link:
                    self.assertTrue((doc.parent/link).is_file(),link)

    def test_report(self):
        links = re.findall(r"\]\(([^)]+)\)", (REPORT / "README.md").read_text(encoding="utf-8-sig"))
        self.assertGreaterEqual(len(links), 35)
        for link in links:
            self.assertTrue((REPORT / link).is_file(), link)

    def test_slider_frames(self):
        html = (REPORT / "compare.html").read_text(encoding="utf-8-sig")
        quality, = re.findall(r'const qualityBatch="(light-\d+-\d+)"',html)
        pairs=re.findall(r'data-quality="(\w+) (\w+)"',html)
        self.assertEqual(pairs,[("bowl","bowl"),("tables","tables"),("steps0","steps3"),("light1","light3")])
        for left,right in pairs:
            for folder,key in (("unlit" if left==right else "quality",left),("quality",right)):
                self.assertTrue((REPORT/quality/(quality+"-"+folder)/(key+".png")).is_file(),key)
        shadow, = re.findall(r'const shadowBatch="(light-\d+-\d+)"', html)
        views = re.findall(r'data-shadow="(\w+)"',html)
        self.assertEqual(views,["candles","hearth","chest","logs","stairs","near","clear","away"])
        for view in views:
            for suffix in ("Off","On"):
                path = REPORT/shadow/(shadow+"-shadow"+suffix)/(view+".png")
                self.assertTrue(path.is_file(),path)
        spill = re.findall(r'data-spill="(\w+)"',html)
        self.assertEqual(spill,["stairs","lamp","fire","hallfire"])
        before,after = re.findall(r'spill(?:Before|After)="(light-\d+-\d+)"',html)
        self.assertNotEqual(before,after)
        for batch in (before,after):
            for view in spill:
                path = REPORT/batch/(batch+"-Entryhall_hub")/(view+".png")
                self.assertTrue(path.is_file(),path)
        bounce, = re.findall(r'const bounceBatch="(light-\d+-\d+)"',html)
        views = re.findall(r'data-bounce="(\w+)"',html)
        self.assertEqual(len(views),6)
        for view in views:
            for suffix in ("Off","On"):
                path = REPORT/bounce/(bounce+"-warm")/(view+suffix+".png")
                self.assertTrue(path.is_file(),path)
        sun, = re.findall(r'const sunBatch="(light-\d+-\d+)"',html)
        pairs = re.findall(r'data-sun="(\w+) (\w+)"',html)
        self.assertGreaterEqual(len(pairs),4)
        for pair in pairs:
            for frame in pair:
                self.assertTrue((REPORT/sun/(sun+"-shafts")/(frame+".png")).is_file(),frame)
        frames = re.findall(r'data-field="([^"]+)"',html)
        self.assertEqual(frames,["atrium","trial"])
        batches = re.findall(r'src=frame\("(light-\d+-\d+)"\)',html)
        self.assertEqual(len(batches),2)
        for batch in batches:
            for name in frames:
                self.assertTrue((REPORT/batch/(batch+"-Entryhall_hub")/(name+".png")).is_file(),name)
        current, previous = re.findall(r'const (?:current|previous)="(light-\d+-\d+)"', html)
        gallery = re.findall(r'data-pair-light="([^"]+)"',html)
        self.assertEqual(len(gallery),5)
        for name in gallery:
            other = (previous,"burning") if name.startswith("walk") else (current,"cold")
            for batch, state in [(current,"burning"),other]:
                self.assertTrue((REPORT/batch/(batch+"-"+state)/(name+".png")).is_file(),name)
        scenes = re.findall(r'data-map="([^"]+)"(?: data-pair="([^"]+)")?', html)
        self.assertEqual(len(scenes), 7)
        cold, warm, before, after, old, new, secret, general = re.findall(r"'(light-\d+-\d+)'", html)
        lighting = re.findall(r'data-warm="([^"]+)"', html)
        self.assertEqual(len(lighting), 5)
        for batch in (cold, warm):
            for name in lighting:
                self.assertTrue((REPORT / batch / (batch+"-Entryhall_hub") / (name+".png")).is_file(), name)
        props = re.findall(r'data-prop="([^"]+)"', html)
        self.assertEqual(len(props), 5)
        for batch in (before, after):
            for name in props:
                self.assertTrue((REPORT / batch / (batch+"-Entryhall_hub") / (name+".png")).is_file(), name)
        views = re.findall(r'data-arch="([^"]+)"', html)
        self.assertEqual(views, ["view00", "view04", "view10"])
        for batch in (old, new):
            for name in views:
                self.assertTrue((REPORT / batch / (batch+"-arch") / (name+".png")).is_file(), name)
        for scene, pair in scenes:
            batch = secret if scene in ("dark", "single", "lit") else general
            prefix = batch + "/" + batch + "-"
            for name in (pair or "classic trial").split():
                self.assertTrue((REPORT / (prefix+scene) / (name+".png")).is_file(), scene+name)


if __name__ == "__main__":
    unittest.main()
