import bpy, unittest
from mathutils.bvhtree import BVHTree

def tree(obj):
    m=obj.data
    return BVHTree.FromPolygons([v.co for v in m.vertices],[tuple(p.vertices) for p in m.polygons])

class TestWardrobe(unittest.TestCase):
    def test_removable(self):
        full=bpy.data.scenes['03 • V3 — Robe']
        plain=bpy.data.scenes['04 • V3 — Sweater']
        robe=full.objects['V3 • Robe']
        body=full.objects['V3 • Harry']
        knit=full.objects['V3 • Sweater']
        self.assertEqual(set(full.objects)-set(plain.objects),{robe})
        self.assertEqual(len({ob.data for ob in (body,robe,knit)}),3)
        self.assertFalse(set(robe.data.materials)&set(knit.data.materials))
        r=tree(robe)
        for ob in plain.objects:
            if ob.type=='MESH':
                self.assertFalse(r.overlap(tree(ob)),ob.name)
        for ob in (body,knit,robe):
            self.assertEqual(ob.modifiers[0].object,full.objects['V3 • Skeleton'])
            self.assertTrue(ob.data.uv_layers.active)
            for v in ob.data.vertices:
                self.assertAlmostEqual(sum(g.weight for g in v.groups),1,places=5)
        self.assertGreater(knit.dimensions.y,1)
        self.assertGreater(robe.dimensions.z,1.4)
        self.assertIn("HD • Harry",bpy.data.scenes["01 • Harry HD"].objects)
results=unittest.main(argv=[__file__],exit=False)
if not results.result.wasSuccessful():raise RuntimeError("Wardrobe checks failed")
