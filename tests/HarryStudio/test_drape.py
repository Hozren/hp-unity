import bpy,unittest,statistics

class Drape(unittest.TestCase):
    def test_continuous_back(self):
        ob=bpy.data.objects['V7 • Robe']
        if ob.get('SchoolCut')!=16:self.skipTest('pre-V16 pattern')
        # Bound the relief along the warp, including all four short rows.
        for k in range(-6,7):
            xs=[ob.data.vertices[i+k].co.x for i in (357,1496,412,1517,467,1538,522,1559,577)]
            excess=sum(abs(a-b) for a,b in zip(xs,xs[1:]))-abs(xs[0]-xs[-1])
            self.assertLess(excess,.024,(k,xs))
        self.assertLess(ob.data.vertices[37].co.y,-.22)
        self.assertGreater(ob.data.vertices[17].co.y,.22)

    def test_sag(self):
        ob=bpy.data.objects['V7 • Robe']
        bpy.context.view_layer.update()
        m=ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
        for center in (412,467,522):
            sag=sum(m.vertices[center+k].co.z for k in (-8,8))/2-m.vertices[center].co.z
            print('Sag mm',center,round(1000*sag,2))
            self.assertGreater(sag,.048)
        # Above the hip, cloth must turn back in after the main ridge.
        depth=[-m.vertices[i].co.x for i in (357,412,467,522)]
        print('Back projection',depth)
        self.assertGreater(depth[1]-depth[2],.020)

    def test_back(self):
        ob=bpy.data.objects['V7 • Robe']
        next(m for m in ob.modifiers if m.type=='SUBSURF').levels=1
        bpy.context.view_layer.update()
        mesh=ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
        # Second differences remove the broad curvature of the cross section.
        for center,threshold in [(247,.014),(302,.011),(357,.009),(467,.006),(577,.004)]:
            with self.subTest(ring=center):
                line=[mesh.vertices[i].co.x for i in range(center-10,center+11)]
                bends=[abs(a-2*b+c) for a,b,c in zip(line,line[1:],line[2:])]
                print(center,'mean curvature mm',statistics.mean(bends)*1000,'peak',max(bends)*1000)
                self.assertGreater(statistics.mean(bends),threshold)
                self.assertLess(max(bends),.089)
        for p in mesh.polygons:
            if p.area<1e-12:self.fail('collapsed faces')
r=unittest.main(argv=[__file__],exit=False,verbosity=2)
if not r.result.wasSuccessful():raise RuntimeError("drape failed")
