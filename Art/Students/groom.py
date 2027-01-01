"""Surface-following tufts. Use the underlying package UVs for MultiSkins."""
import bpy
from math import sin,cos,pi,exp
from random import Random
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform

def heads(o):
    for g in o.vertex_groups:
        if not g.name.endswith(' Head') or 'Cloak' in g.name:continue
        coords=[v.co for v in o.data.vertices if any(w.group==g.index and w.weight>.5 for w in v.groups)]
        if not coords:continue
        base=o.parent.data.bones[g.name].head_local
        top=max(p.z for p in coords)
        yield g.name,Vector((base.x,base.y,top-.174)),top
    if 'HERMIONE MODEL02' in o.vertex_groups:
        yield 'HERMIONE MODEL02',Vector((0,-1.246,1.132)),1.31

def groom(o,key):
    ctx=bpy.context
    ctx.view_layer.update()
    m=o.evaluated_get(ctx.evaluated_depsgraph_get()).data
    m.calc_loop_triangles()
    tris=list(m.loop_triangles)
    tree=BVHTree.FromPolygons([v.co for v in m.vertices],[t.vertices[:] for t in tris],all_triangles=True)
    uv=m.uv_layers.active.data
    rng=Random(key.replace('Sepia',''))
    pts=[];faces=[];tones=[];data=[];bindings=[]
    for group,center,top in heads(o):
        style=key.lower()
        if group=='Bip02 Head':style={'HarGin':'ginny','LockHarry':'lockhart','GinnyLucious':'lucius'}[key]
        if key=='HarGin' and group!='Bip02 Head':style='harry'
        wave='hermione' in style
        lying=group=='HERMIONE MODEL02'
        bob='ginny' in style or 'female' in style or 'myrtle' in style
        cap=style in ('percy','slytherinprefect')
        short=style in ('crabbe','goyle','harryasgoyle','harryisgoyle','beater','quidplayerm')
        swept=style.startswith(('draco','tomriddle','lucius','lockhart'))
        width=.005 if short else .012 if wave else .008 if swept else .011
        count=16 if cap else 50 if wave else 38
        if key=='hermione':
            count=92
            width=.009
        for k in range(count):
            sign=1 if k%2 else -1
            u=(k//2+rng.uniform(.15,.92))/(count//2)
            angle=(1.22 if not bob and not wave else 1.12)
            a0=angle+(pi-angle)*u
            start=rng.uniform(.12,.55)
            if cap:start=1.43+rng.uniform(-.04,.09)
            if 'female' in style:start=.9
            if lying:start=.4
            end=(2.28 if short else 2.48)+rng.uniform(-.21,.16)
            if cap:end=2.22
            if u<.28 and not wave and not bob:end-=.52
            phase=rng.random()*2*pi
            amp=.163 if wave else .049 if bob else .017 if short else .075
            guide=[]
            length=rng.uniform(.09,.195) if wave else rng.uniform(.02,.07) if bob else 0
            for j in range(17):
                t=j/16
                a=sign*(a0+amp*sin(phase+t*(12 if wave else 6))*sin(pi*t))
                theta=start+(end-start)*t
                # The combed temples run from brow to crown, across the ear.
                # Follow their painted grain instead of drawing vertical ribs.
                if swept and u<.51:
                    a=sign*(.8+1.98*t+.036*sin(phase+6*t))
                    theta=.56+1.65*u+.12*sin(t*pi)+.39*t*t
                if style in ('ron','fredweasley','georgeweasley','georgewquid','oliverwood') and u<.41:
                    a=sign*(.25+1.3*t+.12*sin(phase+4*t))
                    theta=.34+u*.78+t*(.92+.28*sin(phase))
                if wave and not lying and u<.18:
                    a=sign*(1.02+.9*u+.085*sin(phase+t*10))
                    theta=.4+1.51*t
                d=Vector((cos(a)*sin(theta),sin(a)*sin(theta),cos(theta)))
                if lying:d=Vector((d.y,-d.z,d.x))
                c=center.copy()
                if not lying:c.z-=length*t*t
                fringe=key=='hermione' and k>=82
                if fringe:
                    # Project wisps onto the bangs and stop at the skin atlas.
                    d=Vector((1,0,0))
                    c=Vector((0,(k-86.5)*.018+.008*sin(phase+t*4),1.945-.112*t))
                p,n,idx,_=tree.ray_cast(c+.43*d,-d,.4)
                if p is None or (p-c).length>.38:continue
                if guide and (p-guide[-1][0]).length>.059:break
                tri=tris[idx]
                if fringe and tri.material_index!=2:break
                co=[m.vertices[i].co for i in tri.vertices]
                if sum(sum(w.weight for w in m.vertices[i].groups if o.vertex_groups[w.group].name==group) for i in tri.vertices)<.6:continue
                coords=[Vector((*uv[i].uv,0)) for i in tri.loops]
                tex=barycentric_transform(p,*co,*coords)
                if n.dot(d)<0:n.negate()
                guide.append((p,n.lerp(d,.45).normalized(),tri.material_index,tex,co,coords))
            if len(guide)<5:continue
            if key=='hermione':
                # Four quads per guide interval. Reserve room for the fringe
                # even when the head fit changes the number of ray hits.
                budget=3700 if fringe else 3100
                if len(faces)+4*(len(guide)-1)>budget:continue
            w=width*rng.uniform(.59,1.22)
            if fringe:w*=.65
            value=rng.uniform(.91,1.10)
            prev=None
            path=[row[0] for row in guide]
            for _ in range(2):
                path=[path[0]]+[(a+2*b+c)*.25 for a,b,c in zip(path,path[1:],path[2:])]+[path[-1]]
            for i,(p,n,slot,tex,co,coords) in enumerate(guide):
                t=i/(len(guide)-1)
                tangent=path[min(i+1,len(guide)-1)]-path[max(0,i-1)]
                side=tangent.cross(n).normalized()
                if prev is not None and side.dot(prev)<0:side.negate()
                prev=side
                taper=.035+.965*sin(t*pi)**.57*(1-.25*t)
                du=barycentric_transform(p+side*w*taper,*co,*coords)-tex
                if du.length>.016:du=du.normalized()*.016
                for j,light in enumerate((.87,1.015,.975,1.06,.87)):
                    x=j*.5-1
                    lift=taper*(.51-.58*x*x)-.06
                    if wave:lift+=.52*t*t
                    elif not short:lift+=.47*t*t
                    if key=='hermione':
                        lift+=.21*taper+.16*t*t
                        light*=1+.09*sin(phase+4*t+1.8*x)
                        if fringe:lift+=.55*t
                    pts.append(p.lerp(path[i],.8)+w*(side*x*taper+n*lift))
                    if fringe:pts[-1].z-=(.008+.004*sin(phase))*t**4
                    tones.append(light*value*(.92+.08*sin(t*pi)))
                    bindings.append(group)
                    if i and j:
                        v=len(pts)-1
                        faces.append((v-6,v-5,v,v-1))
                        oldslot,old=guide[i-1][2:4]
                        if oldslot!=slot or (old-tex).length>.054:
                            data.append((slot,tex,tex,du,du))
                        else:data.append((slot,old,tex,prevdu,du))
                prevdu=du
    assert faces,key
    mesh=bpy.data.meshes.new(key+' • Locks')
    mesh.from_pydata(pts,[],faces)
    mesh.update()
    for mat in o.data.materials:mesh.materials.append(mat)
    layer=mesh.uv_layers.new(name='Scalp')
    for f,(idx,a,b,da,db) in zip(mesh.polygons,data):
        f.material_index=idx;f.use_smooth=True
        for j,l in enumerate(f.loop_indices):
            x=(mesh.loops[l].vertex_index%5)*.5-1
            layer.data[l].uv=(a+da*x if j<2 else b+db*x).xy
    mesh.attributes.new('StudioTone','FLOAT','POINT').data.foreach_set('value',tones)
    obj=bpy.data.objects.new(mesh.name,mesh)
    obj.parent=o.parent
    ctx.scene.collection.objects.link(obj)
    obj['part']='locks'
    for group in sorted(set(bindings)):
        obj.vertex_groups.new(name=group).add([i for i,b in enumerate(bindings) if b==group],1,'REPLACE')
    obj.modifiers.new('Head','ARMATURE').object=o.parent
    return obj

def finish(o):
    kind=o['part']
    if kind not in ('knit','hand','trousers','head','story','crest'):return
    m=o.data
    if kind=='crest':
        origin=sum((v.co for v in m.vertices),Vector())/len(m.vertices)
        for v in m.vertices:v.co=origin+(v.co-origin)*1.28+Vector((.003,0,0))
        return
    tone=m.attributes.new('StudioTone','FLOAT','POINT').data
    cloth=m.attributes.get('ClothShade')
    profiles=list(heads(o)) if kind in ('head','story') else []
    for v in m.vertices:
        x,y,z=v.co
        value=cloth.data[v.index].value if cloth else 1
        if kind=='knit':
            value=.98+.065*cos(85*y)+.03*sin(58*z+abs(y)*22)
        if kind=='hand':value=.95+.065*sin(44*z+12*y)
        if kind=='trousers':value=.93+.09*sin(50*z+8*y)*exp(-((z-.57)/.17)**2)
        for name,c,_ in profiles:
            a,b,h=v.co-c
            if abs(b)>.26 or abs(h)>.23:continue
            if a>.055 and abs(b)<.115:
                value*=1-.11*exp(-((h+.04)/.027)**2)-.10*exp(-((h+.13)/.023)**2)
            else:value*=.96+.075*sin(46*b+18*h)*cos(28*a-9*h)
        tone[v.index].value=max(.35,min(1.45,value))
    m.update()
