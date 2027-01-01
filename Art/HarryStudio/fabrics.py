import bpy, math
from pathlib import Path
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
from mathutils.interpolate import poly_3d_calc
from collections import defaultdict

root=Path(__file__).parent
sc=bpy.data.scenes['03 • V3 — Robe']
robe=sc.objects['V3 • Robe']
sw=sc.objects['V3 • Sweater']
wool='poly_wool_herringbone'
knit='knitted_fleece'
def image(name,linear=False):
    f=root/name
    im=bpy.data.images.load(str(f.resolve()),check_existing=True)
    if linear:im.colorspace_settings.name='Non-Color'
    if not im.packed_file:im.pack()
    return im

class Shader:
    def __init__(self,name):
        self.mat=bpy.data.materials.new('V4 • '+name)
        self.mat.use_nodes=True
        self.t=self.mat.node_tree
        self.bs=self.t.nodes.get('Principled BSDF')
        self.bs.location=(650,260)
        self.t.nodes.get('Material Output').location=(970,260)
        self.bs.inputs['Sheen Weight'].default_value=.13
    def node(self,kind,x,y):
        n=self.t.nodes.new('ShaderNode'+kind)
        n.location=(x,y)
        return n
    def wire(self,out,inp):
        if isinstance(out,bpy.types.NodeSocket):self.t.links.new(out,inp)
        else:inp.default_value=out
    def tex(self,im,uv,x,y):
        n=self.node('TexImage',x,y)
        n.image=im
        self.wire(uv,n.inputs[0])
        return n
    def uv(self,name,x,y):
        n=self.node('UVMap',x,y);n.uv_map=name
        return n.outputs[0]
    def mult(self,a,b,x,y):
        n=self.node('MixRGB',x,y);n.blend_type='MULTIPLY'
        n.inputs[0].default_value=1
        self.wire(a,n.inputs[1]);self.wire(b,n.inputs[2])
        return n.outputs[0]
    def weave(self,fabric,uv,strength):
        def sample(key,y):
            return self.tex(image(fabric+'_'+key+'_2k.jpg',True),uv,-620,y).outputs[0]
        nor=self.node('NormalMap',-80,-260)
        nor.uv_map='Weave'
        nor.inputs[0].default_value=strength
        self.wire(sample('nor_gl',-270),nor.inputs['Color'])
        self.wire(nor.outputs[0],self.bs.inputs['Normal'])
        self.wire(sample('rough',20),self.bs.inputs['Roughness'])
        return sample('diff',310)
def uv_layer(m,name):
    return m.uv_layers.get(name) or m.uv_layers.new(name=name)
m=sw.data
assert len(m.vertices)==1392
uv=uv_layer(m,'Weave')
for p in m.polygons:
    torso=p.vertices[0]<864
    count=48 if torso else 24
    ii=[v%count for v in p.vertices]
    for j,i in zip(p.loop_indices,ii):
        v=m.loops[j].vertex_index
        if i==0 and count-1 in ii:i=count
        z=m.vertices[v].co.z
        if torso:
            u=.84*i/48;t=(z-1.043)*.74
        else:
            u=.30*i/24;t=(z-1.07)*.84
        uv.data[j].uv=(u,t)
    row=min(p.vertices)//48 if torso else ((min(p.vertices)-864)%264)//24
    # Collar, cuffs and bottom use separate stretch and colours.
    p.material_index=0
m.materials.clear()
for label,col,strength in [
    ('Claret knit',(.71,.064,.058,1),.56),
    ('Ribbed merino',(.45,.026,.028,1),.64),
    ('Ivory collar',(2.5,2.32,1.98,1),.26)]:
    sh=Shader(label)
    warp=sh.uv('Weave',-1090,90)
    if label=='Ribbed merino':
        n=sh.node('VectorMath',-880,100);n.operation='MULTIPLY'
        sh.wire(warp,n.inputs[0]);n.inputs[1].default_value=(1.5,.7,1)
        warp=n.outputs[0]
    tex=sh.weave(knit,warp,strength)
    sh.wire(sh.mult(tex,col,100,420),sh.bs.inputs['Base Color'])
    m.materials.append(sh.mat)
for p in m.polygons:
    i=min(p.vertices)
    row=i//48 if i<864 else ((i-864)%264)//24
    p.material_index=(2 if row>=14 else 1 if row<3 or row>=12 else 0) if i<864 else int(row>=8)
m.update()

m=robe.data
original=m.uv_layers[0]
clean=uv_layer(m,'Base cloth')
detail=uv_layer(m,'Weave')
for p in m.polygons:
    mirror=p.material_index==0 and sum(original.data[j].uv.x for j in p.loop_indices)/len(p.vertices)<.32
    for j in p.loop_indices:
        u,v=original.data[j].uv
        clean.data[j].uv=(1-u if mirror else u,v)
        detail.data[j].uv=(u*2.65,v*3.1)
for i,title in enumerate(['Charcoal wool','Sleeves']):
    sh=Shader(title)
    pat=sh.weave(wool,sh.uv('Weave',-1100,0),.29)
    old=image('skins.skharrytex'+str(1-i)+'.png')
    base=sh.tex(old,sh.uv('Base cloth',-1020,660),-620,670)
    boost=sh.mult(pat,(2.0,2.0,2.16,1),-160,350)
    sh.wire(sh.mult(base.outputs[0],boost,180,560),sh.bs.inputs['Base Color'])
    sh.bs.inputs['Sheen Weight'].default_value=.075
    m.materials[i]=sh.mat
m.update()
# Raised badge follows the chest. Two UV scales give a narrow gold embroidered border.
logo=bpy.data.images.load(str(root.parents[1]/'tools/crest_assets/gryffindor.png'),check_existing=False)
logo.name='Gryffindor • 384'
logo.scale(384,422)
logo.filepath_raw=str(root/'Gryffindor_384.png')
logo.file_format='PNG'
logo.save()
logo.pack()
key='V4 • Gryffindor'
if key in bpy.data.objects:bpy.data.objects.remove(bpy.data.objects[key],do_unlink=True)
tree=BVHTree.FromPolygons([v.co for v in m.vertices],[tuple(p.vertices) for p in m.polygons])
verts=[];weights=[];faces=[];coords=[]
nx,ny=7,8
for j in range(ny+1):
    for i in range(nx+1):
        u,v=i/nx,j/ny
        y=-.139+.045*(u-.5);z=1.477+.052*(v-.5)
        hit,n,k,_=tree.ray_cast(V((.4,y,z)),V((-1,0,0)))
        assert hit is not None and hit.x>.052,(y,z,hit)
        verts.append(hit+V((.0022,0,0)))
        ids=m.polygons[k].vertices
        ratios=poly_3d_calc([m.vertices[q].co for q in ids],hit)
        influence=defaultdict(float)
        for q,a in zip(ids,ratios):
            for g in m.vertices[q].groups:influence[g.group]+=a*g.weight
        weights.append(influence)
        coords.append((u,v))
        if i and j:
            l=len(verts)-1;faces.append((l-nx-2,l-nx-1,l,l-1))
mesh=bpy.data.meshes.new('House patch')
mesh.from_pydata(verts,[],faces)
patch=bpy.data.objects.new(key,mesh);sc.collection.objects.link(patch)
patch.parent=robe.parent
for group in robe.vertex_groups:patch.vertex_groups.new(name=group.name)
for i,w in enumerate(weights):
    total=sum(max(0,v) for v in w.values())
    for idx,weight in w.items():
        if weight>0:patch.vertex_groups[idx].add([i],weight/total,'REPLACE')
patch.modifiers.new('HP2','ARMATURE').object=robe.parent
for name,scale in [('Shield',1.008),('Lion',1.08)]:
    layer=mesh.uv_layers.new(name=name)
    for j,l in enumerate(mesh.loops):
        layer.data[j].uv=tuple(.5+(v-.5)*scale for v in coords[l.vertex_index])
for p in mesh.polygons:p.use_smooth=True
sh=Shader('Gryffindor • woven gold')
sh.mat.surface_render_method='DITHERED'
for n,z in [('Lion',580),('Shield',120)]:
    tex=sh.tex(logo,sh.uv(n,-970,z),-740,z);tex.extension='CLIP'
    if n=='Lion':
        mix=sh.node('MixRGB',-190,500)
        mix.inputs[1].default_value=(.96,.51,.08,1)
        sh.wire(tex.outputs['Alpha'],mix.inputs[0]);sh.wire(tex.outputs[0],mix.inputs[2])
        sh.wire(mix.outputs[0],sh.bs.inputs['Base Color'])
    else:sh.wire(tex.outputs['Alpha'],sh.bs.inputs['Alpha'])
sh.bs.inputs['Roughness'].default_value=.65
b=sh.node('Bump',130,60)
b.inputs['Strength'].default_value=.22;b.inputs['Distance'].default_value=.00034
sh.wire(mix.outputs[0],b.inputs['Height']);sh.wire(b.outputs[0],sh.bs.inputs['Normal'])
mesh.materials.append(sh.mat)
mesh.update()
bpy.context.view_layer.update()
