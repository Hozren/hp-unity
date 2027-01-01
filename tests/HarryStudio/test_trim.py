import bpy,unittest,statistics
from mathutils.geometry import intersect_point_line

def distance(p,edge):
    def dist(a,b):
        q,t=intersect_point_line(p,a,b)
        return (p-(a if t<0 else b if t>1 else q)).length
    return min(dist(a,b) for a,b in zip(edge,edge[1:]))

def widths(m,rows):
    edge=[m.vertices[r[0]].co for r in rows]
    return [distance(m.vertices[r[2]].co,edge) for r in rows]

def rows():
    starts=[55*i for i in range(11)]+[605,640,675,710,745,800,855,910]
    for i in (1,-1):
        yield [[(a if i>0 else b-1)+j*i for j in range(6)] for a,b in zip(starts,starts[1:])]
    yield [[i+55*j for j in range(5)] for i in range(55)]

def rim():
    return [[i+j for j in range(10)] for i in list(range(0,665,35))+list(range(665,1277,34))[::-1]]

def folded(m):
    return [sum((m.vertices[j*33+i].co-m.vertices[(j+1)*33+i].co).length for j in range(6,9)) for i in range(33)]

class Trim(unittest.TestCase):
    def test_width(self):
        ctx=bpy.context
        ctrl=ctx.scene.objects['V7 • Robe']
        ctrl['Hood']=True
        ctrl.update_tag()
        ctx.view_layer.update()
        robe=ctx.scene.objects['V7 • Robe']
        def mesh(name):
            return ctx.scene.objects['V7 • '+name].evaluated_get(ctx.evaluated_depsgraph_get()).data
        for part in ('Robe','Hood up','Hood down'):
            base=ctx.scene.objects['V7 • '+part].data
            for house in ('Gryffindor','Slytherin','Ravenclaw','Hufflepuff'):
                copy=bpy.data.objects[house+' • '+part].data
                self.assertEqual(len(base.vertices),len(copy.vertices))
                self.assertLess(max((a.co-b.co).length for a,b in zip(base.vertices,copy.vertices)),.00001,house+' '+part)
        m=mesh('Robe')
        cuff=statistics.median((m.vertices[i].co-m.vertices[i+64].co).length for a in (910,1198) for i in range(a,a+32))
        print('Cuff mm',cuff*1000)
        self.assertTrue(.029<cuff<.037)
        bands=dict(zip(('left','right','hem'),[widths(m,r) for r in rows()]))
        bands['up']=widths(mesh('Hood up'),rim())
        robe['Hood']=False
        robe.update_tag()
        ctx.view_layer.update()
        bands['down']=folded(mesh('Hood down'))
        for key,w in bands.items():
            print('Widths',key,[round(v*1000,1) for v in w])
            with self.subTest(band=key):
                self.assertLess(max(abs(v-cuff) for v in w),.002)
if __name__=='__main__':
    r=unittest.main(argv=[__file__],exit=False,verbosity=2)
    if not r.result.wasSuccessful():raise RuntimeError('trim width failed')
