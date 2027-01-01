"""HP2 v115 skeletal mesh import for Blender 4.5."""
import base64
import json
from pathlib import Path
import struct
import subprocess
import tempfile
import zlib

import bpy
from mathutils import Matrix, Quaternion, Vector

HERE = Path(__file__).resolve().parent
PACKAGE = HERE.parents[1] / "GameData/System/HPModels.u"
READER = HERE / "bin/Release/net9.0/Reader.dll"


def read(*names):
    result = subprocess.run(["dotnet", str(READER), str(PACKAGE), *names],
                            capture_output=True, encoding="utf8", timeout=45,
                            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    if result.returncode:
        raise RuntimeError(result.stderr[:500] or result.stdout[:500])
    if result.stderr:
        print(result.stderr)
    return json.loads(result.stdout)


def png(data):
    def chunk(kind, body):
        return (struct.pack(">I", len(body)) + kind + body
                + struct.pack(">I", zlib.crc32(kind + body)))

    w, h = data["Width"], data["Height"]
    pixels = base64.b64decode(data["Rgba"])
    rows = b"".join(b"\0" + pixels[i:i+w*4] for i in range(0, len(pixels), w*4))
    header = struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
            + chunk(b"IDAT", zlib.compress(rows)) + chunk(b"IEND", b""))


def material(part, image):
    name = image["Name"] if image else "Slot %d" % part["TextureSlot"]
    mat = bpy.data.materials.new(name)
    mat["hp2_slot"] = part["TextureSlot"]
    mat["hp2_flags"] = str(part["Flags"])
    if not image:
        return mat
    with tempfile.TemporaryDirectory() as folder:
        file = Path(folder) / "texture.png"
        file.write_bytes(png(image))
        tex = bpy.data.images.load(str(file), check_existing=False)
        tex.name = name
        tex.pack()
        tex.filepath_raw = "//" + bpy.path.clean_name(tex.name) + ".png"
    mat.use_nodes = True
    tree = mat.node_tree
    shader = tree.nodes.get("Principled BSDF")
    shader.inputs["Roughness"].default_value = 0.85
    node = tree.nodes.new("ShaderNodeTexImage")
    node.location = (-350, 250)
    node.image = tex
    tree.links.new(node.outputs["Color"], shader.inputs["Base Color"])
    if part["Flags"] & 2:
        tree.links.new(node.outputs["Alpha"], shader.inputs["Alpha"])
    return mat


def xyz(point):
    return Vector((point["X"], -point["Y"], point["Z"])) * 0.0254


def import_mesh(context, name):
    if context.mode != "OBJECT":
        raise RuntimeError("Switch to Object Mode before importing")
    data = read(name)
    m = data["model"]
    name = data["Name"]
    wedges = m["Wedges"]
    # Mirroring Y converts Unreal's clockwise winding to Blender's CCW.
    corners = [[wedges[f[k]] for k in "ABC"] for f in m["Faces"]]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([xyz(p) for p in m["Points"]], [],
                     [[w["Point"] for w in face] for face in corners])
    uv = mesh.uv_layers.new(name="UVMap")
    uv.data.foreach_set("uv", [v for face in corners for w in face
                               for v in (w["U"], 1-w["V"])])
    for part, image in zip(m["Materials"], data["images"]):
        mesh.materials.append(material(part, image))
    for poly, face in zip(mesh.polygons, m["Faces"]):
        poly.material_index = face["Material"]
        poly.use_smooth = True
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    obj["hp2_export"] = name
    context.collection.objects.link(obj)
    bpy.ops.object.select_all(action="DESELECT")
    arm = bpy.data.armatures.new(name + " Rig")
    rig = bpy.data.objects.new(arm.name, arm)
    context.collection.objects.link(rig)
    arm.display_type = "STICK"
    rig.select_set(True)
    context.view_layer.objects.active = rig
    matrices, bones, groups = [], [], []
    bpy.ops.object.mode_set(mode="EDIT")
    try:
        for i, b in enumerate(m["Bones"]):
            bone = arm.edit_bones.new(b["Name"])
            # Inverse local rotation, transformed into the mirrored basis.
            q = Quaternion((b["Qw"], b["Qx"], -b["Qy"], b["Qz"]))
            matrix = Matrix.LocRotScale(xyz(b["Position"]), q.normalized(), None)
            if i:
                bone.parent = bones[b["Parent"]]
                matrix = matrices[b["Parent"]] @ matrix
            bone.tail = (0, 0.045, 0)
            bone.matrix = matrix
            matrices.append(matrix)
            bones.append(bone)
            groups.append(obj.vertex_groups.new(name=bone.name))
    finally:
        bpy.ops.object.mode_set(mode="OBJECT")
    totals = [0] * len(mesh.vertices)
    for b, group in zip(m["Bones"], groups):
        start = b["FirstWeight"]
        for inf in m["Influences"][start:start+b["WeightCount"]]:
            if inf["Weight"]:
                idx = inf["Point"]
                totals[idx] += inf["Weight"]
                group.add([idx], inf["Weight"]/65535, "ADD")
    for vertex, total in zip(mesh.vertices, totals):
        if not total:
            groups[0].add([vertex.index], 1, "REPLACE")
        elif total != 65535:
            for g in vertex.groups:
                groups[g.group].add([vertex.index], g.weight*65535/total, "REPLACE")
    obj.parent = rig
    obj.modifiers.new("HP2", "ARMATURE").object = rig
    rig.select_set(False)
    obj.select_set(True)
    context.view_layer.objects.active = obj
    context.view_layer.update()
    return obj


# Keep the enum strings alive while Blender displays the search popup.
_options = []


def choices(self, context):
    if not _options:
        _options.extend((n, n, "") for n in read())
    return _options


class HP2_OT_import(bpy.types.Operator):
    bl_idname = "import_scene.hp2"
    bl_label = "HP2 Skeletal Mesh (HPModels.u)"
    bl_options = {"REGISTER", "UNDO"}
    bl_property = "model"
    model: bpy.props.EnumProperty(name="Mesh", items=choices)

    def invoke(self, context, event):
        context.window_manager.invoke_search_popup(self)
        return {"RUNNING_MODAL"}

    def execute(self, context):
        obj = import_mesh(context, self.model)
        missing = sum(not material.use_nodes for material in obj.data.materials)
        if missing:
            self.report({"WARNING"}, f"{missing} material slots without a texture")
        return {"FINISHED"}


def menu(self, context):
    self.layout.operator(HP2_OT_import.bl_idname)


def register():
    bpy.utils.register_class(HP2_OT_import)
    bpy.types.TOPBAR_MT_file_import.append(menu)


def unregister():
    bpy.types.TOPBAR_MT_file_import.remove(menu)
    bpy.utils.unregister_class(HP2_OT_import)
