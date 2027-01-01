import bpy
from mathutils import Vector as V
from pathlib import Path
root=Path(__file__).parent
C=bpy.context
main=bpy.data.scenes['05 • V7 | Harry']
gallery=bpy.data.scenes['06 • V7 | Four Houses']
C.window.scene=gallery
gallery.render.resolution_x=2200
gallery.render.resolution_y=960
gallery.render.engine='BLENDER_EEVEE_NEXT'
gallery.eevee.taa_render_samples=16
def place(data,pt,focus):
    o=bpy.data.objects.new(data.name,data)
    gallery.collection.objects.link(o)
    o.location=pt;o.rotation_euler=(V(focus)-V(pt)).to_track_quat('-Z','Y').to_euler()
    o.hide_set(True)
    return o
cam=bpy.data.cameras.new('House lineup');cam.type='ORTHO';cam.ortho_scale=5.99
gallery.camera=place(cam,(8,0,1.52),(0,0,1.18))
for name,pos,power,size in [('Key',(3,-3,5),920,5),('Fill',(3,3,2.5),520,4),('Rim',(-2,0,4),1200,5)]:
    l=bpy.data.lights.new('Lineup '+name,'AREA');l.size=size;l.energy=power
    place(l,pos,(0,0,1.2))
first=gallery.objects['Gryffindor • Robe'];first.select_set(True);C.view_layer.objects.active=first
C.window.scene=main
ob=main.objects['V7 • Robe']
ob.select_set(True);C.view_layer.objects.active=ob
for a in C.screen.areas:
    if a.type=='VIEW_3D':
        sp=a.spaces.active
        sp.overlay.show_overlays=False
        sp.shading.type='MATERIAL'
        sp.show_region_ui=True
        r=sp.region_3d
        r.view_rotation=V((-1,.29,-.05)).to_track_quat('-Z','Y')
        r.view_location=(0,0,1.14)
        r.view_perspective='ORTHO';r.view_distance=3.44
C.view_layer.update()
