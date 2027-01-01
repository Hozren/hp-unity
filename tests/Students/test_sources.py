import sys,bpy,unittest
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[2]/'Art/Students'))
from roster import *

class Sources(unittest.TestCase):
    def test_gallery(self):
        bpy.ops.wm.open_mainfile(filepath=str(ROOT/'Art/Students/Students.blend'))
        for title,count in [('Uniforms',len(UNIFORM)),('Story and sport',len(SPECIAL))]:
            scene=bpy.data.scenes['School • '+title]
            rigs=[o for o in scene.objects if o.type=='ARMATURE']
            self.assertEqual(len(rigs),count)
            if title=='Uniforms':
                robes=[o for o in scene.objects if o.get('part')=='robe']
                self.assertEqual(len(robes),count)
                for o in robes:
                    self.assertEqual(o.get('SchoolCut'),16)
                    self.assertIsNotNone(o.data.attributes.get('StudioTone'))
                    # Rows inserted between the waist rings must stay on the back.
                    for j,center in enumerate((357,412,467,522)):
                        v=o.data.vertices[1496+21*j].co
                        a,b=[o.data.vertices[i].co for i in (center,center+55)]
                        self.assertLess(abs(v.y-(a.y+b.y)/2),.01)
                        self.assertLess(abs(v.x-(a.x+b.x)/2),.025)
                    self.assertFalse(o['Hood'])
                    self.assertIn(o['House'],range(1,5))
                    self.assertIsNotNone(o.data.attributes.get('ClothShade'))
                    self.assertEqual({p.get('part') for p in o.children},{'hood down','hood up','crest'})

    def test_pattern(self):
        import skirt_fit
        bpy.ops.wm.open_mainfile(filepath=str(ROOT/'Art/Students/Students.blend'))
        self.assertIn('skirt_fit.py',bpy.data.texts)
        self.assertEqual(bpy.data.texts['skirt_fit.py'].as_string().strip(),Path(skirt_fit.__file__).read_text(encoding='utf8').strip())
        skirt_fit.register()
        self.assertTrue(hasattr(bpy.types,'HP2_PT_skirt'))
        scene=bpy.data.scenes['School • Uniforms']
        controls=[o for o in scene.objects if 'Pleats' in o]
        self.assertEqual(len(controls),4)
        for robe in controls:
            skirt=next(o for o in robe.parent.children if o.get('part')=='skirt')
            def bottom():return min(v.co.z for v in skirt.data.vertices)
            z=bottom()
            self.assertLess(abs(z-bone(skirt,'L Calf').head_local.z),.08)
            self.assertFalse(any(o.get('part')=='trousers' for o in robe.parent.children))
            self.assertEqual(set(skirt_fit.PARAMS).intersection(robe.keys()),set(skirt_fit.PARAMS))
            bpy.context.view_layer.objects.active=skirt
            self.assertEqual(skirt_fit.selected(bpy.context),robe)
            robe['Pleats']=20
            robe['Length']+=.025
            self.assertEqual(bpy.ops.hp2.refit_skirt(),{'FINISHED'})
            self.assertLess(bottom(),z-.02)
            self.assertEqual(len(skirt.data.vertices),20*6*11)
            self.assertTrue(all(v.groups for v in skirt.data.vertices))
            a=bottom()
            skirt_fit.rebuild(robe)
            self.assertAlmostEqual(a,bottom())

    def test_bindings(self):
        available=set(hp2_import.read())
        for key in ['harry',*UNIFORM,*SPECIAL]:
            with self.subTest(key=key):
                self.assertIn(mesh(key),available)
                o=hp2_import.import_mesh(bpy.context,mesh(key))
                self.assertGreater(len(o.data.polygons),10)
                def joint(name):
                    b=bone(o,name)
                    return tuple(round(t,2) for t in b.head_local) if b else '-'
                print('RIG',key,len(o.data.vertices),len(o.parent.data.bones),joint('neck'),joint('L Hand'),joint('L Foot'),tuple(round(t,2) for t in o.dimensions))
                print('SLOTS',key,[m.name for m in o.data.materials])
                if key in ('Ginny','hermione','hp2_genfemale1','hp2_genfemale2'):
                    for n in ('Pelvis','L Thigh','L Calf','L Foot','L Toe0'):
                        print('FIT',key,n,joint(n))
                        self.assertIsNotNone(bone(o,n))
                if key in UNIFORM:
                    for n in ('Neck','Head','Pelvis','L Hand','R Hand','L Foot','R Foot'):
                        self.assertIsNotNone(bone(o,n),n)
r=unittest.main(argv=[__file__],exit=False,verbosity=2)
if not r.result.wasSuccessful():raise RuntimeError("Binding failures")
