"""Exercise the actual campaign player with an isolated save and a moving camera."""
import sys,unittest,re
from pathlib import Path
from PIL import Image, ImageChops
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'EnemyRoutes'))
import player

player.BATCH=player.BATCH.replace('enemies-','studio-')
player.OUT=player.ROOT/'Verification/HarryGame'/player.BATCH
player.STATES['Grounds_hub']='020'

class StudioPlayer(player.Player):
    extra_player_flags=('--flag=--studio-lighting',)
    def test_walk(self):
        route,log=self.play('Grounds_hub','walk',[
            'wait 3','tp -35.5 -0.916 -20','wait .5','lookat -35.5 -1 -24','wait .5',
            'shot idle','move 0 1 .8','shot climb','wait .75','shot rise','wait 1.75','shot landed',
            'lookat -35.41 1.95 -17','wait .35','shot face'])
        self.assertRegex(log,r'HarryStudio V16 vertices=43024 triangles=\d+ bones=143 hood=down')
        self.assertIn('HALL quality shadows=3 bounce=3 shafts=3 reflections=3',log)
        self.assertIn('MOUNT begin clip=climb96start',log)
        frames=[]
        for name in ('idle','climb','rise','landed','face'):
            with Image.open(route/(name+'.png')) as src:
                img=src.convert('RGB')
                img.thumbnail((800,450))
                img.save(route/(name+'-review.png'))
                w,h=img.size
                box=img.crop((w*3//8,h//3,w*5//8,h*9//10))
                frames.append(box)
                pixels=list(box.get_flattened_data() if hasattr(box,'get_flattened_data') else box.getdata())
                red=sum(r>55 and r>g*1.65 and r>b*1.45 for r,g,b in pixels)
                dark=sum(max(rgb)<70 for rgb in pixels)
                print(name,red,dark,flush=True)
                if name=='idle':
                    self.assertGreater(red,20)
                    self.assertGreater(dark,800)
        diff=ImageChops.difference(frames[1],frames[2]).convert('L')
        self.assertGreater(sum(diff.histogram()[16:])/diff.width/diff.height,.05)

if __name__=='__main__':unittest.main(verbosity=2)
