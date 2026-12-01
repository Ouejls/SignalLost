"""Blender source for P1-1. Run with Blender --background --python this_file.

One metre per unit. Geometry is described in Unity space, then mapped to Blender
(-x, -z, y), the inverse of the project's documented (-x, z, -y) export mapping.
Only a new scene is authored; other open Blender scenes are left intact.
"""
import bpy
import bmesh
import json
import math
import random
from pathlib import Path
from mathutils import Vector, Matrix

ROOT = Path(__file__).resolve().parents[6]
ASSETS = ROOT / 'SignalLostUnity/Assets/_Prototypes/Level2Shaft'
SOURCE = ROOT / 'ArtSource/Level2Shaft'
OUTPUT = ASSETS / 'Meshes'
SOURCE.mkdir(parents=True, exist_ok=True)
OUTPUT.mkdir(parents=True, exist_ok=True)
scene = bpy.data.scenes.new('L2 · Gravity Well · P1-1')
bpy.context.window.scene = scene
scene.unit_settings.system = 'METRIC'
scene.unit_settings.scale_length = 1
kit_collection = bpy.data.collections.new('00 · Export kit (shared meshes)')
scene.collection.children.link(kit_collection)
preview_collection = bpy.data.collections.new('01 · Assembled shaft')
scene.collection.children.link(preview_collection)

def linear(c):
    return c / 12.92 if c < .04045 else ((c + .055) / 1.055) ** 2.4

def material(name, hex_color, metal=0, roughness=.45, emission=0):
    rgb = tuple(linear(int(hex_color[i:i+2], 16) / 255) for i in (0, 2, 4))
    m = bpy.data.materials.new(name)
    m.diffuse_color = (*rgb, 1)
    m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    bsdf.inputs['Base Color'].default_value = (*rgb, 1)
    bsdf.inputs['Metallic'].default_value = metal
    bsdf.inputs['Roughness'].default_value = roughness
    bsdf.inputs['Emission Color'].default_value = (*rgb, 1)
    bsdf.inputs['Emission Strength'].default_value = emission
    return m

MATS = [material('M_WarmWhite_Matte', 'F0F0E9'),
        material('M_LightGray_Matte', 'D4D7D8', roughness=.35),
        material('M_Silver_Brushed', '92999D', .3, .5),
        material('M_SafetyOrange', 'E77D35'),
        material('M_Shaft_Recess', '343F44', .15, .55),
        material('M_Emissive_Orange', 'E77D35', emission=1.2),
        material('M_Shaft_Status', 'FF0906', emission=1.8),
        material('M_Shaft_Light', 'F0F5FF', emission=3.2),
        material('M_Shaft_SocketRed', 'AE2631'),
        material('M_Shaft_Glass', 'FFFFFF', roughness=.08),
        material('M_Shaft_Stars', 'CBD9ED', emission=2),
        material('M_Shaft_Exterior', '92999D', .3, emission=.22),
        material('M_Emissive_Cyan', '43BFC8', emission=1.3)]
WHITE, GRAY, STEEL, ORANGE, DARK, GLOW, STATUS, LIGHT, RED, GLASS, STARS, EXT, CYAN = range(13)
glass_bsdf=next(n for n in MATS[GLASS].node_tree.nodes if n.type=='BSDF_PRINCIPLED')
glass_bsdf.inputs['Transmission Weight'].default_value=.97
glass_bsdf.inputs['Alpha'].default_value=.05
MATS[GLASS].surface_render_method='DITHERED'

def to_b(v):
    return (-v[0], -v[2], v[1])

class MeshBuilder:
    def __init__(self):
        self.vertices, self.faces, self.slots = [], [], []

    def solid(self, vertices, faces, mat):
        offset = len(self.vertices)
        self.vertices.extend(vertices)
        self.faces.extend(tuple(offset + i for i in f) for f in faces)
        self.slots.extend([mat] * len(faces))

    def append_module(self, name, translation=(0,0,0), rotation=None, material_map=None):
        mesh=kit[name].data
        rotation=rotation or Matrix.Identity(4)
        offset=len(self.vertices)
        for v in mesh.vertices:
            p=rotation @ Vector((-v.co.x,v.co.z,-v.co.y))
            self.vertices.append(tuple(p[i]+translation[i] for i in range(3)))
        for face in mesh.polygons:
            self.faces.append(tuple(offset+i for i in face.vertices))
            slot=MATS.index(mesh.materials[face.material_index])
            self.slots.append((material_map or {}).get(slot,slot))

    def box(self, center, size, mat, yaw=0):
        cx, cy, cz = center
        x, y, z = (s / 2 for s in size)
        c, s = math.cos(yaw), math.sin(yaw)
        points = [(cx+a*c+d*s, cy+b, cz-a*s+d*c)
                  for a, b, d in [(-x,-y,-z),(x,-y,-z),(x,y,-z),(-x,y,-z),
                                  (-x,-y,z),(x,-y,z),(x,y,z),(-x,y,z)]]
        self.solid(points, [(0,3,2,1),(4,5,6,7),(0,1,5,4),
                            (3,7,6,2),(0,4,7,3),(1,2,6,5)], mat)

    def cylinder(self, center, radius, length, mat, axis='y', sides=16):
        pts = []
        for h in (-length/2, length/2):
            for i in range(sides):
                a = 2*math.pi*i/sides
                p = (radius*math.cos(a), h, radius*math.sin(a))
                if axis == 'z': p = (p[0], p[2], p[1])
                if axis == 'x': p = (p[1], p[0], p[2])
                pts.append(tuple(center[k]+p[k] for k in range(3)))
        faces = [tuple(range(sides-1,-1,-1)), tuple(range(sides,2*sides))]
        faces += [(i,(i+1)%sides,(i+1)%sides+sides,i+sides) for i in range(sides)]
        self.solid(pts, faces, mat)

    def arc(self, inner, outer, y0, y1, a0, a1, mat, segments=6):
        pts = []
        for i in range(segments+1):
            a = math.radians(a0+(a1-a0)*i/segments)
            pts += [(r*math.sin(a), y, r*math.cos(a))
                    for r,y in [(inner,y0),(outer,y0),(inner,y1),(outer,y1)]]
        faces = [(0,1,3,2), tuple(segments*4+j for j in (0,2,3,1))]
        for i in range(segments):
            j, k = i*4, (i+1)*4
            faces += [(j,k,k+1,j+1),(j+2,j+3,k+3,k+2),
                      (j,j+2,k+2,k),(j+1,k+1,k+3,j+3)]
        self.solid(pts, faces, mat)

    def beam(self, start, end, width, depth, mat):
        a,b=Vector(start),Vector(end)
        direction=(b-a).normalized()
        ref=Vector((0,1,0)) if abs(direction.y)<.9 else Vector((0,0,1))
        right=direction.cross(ref).normalized()*width/2
        up=right.normalized().cross(direction).normalized()*depth/2
        points=[tuple(p+r*right+u*up) for p in (a,b) for r,u in ((-1,-1),(1,-1),(1,1),(-1,1))]
        self.solid(points,[(0,3,2,1),(4,5,6,7),(0,1,5,4),(3,7,6,2),(0,4,7,3),(1,2,6,5)],mat)

    def cable(self, points, radius, mat, sides=8):
        pts=[]
        for i,p in enumerate(points):
            direction=(Vector(points[min(i+1,len(points)-1)])-Vector(points[max(i-1,0)])).normalized()
            ref=Vector((0,1,0)) if abs(direction.y)<.9 else Vector((0,0,1))
            right=direction.cross(ref).normalized()
            up=right.cross(direction).normalized()
            for j in range(sides):
                theta=2*math.pi*j/sides
                pts.append(tuple(Vector(p)+radius*(right*math.cos(theta)+up*math.sin(theta))))
        faces=[]
        for i in range(len(points)-1):
            for j in range(sides):
                k=(j+1)%sides
                faces.append((i*sides+j,i*sides+k,(i+1)*sides+k,(i+1)*sides+j))
        self.solid(pts,faces,mat)

    def frame(self, width, height, border, chamfer, z0, z1, mat, cx=0, cy=0):
        def contour(w,h,c,z):
            return [(cx+x,cy+y,z) for x,y in [(-w/2+c,-h/2),(w/2-c,-h/2),(w/2,-h/2+c),(w/2,h/2-c),
                    (w/2-c,h/2),(-w/2+c,h/2),(-w/2,h/2-c),(-w/2,-h/2+c)]]
        pts=contour(width,height,chamfer,z0)+contour(width-2*border,height-2*border,max(.08,chamfer*.6),z0)
        pts+=contour(width,height,chamfer,z1)+contour(width-2*border,height-2*border,max(.08,chamfer*.6),z1)
        faces=[]
        for i in range(8):
            j=(i+1)%8
            faces += [(i,j,j+8,i+8),(i+16,i+24,j+24,j+16),(i,i+16,j+16,j),(i+8,j+8,j+24,i+24)]
        self.solid(pts,faces,mat)

    def make(self, name, bevel=0):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([to_b(v) for v in self.vertices], [], self.faces)
        for m in MATS: mesh.materials.append(m)
        for p, slot in zip(mesh.polygons, self.slots): p.material_index = slot
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        obj = bpy.data.objects.new(name, mesh)
        kit_collection.objects.link(obj)
        # Apply to the unique module, never to hundreds of repeated instances.
        if bevel:
            bpy.ops.object.select_all(action='DESELECT')
            obj.select_set(True)
            bpy.context.view_layer.objects.active = obj
            mod = obj.modifiers.new('Manufactured edge chamfers', 'BEVEL')
            mod.width, mod.segments = bevel, 1
            mod.limit_method = 'ANGLE'
            bpy.ops.object.modifier_apply(modifier=mod.name)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.select_all(action='DESELECT')
        obj.select_set(True)
        bpy.ops.object.material_slot_remove_unused()
        obj.select_set(False)
        return obj

kit = {}
def module(name, builder, bevel=0):
    kit[name] = builder.make(name, bevel)

b = MeshBuilder()
b.arc(19.63,19.87,-3.42,3.42,-7.23,7.23,WHITE)
# Panel perimeter follows pressure shell, with a restrained central service seam.
for a in (-7.12,7.12): b.arc(19.595,19.64,-3.35,3.35,a-.07,a+.07,STEEL,1)
for y in (-3.29,3.29,0): b.arc(19.59,19.64,y-.026,y+.026,-7.12,7.12,GRAY)
for a in (-5.8,5.8):
    rad = math.radians(a)
    b.box((19.57*math.sin(rad),-2.5,19.57*math.cos(rad)),(.25,.48,.035),GRAY,rad)
module('SM_Shaft_PressurePanel',b)

# True opening: four wall sections, deep octagonal reveal, gaskets and three
# separate glass panes. The wall behind each porthole is actually absent.
b=MeshBuilder()
for lo,hi in [(-7.23,-5.55),(5.55,7.23)]: b.arc(19.63,20.3,-3.42,3.42,lo,hi,WHITE,2)
for lo,hi in [(-3.42,-2.44),(2.44,3.42)]: b.arc(19.63,20.3,lo,hi,-5.55,5.55,WHITE,5)
b.frame(4.65,5.8,.36,.44,19.04,20.32,WHITE)
b.frame(4.02,5.17,.17,.32,18.99,19.17,STEEL)
b.frame(3.70,4.85,.08,.24,19.20,19.35,DARK)
for x,y in [(-2.10,-2.16),(2.10,-2.16),(-2.10,2.16),(2.10,2.16),(-2.12,0),(2.12,0),(0,-2.67),(0,2.67)]:
    b.cylinder((x,y,19.05),.075,.09,DARK,'z',6)
module('SM_Shaft_PortholePanel',b)
b=MeshBuilder()
for z in (19.45,19.68,19.9):
    w,h,c=3.53,4.68,.22
    points=[(x,y,z) for x,y in [(-w/2+c,-h/2),(w/2-c,-h/2),(w/2,-h/2+c),(w/2,h/2-c),
            (w/2-c,h/2),(-w/2+c,h/2),(-w/2,h/2-c),(-w/2,-h/2+c)]]
    b.solid(points,[tuple(range(7,-1,-1))],GLASS)
module('SM_Shaft_PortholeGlass',b)

b = MeshBuilder()
b.arc(19.32,19.96,-.28,.28,-7.5,7.5,WHITE)
for y in (-.33,.33): b.arc(19.22,20.06,y-.055,y+.055,-7.5,7.5,STEEL)
b.arc(19.285,19.33,-.055,.055,-6.9,6.9,GRAY)
for a in (-6.2,6.2):
    rad=math.radians(a)
    b.box((19.2*math.sin(rad),0,19.2*math.cos(rad)),(.32,.43,.1),STEEL,rad)
    # Radially oriented hex fasteners; only at actual flange joints.
    for y in (-.13,.13):
        b.cylinder((19.14*math.sin(rad),y,19.14*math.cos(rad)),.055,.07,DARK,'z',6)
b.arc(19.2,19.25,-.13,.13,-.9,.9,ORANGE,2)
module('SM_Shaft_PressureRib',b)

# Major load-bearing bulkhead belts, every 21 metres; the old ribs remain the
# secondary skin stiffeners. Deep flanges and gussets expose their load path.
b=MeshBuilder()
b.arc(18.45,20.35,-.65,.65,-7.5,7.5,WHITE)
for y in (-.78,.78): b.arc(18.12,20.48,y-.12,y+.12,-7.5,7.5,STEEL)
b.arc(18.37,18.46,-.4,.4,-6.9,6.9,GRAY)
for a in (-6,6):
    r=math.radians(a)
    b.box((18.28*math.sin(r),0,18.28*math.cos(r)),(.52,1.16,.22),GRAY,r)
    for y in (-.4,.4): b.cylinder((18.1*math.sin(r),y,18.1*math.cos(r)),.105,.14,DARK,'z',6)
module('SM_Shaft_MajorBulkhead',b)

b=MeshBuilder()
b.box((0,0,0),(.32,141,.28),STEEL)
b.box((0,0,-.17),(.16,141,.08),WHITE)
module('SM_Shaft_Longeron',b,.025)

b=MeshBuilder()
# One 21m column module, with paired flanges and diagonal transfer braces.
b.box((0,0,0),(.42,21,1.14),GRAY)
for z in (-.61,.61): b.box((0,0,z),(1.22,21,.18),WHITE)
for y in (-9.8,-3.5,3.5,9.8):
    b.box((0,y,0),(1.42,.32,1.55),STEEL)
    for side in (-1,1):
        b.beam((side*.63,y,-.52),(side*2.2,y+1.65,.3),.22,.32,GRAY)
module('SM_Shaft_MainColumn',b,.025)

b=MeshBuilder()
b.cylinder((0,0,0),.16,6.94,GRAY,sides=12)
for y in (-3.1,0,3.1):
    b.cylinder((0,y,0),.215,.12,STEEL,sides=12)
    b.box((0,y,.23),(.62,.18,.22),WHITE)
b.cylinder((0,.4,0),.168,.25,ORANGE,sides=12)
module('SM_Shaft_ServiceConduit',b)

b=MeshBuilder()
for x in (-.96,.96): b.box((x,-.06,0),(.08,.12,2),STEEL)
for z in (-.96,.96): b.box((0,-.06,z),(1.84,.12,.08),STEEL)
for i in range(12): b.box((-.88+i*.16,-.05,0),(.028,.1,1.84),STEEL)
for z in (-.65,0,.65): b.box((0,-.06,z),(1.84,.08,.035),STEEL)
module('SM_Shaft_GrateTile_2m',b)

b=MeshBuilder()
b.box((0,-.21,0),(2,.32,.16),WHITE)
b.box((0,-.39,0),(2,.06,.27),STEEL)
module('SM_Shaft_DeckBeam_2m',b,.02)

b=MeshBuilder()
for x in (-.94,.94): b.box((x,.56,0),(.065,1.12,.065),STEEL)
for y in (.55,1.12): b.box((0,y,0),(2,.06,.06),GRAY)
b.box((0,.12,0),(2,.24,.12),ORANGE)
for x in (-.65,-.15,.35,.85): b.box((x,.12,-.063),(.22,.21,.008),DARK)
module('SM_Shaft_Guardrail_2m',b,.008)

b=MeshBuilder()
for r in (17.9,19.2): b.arc(r-.04,r+.04,-.12,.02,-7.5,7.5,STEEL)
for a in range(-7,8):
    rad=math.radians(a)
    b.box((18.55*math.sin(rad),-.06,18.55*math.cos(rad)),(.028,.1,1.3),STEEL,rad)
for r in (18.25,18.7): b.arc(r-.016,r+.016,-.07,-.02,-7.5,7.5,STEEL)
for a in (-7.5,7.5):
    rad=math.radians(a)
    b.box((17.9*math.sin(rad),.55,17.9*math.cos(rad)),(.06,1.1,.06),STEEL)
for y in (.55,1.1): b.arc(17.87,17.93,y-.03,y+.03,-7.5,7.5,GRAY)
b.arc(17.84,17.96,.03,.18,-7.5,7.5,ORANGE)
module('SM_Shaft_CatwalkSector',b)

b=MeshBuilder()
b.arc(19.17,19.24,-.08,.08,0,360,LIGHT,144)
module('SM_Shaft_LightRing',b)

b=MeshBuilder()
b.cylinder((0,1.1,0),1.6,.35,WHITE,sides=32)
b.cylinder((0,.81,0),1.25,.24,STEEL,sides=24)
b.cylinder((0,.5,0),.65,.4,ORANGE,sides=24)
b.cylinder((0,.23,0),.38,.18,DARK,sides=16)
for i in range(8):
    a=i*math.pi/4
    b.cylinder((1.15*math.sin(a),.64,1.15*math.cos(a)),.085,.14,DARK,sides=6)
    if i%2==0:
        b.box((9.7*math.sin(a),1.46,9.7*math.cos(a)),(.45,.7,18.9),STEEL,a)
module('SM_Shaft_CableHoist',b,.02)

b=MeshBuilder()
b.cylinder((0,0,0),.44,1.02,DARK,sides=16)
b.cylinder((0,-.4,0),.51,.18,GRAY,sides=16)
b.cylinder((0,.41,0),.51,.16,GRAY,sides=16)
for i in range(8):
    a=i*math.pi/4
    b.box((.44*math.sin(a),0,.44*math.cos(a)),(.22,.62,.11),ORANGE,a)
    b.box((.47*math.sin(a),.02,.47*math.cos(a)),(.08,.25,.06),WHITE,a)
b.cylinder((0,.55,0),.28,.22,STEEL,sides=16)
for y in (.64,.72,.8): b.cylinder((0,y,0),.23,.07,DARK,sides=12)
for x in (-.2,.2): b.box((x,-.72,0),(.11,.46,.24),STEEL)
b.cylinder((0,-.7,.25),.06,.44,STEEL,sides=8)
module('SM_Shaft_IndustrialPlug',b,.014)

b=MeshBuilder()
b.cylinder((0,.3,0),.53,.095,GLOW,sides=32)
b.cylinder((0,-.37,0),.52,.05,GLOW,sides=32)
module('SM_Shaft_PlugLuminousCollars',b)

b=MeshBuilder()
# Open, stepped front; all geometry fits the original oriented collision box.
for x in (-1.02,1.02): b.box((x,0,.8),(.36,2.4,1.6),RED)
for y in (-1.02,1.02): b.box((0,y,.8),(1.68,.36,1.6),RED)
b.box((0,0,1.5),(1.7,1.7,.2),GRAY)
b.box((0,0,.5),(1.68,1.68,.12),DARK)
for x in (-.76,.76): b.box((x,0,.21),(.14,1.65,.35),STEEL)
for y in (-.76,.76): b.box((0,y,.21),(1.4,.14,.35),STEEL)
for x in (-1.02,1.02):
    for y in (-1.02,1.02): b.cylinder((x,y,.03),.085,.06,STEEL,'z',6)
for x in (-.2,.2): b.box((x,0,.422),(.14,.48,.04),STEEL)
for x in (-1.1,1.1): b.box((x,0,.72),(.08,1.25,.85),GRAY)
# Distinct white corner brackets against the red appliance casing.
for x in (-1.03,1.03):
    for y in (-1.03,1.03): b.box((x,y,-.015),(.31,.13,.08),WHITE)
module('SM_Shaft_IndustrialSocket',b,.025)

b=MeshBuilder()
for x in (-.9,.9): b.box((x,0,-.065),(.19,1.99,.1),STATUS)
for y in (-.9,.9): b.box((0,y,-.065),(1.61,.19,.1),STATUS)
# Two broad red warning louvers and a beacon increase the far-view signal area.
for x in (-.63,.63): b.box((x,.59,-.13),(.3,.16,.06),STATUS)
b.box((0,1.10,-.06),(.65,.17,.12),STATUS)
module('SM_Shaft_SocketStatus',b,.015)

b=MeshBuilder()
# Mounting cradle for socket 1; socket 2's existing support is retained.
for x in (-.95,.95):
    b.box((x,0,.35),(.2,2.8,.7),STEEL)
    b.box((x,0,.74),(.48,3.15,.12),WHITE)
module('SM_Shaft_SocketMount',b,.02)

b=MeshBuilder()
b.box((0,0,0),(1,.34,.6),WHITE)
for x in (-.4,.4): b.box((x,.19,0),(.11,.08,.64),ORANGE)
b.box((0,.24,0),(.6,.06,.12),STEEL)
module('SM_Shaft_EquipmentCase',b,.018)

# Seven recognisable maintenance objects, centred on unit primitive bounds so
# the original rigidbodies and colliders can be retained exactly.
b=MeshBuilder()
for x in (-.37,.37): b.box((x,0,0),(.13,.85,.78),GRAY)
for y in (-.38,.38): b.box((0,y,0),(.66,.12,.78),STEEL)
b.box((0,0,0),(.6,.62,.6),DARK)
for y in (-.24,-.08,.08,.24): b.box((0,y,-.36),(.58,.09,.07),STEEL)
for z in (-.24,0,.24): b.box((0,.46,z),(.62,.08,.045),ORANGE)
b.box((0,.1,-.42),(.24,.22,.06),RED)
module('SM_Shaft_PowerCassette',b,.015)
b=MeshBuilder()
b.cylinder((0,0,0),.38,.65,DARK,sides=16)
for y in (-.38,.38):
    b.cylinder((0,y,0),.47,.1,STEEL,sides=16)
    for i in range(8):
        a=i*math.pi/4
        b.cylinder((.34*math.sin(a),y+(.06 if y>0 else -.06),.34*math.cos(a)),.045,.05,ORANGE,sides=6)
b.cylinder((0,.48,0),.17,.1,GRAY,sides=12)
module('SM_Shaft_CouplingSpool',b,.01)
b=MeshBuilder()
# Hollow flanged pipe, modelled along local Y like the existing cylinder collider.
for i in range(16):
    a0,a1=2*math.pi*i/16,2*math.pi*(i+1)/16
    pts=[(r*math.cos(a),y,r*math.sin(a)) for a in (a0,a1) for r,y in ((.36,-.96),(.47,-.96),(.36,.96),(.47,.96))]
    b.solid(pts,[(0,1,5,4),(2,6,7,3),(0,4,6,2),(1,3,7,5)],STEEL)
for y in (-.85,.85):
    for i in range(12):
        a=i*math.pi/6
        b.box((.47*math.sin(a),y,.47*math.cos(a)),(.1,.16,.1),GRAY)
module('SM_Shaft_FlangedPipe',b)
b=MeshBuilder()
b.box((0,-.06,0),(.9,.7,.9),RED)
b.box((0,.32,0),(.94,.16,.94),GRAY)
for x in (-.37,.37): b.box((x,.02,-.47),(.11,.2,.06),STEEL)
for x in (-.26,.26): b.box((x,.44,0),(.08,.14,.14),DARK)
b.box((0,.5,0),(.58,.08,.14),STEEL)
module('SM_Shaft_Toolbox',b,.025)
b=MeshBuilder()
for x in (-.36,.36): b.box((x,0,0),(.19,.84,.75),STEEL)
b.box((0,-.32,0),(.6,.2,.75),GRAY)
for x in (-.36,.36):
    for z in (-.22,.22): b.cylinder((x,.45,z),.075,.06,DARK,sides=6)
module('SM_Shaft_ClevisBracket',b,.018)
b=MeshBuilder()
b.cylinder((0,-.08,0),.4,1.35,GRAY,sides=20)
for y in (-.7,.5): b.cylinder((0,y,0),.45,.15,STEEL,sides=20)
b.cylinder((0,.7,0),.13,.28,ORANGE,sides=12)
b.box((0,.86,0),(.44,.06,.13),RED)
for x in (-.2,.2): b.box((x,.7,0),(.06,.45,.35),STEEL)
module('SM_Shaft_ServiceBottle',b,.015)
b=MeshBuilder()
b.box((0,-.06,0),(.96,.58,.96),STEEL)
b.box((0,.28,0),(.84,.09,.84),GRAY)
for x in (-.3,-.1,.1,.3): b.box((x,.35,0),(.075,.08,.62),DARK)
for x in (-.37,.37): b.box((x,.27,-.38),(.12,.12,.12),ORANGE)
module('SM_Shaft_FilterCartridge',b,.012)

# Decorative cable trunks and hanging catenaries stay clear of the playable
# pendulum and the two socket approaches. None receives a collider.
b=MeshBuilder()
for offset in (-.2,0,.2):
    pts=[(offset+.13*math.sin(i*.27),-3+i,0) for i in range(50)]
    b.cable(pts,.085,DARK)
for y in range(0,47,7):
    b.box((0,y,0),(.74,.16,.28),STEEL)
    b.box((0,y,.25),(.86,.26,.25),WHITE)
module('SM_Shaft_CableTrunk',b)
b=MeshBuilder()
for strand in range(3):
    pts=[(-13+i*.65,7*(2*i/40-1)**2+strand*.24,0.18*strand) for i in range(41)]
    b.cable(pts,.10,DARK)
module('SM_Shaft_HangingCableBundle',b)

# Camera-visible service dressing: curved wall headers, mounted twin risers
# and catenaries above the working hoist, instead of only distant upper tiers.
b=MeshBuilder()
for strand in range(5):
    pts=[(-14+i*.7,5*(2*i/40-1)**2+strand*.19,.2*strand) for i in range(41)]
    b.cable(pts,.12 if strand<3 else .075,DARK if strand%2==0 else STEEL)
for x in (-14,14):
    b.box((x,5.4,.4),(.7,.95,1.55),GRAY)
    b.box((x,5.4,-.44),(.78,.3,.12),ORANGE)
    b.beam((x,5.4,.4),(x/abs(x)*16,5.4,.4),.3,.36,STEEL)
module('SM_Shaft_OverheadCableFan',b)
b=MeshBuilder()
for x in (-.42,.42):
    b.cylinder((x,0,0),.235,14,GRAY,sides=16)
    for y in (-6,-2,2,6):
        b.cylinder((x,y,0),.30,.19,STEEL,sides=16)
    b.cylinder((x,-1,0),.245,.48,ORANGE,sides=16)
for y in (-5,0,5):
    b.box((0,y,.32),(1.6,.3,.62),STEEL)
    b.box((0,y,.72),(1.8,.5,.18),WHITE)
module('SM_Shaft_TwinUtilityRiser',b)
b=MeshBuilder()
for offset in (-.25,.25):
    pts=[]
    for i in range(33):
        a=math.radians(-46+92*i/32)
        pts.append(((18.25+offset)*math.sin(a),0,(18.25+offset)*math.cos(a)))
    b.cable(pts,.22,GRAY,12)
    for az in (-46,46):
        a=math.radians(az)
        b.cable([(r*math.sin(a),0,r*math.cos(a)) for r in (18.25+offset,19.2,19.75)],.22,GRAY,12)
for az in (-42,-21,0,21,42):
    a=math.radians(az)
    b.box((18.6*math.sin(a),0,18.6*math.cos(a)),(.3,.5,1.05),STEEL,a)
module('SM_Shaft_CurvedPipeHeader',b)
b=MeshBuilder()
for strand in range(4):
    pts=[(strand*.16,7-i*.35,.55*math.sin(i*math.pi/40)) for i in range(41)]
    b.cable(pts,.08,DARK if strand%2==0 else STEEL)
for y in (-6,-2,2,6): b.box((.24,y,.15),(.85,.2,.5),GRAY)
module('SM_Shaft_DropHarness',b)

# A connected circuit uses the *same* socket and plug modules as the live line.
# Local +Z goes into the socket; rotate plug -Y pins to +Z and leave the cable
# emerging from the rear strain relief into the shaft. Cyan is steady status.
b=MeshBuilder()
b.append_module('SM_Shaft_IndustrialSocket')
b.append_module('SM_Shaft_SocketStatus',material_map={STATUS:CYAN})
docked_rotation=Matrix.Rotation(-math.pi/2,4,'X')
b.append_module('SM_Shaft_IndustrialPlug',(0,0,.15),docked_rotation)
b.append_module('SM_Shaft_PlugLuminousCollars',(0,0,.15),docked_rotation,{GLOW:CYAN})
points=[]
for i in range(33):
    t=i/32
    points.append((.12*math.sin(t*math.pi),8*t,-.77-1.2*math.sin(t*math.pi)+1.45*t))
b.cable(points,.16,DARK,12)
b.box((0,8,.74),(1.0,.45,.35),STEEL)
for x in (-.38,.38): b.cylinder((x,8,.52),.065,.1,DARK,'z',6)
module('SM_Shaft_DockedCircuit',b)

b=MeshBuilder()
b.cylinder((0,0,0),.12,.32,STEEL,sides=12)
b.cylinder((0,.18,0),.16,.08,ORANGE,sides=12)
for y in (-.07,.04): b.cylinder((0,y,0),.128,.035,CYAN,sides=12)
module('SM_Shaft_HarnessWeight',b)
b=MeshBuilder()
b.box((0,0,0),(.46,.18,.36),GRAY)
b.cylinder((0,-.13,0),.11,.16,DARK,sides=12)
b.cable([(0,.1,0),(0,3,0),(0,9,0),(0,15,0)],.035,DARK)
module('SM_Shaft_HarnessClamp',b)

# Small observation/maintenance cantilever; the main camera remains unchanged.
b=MeshBuilder()
for side in (-1,1):
    b.beam((side*1.3,7.0,-11.0),(side*1.3,3.8,-19.1),.22,.32,STEEL)
    b.box((side*1.65,3.8,-19.3),(.7,1.1,.3),WHITE)
module('SM_Shaft_DeckSupport',b)

# External station members provide parallax beyond the portholes.
b=MeshBuilder()
for x in (-1.2,1.2):
    for z in (-1.2,1.2): b.beam((x,-10,z),(x,10,z),.18,.18,EXT)
for y in range(-10,11,4):
    b.box((0,y,-1.2),(2.6,.18,.18),EXT)
    b.box((0,y,1.2),(2.6,.18,.18),EXT)
    for z in (-1.2,1.2): b.beam((-1.2,y,z),(1.2,min(y+4,10),z),.13,.13,EXT) if y<10 else None
module('SM_Shaft_ExteriorTruss',b)
b=MeshBuilder()
rng=random.Random(240112)
for i in range(5500):
    n=Vector((rng.uniform(-1,1),rng.uniform(-1,1),rng.uniform(-1,1)))
    if n.length<.05: continue
    n.normalize()
    center=n*245
    right=n.cross(Vector((0,1,0))).normalized()
    up=right.cross(n).normalized()
    size=rng.choices([.055,.095,.17,.24],[50,35,13,2])[0]
    b.solid([tuple(center+sx*right*size+sy*up*size) for sx,sy in [(-1,-1),(1,-1),(1,1),(-1,1)]],[(0,1,2,3)],STARS)
module('SM_Shaft_Starfield',b)

def text_mesh(name, text, size, color, align='CENTER'):
    curve=bpy.data.curves.new(name,'FONT')
    curve.body,curve.size,curve.align_x=text,size,align
    curve.extrude=.002
    curve.resolution_u=2
    curve.materials.append(MATS[color])
    ob=bpy.data.objects.new(name,curve)
    kit_collection.objects.link(ob)
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active=ob
    bpy.ops.object.convert(target='MESH')
    # Text initially lies in Blender XY facing +Z. Map U XY facing -Z to B.
    for v in ob.data.vertices:
        v.co=to_b((v.co.x,v.co.y,-v.co.z))
    kit[name]=ob

text_mesh('SM_Shaft_Sign01','01',.85,WHITE)
text_mesh('SM_Shaft_Sign02','02',.85,WHITE)
text_mesh('SM_Shaft_SectorTitle','L2 / GRAVITY WELL',.5,STEEL)

instances=[]
def place(mesh, name, group, position=(0,0,0), yaw=0, scale=(1,1,1)):
    instances.append(dict(name=name,mesh=mesh,group=group,position=position,yaw=yaw,scale=scale))

heights=list(range(-26,108,7))
for row in range(21):
    for i in range(24):
        window=row in (5,8,11,14,17) and i%3==0
        place('SM_Shaft_PortholePanel' if window else 'SM_Shaft_PressurePanel',f'Pressure shell {row:02d}-{i:02d}','Windows' if window else 'Shell',
              (0,-26.5+row*7,0),i*15)
        if window: place('SM_Shaft_PortholeGlass',f'Triple glazing {row:02d}-{i:02d}','Glazing',(0,-26.5+row*7,0),i*15)
for row,y in enumerate(heights):
    for i in range(24):
        place('SM_Shaft_PressureRib',f'Pressure rib {row:02d}-{i:02d}','Structure',(0,y+3.5,0),i*15)
        if row%3==0: place('SM_Shaft_MajorBulkhead',f'Major bulkhead {row:02d}-{i:02d}','PrimaryStructure',(0,y+3.5,0),i*15)
    place('SM_Shaft_LightRing',f'Light tier {row:02d}','LightTiers',(0,y+3.99,0))
for i in range(24):
    a=math.radians(i*15+7.5)
    place('SM_Shaft_Longeron',f'Longeron {i:02d}','Structure',
          (19.5*math.sin(a),40.5,19.5*math.cos(a)),i*15+7.5)
for i in range(8):
    a=math.radians(i*45+22.5)
    for y in (-15.5,5.5,26.5,47.5,68.5,89.5,110.5):
        place('SM_Shaft_MainColumn',f'Main column {i}-{y}','PrimaryStructure',
              (19.13*math.sin(a),y,19.13*math.cos(a)),i*45+22.5)
for azimuth in (105,135,225,255):
    a=math.radians(azimuth)
    for row in range(21):
        place('SM_Shaft_ServiceConduit',f'Service conduit {azimuth}-{row}','Services',
              (19.12*math.sin(a),-26.5+row*7,19.12*math.cos(a)),azimuth)
for row in range(4):
    z=-17.8+2*row
    for col in range(2):
        x=-.8+1.6*col
        place('SM_Shaft_GrateTile_2m',f'Deck grate {row}-{col}','Deck',(x,7.405,z),scale=(.8,1,1))
        if row%2==0: place('SM_Shaft_DeckBeam_2m',f'Deck beam {row}-{col}','Deck',(x,7.4,z-.9),scale=(.8,1,1))
for x in (-.8,.8):
    place('SM_Shaft_Guardrail_2m',f'Front guard {x}','Deck',(x,7.4,-10.8),scale=(.8,1,1))
for x in (-1.6,1.6):
    for row in range(4):
        place('SM_Shaft_Guardrail_2m',f'Side guard {x}-{row}','Deck',(x,7.4,-17.8+row*2),90)
place('SM_Shaft_DeckSupport','Cantilever load transfer','Deck')
for y in (-8,26,47,68,89):
    for i in range(24): place('SM_Shaft_CatwalkSector',f'Catwalk {y}-{i}','Catwalks',(0,y,0),i*15)
place('SM_Shaft_CableHoist','Main cable suspension','Hoist',(0,29,0))
place('SM_Shaft_IndustrialPlug','Industrial power plug','Plug')
place('SM_Shaft_PlugLuminousCollars','Luminous grip collars','Plug')
for i,scale in [(1,(1,1,1)),(2,(2.2/2.4,2.2/2.4,1.8/1.6))]:
    place('SM_Shaft_IndustrialSocket',f'Industrial socket {i}',f'Socket{i}',scale=scale)
    place('SM_Shaft_SocketStatus',f'Status frame {i}',f'Socket{i}',scale=scale)
    place(f'SM_Shaft_Sign0{i}',f'Circuit number {i}',f'Socket{i}',(0,1.45,-.04))
place('SM_Shaft_SectorTitle','Sector identity','Shell',(-5,21.5,18.7))
for az in (15,30,60,75,285,300,330):
    a=math.radians(az)
    place('SM_Shaft_CableTrunk',f'Strapped cable trunk {az}','DecorativeCables',(18.6*math.sin(a),0,18.6*math.cos(a)),az)
for az in (-62,-31,31,62):
    a=math.radians(az)
    for y in (12,40,68):
        place('SM_Shaft_TwinUtilityRiser',f'Twin riser {az}-{y}','UtilityPipes',
              (18.55*math.sin(a),y,18.55*math.cos(a)),az)
for y in (23.5,44.5,65.5):
    place('SM_Shaft_CurvedPipeHeader',f'Wall distribution header {y}','UtilityPipes',(0,y,0))
for x,z,y,yaw in [(-15,5,23,-50),(15,5,24,50),(-8.3,15.4,31,-28),(8.3,15.4,33,28)]:
    place('SM_Shaft_DropHarness',f'Visible suspended harness {x}-{y}','DecorativeCables',(x,y,z),yaw)
for az in range(0,360,45):
    a=math.radians(az+9)
    for y in (17,59,101):
        place('SM_Shaft_ExteriorTruss',f'External station truss {az}-{y}','Exterior',
              (57*math.sin(a),y,57*math.cos(a)),az)
place('SM_Shaft_Starfield','Distant stellar background','Space')

# Retain the enclosure, but prune service dressing outside the locked camera.
# Evaluate real module vertices, not just origins (long vertical risers matter).
def visible_in_hero(inst):
    pitch=math.radians(12)
    yaw=math.radians(inst['yaw'])
    for vertex in kit[inst['mesh']].data.vertices:
        p=(-vertex.co.x*inst['scale'][0],vertex.co.z*inst['scale'][1],-vertex.co.y*inst['scale'][2])
        x=inst['position'][0]+p[0]*math.cos(yaw)+p[2]*math.sin(yaw)
        y=inst['position'][1]+p[1]-9
        z=inst['position'][2]-p[0]*math.sin(yaw)+p[2]*math.cos(yaw)+15
        depth=y*math.sin(pitch)+z*math.cos(pitch)
        height=y*math.cos(pitch)-z*math.sin(pitch)
        if depth>.1 and abs(x)<depth*math.tan(math.radians(39))*16/9 and abs(height)<depth*math.tan(math.radians(39)):
            return True
    return False
before_cull=len(instances)
instances=[inst for inst in instances if inst['group'] not in ('DecorativeCables','UtilityPipes','Services') or visible_in_hero(inst)]
pruned_dressing=before_cull-len(instances)

for i,(azimuth,y) in enumerate([(-33,14),(33,11),(-55,12.5)]):
    a=math.radians(azimuth)
    place('SM_Shaft_DockedCircuit',f'Connected feeder {i+3:02d}','FixedCircuits',
          (17.9*math.sin(a),y,17.9*math.cos(a)),azimuth)

# Small foreground loose cables, authored here and animated by Unity from the
# same gravity used by the live pendulum. No rigidbodies/capture sockets.
gravity_cables=[dict(anchor=[x,16,z],length=length,width=width)
    for x,z,length,width in [(-4.5,-6.8,5.7,.065),(-4.85,-6.25,5.15,.045),(4.5,-6.8,5.5,.065),(4.85,-6.25,6.1,.045)]]
for i,cable in enumerate(gravity_cables):
    place('SM_Shaft_HarnessClamp',f'Gravity harness clamp {i}','GravityClamps',cable['anchor'])

# Remove unused prototype equipment and deleted cross-cable modules from both
# the source collection and export; only instantiated modules plus the animated
# lead end asset are delivered to Unity.
used_modules={inst['mesh'] for inst in instances}|{'SM_Shaft_HarnessWeight','SM_Shaft_SocketMount'}
for name in list(kit):
    if name not in used_modules:
        bpy.data.objects.remove(kit.pop(name),do_unlink=True)

# Local roots for articulated/interactive pieces: preserve original gameplay pivots.
socket2dir=(-.5,0,math.sqrt(3)/2)
socket_roots={
    'Plug':((0,9,0),0),
    'Socket1':((0,19,20*math.sin(math.pi/3)+.6),0),
    'Socket2':((20*math.sin(math.radians(50))*math.sin(math.pi/3)+socket2dir[0]*.6,
                29-20*math.cos(math.radians(50)),
                20*math.sin(math.radians(50))*.5+socket2dir[2]*.6),-30)
}

def transform_position(p,yaw,t):
    a=math.radians(yaw)
    return (t[0]+p[0]*math.cos(a)+p[2]*math.sin(a),t[1]+p[1],
            t[2]-p[0]*math.sin(a)+p[2]*math.cos(a))

for inst in instances:
    obj=bpy.data.objects.new(inst['name'],kit[inst['mesh']].data)
    preview_collection.objects.link(obj)
    p,yaw=inst['position'],inst['yaw']
    if inst['group'] in socket_roots:
        t,ry=socket_roots[inst['group']]
        p=transform_position(p,ry,t)
        yaw+=ry
    obj.location=to_b(p)
    obj.rotation_euler[2]=-math.radians(yaw)
    # Local Unity (x,y,z) scale maps to Blender (x,z,y).
    obj.scale=(inst['scale'][0],inst['scale'][2],inst['scale'][1])

# Export only the origin-centred unique module kit, before hiding it in the source.
bpy.ops.object.select_all(action='DESELECT')
for obj in kit.values(): obj.select_set(True)
bpy.context.view_layer.objects.active=next(iter(kit.values()))
bpy.ops.export_scene.fbx(filepath=str(OUTPUT/'SM_ShaftKit.fbx'),use_selection=True,
    object_types={'MESH'},axis_forward='-Z',axis_up='Y',bake_space_transform=True,
    apply_scale_options='FBX_SCALE_ALL',use_triangles=True,bake_anim=False,
    use_custom_props=False,mesh_smooth_type='OFF')
kit_collection.hide_render=True
kit_collection.hide_viewport=True

layout=dict(version=3,units='metres',instances=instances,shaftTop=112,
            gravityCables=gravity_cables,prunedDressing=pruned_dressing,
            ringHeights=heights,camera=dict(position=[0,9,-15],euler=[-12,0,0],fov=78))
(OUTPUT/'shaft_layout.json').write_text(json.dumps(layout,indent=2),encoding='utf-8')

# Art-only context: ceiling/floor closure, the existing obstacle and live cable.
def context_mesh(name,builder):
    o=builder.make(name)
    kit_collection.objects.unlink(o)
    preview_collection.objects.link(o)
    return o
b=MeshBuilder()
b.cylinder((0,112.15,0),20,.3,WHITE,sides=96)
b.cylinder((0,-30.15,0),20,.3,DARK,sides=96)
context_mesh('Preview · end bulkheads',b)
b=MeshBuilder()
b.cylinder((0,19,0),.16,20,DARK,sides=12)
context_mesh('Preview · live cable',b)
b=MeshBuilder()
for cable in gravity_cables:
    p=cable['anchor']
    b.cable([(p[0],p[1]-cable['length']*i/16,p[2]) for i in range(17)],cable['width']/2,STEEL)
context_mesh('Preview · gravity cables',b)

camera_data=bpy.data.cameras.new('Robot optical sensor · 78 degrees')
camera=bpy.data.objects.new('CAM_Hero_Centered',camera_data)
scene.collection.objects.link(camera)
camera.location=to_b((0,9,-15))
pitch=math.radians(12)
forward=Vector(to_b((0,math.sin(pitch),math.cos(pitch))))
camera.rotation_euler=forward.to_track_quat('-Z','Y').to_euler()
camera_data.type='PERSP'
camera_data.lens_unit='FOV'
camera_data.angle=2*math.atan(math.tan(math.radians(78)/2)*16/9)
camera_data.clip_end=300
scene.camera=camera

def point(name,p,color,energy,radius=2):
    data=bpy.data.lights.new(name,'POINT')
    data.energy,data.color,data.shadow_soft_size=energy,color,radius
    obj=bpy.data.objects.new(name,data)
    scene.collection.objects.link(obj)
    obj.location=to_b(p)

for p in [(0,12,-9),(0,23,15),(10.5,20,4.5),(-15,12,4)]:
    point('Emergency · red',p,(1,.03,.02),120,2)
for y in (-19,-5,9,23,44,65,86,107):
    for az in (30,150,270):
        a=math.radians(az)
        point('Inspection · neutral', (16*math.sin(a),y,16*math.cos(a)),(.82,.9,1),300,3)
point('Plug work lamp',(0,9.2,0),(.92,.97,1),70,1)
world=bpy.data.worlds.new('Low key engineering ambience')
world.use_nodes=True
background=next(n for n in world.node_tree.nodes if n.type=='BACKGROUND')
background.inputs[0].default_value=(.15,.16,.17,1)
background.inputs[1].default_value=.012
scene.world=world
scene.render.engine='CYCLES'
scene.cycles.samples=24
scene.cycles.use_denoising=True
scene.render.resolution_x=1600
scene.render.resolution_y=900
scene.render.resolution_percentage=100
scene.view_settings.view_transform='AgX'
bpy.ops.object.select_all(action='DESELECT')
bpy.context.view_layer.objects.active=camera
camera.select_set(True)
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            area.spaces.active.region_3d.view_perspective='CAMERA'
            area.spaces.active.clip_end=400

bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/'L2_GravityWell.blend'))
result={'source':str(SOURCE/'L2_GravityWell.blend'),'modules':len(kit),'instances':len(instances),
        'fbx':str(OUTPUT/'SM_ShaftKit.fbx'),'scene':scene.name}
print(json.dumps(result))
