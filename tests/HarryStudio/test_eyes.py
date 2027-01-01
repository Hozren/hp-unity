"""Validate both irises in the Entry Hall optics shot, independently of the UI."""
import os, unittest
from pathlib import Path
from PIL import Image

class Eyes(unittest.TestCase):
    def test_shape(self):
        folder=Path(os.environ['HP2_HARRY_SHOT'])
        log=(folder/'player.log').read_text(errors='replace')
        self.assertIn('DRV CMD shot optics',log)
        version=os.getenv('HP2_HARRY_COMPARE','V16')
        self.assertIn(version,('V16','V15','V14','classic'))
        if version=='classic':self.assertNotRegex(log,r'HarryStudio V1[56]')
        else:self.assertIn('HarryStudio '+version,log)
        with Image.open(folder/'optics.png') as src:
            self.assertEqual(src.size,(1280,720))
            img=src.convert('RGB')
        for cx,cy in [(584,367),(742,357)]:
            with self.subTest(eye=cx):
                points=[]
                for x in range(cx-42,cx+43):
                    for y in range(cy-49,cy+50):
                        r,g,b=img.getpixel((x,y))
                        if g>=22 and g>r*1.25 and g>b*1.14:points.append((x,y))
                self.assertGreater(len(points),95)
                xs,ys=zip(*points)
                width=max(xs)-min(xs)+1
                height=max(ys)-min(ys)+1
                print(cx,len(points),width,height,height/width)
                self.assertTrue(29<=width<=52)
                if version=='V14':self.assertGreater(height/width,1.20)
                else:self.assertTrue(.78<=height/width<=1.20)

if __name__=='__main__':unittest.main(verbosity=2)
