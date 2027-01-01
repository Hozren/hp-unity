"""Layered tapered locks projected onto the original groom, in bind space."""
from math import sin,cos,pi
from random import Random
import bpy
from mathutils import Vector
from mathutils.geometry import barycentric_transform
from mathutils.bvhtree import BVHTree
from roster import joint

# center, crown, lowest roots, temple angle, width, wave, display colour
styles={
 'ProfDumbledore':((.02,0,2.52),2.707,2.29,.84,.017,.06,'d3c6aa'),
 'dumbledore':((.00,0,2.53),2.715,2.31,.88,.019,.06,'cbbc9f'),
 'ProfSnape':((.012,0,2.33),2.507,2.21,1.13,.013,.04,'372420'),
 'ProfLockhart':((-.055,0,2.35),2.526,2.165,1.22,.020,.09,'de9a40'),
 'LuciousMalfoy':((-.044,0,2.38),2.561,2.224,1.31,.014,.014,'e8d7ba'),
 'Filch':((.084,-.072,2.44),2.622,2.29,1.49,.013,.07,'825439'),
 'ProfFlitwick':((.015,0,1.065),1.259,.946,1.04,.019,.067,'dfd6d9'),
 'Hagrid':((-.06,0,2.76),3.,2.426,.90,.035,.103,'4e3631'),
 'ProfSprout':((0,0,2.036),2.17,1.875,.88,.021,.111,'673e31'),
 'ProfMcGonagall':((.02,0,2.22),2.32,2.105,1.07,.012,.015,'524849'),
 'madamepomfrey':((-.04,0,2.30),2.488,2.19,.98,.014,.03,'927154')
}
def hair(o,key):
    rng=Random(key)
    origin,top,low,limit,width,wave,hexcolor=styles[key]
    center=Vector(origin)
    head=joint(o,'Head')
    m=o.data
    tree=BVHTree.FromPolygons([v.co for v in m.vertices],[p.vertices[:] for p in m.polygons])
    verts=[];faces=[];tone=[];bind=[]
    def hit(direction,base):
        return tree.ray_cast(base+direction*1.3,-direction,1.32)
    def lock(points,w):
        if len(points)<6:return
        # Smooth the guide before sweeping a fluted surface along its tangent.
        coords=[p for p,n,b in points]
        for _ in range(2):
            coords=[coords[0]]+[(a+2*b+c)*.25 for a,b,c in zip(coords,coords[1:],coords[2:])]+[coords[-1]]
        value=rng.uniform(.86,1.09)
        curl=rng.random()*2*pi
        loose=wave*(.4+rng.random()*1.8)
        last=None
        for i,(p,n,b) in enumerate(points):
            t=i/(len(points)-1)
            tangent=coords[min(i+1,len(coords)-1)]-coords[max(0,i-1)]
            side=tangent.cross(n).normalized()
            if last is not None and last.dot(side)<0:side.negate()
            last=side
            scale=(.018+.982*sin(pi*t)**.64)*(1-.42*t)
            scale*=1+.11*sin(11*t+curl)
            start=len(verts)
            for j,light in enumerate((.68,.92,1.08,.91,1.04,.94,.72)):
                x=j/3-1
                lift=(.52-.68*x*x)*scale-.095
                lift+=loose*(.65+.55*sin(10*t+curl))*t*3
                if isinstance(b,dict):lift+=.12*scale
                sweep=loose*4*sin(t*8+curl)*t
                verts.append(coords[i]+w*(side*(x*scale+sweep)+n*lift))
                tone.append(light*value*(.77+.26*sin(t*pi)+.046*sin(12*t+curl)))
                bind.append(b)
                if i and j:
                    v=start+j
                    faces.append((v-8,v-7,v,v-1))
    if key in ('ProfMcGonagall','madamepomfrey'):
        # Exposed hair between forehead and headwear only.
        for sign in (-1,1):
            for i in range(16):
                u=(i+.5)/16
                points=[]
                for j in range(19):
                    t=j/18
                    a=(1.04+u*.32+t*.46 if key=='ProfMcGonagall' else .045+u*.97+t*.26)
                    z=top-(.029 if key=='ProfMcGonagall' else .007)-(.046+u*.102)*t
                    n=Vector((cos(a),sign*sin(a),0))
                    base=Vector((origin[0],0,z))
                    p,_,_,_=hit(n,base)
                    if p is None or (p-base).length>.172 or (p-base).length<.08:continue
                    if points and (p-points[-1][0]).length>.038:break
                    points.append((p,n,head.name))
                lock(points,width)
    else:
        count=46 if key=='Hagrid' else 34 if key!='ProfSnape' else 18
        for sign in (-1,1):
            for i in range(count):
                u=(i+rng.random()*.75)/count
                angle=limit+(pi-limit)*u
                phase=rng.random()*6.28
                start={'ProfFlitwick':.89,'Filch':.66,'ProfSprout':1.21}.get(key,.12)+rng.random()*.24
                end=low+rng.uniform(.003,.044)+max(0,1-u*3)*(.125 if key in ('ProfLockhart','LuciousMalfoy','Filch') else .031)
                points=[]
                for j in range(32):
                    t=j/31
                    a=angle+wave*sin(t*10+phase)*sin(t*pi)+.1*(t-.6)
                    if key=='ProfLockhart':a+=sign*.54*(1-t)**2
                    if key=='LuciousMalfoy':a+=.35*t*t*(1-u)
                    d=Vector((cos(a),sign*sin(a),0))
                    theta=start+(pi/2-start)*min(1,t/.57)
                    n=d*sin(theta)+Vector((0,0,cos(theta)))
                    base=center.copy()
                    if t>.57:base.z+=(end-center.z)*(t-.57)/.43
                    p,_,_,_=hit(n,base)
                    if p is None:continue
                    if points and (points[-1][0]-p).length>.082:break
                    points.append((p,n,head.name))
                lock(points,width*rng.uniform(.68,1.27))
    # Directional sweep at the parting.
    if key in ('ProfLockhart','LuciousMalfoy','ProfDumbledore','dumbledore','Hagrid','Filch'):
        for i in range(22):
            f=(i-10.5)/11
            points=[]
            for j in range(20):
                t=j/19
                a=(.66 if key not in ('Filch','LuciousMalfoy') else .43)-t*1.61
                y=.67*f
                if key=='ProfLockhart':y+=.38*sin(t*pi)-.22
                if 'umbledore' in key or key=='Hagrid':y*=.68+t*1.2
                n=Vector((sin(a),y,cos(a))).normalized()
                p,_,_,_=hit(n,center)
                if p is not None:points.append((p,n,head.name))
            lock(points,width*.86)
    # Continue down the back, following the animated hair underneath.
    if key in ('ProfDumbledore','dumbledore','Filch','Hagrid'):
        back=Vector((-1,0,0))
        for i in range(42):
            u=(i-20.5)/21
            span={'Hagrid':.426,'Filch':.119}.get(key,.155)
            phase=rng.random()*6
            start=top-.13-rng.random()*.106
            end={'Hagrid':2.394,'Filch':1.844}.get(key,1.32)+rng.random()*.12+u*u*.155
            points=[]
            for j in range(46):
                t=j/45
                y=origin[1]*(1-t)+span*(u*(1-.32*t*t)+.069*sin(10*t+phase))
                z=start+(end-start)*t
                p,normal,idx,_=hit(back,Vector((.04,y,z)))
                if p is None or p.x>-.035:continue
                if points and (points[-1][0]-p).length>.088:break
                polygon=m.polygons[idx]
                weights={}
                for index in polygon.vertices:
                    vertex=m.vertices[index]
                    factor=1/max(.001,(vertex.co-p).length)
                    for g in vertex.groups:
                        name=o.vertex_groups[g.group].name
                        if g.weight>0:weights[name]=weights.get(name,0)+factor*g.weight
                points.append((p,back,{name:v/sum(weights.values()) for name,v in weights.items()}))
            # Blend the neck transition across neighbouring guide samples.
            for _ in range(3):
                softened=[]
                for j,(p,n,row) in enumerate(points):
                    samples=points[max(0,j-2):j+3]
                    blend={}
                    for _,_,weights in samples:
                        for name,v in weights.items():blend[name]=blend.get(name,0)+v/len(samples)
                    softened.append((p,n,blend))
                points=softened
            lock(points,width*rng.uniform(.65,1.18))
    # Short overlapping waves on the chin. Transfer weights from the underlying
    # beard to keep the tips with the moving chest and jaw.
    beards={'ProfDumbledore':(2.30,1.61,.113),'dumbledore':(2.24,1.59,.139),
            'Hagrid':(2.55,2.31,.171),'ProfFlitwick':(.944,.829,.116)}
    beard_start=len(faces)
    if key in beards:
        upper,lower,radius=beards[key]
        forward=Vector((1,0,0))
        for i in range(16):
            f=(i-7.5)/7.5
            phase=rng.random()*6.28
            start=upper-rng.random()*(upper-lower)*.24
            end=lower+(upper-lower)*(.28*f*f+.18*rng.random())
            points=[]
            for j in range(21):
                t=j/20
                y=radius*(f*(1-.29*t)+.065*sin(10*t+phase))
                p,n,idx,_=hit(forward,Vector((0,y,start+(end-start)*t)))
                if p is None or p.x<.07 or (points and (points[-1][0]-p).length>.074):break
                weights={}
                for vi in m.polygons[idx].vertices:
                    v=m.vertices[vi]
                    for g in v.groups:
                        label=o.vertex_groups[g.group].name
                        weights[label]=weights.get(label,0)+g.weight/max(.001,(v.co-p).length)
                points.append((p,forward,{k:w/sum(weights.values()) for k,w in weights.items()}))
            lock(points,width*rng.uniform(.28,.57))
    beard_end=len(faces)
    if key=='ProfSnape':
        # A dense underlayer joins the existing long animated locs to the scalp.
        for i in range(42):
            angle=1.4+3.48*i/41
            phase=rng.random()*6
            points=[]
            for j in range(28):
                t=j/27
                a=angle+.05*sin(phase+t*5)
                n=Vector((cos(a),sin(a),.48*(1-t))).normalized()
                ring=.76+.31*sin(t*2.3)
                p=Vector((.012+.202*cos(a)*ring,.152*sin(a)*ring,2.421-.317*t))
                points.append((p,n,head.name))
            lock(points,.019)
    assert faces,key
    data=bpy.data.meshes.new(key+' Hair')
    data.from_pydata(verts,[],faces);data.update()
    obj=bpy.data.objects.new(data.name,data);obj.parent=o.parent
    bpy.context.scene.collection.objects.link(obj)
    obj['piece']='hair'
    mat=bpy.data.materials.new(key+' Locks')
    rgb=bytes.fromhex(hexcolor)
    mat.diffuse_color=(*[(c/255)**2.2 for c in rgb],1)
    mat.roughness=.78
    mat['slot']='hair_'+hexcolor
    data.materials.append(mat)
    if beard_end>beard_start:
        # Sample each lock at its footprint, retaining the original beard's
        # painted greys and shadows instead of the scalp's solid colour.
        for material in m.materials:data.materials.append(material)
        src=m.uv_layers.active.data
        dst=data.uv_layers.new(name='Beard').data
        dst.foreach_set('uv',[0.0]*(2*len(dst)))
        for index in range(beard_start,beard_end):
            f=data.polygons[index]
            p,n,idx,_=tree.find_nearest(f.center)
            face=m.polygons[idx]
            f.material_index=1+face.material_index
            co=[m.vertices[i].co for i in face.vertices[:3]]
            uv=[Vector((*src[i].uv,0)) for i in face.loop_indices[:3]]
            for l in f.loop_indices:
                point=data.vertices[data.loops[l].vertex_index].co
                sample=barycentric_transform(p.lerp(point,.45),*co,*uv)
                dst[l].uv=sample.xy
    for p in data.polygons:p.use_smooth=True
    data.attributes.new('Detail','FLOAT','POINT').data.foreach_set('value',tone)
    for i,b in enumerate(bind):
        row={b:1} if isinstance(b,str) else b
        for name,v in row.items():
            group=obj.vertex_groups.get(name) or obj.vertex_groups.new(name=name)
            group.add([i],v/sum(row.values()),'REPLACE')
    obj.modifiers.new('Head','ARMATURE').object=o.parent
    return obj
