"""Compare full-resolution pixels in a fixed stairwell view against the original player."""
import json,unittest,os
from pathlib import Path
from PIL import Image,ImageChops,ImageStat
HERE=Path(__file__).resolve().parent
OUT=HERE.parents[1]/'Verification/Performance'

class Detail(unittest.TestCase):
    def test_native(self):
        ref=Image.open(HERE/'native.png').convert('RGB')
        self.assertEqual(ref.size,(1920,1080))
        runs=sorted(OUT.glob(os.getenv("HP2_STEP","final")+'-*/result.json'))
        self.assertTrue(runs)
        for data in runs:
            folder=data.parent
            with self.subTest(run=folder.name):
                shot=Image.open(folder/folder.name/'stair.png').convert('RGB')
                diff=ImageChops.difference(shot,ref)
                diff.point(lambda x:min(255,x*5)).resize((480,270)).save(folder/'error.png')
                mae=max(ImageStat.Stat(diff).mean)
                count=sum(diff.convert('L').histogram()[12:])
                print(folder.name,round(mae,4),count)
                (folder/'detail.json').write_text(json.dumps(dict(mae=mae,changed=count)))
                self.assertLess(mae,.15)
                self.assertLess(count,2000)
if __name__=='__main__': unittest.main(verbosity=2)
