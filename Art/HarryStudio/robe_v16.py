"""School pattern shared by the hero and the student fittings. Dimensions in metres."""
import bpy, sys
from pathlib import Path
from math import sin,cos,pi,exp
from mathutils import Vector

def smooth(t):
    t=max(0,min(1,t))
    return t*t*(3-2*t)

def move(m,v,d):
    if m.shape_keys:
        for key in m.shape_keys.key_blocks:key.data[v.index].co+=d
    v.co+=d

def tones(m):
    a=m.attributes.get('StudioTone') or m.attributes.new('StudioTone','FLOAT','POINT')
    for point in a.data:point.value=1
    return a.data

def bind(o,v,follow=.29,scale=1):
    # Let the centre bridge both thighs. Ease the lower lining onto each calf.
    x,y,z=v.co/scale
    # Avoid rotating the whole train around a single shin on a high step.
    leg=smooth((1.08-z)/.51)*(follow+(.68-follow)*smooth((x+.24)/.40))
    shin=smooth((.74-z)/.42)
    right=smooth(.5+y/.43)
    for i in [w.group for w in v.groups]:o.vertex_groups[i].remove([v.index])
    def weight(name,w):
        if w<1e-6:return
        key='bip01 '+name
        group=o.vertex_groups.get(key) or o.vertex_groups.new(name=key)
        group.add([v.index],w,'REPLACE')
    weight('Pelvis',1-leg)
    for side,w in [('L ',1-right),('R ',right)]:
        weight(side+'Thigh',leg*w*(1-shin))
        weight(side+'Calf',leg*w*shin)

def cut(o):
    m=o.data
    tone=tones(m)
    assert len(m.vertices)==1570
    # Centre projection, lateral step and pleat amplitude. Extra waist loops
    # interpolate the same continuous folds instead of forming horizontal lips.
    rows=[(27+55*j,.397,.032,.047) for j in range(4)]+[
        (247,.355,.030,.045),(302,.295,.028,.040),(357,.252,.025,.034),
        (412,.235,.022,.030),(467,.211,.021,.026),(522,.197,.020,.023),
        (577,.188,.021,.015),(622,.191,.024,.010),(657,.199,.025,.007)]
    for i,f in enumerate([.76,.43,.78,.40]):
        rows.append((1496+21*i,*(a+(b-a)*f for a,b in zip(rows[6+i][1:],rows[7+i][1:]))))
    for j,(c,depth,step,amp) in enumerate(rows):
        span=15 if j<11 else (8 if j<13 else 10)
        for k in range(-span,span+1):
            v=m.vertices[c+k]
            x,y,z=v.co
            h=.22 if j<4 else z
            fade=smooth((span-abs(k))/(5 if j<11 else 3))
            t=k+.74*sin(.42*k+2.25*h)+.38*cos(.67*k-2.7*h)+.32*h
            a=1.30*t+.54*sin(t*.78)
            fold=.74*cos(a)-.19*cos(2*a)+.31*sin(.75*t+.7)
            target=-depth*(1-.0045*k*k)-amp*fold
            d=Vector((target-x,(-step*k*(1-.00157*k*k)-y)*.72,0))*fade
            if j<4:d.z=fade*(.008*sin(.46*k)-.006*cos(.81*k)-.013)
            move(m,v,d)
            tone[v.index].value=1+fade*(.37*fold-.04+.07*cos(2.8*h+k*.36))
    for v in m.vertices:
        i=v.index
        x,y,z=v.co
        if i<385:bind(o,v)
        if 910<=i<1486:
            ring=(i-910)%288//32
            a=(i-910)%32*pi/16
            sign=1 if i>=1198 else -1
            drop=(1,.99,.97,.95,.66,.32,.12,0,0)[ring]
            low=(1-sin(a))*.5
            pinch=cos(3*a+.55*sign+.65*max(0,ring-3))
            crease=(.004,.004,.004,.004,.011,-.012,.009,-.004,0)[ring]
            dr=crease*(.57+pinch*.75)+drop*.008*cos(4*a+.4)
            d=Vector((dr*cos(a)-.012*drop*low,sign*(dr*sin(a)*.85-.017*drop*low),
                      dr*sin(a)*.52-drop*(.006+.046*low**2)))
            move(m,v,d)
            tone[i].value=.99+dr*16-.21*low+.08*sin(2*a+.43*ring)
        elif i<910:
            tone[i].value*=1+.076*sin(41*y+5*z)*cos(11*z+9*x)-.16*exp(-((z-1.46)/.135)**2)*smooth(-x*9)
    m.update()
    hood=next(child for child in o.children if child.name.endswith('Hood down'))
    m=hood.data
    tone=tones(m)
    for v in m.vertices:
        j,col=divmod(v.index,33)
        t=(col-16)/16
        f=1-t*t
        lip=min(1,j/5,(15-j)/5)
        pleat=sin(8*t+.38*min(5,j))+.44*cos(13*t)
        d=Vector((-.025*f-.012*lip*pleat*f,.029*smooth((6-j)/6),
                  -.019*f*lip+.013*t*lip+.008*pleat*lip))*min(1,(15-j)/4)
        # Round the lining back to the neck without scalloped intersections.
        if 11<=j<=14:
            d.x=(-.249,-.238,-.207,-.161)[j-11]+.105*t*t-v.co.x
        move(m,v,d)
        tone[v.index].value=(.56+.09*t*t if 10<=j<=13 else .97+.20*pleat*lip-.14*f*(j<5))
    m.update()
    for mat in {mat for mesh in (o.data,m) for mat in mesh.materials}:
        tree=mat.node_tree
        bs=next(n for n in tree.nodes if n.type=='BSDF_PRINCIPLED')
        for key,value in [('Roughness',.92),('Specular IOR Level',.115)]:
            for link in list(bs.inputs[key].links):tree.links.remove(link)
            bs.inputs[key].default_value=value
        base=bs.inputs['Base Color']
        if base.links and not any(getattr(n,'attribute_name','')=='StudioTone' for n in tree.nodes):
            att=tree.nodes.new('ShaderNodeAttribute')
            att.attribute_name='StudioTone'
            mix=tree.nodes.new('ShaderNodeMixRGB')
            mix.blend_type='MULTIPLY'
            mix.inputs[0].default_value=.8
            tree.links.new(base.links[0].from_socket,mix.inputs[1])
            tree.links.new(att.outputs['Fac'],mix.inputs[2])
            tree.links.new(mix.outputs[0],base)
    o['SchoolCut']=16

if __name__=='__main__':
    assert Path(bpy.data.filepath).stem=='Harry_HD_v15'
    for ob in bpy.data.objects:
        if ob.get('school_robe'):cut(ob)
    bpy.context.scene.name='05 • V16 | Harry'
    target=Path(__file__).with_name('Harry_HD_v16.blend')
    if target.exists() and '--replace' not in sys.argv:raise FileExistsError(target)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(target),compress=True,relative_remap=False)
