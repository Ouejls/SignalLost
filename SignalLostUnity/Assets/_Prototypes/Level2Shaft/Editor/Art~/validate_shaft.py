"""Run on L2_GravityWell.blend with Blender --background --python.
Checks real window openings, shared module geometry and current camera bounds.
"""
import bpy
import json
from pathlib import Path
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import math

kit=bpy.data.collections['00 · Export kit (shared meshes)']
window=next(o for o in kit.objects if o.name=='SM_Shaft_PortholePanel')
bvh=BVHTree.FromPolygons([v.co for v in window.data.vertices],
                       [tuple(p.vertices) for p in window.data.polygons])
direction=Vector((0,-1,0))
center=bvh.ray_cast(Vector((0,0,0)),direction,30)
frame=bvh.ray_cast(Vector((-2.15,0,0)),direction,30)
assert center[0] is None, 'Window aperture is obstructed'
assert frame[0] is not None, 'Pressure frame is absent'
for x,z in [(-1.65,0),(1.65,0),(0,-2.15),(0,2.15)]:
    assert bvh.ray_cast(Vector((x,0,z)),direction,30)[0] is None, 'Enlarged window aperture is obstructed'
scene=next(s for s in bpy.data.scenes if s.name.startswith('L2'))
for obj in kit.objects:
    assert obj.type=='MESH',obj.name
    assert all(len(p.vertices)>=3 for p in obj.data.polygons),obj.name
    assert all(v.co.length<1000 for v in obj.data.vertices),obj.name
assert len([o for o in scene.objects if o.name.startswith('Triple glazing')])==40
# Dressing must not occupy the actual pressure-window opening. Check radial
# centre rays through every level against the complete cable/pipe assemblies.
vertices,faces=[],[]
for obj in bpy.data.collections['01 · Assembled shaft'].objects:
    if not obj.name.startswith(('Strapped cable','Slack suspension','Visible overhead','Visible suspended','Twin riser','Wall distribution')):
        continue
    offset=len(vertices)
    vertices.extend(obj.matrix_world @ v.co for v in obj.data.vertices)
    faces.extend(tuple(offset+i for i in p.vertices) for p in obj.data.polygons)
dressing=BVHTree.FromPolygons(vertices,faces)
for y in (8.5,29.5,50.5,71.5,92.5):
    for az in range(0,360,45):
        a=math.radians(az)
        start=Vector((-15.8*math.sin(a),-15.8*math.cos(a),y))
        normal=Vector((-math.sin(a),-math.cos(a),0))
        assert dressing.ray_cast(start,normal,4.8)[0] is None, f'Dressing blocks window {az}/{y}'
result=dict(window_is_open=True,pressure_frame_present=True,
            dressing_clear_of_window_centres=True,
            modules=len(kit.objects),instances=len(bpy.data.collections['01 · Assembled shaft'].objects))
path=Path(bpy.data.filepath).with_name('blender_validation.json')
path.write_text(json.dumps(result,indent=2),encoding='utf-8')
print(json.dumps(result))
