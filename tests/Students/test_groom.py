"""Bind space head profiles and checks for the layered school hairstyles."""
import bpy,sys
from pathlib import Path
root=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(root/'Art/Students'))
from roster import bone
bpy.ops.wm.open_mainfile(filepath=str(root/'Art/Students/Students.blend'))
count=0
for s in bpy.data.scenes:
    for o in s.objects:
        if o.get('part') not in ('head','story'):continue
        count+=1
        for g in o.vertex_groups:
            if not (g.name.endswith(' Head') or g.name=='HERMIONE MODEL02') or 'Cloak' in g.name:continue
            points=[v.co for v in o.data.vertices if any(w.group==g.index and w.weight>.5 for w in v.groups)]
            if points:print(o.name,g.name,*(tuple(round(f(v[i] for v in points),3) for i in range(3)) for f in (min,max)))
            if g.name=='HERMIONE MODEL02':
                for mat in set(f.material_index for f in o.data.polygons):
                    vs=[o.data.vertices[i].co for f in o.data.polygons if f.material_index==mat for i in f.vertices]
                    print(mat,*(tuple(round(f(v[i] for v in vs),3) for i in range(3)) for f in (min,max)))
        locks=[p for p in o.parent.children if p.get('part')=='locks']
        assert locks,o.name
        for p in locks:
            if o.name in ('skHarGinMesh','skLockHarryMesh','skGinnyLuciousMesh'):
                assert len(p.vertex_groups)==2,o.name
            assert p.data.uv_layers.active and len(p.data.polygons)>24
            assert all(abs(sum(g.weight for g in v.groups)-1)<.0002 for v in p.data.vertices)
            assert all(f.area>1e-13 for f in p.data.polygons)
            assert all(.25<t.value<1.6 for t in p.data.attributes['StudioTone'].data)
assert count==37,count
print('PASS',count)
