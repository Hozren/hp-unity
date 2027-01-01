"""Measure school costume detail after the same modifiers used for SC12."""
import bpy
import collections
from mathutils.bvhtree import BVHTree
from pathlib import Path

root = Path(__file__).resolve().parents[2]
bpy.ops.wm.open_mainfile(filepath=str(root / 'Art/Students/Students.blend'))
head = bpy.data.objects['skhermioneMesh']
hood = next(o for o in head.parent.children_recursive if o.get('part')=='hood up')
hood_points = [v.co for v in hood.data.vertices]
ears = [p for p in hood_points if 1.63<p.z<1.79]
print('Hood at ears and crown',min(p.x for p in ears),max(p.y for p in ears),max(p.z for p in hood_points))
assert max(p.z for p in hood_points)>2.02
assert min(p.x for p in ears)<-.30 and max(p.y for p in ears)>.25
assert all(abs(sum(g.weight for g in v.groups)-1)<.001 for v in hood.data.vertices)
parts = [o for o in head.parent.children_recursive if o.type == 'MESH' and o.get('part') != 'hood up']
for o in parts:
    for mod in o.modifiers:
        if mod.type in ('ARMATURE', 'SOLIDIFY', 'MASK') or (
                mod.type == 'SUBSURF' and o['part'] in ('hand', 'hood down')):
            mod.show_viewport = False
bpy.context.view_layer.update()
dg = bpy.context.evaluated_depsgraph_get()
counts = collections.Counter()
for o in parts:
    m = o.evaluated_get(dg).data
    m.calc_loop_triangles()
    counts[o['part']] += len(m.loop_triangles)
    assert all(v.groups for v in m.vertices), o.name
    if o['part']=='locks':
        neck=o.vertex_groups['bip01 Neck'].index
        mixed=[v for v in m.vertices if any(g.group==neck and 0<g.weight<=.361 for g in v.groups)]
        assert len(mixed)>20, 'Shoulder-length locks must share neck motion'
        assert all(v.co.z<1.721 for v in mixed)
    if o['part']=='collar':
        tips=[v.co.z for v in m.vertices if v.co.x>.04 and .027<abs(v.co.y)<.064]
        assert min(tips)<1.56 and max(tips)>1.58
    if o['part']=='robe':
        pelvis=o.vertex_groups['bip01 Pelvis'].index
        for v in o.data.vertices[910:1486]:
            assert all('Pelvis' not in o.vertex_groups[g.group].name and
                       'Thigh' not in o.vertex_groups[g.group].name for g in v.groups if g.weight>.5),v.index
        rear=[v for v in m.vertices if v.co.z<.48 and v.co.x<-.15]
        assert len(rear)>30
        assert all(any(g.group==pelvis and g.weight>.95 for g in v.groups) for v in rear)
    if o == head:
        for slot in set(f.material_index for f in m.polygons):
            points = [m.vertices[i].co for f in m.polygons if f.material_index == slot for i in f.vertices]
            print('Region', slot, [(round(min(p[i] for p in points),4),round(max(p[i] for p in points),4)) for i in range(3)])
            assert max(p.z for p in points) < 2.1
print('Evaluated triangles before sweater crop', counts)
assert 1500 <= counts['shoe'] <= 3000
assert 4000 <= counts['head'] <= 6500
assert 4500 <= counts['locks'] <= 7500
assert sum(counts.values())<47000

# Exercise the alternate editable hood. Sample the actual subdivided shell
# from the crown and front so a wide but misplaced rim cannot pass on size.
robe=hood.parent
robe['Hood']=True
robe.update_tag()
bpy.context.view_layer.update()
assert not hood.hide_viewport
m=hood.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
tree=BVHTree.FromPolygons([v.co for v in m.vertices],[p.vertices[:] for p in m.polygons])
for dy in (-.06,0,.06):
    hit=tree.ray_cast((-.04,dy,2.5),(0,0,-1))[0]
    assert hit and hit.z>2.005,(dy,hit)
    for z in (1.745,1.795,1.815):
        assert tree.ray_cast((.5,dy,z),(-1,0,0),.39)[0] is None,(dy,z)
for sign in (-1,1):
    for z in (1.68,1.74,1.80):
        hit=tree.ray_cast((-.095,sign*.6,z),(0,-sign,0))[0]
        print('Temple clearance',z,hit)
        assert hit and abs(hit.y)>.21
print('PASS school portrait')
