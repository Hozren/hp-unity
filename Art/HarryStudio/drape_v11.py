"""Shape a flared back and alternating pressed folds on the V10 control cage."""
from math import cos,sin,exp
from mathutils import Vector
from pathlib import Path
import sys,bpy

def drape(o):
    m=o.data
    attr=m.attributes.new('ClothShade','FLOAT','POINT')
    for a in attr.data:a.value=1
    # Centre-back index, fold depth, fullness and lateral drift for each row.
    rows=[(27+55*j,.044,.032,.22) for j in range(4)]
    rows.extend([(247,.042,.034,.03),(302,.037,.032,-.26),(357,.030,.026,-.15),
                 (412,.024,.020,.14),(467,.020,.015,.38),(522,.017,.012,.55),
                 (577,.016,.012,.77),(622,.013,.010,1.04),(657,.008,.006,1.25),
                 (692,.003,.003,1.44)])
    for j,(center,depth,ease,drift) in enumerate(rows):
        span=17 if j<11 else 9
        for k in range(-span,span+1):
            i=center+k
            p=m.vertices[i].co.copy()
            x,y,z=p
            fall=min(1,(span-abs(k))/(6 if j<11 else 3))
            fall=fall*fall*(3-2*fall)
            # Each fold has a broad ridge and a tighter trough. Let the side folds
            # separate over the shoulder blades and stagger the folds below the belt.
            t=k-drift*(.45*sin(.37*k)+.68*sin(.17*k)+.19)
            phase=1.43*t+.29*sin(.81*t)+.26
            ridge=.76*cos(phase)-.19*cos(2*phase)+.21*sin(.91*t+.63*z)
            ridge*=.89+.11*sin(.57*k+z*1.8)
            delta=fall*(ease+depth*ridge)
            radial=Vector((x+.012,y*.77,0)).normalized()
            offset=radial*delta
            if j<5:offset.z=fall*(.010*sin(.78*k+.65)-.007*ridge)*(1 if j<4 else .35)
            if j in (2,3):offset.z+=fall*.00155
            for key in m.shape_keys.key_blocks:key.data[i].co+=offset
            m.vertices[i].co=p+offset
            attr.data[i].value=1+fall*min(1,depth/.024)*(.47*ridge-.07)
    m.update()

assert Path(bpy.data.filepath).name=='Harry_HD_v10.blend'
for o in bpy.data.objects:
    if o.get('school_robe'):drape(o)
for s in bpy.data.scenes:
    if s.name.startswith(('05 •','06 •')):s.name=s.name.replace('V10','V11')
o=bpy.data.objects['V7 • Robe']
o['Hood']=False
o.update_tag()
bpy.context.view_layer.update()
target=Path(__file__).with_name('Harry_HD_v11.blend')
if target.exists() and '--replace' not in sys.argv:raise FileExistsError(target)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(target),compress=True,relative_remap=False)
