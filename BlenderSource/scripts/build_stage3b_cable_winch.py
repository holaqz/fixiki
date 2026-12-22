"""
Build Stage 3B High-Craft Interactive Mechanics models in Blender 5.3.1:
  1. Station_FrayedCable.fbx  (VR_Frayed_Cable_Task: steel floor saddle clamps with hex bolts,
                               smooth swept cable arches, torn frayed rubber cuffs, twisted multi-strand copper wire!)
  2. Station_RamWinch.fbx     (VR_RAM_Winch_Station: industrial winch base pedestal, grooved steel cable drum,
                               separate Crank_Visual pivoted at Crank_Pivot, grooved brass pulley wheel!)
"""
import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

OUT_FBX_DIR = r"D:\fixiki-visuals\Assets\Models\Stage2Parts"
OUT_BLEND_DIR = r"D:\fixiki-visuals\BlenderSource\Stage2Parts"
PREVIEW_DIR = r"C:\Users\fairs\.gemini\antigravity\brain\7721dc1e-2ef8-40d4-abfa-14b3a16d4bfa\scratch\previews"
os.makedirs(OUT_FBX_DIR, exist_ok=True)
os.makedirs(OUT_BLEND_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


def clear_scene():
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
    for mat in list(bpy.data.materials):
        if mat.users == 0 and mat.name.startswith("M_"):
            bpy.data.materials.remove(mat)


def srgb_to_linear(hex_str):
    hex_str = hex_str.lstrip("#")
    r, g, b = (int(hex_str[i:i+2], 16) / 255.0 for i in (0, 2, 4))
    conv = lambda c: c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    return (conv(r), conv(g), conv(b), 1.0)


def get_mat(name, hex_color, metallic=0.0, roughness=0.45):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = srgb_to_linear(hex_color)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def build_palette():
    return {
        "slate_dark":    get_mat("M_Hero_SlateDark",     "#252D38", 0.18, 0.44),
        "rubber_grip":   get_mat("M_Hero_RubberGrip",    "#181C22", 0.00, 0.78),
        "orange_accent": get_mat("M_Hero_OrangeAccent",  "#F2681A", 0.05, 0.34),
        "yellow_accent": get_mat("M_Hero_YellowAccent",  "#F5C024", 0.08, 0.36),
        "copper":        get_mat("M_Hero_Copper",        "#DC7A3C", 0.92, 0.28),
        "brass":         get_mat("M_Hero_Brass",         "#DFB145", 0.92, 0.30),
        "brushed_steel": get_mat("M_Hero_BrushedSteel",  "#C6CFD9", 0.92, 0.26),
        "dark_oxide":    get_mat("M_Hero_DarkOxideMetal","#3B424D", 0.88, 0.34),
    }


def make_collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def link_to_col(obj, col):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    col.objects.link(obj)


def set_smooth_with_bevel(obj, bevel_width=0.004, bevel_segs=2):
    if bevel_width > 0:
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        bm.edges.ensure_lookup_table()
        sharp = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) >= math.radians(32.0)]
        if sharp:
            try:
                bmesh.ops.bevel(bm, geom=sharp, offset=bevel_width, offset_type="OFFSET",
                                segments=bevel_segs, profile=0.5, affect="EDGES", clamp_overlap=True)
            except Exception:
                pass
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        for f in bm.faces:
            f.smooth = True
        bm.to_mesh(obj.data)
        bm.free()
        obj.data.update()
    else:
        for p in obj.data.polygons:
            p.use_smooth = True


def create_mesh_obj(name, bm, mat, col, location=(0, 0, 0), rotation=(0, 0, 0)):
    mesh = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.location = location
    obj.rotation_euler = rotation
    if mat is not None:
        obj.data.materials.append(mat)
    link_to_col(obj, col)
    return obj


def bm_box(sx, sy, sz, center=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=bm.verts)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    return bm


def bm_cylinder(radius, depth, segments=24, axis="Z", center=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments,
                          radius1=radius, radius2=radius, depth=depth)
    if axis == "Y":
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "X"), verts=bm.verts)
    elif axis == "X":
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "Y"), verts=bm.verts)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    return bm


def bm_tube_along_points(pts, radius, segs=16, cap_ends=True):
    bm = bmesh.new()
    rings = []
    n = len(pts)
    for i, p in enumerate(pts):
        p = Vector(p)
        if i == 0:
            tan = (Vector(pts[1]) - p).normalized()
        elif i == n - 1:
            tan = (p - Vector(pts[i - 1])).normalized()
        else:
            tan = (Vector(pts[i + 1]) - Vector(pts[i - 1])).normalized()
        up = Vector((0, 1, 0)) if abs(tan.y) < 0.9 else Vector((1, 0, 0))
        binorm = tan.cross(up).normalized()
        norm = binorm.cross(tan).normalized()
        ring = []
        for k in range(segs):
            a = 2.0 * math.pi * k / segs
            offset = (binorm * math.cos(a) + norm * math.sin(a)) * radius
            ring.append(bm.verts.new(p + offset))
        rings.append(ring)
    for i in range(n - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(segs):
            nk = (k + 1) % segs
            bm.faces.new((r0[k], r0[nk], r1[nk], r1[k]))
    if cap_ends:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def join_objects(objs, target_name, col, uv_scale=2.0):
    combined_bm = bmesh.new()
    mat_list = []
    mat_to_idx = {}
    for o in objs:
        mesh_data = o.data
        mat_xform = Matrix.LocRotScale(o.location, o.rotation_euler.to_quaternion(), o.scale)
        slot_map = {}
        for si, m in enumerate(mesh_data.materials):
            if m is None:
                continue
            if m.name not in mat_to_idx:
                mat_to_idx[m.name] = len(mat_list)
                mat_list.append(m)
            slot_map[si] = mat_to_idx[m.name]
        tmp_bm = bmesh.new()
        tmp_bm.from_mesh(mesh_data)
        bmesh.ops.transform(tmp_bm, matrix=mat_xform, verts=tmp_bm.verts)
        vmap = [combined_bm.verts.new(v.co) for v in tmp_bm.verts]
        for f in tmp_bm.faces:
            try:
                nf = combined_bm.faces.new([vmap[v.index] for v in f.verts])
                nf.smooth = True
                nf.material_index = slot_map.get(f.material_index, 0)
            except ValueError:
                pass
        tmp_bm.free()
        bpy.data.objects.remove(o, do_unlink=True)
        if mesh_data.users == 0:
            bpy.data.meshes.remove(mesh_data)

    combined_bm.normal_update()
    ngons = [f for f in combined_bm.faces if len(f.verts) > 4]
    if ngons:
        bmesh.ops.triangulate(combined_bm, faces=ngons)
    combined_bm.normal_update()
    uv_layer = combined_bm.loops.layers.uv.verify()
    for f in combined_bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x * uv_scale, co.y * uv_scale
            elif ax >= ay and ax >= az:
                u, v = co.y * uv_scale, co.z * uv_scale
            else:
                u, v = co.x * uv_scale, co.z * uv_scale
            loop[uv_layer].uv = (u, v)

    new_mesh = bpy.data.meshes.new(target_name + "_Mesh")
    combined_bm.to_mesh(new_mesh)
    combined_bm.free()
    for m in mat_list:
        new_mesh.materials.append(m)
    res = bpy.data.objects.new(target_name, new_mesh)
    link_to_col(res, col)
    return res


def export_collection_fbx(col, filepath):
    bpy.context.view_layer.update()
    objs = list(col.objects)
    if not objs:
        return
    rot180 = Matrix.Rotation(math.pi, 4, "Z")
    saved_locs = []
    for o in objs:
        saved_locs.append((o, o.location.copy()))
        o.location.x = -o.location.x
        o.location.y = -o.location.y
        if o.type == "MESH" and o.data is not None:
            o.data.transform(rot180)
            o.data.update()
    bpy.context.view_layer.update()
    try:
        with bpy.context.temp_override(selected_objects=objs, active_object=objs[0]):
            bpy.ops.export_scene.fbx(
                filepath=filepath, use_selection=True, global_scale=1.0,
                apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                axis_forward="-Z", axis_up="Y", bake_space_transform=True,
                object_types={"MESH", "EMPTY"}, mesh_smooth_type="FACE",
                use_tspace=True, path_mode="AUTO",
            )
    finally:
        for o, loc in saved_locs:
            o.location = loc
            if o.type == "MESH" and o.data is not None:
                o.data.transform(rot180)
                o.data.update()
        bpy.context.view_layer.update()


# ===========================================================================
# 1. FRAYED CABLE ARCH (VR_Frayed_Cable_Task)
# Exact layout: Clamps at x=+-1.05, z=0; Cable rises to z=1.15; exposed bare copper x in [-0.43, +0.43]
# ===========================================================================
def build_frayed_cable(mats):
    col = make_collection("Station_FrayedCable")
    parts = []

    for side in (-1.0, 1.0):
        # Heavy industrial steel floor saddle clamp with 4 hex bolts!
        bm = bm_box(0.36, 0.36, 0.10, center=(side * 1.05, 0, 0.05))
        clamp = create_mesh_obj(f"Cable_ClampBase_{side}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(clamp, 0.014, 2)
        parts.append(clamp)

        bm = bm_cylinder(0.125, 0.14, segments=20, axis="Z", center=(side * 1.05, 0, 0.15))
        grom = create_mesh_obj(f"Cable_Grommet_{side}", bm, mats["yellow_accent"], col)
        set_smooth_with_bevel(grom, 0.015, 2)
        parts.append(grom)

        for bx in (-0.12, 0.12):
            for by in (-0.12, 0.12):
                bm = bm_cylinder(0.025, 0.04, segments=6, axis="Z", center=(side * 1.05 + bx, by, 0.11))
                bolt = create_mesh_obj(f"Cable_Bolt_{side}_{bx}_{by}", bm, mats["dark_oxide"], col)
                set_smooth_with_bevel(bolt, 0.004, 1)
                parts.append(bolt)

        # Smooth sweeping 90-degree insulated rubber cable riser -> horizontal sleeve (stops at x=+-0.43)
        # 12-segment circular arc elbow (center x=side*0.77, z=0.87, r=0.28) for buttery smooth bend!
        curve_pts = [
            (side * 1.05, 0.0, 0.12),
            (side * 1.05, 0.0, 0.50),
            (side * 1.05, 0.0, 0.87),
        ]
        arc_r = 0.28
        cx_arc = side * (1.05 - arc_r)
        cz_arc = 1.15 - arc_r
        for k in range(1, 13):
            a = (math.pi * 0.5) * (k / 12.0)
            px = cx_arc + side * arc_r * math.cos(a)
            pz = cz_arc + arc_r * math.sin(a)
            curve_pts.append((px, 0.0, pz))
        curve_pts.append((side * 0.43, 0.0, 1.15))

        bm = bm_tube_along_points(curve_pts, radius=0.078, segs=22, cap_ends=True)
        cable = create_mesh_obj(f"Cable_Jacket_{side}", bm, mats["rubber_grip"], col)
        set_smooth_with_bevel(cable, 0.0)
        parts.append(cable)

        # Torn peeled jacket cuff collar where insulation ripped open
        bm = bm_cylinder(0.088, 0.045, segments=20, axis="X", center=(side * 0.45, 0, 1.15))
        cuff = create_mesh_obj(f"Cable_RipCuff_{side}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(cuff, 0.008, 2)
        parts.append(cuff)

    join_objects(parts, "FrayedCable_Frame", col, uv_scale=2.5)

    # Separate bare copper mesh so VRFrayedCableTask.bareCopperVisuals can hide it cleanly upon full repair!
    copper_parts = []
    for s_idx in range(7):
        ang0 = 2.0 * math.pi * s_idx / 7.0
        pts = []
        steps = 22
        for k in range(steps + 1):
            t = k / steps
            x = -0.44 + 0.88 * t
            twist = ang0 + t * math.pi * 4.5
            rad = 0.044 + (0.016 if s_idx in (1, 4) else 0.005) * math.sin(t * math.pi)
            y = rad * math.cos(twist)
            z = 1.15 + rad * math.sin(twist)
            pts.append((x, y, z))
        bm = bm_tube_along_points(pts, radius=0.0145, segs=10, cap_ends=True)
        strand = create_mesh_obj(f"Cable_CopperStrand_{s_idx}", bm, mats["copper"], col)
        set_smooth_with_bevel(strand, 0.0)
        copper_parts.append(strand)

    join_objects(copper_parts, "FrayedCable_BareCopper", col, uv_scale=3.0)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Station_FrayedCable.fbx"))
    return col


# ===========================================================================
# 2. RAM WINCH STATION (VR_RAM_Winch_Station)
# Separate animated parts:
#   - RamWinch_Base        (static pedestal + cheek plates + axle at origin)
#   - RamWinch_Drum        (pivoted at (0,0,1.18) -> rotates around X when cranking!)
#   - RamWinch_CrankArm    (pivoted at (0.32,0,1.18) -> rotates with Crank_Pivot!)
#   - RamWinch_CrankHandle (pivoted at (0.32,0,1.18) -> separate renderer for VRRamWinch.handleRenderer!)
# ===========================================================================
def build_ram_winch(mats):
    col = make_collection("Station_RamWinch")

    # 1. Static Pedestal + Side Cheek Plates + Axle
    b_parts = []
    bm = bm_box(0.64, 0.64, 0.14, center=(0, 0, 0.07))
    foot = create_mesh_obj("Winch_BasePlate", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(foot, 0.02, 2)
    b_parts.append(foot)

    bm = bm_box(0.52, 0.52, 0.88, center=(0, 0, 0.56))
    ped = create_mesh_obj("Winch_Pedestal", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(ped, 0.025, 2)
    b_parts.append(ped)

    bm = bm_box(0.55, 0.55, 0.10, center=(0, 0, 0.88))
    yband = create_mesh_obj("Winch_SafetyBand", bm, mats["yellow_accent"], col)
    set_smooth_with_bevel(yband, 0.012, 2)
    b_parts.append(yband)

    for sx in (-0.23, 0.23):
        bm = bm_box(0.06, 0.42, 0.36, center=(sx, 0, 1.18))
        cheek = create_mesh_obj(f"Winch_Cheek_{sx}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(cheek, 0.012, 2)
        b_parts.append(cheek)

    bm = bm_cylinder(0.042, 0.66, segments=20, axis="X", center=(0.04, 0, 1.18))
    axle = create_mesh_obj("Winch_Axle", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(axle, 0.006, 2)
    b_parts.append(axle)

    join_objects(b_parts, "RamWinch_Base", col, uv_scale=1.5)

    # 2. Rotating Drum (centered locally at (0,0,0), placed at (0,0,1.18))
    d_parts = []
    bm = bm_cylinder(0.145, 0.36, segments=28, axis="X", center=(0, 0, 0))
    drum = create_mesh_obj("Winch_DrumCore", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(drum, 0.008, 2)
    d_parts.append(drum)

    for cx in (-0.12, -0.08, -0.04, 0.0, 0.04, 0.08, 0.12):
        bm = bm_cylinder(0.156, 0.026, segments=24, axis="X", center=(cx, 0, 0))
        coil = create_mesh_obj(f"Winch_Coil_{cx}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(coil, 0.008, 2)
        d_parts.append(coil)

    for fx in (-0.175, 0.175):
        bm = bm_cylinder(0.20, 0.028, segments=28, axis="X", center=(fx, 0, 0))
        flange = create_mesh_obj(f"Winch_Flange_{fx}", bm, mats["copper"], col)
        set_smooth_with_bevel(flange, 0.008, 2)
        d_parts.append(flange)

    drum_obj = join_objects(d_parts, "RamWinch_Drum", col, uv_scale=2.0)
    drum_obj.location = (0.0, 0.0, 1.18)

    # 3. Crank Arm (pivoted at Crank_Pivot = (0.32, 0, 1.18))
    arm_parts = []
    bm = bm_cylinder(0.062, 0.06, segments=20, axis="X", center=(0.02, 0, 0.0))
    hub = create_mesh_obj("Crank_Hub", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(hub, 0.01, 2)
    arm_parts.append(hub)

    bm = bm_box(0.046, 0.075, 0.34, center=(0.025, 0, 0.15))
    arm = create_mesh_obj("Crank_Arm", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(arm, 0.012, 2)
    arm_parts.append(arm)

    arm_obj = join_objects(arm_parts, "RamWinch_CrankArm", col, uv_scale=2.5)
    arm_obj.location = (0.32, 0.0, 1.18)

    # 4. Crank Handle (separate renderer for VRRamWinch.handleRenderer status glow!)
    h_parts = []
    bm = bm_cylinder(0.038, 0.16, segments=20, axis="X", center=(0.125, 0, 0.30))
    hdl = create_mesh_obj("Crank_HandleGrip", bm, mats["rubber_grip"], col)
    set_smooth_with_bevel(hdl, 0.01, 2)
    h_parts.append(hdl)

    bm = bm_cylinder(0.044, 0.024, segments=20, axis="X", center=(0.205, 0, 0.30))
    endcap = create_mesh_obj("Crank_EndCap", bm, mats["yellow_accent"], col)
    set_smooth_with_bevel(endcap, 0.008, 2)
    h_parts.append(endcap)

    hdl_obj = join_objects(h_parts, "RamWinch_CrankHandle", col, uv_scale=2.5)
    hdl_obj.location = (0.32, 0.0, 1.18)

    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Station_RamWinch.fbx"))
    return col


clear_scene()
mats = build_palette()
c_cab = build_frayed_cable(mats)
c_win = build_ram_winch(mats)

sc = make_collection("Studio")
p1 = bpy.data.objects.new("Cab_Prev", None)
bpy.context.scene.collection.objects.link(p1)
p1.location = (-0.85, 0.0, 0.0)
for o in c_cab.objects:
    o.parent = p1

p2 = bpy.data.objects.new("Winch_Prev", None)
bpy.context.scene.collection.objects.link(p2)
p2.location = (0.95, 0.0, 0.0)
p2.rotation_euler = (0, 0, math.radians(-28))
for o in c_win.objects:
    o.parent = p2

bm = bm_box(6.0, 5.0, 0.02, center=(0, 0, -0.01))
fl = create_mesh_obj("Studio_Floor", bm, get_mat("M_Floor3B", "#1A202B", 0.05, 0.52), sc)
join_objects([fl], "Studio_Floor", sc)

world = bpy.context.scene.world or bpy.data.worlds.new("StudioWorld")
bpy.context.scene.world = world
world.use_nodes = True
if world.node_tree.nodes.get("Background"):
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.05, 0.07, 0.11, 1.0)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.85

def add_light(name, loc, target, energy, size, hex_c):
    ld = bpy.data.lights.new(name, type="AREA")
    ld.energy = energy
    ld.size = size
    ld.color = srgb_to_linear(hex_c)[:3]
    lo = bpy.data.objects.new(name, ld)
    lo.location = loc
    lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    link_to_col(lo, sc)

add_light("Key",  (-2.0, -3.2, 2.8), (0.0, 0.0, 0.65), 320.0, 2.2, "#FFF2DF")
add_light("Fill", ( 2.5, -2.5, 1.6), (0.0, 0.0, 0.65), 130.0, 2.6, "#B8DAFF")
add_light("Rim",  ( 0.0,  2.8, 2.2), (0.0, 0.0, 0.65), 240.0, 2.4, "#DDF2FF")

cd = bpy.data.cameras.new("S3BCam")
cd.lens = 45.0
cam = bpy.data.objects.new("S3BCam", cd)
cam.location = (0.0, -4.1, 1.55)
cam.rotation_euler = (Vector((0.0, 0.0, 0.68)) - cam.location).to_track_quat("-Z", "Y").to_euler()
link_to_col(cam, sc)
bpy.context.scene.camera = cam

out_png = os.path.join(PREVIEW_DIR, "stage3b_cable_winch.png")
scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x = 1440
scene.render.resolution_y = 760
scene.view_settings.view_transform = "AgX"
scene.render.image_settings.file_format = "PNG"
scene.render.filepath = out_png
bpy.ops.render.render(write_still=True)
result = {"exported": ["Station_FrayedCable.fbx", "Station_RamWinch.fbx"], "preview": out_png}
