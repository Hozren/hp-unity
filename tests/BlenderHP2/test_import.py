"""Run with Blender --background --factory-startup --python-exit-code 1 --python ..."""
import sys
import tempfile
import unittest
from pathlib import Path
import bpy
import bmesh

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools/BlenderHP2"))
import hp2_import as hp


class ImportTest(unittest.TestCase):
    def test_catalog(self):
        hp.register()
        self.addCleanup(hp.unregister)
        names = hp.read()
        self.assertEqual(len(names), 151)
        missing = []
        for name in names:
            with self.subTest(name=name):
                self.assertEqual({"FINISHED"}, bpy.ops.import_scene.hp2(model=name))
                obj = bpy.context.object
                self.assertGreater(len(obj.data.polygons), 0)
                self.assertEqual(obj["hp2_export"], name)
                if any(not mat.use_nodes for mat in obj.data.materials):
                    missing.append(name)
                bpy.data.objects.remove(obj.parent, do_unlink=True)
                bpy.data.objects.remove(obj, do_unlink=True)
                bpy.data.orphans_purge(do_recursive=True)
        print("Missing texture slots:", len(missing), missing)
        self.assertCountEqual(missing, ["skhp2_genfemale2Mesh", "skhp2_genmale2Mesh"])

    def test_import(self):
        hp.register()
        self.addCleanup(hp.unregister)
        names = hp.read()
        print("SkeletalMesh exports:", len(names))
        self.assertGreater(len(names), 3)
        for name in ("skharryMesh", "skronMesh", "skhermioneMesh"):
            with self.subTest(name=name):
                self.assertIn(name, names)
                source = hp.read(name)
                m = source["model"]
                self.assertEqual({"FINISHED"}, bpy.ops.import_scene.hp2(model=name))
                obj = bpy.context.object
                mesh = obj.data
                rig = obj.parent
                print(name, len(mesh.vertices), "vertices", len(mesh.polygons), "faces",
                      len(rig.data.bones), "bones", len(mesh.materials), "materials")
                self.assertEqual(len(mesh.vertices), len(m["Points"]))
                self.assertGreater(len(mesh.vertices), 100)
                self.assertEqual(len(mesh.polygons), len(m["Faces"]))
                self.assertGreater(len(mesh.polygons), 100)
                bm = bmesh.new()
                bm.from_mesh(mesh)
                volume = bm.calc_volume(signed=True)
                bm.free()
                self.assertGreater(volume, 0, "inverted face normals")
                self.assertEqual(len(rig.data.bones), len(m["Bones"]))
                self.assertGreater(len(rig.data.bones), 10)
                self.assertEqual(obj.modifiers[0].object, rig)
                for v in mesh.vertices:
                    self.assertAlmostEqual(sum(g.weight for g in v.groups), 1, places=5)
                for poly, face in zip(mesh.polygons, m["Faces"]):
                    self.assertEqual(poly.material_index, face["Material"])
                    for i, key in zip(poly.loop_indices, "ABC"):
                        wedge = m["Wedges"][face[key]]
                        self.assertEqual(mesh.loops[i].vertex_index, wedge["Point"])
                        uv = mesh.uv_layers.active.data[i].uv
                        self.assertAlmostEqual(uv.x, wedge["U"], places=5)
                        self.assertAlmostEqual(uv.y, 1-wedge["V"], places=5)
                for i, bone in enumerate(rig.data.bones):
                    self.assertEqual(bone.name, obj.vertex_groups[i].name)
                    if i:
                        self.assertEqual(bone.parent.name, m["Bones"][m["Bones"][i]["Parent"]]["Name"])
                self.assertTrue(any(source["images"]))
                for mat, image in zip(mesh.materials, source["images"]):
                    if image:
                        tex = next(n.image for n in mat.node_tree.nodes if n.type == "TEX_IMAGE")
                        self.assertEqual(tuple(tex.size), (image["Width"], image["Height"]))
                        self.assertTrue(tex.packed_file)
        with tempfile.TemporaryDirectory() as tmp:
            blend = str(Path(tmp) / "test.blend")
            bpy.ops.wm.save_as_mainfile(filepath=blend)
            bpy.ops.wm.open_mainfile(filepath=blend)
            obj = bpy.data.objects["skharryMesh"]
            image = next(n.image for n in obj.data.materials[0].node_tree.nodes if n.type == "TEX_IMAGE")
            self.assertEqual(tuple(image.size), (256, 256))
            self.assertTrue(image.packed_file)
            self.assertGreater(max(image.pixels[:]), 0.5)
            self.assertIn("Cube", bpy.context.scene.objects)


if __name__ == "__main__":
    result = unittest.main(argv=[__file__], exit=False, verbosity=2,
                           testRunner=unittest.TextTestRunner(stream=sys.stdout, verbosity=2))
    if not result.result.wasSuccessful():
        raise RuntimeError("HP2 import failed")
