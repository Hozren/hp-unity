import bpy, math
from mathutils import Vector as V
from pathlib import Path
C=bpy.context
main=C.scene
main.name='01 • Harry HD'
src=main.objects['skharryMesh']
assert not bpy.data.scenes.get('02 • Before & After')
compare=bpy.data.scenes.new('02 • Before & After')
collection=bpy.data.collections.get("01 • Harry HD")
for ob in [src]+[o for o in collection.objects if o.type=='MESH']:
    copy=bpy.data.objects.new(('A • Original' if ob==src else 'B • '+ob.name),ob.data.copy())
    compare.collection.objects.link(copy)
    copy.location.y=-.71 if ob==src else .71
    copy.hide_select=True
for scene in (main,compare):
    world=scene.world=bpy.data.worlds.new('Studio')
    world.use_nodes=True
    world.node_tree.nodes['Background'].inputs[0].default_value=(.095,.123,.16,1)
    scene.render.engine='BLENDER_EEVEE_NEXT'
    scene.eevee.taa_render_samples=16
    scene.render.resolution_x=1500 if scene==compare else 1080
    scene.render.resolution_y=1080 if scene==compare else 1440
    scene.render.resolution_percentage=100
    stage=bpy.data.collections.new('Studio • F12')
    scene.collection.children.link(stage)
    def place(data,pos):
        ob=bpy.data.objects.new(data.name,data)
        stage.objects.link(ob)
        ob.location=pos
        ob.rotation_euler=(V((0,0,1.1))-V(pos)).to_track_quat('-Z','Y').to_euler()
        return ob
    for name,pt,power,color,size in [('Key',(3,-3,4.6),440,(1,.845,.73),3.5),
                                      ('Fill',(3,3,2),235,(.76,.85,1),3),
                                      ('Edge',(-2,1,3.5),530,(.76,.88,1),2)]:
        light=bpy.data.lights.new(name,'AREA')
        light.energy=power;light.color=color;light.shape='DISK';light.size=size
        place(light,pt)
    camera=bpy.data.cameras.new('Portrait')
    camera.type='ORTHO'
    camera.ortho_scale=3.34 if scene==compare else 2.49
    scene.camera=place(camera,(6,0 if scene==compare else -1.7,1.36))
    stage.hide_viewport=True
for area in C.screen.areas:
    if area.type=='VIEW_3D':
        space=area.spaces.active
        space.shading.type='MATERIAL'
        space.overlay.show_overlays=False
        r=space.region_3d
        r.view_rotation=V((-1,.22,-.035)).to_track_quat('-Z','Y')
        r.view_perspective='ORTHO'
        r.view_location=(0,0,1.08)
        r.view_distance=3.12
C.view_layer.update()
target=Path(__file__).parent/'Harry_HD.blend'
assert not target.exists()
bpy.ops.wm.save_as_mainfile(filepath=str(target),compress=True)
