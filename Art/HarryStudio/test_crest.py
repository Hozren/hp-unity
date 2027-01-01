import bpy,unittest
class Crest(unittest.TestCase):
    def test_patch(self):
        s=bpy.data.scenes['03 • V5 — Robe']
        ob=s.objects['V5 • Robe']
        self.assertNotIn(ob.name,bpy.data.scenes['04 • V4 — Sweater'].objects)
        m=ob.data
        crest=[p for p in m.polygons if p.material_index==4]
        self.assertGreater(len(crest),300)
        im=next(n.image for n in m.materials[4].node_tree.nodes if n.type=='TEX_IMAGE')
        self.assertTrue(im.packed_file)
        self.assertEqual(tuple(im.size),(512,512))
        self.assertIn('Gryffindor_flag_source',im.name)
        points=[m.vertices[i] for f in crest for i in f.vertices]
        for p in points:self.assertAlmostEqual(sum(g.weight for g in p.groups),1,places=5)
        for f in crest:self.assertGreater(f.normal.x,0)
        uv=m.uv_layers['Crest']
        for f in crest:
            for j in f.loop_indices:
                x,y=uv.data[j].uv
                self.assertTrue(.07<x<.93 and .19<y<.85)
        size=[max(v.co[i] for v in points)-min(v.co[i] for v in points) for i in [1,2]]
        print('patch size',size)
        self.assertTrue(.046<size[0]<.051 and .037<size[1]<.042)
r=unittest.main(argv=[__file__],exit=False)
if not r.result.wasSuccessful():raise RuntimeError('crest test failed')
