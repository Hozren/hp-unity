"""Re-cut the raised hood of the V7 master and all four wardrobe presets."""
from pathlib import Path
from math import sin, cos, pi, exp
import bpy, bmesh
from mathutils import Vector

ROOT = Path(__file__).resolve().parent
# Height, front edge, back, half-opening, width, rise towards crown.
# Units in metres. The last row is the seam across the crown.
PROFILE = [
 (1.563,.121,-.158,.078,.181,.049),
 (1.584,.130,-.169,.088,.180,.046),
 (1.614,.141,-.170,.102,.172,.042),
 (1.650,.153,-.154,.111,.164,.030),
 (1.676,.160,-.142,.117,.156,.025),
 (1.710,.169,-.143,.124,.152,.017),
 (1.744,.176,-.157,.131,.156,.013),
 (1.780,.184,-.172,.139,.160,.009),
 (1.820,.194,-.181,.143,.168,.004),
 (1.866,.202,-.189,.145,.171,.002),
 (1.913,.214,-.196,.142,.173,.000),
 (1.954,.230,-.201,.135,.175,.001),
 (1.988,.247,-.201,.121,.172,.008),
 (2.020,.260,-.197,.104,.161,.017),
 (2.045,.271,-.185,.075,.136,.034),
 (2.062,.277,-.170,.044,.098,.055),
 (2.071,.278,-.153,.019,.049,.076),
 (2.073,.278,-.141,.005,.012,.083),
 (2.074,.278,-.138,0,0,.086)]
U=[0,.013,.048,.065]+[.1+.90*i/30 for i in range(31)]

def pattern(row,u,sign):
    z,front,back,gap,breadth,rise=PROFILE[row]
    arc=sin(pi*u)
    # Soft diagonal darts spring from the shoulder to the back of the cheek.
    g=lambda a,b:exp(-(a/b)**2)
    k=u-.23-1.29*(z-1.66)+.022*sign
    pleat=(.018*g(k+.076,.073)-.029*g(k,.044)+.013*g(k-.068,.07))*g(z-1.74,.147)
    pleat+=.006*sin(21*u-10*z+sign*.7)*g(z-1.69,.16)
    pleat+=.009*g(u-.098,.032)*g(z-1.86,.255)-.006*g(u-.145,.026)*g(z-1.84,.2)
    pleat+=.006*sin(3.4*pi*u+sign*.4)*g(z-1.99,.092)
    p=.43*u+.57*(1-cos(pi*u))*.5
    x=front+(back-front)*p
    # Keep the back tangent continuous where the two panels join.
    x-=.43*(front-back)*u**6*(1-u)
    y=gap*cos(pi*u*.5)**5+breadth*arc
    y+=pleat*min(1,arc*6)*min(1,breadth/.09)
    y+=.0035*sin(pi*(row/18))*cos(2*pi*u)*g(u,.056)
    z+=rise*(1-(1-u)**2)
    z+=.008*arc*sin(7*u+row*.42+sign*.18)*min(1,breadth/.065)
    z+=.006*arc*cos(3*pi*u)*g(row-17,2.2)
    x+=.005*sin(21*u+z*11)*g(u-.88,.22)*g(z-1.75,.148)
    if row==len(PROFILE)-1 or u==1:y=0
    return Vector((x,y*sign,z))

def make_mesh():
    pts=[];faces=[];uv=[];slots=[];shared={}
    for sign in (-1,1):
        prev=None
        for j in range(len(PROFILE)):
            row=[]
            for i,u in enumerate(U):
                key=(j,i,0 if j==len(PROFILE)-1 or i==len(U)-1 else sign)
                if key not in shared:
                    shared[key]=len(pts)
                    pts.append(pattern(j,u,sign))
                row.append(shared[key])
            if prev:
                for i in range(len(U)-1):
                    ids=[prev[i],prev[i+1],row[i+1],row[i]]
                    coords=[(U[q]*.63,PROFILE[r][0]-1.56) for q,r in
                            [(i,j-1),(i+1,j-1),(i+1,j),(i,j)]]
                    if sign<0:ids.reverse();coords.reverse()
                    faces.append(ids);uv.extend(coords);slots.append(int(i<2))
            prev=row
    # Relax the corner where both seams converge, without moving the face opening.
    adjacent=[set() for _ in pts]
    for face in faces:
        for a,b in zip(face,face[1:]+face[:1]):
            adjacent[a].add(b)
            adjacent[b].add(a)
    corner=Vector((-.138,0,2.16))
    weights={i:.62*(1-(v-corner).length/.13)**2 for i,v in enumerate(pts) if (v-corner).length<.13}
    for _ in range(22):
        prev=pts.copy()
        for i,w in weights.items():
            avg=sum((prev[n] for n in adjacent[i]),Vector())/len(adjacent[i])
            pts[i]=prev[i].lerp(avg,w)
    # Round the rear crown over a soft spherical cap.
    center=Vector((-.080,0,2.037))
    for v in pts:
        if v.x<-.025 and v.z>2.076:
            d=v-center
            excess=d.length-.117
            blend=min(1,(-.025-v.x)/.055)*min(1,(v.z-2.076)/.055)
            v-=d.normalized()*(excess+(excess**2+.018**2)**.5)*.5*blend
    m=bpy.data.meshes.new('V8 • Raised hood | two panels')
    m.from_pydata(pts,[],faces)
    layer=m.uv_layers.new(name='Tailoring')
    for l,v in zip(layer.data,uv):l.uv=v
    for f,k in zip(m.polygons,slots):f.material_index=k;f.use_smooth=True
    m.update()
    return m

def wool(template):
    mat=template.copy();mat.name='V8 • Brushed black wool'
    nt=mat.node_tree
    shader=nt.nodes.get('Principled BSDF')
    shader.inputs['Specular IOR Level'].default_value=.11
    shader.inputs['Sheen Weight'].default_value=.105
    shader.inputs['Sheen Roughness'].default_value=.72
    shader.inputs['Roughness'].default_value=.92
    for node in nt.nodes:
        if node.type=='NORMAL_MAP':node.inputs[0].default_value=.54
        if node.type=='VECT_MATH' and node.operation=='SCALE':node.inputs['Scale'].default_value=2.3
    return mat

def rebuild():
    assert Path(bpy.data.filepath).name=='Harry_HD_v7.blend'
    master=make_mesh()
    cloth=wool(bpy.data.objects['V7 • Hood up'].data.materials[0])
    hoods=[o for o in bpy.data.objects if o.get('uniform_part') and o.name.endswith(' • Hood up')]
    assert len(hoods)==5
    for ob in hoods:
        mats=list(ob.data.materials);mats[0]=cloth
        ob.data=master.copy()
        for mat in mats:ob.data.materials.append(mat)
        head=ob.vertex_groups.new(name='bip01 Head')
        neck=ob.vertex_groups.new(name='bip01 Neck')
        torso=ob.vertex_groups.new(name='bip01 Spine2')
        for v in ob.data.vertices:
            h=max(0,min(1,(v.co.z-1.634)/.142))
            h=h*h*(3-2*h)
            n=.28*(1-h)
            for g,w in [(head,h),(neck,n),(torso,1-h-n)]:
                if w>0:g.add([v.index],w,'REPLACE')
    bpy.data.meshes.remove(master)
    for s in bpy.data.scenes:
        if s.name.startswith('05 • '):s.name='05 • V8 | Harry'
        if s.name.startswith('06 • '):s.name='06 • V8 | Four Houses'
    bpy.context.view_layer.update()
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            r=area.spaces.active.region_3d
            r.view_location=(0,0,1.785)
            r.view_rotation=Vector((-.37,1,-.04)).to_track_quat('-Z','Y')
            r.view_distance=1.12
            r.view_perspective='ORTHO'
    target=ROOT/'Harry_HD_v8.blend'
    if target.exists() and '--replace' not in __import__('sys').argv:raise FileExistsError(target)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(target),compress=True,relative_remap=False)

if __name__=='__main__':rebuild()
