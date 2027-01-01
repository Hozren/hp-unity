"""Mirrored parametric hands in the game's wrist / finger frames."""
from math import cos,sin,tau
import bpy,bmesh
from mathutils import Vector
from roster import joint,WOMEN

# Display-space tones for the small solid-colour regions of the new geometry.
SKIN={'ProfSnape':(.429,.286,.22),'ProfSprout':(.29,.32,.16),'Filch':(.73,.51,.37),
      'Hagrid':(.88,.61,.46),'LuciousMalfoy':(.95,.797,.665),
      'ProfFlitwick':(.85,.63,.50),'ProfMcGonagall':(.925,.735,.65)}
def tag_hands(o,k):
    m=o.data
    attr=m.attributes.new('OldHands','INT','FACE')
    ids=set()
    for side in 'LR':
        h=joint(o,side+' Hand')
        for b in [h,*h.children_recursive]:
            if b==h or 'finger' in b.name.lower():ids.add(o.vertex_groups[b.name].index)
    influence=[sum(g.weight for g in v.groups if g.group in ids) for v in m.vertices]
    finger_ids={i for i in ids if 'finger' in o.vertex_groups[i].name.lower()}
    tips={v.index for v in m.vertices if any(g.group in finger_ids and g.weight>.18 for g in v.groups)}
    for p in m.polygons:
        if k=='Filch' and p.material_index==3:continue
        amount=sum(influence[i] for i in p.vertices)/len(p.vertices)
        attr.data[p.index].value=int(amount>.54 or (k in ('LuciousMalfoy','ProfLockhart') and any(i in tips for i in p.vertices)))

def material(key,nails):
    label=key+(' • Nail' if nails else ' • Palm')
    mat=bpy.data.materials.get(label)
    if not mat:
        mat=bpy.data.materials.new(label)
        color=SKIN.get(key,(.92,.709,.551))
        if nails:color=tuple(.7*c+.3*t for c,t in zip(color,(1,.78,.71)))
        mat.diffuse_color=(*[v**2.2 for v in color],1)
        mat['rgb']=list(color)
        mat.roughness=.44 if nails else .69
    return mat

def hand(o,k,s):
    h=joint(o,s+' Hand')
    root=h.head_local.copy()
    thumb=joint(o,s+' Finger0')
    index=joint(o,s+' Finger1')
    middle=o.parent.data.bones.get('bip01 '+s+' Finger2') or index
    axis=(index.head_local+middle.head_local)*.5-root
    length=axis.length*{'ProfSnape':.84,'ProfLockhart':.87,'ProfMcGonagall':.94,'LuciousMalfoy':.94}.get(k,1.)
    axial=axis.normalized()
    radial=thumb.head_local-root
    radial=(radial-axial*radial.dot(axial)).normalized()
    inward=axial.cross(radial)*(-1 if s=='L' else 1)
    breadth=1.14 if k=='Hagrid' else .94 if k in WOMEN else 1.
    glove=k=='ProfSprout'
    verts=[];faces=[];indices=[];weights=[];tones=[];digits=[]
    def add(p,w,val):
        verts.append(root+length*(axial*p.x+radial*p.y*breadth+inward*p.z))
        weights.append(w);tones.append(val)
        return len(verts)-1
    X=Vector((1,0,0));Y=Vector((0,1,0));Z=Vector((0,0,1))
    def face(row,mat=0):
        faces.append(row);indices.append(mat)
    # A common quad grid around the wrist, four metacarpals and thenar pad.
    # Each socket shares its web edges with the adjacent fingers.
    grid={}
    sections=[(-.45,.19,.15),(-.31,.22,.16),(-.17,.245,.17),(-.06,.256,.168),
              (.03,.26,.161),(.12,.272,.167),(.22,.293,.177),(.34,.317,.182),
              (.46,.343,.179),(.57,.363,.169),(.675,.383,.153),(.76,.394,.143),
              (.845,.399,.131),(.914,.395,.116),(.99,.388,.096)]
    tight=k in ('ProfLockhart','LuciousMalfoy','ProfMcGonagall')
    for i,(t,w,r) in enumerate(sections):
        if tight and t<0:
            w*=1+.62*t
            r*=1+.55*t
            t*=.34 if k=='ProfMcGonagall' else .49
        f=min(.92,max(0,-t*1.85))
        bind={h.name:1-f,h.parent.name:f}
        c=X*t
        if t<0:
            back=(h.parent.head_local-root).normalized()*(-t)
            c=c.lerp(Vector((back.dot(axial),back.dot(radial),back.dot(inward))),.28 if tight else .9)
        for j in range(17):
            for q in range(5):
                if j not in (0,16) and q not in (0,4) and not (i==14 and j%4==0):continue
                if j==16 and 5<i<9 and q not in (0,4):continue
                a=(j-8)/8
                b=(q-2)/2
                dist=min(1,max(0,(t-.26)*1.42))
                knuckle=-cos(tau*j/4)
                y=w*a*(1-(.095-.066*dist)*b*b)
                z=r*b*(1-(.39-.19*dist)*a*a)
                z+=a*a*.048*dist+.03*a*(1-dist)
                z-=max(0,-b)*(.008+.014*dist)*knuckle*dist
                z+=max(0,b)*(.055*(1-abs(t-.39))*(1-abs(a-.54))-.018)*sin(max(t,0)*3.14)
                x=dist**2*(.052*a-.094*a*a+.015*knuckle)
                tone=.88+.105*min(1,max(0,t*4))-.05*b
                tone+=dist*(.043*knuckle-.041*a*a)
                if i==14 and j%4==0:tone*=.85
                grid[i,j,q]=add(c+Vector((x,y,z)),bind,tone)
    for i in range(14):
        for j in range(16):
            for q in (0,4):
                face([grid[i,j,q],grid[i,j+1,q],grid[i+1,j+1,q],grid[i+1,j,q]])
        for j in (0,16):
            if j==16 and 5<=i<9:continue
            for q in range(4):
                face([grid[i,j,q],grid[i,j,q+1],grid[i+1,j,q+1],grid[i+1,j,q]])
    def perimeter(point,width):
        return ([point(width,q) for q in range(2,4)]+[point(j,4) for j in range(width,0,-1)]
               +[point(0,q) for q in range(4,0,-1)]+[point(j,0) for j in range(width)]
               +[point(width,q) for q in range(2)])
    face(perimeter(lambda j,q:grid[0,j,q],16))
    def digit(socket,base,extent,radius,spread,bend,bone,is_thumb=False):
        chain=[bone]
        while len(chain)<3:
            nxt=next((c for c in chain[-1].children if 'finger' in c.name.lower()),None)
            if not nxt:break
            chain.append(nxt)
        first=len(verts)
        prev=socket
        center=Vector(base)
        last=0
        for t,f,tone in [(.055,1.04,.88),(.115,1.01,.97),(.2,.97,1),(.31,.90,.99),
                         (.36,.93,.98),(.402,.979,1.01),(.425,.962,.94),(.45,.945,.98),
                         (.51,.875,1),(.62,.807,1),(.675,.828,.99),(.70,.851,.95),
                         (.72,.831,.98),(.76,.786,1),(.79,.775,.96),(.815,.78,1),
                         (.845,.789,1),(.9,.777,1),(.934,.722,1),(.955,.636,1),
                         (.975,.502,1),(.99,.327,.97),(1,.108,.96)]:
            def direction(p):
                a=spread*(1-p*.36)
                angle=bend*(.12+.21*p+.61*min(1,max(0,(p-.32)*5.6))+.39*min(1,max(0,(p-.64)*6)))
                along=X*cos(a)+Y*sin(a)
                return along*cos(angle)+Z*sin(angle),Y*cos(a)-X*sin(a),Z*cos(angle)-along*sin(angle)
            center+=direction((t+last)*.5)[0]*(extent*(t-last))
            last=t
            _,u,v=direction(t)
            strength=.78 if k=='Filch' else .49 if is_thumb else .42
            amt=strength*min(1,t*3)
            w={h.name:1-amt}
            phase=max(0,min(len(chain)-1,(t-.18)*2.05))
            for i,bonepart in enumerate(chain):
                w[bonepart.name]=amt*max(0,1-abs(i-phase))
            row=[]
            for j in range(16):
                a=tau*j/16
                side,depth=cos(a),sin(a)
                pad=1+.12*max(0,depth)*sin(t*3.14)**2
                if is_thumb and t<.36:pad+=.34*(1-t/.36)
                nail=not glove and .79<=t<=.955 and 10<=j<=14
                shift=0
                if nail:
                    # Curve both cuticle and free edge within the skin grid.
                    edge=abs(j-12)/2
                    side*=.84 if t in (.79,.955) else .96
                    depth=depth*.62-.39
                    shift={.79:.029,.815:.016,.845:.004,.9:-.003,.934:-.008,.955:-.016}[t]*edge**3
                shade=tone*(1-.069*depth-.065*side**2)
                if t in (.425,.70) and depth>0:shade*=.83
                row.append(add(center+direction(t)[0]*(extent*shift)+radius*f*(side*u+depth*pad*v),w,shade))
            for j in range(16):
                a=(j+1)%16
                plate=not glove and .79<t<=.955 and 10<=j<14
                face([prev[j],prev[a],row[a],row[j]],int(plate))
            prev=row
        face(prev)
        digits.append((first,len(verts)))
    grip=.67 if k=='Filch' else .26 if k=='Hagrid' else .16 if k in ('ProfMcGonagall','madamepomfrey','LuciousMalfoy') else .19
    for d,(y,x,span,r,splay,curl,bone) in enumerate([
            (.298,.977,.804,.095,.046,.28,index),(.101,1.,.868,.098,.006,.365,middle),
            (-.101,.969,.812,.091,-.025,.44,middle),(-.293,.899,.656,.079,-.069,.535,middle)]):
        socket=perimeter(lambda j,q:grid[14,12-4*d+j,q],4)
        digit(socket,(x,y,.01+abs(y)*.102),span,r,splay,curl+grip,bone)
    socket=perimeter(lambda j,q:grid[9-j,16,q],4)
    digit(socket,(.386,.306,.061),.731,.121,.639,.68+grip*.51,thumb,True)
    # Relax the junctions without softening fingertip silhouettes.
    neighbors=[set() for _ in verts]
    for poly in faces:
        for a,b in zip(poly,poly[1:]+poly[:1]):
            neighbors[a].add(b);neighbors[b].add(a)
    smooth=set(grid.values())
    for start,end in digits:smooth.update(range(start,start+48))
    for step in range(5):
        updated={i:verts[i].lerp(sum((verts[j] for j in neighbors[i]),Vector())/len(neighbors[i]),.46) for i in smooth}
        for i,p in updated.items():verts[i]=p
    name=k+' • Hand '+s
    m=bpy.data.meshes.new(name);m.from_pydata(verts,[],faces)
    obj=bpy.data.objects.new(name,m);obj.parent=o.parent
    bpy.context.scene.collection.objects.link(obj)
    obj['piece']='hand';obj['finger_ranges']=[i for pair in digits for i in pair]
    m.materials.append(material(k,False));m.materials.append(material(k,True))
    for f,i in zip(m.polygons,indices):f.material_index=i;f.use_smooth=True
    m.attributes.new('Detail','FLOAT','POINT').data.foreach_set('value',tones)
    for j,w in enumerate(weights):
        for b,v in w.items():
            if v>0:
                g=obj.vertex_groups.get(b) or obj.vertex_groups.new(name=b)
                g.add([j],v,'REPLACE')
    bm=bmesh.new();bm.from_mesh(m)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(m);bm.free();m.update()
    obj.modifiers.new('Gesture','ARMATURE').object=o.parent
    return obj
