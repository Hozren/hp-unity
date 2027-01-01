import bpy, unittest
from mathutils.bvhtree import BVHTree
from pathlib import Path

class Hood(unittest.TestCase):
    def test_shape(self):
        ctx=bpy.context
        s=ctx.scene
        suit=s.objects['V7 • Robe']
        suit['Hood']=True
        suit.update_tag()
        ctx.view_layer.update()
        dg=ctx.evaluated_depsgraph_get()
        ob=s.objects['V7 • Hood up']
        m=ob.evaluated_get(dg).data
        rear=min(v.co.x for v in m.vertices)
        neck=min(v.co.x for v in m.vertices if 1.68<v.co.z<1.73)
        print('Rear, nape, difference',rear,neck,neck-rear)
        self.assertGreater(rear,-.238,'point extends too far behind head')
        self.assertGreater(neck-rear,.022,'nape does not tuck in')
        self.assertLess(neck-rear,.096)
        self.assertGreater(sum(v.co.x<rear+.009 for v in m.vertices if 1.83<v.co.z<2.07),30)
        hood=BVHTree.FromObject(ob,dg)
        frames='Harry Spectacles' if 'Harry Spectacles' in s.objects else 'V4 • Round frames'
        for name in ('V4 • Harry',frames,'V4 • Locks 1','V4 • Locks 2','V4 • Locks 3'):
            self.assertFalse(hood.overlap(BVHTree.FromObject(s.objects[name],dg)),name)
        self.assertGreater(len(m.vertices),2000)
        self.assertFalse([im.name for im in bpy.data.images if im.source=='FILE' and not im.packed_file])
        self.assertFalse(bpy.data.libraries)
        self.assertTrue(all(p.area>1e-12 for p in ob.data.polygons))
        for name in ('Gryffindor','Slytherin','Hufflepuff','Ravenclaw'):
            self.assertEqual(len(bpy.data.objects[name+' • Hood up'].data.vertices),len(ob.data.vertices))
result=unittest.main(argv=[__file__],exit=False,verbosity=2)
if not result.result.wasSuccessful():raise RuntimeError('hood checks failed')
