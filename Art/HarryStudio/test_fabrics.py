import bpy,unittest
class Fabrics(unittest.TestCase):
    def test_v4(self):
        s=bpy.data.scenes['03 • V4 — Robe']
        plain=bpy.data.scenes['04 • V4 — Sweater']
        robe=s.objects['V4 • Robe']
        sw=s.objects['V4 • Sweater']
        self.assertEqual(set(s.objects)-set(plain.objects),{robe})
        self.assertEqual(len(sw.data.materials),3)
        for ob in (robe,sw):
            self.assertIn("Weave",ob.data.uv_layers)
            for mat in ob.data.materials:
                for n in mat.node_tree.nodes:
                    if n.type=='TEX_IMAGE':
                        self.assertTrue(n.image.packed_file,n.image.name)
                        if n.image.name.startswith(('knitted_fleece','poly_wool_herringbone')):
                            self.assertGreaterEqual(max(n.image.size),2048)
                    if n.type=='UVMAP':self.assertIn(n.uv_map,ob.data.uv_layers)
        slot=next(i for i,m in enumerate(robe.data.materials) if 'Gryffindor' in m.name)
        faces=[p for p in robe.data.polygons if p.material_index==slot]
        self.assertEqual(len(faces),56)
        img=next(n.image for n in robe.data.materials[slot].node_tree.nodes if n.type=='TEX_IMAGE')
        self.assertEqual(tuple(img.size),(384,422))
        for f in faces:
            for i in f.vertices:
                v=robe.data.vertices[i]
                self.assertAlmostEqual(sum(g.weight for g in v.groups),1,places=4)
        pts=[robe.data.vertices[i].co for p in faces for i in p.vertices]
        for k,value in [(1,.045),(2,.052)]:
            self.assertAlmostEqual(max(p[k] for p in pts)-min(p[k] for p in pts),value,places=5)
r=unittest.main(argv=[__file__],exit=False)
if not r.result.wasSuccessful():raise RuntimeError('V4 failed')
