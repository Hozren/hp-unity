"""School V13. Run this text in Blender, then select a garment and open N > HP2."""
import bpy
from math import sin,cos,tau

PARAMS={
    'Pleats':(16,10,24,'Число складок'),
    'Depth':(.019,.008,.026,'Глубина складок'),
    'Length':(.525,.49,.58,'Длина юбки'),
    'Flare':(1.,.92,1.08,'Ширина подола'),
    'SockHeight':(.82,.58,.89,'Высота гольфов'),
    'KnitFit':(.94,.90,1.0,'Посадка свитера'),
    'ShoeWidth':(.91,.85,1.0,'Ширина туфель')
}

def configure(robe,settings):
    for key,(default,low,high,title) in PARAMS.items():
        value=settings.get(key,default)
        if type(value)!=type(default) or not low<=value<=high:raise ValueError(key)
        robe[key]=value
        robe.id_properties_ui(key).update(min=low,max=high,default=default,description=title)

def cloth(key,color):
    name='School • '+key
    mat=bpy.data.materials.get(name)
    if not mat:
        mat=bpy.data.materials.new(name)
        mat.diffuse_color=(*color,1)
        mat.roughness=.86
    return mat

def rebuild(robe):
    arm=robe.parent
    def joint(name):return arm.data.bones['bip01 '+name].head_local
    hip=joint('Pelvis')
    tailored=arm.name.startswith('skhermioneMesh ')
    scale=hip.z/.96
    def part(kind):
        return next((o for o in arm.children if o.get('part')==kind),None)
    def make(kind,rows,n,mats):
        obj=part(kind)
        m=bpy.data.meshes.new(arm.name+' • '+kind)
        if obj is None:
            obj=bpy.data.objects.new(m.name,m)
            robe.users_collection[0].objects.link(obj)
            obj.parent=arm
            obj['part']=kind
            obj.modifiers.new('Skin','ARMATURE').object=arm
        else:
            old=obj.data
            obj.vertex_groups.clear()
            obj.data=m
            if not old.users:bpy.data.meshes.remove(old)
        verts=[];faces=[];tones=[];weights=[];slots=[]
        for j,(fn,slot) in enumerate(rows):
            for i in range(n):
                p,w,t=fn(i)
                verts.append(p);weights.append(w);tones.append(t)
                if j:
                    a=j*n+i;b=j*n+(i+1)%n
                    faces.append((a,b,b-n,a-n));slots.append(slot)
        m.from_pydata(verts,[],faces)
        for mat in mats:m.materials.append(mat)
        uv=m.uv_layers.new(name='Weave')
        for f,s in zip(m.polygons,slots):
            f.use_smooth=True
            f.material_index=s
            i=f.index%n
            for loop,u in zip(f.loop_indices,(i,i+1,i+1,i)):
                uv.data[loop].uv=(u*4/n,verts[m.loops[loop].vertex_index][2]*3)
        tone=m.attributes.new('ClothShade','FLOAT','POINT')
        tone.data.foreach_set("value",tones)
        for i,w in enumerate(weights):
            for name,value in w.items():
                if value<=0:continue
                name='bip01 '+name
                g=obj.vertex_groups.get(name) or obj.vertex_groups.new(name=name)
                g.add([i],value,'REPLACE')
        m.update()
        return obj
    n=robe['Pleats']*6
    def pleat(i,t):
        # Narrow returns alternate with wider flat panels. The yoke stays smooth.
        profile=(0,.04,.15,.36,.48,.81)
        a=tau*((i//6+profile[i%6]-.69)/robe['Pleats'])
        hollow=(.05,.86,1,.9,.08,0)[i%6]
        ease=min(1,max(0,(t-.09)*2.6))
        depth=robe['Depth']*ease*hollow
        flare=t*(robe['Flare']-1)+1
        x=(.144+.036*t)*flare-depth
        y=(.177+.062*t)*flare-depth
        if tailored:
            # Keep the lateral pleats inside the open robe on a high step.
            x-=.016*sin(a)**2*t
            y-=.014*sin(a)**2*t
        z=.122-robe['Length']*t+.004*cos(a*4)*t
        pt=hip+scale*type(hip)((x*cos(a)+.008,y*sin(a),z))
        # Gradually blend both thighs across the centre instead of splitting the apron.
        side=max(-1,min(1,sin(a)*3.4))
        leg=min(1.,max(0,(t-.09)*2.24))
        if tailored:
            # The visible front pleats must clear the raised kneecap.
            leg*=1-(.39-.34*max(0,cos(a)))*t*t
        w={'Pelvis':1-leg,'L Thigh':leg*(1-side)/2,'R Thigh':leg*(1+side)/2}
        if tailored:
            # Let the front edge hang past the knee when the thigh rises.
            # The soft transition starts below the fixed yoke.
            bend=min(1,max(0,(t-.56)/.44))
            bend=.72*bend*bend*(3-2*bend)*max(0,cos(a))
            for s in ('L ','R '):
                w[s+'Calf']=w[s+'Thigh']*bend
                w[s+'Thigh']*=1-bend
        return pt,w,(1.13-.53*hollow*ease)*(.86 if tailored and t==0 else 1)
    rows=[(lambda i,t=t:pleat(i,t),slot) for t,slot in
          [(0,0),(.055,1),(.07,1),(.16,0),(.26,0),(.42,0),(.62,0),(.8,0),(.965,0),(.984,1),(1,0)]]
    pieces=[make('skirt',rows,n,[cloth('Charcoal',(.105,.108,.125)),cloth('Hem',(.067,.07,.083))])]
    for s in ('L ','R '):
        knee=joint(s+'Calf');ankle=joint(s+'Foot');thigh=joint(s+'Thigh')
        h=robe['SockHeight']
        def leg(i,t,r):
            a=tau*i/24
            center=knee.lerp(thigh,(t-1)*1.28) if t>1 else ankle.lerp(knee,t)
            p=center+scale*type(hip)((r*1.09*cos(a),r*sin(a),0))
            blend=min(1,max(0,(t-.89)/.22))
            foot=min(1,max(0,(.13-t)*5))
            tone=1
            if tailored:
                p.y+=scale*.003*sin(a)*max(0,1-abs(t-.66)/.3)
                tone=1+.09*cos(a*10)-.10*max(0,1-abs(t-h)/.08)
            return p,{s+'Thigh':blend,s+'Calf':1-blend-foot,s+'Foot':foot},tone
        rings=[(1.24,.038,0),(1.10,.052,0),(1,.056,0),(h,.057,0),(h,.062,1),
               (h-.024,.062,1),(h-.041,.062,2),(h-.077,.061,1),(.48,.058,1),
               (.25,.045,1),(.1,.039,1),(.02,.041,1),(-.09,.04,1)]
        pieces.append(make('sock '+s[0],[(lambda i,t=t,r=r:leg(i,t,r),slot) for t,r,slot in rings],24,
                      [cloth('Tights',(.055,.046,.043)),cloth('Rib',(.10,.107,.12)),robe.data.materials[1]]))
    for obj in arm.children:
        kind=obj.get('part')
        if kind not in ('knit','shoe','robe'):continue
        m=obj.data
        base=m.attributes.get('Unfitted')
        if not base:
            base=m.attributes.new('Unfitted','FLOAT_VECTOR','POINT')
            for v in m.vertices:base.data[v.index].vector=v.co
        for v in m.vertices:
            p=m.attributes['Unfitted'].data[v.index].vector.copy()
            if kind=='knit':
                p.y*=1+(robe['KnitFit']-1)*max(0,1-abs(p.z/scale-1.17)/.29)
            elif kind=='shoe':
                a=joint(('L ' if p.y<0 else 'R ')+'Foot')
                p.y=a.y+(p.y-a.y)*robe['ShoeWidth']
                p.x=a.x+(p.x-a.x)*.955
            else:
                room=max(0,1-abs(p.z/scale-.68)/.49)
                p.y*=1+.105*room*robe['Flare']
                p.x+=.045*room*(1 if p.x>0 else -1)
                if tailored and p.x>0 and v.index<910:
                    p.x+=.014*room*min(1,p.x/.13)
                # Both layers travel with the same thigh. Below the knees the
                # outer cloth progressively follows the shin through a stride.
                if p.z<hip.z+.08*scale and abs(p.y)<.4*scale and not (tailored and 910<=v.index<1486):
                    t=(.122+(hip.z-p.z)/scale)/robe['Length']
                    leg=min(1.,max(0,(t-.09)*2.24))
                    side=max(-1,min(1,p.y/(.085*scale)))
                    shin=min(.75,max(0,(t-.94)*1.15))
                    if tailored:
                        # Keep both layers inside the same knee arc. The back
                        # follows the pelvis, leaving heel clearance to Unity.
                        front=min(1,max(0,(p.x/scale+.10)/.32))
                        drop=min(1,max(0,(.94-p.z/scale)/.58))
                        leg*=front*front*(3-2*front)*(1-.535*drop*drop*(3-2*drop))
                        shin=min(.78,max(0,(t-.82)*1.32))
                    for index in [g.group for g in v.groups]:obj.vertex_groups[index].remove([v.index])
                    for name,w in [('Pelvis',1-leg),('L Thigh',leg*(1-side)/2*(1-shin)),
                                   ('R Thigh',leg*(1+side)/2*(1-shin)),
                                   ('L Calf',leg*(1-side)/2*shin),('R Calf',leg*(1+side)/2*shin)]:
                        if w>0:
                            name='bip01 '+name
                            g=obj.vertex_groups.get(name) or obj.vertex_groups.new(name=name)
                            g.add([v.index],w,'REPLACE')
            v.co=p
        m.update()
    return pieces

def selected(context):
    obj=context.object
    if obj:
        arm=obj if obj.type=='ARMATURE' else obj.find_armature()
        if arm:return next((x for x in arm.children if 'Pleats' in x),None)

class SchoolRefit(bpy.types.Operator):
    bl_idname='hp2.refit_skirt'
    bl_label='Обновить форму'
    bl_options={'UNDO'}
    def execute(self,context):
        rebuild(selected(context))
        return {'FINISHED'}

class SchoolPanel(bpy.types.Panel):
    bl_label='Форма с юбкой'
    bl_idname='HP2_PT_skirt'
    bl_space_type='VIEW_3D'
    bl_region_type='UI'
    bl_category='HP2'
    def draw(self,context):
        robe=selected(context)
        if not robe:
            self.layout.label(text='Выберите форму ученицы')
            return
        for key,(_,_,_,title) in PARAMS.items():
            self.layout.prop(robe,'["'+key+'"]',text=title)
        self.layout.operator('hp2.refit_skirt')
        self.layout.prop(robe,'["House"]',text='Факультет')
        self.layout.prop(robe,'["Hood"]',text='Капюшон')

def register():
    for cls in (SchoolRefit,SchoolPanel):bpy.utils.register_class(cls)
if __name__=='__main__':register()
