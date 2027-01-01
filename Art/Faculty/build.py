"""Prepare the eleven adult rigs as editable layers and independent SC12 buffers."""
import bpy,bmesh,sys,json,struct,math
from pathlib import Path
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).resolve().parent))
from roster import *
sys.path.insert(0,str(ROOT/'Art'))
from eyewear import spectacles,STAFF,STORY
from shoes import shoe
from hair import hair
from hands import hand,tag_hands

here=Path(__file__).resolve().parent
out=ROOT/'Unity/Assets/Scripts/Player/Resources/Faculty'
out.mkdir(exist_ok=True)
C=bpy.context
bpy.ops.wm.read_factory_settings(use_empty=True)
C.scene.name='Faculty'
catalog=[]
def remove(o,kill):
    bm=bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.delete(bm,geom=[p for p in bm.faces if p.index in kill],context='FACES')
    bm.to_mesh(o.data);bm.free()
    o.data.update()

def clone(o,suffix):
    c=o.copy();c.data=o.data.copy();c.name=o.name+' • '+suffix
    C.scene.collection.objects.link(c)
    return c

def prepare(k,o):
    hip=joint(o,'Pelvis').head_local
    neck=joint(o,'Neck').head_local
    cut=joint(o,'L Foot').head_local.z*1.23
    if k=='Hagrid':cut=.33
    if k=='Filch':cut=.498
    if k in ('ProfDumbledore','dumbledore'):cut=.305
    if k=='ProfFlitwick':cut=.106
    if k=='ProfSnape':cut=.165
    if k=='ProfSprout':cut=.435
    if k=='madamepomfrey':cut=.401
    m=o.data
    tag_hands(o,k)
    # Tag original footwear by material and connected shell before subdivision.
    leg=set()
    if k in ('ProfSnape','madamepomfrey'):
        bm=bmesh.new();bm.from_mesh(m);bm.faces.ensure_lookup_table()
        stack=[bm.faces[i] for i in ((16,17) if k=='ProfSnape' else (368,369))]
        while stack:
            f=stack.pop()
            if f.index in leg:continue
            leg.add(f.index)
            for v in f.verts:stack.extend(v.link_faces)
        bm.free()
    def lower(f):
        if k=='ProfMcGonagall':return False
        if k in ('ProfSnape','madamepomfrey'):return f.index in leg
        if k in ('ProfLockhart','LuciousMalfoy'):return f.center.x>-.27 and abs(f.center.y)<.30
        return f.material_index==(1 if k in ('ProfFlitwick','Hagrid','madamepomfrey') else 0)
    mask=m.attributes.new('Ankle','INT','FACE')
    for p in m.polygons:mask.data[p.index].value=int(lower(p))
    # Coincident reversed triangles are legacy back faces, not separate panels.
    # Subdivision across both creates pinched stars on the tails and sleeves.
    seen={};duplicates=set()
    for face in m.polygons:
        coords=tuple(sorted(tuple(round(t,4) for t in m.vertices[i].co) for i in face.vertices))
        v=face.center-hip
        v.z=0
        score=face.normal.dot(v)
        if coords in seen:
            old,idx=seen[coords]
            if old>=score:
                duplicates.add(face.index)
                continue
            duplicates.add(idx)
        seen[coords]=(score,face.index)
    if duplicates:remove(o,duplicates)
    sub=o.modifiers.new('Cutting grid','SUBSURF')
    sub.levels=2;sub.uv_smooth='PRESERVE_BOUNDARIES'
    # Partial smoothing keeps angular features, buttons and facial UV landmarks.
    sub.subdivision_type='SIMPLE'
    C.view_layer.update()
    def sample():return bpy.data.meshes.new_from_object(o.evaluated_get(C.evaluated_depsgraph_get()),preserve_all_data_layers=True,depsgraph=C.evaluated_depsgraph_get())
    o.modifiers[0].show_viewport=False
    C.view_layer.update()
    simple=sample()
    sub.subdivision_type='CATMULL_CLARK'
    C.view_layer.update()
    rounded=sample()
    assert len(simple.vertices)==len(rounded.vertices)
    for v,w in zip(simple.vertices,rounded.vertices):
        alpha=.44 if v.co.z>neck.z else .72
        v.co=v.co.lerp(w.co,alpha)
    o.modifiers.remove(sub);o.modifiers[0].show_viewport=True
    o.data=m=simple
    m.update()
    mask=m.attributes['Ankle']
    kill={f.index for f in m.polygons if f.center.z<cut and mask.data[f.index].value}
    if k=='ProfMcGonagall':
        for v in m.vertices:v.co.z+=.114*max(0,1-v.co.z/.6)
    else:
        assert kill,k
        # Tuck the final row of trousers into the fitted collar.
        edge={i for f in m.polygons if f.index in kill for i in f.vertices}
        for i in edge:
            v=m.vertices[i]
            a=min((joint(o,s+' Foot').head_local for s in ('L','R')),key=lambda p:abs(v.co.y-p.y))
            v.co.x=a.x+(v.co.x-a.x)*.48
            v.co.y=a.y+(v.co.y-a.y)*.62
            v.co.z=cut*.92
        for v in m.vertices:
            if v.index not in edge and v.co.z<cut*1.45 and abs(v.co.y-hip.y)<.33 and k not in WOMEN:
                a=min((joint(o,s+' Foot').head_local for s in ('L','R')),key=lambda p:abs(v.co.y-p.y))
                if (v.co.xy-a.xy).length<.18:
                    v.co.xy=a.xy+(v.co.xy-a.xy)*.82
    kill.update(f.index for f in m.polygons if m.attributes['OldHands'].data[f.index].value)
    remove(o,kill)
    # Cover the original ankle patch with the stocking instead of the old boot.
    if k in WOMEN and k!='ProfMcGonagall':
        cut=joint(o,'L Foot').head_local.z*1.23
    m=o.data
    o['piece']='clothes'
    groom=hair(o,k)
    def outer(f):
        x,y,z=f.center
        y-=hip.y
        if z>neck.z*1.002 or (k=='Filch' and f.material_index==3):return False
        if abs(y)>.23*neck.z and z<hip.z*.87 and k!='Hagrid':return False
        if z<hip.z*.86:
            if k=='Hagrid':return False
            if k in ('ProfDumbledore','dumbledore'):return f.material_index==2
            if k=='ProfMcGonagall':return True
            if k=='ProfSprout':return f.material_index==1
            if k=='Filch':return f.material_index==1
            if k=='ProfFlitwick':return f.material_index==0
            if k=='madamepomfrey':return z>.32
            if k=='ProfSnape':return x<hip.x-.125 or abs(y)>.274
            return x<hip.x-.142 or abs(y)>.273
        # Leave inset waistcoats, apron, shirt fronts and hands on the inner rig.
        gap={'Hagrid':.115,'ProfLockhart':.19,'madamepomfrey':.23,'ProfSprout':.05}.get(k,.135)
        if x>hip.x and abs(y)<gap*hip.z:return False
        if abs(y)>.71*hip.z and z<neck.z*.88:return False
        if k=='Hagrid' and abs(y)>.58:return False
        return True
    ids={p.index for p in m.polygons if outer(p)}
    robe=clone(o,'Outerwear')
    robe['piece']='robe'
    remove(robe,set(range(len(m.polygons)))-ids)
    # Separate the outer cut from the shirt. The matching lining below it
    # bridges irregular edges and flexes with the same bone weights.
    lining=clone(robe,'Lining')
    lining['piece']='lining'
    remove(o,ids)
    for p in lining.data.polygons:p.use_smooth=True
    # Ease out the shell by 4–8 mm.
    cloth=robe.data
    cloth.update()
    normals=[v.normal.copy() for v in cloth.vertices]
    for v,n in zip(cloth.vertices,normals):
        p=v.co
        fall=max(0,min(1,(hip.z-p.z)/hip.z))
        angle=math.atan2(p.y-hip.y,p.x-hip.x)
        ease=.004+(.002+.002*math.cos(14*angle+.75*math.sin(3*p.z)))*fall
        v.co+=n*ease
    cloth.update()
    for p in cloth.polygons:p.use_smooth=True
    mod=robe.modifiers.new('Finished edges','SOLIDIFY')
    mod.thickness=.002;mod.offset=-1
    for p in m.polygons:p.use_smooth=True
    return [o,robe,lining,shoe(o,k,'L',cut),shoe(o,k,'R',cut),hand(o,k,'L'),hand(o,k,'R'),groom]

def export(k,parts):
    bones=[b.name for b in parts[0].parent.data.bones]
    verts={};slots={}
    for obj in parts:
        m=obj.data;m.calc_loop_triangles()
        uv=m.uv_layers.active
        kind=obj['piece']
        tone=m.attributes.get('Detail')
        if kind in ('robe','lining','clothes'):
            tone=m.attributes.new('Detail','FLOAT','POINT')
            neck=joint(parts[0],'Neck').head_local
            for v in m.vertices:
                x,y,z=v.co-neck
                angle=math.atan2(y,x)
                if z<0:
                    fold=math.sin(15*angle+1.2*math.sin(z*5)+.3*math.sin(y*27))
                    shade=.98+.087*fold+.034*math.cos(z*25+y*12)
                else:
                    shade=1-.078*math.exp(-((z-.034)/.049)**2)
                    if abs(y)>.12 or x<0:shade+=.062*math.sin(23*angle+14*z)
                tone.data[v.index].value=shade
        weights=[]
        for v in m.vertices:
            w=sorted([(g.weight,bones.index(obj.vertex_groups[g.group].name)) for g in v.groups if g.weight>0],reverse=True)[:4]
            total=sum(a for a,b in w)
            assert total>0
            w.extend([(0,0)]*(4-len(w)))
            weights.append((*[b for a,b in w],*[a/total for a,b in w]))
        for tri in m.loop_triangles:
            label=str(tri.material_index)
            if kind=='robe':label='coat'+label
            if kind=='lining':label='lining'+label
            if kind=='shoe':label=m.materials[tri.material_index]['finish']
            if kind=='hair':label=str(tri.material_index-1) if tri.material_index else m.materials[0]['slot']
            if kind=='spectacles':label=m.materials[tri.material_index]['slot']
            if kind=='hand':
                rgb=m.materials[tri.material_index]['rgb']
                label=('nail_' if tri.material_index else 'skin_')+''.join('%02x'%round(c*255) for c in rgb)
            for j in tri.loops:
                v=m.vertices[m.loops[j].vertex_index]
                x,y,z=v.co
                normal=tri.normal if kind=='shoe' and not m.polygons[tri.polygon_index].use_smooth else v.normal
                nx,ny,nz=normal
                u,t=uv.data[j].uv if uv else (0,0)
                shade=tone.data[v.index].value if tone else 1
                block=struct.pack('<8f4H5f',y,z,x,ny,nz,nx,u,1-t,*weights[v.index],shade)
                slots.setdefault(label,[]).append(verts.setdefault(block,len(verts)))
    assert len(verts)<65536,(k,len(verts))
    with (out/(mesh(k)+'.bytes')).open('wb') as f:
        def num(n):f.write(struct.pack('<i',n))
        def string(s):
            b=s.encode();assert len(b)<128
            f.write(bytes([len(b)])+b)
        f.write(b'SC12');num(-1);num(len(bones))
        for b in bones:string(b)
        num(len(verts));f.writelines(verts.keys())
        num(len(slots))
        for key,ii in slots.items():
            string(key);num(len(ii));f.write(struct.pack('<%dH'%len(ii),*ii))
    record=dict(mesh=mesh(k),vertices=len(verts),slots=list(slots),woman=k in WOMEN)
    print(record,flush=True);catalog.append(record)
for i,k in enumerate(NAMES):
    o=hp2_import.import_mesh(C,mesh(k))
    if k=='ProfSnape':
        for atlas_index,mat in enumerate(o.data.materials):
            path=here/'Snape'/('Skins.skProfSnapeTex%d.png'%atlas_index)
            image=bpy.data.images.load(str(path))
            image.pack()
            next(n for n in mat.node_tree.nodes if n.type=='TEX_IMAGE').image=image
            (out/('Snape%d.bytes'%atlas_index)).write_bytes(path.read_bytes())
    specs=spectacles(o,k) if k in STAFF else None
    parts=prepare(k,o)
    if specs:parts.append(specs)
    export(k,parts)
    o.parent.location=(i//4*3.7,i%4*3.5,0)
    o.parent.hide_set(True)
(here/'catalog.json').write_text(json.dumps(catalog,indent=2)+'\n')
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(here/'Faculty.blend'),compress=True)
