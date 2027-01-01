import bpy
from pathlib import Path
ob=bpy.data.objects["V6 • Robe"]
mat=ob.data.materials[4]
im=next(n.image for n in mat.node_tree.nodes if n.type=='TEX_IMAGE')
assert im.packed_file.data==(Path(__file__).parent/'Gryffindor_gold.png').read_bytes()
assert mat.node_tree.nodes["Principled BSDF"].inputs['Alpha'].is_linked
assert im.pixels[3]==0
assert ob.name not in bpy.data.scenes["04 • V4 — Sweater"].objects
print("Gold crest OK")
