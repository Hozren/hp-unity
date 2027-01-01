"""Size the woven borders against the finished cuffs, after subdivision."""
from pathlib import Path
import bpy,sys,statistics
from mathutils import Vector
from mathutils.geometry import intersect_point_line
ctx=bpy.context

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
        yield [[(a if i>0 else b-1)+j*i for j in range(8)] for a,b in zip(starts,starts[1:])]
    yield [[i+55*j for j in range(5)] for i in range(55)]

def rim():
    return [[i+j for j in range(10)] for i in list(range(0,665,35))+list(range(665,1277,34))[::-1]]

def folded(m):
    return [sum((m.vertices[j*33+i].co-m.vertices[(j+1)*33+i].co).length for j in range(6,9)) for i in range(33)]


def evaluate(o):
    o.data.update()
    ctx.view_layer.update()
    return o.evaluated_get(ctx.evaluated_depsgraph_get()).data

def move(o,i,p):
    v=o.data.vertices[i]
    delta=p-v.co
    if o.data.shape_keys:
        for key in o.data.shape_keys.key_blocks:key.data[i].co+=delta
    v.co=p

def sample(line,t):
    for a,b in zip(line,line[1:]):
        d=(b-a).length
        if t<d:return a.lerp(b,t/d)
        t-=d
    return line[-1].copy()

def adjust(o,grid,w):
    lines=[[o.data.vertices[i].co.copy() for i in row] for row in grid]
    gaps=[w]*len(grid)
    for _ in range(6):
        for k,(row,line) in enumerate(zip(grid,lines)):
            length=sum((b-a).length for a,b in zip(line,line[1:]))
            width=min(gaps[k],length*.86)
            for j,i in enumerate(row[1:-1],1):
                if j<=2:t=width*j/2
                else:
                    t=width+(length-width)*((j-2)/(len(row)-3))**1.35
                    if len(row)==5:t=width+.012
                move(o,i,sample(line,t))
        actual=widths(evaluate(o),grid)
        gaps=[g+.94*(w-a) for g,a in zip(gaps,actual)]

def roll(o,w):
    # A folded lip has two curved sides. Measure along the turn.
    for i in range(33):
        t=(i-16)/16
        a=o.data.vertices[6*33+i].co.copy()
        b=o.data.vertices[9*33+i].co.copy()
        mid=(a+b)*.5
        tangent=Vector((1,-.17*t,.28)).normalized()
        for j in range(6,10):
            move(o,j*33+i,mid+tangent*((j-7.5)*.010)+Vector((0,0,.006 if j in (7,8) else 0)))
    for _ in range(7):
        for i,d in enumerate(folded(evaluate(o))):
            mid=(o.data.vertices[6*33+i].co+o.data.vertices[9*33+i].co)*.5
            for j in range(6,10):
                k=j*33+i
                move(o,k,mid+(o.data.vertices[k].co-mid)*(w/d)**.92)

assert Path(bpy.data.filepath).name=='Harry_HD_v9.blend'
robe=ctx.scene.objects['V7 • Robe']
up=ctx.scene.objects['V7 • Hood up']
down=ctx.scene.objects['V7 • Hood down']
m=evaluate(robe)
w=statistics.median((m.vertices[i].co-m.vertices[i+64].co).length for a in (910,1198) for i in range(a,a+32))
for grid in rows():adjust(robe,grid,w)
adjust(up,rim(),w)
robe['Hood']=False
robe.update_tag()
ctx.view_layer.update()
roll(down,w)
robe['Hood']=True
robe.update_tag()
for ob in bpy.data.objects:
    if not ob.get('uniform_part') or ob.name.startswith('V7 •'):continue
    for source in (robe,up,down):
        if ob.name.endswith(source.name[2:]):
            for i,v in enumerate(source.data.vertices):move(ob,i,v.co.copy())
            ob.data.update()
for scene in bpy.data.scenes:
    if scene.name.startswith(('05 •','06 •')):scene.name=scene.name.replace('V9','V10')
ctx.view_layer.update()
target=Path(__file__).with_name('Harry_HD_v10.blend')
if target.exists() and '--replace' not in sys.argv:raise FileExistsError(target)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(target),compress=True,relative_remap=False)
