"""Cut two slack arcs above the pelvis. The vertical pleats fan out below them."""
from math import cos,sin,exp
from mathutils import Vector
from pathlib import Path
import sys,bpy

def smooth(t):
    t=max(0,min(1,t))
    return t*t*(3-2*t)

def drape(o):
    m=o.data
    shade=m.attributes.new('ClothShade','FLOAT','POINT')
    for a in shade.data:a.value=1
    # Back centre, depth, fullness, pull at the side seams, central drop,
    # occlusion of the cross fold. All dimensions in metres.
    rows=[(27+55*j,.041,.021,0,0,0) for j in range(4)]
    rows.extend([(247,.040,.025,0,0,0),(302,.037,.031,.018,.002,0),
                 (357,.033,.034,.066,.034,-.05),
                 (412,.026,.059,.086,.049,.13),
                 (467,.022,.005,.089,.058,-.39),
                 (522,.020,.041,.072,.059,.13),
                 (577,.016,.004,.032,.070,-.32),
                 (622,.011,.025,.005,.062,.055),
                 (657,.006,.010,0,.032,-.065),(692,0,0,0,0,0)])
    for j,(center,depth,ease,pull,drop,occlusion) in enumerate(rows):
        span=17 if j<11 else 9
        for k in range(-span,span+1):
            i=center+k
            p=m.vertices[i].co.copy()
            x,y,z=p
            fall=smooth((span-abs(k))/(6 if j<11 else 3))
            hip=smooth((z-.65)/.43)
            # Independent pleats lean in opposite directions as the cloth opens.
            t=k+.56*sin(2.9*z+k*.36)+.33*sin(k*.7-1.6*z)
            phase=1.43*t+.44*sin(.73*t)-.26
            ridge=.69*cos(phase)-.17*cos(2*phase)+.30*sin(.87*t+1.88*z)
            flank=smooth((abs(k)-2)/5)
            ridge*=1-hip*(1-flank)*.91
            if j>=6:
                ridge+=.52*flank*sin(1.86*k+.57*j)
            spread=min(1,abs(k+.52*sin(z*4)) / 10)**1.75
            # The waist sags between the side seams. Slant the upper and lower
            # folds differently so their creases do not run parallel.
            h=(pull+drop)*spread-drop+.012*sin(.39*k+.82*j)*hip
            if j<5:h=(.009*sin(.68*k+.65)-.004*ridge)*(1 if j<4 else .35)
            if j in (2,3):h+=.00165
            dr=fall*(ease*(1-.39*hip*flank)+depth*ridge)
            radial=Vector((x+.012,y*.77,0)).normalized()
            offset=radial*dr
            offset.z=h*fall
            for key in m.shape_keys.key_blocks:key.data[i].co+=offset
            m.vertices[i].co=p+offset
            # Leave ridges predominantly lit by the scene. Darken the returns.
            shade.data[i].value=1+fall*(occlusion*(1-.38*flank)+min(1,depth/.025)*(.28*ridge-.045))
    # Add support loops to hold the rounded lip and the undercut as the robe
    # bends. Split only the rear panel, leaving edge widths and weights intact.
    import bmesh
    bm=bmesh.new()
    bm.from_mesh(m)
    verts=list(bm.verts)
    tone=bm.verts.layers.float['ClothShade']
    for row,fraction,depth,shade in [(6,.76,.016,.08),(7,.43,-.021,-.33),
                                     (8,.78,.017,.08),(9,.40,-.016,-.30)]:
        last=None
        for k in range(-10,11):
            a=verts[rows[row][0]+k]
            b=verts[rows[row+1][0]+k]
            edge=bm.edges.get((a,b))
            _,v=bmesh.utils.edge_split(edge,a,fraction)
            fall=smooth((10-abs(k))/5)
            dx=depth*fall*(1+.15*sin(.55*k+row))
            v.co.x-=dx
            for key in bm.verts.layers.shape.values():
                pos=a[key].lerp(b[key],fraction)
                pos.x-=dx
                v[key]=pos
            v[tone]=max(.38,1+fall*shade)
            if last is not None:
                face=next(f for f in last.link_faces if v in f.verts)
                bmesh.utils.face_split(face,last,v)
            last=v
    bm.normal_update()
    bm.to_mesh(m)
    bm.free()
    m.update()

assert Path(bpy.data.filepath).name=='Harry_HD_v10.blend'
for o in bpy.data.objects:
    if o.get('school_robe'):drape(o)
for s in bpy.data.scenes:
    if s.name.startswith(('05 •','06 •')):s.name=s.name.replace('V10','V12')
o=bpy.data.objects['V7 • Robe']
o['Hood']=False
o.update_tag()
bpy.context.view_layer.update()
target=Path(__file__).with_name('Harry_HD_v12.blend')
if target.exists() and '--replace' not in sys.argv:raise FileExistsError(target)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(target),compress=True,relative_remap=False)
