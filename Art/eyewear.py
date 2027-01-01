"""Fitted wire spectacles. Local axes run forward, across and up."""
from math import sin,cos,tau
import bpy,bmesh
from mathutils import Vector as V

STAFF={'ProfDumbledore','dumbledore','ProfMcGonagall'}
STORY={'HarGin','HarryAsGoyle','HarryDiary','HarryIsGoyle','HarryToGoyle','harryquid','LockHarry','moaningmyrtle'}

def spectacles(o,key):
    adult=key in STAFF
    half=key in ('ProfDumbledore','dumbledore')
    oval=key=='ProfMcGonagall'
    hero=key=='Harry'
    root='glasses'
    if hero:
        center=V((.228,0,1.852))
        reach=.13
        end=.037
    else:
        # Recover the front and hinge locations before subdividing the host.
        m=o.data
        groups={g.index for g in o.vertex_groups if 'glass' in g.name.lower()}
        points=sorted([v for v in m.vertices if any(g.group in groups and g.weight>.01 for g in v.groups)],key=lambda v:v.co.x)
        assert len(points)==8,key
        front=points[-4:]
        center=sum((v.co for v in front),V())*.25
        center.x=max(v.co.x for v in front)+.006
        rear=points[:4]
        reach=max(abs(v.co.y-center.y) for v in rear)
        end=sum(v.co.x for v in rear)*.25
        ids={v.index for v in points}
        bm=bmesh.new();bm.from_mesh(m)
        bmesh.ops.delete(bm,geom=[v for v in bm.verts if v.index in ids],context='VERTS')
        bm.to_mesh(m);bm.free();m.update()
        if key=='HarryIsGoyle':root='glass_root'
    if key in ('HarryDiary','moaningmyrtle'):
        center.x-=.018
        center.z+=.005
    if oval:
        center.x-=.018
        center.z+=.021
    if half:
        center.x-=.009
        if key=='ProfDumbledore':center.z+=.011
    radius=.041 if half else .0405 if oval else .0445*reach/.13
    if key=='HarryDiary':radius*=.89
    space=radius+(.013 if adult else .012)
    tube=.00215 if half else .00245 if oval else .0031
    slot='gilt' if half else 'bronze' if oval else 'graphite'
    points=[];weights=[];faces=[];slots=[]
    def put(p,side=0,mix=0):
        points.append(p)
        w={root:1}
        if key=='HarryIsGoyle' and mix:
            bone='glass_02' if side>0 else 'glass_04'
            w={root:1-mix,bone:mix}
        weights.append(w)
        return len(points)-1
    def face(ids,glass=False):
        faces.append(ids);slots.append(int(glass))
    def wire(path,r,closed=False,side=0):
        rings=[]
        normal=None
        for j,p in enumerate(path):
            direction=(path[(j+1)%len(path) if closed else min(len(path)-1,j+1)]-path[j-1 if closed else max(j-1,0)]).normalized()
            if normal is None:normal=direction.orthogonal().normalized()
            normal=(normal-direction*normal.dot(direction)).normalized()
            cross=direction.cross(normal)
            width=r if isinstance(r,float) else r[j]
            rings.append([put(p+width*(normal*cos(tau*i/8)+cross*sin(tau*i/8)),side,j/(len(path)-1) if side else 0) for i in range(8)])
        if closed:rings.append(rings[0])
        for one,two in zip(rings,rings[1:]):
            for j in range(8):face((one[j-1],one[j],two[j],two[j-1]))
        if not closed:face(rings[0][::-1]);face(rings[-1])
    def pos(x,y,z):
        return center+V((x-.005*(y/.106)**2+(.12 if adult else .04)*z,y,z))
    for side in (-1,1):
        def rim(j,k=1):
            a=tau*j/64
            y=space+radius*cos(a)*k
            z=radius*sin(a)*k
            if half:z*=.1 if z>=0 else .64
            elif oval:z=z*.57+.004*cos(a)*k
            return pos(.003*(1-k*k),side*y,z)
        wire([rim(j) for j in range(64)],tube,True)
        middle=put(rim(0,0))
        last=None
        for k in (.18,.38,.58,.78,.985):
            row=[put(rim(j,k)) for j in range(64)]
            for j in range(64):
                poly=[middle,row[j-1],row[j]] if last is None else [last[j-1],row[j-1],row[j],last[j]]
                face(poly if side>0 else poly[::-1],True)
            last=row
        h=rim(0)
        wire([h+V((0,side*.012*i/5,0)) for i in range(6)],.0043)
        path=[]
        for j in range(26):
            t=j/25
            path.append(h+V(((end-h.x)*t,side*(.009+(reach-space-radius-.009)*(1-(1-t)**4)),
                            (.025 if adult else .012)*sin(t*2.05)-.028*max(0,(t-.72)/.28)**2)))
        wire(path,.00245 if adult else .003,side=side)
        wire([pos(-.003-.009*t,side*(space-radius+.002),-.003-.011*t) for t in (0,.25,.5,.75,1)],.0026)
    wire([pos(.003*(1-u*u),(space-radius)*u,.007*(1-u*u)) for u in [i/10 for i in range(-10,11)]],tube*1.13)
    m=bpy.data.meshes.new(key+' Spectacles')
    m.from_pydata(points,[],faces);m.update()
    obj=bpy.data.objects.new(m.name,m);obj.parent=o.parent
    bpy.context.scene.collection.objects.link(obj)
    obj['piece']=obj['part']='spectacles'
    for label,rgb in [(slot,{'gilt':(.65,.39,.09),'bronze':(.13,.078,.039),'graphite':(.016,.012,.011)}[slot]),('lens',(.72,.85,.95))]:
        mat=bpy.data.materials.new('Optics '+label)
        mat['slot']=label;mat.use_nodes=True
        bs=mat.node_tree.nodes.get('Principled BSDF')
        bs.inputs['Base Color'].default_value=(*rgb,1)
        bs.inputs['Roughness'].default_value=.18
        bs.inputs['Metallic'].default_value=.75 if label!='lens' else 0
        alpha=.075 if label=='lens' else .44 if key=='moaningmyrtle' else 1
        if alpha<1:
            mat.surface_render_method='BLENDED'
            bs.inputs['Alpha'].default_value=alpha
        mat.diffuse_color=(*rgb,alpha)
        m.materials.append(mat)
    for p,i in zip(m.polygons,slots):p.material_index=i;p.use_smooth=True
    for i,row in enumerate(weights):
        for name,w in row.items():
            if w>0:(obj.vertex_groups.get(name) or obj.vertex_groups.new(name=name)).add([i],w,'REPLACE')
    obj.modifiers.new('Frame','ARMATURE').object=o.parent
    return obj
