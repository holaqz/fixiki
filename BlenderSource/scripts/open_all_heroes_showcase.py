import bpy
import bmesh
import math
import os
from mathutils import Vector

FBX_DIR = r"D:\fixiki-visuals\Assets\Models\HeroTools"
OUT_BLEND = r"D:\fixiki-visuals\BlenderSource\HeroTools\Fixiki_All8_HeroTools_Showcase.blend"
OUT_PNG = r"C:\Users\fairs\.gemini\antigravity\brain\7721dc1e-2ef8-40d4-abfa-14b3a16d4bfa\scratch\previews\all_8_heroes_lineup.png"

for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj, do_unlink=True)
for col in list(bpy.context.scene.collection.children):
    bpy.context.scene.collection.children.unlink(col)
for col in list(bpy.data.collections):
    if col.users == 0:
        bpy.data.collections.remove(col)
for mesh in list(bpy.data.meshes):
    if mesh.users == 0:
        bpy.data.meshes.remove(mesh)
for lgt in list(bpy.data.lights):
    if lgt.users == 0:
        bpy.data.lights.remove(lgt)
for cam in list(bpy.data.cameras):
    if cam.users == 0:
        bpy.data.cameras.remove(cam)

items = [
    ("Pomogator_Drone.fbx",        (-0.92,  0.00, 0.16), (0, 0, math.radians(18)),               1.00),
    ("Tool_SolderingIron.fbx",     (-0.56, -0.05, 0.14), (math.radians(32), 0, math.radians(-26)), 1.00),
    ("Tool_VacuumBrush.fbx",       (-0.24, -0.04, 0.12), (math.radians(24), 0, math.radians(-24)), 1.00),
    ("Tool_Flashlight.fbx",        ( 0.10,  0.00, 0.14), (math.radians(-16), 0, math.radians(-136)), 1.00),
    ("Tool_Screwdriver_Cross.fbx", ( 0.42, -0.02, 0.16), (math.radians(36), 0, math.radians(-24)), 1.00),
    ("Tool_Screwdriver_Star.fbx",  ( 0.66, -0.02, 0.16), (math.radians(36), 0, math.radians(-24)), 1.00),
    ("Tool_ElectricalTape.fbx",    ( 0.88, -0.08, 0.03), (math.radians(14), 0, math.radians(-22)), 1.00),
    ("Tool_BeaconFlag.fbx",        ( 1.15,  0.06, 0.00), (0, 0, math.radians(-20)),              0.42),
]

hero_col = bpy.data.collections.new("Fixiki_HeroTools_Lineup")
bpy.context.scene.collection.children.link(hero_col)

for fname, loc, rot, scl in items:
    fpath = os.path.join(FBX_DIR, fname)
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=fpath)
    imported = [o for o in bpy.data.objects if o not in before]
    root = bpy.data.objects.new(os.path.splitext(fname)[0] + "_Root", None)
    hero_col.objects.link(root)
    root.location = loc
    root.rotation_euler = rot
    root.scale = (scl, scl, scl)
    for o in imported:
        for c in list(o.users_collection):
            c.objects.unlink(o)
        hero_col.objects.link(o)
        if o.parent is None:
            o.parent = root

# Studio stage
studio_col = bpy.data.collections.new("Studio")
bpy.context.scene.collection.children.link(studio_col)

bm = bmesh.new()
bmesh.ops.create_cube(bm, size=1.0)
bmesh.ops.scale(bm, vec=(6.0, 5.0, 0.02), verts=bm.verts)
bmesh.ops.translate(bm, vec=(0.1, 0.0, -0.01), verts=bm.verts)
fm = bpy.data.meshes.new("Studio_Floor_Mesh")
bm.to_mesh(fm)
bm.free()
floor = bpy.data.objects.new("Studio_Floor", fm)
fmat = bpy.data.materials.new("M_ShowcaseFloor")
fmat.use_nodes = True
fmat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.022, 0.030, 0.046, 1.0)
fmat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.48
floor.data.materials.append(fmat)
studio_col.objects.link(floor)

world = bpy.context.scene.world or bpy.data.worlds.new("StudioWorld")
bpy.context.scene.world = world
world.use_nodes = True
bg = world.node_tree.nodes.get("Background")
if bg:
    bg.inputs["Color"].default_value = (0.05, 0.07, 0.11, 1.0)
    bg.inputs["Strength"].default_value = 0.85

def add_light(name, loc, target, energy, size, col_rgb):
    ld = bpy.data.lights.new(name, type="AREA")
    ld.energy = energy
    ld.size = size
    ld.color = col_rgb
    lo = bpy.data.objects.new(name, ld)
    lo.location = loc
    lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    studio_col.objects.link(lo)

add_light("Key",  (-1.4, -2.2, 2.0), (0.12, 0.0, 0.18), 220.0, 1.8, (1.0, 0.93, 0.84))
add_light("Fill", ( 1.9, -1.8, 1.1), (0.12, 0.0, 0.18),  85.0, 2.2, (0.72, 0.86, 1.0))
add_light("Rim",  ( 0.1,  2.2, 1.5), (0.12, 0.0, 0.18), 180.0, 2.0, (0.82, 0.94, 1.0))

cd = bpy.data.cameras.new("LineupCam")
cd.lens = 48.0
cam = bpy.data.objects.new("LineupCam", cd)
cam.location = (0.14, -3.10, 0.82)
cam.rotation_euler = (Vector((0.14, 0.0, 0.18)) - cam.location).to_track_quat("-Z", "Y").to_euler()
studio_col.objects.link(cam)
bpy.context.scene.camera = cam

# Switch viewport shading to Material Preview so the live Blender GUI looks great immediately!
for area in bpy.context.screen.areas:
    if area.type == "VIEW_3D":
        for space in area.spaces:
            if space.type == "VIEW_3D":
                space.shading.type = "MATERIAL"
                space.region_3d.view_perspective = "CAMERA"

scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x = 1600
scene.render.resolution_y = 680
scene.view_settings.view_transform = "AgX"
scene.render.image_settings.file_format = "PNG"
scene.render.filepath = OUT_PNG
bpy.ops.render.render(write_still=True)
bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)
result = {"blend": OUT_BLEND, "png": OUT_PNG, "imported_count": len(items)}
