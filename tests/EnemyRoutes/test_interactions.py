"""Live contact, projectile, carry and checkpoint contracts for campaign enemies."""
import json
import re
import unittest
from PIL import Image
from player import Player

class Interactions(Player):
    def test_spores(self):
        _,log=self.check_events("Adv4Greenhouse","spores",[
            "tp -26.21 -8.55 34","wait .5","shot near","wait 5","shot cloud","health",
            "tp -39 -8.65 69.93","wait 1","health","wait 3","health"],
            r"HORK spores Horklumps\d+ damage=[1-9]")
        hp=list(map(int,re.findall(r"MECH HEALTH (\d+)",log)))
        self.assertLess(hp[1],hp[0])
        self.assertEqual(hp[2],hp[-1])

    def test_spikes(self):
        _,log=self.check_events("Adv4Greenhouse","spikes",[
            "wait 4.5","shot far","tp 12.9 -.3 36.5","lookat 15.06 -2.6 37.84",
            "wait 5","shot near","tp -39 -8.65 69.93","wait 9","shot away"],
            "SpikyPlant6 fired 10 spikes \\(Regrowing\\)","SpikyPlant6 regrew spikes")
        self.assertNotIn("SpikyPlant6 fired",log.partition("MECH CMD tp")[0])

    def test_crabs(self):
        for scene,actor,point,hits in [("Ch7Gryffindor","firecrabSmall0","-41.596 70.235 67.632",1),
                                     ("Adv6Goyle","firecrabLarge5","-28.72 4.40 22.73",3)]:
            with self.subTest(actor=actor):
                _,log=self.check_events(scene,actor,[
                    "learn 22","learn 13","tp "+point,"wait .45","shot up",
                    *(["aim "+actor,"wait .55"]*hits),"wait 2.5","enemy "+actor,"shot down",
                    "aim "+actor,"wait .9","enemy "+actor,"shot pushed","wait 10","enemy "+actor,"shot recover"],
                    "Spell 22 hit "+actor,"Spell 13 hit "+actor)
                samples=re.findall(r"ENEMY "+actor+r" .* pos=(\([^)]+\)) clip=(\w+)",log)
                self.assertEqual(len(samples),3,samples)
                self.assertIn(samples[0][1].lower(),["onback","flip2back"])
                self.assertNotEqual(samples[1][0],samples[0][0])
                if actor == "firecrabLarge5":
                    self.assertEqual(samples[-1][1].lower(),"onback")
                    self.assertLess(float(samples[-1][0].strip("()").split(",")[1]),4.6)
                else:
                    self.assertNotIn(samples[-1][1].lower(),["onback","flip2back"])

    def check_events(self, scene, name, commands, *events):
        route, log = self.play(scene,name,["wait .8","health",*commands,"health"])
        for event in events:
            with self.subTest(event=event):
                self.assertTrue(re.search(event,log),f"{route}: missing {event}")
        return route,log

    def test_imp(self):
        self.check_events("Ch4Spongify","imp",[
            "learn 13","tp .20 1.2 5.48","wait .55","lookat .088 .95 6.021","trigger Imps1",
            "shot standby","wait 1.9","shot bite","health","aim Imp1","wait .65","npc Imp1 .33",
            "wait 1","tp -2.95 1.4 6","wait .5","lookat -2.95 .71 11.44","wait .3","shot carried","aimtap","wait 2","shot thrown"],
            "Imp Imp1 bit Harry for 40","Harry damaged 48","Flipendo stunned Imp1",
            "Harry picked up Imp1","Harry threw Imp1","Imp1 touched Despawner")

    def test_pixie(self):
        route,log=self.check_events("Adv6Goyle","pixie",[
            "learn 22","nearactor CornishPixie0 0 0 1.7","wait .5","enemy CornishPixie0","shot before",
            "wait 2","enemy CornishPixie0","wait 3","enemy CornishPixie0","shot bite","health",
            *(["aim CornishPixie0","wait .18"]*17),"wait 2","shot after"],
            "Pixie attacked for","Harry damaged","Pixie CornishPixie0 hit remaining=0")
        positions=re.findall(r"ENEMY CornishPixie0 .* pos=(\([^)]+\))",log)
        self.assertGreaterEqual(len(set(positions)),2,route)
        hp=list(map(int,re.findall(r"MECH HEALTH (\d+)",log)))
        self.assertLess(hp[1],hp[0],route)
        def blue_pixels(shot):
            with Image.open(route/(shot+".png")) as frame:
                self.assertEqual(frame.size,(960,540))
                rgb=frame.crop((145,205,380,360)).convert("RGB").tobytes()
                return sum(b>r+20 and b>g+10 for r,g,b in zip(rgb[::3],rgb[1::3],rgb[2::3]))
        before,after=blue_pixels("before"),blue_pixels("after")
        self.assertGreater(before,1000,(before,after))
        self.assertLess(after,100,(before,after))

    def test_theft(self):
        slot=dict(mapPath="Ch1Rictusempra.unr",state="GState040",currentState="GState040",
                  health=100,pickedBeans=["test"+str(i) for i in range(10)])
        route,log=self.play("Ch1Rictusempra","theft",["wait .5","beans","nearactor GNOME4 0 .4 1",
            "shot before","wait 1.6","beans","shot after"],slot)
        stolen=re.search(r"Gnome stole (\d+) beans, left=(\d+)",log)
        self.assertIsNotNone(stolen,route)
        self.assertIn(int(stolen[1]),range(1,6))
        self.assertEqual(int(stolen[1])+int(stolen[2]),10)

    def test_small_spider(self):
        self.check_events("Adv6Goyle","small",[
            "tp -34.7 3.65 26.6","lookat -35.17 3.45 26.99","wait 1.8","shot coat",
            "npc SpiderSmall .7","move 0 1 .45","wait .6","shot after"],
            r"Small spider SpiderSmall\d+ attached",r"Small spider SpiderSmall\d+ squashed")

    def test_attendants(self):
        self.check_events("Adv9Aragog","attendants",[
            "learn 19","learn 22","wait 2","shot before","aim AragogWebAnchor0","wait 3",
            "nearactor SpiderAttendent0 0 1 .6","wait 2","health","shot bite","aim SpiderAttendent0",
            "wait 2","shot flipped"],"Aragog Diffindo anchor","Aragog attendant appeared",
            r"Aragog attendant \w+ bite damage=[1-9]","Aragog attendant knocked out SpiderAttendent0")

    def test_bowtruckle(self):
        self.check_events("Adv4Greenhouse","bow",[
            "learn 19","nearactor Bowtruckle0 0 .6 2","shot approach","wait 3.5","health",
            "shot attack","aim Bowtruckle0","wait 1.3","shot bark"],
            r"Bowtruckle Bowtruckle1 twig hit damage=12","Dropped item Bowtruckle0/bark")

    def test_snail(self):
        folder,log=self.check_events("Ch2Skurge","snail",[
            "learn 22","learn 13","tp 23.80 -5.42 8","wait .4","enemy orangesnail0",
            "wait 1","enemy orangesnail0","aim orangesnail0","wait 1.3","enemy orangesnail0",
            "shot stunned","save","wait .3","aim orangesnail0","wait 1.8","enemy orangesnail0","shot push"],
            r"trail disabled; cause=Rictusempra cleared=[1-9]","Spell 22 hit orangesnail0","Spell 13 hit orangesnail0")
        def positions(text):
            return re.findall(r"ENEMY orangesnail0 .* pos=(\([^)]+\))",text)
        points=positions(log)
        self.assertEqual(len(points),4)
        self.assertNotEqual(points[0],points[1])
        self.assertNotEqual(points[2],points[3])
        saved=json.loads((folder/"campaign-slot-6.json").read_text(encoding="utf-8-sig"))
        _,resume=self.play("Ch2Skurge","snail-reload",["wait .3","enemy orangesnail0","shot loaded",
            "aim orangesnail0","wait 1.8","enemy orangesnail0"],saved)
        self.assertEqual(positions(resume)[0],points[2])
        self.assertTrue("Spell 13 hit orangesnail0" in resume)

    def test_gnome_throw(self):
        self.check_events("Adv4Greenhouse","throw",[
            "learn 13","tp -26.9 -8.25 27.2","waitmeal GNOME0","aim GNOME0","wait 1.8",
            "nearactor GNOME0 .2 .7 0","wait 1.4","gnomes","tp -26.31 -8.25 28.6","wait .5","lookat -26.31 -8.63 24.32",
            "wait .3","shot carried","aimtap","wait 2","gnomes","shot thrown"],
            "Gnome Flipendo knockdown GNOME0","Harry picked up gnome GNOME0","Harry threw gnome GNOME0",
            "Gnome burrow at")

    def test_big_spider(self):
        self.check_events("Adv8Forest","large",[
            "learn 22","tp -144.95 -50.4 -61.447","wait .55","lookat -145.856 -51.226 -61.447",
            "wait .9","shot bite","aim SpiderLarge8","wait .65","aim SpiderLarge8","wait .8","shot flipped"],
            "SpiderLarge8 bit Harry","Forest spider SpiderLarge8 Rictusempra hit 2/2",
            "Forest spider stunned: SpiderLarge8")

if __name__=="__main__":
    unittest.main()
