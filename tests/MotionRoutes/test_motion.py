import os
import re
import subprocess
import sys
from pathlib import Path
import unittest
from PIL import Image, ImageChops
sys.path.insert(0, str(Path(__file__).resolve().parents[1]/"EnemyRoutes"))
import player
player.STATES["Grounds_hub"] = "020"
player.STATES["Ch3Diffindo"] = "090"

player.BATCH = "motion-" + player.BATCH[8:]
player.OUT = player.ROOT/"Verification/Motion"/player.BATCH
os.environ["HP2_MOUNT_TRACE"] = "1"


def heights(log, field):
    values = [float(y) for y in re.findall(field+r"=\([^,]+, ([-.\d]+),", log)]
    if len(values) > 1:
        peak = max(abs(a-b) for a,b in zip(values,values[1:]))
        drop = max(max(values[:i+1])-v for i,v in enumerate(values))
        with (player.OUT/"measurements.txt").open("a") as f:
            print(field,len(values),f"maxStep={peak:.3f} maxDrop={drop:.3f}",file=f)
    return values


class Motion(player.Player):
    def frames(self, route):
        with Image.open(route/"early.png") as a, Image.open(route/"late.png") as b:
            w, h = a.size
            box = (w*3//8,h//3,w*5//8,h*4//5)
            diff = ImageChops.difference(a.crop(box), b.crop(box)).convert("L")
            self.assertGreater(sum(diff.histogram()[16:])/diff.width/diff.height, .05)

    def test_mount(self):
        route, log = self.play("Grounds_hub","mount",[
            "wait 3","tp -35.5 -0.916 -20","wait .5","lookat -35.5 -1 -24",
            "move 0 1 .8","shot early","wait .75","shot late","wait 1.75"])
        self.frames(route)
        self.assertTrue("MOUNT begin clip=climb96start" in log)
        with (player.OUT/"settle.txt").open("w") as report:
            subprocess.run([sys.executable, player.ROOT/"Verification/MountSettle/check_traces.py",
                            route/"player.log"],stdout=report,check=True)
        y = heights(log.split("MOUNT begin",1)[1],"root")
        self.assertGreater(len(y),30)
        self.assertGreater(y[-1]-y[0],2)
        self.assertLess(max(max(y[:i+1])-v for i,v in enumerate(y)),.10)
        self.assertLess(max(abs(a-b) for a,b in zip(y,y[1:])),.16)
        self.assertNotIn("motion=Land",log.split("MOUNT begin",1)[1])

    def test_hold_forward(self):
        route, log = self.play("Grounds_hub","hold",[
            "wait 3","tp -35.5 -0.916 -20","wait .5","lookat -35.5 -1 -24",
            "shot early","move 0 1 2.8","shot late","wait .4"])
        self.frames(route)
        move = log.split("MECH CMD move 0 1 2.8")[1].split("MECH MOVE end")[0]
        self.assertTrue("MOUNT begin clip=climb96start" in move)
        after = move.rsplit("mount=True",1)[-1]
        rows = re.findall(r"MTRACE .*?body=\([^,]+, [^,]+, ([-.\d]+)\).*?mount=False .*?motion=(\w+)",after)
        self.assertGreater(len(rows),12)
        forward = float(rows[0][0]) - float(rows[-1][0])
        print(f"Forward after mount: {forward:.3f} m",flush=True)
        self.assertGreater(forward,1.0)
        self.assertIn("run",[motion for _,motion in rows[:5]])

    def test_clips(self):
        _, log = self.play("Ch3Diffindo","clips",[
            "wait 2","tp -8.054 1.11 53.45","wait .4","lookat -10.304 1.88 53.45",
            "move 0 1 .4","shot low","wait 1.5",
            "tp -41.778 4.36 -8.054","wait .4","lookat -41.778 5.944 -10.304",
            "move 0 1 .4","shot middle","wait 2.5",
            "tp 13.548 -5.39 -49.506","wait .4","lookat 13.548 -3 -55",
            "move 0 1 .75","jump 0 1","shot high","wait .4"])
        for clip, minimum in [("64",1.35),("96end",2.1),("32",.55)]:
            marker = "MOUNT begin clip=climb"+clip
            self.assertTrue(marker in log,marker)
            segment = log.split(marker,1)[1].split("MECH CMD tp")[0]
            y = heights(segment,"root")
            self.assertGreater(len(y),20)
            self.assertGreater(y[-1]-y[0],minimum)
            self.assertLess(max(max(y[:i+1])-v for i,v in enumerate(y)),.10,clip)
            self.assertLess(max(abs(a-b) for a,b in zip(y,y[1:])),.16,clip)

    def test_npc(self):
        route, log = self.play("Grandstaircase_hub","npc",[
            "wait 2","tp -100.6 42.6 6.8","wait .8","lookat -98.5 40 2","wait .2",
            "stairnpc .35","shot early","stairnpc .85","shot late","stairnpc .7","wait .3"])
        self.frames(route)
        y = heights(log,"npc")
        self.assertGreater(len(y),60)
        self.assertGreater(y[0]-y[-1],2)
        self.assertLess(max(abs(a-b) for a,b in zip(y,y[1:])),.18)

    def test_jump(self):
        _, log = self.play("Grandstaircase_hub","jump",[
            "wait 2","tp -100.6 42.6 6.8","wait .8","lookat -98.5 40 2","wait .2",
            "move 0 1 .55","jump 0 1","wait .2"])
        self.assertTrue(re.search(r"MECH JUMP clip=Jump2 .*rise=1\.\d+ landed=True",log))

    def test_steps(self):
        route, log = self.play("Grandstaircase_hub","steps",[
            "wait 2","tp -100.6 42.6 6.8","wait .8","lookat -98.5 40 2","wait .2",
            "move 0 1 .25","shot early","move 0 1 .65","shot late","move 0 1 .1","wait .4",
            "lookat -100.6 43.35 6.8","wait .6","move 0 1 .95","shot up","wait .4"])
        self.frames(route)
        walk = log.split("MECH CMD move",1)[1].split("MECH CMD wait")[0]
        self.assertNotIn("grounded=False",walk)
        for field in ["model","eye"]:
            y = heights(walk,field)
            self.assertGreater(len(y),30,field)
            self.assertGreater(y[0]-y[-1],2,field)
            self.assertLess(max(abs(a-b) for a,b in zip(y,y[1:])),.18,field)
            up = heights(log.split("MECH CMD move 0 1 .95")[1].split("MECH CMD shot")[0],field)
            self.assertGreater(len(up),30,field)
            self.assertGreater(up[-1]-up[0],2,field)
            self.assertLess(max(abs(a-b) for a,b in zip(up,up[1:])),.18,field)


if __name__ == "__main__":
    unittest.main()
