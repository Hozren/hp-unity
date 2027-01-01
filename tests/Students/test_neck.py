"""Check skin coverage at the shirt and jaw on all eighteen student rigs."""
import bpy,sys,unittest
from pathlib import Path
root=Path(__file__).resolve().parents[2]
bpy.ops.wm.open_mainfile(filepath=str(root/'Art/Students/Students.blend'))
class Collar(unittest.TestCase):
    def test_bridge(self):
        heads=[o for o in bpy.context.scene.objects if o.get('part')=='head']
        self.assertEqual(len(heads),18)
        for o in heads:
            with self.subTest(rig=o.name):
                arm=o.parent
                neck=arm.data.bones['bip01 Neck'].head_local
                jaw=arm.data.bones['bip01 Head'].head_local
                s=neck.z/1.69
                pieces={p.get('part'):p for p in arm.children}
                knit=pieces['knit'].data
                rim=[v.co for v in knit.vertices if abs(v.co.y)<.135*s and v.co.z>neck.z-.08*s]
                print(o.name,'neck',tuple(round(c,3) for c in neck),'jaw',tuple(round(c,3) for c in jaw),
                      'knit top',round(max(p.z for p in rim),3))
                self.assertIn('neck',pieces)
                bridge=pieces['neck']
                vs=bridge.data.vertices
                self.assertLess(min(v.co.z for v in vs),max(p.z for p in rim)-.04*s)
                self.assertGreater(max(v.co.z for v in vs),jaw.z+.03*s)
                for j in range(0,len(vs),32):
                    ring=vs[j:j+32]
                    # The buried end tapers inside the pullover. Only that
                    # first ring may be narrower than the exposed throat.
                    if j==0:
                        self.assertTrue(all(v.co.z<neck.z-.05*s for v in ring))
                    else:
                        self.assertGreater(max(v.co.y for v in ring)-min(v.co.y for v in ring),.115*s)
                    for v in ring:self.assertAlmostEqual(sum(g.weight for g in v.groups),1,places=5)
                self.assertIn('collar',pieces)
                self.assertEqual({g.name for g in bridge.vertex_groups},{'bip01 Spine2','bip01 Neck','bip01 Head'})
                self.assertGreater(sum(len(v.groups)>1 for v in vs),96)
                self.assertTrue(all(f.area>1e-9 for f in bridge.data.polygons))
r=unittest.main(argv=[__file__],exit=False)
if not r.result.wasSuccessful():raise RuntimeError('Neck fit failed')
