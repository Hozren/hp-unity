"""Loft each last from foot and toe landmarks. Dimensions are fractions of sole length."""
from math import sin,cos,tau,exp
import bpy
from mathutils import Vector
from roster import joint,WOMEN

def finish(label,rgb):
    name='Faculty • '+label
    mat=bpy.data.materials.get(name)
    if not mat:
        mat=bpy.data.materials.new(name)
        mat.diffuse_color=(*rgb,1)
        mat.roughness=.38 if label!='rubber' else .7
        mat['finish']=label
    return mat

def shoe(o,key,side,cut):
    woman=key in WOMEN
    big=key=='Hagrid'
    boot=key in ('Filch','ProfDumbledore','dumbledore')
    calf=joint(o,side+' Calf')
    shin=[]
    ankle=joint(o,side+' Foot')
    toe=joint(o,side+' Toe0')
    a=ankle.head_local
    d=toe.head_local-a
    d.z=0
    length=max(.272,min(.79,d.length*1.36+(.068 if woman else .073)))
    if big:length=.74
    if key=='ProfFlitwick':length=.273
    if key=='Filch':length=.39
    if 'dumbledore' in key.lower():length=.433
    width=.176 if woman else (.285 if big else .21)
    ex=d.normalized()
    ey=Vector((-ex.y,ex.x,0))
    centre=Vector((a.x,a.y,0))
    verts=[];faces=[];ids=[];flex=[];local=[]
    def point(x,y,z):
        weight=0
        if boot or woman:
            weight=max(0,min(1,(z*length-a.z*.83)/.103))*min(1,max(0,(.43-x)/.18))
            offset=(calf.head_local-a)*((z*length-a.z)/(calf.head_local.z-a.z))
            x+=offset.dot(ex)*weight/length
            y+=offset.dot(ey)*weight/length
        shin.append(weight)
        local.append((x,y,z))
        verts.append(centre+(ex*x+ey*y+Vector((0,0,z)))*length)
        flex.append(min(1,max(0,(x-d.length/length+.08)/.22))*.86)
        return len(verts)-1
    def quad(indices,mat):
        faces.append(indices);ids.append(mat)
    def join(rings,mat):
        for a1,b1 in zip(rings,rings[1:]):
            for i in range(len(a1)):
                j=(i+1)%len(a1)
                quad([a1[i],a1[j],b1[j],b1[i]],mat)
    def ring(cx,rx,ry,z):
        result=[]
        for j in range(40):
            b=tau*j/40
            u=cos(b);v=sin(b)
            x=cx+rx*(1 if u>0 else -1)*abs(u)**.82
            y=ry*(1 if v>0 else -1)*abs(v)**.85
            if rx>.3:y*=1-.18*exp(-((x-.18)/.16)**2)+.05*sin(x*5)
            result.append(point(x,y,z(x) if callable(z) else z))
        return result
    def stack(rows,mat):
        rings=[ring(*p) for p in rows]
        join(rings,mat)
        quad(rings[0][::-1],mat);quad(rings[-1],mat)
    def cord(path,r,mat):
        rings=[]
        for i,p in enumerate(path):
            direction=(Vector(path[min(i+1,len(path)-1)])-Vector(path[max(0,i-1)])).normalized()
            axis=direction.orthogonal().normalized()
            second=direction.cross(axis)
            rings.append([point(*(Vector(p)+r*(axis*cos(tau*j/6)+second*sin(tau*j/6)))) for j in range(6)])
        join(rings,mat)
    rise=.173 if woman else .059
    def arch(x):return rise*min(1,max(0,(.425-x)/.34))+.026*max(0,(x-.6)/.2)**2
    if woman:
        stack([(-.07,.066,.064,.003),(-.07,.069,.067,.021)],1)
        stack([(-.07,.066,.064,.021),(-.072,.066,.064,.065),
               (-.066,.079,.077,.135),(-.051,.119,.105,.184),(-.038,.14,.125,.207)],0)
    else:
        stack([(-.027,.162,width*.74,.002),(-.027,.17,width*.79,.023),
           (-.025,.18,width*.83,rise+.025)],1)
    stack([(.29,.49,width,lambda x:.005+arch(x)),(.29,.5,width*1.04,lambda x:.028+arch(x)),
           (.29,.5,width*1.04,lambda x:(.036 if woman else .06)+arch(x))],1)
    if woman:
        stack([(.29,.5,width*1.035,lambda x:.036+arch(x)),(.29,.5,width*1.035,lambda x:.044+arch(x))],2)
    else:
        stack([(.29,.503,width*1.05,lambda x:.06+arch(x)),(.29,.502,width*1.05,lambda x:.074+arch(x))],2)
    rows=[(.29,.49,width,lambda x:.071+arch(x)),(.29,.49,width,lambda x:.129+arch(x)),
          (.28,.481,width*.97,lambda x:.187+arch(x)),(.264,.451,width*.925,lambda x:.22+arch(x)),
          (.189,.371,width*.90,lambda x:.245+arch(x)),(.115,.285,width*.89,.30+rise*.6),
          (.048,.218,width*.89,.344+rise*.7)]
    top=max(.385,cut/length+.052)
    if woman:
        # A low topline around a foot in a stocking. The opening runs to the toe box.
        def edge(x):
            return .115+arch(x)+.119*exp(-((x+.155)/.135)**2)+.081*exp(-((x-.49)/.18)**2)
        upper=[ring(.29,.497,width,lambda x:.042+arch(x)),
               ring(.29,.493,width,lambda x:.088+arch(x)),
               ring(.278,.478,width*.975,lambda x:.12+arch(x)+.031*exp(-((x-.61)/.19)**2)),
               ring(.241,.435,width*.94,lambda x:edge(x)+.025),
               ring(.184,.369,width*.89,lambda x:edge(x)+.041),
               ring(.155,.33,width*.84,lambda x:edge(x)+.035),
               ring(.155,.324,width*.79,lambda x:edge(x)+.024)]
        join(upper,0)
        # The foot narrows continuously towards the ankle.
        high={'ProfSprout':.52,'madamepomfrey':.51,'ProfMcGonagall':.38}[key]/length
        stack([(.17,.337,.141,lambda x:edge(x)-.025),
               (.153,.324,.143,lambda x:edge(x)+.012),
               (.137,.307,.142,lambda x:edge(x)+.039),
               (.103,.249,.132,lambda x:.428-.41*x),
               (.052,.19,.12,.43),(.012,.136,.112,.489),
               (0,.123,.111,.565),(.005,.129,.119,.67),
               (.01,.162,.143,high*.84),(.017,.169,.15,high)],4)
    elif boot:
        # Bell-shaped shaft follows the calf. Paired creases compress at the ankle.
        top=(.556 if key=='Filch' else .514)/length
        rows=rows[:6]+[(.063,.237,width*.89,.368),(.017,.202,.19,.414)]
        rows.extend([(.013,.218,.206,.449),(.008,.192,.19,.476),
                     (.012,.204,.201,.512),(.006,.189,.181,.544),
                     (.005,.191,.186,.61),(.002,.216,.202,top*.66),
                     (0,.242,.222,top*.83),(0,.237,.222,top-.11),(0,.232,.219,top)])
        stack(rows,0)
        stack([(0,.241,.227,top-.108),(0,.252,.236,top-.098),
               (0,.254,.24,top+.001),(0,.243,.229,top+.012)],0)
        for z in (top-.09,top-.007):
            stack([(0,.255,.241,z),(0,.255,.241,z+.009)],2)
        for sign in (-1,1):
            cord([(0,sign*y,z) for _,_,y,z in rows[8:]],.006,2)
    else:
        rows.extend([(.02,.202,width*.88,.384),(.008,.19,width*.9,top),(.008,.202,width*.93,top+.023)])
        stack(rows,0)
    # Snap stitching and straps to the actual upper instead of a fixed height.
    from mathutils.bvhtree import BVHTree
    last=BVHTree.FromPolygons(local,faces)
    def lift(x,y,h=.005):
        pt=last.ray_cast((x,y,2),(0,0,-1))[0]
        return (x,y,pt.z+h if pt else .22)
    if woman:
        # Small brass ornament on the toe, clear of the open instep.
        for sign in (-1,1):
            cord([lift(.555+.028*sin(tau*j/24),sign*(.04+.039*cos(tau*j/24)),.004)
                  for j in range(25)],.0055,3)
    elif not boot:
        for row in range(4):
            for i in (-1,1):
                x=.239+row*.051+i*.007
                cord([lift(x,y*width/10,.006) for y in range(-7,8)],.008,1)
            for s in (-1,1):
                cord([lift(x+.012*cos(tau*j/12),s*width*.68+.012*sin(tau*j/12),.004) for j in range(13)],.0036,2)
        cord([lift(.528+.032*y*y,width*y,.002) for y in [i/10 for i in range(-9,10)]],.005,2)
    if boot:
        cord([lift(.53+.046*y*y,width*y,.003) for y in [j/10 for j in range(-8,9)]],.004,2)
    for s in (() if woman or boot else (-1,1)):
        cord([lift(x,width*s*y,.002) for x,y in [(.22,.80),(.31,.79),(.39,.8),(.45,.85),(.505,.84)]],.004,2)
    name=key+' • '+('Court shoe ' if woman else 'Tall boot ' if boot else 'Laced boot ')+side
    m=bpy.data.meshes.new(name)
    m.from_pydata(verts,[],faces)
    obj=bpy.data.objects.new(name,m)
    bpy.context.scene.collection.objects.link(obj)
    obj.parent=o.parent
    obj['piece']='shoe'
    obj['length']=length
    obj['style']='pump' if woman else 'boot' if boot else 'lace'
    obj['rise']=rise
    if boot:obj['shaft']=top*length
    leather='oxblood' if key in ('ProfLockhart','ProfSprout') else 'hide' if big or key=='Filch' or 'dumbledore' in key.lower() else 'black'
    for label,color in [(leather,(.063,.037,.023) if leather!='black' else (.023,.019,.021)),
                        ('rubber',(.011,.008,.007)),('welt',(.099,.057,.038)),('brass',(.52,.31,.097)),('stocking',(.047,.039,.041))]:
        m.materials.append(finish(label,color))
    for f,i in zip(m.polygons,ids):
        f.material_index=i;f.use_smooth=len(f.vertices)==4
    groups=[obj.vertex_groups.new(name=b.name) for b in (ankle,toe)]
    if boot or woman:groups.append(obj.vertex_groups.new(name=calf.name))
    for i,t in enumerate(flex):
        t*=1-shin[i]
        groups[0].add([i],max(0,1-t-shin[i]),'REPLACE')
        if shin[i]:groups[2].add([i],shin[i],'REPLACE')
        if t:groups[1].add([i],t,'REPLACE')
    obj.modifiers.new('Foot roll','ARMATURE').object=o.parent
    m.update()
    return obj
