import bpy,bmesh
from mathutils import Vector as V
from mathutils.geometry import delaunay_2d_cdt
from mathutils.bvhtree import BVHTree
from mathutils.interpolate import poly_3d_calc
from pathlib import Path
from collections import defaultdict

root=Path(__file__).parent
ob=bpy.data.objects['V4 • Robe']
if 'v4_mesh' not in ob:ob['v4_mesh']=ob.data
m=ob['v4_mesh'].copy()
bm=bmesh.new();bm.from_mesh(m)
bmesh.ops.delete(bm,geom=[f for f in bm.faces if f.material_index==4],context='FACES')
bm.to_mesh(m);bm.free()
for name in ['Shield','Lion']:
    if name in m.uv_layers:m.uv_layers.remove(m.uv_layers[name])
layer=m.uv_layers.new(name='Crest',do_init=False)
tree=BVHTree.FromPolygons([v.co for v in m.vertices],[tuple(f.vertices) for f in m.polygons])
# Trace inside the outer aubergine piping, in original flag texel coordinates.
border=[(120,97),(131,93),(165,87),(201,85),(254,84),(319,86),(365,92),
(383,97),(380,110),(386,130),(393,134),(405,132),(411,134),(438,155),
(437,211),(452,219),(462,226),(464,243),(460,251),(449,257),(427,263),
(470,274),(470,287),(462,293),(460,360),(450,362),(377,353),(332,380),
(323,384),(307,382),(258,410),(250,410),(199,382),(188,386),(178,382),
(138,354),(66,361),(52,356),(56,294),(41,286),(41,275),(82,263),
(61,254),(54,246),(54,228),(69,220),(81,215),(71,155),(84,144),(101,132),
(115,138),(123,133),(130,122),(126,108)]
def inside(x,y):
    return sum((a[1]>y)!=(b[1]>y) and x<(b[0]-a[0])*(y-a[1])/(b[1]-a[1])+a[0] for a,b in zip(border,border[1:]+border[:1]))%2
pts=border+[(x,y) for y in range(98,410,17) for x in range(54,470,18) if inside(x,y)]
edges=[(i,(i+1)%len(border)) for i in range(len(border))]
verts,_,faces,*_=delaunay_2d_cdt([V(p) for p in pts],edges,[],0,.001)
# Level the painted scroll's top and bottom rails without redrawing any letters.
def remap(x,keys):
    for (a,p),(b,q) in zip(keys,keys[1:]):
        if x<=b:return p+(x-a)/(b-a)*(q-p)
    return keys[-1][1]
def position(x,y):
    crown=remap(x,[(0,103),(128,94),(185,86),(256,84),(330,87),(386,96),(512,103)])
    top=remap(x,[(0,289),(51,282),(130,274),(190,269),(256,268),(340,270),(410,274),(512,289)])
    bottom=remap(x,[(0,368),(60,354),(150,340),(217,337),(280,337),(355,340),(432,351),(512,363)])
    flat=remap(y,[(0,0),(crown,87),(top,269),(bottom,341),(410,410)])
    return V((.45,-.138+(x-256)*.000113,1.479+(248-flat)*.000121))
bm=bmesh.new();bm.from_mesh(m)
uv=bm.loops.layers.uv['Crest'];deform=bm.verts.layers.deform.active
points=[];uvs={}
for x,y in verts:
    loc,n,idx,_=tree.ray_cast(position(x,y),V((-1,0,0)))
    assert loc and loc.x>.07,(x,y,loc)
    v=bm.verts.new(loc+V((.00145,0,0)))
    points.append(v);uvs[v]=(x/512,1-y/512)
    ids=m.polygons[idx].vertices
    w=defaultdict(float)
    for j,k in zip(ids,poly_3d_calc([m.vertices[i].co for i in ids],loc)):
        for g in m.vertices[j].groups:w[g.group]+=g.weight*max(0,k)
    for group,weight in w.items():
        if weight>0:v[deform][group]=weight/sum(w.values())
for face in faces:
    mid=sum((verts[i] for i in face),V((0,0)))/len(face)
    if not inside(*mid):continue
    f=bm.faces.new([points[i] for i in reversed(face)])
    f.material_index=4;f.smooth=True
    for l in f.loops:l[uv].uv=uvs[l.vert]
bm.normal_update()
for f in bm.faces:
    if f.material_index==4 and f.normal.x<0:f.normal_flip()
bm.to_mesh(m);bm.free();m.update()
mat=bpy.data.materials.new('Gryffindor • original banner')
mat.use_nodes=True
nt=mat.node_tree
def node(kind,x,y):
    a=nt.nodes.new('ShaderNode'+kind);a.location=(x,y);return a
def link(a,b):nt.links.new(a,b)
uv=node('UVMap',-1050,210);uv.uv_map='Crest'
img=node('TexImage',-840,240)
img.image=bpy.data.images.load(str(root/'Gryffindor_flag_source.png'),check_existing=True)
if not img.image.packed_file:img.image.pack()
link(uv.outputs[0],img.inputs[0])
bs=nt.nodes.get('Principled BSDF')
bs.inputs['Roughness'].default_value=.79
bs.inputs['Specular IOR Level'].default_value=.16
# Compensate for the broad highlights at the folds in the source flag.
sep=node('SeparateXYZ',-840,-210);link(uv.outputs[0],sep.inputs[0])
r=node('ValToRGB',-600,-190);link(sep.outputs[0],r.inputs[0])
r.color_ramp.interpolation='B_SPLINE'
for x,g in [(.1,.72),(.19,.98),(.33,.48),(.4,.89),(.5,.63),(.56,.97),(.66,.62),(.78,.98),(.9,.69)]:
    r.color_ramp.elements.new(x).color=(g,g,g,1)
mix=node('MixRGB',-300,230);mix.blend_type='MULTIPLY';mix.inputs[0].default_value=.86
link(img.outputs[0],mix.inputs[1]);link(r.outputs[0],mix.inputs[2])
tone=node('HueSaturation',-65,360)
tone.inputs['Saturation'].default_value=1.23
tone.inputs['Value'].default_value=1.18
link(mix.outputs[0],tone.inputs['Color'])
bs.location=(185,300);nt.nodes.get('Material Output').location=(530,300)
link(tone.outputs[0],bs.inputs['Base Color'])
m.materials[4]=mat
ob.data=m
bpy.context.view_layer.update()

