"""Derive V14 from the packed V13 scene. Retain V13 as a separate file."""
import bpy,sys
from pathlib import Path
here=Path(__file__).resolve().parent
sys.path.insert(0,str(here.parent))
from eyewear import spectacles
assert Path(bpy.data.filepath).stem=='Harry_HD_v13'
scene=bpy.context.scene
for name in ('Round frames','Lenses'):
    old=scene.objects['V4 • '+name]
    bpy.data.objects.remove(old,do_unlink=True)
obj=spectacles(scene.objects['V4 • Harry'],'Harry')
assert obj.parent.data.bones.get('glasses')
bpy.ops.wm.save_as_mainfile(filepath=str(here/'Harry_HD_v14.blend'),compress=True)
