"""Regression for exposed calves and tented centre back in the Windows Walk preview."""
import os,unittest
from pathlib import Path
from PIL import Image

class Hem(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        root=Path(__file__).resolve().parents[2]/'Verification/Students'
        cls.run_dir=Path(os.getenv('HP2_ROBE_CAST',max(root.glob('cast-*'))))
        print(cls.run_dir)
        cls.log=(cls.run_dir/'player.log').read_text(encoding='utf8',errors='replace')

    def frame(self,name):
        self.assertIn(f'MOTION {name} Walk ',self.log)
        im=Image.open(self.run_dir/f'{name}-2.png').convert('RGB')
        self.assertEqual(im.size,(384,480))
        return im

    def test_calf(self):
        for name in ['Ron','FredWeasley','Draco','TomRiddle']:
            with self.subTest(name=name):
                im=self.frame(name)
                # Brown/grey flannel within the charcoal back, clear of the house tape.
                # The moving cuff of the robe can rise above the ankle. Only
                # count trousers above the tape, and reject breaks in the tape.
                pixels=[]
                gaps=[]
                for x in range(128,187):
                    edge=next((y for y in range(350,425) for r,g,b in [im.getpixel((x,y))]
                               if (r>g+20 and r>b+16 if name in ('Ron','FredWeasley') else g>r+14 and g>b+5)),None)
                    if edge is None:gaps.append(x)
                    pixels.extend(im.getpixel((x,y)) for y in range(310,edge or 391))
                self.assertGreater(sum(b>=r and r<60 for r,g,b in pixels),2300)
                leaks=sum(24<r<90 and 3<=r-g<=16 and g>b for r,g,b in pixels)
                print(name,'exposed pixels',leaks)
                self.assertLess(leaks,20)
                self.assertFalse(gaps)

    def test_centre(self):
        im=self.frame('Goyle')
        edge=[]
        for x in range(130,209):
            ys=[y for y in range(330,420) for r,g,b in [im.getpixel((x,y))] if g>r+14 and g>b+5]
            self.assertTrue(ys,x)
            edge.append(min(ys))
        rise=(edge[0]+edge[-1])/2-min(edge)
        print('Centre rise px',rise)
        self.assertLess(rise,9)

if __name__=='__main__':unittest.main()
