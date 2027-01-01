"""Parametric Hogwarts school robe for Blender 4.5. Generate against the V6 fitting scene."""
import bpy, math, bmesh
from pathlib import Path
from math import sin,cos,pi,asin,exp
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
from mathutils.interpolate import poly_3d_calc
from collections import defaultdict
C=bpy.context
root=Path(__file__).parent
base=bpy.data.scenes['03 • V6 — Robe']
template=base.objects['V6 • Robe']
rig=template.parent
C.window.scene=base
for s in list(bpy.data.scenes):
    if s.get("uniform_preview"):bpy.data.scenes.remove(s)
for o in list(bpy.data.objects):
    if o.get('uniform_part') and not o.users_collection:bpy.data.objects.remove(o,do_unlink=True)
houses=['Gryffindor','Slytherin','Hufflepuff','Ravenclaw']
colours=[(.32,.009,.019,1),(.006,.16,.072,1),(.79,.415,.023,1),(.012,.074,.34,1)]
def make_scene(name):
    s=bpy.data.scenes.new(name);s['uniform_preview']=True;s.world=base.world
    s.render.resolution_x=1280;s.render.resolution_y=1480
    s.render.engine='BLENDER_EEVEE_NEXT';s.eevee.taa_render_samples=12
    return s
main=make_scene('05 • V7 | Harry')
for ob in base.objects:
    if ob!=template:main.collection.objects.link(ob)
main.camera=base.camera
gallery=make_scene('06 • V7 | Four Houses')
C.window.scene=main
for ob in main.objects:
    if ob.type!='MESH':ob.hide_set(True)
def driver(block,path,ctrl,key,expression):
    d=block.driver_add(path).driver
    d.type='SCRIPTED'
    var=d.variables.new();var.name='v';var.type='SINGLE_PROP'
    var.targets[0].id=ctrl;var.targets[0].data_path='["'+key+'"]'
    d.expression=expression

def image(house):
    path=(root/'Gryffindor_gold.png' if house==0 else root.parents[1]/'tools'/'crest_assets'/(houses[house].lower()+'.png'))
    im=bpy.data.images.load(str(path),check_existing=True)
    if not im.packed_file:im.pack()
    return im
def shader(name,color=None,ctrl=None,crest=False):
    mat=bpy.data.materials.new('School • '+name)
    mat.use_nodes=True
    nt=mat.node_tree
    bs=nt.nodes.get('Principled BSDF');bs.location=(410,100)
    nt.nodes.get('Material Output').location=(720,100)
    bs.inputs['Roughness'].default_value=.82
    bs.inputs['Specular IOR Level'].default_value=.18
    bs.inputs['Sheen Weight'].default_value=.064
    def node(kind,x,y):
        a=nt.nodes.new('ShaderNode'+kind);a.location=(x,y);return a
    def put(v,s):
        if isinstance(v,bpy.types.NodeSocket):nt.links.new(v,s)
        else:s.default_value=v
    uv=node('TexCoord',-1630,-220)
    if ctrl:
        for i in range(4):
            if crest:
                t=node('TexImage',-1160,930-i*310);t.image=image(i);t.extension='CLIP'
                put(uv.outputs['UV'],t.inputs[0])
                c=t.outputs[0];a=t.outputs[1]
            else:c=colours[i]
            if i:
                def blend(prev,val,y):
                    mix=node('MixRGB',-930+i*240,y-i*185)
                    mix.label=houses[i]
                    driver(mix.inputs[0],'default_value',ctrl,'House',f'1 if v=={i+1} else 0')
                    put(prev,mix.inputs[1]);put(val,mix.inputs[2]);return mix.outputs[0]
                color=blend(color,c,880)
                if crest:alpha=blend(alpha,a,160)
            else:
                color=c
                if crest:alpha=a
    if crest:
        put(alpha,bs.inputs['Alpha']);put(color,bs.inputs['Base Color'])
        mat.surface_render_method='DITHERED'
    else:
        mult=node('VectorMath',-1230,-370);mult.operation='SCALE';mult.inputs['Scale'].default_value=3.8
        put(uv.outputs['UV'],mult.inputs[0])
        def wool(key,y):
            t=node('TexImage',-890,y)
            t.image=bpy.data.images['poly_wool_herringbone_'+key+'_2k.jpg']
            put(mult.outputs[0],t.inputs[0]);return t.outputs[0]
        tex=wool('diff',-110)
        gain=node('Math',-470,-150);gain.operation='MULTIPLY';put(tex,gain.inputs[0]);put(2.12,gain.inputs[1])
        result=node('MixRGB',75,180);result.blend_type='MULTIPLY'
        put(.66,result.inputs[0]);put(color,result.inputs[1]);put(gain.outputs[0],result.inputs[2])
        put(result.outputs[0],bs.inputs['Base Color'])
        nor=node('NormalMap',-290,-530);nor.inputs[0].default_value=.22
        put(wool('nor_gl',-480),nor.inputs[1]);put(nor.outputs[0],bs.inputs['Normal'])
    return mat
black=shader('Black wool',(.009,.011,.016,1))
lining=shader('Inner satin',(.016,.014,.021,1))
# Interpolate legacy skinning onto the new pattern, excluding badges and inside faces.
src=template.data
polys=[p for p in src.polygons if p.material_index in (0,1)]
tree=BVHTree.FromPolygons([v.co for v in src.vertices],[tuple(p.vertices) for p in polys])
def legacy(co):
    p,_,i,_=tree.find_nearest(co)
    ids=polys[i].vertices;w=defaultdict(float)
    for j,a in zip(ids,poly_3d_calc([src.vertices[k].co for k in ids],p)):
        for g in src.vertices[j].groups:
            w[template.vertex_groups[g.group].name]+=max(a,0)*g.weight
    return w
class Pattern:
    def __init__(self):
        self.v=[];self.f=[];self.mi=[];self.uv=[];self.w=[]
    def pt(self,p,w=None):
        self.v.append(V(p));self.w.append(w if w else legacy(V(p)))
        return len(self.v)-1
    def band(self,A,B,v0,v1,mat=0,closed=False,flip=False,span=1):
        count=len(A) if closed else len(A)-1
        for i in range(count):
            j=(i+1)%len(A)
            u0=span*i/count;u1=span*(i+1)/count
            face=[A[i],A[j],B[j],B[i]]
            uv=[(u0,v0),(u1,v0),(u1,v1),(u0,v1)]
            if flip:face.reverse();uv.reverse()
            self.f.append(face);self.uv.extend(uv);self.mi.append(mat(i) if callable(mat) else mat)
    def build(self,name,scene,mats,arm=None,thickness=.004,sub=1):
        m=bpy.data.meshes.new(name);m.from_pydata(self.v,[],self.f)
        ob=bpy.data.objects.new(name,m);ob['uniform_part']=True;scene.collection.objects.link(ob)
        for mat in mats:m.materials.append(mat)
        uv=m.uv_layers.new(name='Tailoring')
        for l,c in zip(uv.data,self.uv):l.uv=c
        for p,i in zip(m.polygons,self.mi):p.material_index=i;p.use_smooth=True
        m.update()
        for i,weights in enumerate(self.w):
            total=sum(weights.values())
            for key,w in weights.items():
                if w<1e-8:continue
                group=ob.vertex_groups.get(key) or ob.vertex_groups.new(name=key)
                group.add([i],w/total,'REPLACE')
        if arm:
            ob.parent=arm
            ob.modifiers.new('HP2 • skin','ARMATURE').object=arm
        if sub:
            mod=ob.modifiers.new('Tailored curves','SUBSURF');mod.levels=sub;mod.render_levels=sub
        if thickness:
            mod=ob.modifiers.new('Turned edge','SOLIDIFY')
            mod.thickness=thickness;mod.offset=-1;mod.material_offset=2
        return ob
def garment(hem=.205,cuff=.036,trim=.016):
    p=Pattern()
    # Height, fore/aft radius, lateral radius, centre, half-opening.
    rows=[(hem,.277,.341,-.025,.237),(hem+.009,.276,.339,-.025,.236),
          (hem+.025,.274,.336,-.025,.232),(hem+.033,.273,.334,-.025,.23),
          (.42,.257,.313,-.021,.211),(.68,.231,.283,-.015,.174),
          (.91,.212,.25,-.009,.141),(1.03,.198,.227,-.005,.125),
          (1.12,.183,.208,-.005,.115),(1.23,.166,.198,-.004,.104),
          (1.36,.172,.211,-.012,.096),(1.46,.18,.233,-.017,.087),
          (1.54,.172,.246,-.023,.078),(1.598,.148,.238,-.025,.070),
          (1.632,.131,.209,-.023,.063),(1.658,.113,.149,-.012,.057),
          (1.674,.099,.112,-.006,.052),(1.683,.096,.102,-.006,.05)]
    prev=None
    for j,(z,rx,ry,cx,gap) in enumerate(rows):
        start=asin(gap/ry)
        unit=trim/sqrt2(rx*sin(start),ry*cos(start))
        half=[start,start+unit*.3,start+unit,start+unit*1.22]
        half.extend([half[-1]+(pi-half[-1])*k/24 for k in range(1,25)])
        angles=half+[2*pi-a for a in reversed(half[:-1])]
        ring=[]
        for a in angles:
            k=max(0,min(1,(1.23-z)/1.04))
            flutes=.013*k*cos(12*a+.7*sin(3*a))+.006*(.1+k)*sin(9*a)**2
            dr=flutes+.003*math.cos(7*a)*sin(z*8)
            x=cx+(rx+dr)*cos(a)
            y=(ry+dr)*sin(a)
            h=z+.004*k*cos(8*a)
            ring.append(p.pt((x,y,h)))
        if prev:
            p.band(prev,ring,last,z,lambda i:1 if j in (1,2) or i<2 or i>=len(ring)-3 else 0)
        prev=ring;last=z
    for s in (-1,1):
        # Sleeve tube, cut orthogonal to the forearm at the cuff.
        samples=[(-.061,.518,1.049,.114),(-.061,.514,1.056,.114),
             (-.061,.518-cuff*.51,1.049+cuff*.86,.112),(-.061,.494,1.089,.111),
             (-.063,.433,1.193,.098),(-.057,.341,1.335,.087),
             (-.043,.274,1.446,.096),(-.031,.218,1.526,.105),
             (-.031,.183,1.561,.086),(-.031,.15,1.579,.058),(-.031,.129,1.582,.028)]
        prev=None
        for j,(x,y,z,r) in enumerate(samples):
            ring=[]
            for i in range(32):
                a=i*pi/16
                rad=r+(.003+.0035*math.sin(j*.31))*sin(7*a+j*.21)+.003*sin(3*a-j*1.3)
                ring.append(p.pt((x+rad*cos(a),s*(y+.855*rad*sin(a)),z+.519*rad*sin(a))))
            if prev:p.band(prev,ring,last,z,1 if j<=2 else 0,True,s<0,.57)
            prev=ring;last=z
    return p
def sqrt2(a,b):return math.hypot(a,b)
def hood(raised):
    p=Pattern()
    if raised:
        # Sections run from one lapel over the forehead to the opposite lapel.
        rows=[(.196,.186,1.832,.286),(.188,.19,1.834,.29),(.174,.195,1.834,.295),
              (.163,.2,1.837,.3),(.122,.209,1.844,.307),(.05,.219,1.847,.316),
              (-.043,.219,1.853,.312),(-.118,.218,1.849,.294),(-.174,.202,1.838,.257),
              (-.217,.155,1.826,.2),(-.257,.103,1.83,.132),(-.296,.06,1.857,.078),
              (-.331,.03,1.886,.03),(-.349,.003,1.903,.004)]
        prev=None
        for j,(x,ry,z,rz) in enumerate(rows):
            ring=[]
            for i in range(49):
                start=1.11+.44*min(1,max(0,(j-6)/3))
                a=-start+(pi+2*start)*i/48;h=sin(a);k=max(0,1-j/7)
                side=cos(a)
                low=max(0,-h)
                fold=.01*sin(4*a+.4*j)*low+.004*cos(7*a-.32*j)
                px=x+k*(.078*h-.03*side**2)+fold
                py=(ry+fold+.034*low)*side
                pz=z+rz*h+.011*abs(h)**6+.007*cos(5*a+.27*j)
                if h<0:
                    f=low**2.7
                    py*=1+f*(.7-1.22*k)
                    px+=.024*f
                    pz+=.039*f
                if j>=8:
                    fac=min(1,(j-7)/6)
                    px=x+fold*(1-fac)
                    py=ry*side
                    pz=z+rz*h-.075*fac
                if j<5 and h<0:
                    pz-=.047*low**4*(1-j/5)
                    px+=.026*low*low*(1-j/5)
                    py+=math.copysign(.044*low**4*(1-j/5),side)
                    if i in (0,48):
                        px=.124-.011*j;py=math.copysign(.079+.009*j,side);pz=1.565+.008*j
                    px+=.009*sin(17*h+1.1*j)*low*low
                head=max(0,min(1,(pz-1.65)/.119))
                ring.append(p.pt((px,py,pz),{'bip01 Head':head,'bip01 Spine2':1-head}))
            if prev:p.band(prev,ring,last,.196-x,1 if j<3 else 0,False,True)
            prev=ring;last=.196-x
        # Close the back below the taper.
        for j in range(6,len(rows)-1):
            l=j*49;r=l+48
            p.f.append([l,r,r+49,l+49]);p.mi.append(0)
            p.uv.extend([(0,0),(.1,0),(.1,.1),(0,.1)])
        p.f.append(ring);p.mi.append(0);p.uv.extend([(.5,.5)]*len(ring))
    else:
        # Folded hood, doubled lip and a hanging point.
        rows=[(1.286,.006,-.211,.0),(1.306,.053,-.221,.018),
              (1.356,.116,-.248,.036),(1.416,.159,-.266,.047),
              (1.478,.188,-.27,.052),(1.533,.202,-.263,.048),
              (1.558,.2,-.257,.042),(1.569,.2,-.252,.038),
              (1.578,.198,-.242,.034),(1.582,.193,-.231,.032),
              (1.557,.184,-.215,.034),(1.528,.174,-.202,.025),
              (1.55,.155,-.187,.02),(1.614,.133,-.156,.012),
              (1.672,.117,-.111,.006),(1.685,.09,-.079,.002)]
        prev=None
        for j,(z,width,x,curve) in enumerate(rows):
            ring=[]
            for i in range(33):
                t=(i-16)/16
                k=min(1,j/5,max(0,(15-j)/4))
                side=abs(t)**1.8
                px=x+side*(.12*k+.029)+k*.014*sin(t*11+j*.47)
                py=width*t*(1-.16*side*k)
                pz=z+side*(.067*k+curve*.52)-k*.074*(1-t*t)
                px+=.026*(1-min(j/3,1))+.023*exp(-((j-4)/.86)**2)*(1-side)
                if 5<=j<=9:px-=.032*(1-side)
                if j>=10:px-=.009*(1-side)
                if j>=13:
                    px+=.024*side
                    pz-=.022*side
                if j in (7,8,9,10):
                    pz-=.036*side
                if j<=2:px-=.011
                if 6<=j<=9:pz-=.004*(j-6)*side
                ring.append(p.pt((px,py,pz),{'bip01 Spine2':.88,'bip01 Neck':.12}))
            if prev:p.band(prev,ring,last,j*.038,1 if j in (7,8,9) else (2 if 10<=j<=13 else 0),False,True,.44)
            prev=ring;last=j*.038
    return p
def badge(ob):
    dg=C.evaluated_depsgraph_get()
    ev=ob.evaluated_get(dg)
    mesh=ev.data
    tree=BVHTree.FromPolygons([v.co for v in mesh.vertices],[tuple(f.vertices) for f in mesh.polygons])
    p=Pattern()
    prev=None
    for j in range(9):
        ring=[]
        for i in range(9):
            x,y,z=.46,-.142+.045*(i/8-.5),1.474+.052*(j/8-.5)
            pt,n,idx,_=tree.ray_cast(V((x,y,z)),V((-1,0,0)))
            assert pt and pt.x>.055,(x,y,z,pt)
            f=mesh.polygons[idx]
            w=defaultdict(float)
            for v,k in zip(f.vertices,poly_3d_calc([mesh.vertices[l].co for l in f.vertices],pt)):
                for g in mesh.vertices[v].groups:w[ob.vertex_groups[g.group].name]+=g.weight*max(0,k)
            ring.append(p.pt(pt+V((.0017,0,0)),w))
        if prev:p.band(prev,ring,(j-1)/8,j/8)
        prev=ring
    return p

def setup(scene,prefix,number,up,offset=0,arm=None):
    suit=pattern.build(prefix+' • Robe',scene,[black,lining,lining],arm)
    suit['House']=number
    suit.id_properties_ui('House').update(min=1,max=4,description="1 Gryffindor   2 Slytherin   3 Hufflepuff   4 Ravenclaw")
    suit['Hood']=up
    suit.id_properties_ui('Hood').update(description='Raise hood')
    suit['school_robe']=True
    suit['Hem']=0.0
    suit.id_properties_ui('Hem').update(min=-.08,max=.21,description='Hem lift in metres')
    suit.shape_key_add(name='Rest')
    shape=suit.shape_key_add(name='Hem lift')
    shape.slider_min=-.08;shape.slider_max=.21
    for v in shape.data:
        v.co.z+=max(0,min(1,(1.03-v.co.z)/.79))
    driver(shape,'value',suit,'Hem','v')
    color=shader(prefix+' trim',ctrl=suit)
    suit.data.materials[1]=color
    C.view_layer.update()
    global emblem
    if arm:emblem=badge(suit)
    patch=emblem.build(prefix+' • Crest',scene,[shader(prefix+' crest',ctrl=suit,crest=True)],arm,0,0)
    parts=[suit,patch]
    for idx,form in enumerate(hoods):
        piece=form.build(prefix+(' • Hood up' if idx else ' • Hood down'),scene,[black,color,lining],arm,.006,2)
        for path in ['hide_viewport','hide_render']:
            driver(piece,path,suit,'Hood','not v' if idx else 'v')
        parts.append(piece)
    suit.location.y=offset
    for piece in parts[1:]:
        piece['control']=suit
        piece.parent=suit
    return suit
pattern=garment()
hoods=[hood(False),hood(True)]
suit=setup(main,'V7',1,False,arm=rig)
for i,h in enumerate(houses):
    setup(gallery,h,i+1,bool(i%2),offset=(i-1.5)*1.38)
C.view_layer.objects.active=suit;suit.select_set(True)
C.view_layer.update()

