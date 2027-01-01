"""Grand staircase: cover authored beams, warm torch fire and occlusion at wall joins."""
import json
import struct
import subprocess
import sys
import unittest
from PIL import Image, ImageStat
import test_light as suite

sys.path.insert(0,str(suite.ROOT/"Verification/EnhancedTextureAnalysis"))
from utx_texture_info import Package, Reader


def location(pkg,actor):
    r=Reader(pkg.data,actor["offset"])
    if actor["flags"] & 0x02000000:
        node=r.compact()
        r.compact()
        r.pos+=12
        if node: r.compact()
    while r.pos<actor["offset"]+actor["size"]:
        name=pkg.names[r.compact()]
        if name=="None": break
        info=r.u8()
        if info&15==10: r.compact()
        if info&15==3: continue
        code=(info>>4)&7
        size=(1,2,4,12,16)[code] if code<5 else (r.u8,r.u16,r.i32)[code-5]()
        if info&128:
            index=r.u8()
            if index>=128: r.u8()
            if index>=192: r.u16()
        if name=="Location":
            x,y,z=struct.unpack_from("<fff",pkg.data,r.pos)
            return tuple(round(v*.0254,2) for v in (y,z,x))
        r.pos+=size


class GrandDetails(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        suite.Trial.setUpClass()
        cls.batch=suite.Trial.batch

    def test_inventory(self):
        p=Package(suite.ROOT/"GameData/Maps/Grandstaircase_hub.unr")
        rays=[]
        torches=[]
        with (self.batch/"actors.txt").open("w") as out:
            for a in p.exports:
                kind=p.class_name(a).lower()
                if not any(k in kind for k in ("lightray","beam","bean","torch","godray","sunray")): continue
                point=location(p,a)
                print(kind,a["name"],point,file=out)
                if "lightray" in kind: rays.append(kind)
                if kind=="norristorch": torches.append(point)
        self.assertEqual((rays.count("lightraybig"),rays.count("lightray"),len(torches)),(12,5,14))
        self.assertTrue(torches and all(torches))


    def test_render(self):
        batch=self.batch
        key=batch.name+"-details"
        slot=batch/"grand.json"
        slot.write_text(json.dumps(dict(mapPath="Grandstaircase_hub.unr",state="GState020",currentState="GState020",health=100)))
        route=batch/"details.input"
        toggle=["debug","waitr .3","debuglight","debug","waitr .45"]
        views={"torch":"-171 33 -3 -167 33.55 -3 46",
               "tower":"-138 47 -17 -139 54 -9 68",
               "library":"-164 56 -101 -168 57 -100 70",
               "upper":"-164 62 -101 -168 62 -100 70",
               "niche":"-162.4 30.3 32.6 -163.37 30.2 33.4 84"}
        commands=["waitr 1"]+toggle
        for label,cam in views.items():
            commands+=["hallview "+cam,"waitr .35","shot "+label]
            if label=="niche":
                for i in (2,6):
                    commands+=["hallcheck "+str(i),"waitr .25","shot niche"+str(i),"hallcheck 0"]
            else:
                commands+=["hallcheck 3","waitr .25","shot "+label+"Sun","hallcheck 0"]
        commands+=["hallview "+views["tower"]]+toggle+["shot restored","waitr .4","stop"]
        route.write_text("\n".join(commands)+"\n")
        folder=batch/key
        with (batch/"details.txt").open("w") as report:
            subprocess.run([sys.executable,"tools/run_route.py",key,str(slot),"--input",str(route),
                            "--flag=--config-dir","--flag="+str(batch/"config"),"--output",str(batch),
                            "--require-build",suite.Trial.stamp,"--width","960","--height","540","--timeout","120"],
                           cwd=suite.ROOT,timeout=150,check=True,stdout=report,stderr=subprocess.STDOUT)
        log=(folder/"player.log").read_text(encoding="utf-8-sig")
        self.assertIn("DRV CMD stop ",log)
        self.assertNotRegex(log,r"Exception:|Shader error|DRV BLOCK|Assertion failed")
        def frame(key):
            with Image.open(folder/(key+".png")) as im:
                return im.convert("RGB")
        with self.subTest(effect="legacy"):
            self.assertIn("HALL shafts active=17",log)
            self.assertIn("HALL shafts restored=17",log)
        for key in ("tower","library"):
            with self.subTest(beam=key):
                self.assertGreater(sum(frame(key+"Sun").convert("L").crop((80,30,900,510)).histogram()[10:]),500)
        with self.subTest(effect="wall"):
            edge=ImageStat.Stat(frame("niche").crop((485,10,493,140))).mean
            self.assertLess(edge[0]-edge[2],18)
            seam=frame("niche").crop((480,0,498,180))
            self.assertLess(max(r-b for r,g,b in seam.getdata()),45)
        with self.subTest(effect="torch"):
            colors=[g/r for r,g,b in frame("torch").crop((310,55,650,350)).getdata() if r>220 and b<135]
            self.assertGreater(len(colors),400)
            self.assertGreater(sum(colors)/len(colors),.48)


if __name__=="__main__":
    unittest.main()

