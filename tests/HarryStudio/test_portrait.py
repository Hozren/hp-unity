"""Verify the V15 portrait in preview and with the game lid correction."""
import bpy, unittest

class Portrait(unittest.TestCase):
    def test_fit(self):
        scene=bpy.context.scene
        body=scene.objects['V4 • Harry']
        self.assertEqual(len(body.parent.data.bones),143)
        mesh=body.data
        rest=mesh.shape_keys.key_blocks['Game lid rest']
        self.assertEqual(rest.value,0)
        for upper,lower in [(23,242),(47,243)]:
            gap=mesh.vertices[upper].co.z-mesh.vertices[lower].co.z
            bind=rest.data[upper].co.z-rest.data[lower].co.z
            print('Eyelid gap (preview, bind)',gap,bind)
            self.assertTrue(.021<gap<.026)
            self.assertTrue(.003<bind<.009)
        self.assertTrue(scene.objects['V4 • Sweater'].data.materials[0]['heritage_knit'])
        self.assertGreater(scene.objects['V7 • Crest'].dimensions.z,.068)
        locks=[o for o in scene.objects if o.get('ProjectedLocks')]
        self.assertEqual(len(locks),3)
        for obj in [body,*locks,scene.objects['V7 • Robe']]:
            tone=[a.value for a in obj.data.attributes['StudioTone'].data]
            self.assertTrue(.25<min(tone)<.9 and max(tone)<1.6)
            self.assertEqual(len(tone),len(obj.data.vertices))
        for obj in locks:
            self.assertTrue(obj.data.has_custom_normals)
            self.assertTrue(obj.data.uv_layers.active)

r=unittest.main(argv=[__file__],exit=False,verbosity=2)
if not r.result.wasSuccessful():raise RuntimeError('V15 portrait failed')
