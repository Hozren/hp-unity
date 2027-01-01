"""Regression measurements on the Windows fit-audit contact views."""
import os
import json
from pathlib import Path
import unittest
import numpy as np
from PIL import Image

base = Path(__file__).resolve().parents[2]/'Verification/Fit17'
folder = Path(os.environ.get('HP2_FIT_FRAMES',max(base.glob('poses-*'))))
cast = Path(os.environ.get('HP2_ROBE_CAST',max((base.parent/'Students').glob('cast-*'))))


def shot(i):
    with Image.open(folder/f'Hermione-{i}.png') as image:
        return np.asarray(image.convert('RGB'), dtype=float)


class Portrait(unittest.TestCase):
    def test_hair_lining(self):
        # The inner side of the rear hair shell covers the background
        # between the neck and the long locks, also at three quarters.
        for phase,x,y in ((30,112,245),(30,269,245),(32,117,245),(32,292,245)):
            with self.subTest(view=phase,x=x):
                im=shot(phase)
                patch=im[y:y+25,x:x+12]
                # The neutral backdrop is blue-grey. Hair is warm brown.
                holes=int((patch[:,:,2]>patch[:,:,0]).sum())
                print('Back of hair',phase,x,'background',holes)
                self.assertLess(holes,5)

    def test_matching_build(self):
        fit_version=json.loads((folder/'version.json').read_text())
        cast_version=json.loads((cast/'version.json').read_text())
        for key in ('Campaign.exe','Assembly-CSharp.dll','resources.assets'):
            self.assertEqual(fit_version[key],cast_version[key],key)

    def test_raised_knee(self):
        # The mid-panel test in test_evidence looks at phase 16 only.
        # In 17 and 19 the near knee reaches the waistband on opposite sides.
        for phase,x in ((17,183),(19,239)):
            with Image.open(cast/f'Hermione-{phase}.png') as image:
                r,g,b=np.asarray(image.convert('RGB'),dtype=int)[269:294,x-12:x+12].transpose(2,0,1)
            tights=(r>28)&(r<90)&(r-g>=4)&(r-g<=16)&(g>=b)&(r-b>=8)
            print('Upper pleat breakthrough',phase,int(tights.sum()))
            with self.subTest(phase=phase):
                self.assertLess(tights.sum(),65)

    def test_face(self):
        face = shot(30)
        for x in (150,253):
            eye = face[112:139,x-20:x+20]
            detail = np.abs(np.diff(eye,axis=1)).mean()
            print('Eye gradient',x,detail)
            self.assertGreater(detail,6.5 if x==150 else 5.1)
        skin = face[147:180,132:164].mean(axis=(0,1))
        self.assertGreater(skin[0],skin[1]+25)
        self.assertGreater(skin[1],skin[2]+8)

    def test_stride(self):
        for start in (100,200):
            widths = []
            for phase in range(start,start+32):
                mask = shot(phase)[268:355,:,1] < 82
                self.assertTrue(mask.any(axis=1).all())
                span = 384-mask.argmax(axis=1)-mask[:,::-1].argmax(axis=1)
                y=int(span.argmax())
                widths.append((int(span.max()),phase,268+y,int(mask[y].argmax())))
            print('Max projected skirt span',sorted(widths,reverse=True)[:4])
            with self.subTest(gait=start):
                self.assertLess(max(widths)[0],185)


if __name__=='__main__':
    print(folder,cast)
    unittest.main(verbosity=2)
