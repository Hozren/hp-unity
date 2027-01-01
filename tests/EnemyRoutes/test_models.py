"""Check actual actors against the placement inventory, then render their original clips."""
import csv
import re
import unittest
from concurrent.futures import ThreadPoolExecutor

from PIL import Image, ImageChops, ImageStat
from player import Player, ROOT, OUT

# Scene and actor used for isolated animation sampling. Other maps check live bindings.
SAMPLES = {
    "firecrabSmall": ("Adv4Greenhouse","firecrabSmall0","Idle Walk attack knockback flip2back recover"),
    "firecrabLarge": ("Adv6Goyle","firecrabLarge5","Idle Walk roar attack flip2back recover"),
    "orangesnail": ("Ch2Skurge","orangesnail0","Idle locomotion Stunned spin"),
    "GNOME": ("Adv4Greenhouse","GNOME0","Breath runattack runattackbite knockback eatloop throw"),
    "Imp": ("Adv11bSecrets","Imp0","Idle run attack knockback Stunned thrown"),
    "CornishPixie": ("Adv6Goyle","CornishPixie0","Idle Fly attack stunspin stunhitground"),
    "Bowtruckle": ("Adv4Greenhouse","Bowtruckle0","Idle Walk attack React"),
    "SpiderSmall": ("Adv6Goyle","SpiderSmall13","Idle Walk"),
    "SpiderLarge": ("Adv4Greenhouse","SpiderLarge0","Idle Walk attack flippedOver"),
    "SpiderAttendent": ("Adv9Aragog","SpiderAttendent0","Idle Walk attack flippedOver"),
    "Horklumps": ("Adv4Greenhouse","Horklumps4","idle1 attack"),
    "SpikyPlant": ("Adv4Greenhouse","SpikyPlant6","Idle preattack attack"),
    "Tentacula": ("Adv4Greenhouse","Tentacula0","Idle Walk idlemad"),
    "WhompingWillow": ("Adv1Willow","WhompingWillow0","Root1UP Root2UP Root3UP ReleaseRon"),
    "BossRailMove": ("Ch2Skurge","BossRailMove0","Flying throw Taunt"),
    "Aragog": ("Adv9Aragog","Aragog0","Idle run Bite knockback slump"),
    "Basilisk": ("Adv12Chamber","Basilisk1","Idle spit InPain Snap1 Die"),
}
with (ROOT/"ObjectInventory/placed_actors.csv").open(encoding="utf-8-sig") as f:
    PLACED = [r for r in csv.DictReader(f) if r["class"] in {*SAMPLES,"Peeves"}]
SCENES = sorted({r["map"] for r in PLACED})

class Models(Player):
    def test_roster(self):
        self.assertEqual(len(SAMPLES),17)
        with (ROOT/"enemy_inventory.csv").open(encoding="utf-8-sig") as f:
            rows = list(csv.reader(f))[1:]
        for kind,(scene,actor,clips) in SAMPLES.items():
            with self.subTest(kind=kind):
                record, = [r for r in rows if r[0]==kind and r[2]==scene]
                self.assertIn(actor,record[4].split())
                self.assertTrue(set(clips.split()) <= set(re.findall(r"(\w+):\d+@",record[7])))
        self.assertEqual({(r[0],r[2]) for r in rows if r[0] in {*SAMPLES,"Peeves"}},
                         {(r["class"],r["map"]) for r in PLACED})

    def scene(self,scene):
        rows=[r for r in PLACED if r["map"]==scene]
        poses={actor:clips for level,actor,clips in SAMPLES.values() if scene==level}
        commands=["wait 1","shot gameplay"] + [("enemy "+r["actor"]+" "+poses.get(r["actor"],"")).strip() for r in rows]
        route,log=self.play(scene,scene,commands)
        errors=[]
        for row in rows:
            actor=row["actor"]
            record=re.search(rf"^ENEMY {actor} mesh=(\S+) bones=(\d+) verts=(\d+) materials=(\d+) textured=(\d+)",log,re.M)
            if not record or record[1].lower()!=row["mesh"].lower() or min(map(int,record.groups()[1:]))<1 or record[4]!=record[5]:
                errors.append(f"{actor} expected {row['mesh']} textured skin, got {record and record[0]}")
            scale=re.search(rf"^ENEMY {actor} .* scale=\(([^)]+)\)",log,re.M)
            values=list(map(float,scale[1].split(","))) if scale else []
            if len(values)!=3 or not 0<min(values)<=max(values)<100 or max(values)-min(values)>.001:
                errors.append(f"{actor} invalid uniform scale {values}")
            if actor in poses and not re.search(rf"^ENEMY {actor} .* active=True ",log,re.M):
                errors.append(f"{actor} disabled in sample scene")
        stats=[]
        for actor,clips in poses.items():
            for clip in clips.split():
                frames=[]
                for i in range(3):
                    with Image.open(route/f"{actor}-{clip}-{i}.png") as im:
                        frames.append(im.convert("RGB"))
                def pixels(frame):
                    bg=Image.new("RGB",frame.size,(255,0,255))
                    return sum(ImageChops.difference(frame,bg).convert("L").histogram()[20:])
                area=min(map(pixels,frames))
                delta=max(sum(ImageStat.Stat(ImageChops.difference(frames[0],im)).sum) for im in frames[1:])
                stats.append([actor,clip,area,delta])
                if area<90 or delta<500:
                    errors.append(f"{actor}/{clip} expected >=90 pixels and >=500 RGB change, got {area}, {delta}")
        with (OUT/scene/"poses.csv").open("w",newline="") as f:
            csv.writer(f).writerows([["actor","clip","pixels","change"],*stats])
        (OUT/scene/"failures.txt").write_text("\n".join(errors))
        if errors:
            self.fail(str(errors[:4]))

    def test_campaign(self):
        with ThreadPoolExecutor(3) as pool:
            jobs={s:pool.submit(self.scene,s) for s in SCENES}
            for scene,job in jobs.items():
                with self.subTest(scene=scene):
                    job.result()
                    print(scene,"PASS",flush=True)

if __name__=="__main__":
    unittest.main()
