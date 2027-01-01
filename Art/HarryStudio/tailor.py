import bpy,bmesh,math
from math import pi,sin,cos,sqrt,exp
from mathutils import Vector as V
C=bpy.context
S=bpy.data.scenes['01 • Harry HD']
body=S.objects['HD • Harry']
rig=body.parent
coll=body.users_collection[0]
for ob in list(coll.objects):
    if ob.get('tailored'):bpy.data.objects.remove(ob,do_unlink=True)
for name in ['HD • Fingers','HD • Boot laces','HD • Boot welts']:
    if name in S.objects:
        ob=S.objects[name];ob.hide_set(True);ob.hide_render=True
if 'base_clothes' not in body:
    body['base_clothes']=body.data
body.data=body['base_clothes'].copy()
def material(name,color,r,grain=0,metal=0):
    mat=bpy.data.materials.new('V2 • '+name)
    mat.diffuse_color=(*color,1)
    mat.use_nodes=True
    nt=mat.node_tree
    bs=nt.nodes.get('Principled BSDF')
    bs.inputs['Base Color'].default_value=(*color,1)
    bs.inputs['Roughness'].default_value=r
    bs.inputs['Metallic'].default_value=metal
    if grain:
        tc=nt.nodes.new('ShaderNodeTexCoord');tc.location=(-800,0)
        n=nt.nodes.new('ShaderNodeTexNoise');n.location=(-580,0)
        n.inputs['Scale'].default_value=630
        n.inputs['Detail'].default_value=2
        b=nt.nodes.new('ShaderNodeBump');b.location=(-260,0)
        b.inputs['Strength'].default_value=grain
        b.inputs['Distance'].default_value=.00032
        nt.links.new(tc.outputs['Object'],n.inputs[0]);nt.links.new(n.outputs[0],b.inputs['Height']);nt.links.new(b.outputs[0],bs.inputs['Normal'])
    return mat
skin=material('Skin',(.68,.383,.237),.62)
nail=material('Nail',(.76,.45,.32),.46)
leather=material('Burnished espresso',(.034,.015,.011),.37,.26)
cap=material('Toe and quarters',(.024,.011,.008),.31,.24)
sole=material('Sole',(.009,.006,.005),.59)
welt=material('Welt',(.047,.023,.012),.5)
thread=material('Thread',(.145,.078,.04),.61)
cord=material('Waxed cotton',(.013,.008,.006),.63)
brass=material('Eyelets',(.09,.055,.028),.35,metal=.74)
sock=material('Sock',(.018,.012,.012),.89)
bm=bmesh.new();bm.from_mesh(body.data)
edges=[e for e in bm.edges if {f.material_index for f in e.link_faces}=={5,6}]
border={v for e in edges for v in e.verts}
for v in bm.verts:
    x,y,z=v.co
    if z<.43 and any(f.material_index==5 for f in v.link_faces):
        s=1 if y>0 else -1
        k=max(0,min(1,(.43-z)/.27))
        v.co.y=s*(.157+(abs(y)-.157)*(1-.205*k))
        v.co.x=(x+.02)*(1-.29*k)-.02
        if v in border:
            v.co.z=.105+.029*max(0,(x+.01)/.103)+.003*sin(y*55)
        else:v.co.z-=.022*k*k
bmesh.ops.delete(bm,geom=[f for f in bm.faces if f.material_index in (3,6,7)],context='FACES')
# Recess the sleeve openings and give trouser hems an inside lip.
for slot in (4,5):
    edges=[e for e in bm.edges if e.is_boundary and e.link_faces[0].material_index==slot and (e.verts[0].co.z<.18 if slot==5 else abs(e.verts[0].co.y)>.38)]
    for s in (-1,1):
        rim=[e for e in edges if e.verts[0].co.y*s>0]
        if not rim:continue
        vs=set(v for e in rim for v in e.verts)
        mid=sum((v.co for v in vs),V())/len(vs)
        inside={}
        for v in vs:
            u=bm.verts.new(mid+(v.co-mid)*(.56 if slot==5 else .39)+V((0,-s*.012 if slot==4 else 0,.012)),v)
            inside[v]=u
        for e in rim:
            a=e.link_loops[0].vert;b=e.other_vert(a)
            f=bm.faces.new([b,a,inside[a],inside[b]]);f.material_index=8
bm.to_mesh(body.data);bm.free()
class Build:
    def __init__(self):
        self.v=[];self.f=[];self.mi=[];self.mats=[];self.weights=[]
    def pt(self,p,w=None):
        self.v.append(V(p));self.weights.append(w)
        return len(self.v)-1
    def face(self,ids,mat):
        if mat not in self.mats:self.mats.append(mat)
        self.mi.append(self.mats.index(mat));self.f.append(list(ids))
    def join(self,a,b,mat,closed=True):
        for j in range(len(a) if closed else len(a)-1):
            k=(j+1)%len(a);self.face([a[j],a[k],b[k],b[j]],mat)
    def tube(self,pts,r,mat,axis=(0,0,1),n=5,loop=False):
        pts=list(map(V,pts));prev=None
        for j,p in enumerate(pts):
            t=(pts[(j+1)%len(pts) if loop else min(j+1,len(pts)-1)]-pts[j-1 if loop else max(0,j-1)]).normalized()
            a=t.cross(V(axis)).normalized()
            if a.length<.1:a=t.orthogonal().normalized()
            b=t.cross(a)
            ring=[self.pt(p+r*(a*cos(i*2*pi/n)+b*sin(i*2*pi/n))) for i in range(n)]
            if prev:self.join(prev,ring,mat)
            else:first=ring
            prev=ring
        if loop:self.join(prev,first,mat)
        else:self.face(first,mat);self.face(prev,mat)
    def finish(self,name,s,sub=0):
        side='R' if s>0 else 'L'
        mesh=bpy.data.meshes.new(name)
        mesh.from_pydata(self.v,[],self.f)
        for a in self.mats:mesh.materials.append(a)
        for f,i in zip(mesh.polygons,self.mi):f.material_index=i;f.use_smooth=True
        bm=bmesh.new();bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        bm.to_mesh(mesh);bm.free()
        ob=bpy.data.objects.new('HD • '+name+' '+side,mesh)
        ob['tailored']=True;coll.objects.link(ob);ob.parent=rig
        for i,(p,w) in enumerate(zip(self.v,self.weights)):
            if w is None:
                t=max(0,min(1,(p.x-.081)/.072))
                w={'Toe0':t,'Foot':1-t}
            for key,value in w.items():
                if value<.000001:continue
                k='bip01 '+side+' '+key
                assert k in rig.data.bones,k
                g=ob.vertex_groups.get(k) or ob.vertex_groups.new(name=k)
                g.add([i],value,'REPLACE')
        ob.modifiers.new('HP2','ARMATURE').object=rig
        if sub:
            mod=ob.modifiers.new('Form','SUBSURF');mod.levels=sub;mod.render_levels=sub
        return ob

def hand(s):
    b=Build()
    D=V((.083,.44,-.895)).normalized()
    Y=D.cross(V((1,.32,.23))).normalized()*-1
    X=D.cross(Y).normalized()
    W=V((-.059,.508,1.078))
    def local(u,h,z):
        p=W+X*u+Y*h+D*z
        return V((p.x,p.y*s,p.z))
    rows=[]
    for j,(z,wide,thick) in enumerate([(-.048,.039,.028),(.008,.038,.024),(.041,.048,.026),(.066,.055,.024),(.089,.056,.021),(.107,.055,.018),(.119,.054,.0145)]):
        grid={}
        for i in range(9):
            u=(i-4)/4
            for k in [-1,0,1]:
                if (i,j,k)==(8,3,0):continue
                if not k and i not in (0,8) and not(j==6 and i%2==0):continue
                h=thick*k*(1-.26*u*u)-.006*u*u
                v=z-(max(0,-u)**2*.017+.004*u*u)*j/6
                if j==6 and i%2==0:v-=.004
                grid[i,k]=b.pt(local(u*wide,h,v),{'Hand':1})
        if rows:
            prev=rows[-1]
            for k in [-1,1]:
                b.join([prev[i,k] for i in range(9)],[grid[i,k] for i in range(9)],skin,False)
            for i in (0,8):
                if i==8 and j in (3,4):continue
                b.join([prev[i,k] for k in [-1,0,1]],[grid[i,k] for k in [-1,0,1]],skin,False)
        rows.append(grid)
    b.face([rows[0][i,1] for i in range(9)]+[rows[0][8,0]]+[rows[0][i,-1] for i in reversed(range(9))]+[rows[0][0,0]],skin)
    def digit(start,num,point,radius):
        last=start
        for j,(t,scale) in enumerate([(.085,1.04),(.29,.98),(.46,.98),(.58,.88),(.76,.85),(.88,.8),(.964,.64),(1,.34)]):
            a=min(1,t*4+.15);bend=max(0,min(1,(t-.34)*4))
            root='Finger'+str(num)
            wt={'Hand':1-a,root:a*(1-bend),root+'1':a*bend}
            r=radius*scale*(1+.38*(1-t)**3 if num==0 else 1)
            ring=[b.pt(point(t,r*cos(k*pi/4),r*sin(k*pi/4)),wt) for k in range(8)]
            for k in range(8):
                l=(k+1)%8
                b.face([last[k],last[l],ring[l],ring[k]],nail if j in (5,6) and k in (1,2) else skin)
            last=ring
        b.face(last,skin)
    for i,length in enumerate([.068,.086,.097,.09]):
        a=2*i;g=rows[-1]
        start=[g[a+2,0],g[a+2,1],g[a+1,1],g[a,1],g[a,0],g[a,-1],g[a+1,-1],g[a+2,-1]]
        u=(i-1.5)*.027
        def finger(t,dx,dy):
            return local(u*(1+.18*t)+dx+.003*t*t,-.005*(u/.04)**2+dy+.004*t-(.021-.003*i)*t*t,.118-(.011 if not i else 0)+length*t)
        digit(start,1 if i==3 else 2,finger,[.0116,.0126,.0132,.0128][i])
    start=[rows[j][8,k] for j,k in [(4,0),(4,1),(3,1),(2,1),(2,0),(2,-1),(3,-1),(4,-1)]]
    def thumb(t,dx,dy):
        return local(.046+.053*t+.006*sin(pi*t)-dx*.76,-.006-.029*t+dy,.062+.065*t+dx*.65)
    digit(start,0,thumb,.017)
    return b.finish('Hand',s,2)
def shoe(s):
    b=Build()
    def P(x,y,z):return V((x,s*(.161+y+.063*x),z))
    # Longitudinal sections of the last, from heel to toe.
    sections=[(-.118,.002,.057),(-.115,.023,.104),(-.104,.043,.123),(-.082,.052,.129),(-.045,.054,.134),(-.01,.052,.149),(.018,.053,.145),(.045,.055,.128),(.073,.059,.102),(.103,.063,.082),(.129,.064,.073),(.155,.061,.068),(.177,.054,.064),(.193,.045,.059),(.205,.032,.052),(.212,.018,.042),(.215,.002,.027)]
    def curve(x,col):
        for i in range(len(sections)-1):
            if x<=sections[i+1][0]+1e-6:break
        p,q,r,u=[sections[max(0,min(j,len(sections)-1))] for j in (i-1,i,i+1,i+2)]
        dx=r[0]-q[0];t=(x-q[0])/dx
        return q[col]+(r[col]-q[col])*t*t*(3-2*t)+dx*t*(1-t)*((1-t)*(r[col]-p[col])/(r[0]-p[0])-t*(u[col]-q[col])/(u[0]-q[0]))
    def base(x):return .018+.022/(1+exp((x-.018)*55))+.005*max(0,(x-.162)/.053)**2
    def upper(x,a,d=0):
        z=base(x);w=curve(x,1)
        return P(x,(w+d)*sin(a),z+(curve(x,2)-z+d)*max(0,cos(a))**.77)
    xs=[a[0]+(b1[0]-a[0])*i/3 for a,b1 in zip(sections,sections[1:]) for i in range(3)]+[.215]
    prev=None
    for x in xs:
        ring=[b.pt(upper(x,pi*(i/18-.5))) for i in range(19)]
        if prev:b.join(prev,ring,cap if x>.129 else leather,False)
        else:b.face(ring,cap)
        prev=ring
    b.face(prev,cap)
    # Welt and raised heel with an open waist below the instep.
    # The soles project slightly beyond the leather.
    def outsole(seq,rows):
        prev=None
        for x in seq:
            w=curve(x,1)
            # Round off the welt in plan and carry the leather lip around the tip.
            end=max(0,min(1,(x-.165)/.05))
            back=max(0,min(1,(-x-.082)/.036))
            ring=[b.pt(P(x+(end-back)*(.004+.4*r),y*(w+r)*(1-.95*max(end,back)**7),func(x))) for y,r,func,mat in rows]
            if prev:
                for j in range(len(ring)):
                    k=(j+1)%len(ring)
                    b.face([prev[j],prev[k],ring[k],ring[j]],rows[j][3])
            else:b.face(ring,sole)
            prev=ring
        b.face(prev,sole)
    bottom=lambda x:base(x)-.018
    outsole(xs,[(1,.001,lambda x:base(x)+.003,welt),(1,.005,lambda x:base(x)+.001,welt),(1,.005,lambda x:base(x)-.004,sole),(1,.004,lambda x:bottom(x)+.002,sole),(1,.002,bottom,sole),(-1,.002,bottom,sole),(-1,.004,lambda x:bottom(x)+.002,sole),(-1,.005,lambda x:base(x)-.004,welt),(-1,.005,lambda x:base(x)+.001,welt),(-1,.001,lambda x:base(x)+.003,welt)])
    outsole([x for x in xs if x<-.025]+[-.023],[(1,.001,lambda x:bottom(x)+.003,welt),(1,0,lambda x:.006,sole),(1,-.002,lambda x:.001,sole),(-1,-.002,lambda x:.001,sole),(-1,0,lambda x:.006,welt),(-1,.001,lambda x:bottom(x)+.003,sole)])
    # Oxford cap seam and quarter panels.
    for dx,r,mat in [(0,.0013,cord),(.003,.00056,thread),(-.003,.00055,welt)]:
        b.tube([upper(.128+.009*sin(a)**2+dx,a,.0007) for a in [pi*(j/26-.5) for j in range(27)]],r,mat,(1,0,0))
    for side in [-1,1]:
        def panel(t,u):
            x=.094-.055*t-.104*u+.009*sin(u*pi)
            a=side*(.095+.17*t+u*(1.47-.17*t))
            return upper(x,a,.0022)
        prev=None
        for j in range(10):
            pts=[b.pt(panel(j/9,k/15)) for k in range(16)]
            if prev:b.join(prev,pts,cap,False)
            prev=pts
        for t in [.01,.058]:
            b.tube([panel(t,j/24) for j in range(25)],.0008 if t<.02 else .00048,welt if t<.02 else thread,(0,1,0))
        b.tube([panel(j/10,0) for j in range(11)],.0012,cord,(0,1,0))
        b.tube([upper(-.074+.018*t,side*(.54+1.02*t),.001) for t in [i/12 for i in range(13)]],.0011,welt,(1,0,0))
        for x,x2 in zip(xs[3:-3],xs[4:-2]):
            if -.101<x<.195:
                b.tube([P(t+.003*max(0,(t-.165)/.05),side*(curve(t,1)+.003),base(t)+.002) for t in (x,x*.28+x2*.72)],.00052,thread,n=4)
    # Four sets of inset metal eyelets and curved bar lacing.
    for j in range(4):
        x=.054+.012*j
        a=.44-.035*j
        for side in [-1,1]:
            b.tube([upper(x+.0032*cos(t),side*a+.048*sin(t),.0034) for t in [i*pi/6 for i in range(12)]],.00092,brass,n=5,loop=True)
        b.tube([upper(x+.0012*cos(t*pi/2),a*t,.004+.002*(1-t*t)) for t in [i/5 for i in range(-5,6)]],.00168,cord,n=7)
    # Dark sock between heel counter and trouser cuff.
    prev=None
    for z in [.064,.107,.167]:
        ring=[b.pt(P(-.033+.054*cos(i*pi/12),.046*sin(i*pi/12),z)) for i in range(24)]
        if prev:b.join(prev,ring,sock)
        prev=ring
    return b.finish('Oxford',s)
for s in (-1,1):
    hand(s);shoe(s)
C.view_layer.update()

