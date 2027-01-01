import bpy, sys, unittest
from pathlib import Path
from mathutils.bvhtree import BVHTree
root=Path(__file__).parent
sys.path.insert(0,str(root))
sys.path.insert(0,str(root.parents[1]/'tools/BlenderHP2'))
import hp2_import
import hp2_school_robes as school
if not hasattr(bpy.types,'HP2_PT_wardrobe'):school.register()

class UniformTest(unittest.TestCase):
    def test_controls(self):
        ctx=bpy.context
        ctx.window.scene=next(s for s in bpy.data.scenes if s.name.startswith('05 • '))
        s=ctx.scene
        ctrl=s.objects['V7 • Robe'];ctx.view_layer.objects.active=ctrl
        gallery=next(s for s in bpy.data.scenes if s.name.startswith('06 • '))
        self.assertEqual(len([o for o in gallery.objects if o.get('school_robe')]),4)
        for i in range(1,5):
            self.assertEqual(bpy.ops.hp2.house(choice=i),{'FINISHED'})
            self.assertEqual(ctrl['House'],i)
            for mat in [ctrl.data.materials[1],s.objects['V7 • Crest'].data.materials[0]]:
                tree=mat.node_tree
                self.assertTrue(tree.animation_data.drivers)
                for d in tree.animation_data.drivers:
                    self.assertTrue(d.driver.is_valid)
                    expected=int(d.driver.expression.split('==')[1].split()[0])
                    self.assertEqual(tree.path_resolve(d.data_path),int(expected==i))
                for n in tree.nodes:
                    if n.type=='TEX_IMAGE':self.assertTrue(n.image.packed_file)
            for _ in range(2):
                prev=ctrl['Hood']
                self.assertEqual(bpy.ops.hp2.hood(),{'FINISHED'})
                self.assertNotEqual(prev,ctrl['Hood'])
                for name in ['up','down']:
                    ob=s.objects['V7 • Hood '+name]
                    self.assertEqual(ob.hide_render,ob.hide_viewport)
                    self.assertEqual(ob.visible_get(),ctrl['Hood']==(name=='up'))
                    if ob.visible_get():
                        dg=ctx.evaluated_depsgraph_get()
                        t=BVHTree.FromObject(ob,dg)
                        frames='Harry Spectacles' if 'Harry Spectacles' in s.objects else 'V4 • Round frames'
                        for other in ['V4 • Harry',frames,'V4 • Locks 1','V4 • Locks 2','V4 • Locks 3']:
                            self.assertFalse(t.overlap(BVHTree.FromObject(s.objects[other],dg)),other)
                print('PASS',school.HOUSES[i-1],ctrl['Hood'])
        ctrl['Hem']=.1;school.refresh(ctrl)
        self.assertAlmostEqual(ctrl.data.shape_keys.key_blocks[1].value,.1)
        ctrl['Hem']=0.;school.refresh(ctrl)
        for ob in [ctrl,*ctrl.children]:
            for v in ob.data.vertices:
                self.assertAlmostEqual(sum(g.weight for g in v.groups),1,places=4)
                for g in v.groups:self.assertIn(ob.vertex_groups[g.group].name,ctrl.parent.data.bones)

    def test_fitting(self):
        src=bpy.data.objects['V7 • Robe']
        for name in ['skronMesh','skhermioneMesh','skhp2_genmale1Mesh','skhp2_genmale2Mesh','skhp2_genfemale1Mesh','skhp2_genfemale2Mesh']:
            with self.subTest(mesh=name):
                s=bpy.data.scenes.new(name)
                bpy.context.window.scene=s
                rig=hp2_import.import_mesh(bpy.context,name).parent
                ctrl=school.fit(s,rig,src)
                self.assertEqual(len(ctrl.children),3)
                ctrl['House']=3;ctrl['Hood']=True;school.refresh(ctrl)
                for ob in [ctrl,*ctrl.children]:
                    self.assertEqual(ob.modifiers[0].object,rig)
                    for v in ob.data.vertices:
                        self.assertAlmostEqual(sum(g.weight for g in v.groups),1,places=4)
                        for g in v.groups:self.assertIn(ob.vertex_groups[g.group].name,rig.data.bones)
                self.assertEqual(ctrl.data.materials[1].node_tree.animation_data.drivers[0].driver.variables[0].targets[0].id,ctrl)
                print('PASS fitting',name)
r=unittest.main(argv=[__file__],exit=False,verbosity=2)
if not r.result.wasSuccessful():raise RuntimeError("Verification failed")
