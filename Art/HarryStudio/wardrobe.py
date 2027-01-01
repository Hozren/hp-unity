import bpy, bmesh, math
from mathutils import Vector as V
from math import pi, cos, sin
from collections import defaultdict
C=bpy.context
base=bpy.data.scenes['01 • Harry HD']
src=base.objects['HD • Harry']
m=src.data
C.window.scene=base
for sc in list(bpy.data.scenes):
    if sc.get('wardrobe'):bpy.data.scenes.remove(sc)
for ob in list(bpy.data.objects):
    if ob.get('wardrobe') and not ob.users_collection:bpy.data.objects.remove(ob,do_unlink=True)

def scene(name):
    sc=bpy.data.scenes.new(name);sc['wardrobe']=True
    sc.world=base.world
    sc.render.resolution_x=1080;sc.render.resolution_y=1440
    sc.camera=base.camera
    for ob in base.objects:
        if ob.type in ('LIGHT','CAMERA'):sc.collection.objects.link(ob)
    return sc
full=scene('03 • V3 — Robe')
plain=scene('04 • V3 — Sweater')
def link(ob,robe=False):
    ob['wardrobe']=True
    full.collection.objects.link(ob)
    if not robe:plain.collection.objects.link(ob)
    return ob
rig=link(src.parent.copy());rig.name='V3 • Skeleton';rig.data=src.parent.data.copy()
for ob in base.objects:
    if ob.type=='MESH' and ob.parent==src.parent and ob!=src and not ob.hide_render:
        cp=link(ob.copy());cp.name=ob.name.replace('HD •','V3 •');cp.parent=rig
        cp.modifiers[0].object=rig
def part(name,data,robe=False):
    ob=link(src.copy(),robe);ob.data=data;ob.name=name;ob.parent=rig
    if 'base_clothes' in ob:del ob['base_clothes']
    ob.modifiers[0].object=rig
    return ob
def layer(p):
    x,y,z=p.center
    if p.material_index==4 and abs(y)<.26 and z<1.12:return 5
    if p.material_index==8 and z<.18:return 5
    return p.material_index

body=part('V3 • Harry',m.copy())
bm=bmesh.new();bm.from_mesh(body.data)
bmesh.ops.delete(bm,geom=[f for f in bm.faces if layer(m.polygons[f.index]) not in (0,2,5)],context='FACES')
# Extend the open back waistband into the sweater.
rim=[e for e in bm.edges if e.is_boundary and .89<e.verts[0].co.z<1.12]
uv=bm.loops.layers.uv.active
new={}
for v in {v for e in rim for v in e.verts}:
    x,y,z=v.co
    v.co=V((x*.915,y*.92,z-.025*max(0,min(1,(z-1)/.09))))
    new[v]=bm.verts.new((x*.83,y*.86,1.145),v)
for e in rim:
    l=e.link_loops[0];a=l.vert;b=e.other_vert(a)
    f=bm.faces.new([b,a,new[a],new[b]])
    f.material_index=5;f.smooth=True
    for q in f.loops:
        q[uv].uv=(.77+q.vert.co.y*.53,.41+(q.vert.co.z-.91)*.39)
for v in bm.verts:
    x,y,z=v.co
    if z>.926 and any(f.material_index in (4,5) for f in v.link_faces):
        d=((x/.101)**2+(y/.142)**2)**.5
        if d>1:
            scale=1-min(1,(z-.926)/.114)*(1-1/d)
            v.co.x*=scale;v.co.y*=scale
for face in bm.faces:
    if face.material_index in (4,5):
        if face.material_index==4:face.material_index=5
        for l in face.loops:
            if l.vert.co.z>.89:
                l[uv].uv=(.736+l.vert.co.y*.55,.35+(l.vert.co.z-.89)*.47)
bm.to_mesh(body.data);bm.free()

# Clip only the knit panel out of the shared atlas, interpolating UVs and skin weights.
def weights(i):return {g.group:g.weight for g in m.vertices[i].groups}
class Fabric:
    def __init__(self):
        self.coords=[];self.faces=[];self.uv=[];self.slots=[];self.ids={};self.w=[]
    def vert(self,key,co,w):
        if key not in self.ids:
            self.ids[key]=len(self.coords);self.coords.append(V(co));self.w.append(w)
        return self.ids[key]
    def face(self,idx,uv,slot):
        if len(set(idx))<3:return
        self.faces.append(idx);self.uv.extend(uv);self.slots.append(slot)
    def build(self,name,robe=False):
        mesh=bpy.data.meshes.new(name);mesh.from_pydata(self.coords,[],self.faces)
        ob=part(name,mesh,robe)
        for g in src.vertex_groups:ob.vertex_groups.new(name=g.name)
        for mat in m.materials:mesh.materials.append(mat)
        layer=mesh.uv_layers.new()
        for l,coord in zip(layer.data,self.uv):l.uv=coord
        for face,slot in zip(mesh.polygons,self.slots):
            face.material_index=slot;face.use_smooth=True
        for i,weights in enumerate(self.w):
            for group,w in weights.items():
                if w>1e-7:ob.vertex_groups[group].add([i],w,'REPLACE')
        mesh.update()
        return ob
coat=Fabric()
atlas=m.uv_layers.active.data
cuts={}
for p in m.polygons:
    if layer(p) in (0,2,5):continue
    if abs(p.center.y)>.38 and (p.material_index==8 or
            (p.material_index==4 and atlas[p.loop_start].uv.x>.46)):continue
    entries=[]
    for j in p.loop_indices:
        i=m.loops[j].vertex_index
        v=m.vertices[i].co
        uv=atlas[j].uv.copy()
        u=min(uv.x,1-uv.x)
        # U at the lapel edge changes along the height of the knit.
        width=max(.056,min(.129,.131-.24*(uv.y-.61)))
        value=u-width if p.material_index==1 and v.x>-.001 and uv.y>.551 else .15
        if abs(value)<.0001:value=.0001
        entries.append((i,uv,value))
    verts=[];uvs=[]
    for k,(i,uv,d) in enumerate(entries):
        j,uv2,d2=entries[(k+1)%len(entries)]
        if d>=0:
            verts.append(coat.vert(i,m.vertices[i].co,weights(i)));uvs.append(uv)
        if (d>=0)!=(d2>=0):
            t=d/(d-d2);key=tuple(sorted([i,j]))
            a,b=weights(i),weights(j)
            w={g:a.get(g,0)*(1-t)+b.get(g,0)*t for g in a.keys()|b.keys()}
            co=m.vertices[i].co.lerp(m.vertices[j].co,t)
            idx=coat.vert(key,co,w)
            verts.append(idx);uvs.append(uv.lerp(uv2,t));cuts[idx]=co
    coat.face(verts,uvs,p.material_index)
# The front opening has a narrow folded facing.
fold={}
for i,co in cuts.items():
    s=1 if co.y>0 else -1
    fold[i]=coat.vert(('fold',i),co+V((-.006,s*.002,0)),coat.w[i])
for face in list(coat.faces):
    for a,b in zip(face,face[1:]+face[:1]):
        if a in fold and b in fold:coat.face([b,a,fold[a],fold[b]],[(0,0)]*4,8)
for i,p in enumerate(coat.coords):
    x,y,z=p
    if z>1.07 and abs(y)<.239:
        p.x+=.012*max(0,min(1,x/.07))*min(1,(1.7-z)/.09)
    if abs(y)>.16 and 1.25<z<1.665:
        s=1 if y>0 else -1
        p+=V((x+.043,y-s*.22,z-1.48))*.069
for p in coat.coords:
    x,y,z=p
    if z>1.632:
        k=min(1,(z-1.632)/.042)
        d=V((x-.007,y,0))
        if d.length<.117:
            p+=d.normalized()*k*max(0,.097-d.length)*.92
    if 1.35<z<1.47 and .16<abs(y)<.26:
        p.z-=.022*(1-abs(z-1.41)/.06)
    if abs(y)>.38 and .99<z<1.15:
        s=1 if y>0 else -1
        axis=V((.08,s*.45,-.89)).normalized()
        d=p-V((-.059,s*.508,1.078))
        r=d-axis*axis.dot(d)
        if r.length<.071:p+=r.normalized()*(.071-r.length)
robe=coat.build('V3 • Robe',True)
bm=bmesh.new();bm.from_mesh(robe.data)
for s in [-1,1]:
    edges=[e for e in bm.edges if e.is_boundary and e.verts[0].co.y*s>.365]
    ends={v for e in edges for v in e.verts}
    ctr=sum((v.co for v in ends),V())/len(ends)
    inner={v:bm.verts.new(ctr+(v.co-ctr)*.85+V((0,-s*.013,.024)),v) for v in ends}
    for e in edges:
        a=e.link_loops[0].vert;b=e.other_vert(a)
        f=bm.faces.new([b,a,inner[a],inner[b]]);f.material_index=8;f.smooth=True
bm.to_mesh(robe.data);bm.free()
knit=Fabric()
def skin(names,t):
    for j in range(len(names)-1):
        if t<=names[j+1][0]:break
    a,b=names[j:j+2];k=min(1,max(0,(t-a[0])/(b[0]-a[0])))
    if a[1]==b[1]:return {src.vertex_groups['bip01 '+a[1]].index:1}
    return {src.vertex_groups['bip01 '+a[1]].index:1-k,src.vertex_groups['bip01 '+b[1]].index:k}
def band(A,B,va,vb,scale,slot=1,flip=False):
    for i in range(len(A)):
        j=(i+1)%len(A)
        def u(k):
            # Mirror the cable pattern, using the collar section only at the neck.
            return .004+scale*(1-abs((k%12)/6-1))
        ids=[A[i],A[j],B[j],B[i]]
        coords=[(u(i),va),(u(j),va),(u(j),vb),(u(i),vb)]
        knit.face(ids[::-1] if flip else ids,coords[::-1] if flip else coords,slot)
spine=[(1.04,'Pelvis'),(1.20,'Spine'),(1.405,'Spine1'),(1.59,'Spine2'),(1.73,'Neck')]
prev=None
for n,(z,x1,x2,ry,v) in enumerate([
(1.043,-.133,.123,.174,.517),(1.05,-.136,.127,.177,.521),
(1.09,-.133,.13,.177,.55),(1.102,-.13,.132,.175,.557),
(1.124,-.143,.136,.18,.563),(1.20,-.132,.135,.172,.619),
(1.29,-.129,.135,.176,.686),(1.38,-.139,.129,.184,.747),
(1.47,-.144,.117,.198,.805),(1.535,-.138,.102,.206,.852),
(1.579,-.125,.087,.196,.882),(1.605,-.115,.076,.166,.895),
(1.63,-.09,.068,.103,.904),(1.64,-.073,.069,.082,.915),
(1.65,-.055,.067,.065,.929),(1.69,-.05,.061,.059,.963),
(1.695,-.052,.065,.061,.973),(1.696,-.04,.05,.048,.974)]):
    ring=[]
    for i in range(48):
        a=i*2*pi/48
        h=z+(.006*sin(3*a) if n<4 else 0)
        pt=V(((x1+x2)/2+(x2-x1)*.5*cos(a),ry*sin(a),h))
        if z<1.634:
            pt.y*=.94
            pt.x*=.94
        if z<1.12:pt.x*=1.035
        if z>1.668:
            pt.x+=.009
            pt.y*=1.1
        ring.append(knit.vert(('body',n,i),pt,skin(spine,z)))
    if prev:band(prev,ring,pv,v,.05 if v<.92 else .028)
    prev=ring;pv=v
for s in [-1,1]:
    side='R ' if s>0 else 'L '
    bones=[(0,'Spine2'),(.16,side+'Clavicle'),(.32,side+'UpperArm'),(.48,side+'UpperArm'),(.68,side+'Forearm'),(.92,side+'Forearm'),(1.1,side+'Hand')]
    prev=None
    for j,(x,y,z,r,v) in enumerate([
        (-.021,.119,1.553,.064,.88),(-.024,.167,1.545,.076,.865),
        (-.028,.2,1.53,.077,.838),(-.034,.235,1.484,.077,.8),
        (-.044,.285,1.405,.064,.747),(-.059,.34,1.33,.055,.698),
        (-.061,.387,1.26,.057,.655),(-.063,.432,1.19,.053,.61),
        (-.063,.471,1.122,.047,.558),(-.062,.48,1.114,.042,.553),
(-.058,.51,1.07,.041,.517)]):
        ring=[]
        for i in range(24):
            a=2*pi*i/24
            if j<8:
                radius=r*.89
            else:radius=.052 if j<10 else .049
            pt=V((x+radius*cos(a),s*(y+.84*radius*sin(a)),z+.54*radius*sin(a)))
            if j>=8:pt.y+=s*.003
            ring.append(knit.vert(('arm',s,j,i),pt,skin(bones,j/10)))
        if prev:band(prev,ring,pv,v,.05,flip=s>0)
        prev=ring;pv=v
sweater=knit.build('V3 • Sweater')
for ob in (sweater,robe,body):
    keep=sorted(set(p.material_index for p in ob.data.polygons))
    for i in reversed(range(len(ob.data.materials))):
        if i not in keep:ob.data.materials.pop(index=i)
for ob in (sweater,robe,body):
    for slot in ob.material_slots:
        slot.material=slot.material.copy()
        slot.material.name=ob.name+' • '+slot.material.name.split('·')[-1].split('.')[0].strip()
for sc in (plain,full):
    C.window.scene=sc
    rig.hide_set(True)
    for ob in sc.objects:
        if ob.type in ('CAMERA','LIGHT'):ob.hide_set(True)
    bpy.ops.object.select_all(action='DESELECT')
    item=robe if sc==full else sweater
    item.select_set(True);C.view_layer.objects.active=item
    C.view_layer.update()

