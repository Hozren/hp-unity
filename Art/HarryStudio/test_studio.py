import bpy,unittest,sys
from mathutils import Vector
class StudioTest(unittest.TestCase):
    def test_studio(self):
        scene=bpy.data.scenes["01 • Harry HD"]
        self.assertEqual(len(scene.objects['skharryMesh'].data.polygons),1016)
        pair=bpy.data.scenes["02 • Before & After"]
        self.assertEqual(len([o for o in pair.objects if o.type=='MESH']),10)
        rig=scene.objects['HD • Skeleton']
        self.assertEqual(len(rig.data.bones),143)
        total=0
        for ob in scene.objects:
            if not ob.get('studio_preview') or ob.type!='MESH':continue
            self.assertEqual(ob.modifiers[0].object,rig)
            self.assertGreater(len(ob.data.vertices),100)
            for v in ob.data.vertices:
                self.assertAlmostEqual(sum(g.weight for g in v.groups),1,places=4)
                for g in v.groups:self.assertIn(ob.vertex_groups[g.group].name,rig.data.bones)
                self.assertLess(abs(v.co.y),.68)
                self.assertLess(abs(v.co.x),.36)
                self.assertTrue(-.02<v.co.z<2.14)
            total+=sum(len(f.vertices)-2 for f in ob.data.polygons)
        print(total,'triangles')
        self.assertTrue(15000<total<22000)
        m=scene.objects['HD • Harry'].data
        self.assertEqual(len(m.uv_layers),1)
        for i,dims in enumerate([(1024,1024),(1024,1024),(1024,512)]):
            img=next(n.image for n in m.materials[i].node_tree.nodes if n.type=='TEX_IMAGE')
            self.assertTrue(img.packed_file)
            self.assertEqual(tuple(img.size),dims)
        self.assertEqual(len(m.polygons),len({tuple(sorted(f.vertices)) for f in m.polygons}))
        for i in [8,9]:self.assertTrue(any(f.material_index==i for f in m.polygons))
        self.assertEqual(len(scene.objects['HD • Fingers'].data.vertices),486)
        self.assertTrue(scene.objects['HD • Round frames'].vertex_groups.get('glasses'))
        print('camera direction',next(a.spaces.active.region_3d.view_rotation@Vector((0,0,1)) for a in bpy.context.screen.areas if a.type=='VIEW_3D'))
result=unittest.main(argv=[__file__],exit=False)
if not result.result.wasSuccessful():raise RuntimeError("Studio validation failed")
