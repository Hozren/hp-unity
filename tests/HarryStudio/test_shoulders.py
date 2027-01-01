import bpy,bmesh,unittest
from mathutils.bvhtree import BVHTree

class Tailoring(unittest.TestCase):
    def test_shoulders(self):
        for ob in bpy.data.objects:
            if not (ob.get('school_robe') or ob.name=='V4 • Sweater'):continue
            with self.subTest(object=ob.name):
                bm=bmesh.new()
                bm.from_mesh(ob.data)
                stack=[next(iter(bm.verts))]
                seen=set(stack)
                while stack:
                    v=stack.pop()
                    for e in v.link_edges:
                        x=e.other_vert(v)
                        if x not in seen:seen.add(x);stack.append(x)
                self.assertEqual(len(seen),len(bm.verts),ob.name)
                self.assertFalse(any(not e.is_contiguous for e in bm.edges if len(e.link_faces)==2))
                self.assertTrue(all(len(e.link_faces) in (1,2) for e in bm.edges))
                self.assertFalse(any(e.is_boundary and 1.3<((e.verts[0].co+e.verts[1].co)*.5).z<1.63 and abs(((e.verts[0].co+e.verts[1].co)*.5).y)>.13 for e in bm.edges))
                bm.free()
    def test_fit(self):
        ctx=bpy.context
        ctrl=ctx.scene.objects['V7 • Robe']
        ctrl['Hood']=True
        ctrl.update_tag()
        ctx.view_layer.update()
        dg=ctx.evaluated_depsgraph_get()
        ob=ctx.scene.objects['V7 • Hood up']
        m=ob.evaluated_get(dg).data
        print('Raised hood dimensions',list(ob.dimensions))
        self.assertLess(ob.dimensions.y,.412)
        self.assertLess(ob.dimensions.x,.454)
        self.assertLess(max(v.co.z for v in m.vertices),2.14)
        self.assertLess(min(v.co.z for v in m.vertices if v.co.x<-.12),1.60)
        glasses=['Harry Spectacles'] if 'Harry Spectacles' in ctx.scene.objects else ['V4 • Round frames','V4 • Lenses']
        for name in ['V4 • Harry',*glasses]+['V4 • Locks '+str(i) for i in range(1,4)]:
            with self.subTest(name=name):
                hits=BVHTree.FromObject(ob,dg).overlap(BVHTree.FromObject(ctx.scene.objects[name],dg))
                if hits:
                    pts=[m.polygons[i].center for i,j in hits]
                    print('Overlap',name,[(round(min(v[k] for v in pts),3),round(max(v[k] for v in pts),3)) for k in range(3)])
                self.assertEqual(len(hits),0,name)
r=unittest.main(argv=[__file__],exit=False,verbosity=2)
if not r.result.wasSuccessful():raise RuntimeError('tailoring failed')
