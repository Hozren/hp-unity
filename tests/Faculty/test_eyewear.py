"""Locate accessory panels on the original rigs and validate editable spectacles."""
import bpy,sys,unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'Art/Students'))
from roster import UNIFORM,SPECIAL,hp2_import,mesh
staff=['ProfMcGonagall','ProfDumbledore','dumbledore']
class Eyewear(unittest.TestCase):
    def test_editable(self):
        for path,count in [('Students/Students',8),('HarryStudio/Harry_HD_v16',1),('Faculty/Faculty',3)]:
            bpy.ops.wm.open_mainfile(filepath=str(ROOT/('Art/'+path+'.blend')))
            objects=[o for o in bpy.data.objects if o.get('piece')=='spectacles']
            self.assertEqual(len(objects),count,path)
            for o in objects:
                self.assertEqual(o.data.materials[1]['slot'],'lens')
                self.assertGreater(sum(p.material_index==1 for p in o.data.polygons),500)
                self.assertTrue(all(g.name in o.parent.data.bones for g in o.vertex_groups))
                self.assertTrue(all(abs(sum(g.weight for g in v.groups)-1)<.0001 for v in o.data.vertices))
                self.assertTrue(all(p.area>1e-12 for p in o.data.polygons))
                print('EYEWEAR',o.name,len(o.data.vertices))
        bpy.ops.wm.read_factory_settings(use_empty=True)
    def test_original(self):
        for key in [*staff,*UNIFORM,*SPECIAL]:
            o=hp2_import.import_mesh(bpy.context,mesh(key))
            self.assertGreater(len(o.data.polygons),0)
            def report(tag,vs):
                if not vs:return
                print('FIT',key,tag,len(vs),*(tuple(round(fn(v.co[j] for v in vs),4) for j in range(3)) for fn in (min,max)))
            for g in o.vertex_groups:
                if 'glass' in g.name.lower():report(g.name,[v for v in o.data.vertices if any(w.group==g.index and w.weight>.01 for w in v.groups)])
            for slot,m in enumerate(o.data.materials):
                faces=[p for p in o.data.polygons if p.material_index==slot]
                if len(faces)>48:continue
                report(m.name,[o.data.vertices[j] for p in faces for j in p.vertices])
                if key in staff and slot==3:
                    print('PANELS',key,[tuple(round(c,4) for c in v.co) for v in o.data.vertices if any(v.index in p.vertices for p in faces)])
r=unittest.main(argv=[__file__],exit=False,verbosity=2)
if not r.result.wasSuccessful():raise RuntimeError('eyewear')

