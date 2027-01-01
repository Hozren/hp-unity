"""The comparison must cover the same non-service maps twice on one player."""
from pathlib import Path
import re
import unittest
from test_maps import SERVICE
from PIL import Image

ROOT=Path(__file__).resolve().parents[2]
REPORT=ROOT/"Verification/LightingTrial"

class CampaignReport(unittest.TestCase):
    def test_viewer(self):
        html=(REPORT/"campaign.html").read_text(encoding="utf-8-sig")
        names=re.findall(r"<option>(\w+)</option>",html)
        self.assertCountEqual(names,[f.stem for f in (ROOT/"GameData/Maps").glob("*.unr") if f.stem not in SERVICE])
        runs=re.findall(r'"(light-\d+-\d+)"',html)
        self.assertEqual(len(set(runs)),2)
        self.assertEqual(len({(REPORT/b/"build.txt").read_bytes() for b in runs}),1)
        for batch in runs:
            for scene in names:
                with self.subTest(batch=batch,scene=scene):
                    folder=REPORT/batch/(batch+"-"+scene)
                    self.assertIn("DRV CMD stop ",(folder/"player.log").read_text(encoding="utf-8-sig"))
                    for view in ("classic","trial","restored"):
                        with Image.open(folder/(view+".png")) as im:
                            self.assertEqual(im.size,(800,450))
                            im.verify()

    def test_links(self):
        for file in ("AGENTS.md","STATUS.md","PLAN.md","LIGHT_SOURCES.md","docs/LightingPerformance.md",
                     "tests/LightingTrial/README.md","tests/CampaignLighting/README.md","Verification/LightingTrial/README.md"):
            path=ROOT/file
            content=path.read_text(encoding="utf-8-sig")
            for link in re.findall(r"\]\(([^)]+)\)",content):
                # Historical route captures were moved out of the build tree.
                if file in ("PLAN.md","STATUS.md") and link.startswith("Builds/Verification/"): continue
                if "://" in link or link.startswith("#"): continue
                with self.subTest(document=file,link=link):
                    self.assertTrue((path.parent/link.split("#")[0]).exists(),link)

if __name__=="__main__":
    unittest.main()
