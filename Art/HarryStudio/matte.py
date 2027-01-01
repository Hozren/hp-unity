import bpy
from pathlib import Path
root=Path(__file__).parent
s=bpy.context.scene
s.render.engine='CYCLES'
s.cycles.samples=1
s.render.film_transparent=True
s.use_nodes=True
tree=s.node_tree
tree.nodes.clear()
def node(name):
    return tree.nodes.new('CompositorNode'+name)
link=tree.links.new
im=node('Image')
im.image=bpy.data.images.load(str(root/'Gryffindor_source_v6.jpg'))
s.render.resolution_x,s.render.resolution_y=im.image.size
s.render.resolution_percentage=100
sep=node('SeparateColor')
link(im.outputs[0],sep.inputs[0])
def math(op,a,b):
    n=node('Math');n.operation=op
    link(a,n.inputs[0])
    if isinstance(b,float):n.inputs[1].default_value=b
    else:link(b,n.inputs[1])
    return n.outputs[0]
minimum=math('MINIMUM',math('MINIMUM',sep.outputs[0],sep.outputs[1]),sep.outputs[2])
maximum=math('MAXIMUM',math('MAXIMUM',sep.outputs[0],sep.outputs[1]),sep.outputs[2])
key=math('MAXIMUM',math('LESS_THAN',minimum,.605),math('GREATER_THAN',math('SUBTRACT',maximum,minimum),.12))
def morph(mask,dist):
    n=node('DilateErode');n.mode='DISTANCE';n.distance=dist
    link(mask,n.inputs[0])
    return n.outputs[0]
mask=morph(morph(morph(morph(key,5),-7),-2),3)
aa=node('AntiAliasing')
link(mask,aa.inputs[0])
out=node('SetAlpha');out.mode='APPLY'
link(im.outputs[0],out.inputs[0]);link(aa.outputs[0],out.inputs[1])
link(out.outputs[0],node('Composite').inputs[0])
s.view_settings.view_transform='Standard'
s.render.image_settings.file_format='PNG'
s.render.image_settings.color_mode='RGBA'
s.render.filepath=str(root/'Gryffindor_transparent.png')
bpy.ops.render.render(write_still=True)
