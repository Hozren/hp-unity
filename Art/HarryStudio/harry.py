import bpy, bmesh, math, random, struct,base64
from math import sin,cos,pi
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
from pathlib import Path
import hp2_campaign_import

root=Path(__file__).parent
C=bpy.context
S=C.scene
src=S.objects['skharryMesh']
assert src and len(src.data.polygons)==1016
# Replace only generated previews, never the source.
for ob in list(S.objects):
    if ob.get('studio_preview'):
        bpy.data.objects.remove(ob,do_unlink=True)
coll=bpy.data.collections.get("01 • Harry HD")
if coll is None:
    coll=bpy.data.collections.new("01 • Harry HD")
    S.collection.children.link(coll)
def add(ob):
    coll.objects.link(ob)
    ob['studio_preview']=True
    return ob
rig=add(src.parent.copy())
rig.data=src.parent.data.copy()
rig.name='HD • Skeleton'
rig.hide_set(True)
body=add(src.copy())
body.name='HD • Harry'
body.data=src.data.copy()
body.parent=rig
body.modifiers[0].object=rig
body.hide_set(False)
src.hide_set(True)
src.hide_render=True
body.hide_render=False
m=body.data
m.materials.clear()
textures=[]
for i in range(3):
    raw=(root/f'skins.skharrytex{i}.rgba').read_bytes()
    w,h=struct.unpack('<II',raw[:8])
    f=root/f'skins.skharrytex{i}.png'
    f.write_bytes(hp2_campaign_import._plugin.png(dict(Width=w,Height=h,Rgba=base64.b64encode(raw[8:]))))
    tex=bpy.data.images.load(str(f),check_existing=True)
    tex.pack()
    textures.append(tex)

def shader(name,color,rough,metal=0,tex=None,bump=0):
    mat=bpy.data.materials.new('HD · '+name)
    mat.use_nodes=True
    mat.diffuse_color=(*color,1)
    t=mat.node_tree
    bs=t.nodes.get('Principled BSDF')
    def new(kind,x,y):
        n=t.nodes.new('ShaderNode'+kind);n.location=(x,y);return n
    bs.inputs['Base Color'].default_value=(*color,1)
    bs.inputs['Roughness'].default_value=rough
    bs.inputs['Metallic'].default_value=metal
    if tex is not None:
        n=new('TexImage',-660,380)
        n.image=textures[tex]
        t.links.new(n.outputs[0],bs.inputs['Base Color'])
    if bump:
        noise=new('TexNoise',-610,0)
        noise.inputs['Scale'].default_value=310 if name!='Hair' else 90
        noise.inputs['Detail'].default_value=2
        bumpnode=new('Bump',-270,-35)
        bumpnode.inputs['Strength'].default_value=bump
        bumpnode.inputs['Distance'].default_value=.00065
        t.links.new(noise.outputs['Fac'],bumpnode.inputs['Height'])
        t.links.new(bumpnode.outputs[0],bs.inputs['Normal'])
    return mat

for name,t,r,b in [('Hair',0,.52,.09),('Wool',1,.89,.22),('Face',2,.59,0),
                   ('Skin',0,.62,0),('Sleeves',0,.84,.19),('Twill',0,.77,.14),
                   ('Leather',1,.41,.1),('Sole',0,.82,0)]:
    m.materials.append(shader(name,(.15,.15,.15),r,tex=t,bump=b))
m.materials[6]=shader('Soft leather',(.024,.019,.018),.48,bump=.12)
m.materials.append(shader('Lining',(.027,.021,.031),.8))
m.materials.append(shader('Garnet piping',(.29,.012,.025),.57))
for p,orig in zip(m.polygons,src.data.polygons):p.material_index=orig.material_index
bm=bmesh.new();bm.from_mesh(m)
bm.verts.ensure_lookup_table()
# Open the original lids while preserving their weights and UVs.
for idx in [55,109]:
    bm.verts[idx].co+=V((.005,0,.023))
for idx in [492,493]:
    v=bm.verts[idx]
    if 1.84<v.co.z<1.85:v.co+=V((.005,0,-.003))
for v in bm.verts:
    if 1.844<v.co.z<1.85 and v.co.y<-.052 and v.co.x>.17:v.co+=V((.005,0,-.003))
from collections import defaultdict
pairs=defaultdict(list)
for f in bm.faces:
    pairs[tuple(sorted(v.index for v in f.verts))].append(f)
drop=[f for f in bm.faces if f.material_index==3]
outer=[]
for pair in pairs.values():
    if len(pair)!=2:continue
    best=max(pair,key=lambda f:f.normal.dot(f.calc_center_median().xy.to_3d()))
    outer.append(best)
    drop.extend(f for f in pair if f!=best)
assert len(outer)==62
tips={v for v in bm.verts if abs(v.co.y)>.54 and v.co.z<.89 and v.co.x<-.025 and not (v.co.x>-.033 and v.co.z>.87)}
bmesh.ops.delete(bm,geom=drop,context='FACES')
for f in bm.faces:
    x,y,z=f.calc_center_median()
    if f.material_index==0:
        f.material_index=0 if z>1.73 else 7 if z<.01 else 3 if abs(y)>.46 and z<1.055 else 4 if abs(y)>.153 and z>1.01 else 5
    elif f.material_index==1 and z<.15:f.material_index=6
# Shorten the fused three-finger block into the palm. Keep its deformation groups.
for v in bm.verts:
    x,y,z=v.co
    if v in tips:
        v.co.z=.906+(abs(x)-.05)*.14
        v.co.y=math.copysign(.625+.55*x+(.005 if abs(y)>.61+.5*x else -.005),y)
bm.normal_update()
# Give the lower robe an independent lining and a sewn rim.
border=[l for f in outer for l in f.loops if len(l.edge.link_faces)==1]
inner={}
deform=bm.verts.layers.deform.active
for v in {v for f in outer for v in f.verts}:
    nv=bm.verts.new(v.co-v.normal*.009,v)
    inner[v]=nv
for f in outer:
    nf=bm.faces.new([inner[v] for v in reversed(list(f.verts))])
    nf.material_index=8
for l in border:
    a,b=l.vert,l.link_loop_next.vert
    nf=bm.faces.new([b,a,inner[a],inner[b]])
    nf.material_index=9
for f in bm.faces:f.smooth=True
bm.normal_update()
# Add edge points with interpolated UVs and bone weights, then relax locally.
for iteration in range(2):
    edges=list(bm.edges) if iteration==0 else [e for e in bm.edges if all(v.co.z>1.72 or abs(v.co.y)>.47 and v.co.z<1.04 or v.co.z<.14 for v in e.verts)]
    bmesh.ops.subdivide_edges(bm,edges=edges,cuts=1,use_grid_fill=True)
    for _ in range(2):
        dest={}
        for v in bm.verts:
            if not v.link_edges:continue
            z=v.co.z
            if iteration and not(z>1.72 or abs(v.co.y)>.47 and z<1.04 or z<.14):continue
            slots={f.material_index for f in v.link_faces}
            strength=.34
            if 9 in slots:strength=.115
            elif 2 in slots:strength=.175 if v.co.x>.13 else .31
            elif 0 in slots:strength=.22
            elif 3 in slots:strength=.24
            elif 7 in slots:strength=.13
            avg=sum((e.other_vert(v).co for e in v.link_edges),V())/len(v.link_edges)
            dest[v]=v.co.lerp(avg,strength)
        for v,co in dest.items():v.co=co
bm.normal_update()
for v in bm.verts:
    x,y,z=v.co
    if .19<z<1.01 and any(f.material_index in (1,8,9) for f in v.link_faces):
        k=max(0,min(1,(1.01-z)*1.7))
        v.co.x+=.011*k*sin(y*49+z*1.7)
    g=v[deform]; total=sum(g.values())
    if total:
        for key in list(g.keys()):g[key]/=total
bm.to_mesh(m);bm.free();m.update()
from mathutils.kdtree import KDTree
kd=KDTree(len(m.vertices))
for v in m.vertices:kd.insert(v.co,v.index)
kd.balance()
def surface(slot):
    return BVHTree.FromPolygons([v.co for v in m.vertices],[tuple(p.vertices) for p in m.polygons if p.material_index in slot])
shoe=surface({6})
hair=surface({0})
def snap(tree,point,d=0):
    p,n,_,_=tree.find_nearest(V(point))
    return p+n*d

class Detail:
    def __init__(self,name,material,bone=None):
        self.name=name;self.mat=material;self.bone=bone
        self.pts=[];self.faces=[]
    def tube(self,points,radii,n=6,flat=1,axis=(0,0,1),loop=False):
        pts=list(map(V,points))
        base=len(self.pts)
        for i,p in enumerate(pts):
            r=radii if isinstance(radii,float) else radii[i]
            t=(pts[(i+1)%len(pts) if loop else min(i+1,len(pts)-1)]-pts[i-1 if loop else max(i-1,0)]).normalized()
            b=t.cross(V(axis)).normalized()
            a=b.cross(t).normalized()
            for j in range(n):
                ang=j*2*pi/n
                self.pts.append(p+r*(a*flat*cos(ang)-b*sin(ang)))
        for i in range(len(pts) if loop else len(pts)-1):
            s=base+i*n;d=base+((i+1)%len(pts))*n
            for j in range(n):
                k=(j+1)%n
                self.faces.append((s+j,s+k,d+k,d+j))
        if not loop:
            self.faces.extend([tuple(reversed(range(base,base+n))),tuple(range(len(self.pts)-n,len(self.pts)))])
    def build(self):
        mesh=bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.pts,[],self.faces)
        mesh.materials.append(self.mat)
        for f in mesh.polygons:f.use_smooth=True
        ob=add(bpy.data.objects.new('HD • '+self.name,mesh))
        ob.parent=rig
        if self.bone:
            ob.vertex_groups.new(name=self.bone).add(list(range(len(self.pts))),1,'REPLACE')
        else:
            for i,pt in enumerate(self.pts):
                weights=defaultdict(float)
                for _,idx,dist in kd.find_n(pt,3):
                    for g in m.vertices[idx].groups:
                        weights[g.group]+=g.weight/(.001+dist)**2
                for idx,w in weights.items():
                    key=body.vertex_groups[idx].name
                    group=ob.vertex_groups.get(key) or ob.vertex_groups.new(name=key)
                    group.add([i],w/sum(weights.values()),'REPLACE')
        ob.modifiers.new('HP2','ARMATURE').object=rig
        return ob

def bez(p0,p1,p2,n=10):
    return [V(p0)*(1-t)**2+V(p1)*2*t*(1-t)+V(p2)*t*t for t in [i/(n-1) for i in range(n)]]

metal=shader('Graphite',(.021,.014,.012),.29,.65)
frame=Detail('Round frames',metal,'glasses')
glass=shader('Crystal',(.58,.77,.9),.15,.25)
glass.node_tree.nodes.get('Principled BSDF').inputs['Alpha'].default_value=.058
glass.surface_render_method='BLENDED'
lens=Detail('Lenses',glass,'glasses')
for s in [-1,1]:
    ring=[(.228-.004*cos(a),s*(.057+.045*cos(a)),1.852+.045*sin(a)) for a in [i*pi/22 for i in range(44)]]
    frame.tube(ring,.00355,8,axis=(1,0,0),loop=True)
    frame.tube(bez((.225,s*.101,1.86),(.152,s*.137,1.872),(.058,s*.133,1.861),9)+[(.037,s*.13,1.838)],.003,7)
    lens.tube([(.225,s*.057,1.852),(.228,s*.057,1.852),(.23,s*.057,1.852)],[.043,.043,.024],36,axis=(0,0,1))
frame.tube(bez((.231,-.014,1.858),(.237,0,1.869),(.231,.014,1.858),8),.0032,8)
frame.build();lens.build()

# Swept, tapered tufts across the crown, temples and nape.
locks=[Detail('Locks '+str(i+1),shader('Chestnut '+str(i+1),c,.56),'bip01 Head')
       for i,c in enumerate([(.038,.016,.011),(.064,.026,.014),(.026,.012,.01)])]
rng=random.Random(92)
def lock(a,b,c,width,axis,idx):
    path=bez(a,b,c,9)
    # Bury roots in the scalp and follow the mesh before releasing the tips.
    for j,p in enumerate(path):
        q,n,_,_=hair.find_nearest(p)
        if j<4:path[j]=q+n*[-.014,-.008,-.003,.001][j]
        elif j<7:path[j]=p.lerp(q+n*.002,.48)
    locks[idx%3].tube(path,[width*x for x in (.26,.55,.76,.78,.68,.56,.40,.20,.028)],7,.24,axis)
for i in range(21):
    ang=1.07+i*(2*pi-2.14)/20
    def radial(t,z,r=.22):
        return (.04+cos(t)*r,sin(t)*r,z)
    axis=(cos(ang),sin(ang),.1)
    endz=1.802+.093*abs(sin(ang))+rng.uniform(-.024,.022)
    a=snap(hair,radial(ang-.42,2.07,.115),-.012)
    b=snap(hair,radial(ang-.16,1.975),.031)
    c=snap(hair,radial(ang,endz),.008)+V((0,0,-.018))
    lock(a,b,c,rng.uniform(.022,.036),axis,i)
for i in range(12):
    y=-.132+i*.024
    a=snap(hair,(.028,y*.56,2.14),-.012)
    b=snap(hair,(-.104,y,2.02),.043)
    c=snap(hair,(-.163,y+.02,1.929+rng.uniform(-.04,.04)),.012)
    lock(a,b,c,.021,(-1,0,1),i)
for i,(y,ey,z) in enumerate([(-.11,-.145,1.915),(-.075,-.10,1.935),(-.028,-.065,1.965),(.012,.018,1.902),(.058,.083,1.942),(.092,.121,1.906),(.116,.142,1.928)]):
    lock((.108,y*.65,2.034),(.236-abs(y)*.4,y,2.055),(.218-abs(ey)*.36,ey,z+.008),.021,(1,0,.5),i)
for l in locks:l.build()

welt=Detail('Boot welts',shader('Rubber',(.018,.012,.011),.68))
laces=Detail('Boot laces',shader('Waxed lace',(.055,.033,.021),.51))
for s in [-1,1]:
    pts=[]
    for i in range(44):
        a=2*pi*i/44
        p=V((.047,s*.167,.023))
        hit=shoe.ray_cast(p,V((cos(a),sin(a),0)))[0]
        pts.append(hit if hit is not None else snap(shoe,p+V((cos(a),sin(a),0))*.3))
    welt.tube(pts,.009,6,loop=True)
    for j in range(3):
        for sign in [-1,1]:
            pts=[]
            for k in range(7):
                p=(.132+.018*j+.018*k/6,s*(.171+sign*(k/6-.5)*.071),.18)
                hit=shoe.ray_cast(V(p),V((0,0,-1)))[0]
                pts.append(hit+V((0,0,.002)) if hit else snap(shoe,p,.002))
            laces.tube(pts,.0031,5,axis=(0,0,1))
welt.build();laces.build()
skin=shader('Fingertips',(.62,.327,.184),.68)
fingers=Detail('Fingers',skin)
for s in [-1,1]:
    for j,(x,y,z) in enumerate([(-.046,.601,.851),(-.073,.585,.857),(-.101,.57,.872)]):
        path=bez((x,s*(y-.005),.928),(x-.005,s*(y+.008),z+.024),(x+.002,s*(y+.018),z),9)
        fingers.tube(path,[.011,.0158,.016,.015,.014,.013,.0125,.010,.005],9,axis=(1,0,0))
hands=fingers.build()
hands.vertex_groups.clear()
for s in [-1,1]:
    side='R' if s>0 else 'L'
    ids=[v.index for v in hands.data.vertices if v.co.y*s>0]
    for code,weight in [('2',.22),('21',.78)]:
        hands.vertex_groups.new(name=f'bip01 {side} Finger'+code).add(ids,weight,'REPLACE')
bpy.ops.object.select_all(action='DESELECT')
body.select_set(True)
C.view_layer.objects.active=body
C.view_layer.update()

