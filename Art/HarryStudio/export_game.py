"""Bake the V12 fitting pose as weighted triangle buffers, retaining original bone names."""
import bpy,struct,math,sys
from pathlib import Path

root=Path(__file__).resolve().parent
dst=root.parents[1]/'Unity/Assets/Scripts/Player/Resources/HarryStudio.bytes'
ctx=bpy.context
version=Path(bpy.data.filepath).stem
assert version in ('Harry_HD_v12','Harry_HD_v13','Harry_HD_v14','Harry_HD_v15','Harry_HD_v16')
save_source='--save-hair-source' in sys.argv
assert not save_source or version=='Harry_HD_v12'
mods=[];tufts={}
s=ctx.scene
if version in ('Harry_HD_v15','Harry_HD_v16'):
    s.objects['V4 • Harry'].data.shape_keys.key_blocks['Game lid rest'].value=1
robe=s.objects['V7 • Robe']
robe['House']=1
robe['Hood']=False
robe.update_tag()
ctx.view_layer.update()
dg=ctx.evaluated_depsgraph_get()
bones=[b.name for b in robe.parent.data.bones]
palette=[]
def material(mat):
    name=mat.name
    if mat.get('heritage_knit'):return ('skins.skharrytex1.png',(1.12,.98,.93),1)
    if name.startswith('Hair tufts'):return ('skins.skharrytex0.png',(.96,.96,.96),1)
    if mat.get('slot')=='lens':return ('glass',(1,1,1),0)
    if mat.get('slot')=='graphite':
        color=(35,29,27)
        if color not in palette:palette.append(color)
        return ('metal',(1,1,1),palette.index(color))
    if 'Face' in name:return ('skins.skharrytex2.png',(1,1,1),1)
    if 'Hair' in name or 'Twill' in name:return ('skins.skharrytex0.png',(1,1,1),1)
    if 'crest' in name:return ('Gryffindor_gold.png',(1,1,1),1)
    if 'knit' in name or 'merino' in name or 'Ivory' in name:
        color=(1.65,1.55,1.43) if 'Ivory' in name else ((1.35,.36,.32) if 'knit' in name else (1.03,.24,.22))
        return ('knitted_fleece_diff_2k.jpg',color,1)
    if 'wool' in name or 'trim' in name or 'satin' in name:
        color=(1.24,.18,.24) if 'trim' in name else ((.29,.24,.31) if 'satin' in name else (.30,.33,.39))
        if version=='Harry_HD_v16':
            color=(.94,.215,.25) if 'trim' in name else ((.23,.19,.24) if 'satin' in name else (.34,.37,.425))
            return ('school16_wool.jpg',color,2.35)
        return ('poly_wool_herringbone_diff_2k.jpg',color,3.8)
    shader=next(n for n in mat.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
    color=tuple(round(max(.0,v)**(1/2.2)*255) for v in shader.inputs[0].default_value[:3])
    if color not in palette:palette.append(color)
    kind='solid'
    if 'Crystal' in name:kind='glass'
    if 'Graphite' in name or 'Eyelets' in name:kind='metal'
    if 'Burnished' in name or 'Toe and quarters' in name:kind='leather'
    if 'Chestnut' in name:kind='locks'
    return (kind,(1,1,1),palette.index(color))

verts={}
parts={}
for o in s.objects:
    if o.type!='MESH' or not o.visible_get():continue
    # One subdivision level for gameplay. Keep the garment thickness and crease loops.
    for mod in o.modifiers:
        if mod.type in ('SUBSURF','ARMATURE'):mods.append((o,mod.name,mod.show_viewport,getattr(mod,'levels',0)))
        if mod.type=='SUBSURF':mod.levels=1
        if mod.type=='ARMATURE':mod.show_viewport=False
ctx.view_layer.update()
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform
from mathutils import Vector
# Keep the same atlas, tangent surface and finish across scalp and tufts.
scalp=[]
for o in s.objects:
    if o.type!='MESH' or not o.visible_get():continue
    m=o.evaluated_get(dg).data
    m.calc_loop_triangles()
    for tri in m.loop_triangles:
        if 'Hair' not in m.materials[tri.material_index].name or o.get('ProjectedLocks'):continue
        scalp_mat=m.materials[tri.material_index].original
        co=[m.vertices[i].co.copy() for i in tri.vertices]
        uv=[Vector((*m.uv_layers.active.data[i].uv,0)) for i in tri.loops]
        normals=[m.vertices[i].normal.copy() for i in tri.vertices]
        scalp.append((co,uv,normals))
assert scalp
tree=BVHTree.FromPolygons([v for co,_,_ in scalp for v in co],[(3*i,3*i+1,3*i+2) for i in range(len(scalp))],all_triangles=True)
for o in s.objects:
    if o.type!='MESH' or not o.visible_get():continue
    m=o.evaluated_get(dg).data
    m.calc_loop_triangles()
    layer=m.uv_layers.get('Weave') or m.uv_layers.active
    mats=[material(a) for a in m.materials]
    shade=m.attributes.get('StudioTone') or m.attributes.get('ClothShade')
    skin=[]
    for v in m.vertices:
        groups=sorted(((g.weight,bones.index(o.vertex_groups[g.group].name)) for g in v.groups if g.weight>0),reverse=True)[:4]
        total=sum(w for w,_ in groups)
        assert total>0,(o.name,v.index)
        groups+=[(0,0)]*(4-len(groups))
        skin.append((*[i for _,i in groups],*[w/total for w,_ in groups]))
    for tri in m.loop_triangles:
        # The opaque robe covers the knit sleeves. Their deformation otherwise
        # penetrates the outer sleeve during the climb and spell poses.
        if o.name=='V4 • Sweater' and abs(tri.center.y)>.148:continue
        tex,color,scale=mats[tri.material_index]
        tuft=tex=='locks'
        if tuft:tex,color='skins.skharrytex0.png',(.96,.96,.96)
        indices=parts.setdefault((tex,color),[])
        for j in tri.loops:
            v=m.vertices[m.loops[j].vertex_index]
            x,y,z=v.co
            nx,ny,nz=v.normal
            if tuft:
                p,_,idx,_=tree.find_nearest(v.co)
                co,uv,normals=scalp[idx]
                u,t,_=barycentric_transform(p,*co,*uv)
                normal=barycentric_transform(p,*co,*normals).normalized()
                nx,ny,nz=normal.lerp(v.normal,.23).normalized()
                x,y,z=v.co.lerp(p,.30)
                if save_source:tufts.setdefault(o,{})[v.index]=((x,y,z),(u,t),(nx,ny,nz))
            elif o.get('ProjectedLocks'):
                nx,ny,nz=m.corner_normals[j].vector
                u,t=layer.data[j].uv
            elif '.' not in tex:u,t=(scale+.5)/64,.5
            else:u,t=layer.data[j].uv*scale
            tone=shade.data[v.index].value if shade and (shade.name=='StudioTone' or 'wool' in m.materials[tri.material_index].name) else 1
            key=struct.pack('<8f4B5f',y,z,x,ny,nz,nx,u,t,*skin[v.index],tone)
            indices.append(verts.setdefault(key,len(verts)))
    print(o.name,len(m.loop_triangles))
assert len(bones)<256 and len(palette)<=64
import io
with io.BytesIO() as f:
    def num(v):f.write(struct.pack('<i',v))
    def string(v):
        b=v.encode()
        assert len(b)<128
        f.write(bytes([len(b)])+b)
    f.write(b'HP11')
    num(len(bones))
    for b in bones:string(b)
    num(len(verts))
    f.writelines(verts.keys())
    num(len(parts))
    for (tex,color),ids in parts.items():
        string(tex)
        f.write(struct.pack('<3f',*color))
        num(len(ids))
        f.write(struct.pack('<%di'%len(ids),*ids))
    f.write(bytes(c for rgb in palette for c in rgb).ljust(192,b'\0'))
    images=sorted({name for name,_ in parts if '.' in name})
    num(len(images))
    for name in images:
        string(name)
        data=(root/('poly_wool_herringbone_diff_2k.jpg' if name=='school16_wool.jpg' else name)).read_bytes()
        num(len(data))
        f.write(data)
    payload=f.getvalue()
if save_source:
    assert len(tufts)==3 and dst.read_bytes()==payload
    mat=scalp_mat.copy()
    mat.name='Hair tufts'
    blocks={}
    for o,samples in tufts.items():
        m=bpy.data.meshes.new_from_object(o.evaluated_get(dg),preserve_all_data_layers=True,depsgraph=dg)
        assert len(m.vertices)==len(samples)
        m.materials.clear();m.materials.append(mat)
        uv=m.uv_layers.active or m.uv_layers.new(name='Scalp')
        for v in m.vertices:v.co=samples[v.index][0]
        for loop in m.loops:uv.data[loop.index].uv=samples[loop.vertex_index][1]
        for p in m.polygons:p.use_smooth=True
        m.update()
        m.normals_split_custom_set_from_vertices([samples[i][2] for i in range(len(samples))])
        blocks[o]=m
    for o,name,show,levels in mods:
        mod=o.modifiers[name]
        mod.show_viewport=show
        if mod.type=='SUBSURF':mod.levels=levels
    for o,m in blocks.items():
        for mod in list(o.modifiers):
            if mod.type!='ARMATURE':o.modifiers.remove(mod)
        o.data=m;o['ProjectedLocks']=True
    bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=str(root/'Harry_HD_v13.blend'),compress=True)
elif '--verify-hair-source' in sys.argv:
    assert version=='Harry_HD_v13'
    assert sum(bool(o.get('ProjectedLocks')) for o in s.objects)==3
    assert all(o.data.has_custom_normals and o.data.uv_layers.active and any(m.type=='ARMATURE' for m in o.modifiers) and
               any(n.type=='TEX_IMAGE' and n.image.packed_file for n in o.data.materials[0].node_tree.nodes)
               for o in s.objects if o.get('ProjectedLocks'))
    assert len(verts)==41661 and len(parts)==14
else:
    dst.write_bytes(payload)
print(dst,len(verts),len(parts))
