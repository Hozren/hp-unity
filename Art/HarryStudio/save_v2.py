import bpy
from pathlib import Path
from mathutils import Vector
file=Path(__file__).parent/'Harry_HD_v2.blend'
assert not file.exists()
s=bpy.data.scenes['01 • Harry HD']
pair=bpy.data.scenes['02 • Before & After']
for ob in list(pair.objects):
    if ob.name.startswith('A • '):bpy.data.objects.remove(ob,do_unlink=True)
    elif ob.name.startswith('B • '):
        ob.name=ob.name.replace('B • ','V1 • ')
        ob.location.y=-.71
for ob in list(s.objects):
    if ob.name in ('HD • Fingers','HD • Boot welts','HD • Boot laces'):
        bpy.data.objects.remove(ob,do_unlink=True)
    elif ob.type=='MESH' and ob.name.startswith('HD • '):
        copy=bpy.data.objects.new('V2 • '+ob.name,ob.data.copy())
        pair.collection.objects.link(copy)
        copy.location.y=.71
        copy.hide_select=True
        for mod in ob.modifiers:
            if mod.type=='SUBSURF':
                sub=copy.modifiers.new('Form','SUBSURF')
                sub.levels=2;sub.render_levels=2
pair.name='02 • V1 vs V2'
for a in bpy.context.screen.areas:
    if a.type=='VIEW_3D':
        r=a.spaces.active.region_3d
        r.view_location=(.025,.10,.12)
        r.view_rotation=Vector((-.7,-1,-.54)).to_track_quat('-Z','Y')
        r.view_distance=.70
bpy.context.view_layer.update()
bpy.ops.wm.save_as_mainfile(filepath=str(file),compress=True)
