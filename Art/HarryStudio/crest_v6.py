from pathlib import Path
import bpy
root=Path(__file__).parent
ob=bpy.data.objects['V4 • Robe']
m=ob.data
mat=bpy.data.materials.new('Gryffindor • Silver Lion')
mat.use_nodes=True
t=mat.node_tree
bs=t.nodes.get('Principled BSDF')
bs.inputs['Roughness'].default_value=.79
bs.inputs['Specular IOR Level'].default_value=.15
uv=t.nodes.new('ShaderNodeUVMap');uv.uv_map='Shield';uv.location=(-800,300)
im=t.nodes.new('ShaderNodeTexImage');im.location=(-535,260)
im.image=bpy.data.images.load(str(root/'Gryffindor_transparent.png'),check_existing=True)
im.image.pack()
im.extension='CLIP'
t.links.new(uv.outputs[0],im.inputs[0])
t.links.new(im.outputs[0],bs.inputs['Base Color'])
t.links.new(im.outputs[1],bs.inputs['Alpha'])
mat.surface_render_method='DITHERED'
m.materials[4]=mat
for p in m.polygons:
    if p.material_index==4:
        for j in p.loop_indices:
            y,z=m.vertices[m.loops[j].vertex_index].co[1:]
            m.uv_layers['Shield'].data[j].uv=(.5+(y+.139)/.04142,.5+(z-1.477)/.052)
m.update()
bpy.context.view_layer.update()
