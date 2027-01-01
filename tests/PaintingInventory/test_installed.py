"""Verify automatic GameData discovery in the ordinary Windows build."""
import hashlib
import os
from pathlib import Path
import subprocess
import unittest
from datetime import datetime
from PIL import Image
from test_inventory import ROOT

class Installed(unittest.TestCase):
    def test_stairs(self):
        exe = ROOT/'Builds/Windows/Campaign.exe'
        data = exe.parent/'GameData'
        out = ROOT/'Verification/PortraitRestoration'/datetime.now().strftime('local-%Y%m%d-%H%M%S-%f')
        out.mkdir(parents=True)
        stamp=(exe.parent/'Campaign_Data/build-time.txt').read_text(encoding='utf-8-sig').strip()
        print(out,stamp,flush=True)
        packs=list((ROOT/'GameData/TexturesHD').glob('*.partPortraits.utx'))
        self.assertEqual(len(packs),7)
        for pack in packs:
            target=data/'TexturesHD'/pack.name
            self.assertEqual(hashlib.sha256(target.read_bytes()).digest(),hashlib.sha256(pack.read_bytes()).digest(),pack.name)
        route=out/'route.input'
        commands='wait 1\ncam -143.053 39.421 -24.319 -143.053 39.421 -32.512 45\nwait 0.5\nshot portrait\nwait 0.5\nstop\n'
        route.write_text(commands)
        (out/'commands.txt').write_text(commands)
        log=out/'player.log'
        env=dict(os.environ,HERB_QA_FILE=str(route),HP2_CAMPAIGN_SAVE_DIR=str(out))
        env.pop('HP2_HD_TEXTURES',None)
        subprocess.run([str(exe),'--map',str(data/'Maps/Grandstaircase_hub.unr'),'--play-map','--game-state','GState000',
                        '--verify-scenes','-screen-fullscreen','0','-screen-width','1280','-screen-height','720','-logFile',str(log)],
                       cwd=exe.parent,env=env,check=True,timeout=100)
        text=log.read_text(encoding='utf8',errors='replace')
        for item in (stamp,'DRV CMD stop ','panels=67 portraits=196','HDTEX HP_Portraits2/APortraits.Mona opaque 512x512'):
            self.assertTrue(item in text,item)
        self.assertFalse('Exception:' in text or 'HDTEX package failed' in text)
        with Image.open(out/'portrait.png') as im:
            self.assertEqual(im.size,(1280,720))

if __name__=='__main__':
    unittest.main()
