"""Rest-space detailing for the school portrait. Keep UV seams and jaw weights."""
from math import exp, sin
from mathutils import Vector
import bpy


def bell(x, width):
    return exp(-(x / width)**2)


def refine(head):
    # Bake one Catmull-Clark pass into the control cage, retaining the
    # exporter's final subdivision for the facial controls and the hairline.
    sub = next(m for m in head.modifiers if m.type == 'SUBSURF')
    with bpy.context.temp_override(object=head, active_object=head):
        bpy.ops.object.modifier_move_to_index(modifier=sub.name,index=0)
        bpy.ops.object.modifier_apply(modifier=sub.name)
    m = head.data
    face = {i for f in m.polygons if f.material_index == 0 for i in f.vertices}
    adjacent = {i:[] for i in face}
    for e in m.edges:
        i,j=e.vertices
        if i in face and j in face:
            adjacent[i].append(j)
            adjacent[j].append(i)
    # Fair the outline along the cheeks without disturbing lips and eyes.
    for _ in range(3):
        coords=[v.co.copy() for v in m.vertices]
        for i,ring in adjacent.items():
            x,y,z=coords[i]
            if not ring or abs(y)<.06 or z>1.785 or z<1.693:continue
            centre=sum((coords[j] for j in ring),Vector())/len(ring)
            m.vertices[i].co=coords[i].lerp(centre,.29*bell(z-1.731,.042))
    for v in m.vertices:
        x,y,z = v.co
        a = abs(y)
        if v.index in face:
            # Ease the mandibular corner into the chin. Keep the lip rig free.
            v.co.y *= 1-.105*bell(z-1.728,.037)*bell(a-.09,.046)
            v.co.z += .005*bell(z-1.724,.026)*bell(a-.082,.032)
            if x < .065:
                continue
            cheek = bell(a-.059,.032)*bell(z-1.767,.022)
            eye = bell(a-.045,.025)
            ridge = .004*bell(z-1.819,.012)-.003*bell(z-1.798,.014)
            lip = bell(y,.031)*(.003*bell(z-1.729,.009)+.002*bell(z-1.74,.006))
            v.co.x += .004*cheek + eye*ridge + lip
            v.co.z += .0025*bell(a-.031,.012)*bell(z-1.736,.015)
        else:
            # Break the horizontal fringe and taper the two side curls.
            fringe = bell(z-1.844,.027)*bell(x-.138,.05)
            v.co.z += fringe*(.003*sin(145*y)+.002*sin(237*y+.5))
            curl = bell(a-.125,.055)*bell(x-.112,.074)*bell(z-1.655,.059)
            v.co.x += .012*curl*sin(48*z+3*y)
            v.co.y *= 1-.065*curl
            tip = bell(z-1.655,.045)*bell(x-.108,.070)*bell(a-.135,.065)
            v.co.y += (.133*(1 if y>0 else -1)-y)*.72*tip
            v.co.z -= .016*tip
            v.co.y *= 1-.132*bell(z-1.742,.065)*bell(x-.123,.052)*bell(a-.115,.039)
    m.update()
    sub = head.modifiers.new('Portrait finish','SUBSURF')
    sub.levels = sub.render_levels = 1
    sub.uv_smooth = 'PRESERVE_BOUNDARIES'


def finish(parts):
    # The raised hood belongs only to the editable scene. Allow for the
    # wider curls at ear level, tapering into the crown and the collar.
    up=next(o for o in parts[0].parent.children_recursive if o.get('part')=='hood up')
    for v in up.data.vertices:
        x,y,z=v.co
        volume=bell(z-1.69,.244)
        v.co.y*=1+.76*volume+.20*bell(z-1.947,.101)
        v.co.x-=.148*volume*min(1,max(0,(.089-x)/.22))
        v.co.z+=.04*bell(z-2.003,.113)
    up.data.update()
    for o in parts:
        kind=o['part']
        m=o.data
        if kind=='crest':
            c=sum((v.co for v in m.vertices),m.vertices[0].co*0)/len(m.vertices)
            for v in m.vertices:
                v.co=c+(v.co-c)*1.26
                v.co.x+=.004
        if kind in ('head','locks'):
            # The ends settle toward the shoulder as the head turns.
            ids=({i for f in m.polygons if f.material_index==2 for i in f.vertices}
                 if kind=='head' else range(len(m.vertices)))
            neck=o.vertex_groups.get('bip01 Neck') or o.vertex_groups.new(name='bip01 Neck')
            for i in ids:
                v=m.vertices[i]
                x,y,z=v.co
                w=.36*min(1,max(0,(1.72-z)/.25))**2
                if w<=0 or x>0:continue
                for g in v.groups:g.weight*=1-w
                neck.add([i],w,'ADD')
        if kind=='hand':
            # Ease wrist thickness and separate finger ends about each palm.
            palm=next(g for g in o.vertex_groups if g.name.endswith(' Hand') and
                      any(w.group==g.index for v in m.vertices for w in v.groups))
            origin=o.parent.data.bones[palm.name].head_local
            tone=m.attributes['StudioTone'].data
            for v in m.vertices:
                d=v.co-origin
                t=min(1,d.length/.2)
                v.co.x+=.105*d.x*t
                v.co.y+=.006*t*t*(1 if origin.y<0 else -1)
                tone[v.index].value*=.95+.09*t
            # The V4 hand has five tubes of eight rings after the palm.
            # Round the pads without moving the joints or welding the fingers.
            assert len(m.vertices)==462
            for i in range(142,462,64):
                for row in range(8):
                    ring=m.vertices[i+8*row:i+8*row+8]
                    centre=sum((v.co for v in ring),Vector())/8
                    for v in ring:
                        v.co=centre+(v.co-centre)*(.96 if row<5 else .89)
                        tone[v.index].value*=1+.055*sin(row*1.7)
        if kind=='robe':
            for v in m.vertices[910:1486]:
                x,y,z=v.co
                cuff=bell(z-1.06,.16)
                v.co.y+=(1 if y>0 else -1)*(.004*sin(z*74+10*x)*cuff-.008*bell(z-1.51,.08))
                v.co.x+=.004*sin(z*65+12*y)*cuff
                m.attributes['Unfitted'].data[v.index].vector=v.co
        if kind=='hood down':
            for v in m.vertices:
                v.co.x-=.008*bell(v.co.y,.07)
        if kind=='neck':
            for v in m.vertices:
                v.co.y*=1+.065*bell(v.co.z-1.686,.024)
        if kind=='collar':
            for v in m.vertices:
                x,y,z=v.co
                front=min(1,max(0,x/.04))
                point=bell(abs(y)-.045,.025)*front
                v.co.x+=.018*point
                v.co.z-=.033*point*(1 if v.index<64 else .31)
                v.co.z+=.006*front*bell(y,.019)
                m.attributes['StudioTone'].data[v.index].value*=1-.22*front*bell(y,.012)
        m.update()
