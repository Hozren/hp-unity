"""Cast Lumos twice at each new light using the normal aim and projectile path."""
import json
import re
import subprocess
import sys
import unittest
import test_light as suite


class Switches(unittest.TestCase):
    def test_cast(self):
        self.cast(False)

    def test_grand(self):
        self.cast(True)

    def cast(self,grand):
        suite.Trial.setUpClass()
        batch=suite.Trial.batch
        name=batch.name+"-cast"
        slot=batch/"cast.json"
        scene,state=("Grandstaircase_hub.unr","GState020") if grand else ("Entryhall_hub.unr","GState000")
        slot.write_text(json.dumps(dict(mapPath=scene,state=state,currentState=state,health=100)))
        config=batch/"config"
        config.mkdir(parents=True)
        (config/"Game.ini").write_text("[WinDrv.WindowsClient]\nEnhancedLighting=True\n")
        targets=["LampEntrance8"] if grand else ["LampEntrance0","FireHP2_bigtorch0"]
        commands=["wait .8","learn 4"]
        for actor in targets:
            commands += (["stage "+actor] if actor.startswith("Lamp") else ["tp -20 -6.6 -14","wait .65","lookat -17.34 -4.46 -10.97"])
            commands += ["wait .6","lumosfixtures "+actor,"shot "+actor+"Before"]
            for suffix in ("Off","On"):
                commands += ["aimhold","wait .2","aimrelease","wait 2","lumosfixtures "+actor,"shot "+actor+suffix]
        route=batch/"cast.input"
        route.write_text("\n".join(commands+["wait .4","stop"])+"\n")
        with (batch/"cast.txt").open("w") as report:
            subprocess.run([sys.executable,"tools/run_mechanics_route.py",name,"--slot",str(slot),
                            "--flag=--config-dir", "--flag="+str(config),"--route",str(route),
                            "--output",str(batch),"--timeout","120"],
                           cwd=suite.ROOT,timeout=150,check=True,stdout=report,stderr=subprocess.STDOUT)
        log=(batch/name/"player.log").read_text(encoding="utf-8-sig")
        self.assertIn("HALL lighting view=",log)
        self.assertNotRegex(log,r"Exception:|Shader error|DRV BLOCK|Assertion failed")

        for actor in targets:
            self.assertEqual(re.findall("LUMOSFIX TOGGLE name="+actor+r" lit=(\d)",log),["0","1"])


if __name__=="__main__":
    unittest.main()
