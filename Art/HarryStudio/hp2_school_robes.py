bl_info = {
    "name": "HP2 School Robes", "category": "3D View",
    "version": (1,0,0), "blender": (4,5,0),
    "location": "3D View > Sidebar > HP2",
}
import bpy
from mathutils import Vector


HOUSES=('Гриффиндор','Слизерин','Пуффендуй','Когтевран')
def control(ctx):
    active=ctx.object
    if active:
        if active.get('school_robe'):return active
        if active.get('control'):return active['control']
    robes=[ob for ob in ctx.scene.objects if ob.get('school_robe')]
    return robes[0] if len(robes)==1 else None

def refresh(ob):
    ob.update_tag()
    for obj in [ob,*ob.children]:
        obj.update_tag()
        for m in obj.data.materials:
            if m and m.use_nodes:m.node_tree.update_tag()
    bpy.context.view_layer.update()

class HP2_OT_house(bpy.types.Operator):
    bl_idname='hp2.house'
    bl_label='Сменить факультет'
    bl_options={'UNDO'}
    choice:bpy.props.IntProperty(min=1,max=4)
    def execute(self,context):
        ob=control(context)
        if not ob:return {'CANCELLED'}
        ob['House']=self.choice
        refresh(ob)
        return {'FINISHED'}

class HP2_OT_hood(bpy.types.Operator):
    bl_idname='hp2.hood'
    bl_label='Капюшон'
    bl_options={'UNDO'}
    def execute(self,context):
        ob=control(context)
        if not ob:return {'CANCELLED'}
        ob['Hood']=not ob['Hood']
        refresh(ob)
        return {'FINISHED'}

def rig_for(ctx):
    o=ctx.object
    if not o:return None
    return o if o.type=='ARMATURE' else o.find_armature()

def fit(scene,target,source):
    """Retarget the sewing pattern by bind-pose joint offsets."""
    src=source.parent
    target_names={b.name.lower():b.name for b in target.data.bones}
    def mapped(name):
        return target_names.get(name.lower())
    if not all(mapped(x) for x in ['bip01 Neck','bip01 Head','bip01 L Hand','bip01 R Hand','bip01 Pelvis']):
        raise ValueError('У модели нет необходимых костей HP2')
    ratio=target.data.bones[mapped('bip01 Neck')].head_local.z/src.data.bones['bip01 Neck'].head_local.z
    pieces=[source,*source.children]
    copies={}
    materials={}
    def remap(data):
        if not data or not data.animation_data:return
        for fc in data.animation_data.drivers:
            for var in fc.driver.variables:
                for t in var.targets:
                    if t.id==source:t.id=copies[source]
    for old in pieces:
        ob=old.copy();ob.data=old.data.copy()
        copies[old]=ob
        scene.collection.objects.link(ob)
        ob.name=target.name+' • '+old.name.split('•')[-1].strip()
        ob.parent=target if old==source else copies[source]
        if old!=source:ob['control']=copies[source]
        for mod in ob.modifiers:
            if mod.type=='ARMATURE':mod.object=target
        for slot in ob.material_slots:
            mat=slot.material
            if mat and mat.node_tree.animation_data:
                if mat not in materials:
                    materials[mat]=mat.copy()
                    remap(materials[mat].node_tree)
                slot.material=materials[mat]
        remap(ob);remap(ob.data.shape_keys)
        for v in ob.data.vertices:
            shift=Vector()
            for g in v.groups:
                name=ob.vertex_groups[g.group].name
                if not mapped(name):continue
                a=src.data.bones[name];b=target.data.bones[mapped(name)]
                shift+=(b.head_local-a.head_local*ratio)*g.weight
            v.co=v.co*ratio+shift
            if ob.data.shape_keys:
                for key in ob.data.shape_keys.key_blocks:
                    point=key.data[v.index];point.co=point.co*ratio+shift
        for group in list(ob.vertex_groups):
            if mapped(group.name):group.name=mapped(group.name)
            else:
                fallback=mapped('bip01 Pelvis')
                default=ob.vertex_groups.get(fallback) or ob.vertex_groups.new(name=fallback)
                for v in ob.data.vertices:
                    for g in v.groups:
                        if g.group==group.index:default.add([v.index],g.weight,'ADD');break
                ob.vertex_groups.remove(group)
        ob.data.update()
    refresh(copies[source])
    return copies[source]

class HP2_OT_fit(bpy.types.Operator):
    bl_idname='hp2.fit_robe'
    bl_label='Примерить на выбранный скелет'
    bl_options={'UNDO'}
    def execute(self,context):
        rig=rig_for(context)
        source=bpy.data.objects.get('V7 • Robe')
        if not rig or not source or not source.get('school_robe'):return {'CANCELLED'}
        try:ob=fit(context.scene,rig,source)
        except ValueError as e:
            self.report({'ERROR'},str(e));return {'CANCELLED'}
        bpy.ops.object.select_all(action='DESELECT')
        ob.select_set(True);context.view_layer.objects.active=ob
        return {'FINISHED'}

class HP2_PT_wardrobe(bpy.types.Panel):
    bl_label='Школьная мантия'
    bl_idname='HP2_PT_wardrobe'
    bl_space_type='VIEW_3D'
    bl_region_type='UI'
    bl_category='HP2'
    @classmethod
    def poll(cls,ctx):return 'V7 • Robe' in bpy.data.objects or control(ctx) is not None
    def draw(self,ctx):
        ui=self.layout
        o=control(ctx)
        if o:
            ui.label(text=o.name,icon='MOD_CLOTH')
            for i,n in enumerate(HOUSES,1):
                ui.operator('hp2.house',text=n,icon='RADIOBUT_ON' if o['House']==i else 'RADIOBUT_OFF',depress=o['House']==i).choice=i
            ui.separator()
            ui.operator('hp2.hood',text='Опустить капюшон' if o['Hood'] else 'Надеть капюшон',icon='ARROW_LEFTRIGHT')
            ui.prop(o,'["Hem"]',text='Подъём подола, м',slider=True)
        else:ui.label(text='Выберите мантию')
        rig=rig_for(ctx)
        if rig and 'V7 • Robe' in bpy.data.objects and not any(p.get('school_robe') and p.parent==rig for p in ctx.scene.objects):
            ui.operator('hp2.fit_robe')
classes=(HP2_OT_house,HP2_OT_hood,HP2_OT_fit,HP2_PT_wardrobe)
def register():
    for cls in classes:bpy.utils.register_class(cls)
def unregister():
    for cls in reversed(classes):bpy.utils.unregister_class(cls)
