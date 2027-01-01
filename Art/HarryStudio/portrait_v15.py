"""Fit the game portrait, layered chestnut locks and the original red knit to V14."""
import bpy, sys
from pathlib import Path
from math import exp, sin, cos, atan2
from mathutils import Vector

root=Path(__file__).parent
assert Path(bpy.data.filepath).stem=='Harry_HD_v14'
out=root/'Harry_HD_v15.blend'
if out.exists() and '--replace' not in sys.argv: raise FileExistsError(out)
scene=bpy.context.scene
scene.name='05 • V15 | Harry'
def bell(x):return exp(-x*x)
def clamp(x):return min(1,max(0,x))
def move(mesh,v,delta):
    if mesh.shape_keys:
        for key in mesh.shape_keys.key_blocks:key.data[v.index].co+=delta
    v.co+=delta

def tone_layer(mesh):
    layer=mesh.attributes.new('StudioTone','FLOAT','POINT')
    for a in layer.data:a.value=1
    return layer.data

def finish(mesh,slot,rough,spec):
    mat=mesh.materials[slot].copy()
    mesh.materials[slot]=mat
    tree=mat.node_tree
    bs=next(n for n in tree.nodes if n.type=='BSDF_PRINCIPLED')
    for key,value in [('Roughness',rough),('Specular IOR Level',spec)]:
        for link in list(bs.inputs[key].links):tree.links.remove(link)
        bs.inputs[key].default_value=value
    base=bs.inputs['Base Color']
    if base.links:
        source=base.links[0].from_socket
        att=tree.nodes.new('ShaderNodeAttribute')
        att.attribute_name='StudioTone'
        mix=tree.nodes.new('ShaderNodeMixRGB')
        mix.blend_type='MULTIPLY'
        mix.inputs[0].default_value=1
        att.location=bs.location+Vector((-500,-370))
        mix.location=bs.location+Vector((-220,100))
        tree.links.new(source,mix.inputs[1])
        tree.links.new(att.outputs['Fac'],mix.inputs[2])
        tree.links.new(mix.outputs[0],base)
    return mat

body=scene.objects['V4 • Harry'].data
tone=tone_layer(body)
hair={i for p in body.polygons if p.material_index==0 for i in p.vertices}
def locks(mesh,v,tuft):
    x,y,z=v.co
    a=atan2(y,x-.035)
    wave=sin(15*a+13*z+.8*sin(6*a))+0.46*sin(23*a-22*z)
    radial=Vector((x-.035,y,(z-1.915)*.8)).normalized()
    lower=clamp((1.98-z)/.13)
    drift=(.0028+.002*lower)*wave+(.002 if tuft else 0)
    move(mesh,v,radial*drift+Vector((0,.002*sin(7*a+15*z),.006*lower*sin(9*a+1))))
    return .88+.085*wave+.055*sin(32*a+17*z)-.12*lower+(.04 if tuft else 0)
for v in body.vertices:
    x,y,z=v.co
    if v.index in hair:
        tone[v.index].value=locks(body,v,False)
    elif z>1.68 and x>.09:
        u=abs(y)
        # Keep both canthi stable and taper the correction towards the brow.
        eye=bell(((u-.053)/.033)**2)*bell(((z-1.854)/.024)**2)
        cheek=bell((u-.069)/.041)*bell((z-1.811)/.03)
        jaw=bell((z-1.757)/.039)*bell((u-.057)/.045)
        move(body,v,Vector((.0025*cheek-.0018*eye,y*.054*jaw,-eye*(.001+.09*(z-1.854)))))
        shade=.18*bell((z-1.866)/.009)*bell((u-.054)/.032)
        shade+=.08*bell((z-1.835)/.011)*bell((u-.051)/.033)
        shade+=.11*bell((z-1.792)/.009)*bell(y/.022)
        tone[v.index].value=1-shade+.035*cheek-.065*jaw
    elif .16<z<1.1:
        tone[v.index].value=.95+.08*bell((z-.57)/.12)*sin(72*z+15*y)
body.update()
# The game animation already lifts the eyelids. Keep a separate rest pose
# for the original skeleton and leave the sculpt open in the Blender preview.
head=scene.objects['V4 • Harry']
if not body.shape_keys:head.shape_key_add(name='Basis')
rest=head.shape_key_add(name='Game lid rest',from_mix=False)
for v in body.vertices:
    for group in v.groups:
        name=head.vertex_groups[group.group].name
        if name in ('eye_rt_top_1','eye_lft_top_1'):
            rest.data[v.index].co.z-=.017*group.weight
        if name in ('eye_rt_bot_1','eye_lft_bot_1'):
            rest.data[v.index].co.z+=.001*group.weight
for slot in range(3):finish(body,slot,[.76,.69,.86][slot],.21)
for obj in scene.objects:
    if not obj.get('ProjectedLocks'):continue
    mesh=obj.data
    values=tone_layer(mesh)
    for v in mesh.vertices:values[v.index].value=locks(mesh,v,True)
    mesh.update()
    finish(mesh,0,.76,.21)

# Original sweater lies across the repeating U seam of the second atlas.
sweater=scene.objects['V4 • Sweater'].data
uv=sweater.uv_layers.get('Weave') or sweater.uv_layers.active
mat=sweater.materials[0].copy()
sweater.materials[0]=mat
mat['heritage_knit']=True
tree=mat.node_tree
bs=next(n for n in tree.nodes if n.type=='BSDF_PRINCIPLED')
tex=tree.nodes.new('ShaderNodeTexImage')
tex.image=bpy.data.images.load(str(root/'skins.skharrytex1.png'),check_existing=True)
tex.location=bs.location+Vector((-450,400))
coord=tree.nodes.new('ShaderNodeUVMap')
coord.uv_map=uv.name
coord.location=tex.location+Vector((-250,0))
tree.links.new(coord.outputs[0],tex.inputs[0])
tree.links.new(tex.outputs[0],bs.inputs['Base Color'])
for p in sweater.polygons:
    if p.material_index:continue
    for i in p.loop_indices:
        x,y,z=sweater.vertices[sweater.loops[i].vertex_index].co
        uv.data[i].uv=(1+max(-.058,min(.058,y*.56)),.564+.337*clamp((z-1.08)/.52))
# Preserve the binding and garment shape keys. Break up sleeve highlights at the elbows.
robe=scene.objects['V7 • Robe'].data
values=tone_layer(robe)
for v in robe.vertices:
    x,y,z=v.co
    t=abs(y)
    phase=62*(z+.32*t)+x*15+sin(23*y)+.35*sin(31*z)
    ring=(v.index-910)%288//32
    elbow=bell((t-.364)/.121)*clamp((t-.242)/.072) if 910<=v.index<1486 and ring>=4 else 0
    fold=sin(phase)+.44*sin(1.86*phase+.65)
    if elbow>.01:
        delta=v.normal*(elbow*.009*fold)
        for obj in bpy.data.objects:
            if obj.get('school_robe'):move(obj.data,obj.data.vertices[v.index],delta)
    original=robe.attributes['ClothShade'].data[v.index].value
    values[v.index].value=max(.38,min(1.46,original*(1+.25*elbow*fold+.072*sin(31*y+7*z)*sin(17*z+11*x))))
robe.update()
finish(robe,0,.88,.16)
crest=scene.objects['V7 • Crest'].data
center=sum((v.co for v in crest.vertices),Vector())/len(crest.vertices)
for v in crest.vertices:
    d=v.co-center
    move(crest,v,d*.45+Vector((.004,0,0)))
crest.update()
bpy.context.preferences.filepaths.save_version=0
bpy.ops.file.pack_all()
bpy.ops.wm.save_as_mainfile(filepath=str(out),compress=True)
