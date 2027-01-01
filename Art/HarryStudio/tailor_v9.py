"""Join the sleeve caps to the bodice and tailor the raised hood on the V8 master."""
import bpy,bmesh,sys
from mathutils import Vector
from pathlib import Path

def join(ob,knit):
    mesh=ob.data
    bm=bmesh.new()
    bm.from_mesh(mesh)
    vs=list(bm.verts)
    uv=bm.loops.layers.uv.active
    # Cut rectangular armholes of the same perimeter as the sleeve rings.
    stride,start,step,lo,hi=(48,864,24,7,11) if knit else (55,990,32,10,15)
    layer=bm.verts.layers.shape
    for side in (-1,1):
        left,right=((32,40) if side<0 else (8,16)) if knit else ((35,46) if side<0 else (8,19))
        border=[lo*stride+i for i in range(left,right)]+[j*stride+right for j in range(lo,hi)]
        border+=[hi*stride+i for i in range(right,left,-1)]+[j*stride+left for j in range(hi,lo,-1)]
        a=[vs[i] for i in border]
        offset=start+(11*step if side>0 else 0)
        cut=3 if knit else 6
        b=vs[offset+cut*step:offset+(cut+1)*step]
        remove=[vs[j*stride+i] for j in range(lo+1,hi) for i in range(left+1,right)]
        remove+=vs[offset:offset+cut*step] if knit else vs[offset+(cut+1)*step:offset+11*step]
        bmesh.ops.delete(bm,geom=remove,context='VERTS')
        b=min(([b[(i*s+k)%step] for i in range(step)] for s in (-1,1) for k in range(step)),
              key=lambda ring:sum((x.co-y.co).length_squared for x,y in zip(a,ring)))
        panels=[]
        rings=[a]
        new=[]
        for t in (1/3,2/3):
            ring=[]
            for x,y in zip(a,b):
                v=bm.verts.new(x.co.lerp(y.co,t))
                v.copy_from_vert_interp((x,y),t)
                ring.append(v)
                new.append(v)
            rings.append(ring)
        rings.append(b)
        for r in range(3):
            for i in range(step):
                j=(i+1)%step
                f=bm.faces.new([rings[r][i],rings[r][j],rings[r+1][j],rings[r+1][i]])
                f.smooth=True
                f.material_index=0
                panels.append(f)
                for l,coord in zip(f.loops,[(i,r),(i+1,r),(i+1,r+1),(i,r+1)]):
                    l[uv].uv=(coord[0]/step*(.2 if knit else .57),(.8 if knit else 1.446)+.13*(1-coord[1]/3))
        for v in new:
            v.co.y+=side*.022
            v.co.z+=.029
        smooth=list(set(a+b+new))
        for _ in range(6):
            moves=[]
            for v in smooth:
                ns=[e.other_vert(v).co for e in v.link_edges]
                moves.append(v.co.lerp(sum(ns,Vector())/len(ns),.42))
            for v,p in zip(smooth,moves):v.co=p
        for v in smooth:
            for k in layer.values():v[k]=v.co
        if knit:
            weave=bm.loops.layers.uv['Weave']
            bm.normal_update()
            for f in panels:
                axis=max(range(3),key=lambda i:abs(f.normal[i]))
                for l in f.loops:
                    x,y,z=l.vert.co
                    l[weave].uv=[(y*.79,z*.77),(x*.79,z*.77),(y*.79,x*.77)][axis]
    bm.normal_update()
    if any(len(e.link_faces)==2 and not e.is_contiguous for e in bm.edges):
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    if knit:
        m=ob.modifiers.new('Rounded knit','SUBSURF')
        m.levels=2
    else:
        next(m for m in ob.modifiers if m.type=='SUBSURF').levels=2
    for v in mesh.vertices:
        total=sum(g.weight for g in v.groups)
        for g in v.groups:g.weight/=total

def fit(ob):
    for v in ob.data.vertices:
        p=v.co
        z=p.z
        t=min(1,max(0,(z-1.64)/.18))
        p.y*=.96-.075*t
        p.x*=1-.071*t
        p.z-=max(0,z-1.77)*.048
        from math import exp
        p.y+=(-1 if p.y<0 else 1)*min(1,abs(p.y)/.08)*(
            .021*exp(-((p.x+.053)/.067)**2-((z-2.005)/.105)**2)
            +.016*exp(-((z-2.067)/.048)**2))
        # Carry bottom of back panel down into the neckline.
        neck=max(0,min(1,(1.695-z)/.085))*max(0,min(1,(.1-p.x)/.17))
        p.z-=.059*neck
        p.x-=.014*neck
        p.y*=1+.09*neck

assert Path(bpy.data.filepath).name=='Harry_HD_v8.blend'
for ob in bpy.data.objects:
    if ob.get('school_robe') or ob.name=='V4 • Sweater':join(ob,ob.name=='V4 • Sweater')
    if ob.get('uniform_part') and ob.name.endswith(' • Hood up'):fit(ob)
for scene in bpy.data.scenes:
    if scene.name.startswith(('05 •','06 •')):scene.name=scene.name.replace('V8','V9')
    if scene.name.startswith('04 •'):scene.name='04 • V9 — Sweater'
bpy.context.view_layer.update()
target=Path(__file__).with_name('Harry_HD_v9.blend')
if target.exists() and '--replace' not in sys.argv:raise FileExistsError(target)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(target),compress=True,relative_remap=False)
