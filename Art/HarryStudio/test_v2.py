import bpy,bmesh,unittest
class TestModel(unittest.TestCase):
    def test_model(self):
        scene=bpy.data.scenes["01 • Harry HD"]
        compare=bpy.data.scenes["02 • V1 vs V2"]
        rig=scene.objects["HD • Skeleton"]
        for side in ("L","R"):
            hand=scene.objects['HD • Hand '+side]
            shoe=scene.objects['HD • Oxford '+side]
            self.assertLess(shoe.dimensions.y,.145)
            self.assertLess(shoe.dimensions.x,.35)
            self.assertGreater(len(shoe.data.materials),7)
            print(side,shoe.dimensions)
            bm=bmesh.new()
            bm.from_mesh(hand.data)
            self.assertFalse(any(not e.is_manifold for e in bm.edges))
            self.assertEqual(len(bm.verts)-len(bm.edges)+len(bm.faces),2)
            self.assertGreater(bm.calc_volume(signed=True),0)
            self.assertEqual(sum(f.material_index==1 for f in bm.faces),20)
            bm.free()
            for ob in [hand,shoe,scene.objects['HD • Harry']]:
                self.assertIn('V2 • '+ob.name,compare.objects)
                self.assertEqual(ob.modifiers[0].object,rig)
                for v in ob.data.vertices:
                    self.assertAlmostEqual(sum(g.weight for g in v.groups),1,places=4)
                    for g in v.groups:self.assertIn(ob.vertex_groups[g.group].name,rig.data.bones)
        self.assertIn('V1 • HD • Fingers',compare.objects)
        self.assertNotIn('HD • Fingers',scene.objects)
result=unittest.main(argv=[__file__],exit=False)
if not result.result.wasSuccessful():raise RuntimeError('Invalid mesh')
