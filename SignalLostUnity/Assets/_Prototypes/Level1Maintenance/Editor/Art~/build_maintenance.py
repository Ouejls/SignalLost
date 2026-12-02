"""P1-1 L1 + reusable first-person manipulator. Blender --background --python this_file.

Metres; authored in Unity coordinates. No existing scene or asset is overwritten
except this generator's named exports. ArtSource remains outside version control.
"""
import bpy
import bmesh
import json
import math
from pathlib import Path
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[6]
L1 = ROOT / 'SignalLostUnity/Assets/_Prototypes/Level1Maintenance/Meshes'
ARM = ROOT / 'SignalLostUnity/Assets/_Core/Art/FirstPersonArm/Meshes'
SOURCE = ROOT / 'ArtSource/Level1Maintenance'
for path in (L1, ARM, SOURCE): path.mkdir(parents=True, exist_ok=True)
scene = bpy.data.scenes.new('L1 · Routine Maintenance · P1-1')
bpy.context.window.scene = scene
scene.unit_settings.system = 'METRIC'
scene.unit_settings.scale_length = 1
kit_collection = bpy.data.collections.new('00 · Export modules')
scene.collection.children.link(kit_collection)
preview = bpy.data.collections.new('01 · Assembly')
scene.collection.children.link(preview)

def to_b(v): return (-v[0], -v[2], v[1])
def material(name, color, metal=0, smooth=.55, glow=0):
    rgb = tuple(int(color[i:i+2], 16)/255 for i in (0,2,4))
    rgb = tuple(c/12.92 if c < .04045 else ((c+.055)/1.055)**2.4 for c in rgb)
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.diffuse_color = (*rgb,1)
    node = m.node_tree.nodes.get('Principled BSDF')
    for key,value in [('Base Color',(*rgb,1)),('Metallic',metal),('Roughness',1-smooth),
                      ('Emission Color',(*rgb,1)),('Emission Strength',glow)]:
        node.inputs[key].default_value=value
    return m

MATS = [material('M_WarmWhite_Matte','F0F0E9'), material('M_LightGray_Matte','D4D7D8',smooth=.65),
        material('M_Silver_Brushed','92999D',.3,.5), material('M_SafetyOrange','E77D35'),
        material('M_Maintenance_Recess','343F44',.15,.35),
        material('M_Emissive_Cyan','43BFC8',glow=1.3), material('M_Status','61E599',glow=1.1)]
WHITE,GRAY,STEEL,ORANGE,DARK,CYAN,STATUS=range(7)

class MeshBuilder:
    def __init__(self): self.vertices,self.faces,self.slots=[],[],[]
    def solid(self,verts,faces,mat):
        offset=len(self.vertices)
        self.vertices.extend(verts)
        self.faces.extend(tuple(offset+i for i in f) for f in faces)
        self.slots.extend([mat]*len(faces))
    def box(self,p,size,mat):
        x,y,z=(s/2 for s in size)
        self.solid([(p[0]+a,p[1]+b,p[2]+c) for a,b,c in
                    [(-x,-y,-z),(x,-y,-z),(x,y,-z),(-x,y,-z),(-x,-y,z),(x,-y,z),(x,y,z),(-x,y,z)]],
                   [(0,3,2,1),(4,5,6,7),(0,1,5,4),(3,7,6,2),(0,4,7,3),(1,2,6,5)],mat)
    def cylinder(self,p,r,length,mat,axis='z',sides=16):
        verts=[]
        for h in (-length/2,length/2):
            for i in range(sides):
                a=i*2*math.pi/sides
                q=(r*math.cos(a),r*math.sin(a),h)
                if axis=='y': q=(q[0],q[2],q[1])
                if axis=='x': q=(q[2],q[0],q[1])
                verts.append(tuple(p[k]+q[k] for k in range(3)))
        self.solid(verts,[tuple(range(sides-1,-1,-1)),tuple(range(sides,2*sides))]+
                   [(i,(i+1)%sides,(i+1)%sides+sides,i+sides) for i in range(sides)],mat)
    def ring(self,p,outer,inner,length,mat,axis='z',sides=24):
        verts=[]
        for h,r in [(-length/2,outer),(-length/2,inner),(length/2,outer),(length/2,inner)]:
            for i in range(sides):
                a=i*2*math.pi/sides
                q=(r*math.cos(a),r*math.sin(a),h)
                if axis=='x': q=(q[2],q[0],q[1])
                if axis=='y': q=(q[0],q[2],q[1])
                verts.append(tuple(p[k]+q[k] for k in range(3)))
        faces=[]
        for i in range(sides):
            j=(i+1)%sides
            faces.extend([(i,j,j+sides,i+sides),(i+2*sides,i+3*sides,j+3*sides,j+2*sides),
                          (i,i+2*sides,j+2*sides,j),(i+sides,j+sides,j+3*sides,i+3*sides)])
        self.solid(verts,faces,mat)
    def frame(self,p,size,border,depth,mat):
        w,h=size; x,y,z=p
        self.box((x,y-h/2+border/2,z),(w,border,depth),mat)
        self.box((x,y+h/2-border/2,z),(w,border,depth),mat)
        for side in (-1,1): self.box((x+side*(w-border)/2,y,z),(border,h-2*border,depth),mat)
    def cable(self,points,r,mat):
        verts=[]; sides=8
        for i,p in enumerate(points):
            direction=(Vector(points[min(i+1,len(points)-1)])-Vector(points[max(0,i-1)])).normalized()
            ref=Vector((0,1,0)) if abs(direction.y)<.9 else Vector((0,0,1))
            right=direction.cross(ref).normalized(); up=right.cross(direction).normalized()
            for j in range(sides):
                a=j*2*math.pi/sides
                verts.append(tuple(Vector(p)+r*(right*math.cos(a)+up*math.sin(a))))
        faces=[tuple(range(sides-1,-1,-1)),tuple(range((len(points)-1)*sides,len(points)*sides))]
        for k in range(len(points)-1):
            for j in range(sides):
                n=(j+1)%sides
                faces.append((k*sides+j,k*sides+n,(k+1)*sides+n,(k+1)*sides+j))
        self.solid(verts,faces,mat)
    def fastener(self,p,r=.018):
        self.cylinder(p,r*1.3,.009,DARK)
        self.cylinder((p[0],p[1],p[2]-.007),r,.013,STEEL,sides=6)
        self.box((p[0],p[1],p[2]-.014),(r,.003,.002),DARK)
    def make(self,name,bevel=.004):
        mesh=bpy.data.meshes.new(name)
        mesh.from_pydata([to_b(v) for v in self.vertices],[],self.faces)
        for m in MATS: mesh.materials.append(m)
        for p,slot in zip(mesh.polygons,self.slots): p.material_index=slot
        bm=bmesh.new(); bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        bm.to_mesh(mesh); bm.free(); mesh.update()
        obj=bpy.data.objects.new(name,mesh); kit_collection.objects.link(obj)
        bpy.ops.object.select_all(action='DESELECT'); obj.select_set(True)
        bpy.context.view_layer.objects.active=obj
        if bevel:
            mod=obj.modifiers.new('Machined edge highlights','BEVEL')
            mod.width=bevel; mod.segments=2
            bpy.ops.object.modifier_apply(modifier=mod.name)
        normal=obj.modifiers.new('Weighted panel normals','WEIGHTED_NORMAL')
        normal.keep_sharp=True; normal.weight=40
        bpy.ops.object.modifier_apply(modifier=normal.name)
        bpy.ops.object.material_slot_remove_unused()
        obj.select_set(False)
        return obj

kit={}; instances=[]
def module(name,b,bevel=.004): kit[name]=b.make(name,bevel)
def place(mesh,group='Station',p=(0,0,0),role='body'):
    instances.append(dict(mesh=mesh,group=group,position=p,role=role))

# Workstation: open cabinet carcass, recessed busbars and load-bearing mounting feet.
b=MeshBuilder()
b.box((0,1.5,.44),(3.98,3,.16),WHITE)
for x in (-1.88,1.88):
    b.box((x,1.5,.30),(.10,2.80,.12),STEEL)
    for y in (.30,1.50,2.70): b.fastener((x,y,.225),.025)
b.frame((-.45,1.93,.025),(2.64,1.86),.10,.51,WHITE)
b.frame((-.45,1.93,-.245),(2.47,1.68),.035,.026,DARK)
b.box((-.45,1.93,.255),(2.44,1.64,.055),GRAY)
for y in (1.23,2.60):
    b.box((-.45,y,.13),(2.35,.035,.06),ORANGE)
    for x in (-1.48,-.68,.12,.58): b.fastener((x,y,.085),.015)
for x in (-1.63,.73):
    b.box((x,1.93,-.29),(.045,1.48,.04),STEEL)
    for y in (1.48,2.38): b.fastener((x,y,-.32),.017)
b.box((-.45,2.74,-.26),(2.44,.18,.10),WHITE)
for x in (-1.70,.80):
    for y in (1.39,2.04,2.52):
        b.cylinder((x,y,-.44),.043,.19,STEEL,axis='y')
        b.ring((x,y-.06,-.44),.047,.040,.014,DARK,axis='y')
module('SM_L1_Cabinet',b); place('SM_L1_Cabinet')

b=MeshBuilder()
# Real steel legs and braces carry the full bench load into the floor.
b.box((0,.76,-.54),(3.78,.14,1.55),GRAY)
b.box((0,.845,-.65),(3.55,.028,1.19),WHITE)
b.box((0,.72,-1.33),(3.78,.18,.07),STEEL)
b.box((0,.79,-1.374),(3.62,.035,.014),ORANGE)
for x in (-1.63,1.63):
    for z in (-1.13,.03):
        b.box((x,.37,z),(.10,.70,.10),STEEL)
        b.box((x,.045,z),(.24,.07,.23),GRAY)
    b.box((x,.30,-.55),(.07,.08,1.20),STEEL)
    for z in (-1.09,-.05): b.fastener((x,.67,z),.024)
for x in (-.75,.12,.99):
    b.box((x,.866,-.92),(.65,.012,.46),DARK)
    b.frame((x,.875,-.92),(.64,.012),.004,.42,GRAY)
for i in range(15): b.box((-.28+i*.042,.865,-.235),(.018,.008,.11),STEEL)
module('SM_L1_Workbench',b); place('SM_L1_Workbench')

b=MeshBuilder()
b.box((1.41,1.90,.10),(.76,1.80,.15),WHITE)
for y in (1.35,2.52):
    b.box((1.41,y,-.16),(.78,.07,.55),STEEL)
    b.box((1.41,y+.055,-.405),(.78,.07,.035),GRAY)
for x in (1.08,1.74):
    b.box((x,1.94,-.02),(.045,1.1,.075),STEEL)
    for y in (1.45,2.42): b.fastener((x,y,-.066),.018)
b.box((1.41,2.65,-.018),(.48,.16,.018),GRAY)
module('SM_L1_SpareRack',b); place('SM_L1_SpareRack')

b=MeshBuilder()
for x in (-1.84,1.84):
    b.cylinder((x,1.55,.08),.058,2.65,STEEL,'y',20)
    for y in (.5,1.2,1.9,2.6):
        b.ring((x,y,.08),.08,.055,.045,GRAY,'y')
        b.box((x,y,.19),(.12,.08,.15),GRAY)
    b.cable([(x,2.85,.08),(x,2.9,-.04),(x*.90,2.9,-.09),(x*.82,2.78,-.09)],.025,DARK)
module('SM_L1_ServiceConduits',b); place('SM_L1_ServiceConduits')

# Cover is authored around the existing left-side hinge, front towards -Z.
b=MeshBuilder()
b.box((1.25,0,0),(2.49,1.60,.095),WHITE)
b.frame((1.25,0,.052),(2.34,1.46),.026,.025,DARK)
b.box((1.25,.02,-.053),(1.94,1.10,.016),GRAY)
b.box((1.25,-.48,-.069),(1.89,.045,.016),ORANGE)
for x in (.13,2.37):
    b.box((x,0,-.060),(.068,.71,.018),STEEL)
    for y in (-.25,0,.25): b.box((x,y,-.073),(.04,.038,.012),DARK)
for i in range(12): b.box((.75+i*.09,.39,-.068),(.047,.016,.014),DARK)
for x in (.15,2.35):
    for y in (-.67,.67): b.fastener((x,y,-.058),.013)
module('SM_L1_ServiceCover',b); place('SM_L1_ServiceCover','Cover')

# Identical A/B/C cartridges; no fault-revealing damage or unique B decoration.
b=MeshBuilder()
b.box((0,0,0),(.60,.86,.26),WHITE)
b.box((0,0,-.145),(.49,.73,.04),GRAY)
for x in (-.285,.285):
    b.box((x,0,.025),(.025,.78,.30),STEEL)
for x in (-.20,.20):
    for y in (-.32,.32): b.fastener((x,y,-.170),.012)
for i in range(7):
    b.box((-.18+i*.06,-.275,-.168),(.028,.105,.014),DARK)
    b.box((-.18+i*.06,-.275,-.178),(.014,.084,.011),STEEL)
for i in range(9): b.box((-.19+i*.047,0,.153),(.018,.69,.055),STEEL)
b.box((0,.30,.195),(.40,.09,.04),DARK)
for x in (-.135,-.045,.045,.135): b.cylinder((x,.3,.235),.018,.075,STEEL,sides=12)
module('SM_L1_ModuleCase',b)
b=MeshBuilder()
for x in (-.145,.145): b.box((x,-.09,-.195),(.045,.085,.10),STEEL)
b.box((0,-.09,-.24),(.32,.065,.07),STEEL)
for i in range(9): b.box((-.095+i*.024,-.09,-.278),(.007,.043,.008),DARK)
module('SM_L1_ModuleGrip',b,.003)
b=MeshBuilder(); b.box((-.25,.35,.06),(.12,.20,.30),ORANGE)
b.box((-.25,.35,-.096),(.060,.11,.015),GRAY)
module('SM_L1_ModuleKey',b)
b=MeshBuilder(); b.box((.17,.25,-.175),(.034,.13,.018),STATUS)
module('SM_L1_ModuleStatus',b,.003)

b=MeshBuilder()
b.frame((0,0,.015),(.72,1.08),.045,.11,GRAY)
b.box((0,0,.08),(.62,.97,.04),DARK)
b.box((-.25,.36,-.035),(.10,.15,.045),ORANGE)
for x in (-.25,.25): b.box((x,-.03,-.02),(.035,.77,.055),STEEL)
for x in (-.135,-.045,.045,.135): b.ring((x,.30,.045),.025,.017,.035,STEEL,sides=12)
module('SM_L1_ModuleSocket',b)
for i in range(4):
    group='Module'+str(i)
    for name,role in [('Case','body'),('Grip','grip'),('Key','body'),('Status','lamp')]:
        place('SM_L1_Module'+name,group,role=role)
    if i<3: place('SM_L1_ModuleSocket','Slot'+str(i))

# Captive hex drive: true open socket, flange, shaft and visible thread rings.
b=MeshBuilder()
b.ring((0,0,-.018),.089,.038,.057,STEEL,sides=6)
b.ring((0,0,.018),.099,.030,.015,STEEL,sides=24)
b.cylinder((0,0,-.012),.037,.004,DARK,sides=6)
b.box((0,.058,-.049),(.042,.008,.006),ORANGE)
module('SM_L1_BoltHead',b,.002)
b=MeshBuilder(); b.cylinder((0,0,.075),.028,.14,STEEL)
for i in range(9): b.ring((0,0,.024+i*.014),.034,.027,.005,STEEL,sides=12)
module('SM_L1_BoltThread',b,.001)
for i in range(3):
    place('SM_L1_BoltHead','Bolt'+str(i),role='grip')
    place('SM_L1_BoltThread','Bolt'+str(i))

# Shared manipulator: serviceable drive housing, wrist flange and opposed jaws.
b=MeshBuilder()
b.box((0,-.015,-.105),(.23,.18,.21),WHITE)
b.box((0,0,-.238),(.16,.13,.08),STEEL)
b.ring((0,0,-.297),.092,.057,.044,WHITE)
b.cylinder((0,0,-.343),.059,.070,STEEL,sides=24)
b.ring((0,0,-.375),.063,.050,.015,ORANGE)
b.box((0,.083,-.10),(.165,.026,.12),GRAY)
b.box((0,.101,-.12),(.070,.012,.018),CYAN)
b.box((0,-.015,.008),(.20,.12,.025),STEEL)
for x in (-.073,.073):
    b.fastener((x,.04,-.217),.010)
    b.box((x,-.015,.032),(.028,.075,.025),DARK)
for i in range(5): b.box((-.064+i*.032,.093,-.061),(.014,.014,.038),DARK)
module('SM_Arm_Gripper',b,.005); place('SM_Arm_Gripper','Gripper')
for side,name in [(-1,'Left'),(1,'Right')]:
    b=MeshBuilder()
    b.box((0,0,-.026),(.052,.12,.20),STEEL)
    b.box((side*.009,0,-.071),(.035,.10,.13),WHITE)
    b.box((-side*.023,0,.068),(.045,.105,.062),ORANGE)
    for i in range(5): b.box((-side*.046,-.038+i*.019,.07),(.006,.006,.044),DARK)
    b.cylinder((0,0,-.090),.030,.064,STEEL,'x',16)
    module('SM_Arm_'+name+'Jaw',b,.003)
    place('SM_Arm_'+name+'Jaw',name+'Finger')

# Link units are 1m along +Z, with separate unscaled rotary joints at each end.
for name,width in [('UpperLink',.16),('Forearm',.12)]:
    b=MeshBuilder()
    b.box((0,0,.35),(width,.12,.55),WHITE)
    b.box((0,0,.78),(width*.6,.075,.38),STEEL)
    for x in (-width*.6,width*.6):
        b.cylinder((x,-.018,.46),.019,.66,STEEL)
        b.cylinder((x,-.018,.24),.030,.28,GRAY)
        b.ring((x,-.018,.38),.033,.018,.025,ORANGE)
    b.box((0,.071,.24),(width*.75,.016,.20),GRAY)
    b.box((0,.082,.24),(width*.55,.009,.022),ORANGE)
    for i in range(5): b.box((0,.068,.43+i*.033),(width*.65,.012,.012),DARK)
    b.cable([(width*.6,.05,.08),(width*.75,.10,.25),(width*.75,.11,.50),(width*.6,.07,.76),(0,.045,.96)],.012,DARK)
    module('SM_Arm_'+name,b,.004); place('SM_Arm_'+name,name)
for name,r in [('Base',.14),('Elbow',.105)]:
    b=MeshBuilder()
    b.cylinder((0,0,0),r,.18,WHITE,'x',24)
    for x in (-.097,.097):
        b.ring((x,0,0),r*.8,r*.54,.018,STEEL,'x')
        b.cylinder((x,0,0),r*.4,.025,ORANGE,'x',12)
    b.box((0,-r*.65,.02),(.14,.12,.17),STEEL)
    module('SM_Arm_'+name,b,.005); place('SM_Arm_'+name,name)

arm_names={name for name in kit if name.startswith('SM_Arm_')}
def export(names,path):
    bpy.ops.object.select_all(action='DESELECT')
    for name in sorted(names): kit[name].select_set(True)
    bpy.context.view_layer.objects.active=kit[sorted(names)[0]]
    bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,object_types={'MESH'},
        axis_forward='-Z',axis_up='Y',bake_space_transform=True,apply_scale_options='FBX_SCALE_ALL',
        use_triangles=True,bake_anim=False,use_custom_props=False,mesh_smooth_type='OFF')
export(arm_names,ARM/'SM_FirstPersonArm.fbx')
export(set(kit)-arm_names,L1/'SM_MaintenanceKit.fbx')
layout=dict(version=1,units='metres',instances=instances,
            arm=dict(anchor=[1.45,.30,-2.45],wrist=[0,0,-.39]),
            modules=sorted(kit))
(L1/'maintenance_layout.json').write_text(json.dumps(layout,indent=2),encoding='utf-8')

# Save a labelled assembled source scene, not a pile of overlapping kit modules.
origins={'Station':(0,0,0),'Cover':(-1.70,1.93,-.52),
         'Gripper':(.55,1.38,-1.00),'LeftFinger':(.41,1.38,-.90),'RightFinger':(.69,1.38,-.90),
         'Base':(1.45,.30,-2.45),'Elbow':(1.55,.65,-1.80)}
for i,x in enumerate((-1.25,-.45,.35,1.41)):
    origins['Module'+str(i)]=(x,1.93,-.26)
    if i<3: origins['Slot'+str(i)]=(x,1.93,-.26)
for i,p in enumerate([(-1.45,2.53,-.63),(.55,2.53,-.63),(-.45,1.30,-.63)]): origins['Bolt'+str(i)]=p
for item in instances:
    if item['group'] in ('UpperLink','Forearm'): continue
    obj=bpy.data.objects.new(item['group']+' · '+item['mesh'],kit[item['mesh']].data)
    preview.objects.link(obj)
    origin=origins[item['group']]
    obj.location=to_b(tuple(origin[i]+item['position'][i] for i in range(3)))
    if item['group']=='Module3': obj.rotation_euler[1]=math.radians(65)
for name,a,c in [('UpperLink',(1.45,.30,-2.45),(1.55,.65,-1.80)),('Forearm',(1.55,.65,-1.80),(.55,1.38,-1.39))]:
    obj=bpy.data.objects.new(name,kit['SM_Arm_'+name].data); preview.objects.link(obj)
    obj.location=to_b(a); delta=Vector(to_b(c))-Vector(to_b(a))
    obj.rotation_euler=delta.to_track_quat('-Y','Z').to_euler(); obj.scale.y=delta.length
kit_collection.hide_render=True; kit_collection.hide_viewport=True
scene.world=bpy.data.worlds.new('Neutral engineering ambience'); scene.world.use_nodes=True
scene.world.node_tree.nodes.get('Background').inputs[0].default_value=(.20,.22,.24,1)
scene.world.node_tree.nodes.get('Background').inputs[1].default_value=.4
for p,power,size in [((-1,3,-3),400,4),((3,2,-1),180,3)]:
    data=bpy.data.lights.new('Soft inspection lighting','AREA'); data.energy=power; data.shape='DISK'; data.size=size
    obj=bpy.data.objects.new(data.name,data); scene.collection.objects.link(obj); obj.location=to_b(p)
    obj.rotation_euler=(Vector(to_b((0,1.5,0)))-obj.location).to_track_quat('-Z','Y').to_euler()
data=bpy.data.cameras.new('CAM_Hero'); camera=bpy.data.objects.new(data.name,data)
scene.collection.objects.link(camera); camera.location=to_b((0,1.82,-3.6))
camera.rotation_euler=Vector(to_b((0,-.015,1))).to_track_quat('-Z','Y').to_euler()
data.lens=32; scene.camera=camera
scene.render.engine='CYCLES'; scene.cycles.samples=32; scene.cycles.use_denoising=True
scene.render.resolution_x=1600; scene.render.resolution_y=900; scene.render.resolution_percentage=100
scene.view_settings.view_transform='AgX'
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/'L1_Maintenance.blend'))
stats={n:sum(len(p.vertices)-2 for p in o.data.polygons) for n,o in kit.items()}
(SOURCE/'geometry.json').write_text(json.dumps(stats,indent=2))
print(json.dumps(dict(source=str(SOURCE),modules=len(kit),triangles=sum(stats.values()),instances=len(instances))))
