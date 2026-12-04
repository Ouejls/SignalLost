"""SL-1 spatial concept. Run with Blender --background --python this_file.

Creates a NEW scene; leaves existing scenes and their objects intact.
Source is tracked; generated .blend/PNG/JSON live in ignored ArtSource/.
All dimensions are metres. +X is forward, +Z is drawing-up, Y is lateral.
"""
from pathlib import Path
import json
import math
import os
import sys
import hashlib
import bmesh
import bpy
from mathutils import Vector, Quaternion

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0,str(Path(__file__).resolve().parent))
from comms_layout import local_to_station, service_parts, backbone_parts, preview_parts, reserve_parts, reserve_origins, reflector_petal, RESERVE_HOME, RESERVE_TRAVEL, RESERVE_OUTREACH, PETALS, FOLDED_ANGLE, REVISION, ANCHOR, YAW_DEG
OUT = ROOT / 'ArtSource' / 'SL1Station'
OUT.mkdir(parents=True, exist_ok=True)
SCENE_NAME = 'SL1_SpatialConcept_v01'
if SCENE_NAME in bpy.data.scenes:
    raise RuntimeError('Concept scene already exists. Run in a fresh Blender process.')
scene = bpy.data.scenes.new(SCENE_NAME)
if bpy.context.window:
    bpy.context.window.scene = scene
scene.unit_settings.system = 'METRIC'
scene.unit_settings.scale_length = 1.0
scene.render.engine = 'CYCLES'
scene.cycles.samples = 24
scene.cycles.use_denoising = True
scene.render.resolution_x = 1800
scene.render.resolution_y = 1200
scene.render.resolution_percentage = 100
scene.world = bpy.data.worlds.new('SL1_DeepSpace')
scene.world.use_nodes = True
scene.world.node_tree.nodes['Background'].inputs[0].default_value = (.035,.047,.065,1)
scene.world.node_tree.nodes['Background'].inputs[1].default_value = .45
scene.view_settings.view_transform = 'AgX'

def collection(name):
    c = bpy.data.collections.new(name)
    scene.collection.children.link(c)
    return c

cols = {k: collection(k) for k in [
    '00_PrimarySpine', '01_RotorA_L1_L2', '02_RotorB_Habitat',
    '03_L3_Communications', '04_L4_Command_Jettison', '05_Propulsion_Tanks',
    '06_Radiators_Solar', '07_RCS_Docking', '08_Presentation', '09_LevelMarkers']}

def material(name, rgb, metallic=0.0, emission=0.0):
    m = bpy.data.materials.new('SL1_' + name)
    m.diffuse_color = (*rgb,1)
    m.use_nodes = True
    p = m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value = (*rgb,1)
    p.inputs['Metallic'].default_value = metallic
    p.inputs['Roughness'].default_value = .46
    if emission:
        p.inputs['Emission Color'].default_value = (*rgb,1)
        p.inputs['Emission Strength'].default_value = emission
    return m

white = material('WarmWhite',(.87,.87,.82))
gray = material('Silver',(.38,.43,.46),.32)
dark = material('DarkStructure',(.09,.13,.16),.25)
orange = material('SafetyOrange',(.89,.28,.075))
cyan = material('Cyan',(.10,.68,.74),emission=.6)
blue = material('SolarCells',(.035,.10,.19),.2)
rad = material('Radiator',(.64,.70,.71),.12)
glass = material('Window',(.055,.17,.22),.3)
ink = material('Annotation',(.78,.86,.89),emission=1)
levelmats = [cyan, orange, material('L3_Lime',(.57,.78,.21),emission=.35),
             material('L4_Coral',(.95,.22,.12),emission=.35)]

def put(o, name, c, mat):
    o.name = name
    for old in list(o.users_collection):
        old.objects.unlink(o)
    c.objects.link(o)
    if mat:
        o.data.materials.append(mat)
    return o

def box(name, loc, size, c, mat):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc)
    o = put(bpy.context.object,name,c,mat)
    o.scale = size
    return o

def cylinder(name, a, b, radius, c, mat, vertices=16, radius2=None):
    a,b = Vector(a),Vector(b)
    d = b-a
    if radius2 is None:
        bpy.ops.mesh.primitive_cylinder_add(vertices=vertices,radius=radius,depth=d.length,location=(a+b)/2)
    else:
        bpy.ops.mesh.primitive_cone_add(vertices=vertices,radius1=radius,radius2=radius2,depth=d.length,location=(a+b)/2)
    o = put(bpy.context.object,name,c,mat)
    o.rotation_mode = 'QUATERNION'
    o.rotation_quaternion = d.to_track_quat('Z','Y')
    return o

def sphere(name,loc,size,c,mat):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=20,ring_count=12,radius=1,location=loc)
    o=put(bpy.context.object,name,c,mat)
    o.scale=size
    for p in o.data.polygons:
        p.use_smooth=True
    return o

def torus(name,loc,major,minor,c,mat,axis='X'):
    bpy.ops.mesh.primitive_torus_add(major_segments=96,minor_segments=8,
        major_radius=major,minor_radius=minor,location=loc)
    o=put(bpy.context.object,name,c,mat)
    if axis=='X': o.rotation_euler[1]=math.pi/2
    elif axis=='Y': o.rotation_euler[0]=math.pi/2
    return o

def beam(name,a,b,c,mat=gray,r=.65):
    return cylinder(name,a,b,r,c,mat,8)

def frame(name,a,b,half,c):
    # Square section truss with explicit load-carrying chords and diagonals.
    for y,z in [(-half,-half),(-half,half),(half,-half),(half,half)]:
        beam(name+'_Chord',(a,y,z),(b,y,z),c)
    count=max(1,round((b-a)/20))
    for i in range(count+1):
        x=a+(b-a)*i/count
        for q in [-1,1]:
            beam(name+'_FrameY',(x,-half,q*half),(x,half,q*half),c,r=.45)
            beam(name+'_FrameZ',(x,q*half,-half),(x,q*half,half),c,r=.45)
        if i<count:
            xx=a+(b-a)*(i+1)/count
            for q in [-1,1]:
                beam(name+'_DiagonalY',(x,-half,q*half),(xx,half,q*half),c,r=.35)
                beam(name+'_DiagonalZ',(x,q*half,-half),(xx,q*half,half),c,r=.35)

def pod(name,a,b,r,c,mat=white):
    cylinder(name,a,b,r,c,mat,24)
    direction=(Vector(b)-Vector(a)).normalized()
    for end in [a,b]:
        o=sphere(name+'_PressureHead',end,(r,r,r*.35),c,mat)
        o.rotation_mode='QUATERNION'
        o.rotation_quaternion=direction.to_track_quat('Z','Y')

sp=cols['00_PrimarySpine']
frame('PrimaryTruss',-275,275,8,sp)
cylinder('Fixed_ServiceTunnel',(-265,0,0),(278,0,0),3.5,sp,white,16)
for x in [-260,-110,35,180,267]:
    cylinder('BulkheadNode',(x-3,0,0),(x+3,0,0),9,sp,white)

# Two independent, counter-rotating rings. No stationary cross-ring struts.
for idx,x in enumerate([75,130]):
    c=cols['01_RotorA_L1_L2' if idx==0 else '02_RotorB_Habitat']
    torus('HabitatRing_'+str(idx+1),(x,0,0),166,7,c,white)
    for dx in [-5.5,5.5]:
        torus('CircumferentialLoadBand',(x+dx,0,0),166,1.0,c,gray)
    cylinder('RotaryHub',(x-17,0,0),(x+17,0,0),15,c,gray,24)
    for dx in [-15,15]:
        torus('BearingRace',(x+dx,0,0),14.5,1.7,c,orange)
    for k in range(24):
        t=k*math.tau/24
        torus('PressureCompartmentSeam',(x,166*math.cos(t),166*math.sin(t)),7.15,.32,c,gray,
              axis='Z').rotation_mode='QUATERNION'
        seam=bpy.context.object
        seam.rotation_quaternion=Vector((0,-math.sin(t),math.cos(t))).to_track_quat('Z','Y')
    for k in range(4):
        t=k*math.pi/2
        if idx==0 and k in [0,2]: continue
        a=(x,14*math.cos(t),14*math.sin(t))
        b=(x,160*math.cos(t),160*math.sin(t))
        cylinder('RadialTransferSpoke',a,b,3.0,c,white)
        for dx in [-4.5,4.5]:
            beam('SpokeChord',(x+dx,a[1],a[2]),(x+dx,b[1],b[2]),c,r=.6)

# L2's current 39m internal diameter / 142m clear height fits a radial spoke.
c=cols['01_RotorA_L1_L2']
for sign in [-1,1]:
    a=(75,sign*16,0); b=(75,sign*158,0)
    cylinder('L2_ServiceDrum' if sign<0 else 'Balance_ServiceDrum',a,b,21.5,c,white,32)
    for y in range(20,158,21):
        torus('ShaftDeepFrame',(75,sign*y,0),21.7,.85,c,gray,axis='Y')
    cylinder('DrumToRing_Neck',(75,sign*157,0),(75,sign*166,0),5,c,gray)
    cylinder('DrumToHub_Neck',(75,sign*10,0),(75,sign*17,0),5,c,gray)
    # Shallow domes are geometric placeholders for pressure heads.
    for y in [16,158]:
        o=sphere('ShaftPressureHead',(75,sign*y,0),(21.5,21.5,3),c,white)
        o.rotation_euler[0]=math.pi/2
pod('L1_MaintenanceBay',(99,-148,0),(115,-148,0),6,c,white)
cylinder('L1_ShaftConnection',(92,-148,0),(101,-148,0),3,c,gray)
box('L1_PowerServiceBand',(108,-154,0),(9,1.0,5),c,cyan)
box('L2_ServiceMark',(75,-87,21.6),(13,32,.6),c,orange)

# Propellant and engines occupy the aft half. Nuclear keep-out is explicit.
c=cols['05_Propulsion_Tanks']
for y,z in [(-26,-26),(-26,26),(26,-26),(26,26)]:
    pod('LH2_Tank',(-220,y,z),(-155,y,z),12,c,white)
    for x in [-211,-165]:
        beam('TankCradle',(x,0,0),(x,y,z),c,r=1.2)
    beam('LH2_Feed',(-220,y,z),(-284,y/2,z/2),c,orange,r=.65)
cylinder('ShadowShield',(-278,0,0),(-274,0,0),24,c,gray,32)
for y,z in [(-11,-11),(-11,11),(11,-11),(11,11)]:
    cylinder('NTR_Reactor',(-301,y,z),(-284,y,z),5,c,dark)
    cylinder('NTR_Nozzle',(-330,y,z),(-302,y,z),8,c,gray,24,radius2=2.3)
    cylinder('NozzleDarkMouth',(-330.1,y,z),(-329.7,y,z),7.3,c,dark,24)
frame('ReactorStandoff',-273,-225,8,c)

# Four thermal wings (15400 m2 one face); small solar wings are a separate system.
c=cols['06_Radiators_Solar']
for x in [-72.5,-7.5]:
    for s in [-1,1]:
        box('RadiatorPanel',(x,s*80,0),(55,70,.7),c,rad)
        beam('RadiatorRoot',(x,8*s,0),(x,115*s,0),c,r=1.2)
        for xx in range(round(x-25),round(x+26),5):
            beam('RadiatorChannel',(xx,s*45,.5),(xx,s*115,.5),c,gray,r=.12)
for s in [-1,1]:
    beam('SolarBoom',(208,0,-5),(208,s*150,-5),c,r=1)
    for y in [78,124]:
        box('PhotovoltaicWing',(208,s*y,-5),(34,40,.35),c,blue)
        for dx in [-11,-3,5,13]:
            box('SolarCellGrid',(208+dx,s*y,-4.78),(.12,40,.08),c,gray)

# L3: a single fixed pallet owns the two main dishes and reserve service bay.
# Shared geometry uses the same panel coordinates as build_eva.py; only the
# explicitly tagged close-range fittings are replaced by bevelled Unity meshes.
c=cols['03_L3_Communications']
pod('AvionicsVault',(187,0,0),(229,0,0),8,c,white)
comms_materials=[white,gray,gray,orange,dark,gray,orange,dark,blue,cyan]
comms_parts={}
for category,parts in [('CORE',backbone_parts()),('LOCAL',service_parts()),('PREVIEW',preview_parts()),('DYNAMIC',reserve_parts())]:
    for name,geometry in parts.items():
        mesh=bpy.data.meshes.new('COMMS_'+category+'_'+name)
        vertices=geometry.v
        if category=='DYNAMIC':
            origin=Vector(reserve_origins()[name]); rotation=Quaternion((0,0,1),0)
            if name.startswith('Petal'):
                rotation=Quaternion(reflector_petal(int(name[5:]))[2],math.radians(-FOLDED_ANGLE))
            if name=='Mast': vertices=[(x,y*7,z) for x,y,z in vertices]
            if name=='Feed': origin.z+=12
            if name=='Feed' or name.startswith('Petal'): origin+=Vector(RESERVE_HOME)
            vertices=[tuple(origin+rotation@Vector(v)) for v in vertices]
        mesh.from_pydata([local_to_station(v) for v in vertices],[],geometry.f)
        for m in comms_materials: mesh.materials.append(m)
        for face,index in zip(mesh.polygons,geometry.m): face.material_index=index
        bm=bmesh.new(); bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces)); bm.to_mesh(mesh); bm.free()
        o=bpy.data.objects.new(mesh.name,mesh); c.objects.link(o)
        o['l3_replaceable']=category!='CORE'
        o['comms_revision']=REVISION
        comms_parts[name]={'object':o.name,'l3_replaceable':category!='CORE'}

# L4: fixed forward control vault + sacrificial construction/service rack.
c=cols['04_L4_Command_Jettison']
pod('L4_CommandVault',(281,0,0),(310,0,0),8,c,white)
cylinder('ForwardObservationWindow',(313,0,0),(314,0,0),5.6,c,glass,32)
torus('WindowCompressionRing',(314,0,0),6, .7,c,gray)
box('L4_RedSafetyBand',(294,-8,0),(9,.6,5),c,levelmats[3])
for y in [-8,8]:
    beam('ForwardBumper',(315,y,-8),(330,y,-8),c,r=.6)
    beam('ForwardBumper',(315,y,8),(330,y,8),c,r=.6)
beam('JettisonAttachment',(253,0,0),(253,-27,-20),c,orange,r=2)
box('L4_FlywheelServiceBay',(253,-17,-12),(10,12,9),c,white)
torus('ReleaseFlywheel',(253,-24,-12),3,.6,c,orange,axis='Y')
for x in [231,275]:
    for z in [-34,-12]:
        beam('JettisonRackChord',(x,-28,z),(x,-63,z),c,orange,r=.8)
for y in [-28,-63]:
    for z in [-34,-12]:
        beam('JettisonRackCross',(231,y,z),(275,y,z),c,gray,r=.8)
for x in [231,275]:
    for y in [-28,-63]:
        beam('JettisonRackUpright',(x,y,-34),(x,y,-12),c,gray,r=.8)
beam('BentRackBrace',(231,-28,-34),(272,-63,-14),c,orange,r=.8)
box('EmptyLogisticsCrate',(245,-44,-24),(15,19,14),c,white)

c=cols['07_RCS_Docking']
for x in [-245,265]:
    for y,z in [(-18,0),(18,0),(0,-18),(0,18)]:
        beam('RCS_Outrigger',(x,0,0),(x,y,z),c,r=.6)
        box('RCS_Cluster',(x,y,z),(4,4,4),c,gray)
        for dx in [-1,1]:
            cylinder('RCS_Nozzle',(x+dx*5,y,z),(x+dx*2,y,z),1.3,c,dark,12,radius2=.5)
pod('DockingTransferLock',(175,0,0),(175,0,-27),3.5,c,white)
torus('DockingRing',(175,0,-29),5,.8,c,gray,axis='Z')

LEVELS = {
 'L1': {'center':[108,-148,0], 'structure':'Rotor A / outer maintenance bay', 'collection':'01_RotorA_L1_L2'},
 'L2': {'center':[75,-87,0], 'structure':'Rotor A / radial service drum', 'clear_height_m':142, 'clear_diameter_m':39, 'collection':'01_RotorA_L1_L2'},
 'L3': {'center':list(ANCHOR), 'structure':'Spine-mounted control cabinet / full-size reserve B', 'collection':'03_L3_Communications'},
 'L4A': {'center':[253,-17,-12], 'structure':'Fixed service rack release bay', 'collection':'04_L4_Command_Jettison'},
 'L4B': {'center':[297,0,0], 'structure':'Fixed forward command vault', 'collection':'04_L4_Command_Jettison'},
}
for key,data in LEVELS.items():
    o=bpy.data.objects.new(key+'_ANCHOR',None)
    cols['09_LevelMarkers'].objects.link(o)
    o.location=data['center']; o.empty_display_type='SPHERE'; o.empty_display_size=5
    o['function']=data['structure']

def camera(name,loc,target,scale):
    d=bpy.data.cameras.new(name)
    o=bpy.data.objects.new(name,d); cols['08_Presentation'].objects.link(o)
    o.location=loc; o.rotation_euler=(Vector(target)-o.location).to_track_quat('-Z','Y').to_euler()
    d.type='ORTHO'; d.ortho_scale=scale; d.clip_end=5000
    return o

overview=camera('CAM_01_Overview',(900,-1100,750),(0,0,0),860)
plan=camera('CAM_02_Plan',(0,0,1300),(0,0,0),830)
l3cam=camera('CAM_03_L3',(306,-136,102),(210,0,25),145)
l3bay=camera('CAM_05_L3_ServiceBay',local_to_station((55,38,-46)),local_to_station((2,10,20)),95)
l4cam=camera('CAM_04_L4',(399,-173,105),(266,-17,-1),170)
scene.camera=overview

for name,loc,energy,size in [('Key',(200,-500,700),6500000,450),('Fill',(-250,200,180),3500000,350)]:
    d=bpy.data.lights.new('SL1_'+name,'AREA'); d.energy=energy; d.shape='DISK'; d.size=size
    o=bpy.data.objects.new('SL1_'+name,d); cols['08_Presentation'].objects.link(o)
    o.location=loc; o.rotation_euler=(-o.location).to_track_quat('-Z','Y').to_euler()
sun=bpy.data.lights.new('SL1_Sun','SUN'); sun.energy=2.2; sun.angle=.12
o=bpy.data.objects.new('SL1_Sun',sun); cols['08_Presentation'].objects.link(o)
o.rotation_euler=(.5,-.6,-.5)

# Camera-space annotations: overlay has its own collection for easy removal.
annotations=bpy.data.collections.new('10_OverviewLabels')
scene.collection.children.link(annotations)
bpy.context.view_layer.update()
q=overview.rotation_euler.to_quaternion()
right=q@Vector((1,0,0)); up=q@Vector((0,1,0)); toward=q@Vector((0,0,1))

def screenpoint(u,v):
    return overview.location+right*u+up*v-toward*650

def label(body,u,v,size=7,mat=ink):
    d=bpy.data.curves.new('SL1_Label','FONT'); d.body=body; d.size=size; d.space_character=1.1
    o=bpy.data.objects.new(body.split('\n')[0],d); annotations.objects.link(o)
    o.location=screenpoint(u,v); o.rotation_euler=overview.rotation_euler
    d.materials.append(mat)
    return o

def callout(body,point,u,v,mat):
    label(body,u,v,7,mat)
    p=Vector(point); rel=p-overview.location
    # Parallel projection onto annotation plane.
    pp=screenpoint(rel.dot(right),rel.dot(up))
    end=screenpoint(u-4,v+3)
    beam('Leader',pp,end,annotations,mat,r=.42)
    sphere('Anchor',pp,(1.8,1.8,1.8),annotations,mat)

label('SL-1  /  ORBITAL ARK',-402,247,16)
label('SPATIAL CONCEPT 01    /    METRES    /    PRIMITIVE BLOCKOUT',-401,228,5.5)
callout('L1  MAINTENANCE\nRotor A / service bay',LEVELS['L1']['center'],-374,-172,levelmats[0])
callout('L2  POWER SHAFT\n142 m radial service drum',LEVELS['L2']['center'],-393,155,levelmats[1])
callout('L3  COMMS REPAIR\nDamaged A / full-size reserve B',LEVELS['L3']['center'],170,171,levelmats[2])
callout('L4  RELEASE + BURN\nService rack / forward control',LEVELS['L4B']['center'],193,-170,levelmats[3])
label('660 m LENGTH   /   346 m ROTOR DIAMETER   /   +X FORWARD',-401,-233,6)
label('AFT: NTR + LH2   |   THERMAL WINGS   |   TWIN ROTORS   |   FIXED FOREBODY',-401,-248,5)
for u in range(0,100,20):
    beam('ScaleBar',screenpoint(270+u,-224),screenpoint(270+u+20,-224),annotations,ink,r=.6)
    beam('ScaleTick',screenpoint(270+u,-226),screenpoint(270+u,-221),annotations,ink,r=.4)
beam('ScaleTick',screenpoint(370,-226),screenpoint(370,-221),annotations,ink,r=.4)
label('0                         100 m',267,-238,5)

# Diagram ink is unlit; engineering surface materials retain their lighting.
graphic_materials={}
for obj in annotations.objects:
    for slot in obj.material_slots:
        source=slot.material
        if source.name not in graphic_materials:
            m=source.copy(); m.name=source.name+'_Graphic'
            m.node_tree.nodes.clear()
            e=m.node_tree.nodes.new('ShaderNodeEmission')
            e.inputs['Color'].default_value=source.diffuse_color
            e.inputs['Strength'].default_value=1.3
            out=m.node_tree.nodes.new('ShaderNodeOutputMaterial')
            m.node_tree.links.new(e.outputs[0],out.inputs['Surface'])
            graphic_materials[source.name]=m
        slot.material=graphic_materials[source.name]

scene['design_status']='Direct spine saddles, damaged A and full-size deployable reserve B, revision 6.'
scene['comms_revision']=REVISION
scene['shared_layout_sha256']=hashlib.sha256((Path(__file__).with_name('comms_layout.py')).read_bytes()).hexdigest()
scene['axis_convention']='+X forward; Z drawing-up; rotor gravity points radially outward.'
scene['ring_radius_m']=166
scene['ring_rpm']=1.8
scene['warning']='L2 vector-gravity and L4 fast slew remain gameplay abstractions; see concept document.'
scene['level_mapping']=json.dumps(LEVELS,ensure_ascii=False)
manifest={'units':'m','axis':scene['axis_convention'],'nominal_length_m':660,'rotor_outer_diameter_m':346,
          'ring_centerline_radius_m':166,'ring_rpm':1.8,'levels':LEVELS,
          'comms_revision':REVISION,'shared_layout_sha256':scene['shared_layout_sha256'],
          'communications':{'anchor':ANCHOR,'local_yaw_deg':YAW_DEG,'parts':comms_parts,
            'damaged_A_center':local_to_station((-23,26,22)),
            'reserve_B_stowed':local_to_station(RESERVE_HOME),
            'reserve_B_operating':local_to_station((15,RESERVE_TRAVEL,32-RESERVE_OUTREACH)),
            'reflector_diameter_m':34,'third_antenna':False,'maintenance_platform':False},
          'notes':['Concept geometry, not flight engineering.','Pressure shell is opaque; L2 is not an interior rebuild.']}
(OUT/'station_layout.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2),encoding='utf-8')
readme=bpy.data.texts.new('READ_ME_空间站设定')
readme.write((ROOT/'docs'/'空间站设定与结构.md').read_text(encoding='utf-8'))
for obj in scene.objects:
    obj.select_set(False)
scene.camera=overview
if bpy.context.screen:
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            area.spaces.active.region_3d.view_perspective='CAMERA'
            area.spaces.active.clip_end=5000
            area.spaces.active.shading.color_type='MATERIAL'
            area.spaces.active.overlay.show_overlays=False

bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'SL1_Station_Concept.blend'))
if os.environ.get('SL1_RENDER','1')=='1':
    for cam,filename in [(overview,'01_overview.png'),(plan,'02_plan.png'),(l3cam,'03_L3_context.png'),(l4cam,'04_L4_context.png'),(l3bay,'05_L3_service_bay.png')]:
        scene.camera=cam
        annotations.hide_render=cam!=overview
        scene.render.filepath=str(OUT/filename)
        bpy.ops.render.render(write_still=True)
    scene.camera=overview; annotations.hide_render=False
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'SL1_Station_Concept.blend'))
print('SL1_CONCEPT_OUTPUT='+str(OUT))
