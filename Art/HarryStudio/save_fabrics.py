import bpy
from pathlib import Path
c=bpy.context
target=Path(__file__).parent/'Harry_HD_v4.blend'
assert not target.exists()
c.window.scene=bpy.data.scenes['03 • V3 — Robe']
robe=c.scene.objects['V3 • Robe']
patch=c.scene.objects['V4 • Gryffindor']
bpy.ops.object.select_all(action='DESELECT')
for ob in [robe,patch]:ob.select_set(True)
c.view_layer.objects.active=robe
assert 'FINISHED' in bpy.ops.object.join()
for ob in list(c.scene.objects):
    if ob.name.startswith('V3 •'):ob.name=ob.name.replace('V3 •','V4 •')
c.scene.name='03 • V4 — Robe'
bpy.data.scenes['04 • V3 — Sweater'].name='04 • V4 — Sweater'
c.view_layer.update()
bpy.ops.wm.save_as_mainfile(filepath=str(target),compress=True)
