"""P1-1 finale kit. Blender 5.x; run in the open Blender or background.
Creates a new scene, preserving other scenes. Exports metre-scale pivot-local FBX.
"""
import bpy, bmesh, math, json, sys, os, runpy, hashlib
from pathlib import Path
from mathutils import Vector

ROOT=Path(__file__).resolve().parents[6]
OUT=ROOT/'SignalLostUnity/Assets/_Prototypes/Level6ArkBurn/Meshes'
SOURCE=ROOT/'ArtSource/Level4ArkBurn'
for p in [OUT,SOURCE]: p.mkdir(parents=True,exist_ok=True)
sys.path.insert(0,str(ROOT/'docs/space-station'))
from comms_layout import Geometry
from finale_layout import exterior_parts, command_parts, COMMAND, RELEASE, REVISION
os.environ['SL1_RENDER']='0'
station=bpy.data.scenes.get('SL1_SpatialConcept_v01')
if station is None:
    runpy.run_path(str(ROOT/'docs/space-station/build_station.py'),run_name='__main__')
    station=bpy.data.scenes['SL1_SpatialConcept_v01']
bpy.context.window.scene=station; bpy.context.view_layer.update()
matrices={o.name:o.matrix_world.copy() for o in station.objects}
assert station.get('finale_revision')==REVISION, 'Rebuild SL1 in a fresh Blender process'
for name,g in command_parts().items():
    source=next(o for o in station.objects if o.get('l4_part')==name)
    assert len(source.data.vertices)==len(g.v), 'Cabin topology differs between station and gameplay'
    for actual,expected in zip(source.data.vertices,g.v):
        station_point=Vector((COMMAND[0]+expected[2],COMMAND[1]-expected[0],COMMAND[2]+expected[1]))
        assert (matrices[source.name]@actual.co-station_point).length<.0001, 'Detached cabin vertex: '+name
scene=bpy.data.scenes.new('L4 · Mechanical release & burn · P1-1')
bpy.context.window.scene=scene
scene.unit_settings.system='METRIC'; scene.unit_settings.scale_length=1
kitcol=bpy.data.collections.new('00 Export kit'); scene.collection.children.link(kitcol)
preview=bpy.data.collections.new('01 Assembled close-range sets'); scene.collection.children.link(preview)

def to_b(v): return (-v[0],-v[2],v[1])
def linear(v): return v/12.92 if v<.04045 else ((v+.055)/1.055)**2.4
palette=[('White','F0F0E9',0,0),('Gray','D4D7D8',0,0),('Steel','92999D',.3,0),
         ('Orange','E77D35',0,0),('Recess','343F44',.1,0),('Grip','C7CFD1',.2,0),
         ('Lamp','FFF1D9',0,3.2),('Red','E34D37',0,0),('Solar','152A42',.2,0),('Cyan','43BFC8',0,1.3),('Glass','92B2BB',0,0)]
WHITE,GRAY,STEEL,ORANGE,DARK,GRIP,LAMP,RED,SOLAR,CYAN=range(10)
mats=[]
for name,color,metal,emission in palette:
    rgb=tuple(linear(int(color[i:i+2],16)/255) for i in (0,2,4))
    m=bpy.data.materials.new('M_Burn_'+name); m.diffuse_color=(*rgb,1); m.use_nodes=True
    p=next(n for n in m.node_tree.nodes if n.type=='BSDF_PRINCIPLED'); p.inputs['Base Color'].default_value=(*rgb,1)
    p.inputs['Metallic'].default_value=metal; p.inputs['Roughness'].default_value=.45
    p.inputs['Emission Color'].default_value=(*rgb,1); p.inputs['Emission Strength'].default_value=emission
    if name=='Glass': p.inputs['Alpha'].default_value=.06
    mats.append(m)
kit={}; instances=[]
def module(name,g,group,bevel=.003):
    name='SM_Burn_'+name
    mesh=bpy.data.meshes.new(name); mesh.from_pydata([to_b(v) for v in g.v],[],g.f)
    for m in mats: mesh.materials.append(m)
    for p,i in zip(mesh.polygons,g.m): p.material_index=i
    bm=bmesh.new(); bm.from_mesh(mesh); bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces)); bm.to_mesh(mesh); bm.free()
    obj=bpy.data.objects.new(name,mesh); kitcol.objects.link(obj)
    bpy.ops.object.select_all(action='DESELECT'); obj.select_set(True); bpy.context.view_layer.objects.active=obj
    if bevel:
        mod=obj.modifiers.new('Machined edges','BEVEL'); mod.width=bevel; mod.segments=2
        bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.ops.object.material_slot_remove_unused(); obj.select_set(False)
    kit[name]=obj; instances.append(dict(mesh=name,group=group))
    return obj

# The playable cabin is the station's physical pressure shell and console.
# Both build_station.py and this export consume these exact vertices.
for name,g in command_parts().items(): module(name,g,'Command')
# Bay contains a rotor guard, reduction gearbox, cable conduits and isolation plates.
g=Geometry()
for x in [-2.6,2.6]:
    g.box((x,1.38,-.4),(.25,2.9,4.2),WHITE)
    g.beam((x,.10,-2.4),(x,.10,2.0),.18,STEEL)
    g.beam((x,2.7,-2.4),(x,2.7,2.0),.18,STEEL)
g.box((0,-.09,-.6),(5.4,.18,4.8),GRAY)
g.box((0,2.86,-.6),(5.4,.18,4.8),WHITE)
for x in [-2.3,2.3]:
    g.beam((x,.10,.6),(x,2.6,.6),.20,STEEL)
    g.box((x,1.4,.45),(.23,.22,.06),ORANGE)
    for z in [-2,-1,0,1]:
        g.box((x,2.72,z),(.12,.06,.5),LAMP)
for i in range(20): g.box((-2.3+i*.24,.025,-.8),(.035,.03,3.3),STEEL)
g.box((0,.55,-.47),(.56,1.10,.48),WHITE)
g.box((0,.10,-.47),(.85,.12,.70),STEEL)
for x in [-.3,.3]:
    g.beam((x,1.5,-.45),(x,.45,.1),.05,ORANGE)
g.box((.85,1.5,.50),(.60,.55,.35),WHITE)
for x in [.67,1.03]:
    for y in [1.32,1.68]: g.bolt(x,y,.30,.016)
for x in [-1.8,1.8]:
    g.beam((x,-.20,1.2),(x,.55,1.2),.12,STEEL)
    g.beam((x,.55,1.2),(x,.55,3.6),.09,ORANGE)
    g.box((x,.55,3.9),(.40,.30,.45),STEEL)
module('ReleaseServiceAlcove',g,'Bay')
g=Geometry(); g.box((-.1,-.08,.23),(.74,.56,.30),STEEL)
g.box((-.10,-.08,.065),(.65,.47,.035),WHITE)
g.ring((-.22,.14,.08),.445,.410,.13,STEEL,64)
for x in [-.62,.18]:
    g.box((x,.14,.025),(.03,.82,.08),ORANGE)
for x in [-.35,.15]:
    for y in [-.27,.11]: g.bolt(x,y,.035,.016)
g.beam((0,0,.10),(-.22,.14,.10),.075,DARK)
module('GearboxAndRotorGuard',g,'FlywheelMount')
g=Geometry(); g.ring((0,0,0),.39,.30,.12,STEEL,64)
g.ring((0,0,-.067),.375,.345,.025,ORANGE,64)
g.cyl((0,0,0),.10,.17,STEEL,32)
for i in range(6):
    a=i*math.tau/6; x,y=math.cos(a),math.sin(a)
    g.beam((x*.08,y*.08,0),(x*.32,y*.32,0),.055,GRAY)
    g.bolt(x*.35,y*.35,-.08,.014)
module('HeavyRotor',g,'HeavyWheel')
g=Geometry(); g.ring((0,0,0),.18,.145,.045,WHITE,64)
g.cyl((0,0,0),.056,.07,STEEL,24)
for i in range(3):
    a=i*math.tau/3; g.beam((0,0,0),(.155*math.cos(a),.155*math.sin(a),0),.027,GRAY)
module('HandWheelBody',g,'SmallWheel')
g=Geometry(); g.cyl((0,0,0),.033,.13,GRIP,24)
for z in [-.048,-.032,0,.032,.048]: g.ring((0,0,z),.035,.032,.006,DARK,24)
module('CrankGrip',g,'CrankHandle')

# Pivot-local replacements. The original transforms and hand pick points are retained.
g=Geometry()
for x in [-.14,.14]:
    g.box((x,.19,0),(.046,.38,.06),STEEL)
    g.cyl((x,0,0),.057,.11,GRAY,24)
g.box((0,.40,0),(.44,.092,.105),RED)
for x in [-.21,.21]: g.box((x,.4,0),(.025,.11,.12),STEEL)
module('ThrottleLever',g,'Throttle')
g=Geometry(); g.box((0,0,0),(.26,.095,.12),ORANGE)
g.box((0,0,-.065),(.19,.064,.025),GRIP)
for x in [-.09,.09]: g.box((x,0,-.084),(.014,.05,.012),DARK)
module('LatchGrip',g,'Latch')
g=Geometry(); g.ring((0,0,-.055),.087,.056,.034,RED,48)
g.beam((-.14,0,.015),(.03,0,.015),.048,STEEL)
g.box((0,0,-.019),(.065,.065,.052),STEEL)
module('OverrideRing',g,'Pin')
g=Geometry()
for x in [-.25,.25]:
    g.box((x,.24,-.28),(.025,.44,.58),ORANGE)
for y in [.03,.45]: g.box((0,y,-.55),(.50,.025,.035),STEEL)
g.box((0,.24,-.55),(.50,.025,.025),STEEL)
module('SafetyCage',g,'Hood')
g=Geometry()
for x in [-.24,.24]:
    # Side trunnions visibly anchor the throttle to the console.
    g.box((x,.025,0),(.075,.11,.61),GRAY)
    for z in [-.24,.24]: g.bolt(x,.065,z,.013)
module('ThrottleTrunnions',g,'ThrottleBase')

# Bake the exact shared station into three reusable meshes, plus the detachable pallet.
groups={k:Geometry() for k in ['StationFixed','RotorA','RotorB','StationPallet']}
origins={'StationFixed':COMMAND,'RotorA':(75,0,0),'RotorB':(130,0,0),'StationPallet':RELEASE}
for o in station.objects:
    if o.type!='MESH' or any(c.name in ['08_Presentation','10_OverviewLabels'] for c in o.users_collection): continue
    collections=[c.name for c in o.users_collection]
    part=o.get('l4_part','')
    if part in command_parts(): continue
    group='StationPallet' if part=='JettisonConstructionPallet' else 'RotorA' if '01_RotorA_L1_L2' in collections else 'RotorB' if '02_RotorB_Habitat' in collections else 'StationFixed'
    g=groups[group]; off=len(g.v); origin=origins[group]
    for v in o.data.vertices:
        p=matrices[o.name]@v.co
        # station X forward -> Unity Z forward; station Y left -> Unity -X
        g.v.append((origin[1]-p.y,p.z-origin[2],p.x-origin[0]))
    for p in o.data.polygons:
        m=o.data.materials[p.material_index].name if o.data.materials else ''
        index=SOLAR if 'Solar' in m else ORANGE if 'Orange' in m or 'Coral' in m else DARK if 'Dark' in m or 'Window' in m else STEEL if 'Silver' in m else GRAY if 'Radiator' in m else WHITE
        g.f.append(tuple(off+i for i in p.vertices)); g.m.append(index)
for group,g in groups.items(): module(group,g,group,0)

bpy.ops.object.select_all(action='DESELECT')
for obj in kit.values(): obj.select_set(True)
bpy.context.view_layer.objects.active=next(iter(kit.values()))
bpy.ops.export_scene.fbx(filepath=str(OUT/'SM_ArkBurnKit.fbx'),use_selection=True,object_types={'MESH'},
    axis_forward='-Z',axis_up='Y',bake_space_transform=True,apply_scale_options='FBX_SCALE_ALL',
    use_triangles=True,bake_anim=False,mesh_smooth_type='OFF')
layout=dict(version=2,units='metres',finale_revision=REVISION,instances=instances,
    source_hash=hashlib.sha256((ROOT/'docs/space-station/finale_layout.py').read_bytes()).hexdigest(),
    command_anchor=COMMAND,release_anchor=RELEASE,rotor_rpm=1.8,
    command_modules=['SM_Burn_'+name for name in command_parts()],window_rear_z=-.20,console_front_z=-.20,
    materials=[dict(name='M_Burn_'+n,color='#'+c,metallic=mt,emission=e) for n,c,mt,e in palette])
(OUT/'ark_layout.json').write_text(json.dumps(layout,indent=2),encoding='utf-8')
positions={'StationFixed':(0,0,0),'RotorA':(0,0,-222),'RotorB':(0,0,-167),'StationPallet':(17,-12,-44),
    'Command':(0,0,0),'Bay':(12,0,0),'FlywheelMount':(12,1.48,-.74),'HeavyWheel':(11.78,1.62,-.58),
    'SmallWheel':(12,1.48,-.74),'CrankHandle':(12.232,1.48,-.8415),'Throttle':(0,1.01,-.74),
    'Latch':(.62,1.35,-.78),'Pin':(.3,1.36,-.68),'Hood':(0,1.07,-.46),'ThrottleBase':(0,1.01,-.74)}
for item in instances:
    if item['group'] not in positions: continue
    obj=bpy.data.objects.new(item['group']+' / '+item['mesh'],kit[item['mesh']].data); preview.objects.link(obj)
    obj.location=to_b(positions[item['group']])
    if item['group']=='SmallWheel': obj.scale=(1.45,1.45,1.45)
    if item['group'] in ['Bay','FlywheelMount','SmallWheel','HeavyWheel','CrankHandle']:
        # The editing preview uses physical station coordinates too; the release
        # close-up is not left floating beside the command cabin at game X=12.
        x,y,z=positions[item['group']]
        obj.location=to_b((17+z,-12+y-1.48,-44-(x-12)))
        obj.rotation_euler.z=-math.pi/2
kitcol.hide_render=True; kitcol.hide_viewport=True
def camera(name,position,target):
    data=bpy.data.cameras.new(name); obj=bpy.data.objects.new(name,data); scene.collection.objects.link(obj)
    obj.location=to_b(position); obj.rotation_euler=(Vector(to_b(target))-obj.location).to_track_quat('-Z','Y').to_euler()
    data.lens=27; data.clip_end=2000; return obj
scene.camera=camera('CAM_Command',(0,1.48,-2.15),(0,1.48,3.3))
camera('CAM_Release',(14.85,-12,-44),(17.5,-12,-44))
camera('CAM_IntegratedCabin',(10,5.5,8),(0,1,-7))
camera('CAM_FullStation',(360,180,260),(0,0,-265))
scene.world=bpy.data.worlds.new('L4 Space'); scene.world.use_nodes=True
next(n for n in scene.world.node_tree.nodes if n.type=='BACKGROUND').inputs[0].default_value=(.11,.12,.14,1)
next(n for n in scene.world.node_tree.nodes if n.type=='BACKGROUND').inputs[1].default_value=.3
for x in [0,12]:
    light=bpy.data.lights.new('Service light','AREA'); light.energy=200; light.shape='DISK'; light.size=3
    obj=bpy.data.objects.new(light.name,light); scene.collection.objects.link(obj); obj.location=to_b((x,2.7,-1.3))
    obj.rotation_euler=(Vector(to_b((x,.4,-.6)))-obj.location).to_track_quat('-Z','Y').to_euler()
scene.render.engine='CYCLES'; scene.cycles.samples=24; scene.cycles.use_denoising=True
scene.render.resolution_x=1600; scene.render.resolution_y=900; scene.render.resolution_percentage=100
for title,path in [('README_L4_P1_1',Path(__file__).with_name('README.md')),('SL1_station_setting_v04',ROOT/'docs/空间站设定与结构.md')]:
    if path.exists():
        text=bpy.data.texts.new(title); text.write(path.read_text(encoding='utf-8'))
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            area.spaces.active.region_3d.view_perspective='CAMERA'
            area.spaces.active.shading.color_type='MATERIAL'
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/'L4_ReleaseAndBurn.blend'))
stats={n:sum(len(p.vertices)-2 for p in obj.data.polygons) for n,obj in kit.items()}
(SOURCE/'geometry.json').write_text(json.dumps(stats,indent=2),encoding='utf-8')
print(json.dumps(dict(modules=len(kit),triangles=sum(stats.values()),source=str(SOURCE))))
