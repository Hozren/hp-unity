"""Build editable student fittings from the current V16 robe and bake campaign meshes."""
import bpy,bmesh,sys,struct,math,json
from mathutils import Vector
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from roster import *
sys.path.insert(0,str(ROOT/'Art'))
from eyewear import spectacles,STAFF,STORY
import hp2_school_robes as school
import skirt_fit as tailor
import groom
import neck
import portrait
sys.path.insert(0,str(ROOT/'Art/HarryStudio'))
import robe_v16
styles=json.loads(Path(__file__).with_name('fittings.json').read_text())
bpy.data.texts.load(str(Path(tailor.__file__)),internal=True)

C=bpy.context
src=C.scene
master=src.objects['V7 • Robe']
rig=master.parent
out=ROOT/'Unity/Assets/Scripts/Player/Resources/School'
verify='--verify-catalog' in sys.argv
if verify:
    from tempfile import TemporaryDirectory
    scratch=TemporaryDirectory()
    out=Path(scratch.name)
out.mkdir(exist_ok=True)
gallery=bpy.data.scenes.new("School • Uniforms")
gallery.world=src.world
special=bpy.data.scenes.new("School • Story and sport")
special.world=src.world
catalog=[]

def crop(o,keep):
    m=o.data
    bm=bmesh.new()
    bm.from_mesh(m)
    bmesh.ops.delete(bm,geom=[f for f in bm.faces if not keep(m.polygons[f.index])],context='FACES')
    bm.to_mesh(m)
    bm.free()
    m.update()

def smooth(o,level=1):
    for p in o.data.polygons:p.use_smooth=True
    if level:
        mod=o.modifiers.new('Soft silhouette','SUBSURF')
        mod.levels=mod.render_levels=level
        mod.uv_smooth='PRESERVE_BOUNDARIES'
    o.data.update()

def meshcopy(source,scene,target):
    o=source.copy()
    o.data=source.data.copy()
    scene.collection.objects.link(o)
    o.parent=target
    o.name=target.name+' • '+source.name.split('•')[-1].strip()
    for mod in o.modifiers:
        if mod.type=='ARMATURE':mod.object=target
    return o

def anchor(parent,name):
    return parent.data.bones['bip01 '+name].head_local.copy()

def fit_piece(o,old,target,kind,ratio,width):
    names={b.name.lower():b.name for b in target.data.bones}
    for g in list(o.vertex_groups):
        name=g.name.lower()
        if name in names:
            g.name=names[name]
            continue
        parent=rig.data.bones.get(g.name)
        while parent and parent.name.lower() not in names:parent=parent.parent
        dest=names[parent.name.lower()] if parent else names['bip01 pelvis']
        fallback=o.vertex_groups.get(dest) or o.vertex_groups.new(name=dest)
        for v in o.data.vertices:
            for w in v.groups:
                if w.group==g.index:
                    fallback.add([v.index],w.weight,'ADD')
                    break
        o.vertex_groups.remove(g)
    if o.data.shape_keys:
        # Keep the hem parameter in the master. Each student is fitted at rest.
        o.shape_key_clear()
    neck=anchor(target,'Neck')-anchor(rig,'Neck')*ratio
    pel=anchor(target,'Pelvis')-anchor(rig,'Pelvis')*ratio
    for v,sv in zip(o.data.vertices,old.data.vertices):
        p=sv.co.copy()
        x,y,z=p
        side='L ' if y<0 else 'R '
        shift=pel.lerp(neck,max(0,min(1,(z-1.03)/.64)))
        q=p*ratio+shift*max(0,min(1,z/.93))
        q.y*=width
        q.x+=x*(width-1)*ratio*.72
        if kind in ('hand','shoe'):
            joint=side+('Hand' if kind=='hand' else 'Foot')
            a=rig.data.bones['bip01 '+joint]
            b=target.data.bones[names[a.name.lower()]]
            rotate=b.matrix_local.to_quaternion() @ a.matrix_local.to_quaternion().inverted()
            q=b.head_local+rotate @ ((p-a.head_local)*ratio)
        if kind=='trousers':
            t=min(1,max(0,(1-z)/.87))
            foot=anchor(target,side+'Foot')
            q=q.lerp((p-anchor(rig,side+'Foot'))*ratio+foot,t)
        if kind=='robe' and 910<=sv.index<1486:
            # Sleeve follows the bent arm. Blend into the yoke across the armhole.
            left=sv.index<1198
            s='L ' if left else 'R '
            base=910 if left else 1198
            ring=(sv.index-base)//32
            points=[s+'Hand',s+'Forearm',s+'UpperArm']
            arm=min(1,max(0,(1.335-z)/.27))
            up=min(1,max(0,(z-1.335)/.23))
            delta=Vector()
            for n,w in zip(points,[arm,1-arm-up,up]):
                delta+=(anchor(target,n)-anchor(rig,n)*ratio)*w
            sleeve=p*ratio+delta
            blend=1 if ring<7 else (.32 if ring==7 else .71)
            q=q.lerp(sleeve,blend)
        v.co=q
    o.data.update()
    o['part']=kind

def head_and_hands(o):
    neck=bone(o,'Neck').head_local.z
    head=bone(o,'Head')
    ids={b.name for b in [head,*head.children_recursive]}
    def influence(v,names):
        return sum(w.weight for w in v.groups if o.vertex_groups[w.group].name in names)
    keep={v.index for v in o.data.vertices if influence(v,ids)>.29 or
          (v.co.z>neck-.043 and abs(v.co.y)<.18)}
    # Sample the original hand atlas so that all complexion overrides carry over.
    hand=bone(o,'L Hand')
    group={b.name for b in [hand,*hand.children_recursive]}
    faces=[f for f in o.data.polygons if all(influence(o.data.vertices[i],group)>.5 for i in f.vertices)]
    f=max(faces,key=lambda p:p.area) if faces else max(o.data.polygons,key=lambda p:p.center.z)
    uv=sum((o.data.uv_layers.active.data[i].uv for i in f.loop_indices),Vector((0,0)))/len(f.vertices)
    skin=(f.material_index,uv.copy())
    crop(o,lambda f:all(v in keep for v in f.vertices))
    o['part']='head'
    smooth(o)
    return skin

def uniform(key,o):
    target=o.parent
    ratio=bone(o,'Neck').head_local.z/anchor(rig,'Neck').z
    width={'Goyle':1.26,'Crabbe':1.28,'HagridYoung':1.34,'Percy':.95,'Draco':.96}.get(key,1)
    skin=head_and_hands(o)
    fitted=school.fit(gallery,target,master)
    fitted['House']=UNIFORM[key]+1
    fitted['Hood']=False
    pieces=[o]
    for part in [fitted,*list(fitted.children)]:
        kind=part.name.split(' • ')[-1]
        source={'Robe':'Robe','Hood up':'Hood up','Hood down':'Hood down','Crest':'Crest'}[kind]
        fit_piece(part,src.objects['V7 • '+source],target,kind.lower(),ratio,width)
        if source=='Robe' and key in ('TomRiddle','TomRiddleSepia','Crabbe','Goyle','FredWeasley','GeorgeWeasley'):
            # The diary gait reaches further backwards. The broad uniforms need
            # less rotation at the centre where the hem bridges the two legs.
            diary=key.startswith('TomRiddle')
            broad=key in ('Goyle','Crabbe')
            extra=.084 if diary else (.035 if broad else .022)
            for v in part.data.vertices[:385]:
                p=v.co
                p.x-=extra*ratio*robe_v16.smooth((.85-p.z/ratio)/.52)*robe_v16.smooth(-p.x/ratio/.25)
                robe_v16.bind(part,v,.43 if diary else (.105 if broad else .29),ratio)
            part.data.update()
        if source!='Hood up':pieces.append(part)
    school.refresh(fitted)
    for name,kind in [('Sweater','knit'),('Harry','trousers'),('Hand L','hand'),('Hand R','hand'),
                      ('Oxford L','shoe'),('Oxford R','shoe')]:
        if key in styles and kind=='trousers':continue
        original=src.objects['V4 • '+name]
        piece=meshcopy(original,gallery,target)
        fit_piece(piece,original,target,kind,ratio,width)
        if kind=='trousers':
            crop(piece,lambda f:f.material_index==2 and f.center.z<1.19*ratio)
            assert len(piece.data.polygons)>50,key
        if kind=='shoe':
            mod=piece.modifiers.new('Crowd detail','DECIMATE')
            mod.ratio=.13
            if key in styles:piece['finish']='oxford'
        if kind=='hand':
            piece['skin_slot']=skin[0]
            piece['skin_uv']=list(skin[1])
        pieces.append(piece)
    pieces.extend(neck.fit(o,next(p for p in pieces if p['part']=='knit'),skin,width))
    if key in styles:
        tailor.configure(fitted,styles[key])
        pieces.extend(tailor.rebuild(fitted))
    return pieces

def surface(o,tri,layer,j):
    kind=o['part']
    mat=tri.material_index
    uv=layer.data[j].uv.copy() if layer else Vector((.5,.5))
    if kind=='spectacles':return o.data.materials[mat]['slot'],uv
    if kind in ('head','story','locks'):return str(mat),uv
    if kind in ('hand','neck'):return str(o['skin_slot']),Vector(o['skin_uv'])
    if kind=='collar':return 'collar',uv
    if kind=='shoe':return (o.get('finish','leather') if mat<2 else 'sole'),uv
    if kind=='trousers':return 'twill',uv
    if kind=='skirt':return ('skirt','hem')[mat],uv
    if kind.startswith('sock '):return ('tights','rib','trim')[mat],uv

    if kind=='knit':return ('collar' if mat==2 else 'knit'),uv
    if kind=='crest':return 'crest',uv
    return ('trim' if mat==1 else 'wool'),uv*2.35

def write(key,pieces):
    target=pieces[0].parent
    names=[b.name for b in target.data.bones]
    verts={}
    slots={}
    restore=[]
    for o in pieces:
        for mod in o.modifiers:
            if mod.type in ('ARMATURE','SOLIDIFY','SUBSURF'):
                restore.append((mod,mod.show_viewport))
                if mod.type=='SUBSURF':
                    mod.levels=1
                    if o['part'] in ('hand','hood down'):mod.show_viewport=False
                else:mod.show_viewport=False
    C.view_layer.update()
    dg=C.evaluated_depsgraph_get()
    for o in pieces:
        m=o.evaluated_get(dg).data
        m.calc_loop_triangles()
        layer=m.uv_layers.get('Weave') or m.uv_layers.active
        shade=m.attributes.get('StudioTone') or m.attributes.get('ClothShade')
        skin=[]
        for v in m.vertices:
            weights=sorted(((g.weight,names.index(o.vertex_groups[g.group].name)) for g in v.groups if g.weight>0),reverse=True)[:4]
            total=sum(w for w,_ in weights)
            assert total>0,(key,o.name,v.index)
            weights+=[(0,0)]*(4-len(weights))
            skin.append((*[i for _,i in weights],*[w/total for w,_ in weights]))
        for tri in m.loop_triangles:
            if o['part']=='knit' and abs(tri.center.y)>.15*anchor(target,'Neck').z/1.69:continue
            for j in tri.loops:
                v=m.vertices[m.loops[j].vertex_index]
                slot,(u,t)=surface(o,tri,layer,j)
                # Package textures use top-left UV origin in the campaign.
                if slot.isdecimal():t=1-t
                x,y,z=v.co
                nx,ny,nz=v.normal
                value=shade.data[v.index].value if shade and (shade.name=='StudioTone' or slot in ('wool','skirt','hem') or (key=='hermione' and o['part'].startswith('sock'))) else 1
                if slot=='knit' and tri.material_index==0:
                    # Broad chevrons survive the mip chain at conversation distance.
                    value*=1+.145*math.cos(47*z+42*abs(y))+.045*math.cos(102*y)
                block=struct.pack('<8f4H5f',y,z,x,ny,nz,nx,u,t,*skin[v.index],value)
                slots.setdefault(slot,[]).append(verts.setdefault(block,len(verts)))
    for mod,enabled in restore:mod.show_viewport=enabled
    assert len(verts)<65536
    with (out/(mesh(key)+'.bytes')).open('wb') as f:
        def num(n):f.write(struct.pack('<i',n))
        def string(s):
            b=s.encode()
            assert len(b)<128
            f.write(bytes([len(b)])+b)
        f.write(b'SC12')
        num(UNIFORM.get(key,-1))
        num(len(names))
        for n in names:string(n)
        num(len(verts))
        f.writelines(verts.keys())
        num(len(slots))
        for label,indices in slots.items():
            string(label)
            num(len(indices))
            f.write(struct.pack('<%dH'%len(indices),*indices))
    item=dict(mesh=mesh(key),house=UNIFORM.get(key,-1),vertices=len(verts),triangles=sum(map(len,slots.values()))//3,slots=list(slots))
    print(item,flush=True)
    catalog.append(item)

assert Path(bpy.data.filepath).name=='Harry_HD_v16.blend'
assert master.get('SchoolCut')==16, 'Expected the finished V16 robe'
for key in [*UNIFORM,*SPECIAL]:
    scene=gallery if key in UNIFORM else special
    C.window.scene=scene
    o=hp2_import.import_mesh(C,mesh(key))
    if key in UNIFORM:pieces=uniform(key,o)
    else:
        o['part']='story'
        smooth(o)
        pieces=[o]
        if key in STORY:pieces.append(spectacles(o,key))
    if key=='hermione':
        portrait.refine(o)
    for piece in pieces:groom.finish(piece)
    pieces.append(groom.groom(o,key))
    if key=='hermione':
        portrait.finish(pieces)
    write(key,pieces)
    # Match the exported knit opening in Blender while keeping editable sleeves.
    for piece in pieces:
        if piece['part']=='knit':
            group=piece.vertex_groups.new(name='Visible knit')
            group.add([v.index for v in piece.data.vertices if abs(v.co.y)<=.15*anchor(o.parent,'Neck').z/1.69],1,'REPLACE')
            piece.modifiers.new('Under robe','MASK').vertex_group=group.name
    i=list(UNIFORM if key in UNIFORM else SPECIAL).index(key)
    o.parent.location=(i//6*3.4,(i%6-2.5)*2.6,0)
C.window.scene=gallery
with (out/'Fabrics.bytes').open('wb') as f:
    for path in [ROOT/'Art/HarryStudio/poly_wool_herringbone_diff_2k.jpg',ROOT/'Art/HarryStudio/knitted_fleece_diff_2k.jpg',
                 ROOT/'Art/HarryStudio/Gryffindor_gold.png',*[ROOT/'tools/crest_assets'/(s+'.png') for s in ('slytherin','hufflepuff','ravenclaw')]]:
        b=path.read_bytes()
        f.write(struct.pack('<i',len(b))+b)
catalog_file=Path(__file__).with_name('catalog.json')
if verify:
    expected=json.loads(catalog_file.read_text())
    assert len(catalog)==len(expected)==37
    for actual,stored in zip(catalog,expected):
        # Export splits vertices at UV and normal seams. Check triangle and
        # material counts exactly and report changes to the vertex buffer.
        delta=actual['vertices']-stored['vertices']
        if delta:print('Vertex delta',actual['mesh'],delta)
        assert abs(delta)<=stored['vertices']*.01,actual
        assert actual==dict(stored,vertices=actual['vertices']),actual
    assert all((out/(item['mesh']+'.bytes')).stat().st_size>0 for item in catalog)
    scratch.cleanup()
    print('PASS V16 student catalog',len(catalog))
else:
    catalog_file.write_text(json.dumps(catalog,indent=2)+'\n')
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(Path(__file__).with_name('Students.blend')),compress=True,relative_remap=False)
