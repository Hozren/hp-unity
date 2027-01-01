"""Shared Windows test fixture. Every scenario starts a separate local player."""
import datetime
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
PLAYER = Path(os.getenv("HP2_TEST_PLAYER", ROOT/"Builds/Windows/Campaign.exe"))
DATA = PLAYER.parent/"Campaign_Data"
STATES = dict(Adv1Willow="010", Adv3DungeonQuest="060", Adv4Greenhouse="090", Adv6Goyle="110",
              Adv7SlythComRoom="130", Adv8Forest="150", Adv9Aragog="150", Adv11aCorridor="160",
              Adv11bSecrets="160", Adv12Chamber="170", Ch1Rictusempra="040", Ch2Skurge="070",
              Ch3Diffindo="095", Ch4Spongify="140", Ch6WizardCard="160", Ch7Gryffindor="145",
              Grandstaircase_hub="100", Grounds_hub="090")
BATCH = "enemies-" + datetime.datetime.now().strftime("%Y%m%d-%H%M%S-%f")
OUT = ROOT/"Verification/EnemyRoutes"/BATCH
STAMP = (DATA/"build-time.txt").read_text().strip()
def hashes():
    return {p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in
            (PLAYER, DATA/"Managed/Assembly-CSharp.dll")}

class Player(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        OUT.mkdir(parents=True,exist_ok=True)
        cls.binaries = hashes()
        (OUT/"version.json").write_text(json.dumps(dict(build=STAMP, **cls.binaries),indent=2))
        print(OUT,flush=True)

    @classmethod
    def tearDownClass(cls):
        if hashes() != cls.binaries:
            raise AssertionError("Player changed during run")

    def play(self, scene, name, commands, slot=None, *, fast_forward=True):
        folder = OUT/name
        folder.mkdir()
        source = folder/"actions.input"
        source.write_text("\n".join([*commands,"wait .25","stop"])+"\n")
        state = "GState"+STATES[scene]
        path = folder/"start.json"
        if slot is None:
            slot = dict(mapPath=scene+".unr",state=state,currentState=state,health=100)
        path.write_text(json.dumps(slot))
        key = BATCH+"-"+name
        route = ROOT/"Verification/Routes"/key
        run = subprocess.run([sys.executable,"tools/run_mechanics_route.py",key,"--exe",str(PLAYER),
            "--route",str(source),"--slot",str(path),"--timeout","240","--flag=-popupwindow",
            *getattr(self, "extra_player_flags", ())],
            cwd=ROOT,env=dict(os.environ,HP2_MECH_SKIP_INTRO="1" if fast_forward else "0"),
            stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        (folder/"runner.txt").write_bytes(run.stdout)
        self.assertEqual(run.returncode,0,str(route))
        log = (route/"player.log").read_text(errors="replace")
        self.assertIn("Campaign build "+STAMP,log.splitlines())
        self.assertIn("Loaded campaign slot 6: "+scene+".unr",log.splitlines())
        state_line=next((row for row in log.splitlines() if row.startswith("MECH MAP ")), "")
        self.assertEqual(state_line.split("state=")[-1],slot["state"])
        self.assertIn("MECH CMD stop",log)
        error = re.search(r"(?m)^.*(?:\w+Exception:|MECH UNKNOWN|DRV RESPAWN|^ERROR:).*",log)
        self.assertIsNone(error,str(route))
        for line in commands:
            if line.startswith("shot "):
                self.assertTrue((route/(line[5:]+".png")).is_file(),line)
        return route,log
