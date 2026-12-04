"""L3 P1-1: new close-range communications kit + SL-1 station context.

Blender --background --factory-startup --python this_file.
Geometry uses Unity metres, converted to Blender (-x,-z,y).
No imported Corridor mesh is used. Gameplay pivots live in Unity, not here.
"""
import bpy
import bmesh
import json
import math
import os
import runpy
import sys
import hashlib
from pathlib import Path
from mathutils import Vector, Matrix, Quaternion

ROOT=Path(__file__).resolve().parents[6]
OUT=ROOT/'SignalLostUnity/Assets/_Prototypes/Level4Eva/Meshes'
SOURCE=ROOT/'ArtSource/Level3Eva'
for p in [OUT,SOURCE]: p.mkdir(parents=True,exist_ok=True)
sys.path.insert(0,str(ROOT/'docs/space-station'))
from comms_layout import Geometry, service_parts, reserve_parts, reserve_origins, reflector_petal, RESERVE_HOME, RESERVE_TRAVEL, RESERVE_OUTREACH, PETALS, FOLDED_ANGLE, ANCHOR, YAW_DEG, REVISION
station=ROOT/'ArtSource/SL1Station/SL1_Station_Concept.blend'
if not station.exists() or station.stat().st_mtime < max((ROOT/'docs/space-station'/n).stat().st_mtime for n in ['build_station.py','comms_layout.py']):
    os.environ['SL1_RENDER']='0'
    runpy.run_path(str(ROOT/'docs/space-station/build_station.py'),run_name='__main__')
scene=bpy.data.scenes.new('L3 · Spine-mounted Reserve B · v6')
bpy.context.window.scene=scene
scene.unit_settings.system='METRIC'; scene.unit_settings.scale_length=1
kit_collection=bpy.data.collections.new('00 · Origin-centred export kit')
preview=bpy.data.collections.new('01 · Assembled repair bay')
scene.collection.children.link(kit_collection); scene.collection.children.link(preview)

def to_b(p): return (-p[0],-p[2],p[1])
def linear(v): return v/12.92 if v<.04045 else ((v+.055)/1.055)**2.4
def material(name,color,metal=0,emission=0):
    rgb=tuple(linear(int(color[i:i+2],16)/255) for i in (0,2,4))
    m=bpy.data.materials.new(name); m.diffuse_color=(*rgb,1); m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=(*rgb,1)
    p.inputs['Metallic'].default_value=metal; p.inputs['Roughness'].default_value=.43
    p.inputs['Emission Color'].default_value=(*rgb,1); p.inputs['Emission Strength'].default_value=emission
    return m

MATS=[material('M_EvaArt_White','F0F0E9'),material('M_EvaArt_Gray','D4D7D8'),
      material('M_EvaArt_Steel','92999D',.3),material('M_EvaArt_Orange','E77D35'),
      material('M_EvaArt_Recess','343F44',.12),material('M_Eva_Grip','C7CFD1',emission=.01),
      material('M_Eva_Lamp','E77D35',emission=1.2),material('M_Eva_Hint','343F44',emission=.01),
      material('M_EvaArt_Solar','152A42',.2),material('M_EvaArt_Cyan','43BFC8',emission=1.3)]
WHITE,GRAY,STEEL,ORANGE,DARK,GRIP,LAMP,HINT,SOLAR,CYAN=range(10)

class MeshBuilder(Geometry):
    def make(self,name,bevel=0):
        mesh=bpy.data.meshes.new(name); mesh.from_pydata([to_b(v) for v in self.v],[],self.f)
        for m in MATS: mesh.materials.append(m)
        for p,m in zip(mesh.polygons,self.m): p.material_index=m
        bm=bmesh.new(); bm.from_mesh(mesh); bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces)); bm.to_mesh(mesh); bm.free()
        obj=bpy.data.objects.new(name,mesh); kit_collection.objects.link(obj)
        bpy.ops.object.select_all(action='DESELECT'); obj.select_set(True); bpy.context.view_layer.objects.active=obj
        if bevel:
            mod=obj.modifiers.new('Manufactured edge bevels','BEVEL'); mod.width=bevel; mod.segments=2
            bpy.ops.object.modifier_apply(modifier=mod.name)
        assert all(math.isfinite(value) for v in obj.data.vertices for value in v.co), 'Non-finite geometry: '+name
        bpy.ops.object.material_slot_remove_unused(); obj.select_set(False)
        return obj

kit={}; instances=[]
def module(name,b,bevel=.002):
    name='SM_EVA_'+name; kit[name]=b.make(name,bevel); return name
def place(mesh,group='Panel',position=(0,0,0),role='',owner='',name=None,roll=0):
    instances.append(dict(name=name or mesh,mesh=mesh,group=group,position=list(position),role=role,owner=owner,roll=roll))
def part(name,b,group,role='body',owner=None):
    mesh=module(name,b); place(mesh,group,role=role,owner=owner or group); return mesh

# Opaque layered chassis. Functional parts retain their original front Z values.
b=MeshBuilder(); b.box((0,0,.12),(2.86,1.96,.21),GRAY)
b.frame((0,0,-.005),2.86,1.96,.075,.055,STEEL)
for x,y in [(-1.34,-.89),(-1.34,.89),(1.34,-.89),(1.34,.89),(0,.89),(0,-.89)]: b.bolt(x,y,-.04,.022)
for x in [-1.30,1.30]:
    b.box((x,0,.27),(.12,1.8,.12),STEEL)
for x in [-.72,.72]:
    b.frame((x,.18,-.018),1.02,.75,.038,.03,DARK)
    for xx in [-.43,.43]:
        for yy in [-.27,.27]: b.bolt(x+xx,.18+yy,-.04,.012)
part('Chassis',b,'Panel','',owner='')
b=MeshBuilder(); b.box((0,.76,-.024),(2.52,.17,.025),DARK)
b.box((1,.76,-.044),(.38,.12,.012),ORANGE)
for x in [-1.2,1.2]:
    b.box((x,.87,-.045),(.17,.022,.012),ORANGE)
    b.box((x,-.87,-.045),(.17,.022,.012),ORANGE)
part('HeaderAndFiducials',b,'Panel','')

# Cover slides down; knobs remain children of the original moving cover.
b=MeshBuilder(); b.box((0,0,0),(.92,.64,.032),WHITE)
b.frame((0,0,-.019),.87,.59,.018,.012,STEEL)
b.box((0,.04,-.025),(.78,.30,.012),GRAY)
for x in [-.42,.42]:
    for y in [-.27,.27]: b.bolt(x,y,-.029,.009)
b.beam((0,-.025,-.035),(0,-.17,-.035),.018,ORANGE)
for x in [-.05,.05]: b.beam((0,-.17,-.035),(x,-.11,-.035),.018,ORANGE)
part('ServiceCover',b,'Cover')
b=MeshBuilder(); b.box((0,-.27,-.035),(.28,.06,.05),GRIP)
for x in [-.12,.12]: b.box((x,-.27,-.015),(.03,.05,.03),GRIP)
part('CoverGrip',b,'Cover','grip')
b=MeshBuilder()
for x in [-1.20,-.24]:
    b.box((x,-.15,-.08),(.055,1.34,.08),STEEL)
    b.box((x,-.15,-.126),(.018,1.27,.012),DARK)
    b.box((x,-.83,-.12),(.09,.035,.07),ORANGE)
    for y in [-.71,.0,.44]: b.bolt(x,y,-.135,.011)
part('CoverRails',b,'Panel','')
for k in range(2):
    group='Knob'+str(k)
    b=MeshBuilder(); b.ring((0,0,0),.068,.031,.04,STEEL,24); b.cyl((0,0,-.023),.038,.025,DARK)
    b.box((.05,0,-.047),(.03,.012,.006),ORANGE)
    part('KnobBody'+str(k),b,group)
    b=MeshBuilder(); b.box((0,0,-.03),(.14,.032,.03),GRIP)
    for x in [-.05,.05]: b.cyl((x,0,-.05),.016,.008,GRIP,12)
    part('KnobGrip'+str(k),b,group,'grip')

# Replaceable heavy power/drive module: asymmetric handle and impact ribs.
b=MeshBuilder(); b.box((0,0,0),(.4,.4,.12),STEEL)
b.box((0,.015,-.067),(.31,.28,.018),GRAY)
for y in [-.07,-.035,0,.035,.07]: b.box((-.05,y,-.078),(.17,.009,.01),DARK)
for x in [-.16,.16]:
    for y in [-.16,.16]: b.bolt(x,y,-.073,.012)
for i in range(6): b.box((-.15+i*.06,.155,-.076),(.05,.06,.012),ORANGE if i%2==0 else DARK)
for a,c in [((-.13,-.10,-.08),(.05,-.04,-.08)),((.03,-.13,-.08),(.15,-.09,-.08))]: b.beam(a,c,.012,DARK)
part('HeavyModule',b,'ModuleBody',owner='Module')
b=MeshBuilder(); b.box((.24,0,-.03),(.07,.24,.08),GRIP)
for y in [-.09,.09]: b.box((.195,y,-.01),(.05,.04,.055),GRIP)
part('ModuleGrip',b,'ModuleBody','grip','Module')
b=MeshBuilder()
for y in [-.06,.42]: b.box((-.9,y,-.03),(.50,.035,.055),STEEL)
b.box((-1.145,.18,-.03),(.035,.51,.055),ORANGE)
part('ModuleGuide',b,'Panel','')

# Optional elastic stage remains fully modelled even when exhibition skips it.
b=MeshBuilder(); b.box((0,0,0),(.12,.16,.025),ORANGE)
for s in [-1,1]:
    b.beam((s*.055,-.075,.0),(s*.14,-.068,.045),.025,ORANGE)
    b.beam((s*.055,.075,.0),(s*.14,.078,.045),.025,ORANGE)
b.box((.02,.02,-.018),(.06,.035,.008),DARK)
part('ElasticGuard',b,'Baffle')
b=MeshBuilder(); b.box((0,-.12,-.03),(.16,.045,.05),GRIP); part('BaffleGrip',b,'Baffle','grip')
b=MeshBuilder()
for radius in [.20,.52]: b.ring((.70,-.24,-.04),radius+.015,radius-.015,.05,STEEL,40,-24,114)
b.ring((.70,-.24,-.012),.39,.33,.012,DARK,40,-24,114)
part('CurvedBaffleRail',b,'Panel','')

# True annular lock ring; each lamp is its own renderer (12 x 30 degrees).
b=MeshBuilder(); b.ring((0,0,-.005),.24,.155,.075,STEEL,64)
b.ring((0,0,-.047),.23,.19,.014,ORANGE,64)
b.cyl((0,0,-.01),.09,.08,STEEL,24)
for k in range(12):
    t=k*math.tau/12; b.bolt(.20*math.cos(t),.20*math.sin(t),-.06,.009)
b.box((0,-.2,-.05),(.05,.08,.03),WHITE)
part('LockRing',b,'Ring')
b=MeshBuilder(); b.box((0,0,-.065),(.22,.05,.04),GRIP); part('RingGrip',b,'Ring','grip')
b=MeshBuilder(); b.ring((0,0,-.015),.28,.245,.025,DARK,64); part('RingSeat',b,'Panel','')

# Bayonet shaft and collar preserve two nested gameplay pivots and shared grip.
b=MeshBuilder(); b.cyl((0,0,.03),.075,.10,WHITE,32)
for y in [-.065,.065]: b.box((.18,y,.03),(.36,.018,.025),STEEL)
part('AntennaSpindle',b,'Shaft',owner='Shaft')
b=MeshBuilder(); b.ring((0,0,-.02),.118,.073,.06,STEEL,48)
for k in range(8):
    a=k*math.tau/8
    b.cyl((.105*math.cos(a),.105*math.sin(a),-.02),.023,.075,ORANGE if k%2==0 else DARK,8)
for k in range(3):
    a=k*math.tau/3; b.box((.14*math.cos(a),.14*math.sin(a),-.02),(.045,.045,.05),WHITE)
part('BayonetCollar',b,'Collar',owner='Collar')
b=MeshBuilder(); b.box((0,0,-.065),(.17,.045,.045),GRIP); part('BayonetGrip',b,'Collar','grip','Collar')
b=MeshBuilder()
for y in [-.43,-.67]: b.box((.37,y,-.03),(.86,.025,.04),STEEL)
b.ring((0,-.55,-.015),.16,.12,.03,DARK,48)
part('SpindleRailsAndSocket',b,'Panel','')

# Lamps are deliberately small meshes to support MaterialPropertyBlock state.
def indicator(name,p,size,owner,role='status',group='Panel',roll=0):
    b=MeshBuilder(); b.box((0,0,0),size,LAMP if role!='hint' else HINT)
    mesh=module(name,b,.001); place(mesh,group,p,role,owner,roll=roll)
indicator('KnobLamp0',(-.25,.29,-.02),(.028,.028,.008),'Knob0',group='Cover')
indicator('KnobLamp1',(.25,.29,-.02),(.028,.028,.008),'Knob1',group='Cover')
indicator('ModuleLamp',(-.13,-.14,-.081),(.04,.04,.008),'Module',group='ModuleBody')
for name,p in [('Baffle',(1.2,.3,-.04)),('Ring',(.36,.3,-.04)),('Collar',(-.24,-.42,-.04))]:
    indicator(name+'Lamp',p,(.04,.04,.008),name)
for k in range(12):
    a=math.radians(180-(k+1)*30)
    indicator('RingProgress'+str(k),(.335*math.sin(a),.335*math.cos(a),-.04),(.035,.035,.008),'Ring','progress')
for name,angle,z,size in [('LatchHint',90+(.08+.035)/.36*180/math.pi,-.07,(.24,.04,.05)),
                          ('EndZoneHint',90+.08/.36*180/math.pi-2,-.02,(.36,.014,.008))]:
    p=(.7+.36*math.cos(math.radians(angle)),-.24+.36*math.sin(math.radians(angle)),z)
    indicator(name,p,size,'Baffle','hint',roll=angle)

# Shared fixed service geometry is emitted identically in the station blockout.
for name,geometry in service_parts().items():
    b=MeshBuilder(); b.v,b.f,b.m=geometry.v,geometry.f,geometry.m
    part(name,b,'World','')

for group,geometry in reserve_parts().items():
    b=MeshBuilder(); b.v,b.f,b.m=geometry.v,geometry.f,geometry.m
    part('Reserve'+group,b,group,'')
indicator('ReserveStatusLamp',(0,1.3,-1.2),(1.4,.25,.12),'Link','feedback','AntennaAssembly')
for i in range(6):
    indicator('PanelPowerLamp'+str(i),(-1.35+i*.54,1.43,.09),(.27,.045,.025),'Sector','sector','World')
for pidx,powerpos in enumerate([(-1.9,1.6,.2),(1.9,1.6,.2),(7,7,27.6),(23,7,27.6)]):
    indicator('SectorFixture'+str(pidx),powerpos,(.4,.15,.15),'Sector','sector','World')
for i in range(4):
    indicator('BayBusLamp'+str(i),(10+i*3.3,4.6,27.6),(1.5,.25,.1),'Sector','sector','World')

# Check the full-scale folded reflector against the storage interior.
for i in range(PETALS):
    geometry,hinge,axis=reflector_petal(i)
    rotation=Quaternion(axis,math.radians(-FOLDED_ANGLE))
    for vertex in geometry.v:
        point=Vector(hinge)+rotation@Vector(vertex)
        assert abs(point.x)<7.8 and abs(point.y)<7.8 and -.5<point.z<19.7, 'Folded petal leaves storage envelope'

# Station context is baked from the agreed new SL-1 concept, not Corridor assets.
station_scene=bpy.data.scenes.get('SL1_SpatialConcept_v01')
if station_scene is None:
    with bpy.data.libraries.load(str(station),link=False) as (src,dst):
        dst.scenes=['SL1_SpatialConcept_v01']
    station_scene=dst.scenes[0]
assert station_scene.get('comms_revision')==REVISION, 'Rebuild the shared station layout first'
assert station_scene.get('shared_layout_sha256')==hashlib.sha256((ROOT/'docs/space-station/comms_layout.py').read_bytes()).hexdigest()
assert not any(o.name.startswith(('CommsTower','L3_EquipmentDeck','DishBacking')) for o in station_scene.objects)
assert all(sum(o.name.startswith('COMMS_CORE_'+name) for o in station_scene.objects)==1 for name in ['MainA','SpineSaddles'])
# Every replacement vertex must occupy exactly the same physical station point.
from comms_layout import local_to_station
for geometry in service_parts().values():
    for v in geometry.v:
        sx,sy,sz=local_to_station(v)
        a=math.radians(YAW_DEG); ux,uz=sx-ANCHOR[0],sy-ANCHOR[1]
        recovered=Vector((ux*math.cos(a)+uz*math.sin(a),sz-ANCHOR[2],-ux*math.sin(a)+uz*math.cos(a)))
        assert (recovered-Vector(v)).length<.0001, 'Station / close-range fitting mismatch'
# Linked scene matrices are not evaluated just by loading its datablocks.
# Capture evaluated world transforms before returning to the export scene.
bpy.context.window.scene=station_scene
bpy.context.view_layer.update()
station_matrices={o.name:o.matrix_world.copy() for o in station_scene.objects}
bpy.context.window.scene=scene
bpy.context.view_layer.update()
origins={'World':(0,0,0),'Panel':(0,0,0),'Cover':(-.72,.18,-.17),
    'Knob0':(-1.08,.40,-.205),'Knob1':(-.36,.40,-.205),'ModuleBody':(-.62,.18,-.07),
    'Baffle':(1.06,-.24,-.07),'Ring':(0,0,-.06),'Shaft':(.62,-.55,-.08),'Collar':(.62,-.55,-.08),
    'RotorA':(75-ANCHOR[0],-ANCHOR[2],-ANCHOR[1]),'RotorB':(130-ANCHOR[0],-ANCHOR[2],-ANCHOR[1]),'StationWorld':(0,0,0),
    **reserve_origins()}
parents={name:'AntennaAssembly' for name in ['Feed']+['Petal'+str(i) for i in range(PETALS)]}
context={k:MeshBuilder() for k in ['StationWorld','RotorA','RotorB']}
source_meshes=0
for o in station_scene.objects:
    if o.type!='MESH' or o.get('l3_replaceable',False): continue
    names=[c.name for c in o.users_collection]
    if any(n in ['08_Presentation','10_OverviewLabels'] for n in names): continue
    group='RotorA' if '01_RotorA_L1_L2' in names else 'RotorB' if '02_RotorB_Habitat' in names else 'StationWorld'
    origin=Vector(origins[group]); b=context[group]
    verts=[]
    for v in o.data.vertices:
        p=station_matrices[o.name]@v.co
        verts.append(tuple(Vector((p.x-ANCHOR[0],p.z-ANCHOR[2],p.y-ANCHOR[1]))-origin))
    offset=len(b.v)
    b.v.extend(verts)
    for p in o.data.polygons:
        m=o.data.materials[p.material_index].name if o.data.materials else ''
        slot=SOLAR if 'Solar' in m else ORANGE if 'Orange' in m or 'Coral' in m else DARK if 'Dark' in m or 'Window' in m else STEEL if 'Silver' in m or 'Radiator' in m else WHITE
        b.f.append(tuple(offset+i for i in p.vertices))
        b.m.append(slot)
    source_meshes+=1
for group,b in context.items():
    mesh=module('Station_'+group,b,0); place(mesh,group)
for suffix in ['A','B']:
    bounds=[p.co for p in kit['SM_EVA_Station_Rotor'+suffix].data.vertices]
    spans=[max(p[i] for p in bounds)-min(p[i] for p in bounds) for i in range(3)]
    assert spans[0]<80 and spans[1]>340 and spans[2]>340, ('Wrong rotor plane',suffix,spans)

# Import kit is local-origin geometry; positions and ownership are explicit JSON.
bpy.ops.object.select_all(action='DESELECT')
for o in kit.values(): o.select_set(True)
bpy.context.view_layer.objects.active=next(iter(kit.values()))
bpy.ops.export_scene.fbx(filepath=str(SOURCE/'SM_EvaKit.fbx'),use_selection=True,
    object_types={'MESH'},axis_forward='-Z',axis_up='Y',bake_space_transform=True,
    apply_scale_options='FBX_SCALE_ALL',use_triangles=True,bake_anim=False,use_custom_props=False,mesh_smooth_type='OFF')
(OUT/'SM_EvaKit.fbx').write_bytes((SOURCE/'SM_EvaKit.fbx').read_bytes())
layout=dict(version=6,comms_revision=REVISION,shared_layout_sha256=hashlib.sha256((ROOT/'docs/space-station/comms_layout.py').read_bytes()).hexdigest(),units='metres',instances=instances,origins=origins,parents=parents,camera_fov=65,
    station_anchor=list(ANCHOR),station_mapping=f'Unity (X-{ANCHOR[0]},Z-{ANCHOR[2]},Y-{ANCHOR[1]})',rotor_rpm=1.8,
    station_context=dict(position=[0,0,0],yaw=YAW_DEG,scale=1),rotor_local_axis=[1,0,0],
    source_station_meshes=source_meshes,shared_service_parts=list(service_parts()),antenna_count=2,damaged_antenna='A',reserve_antenna='B',reflector_diameter_m=34,reserve_travel_m=RESERVE_TRAVEL,reserve_outreach_m=RESERVE_OUTREACH,folded_angle=FOLDED_ANGLE,petal_axes=[list(reflector_petal(i)[2]) for i in range(PETALS)],maintenance_platform=False,modules=sorted(kit))
(OUT/'eva_layout.json').write_text(json.dumps(layout,indent=2),encoding='utf-8')
station_q=Matrix.Rotation(math.radians(-65),4,'Z')
def assembled_position(group):
    pos=Vector(origins[group])
    if group in parents: pos+=Vector(origins[parents[group]])
    if group in ['StationWorld','RotorA','RotorB']:
        return station_q@Vector(to_b(pos))
    return Vector(to_b(pos))
for item in instances:
    o=bpy.data.objects.new(item['group']+' / '+item['name'],kit[item['mesh']].data); preview.objects.link(o)
    o.location=assembled_position(item['group'])+Vector(to_b(item['position']))
    o.rotation_euler[1]=math.radians(item['roll'])
    if item['group'] in ['StationWorld','RotorA','RotorB']: o.rotation_euler[2]=math.radians(-65)
    if item['group'].startswith('Petal'):
        axis=Vector(to_b(reflector_petal(int(item['group'][5:]))[2]))
        o.rotation_mode='QUATERNION'; o.rotation_quaternion=Quaternion(axis,math.radians(FOLDED_ANGLE))
    if item['group']=='Feed': o.location+=Vector(to_b((0,0,12)))
    if item['group']=='Mast': o.scale.z=7
kit_collection.hide_render=True; kit_collection.hide_viewport=True
data=bpy.data.cameras.new('CAM_Repair_65deg'); cam=bpy.data.objects.new(data.name,data); scene.collection.objects.link(cam)
cam.location=to_b((0,0,-2.8)); cam.rotation_euler=Vector(to_b((0,0,1))).to_track_quat('-Z','Y').to_euler()
data.lens_unit='FOV'; data.angle=2*math.atan(math.tan(math.radians(65)/2)*16/9); data.clip_end=1200; scene.camera=cam
scene.world=bpy.data.worlds.new('Space'); scene.world.use_nodes=True
scene.world.node_tree.nodes['Background'].inputs[0].default_value=(.12,.13,.14,1)
scene.world.node_tree.nodes['Background'].inputs[1].default_value=.18
sun=bpy.data.lights.new('Inspection sun','SUN'); sun.energy=2.2; sun.angle=.08
o=bpy.data.objects.new(sun.name,sun); scene.collection.objects.link(o); o.rotation_euler=(.6,-.3,1.2)
scene.render.engine='CYCLES'; scene.cycles.samples=24; scene.cycles.use_denoising=True
scene.render.resolution_x=1600; scene.render.resolution_y=900; scene.render.resolution_percentage=100
scene['station_context']='Full station, scale 1, rigid yaw 65 degrees about spine service anchor (218,-10,10).'
for title,path in [('README_L3Art',Path(__file__).with_name('README.md')),('READ_ME_空间站设定',ROOT/'docs/空间站设定与结构.md')]:
    if path.exists():
        text=bpy.data.texts.new(title); text.write(path.read_text(encoding='utf-8'))
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            area.spaces.active.region_3d.view_perspective='CAMERA'
            area.spaces.active.clip_end=1500
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/'L3_Communications.blend'))
stats={n:sum(len(p.vertices)-2 for p in o.data.polygons) for n,o in kit.items()}
(SOURCE/'geometry.json').write_text(json.dumps(stats,indent=2),encoding='utf-8')
print(json.dumps(dict(modules=len(kit),instances=len(instances),triangles=sum(stats.values()),source=str(SOURCE))))
