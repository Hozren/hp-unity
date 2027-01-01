"""Blend the throat into the jaw pivot and seat a folded shirt band under it."""
from math import sin,cos,tau
from mathutils import Vector
import bpy

def fit(head,knit,skin,width):
    arm=head.parent
    neck=arm.data.bones['bip01 Neck'].head_local
    jaw=arm.data.bones['bip01 Head'].head_local
    scale=neck.z/1.69
    breadth=scale*(1+.50*(width-1))
    # Tuck the legacy throat fan into the bridge. Keep the animated mandible
    # and the hair out of this operation.
    for v in head.data.vertices:
        x,y,z=(v.co-neck)/scale
        if 0<x<.095 and abs(y)<.045 and z<.044 and any(
                head.vertex_groups[g.group].name=='bip01 Head' and g.weight>.8 for g in v.groups):
            # Recess the tip of the old throat beneath the chin, leaving
            # jaw_bone and the mouth controls in their original positions.
            v.co.x=neck.x+scale*.014
            v.co.z=max(v.co.z,jaw.z)
        if -.075<z<.05 and -.08<x<.105 and abs(y)<.084 and any(
                head.vertex_groups[g.group].name in ('bip01 Spine2','bip01 Neck') and g.weight>.5 for g in v.groups):
            v.co.x=neck.x+scale*(.008+.31*x)
            v.co.y*=.5
    head.data.update()
    result=[]
    # Base and top bury inside the torso and the head. The central rings turn
    # gradually with the neck, independently of the original facial rig.
    for kind,rows in [('neck',[
        (-.056,.052,.0,.0),(-.022,.063,.15,0),(.005,.063,.42,.04),
        (.021,.060,.54,.21),(.038,.061,.42,.42),
        ((jaw.z-neck.z)/scale+.016,.074,.22,.76),
        ((jaw.z-neck.z)/scale+.046,.082,0,1)]),
        ('collar',[(-.058,.076,0,0),(-.018,.098,0,0),(.012,.090,.12,0),
                   (.016,.087,.16,0),(.015,.079,.16,0),(.007,.076,.13,0),(-.026,.073,0,0)])]:
        verts=[];faces=[];shade=[]
        band=kind=='collar'
        for j,(h,r,n,a) in enumerate(rows):
            for i in range(32):
                t=tau*i/32
                front=max(0,cos(t))
                x=(jaw.x-neck.x)*a+scale*(.013+.005*front)
                z=h-(.023*front**9 if band else 0)
                verts.append(neck+Vector((x+r*scale*cos(t),breadth*r*sin(t),scale*z)))
                shade.append((.74+.14*front-.16*(j>=4) if band else .82+.10*front-.22*a))
                if j:
                    k=32*j+i
                    l=32*j+(i+1)%32
                    faces.append((k-32,l-32,l,k))
        m=bpy.data.meshes.new(arm.name+' • '+kind)
        m.from_pydata(verts,[],faces)
        obj=bpy.data.objects.new(m.name,m)
        head.users_collection[0].objects.link(obj)
        obj.parent=arm
        obj['part']=kind
        obj.modifiers.new('Skin','ARMATURE').object=arm
        if band:m.materials.append(knit.data.materials[2])
        else:
            obj['skin_slot']=skin[0]
            obj['skin_uv']=list(skin[1])
            m.materials.append(head.data.materials[skin[0]])
        uv=m.uv_layers.new(name='Weave')
        for p in m.polygons:
            p.use_smooth=True
            for l in p.loop_indices:uv.data[l].uv=(.5,.5) if band else skin[1]
        m.attributes.new('StudioTone','FLOAT','POINT').data.foreach_set('value',shade)
        for j,(_,_,n,a) in enumerate(rows):
            for key,w in [('Spine2',1-n-a),('Neck',n),('Head',a)]:
                if w<=1e-5:continue
                name='bip01 '+key
                group=obj.vertex_groups.get(name) or obj.vertex_groups.new(name=name)
                group.add(list(range(j*32,j*32+32)),w,'REPLACE')
        m.update()
        result.append(obj)
    return result
