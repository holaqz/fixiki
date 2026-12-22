"""
Build Stage 3 Interactive Station models in Blender 5.3.1:
  1. Station_TeleportUrn.fbx  (1:1 Workshop Desktop Shrink-Teleport Urn: hollow inner bore r=0.072m, h=0.146m)
  2. Station_StarChest.fbx    (PSU Armored Star Vault Chest: separate StarChest_Body + StarChest_Lid pivoted at hinge!)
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


def get_mat(name, hex_color, metallic=0.0, roughness=0.45, emission_hex=None, emission_strength=0.0):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = srgb_to_linear(hex_color)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if emission_hex and emission_strength > 0.0 and "Emission Color" in bsdf.inputs:
        bsdf.inputs["Emission Color"].default_value = srgb_to_linear(emission_hex)
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def build_palette():
    return {
        "slate_dark":     get_mat("M_Hero_SlateDark",     "#252D38", 0.18, 0.44),
        "rubber_grip":    get_mat("M_Hero_RubberGrip",    "#181C22", 0.00, 0.78),
        "cyan_emissive":  get_mat("M_Hero_CyanGlow",      "#24DCFF", 0.00, 0.20, "#24DCFF", 2.6),
        "orange_accent":  get_mat("M_Hero_OrangeAccent",  "#F2681A", 0.05, 0.34),
        "copper":         get_mat("M_Hero_Copper",        "#DC7A3C", 0.92, 0.28),
        "brass":          get_mat("M_Hero_Brass",         "#DFB145", 0.92, 0.30),
        "gold_24k":       get_mat("M_Hero_Gold24K",       "#FFCC33", 0.98, 0.16, "#FFB81C", 0.30),
        "brushed_steel":  get_mat("M_Hero_BrushedSteel",  "#C6CFD9", 0.92, 0.26),
        "esd_mat_teal":   get_mat("M_Hero_EsdMatTeal",    "#1E6B7A", 0.00, 0.68),
        "ceramic_white":  get_mat("M_Hero_CeramicWhite",  "#E9EFF5", 0.04, 0.34),
    }


def make_collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def link_to_col(obj, col):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    col.objects.link(obj)


def set_smooth_with_bevel(obj, bevel_width=0.003, bevel_segs=2):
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


def bm_lathe(profile_rz, segments=32, axis="Z", cap_start=True, cap_end=True):
    bm = bmesh.new()
    rings = []
    for r, a in profile_rz:
        ring = []
        for i in range(segments):
            ang = 2.0 * math.pi * i / segments
            c, s = math.cos(ang), math.sin(ang)
            v = bm.verts.new((r * c, a, r * s)) if axis == "Y" else bm.verts.new((r * c, r * s, a))
            ring.append(v)
        rings.append(ring)
    for k in range(len(rings) - 1):
        r0, r1 = rings[k], rings[k + 1]
        for i in range(segments):
            ni = (i + 1) % segments
            bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))
    if cap_start and profile_rz[0][0] > 1e-5:
        bm.faces.new(list(reversed(rings[0])))
    if cap_end and profile_rz[-1][0] > 1e-5:
        bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def bm_box(sx, sy, sz, center=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=bm.verts)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    return bm


def bm_cylinder(radius, depth, segments=28, axis="Z", center=(0, 0, 0)):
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


def join_objects(objs, target_name, col, uv_scale=2.5):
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
# 1. MACRO TELEPORT URN (Desktop 1:1 Shrink-Teleport Chamber)
# Exact hollow cylinder: inner r=0.072m, outer r=0.092m, z in [0.0, 0.146m]
# ===========================================================================
def build_teleport_urn(mats):
    col = make_collection("Station_TeleportUrn")
    parts = []

    # True hollow sculpted urn cup revolved around Z (resting cleanly at z=0)
    urn_prof = [
        (0.095, 0.000),
        (0.098, 0.012),
        (0.090, 0.028),
        (0.088, 0.124),
        (0.094, 0.138),
        (0.088, 0.148),  # Rounded rim
        (0.076, 0.148),
        (0.072, 0.136),
        (0.072, 0.022),  # Deep hollow bore for dropping Macro RAM stick!
    ]
    bm = bm_lathe(urn_prof, segments=32, axis="Z", cap_start=True, cap_end=True)
    body = create_mesh_obj("Urn_ChamberShell", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(body, 0.0)
    parts.append(body)

    # 6 vertical copper induction stabilizer ribs around the exterior
    for i in range(6):
        ang = math.radians(i * 60.0)
        rx, ry = 0.091 * math.cos(ang), 0.091 * math.sin(ang)
        bm = bm_box(0.014, 0.020, 0.118, center=(0, 0, 0))
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(ang, 3, "Z"), verts=bm.verts)
        bmesh.ops.translate(bm, vec=(rx, ry, 0.076), verts=bm.verts)
        rib = create_mesh_obj(f"Urn_Rib_{i}", bm, mats["copper"], col)
        set_smooth_with_bevel(rib, 0.003, 2)
        parts.append(rib)

    join_objects(parts, "TeleportUrn_Body", col, uv_scale=6.0)

    # Separate Glowing Cyan portal vortex floor disc + rim energy ring (wired to VRTeleportUrn.portalRingRenderer!)
    ring_parts = []
    bm = bm_cylinder(0.070, 0.006, segments=28, axis="Z", center=(0, 0, 0.025))
    disc = create_mesh_obj("Urn_VortexFloor", bm, mats["cyan_emissive"], col)
    set_smooth_with_bevel(disc, 0.001, 1)
    ring_parts.append(disc)

    bm = bm_lathe([
        (0.0945, 0.131),
        (0.0960, 0.136),
        (0.0945, 0.141),
        (0.0900, 0.141),
        (0.0900, 0.131),
        (0.0945, 0.131),
    ], segments=32, axis="Z", cap_start=False, cap_end=False)
    rim = create_mesh_obj("Urn_RimGlow", bm, mats["cyan_emissive"], col)
    set_smooth_with_bevel(rim, 0.0)
    ring_parts.append(rim)

    join_objects(ring_parts, "TeleportUrn_PortalRing", col, uv_scale=6.0)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Station_TeleportUrn.fbx"))
    return col


# ===========================================================================
# 2. PSU STAR CHEST (Armored Industrial Vault Crate + Hinged Star Lid!)
# Body: 1.50m W x 0.78m H x 1.00m D centered at (0,0,0), z in [0.0, 0.78]
# Lid: separate mesh pivoted cleanly at Chest_Lid_Hinge (local center at y=-0.48, z=+0.04)!
# ===========================================================================
def build_star_chest(mats):
    col = make_collection("Station_StarChest")

    # --- CHEST BODY (hollow industrial vault box matching walls at X=+-0.71, Y=+-0.46) ---
    b_parts = []
    # Floor slab
    bm = bm_box(1.50, 1.00, 0.10, center=(0, 0, 0.05))
    fl = create_mesh_obj("Chest_Base", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(fl, 0.015, 2)
    b_parts.append(fl)

    # 4 thick beveled vault walls (hollow inside so Star Screwdriver rests visibly on velvet pad!)
    for wy in (-0.46, 0.46):
        bm = bm_box(1.50, 0.09, 0.70, center=(0, wy, 0.43))
        w = create_mesh_obj(f"Chest_WallY_{wy}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(w, 0.014, 2)
        b_parts.append(w)
    for wx in (-0.71, 0.71):
        bm = bm_box(0.09, 0.86, 0.70, center=(wx, 0, 0.43))
        w = create_mesh_obj(f"Chest_WallX_{wx}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(w, 0.014, 2)
        b_parts.append(w)

    # 4 heavy copper corner armor brackets + glowing cyan lock strip on front (-Y)
    for sx in (-0.73, 0.73):
        for sy in (-0.48, 0.48):
            bm = bm_box(0.16, 0.16, 0.76, center=(sx, sy, 0.39))
            br = create_mesh_obj(f"Chest_Corner_{sx}_{sy}", bm, mats["copper"], col)
            set_smooth_with_bevel(br, 0.02, 2)
            b_parts.append(br)

    # Front brushed-steel lock escutcheon + glowing cyan lock bar
    bm = bm_box(0.42, 0.07, 0.24, center=(0, -0.51, 0.62))
    lock_plate = create_mesh_obj("Chest_LockPlate", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(lock_plate, 0.014, 2)
    b_parts.append(lock_plate)

    bm = bm_box(0.28, 0.03, 0.05, center=(0, -0.545, 0.62))
    lock_glow = create_mesh_obj("Chest_LockGlow", bm, mats["cyan_emissive"], col)
    set_smooth_with_bevel(lock_glow, 0.008, 1)
    b_parts.append(lock_glow)

    # Cushioned teal/orange interior tool cradle pad (z=0.14)
    bm = bm_box(1.12, 0.56, 0.10, center=(0, 0, 0.14))
    pad = create_mesh_obj("Chest_InnerPad", bm, mats["esd_mat_teal"], col)
    set_smooth_with_bevel(pad, 0.025, 2)
    b_parts.append(pad)

    # Side heavy steel grab handles
    for sx in (-0.78, 0.78):
        bm = bm_box(0.06, 0.38, 0.06, center=(sx, 0, 0.46))
        hdl = create_mesh_obj(f"Chest_Handle_{sx}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(hdl, 0.012, 2)
        b_parts.append(hdl)

    join_objects(b_parts, "StarChest_Body", col, uv_scale=1.2)

    # --- HINGED ARMORED LID (local pivot = Chest_Lid_Hinge at Unity (0, 0.78, 0.48) => Blender (0, 0.48, 0.78)) ---
    # Lid spans from hinge (local y=0) forward to local y=-0.96, center at local (0, -0.48, 0.04)!
    l_parts = []
    bm = bm_box(1.56, 1.04, 0.10, center=(0, -0.48, 0.05))
    lid_slab = create_mesh_obj("Chest_LidSlab", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(lid_slab, 0.018, 2)
    l_parts.append(lid_slab)

    # Raised armored dome crown on lid
    bm = bm_box(1.24, 0.76, 0.07, center=(0, -0.48, 0.115))
    crown = create_mesh_obj("Chest_LidCrown", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(crown, 0.022, 2)
    l_parts.append(crown)

    # 2 copper reinforcement straps + hinge knuckles at y=0
    for sx in (-0.54, 0.54):
        bm = bm_box(0.11, 1.06, 0.13, center=(sx, -0.48, 0.06))
        strap = create_mesh_obj(f"Chest_LidStrap_{sx}", bm, mats["copper"], col)
        set_smooth_with_bevel(strap, 0.014, 2)
        l_parts.append(strap)

        bm = bm_cylinder(0.045, 0.18, segments=16, axis="X", center=(sx, 0.02, 0.02))
        knuckle = create_mesh_obj(f"Chest_Hinge_{sx}", bm, mats["brass"], col)
        set_smooth_with_bevel(knuckle, 0.008, 2)
        l_parts.append(knuckle)

    # Bold 24K Gold 6-point Torx Star Medallion centered on lid!
    bm = bm_cylinder(0.24, 0.04, segments=24, axis="Z", center=(0, -0.48, 0.155))
    med = create_mesh_obj("Chest_StarBase", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(med, 0.01, 2)
    l_parts.append(med)

    for k in range(3):
        ang = math.radians(k * 60.0)
        bm = bm_box(0.32, 0.085, 0.05, center=(0, 0, 0))
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(ang, 3, "Z"), verts=bm.verts)
        bmesh.ops.translate(bm, vec=(0, -0.48, 0.182), verts=bm.verts)
        star_arm = create_mesh_obj(f"Chest_StarArm_{k}", bm, mats["gold_24k"], col)
        set_smooth_with_bevel(star_arm, 0.012, 2)
        l_parts.append(star_arm)

    lid_obj = join_objects(l_parts, "StarChest_Lid", col, uv_scale=1.2)
    # Place lid at hinge height ONLY in showcase; keep FBX pivot cleanly at local (0,0,0) by setting location=(0, 0.48, 0.78)
    # Wait: in Unity we parent StarChest_Lid under Chest_Lid_Hinge with localPosition=Vector3.zero!
    # So lid mesh stays at local pivot (0,0,0) with lid body centered at (0, -0.48, 0.05) -> EXACT match!
    lid_obj.location = (0.0, 0.48, 0.78)

    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Station_StarChest.fbx"))
    return col


clear_scene()
mats = build_palette()
c_urn   = build_teleport_urn(mats)
c_chest = build_star_chest(mats)

# Render showcase
sc = make_collection("Studio")
# Position Urn (scaled 3x for side-by-side visibility) & Chest (slightly cracked open 28 deg!)
p_urn = bpy.data.objects.new("Urn_Prev", None)
bpy.context.scene.collection.objects.link(p_urn)
p_urn.location = (-0.95, -0.25, 0.0)
p_urn.scale = (3.2, 3.2, 3.2)
for o in c_urn.objects:
    o.parent = p_urn

p_ch = bpy.data.objects.new("Chest_Prev", None)
bpy.context.scene.collection.objects.link(p_ch)
p_ch.location = (0.45, 0.0, 0.0)
p_ch.rotation_euler = (0, 0, math.radians(-26))
for o in c_chest.objects:
    o.parent = p_ch
    if "Lid" in o.name:
        o.rotation_euler = (math.radians(-26), 0, 0)

bm = bm_box(6.0, 5.0, 0.02, center=(0, 0, -0.01))
fl = create_mesh_obj("Studio_Floor", bm, get_mat("M_FloorS3", "#1A202B", 0.05, 0.52), sc)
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

add_light("Key",  (-1.8, -2.4, 2.3), (-0.1, 0.0, 0.4), 260.0, 2.0, "#FFF2DF")
add_light("Fill", ( 2.2, -1.8, 1.4), (-0.1, 0.0, 0.4), 100.0, 2.2, "#B8DAFF")
add_light("Rim",  ( 0.0,  2.4, 1.8), (-0.1, 0.0, 0.4), 190.0, 2.0, "#DDF2FF")

cd = bpy.data.cameras.new("S3Cam")
cd.lens = 45.0
cam = bpy.data.objects.new("S3Cam", cd)
cam.location = (-0.10, -3.15, 1.25)
cam.rotation_euler = (Vector((-0.10, 0.0, 0.36)) - cam.location).to_track_quat("-Z", "Y").to_euler()
link_to_col(cam, sc)
bpy.context.scene.camera = cam

out_png = os.path.join(PREVIEW_DIR, "stage3_stations_showcase.png")
scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x = 1440
scene.render.resolution_y = 760
scene.view_settings.view_transform = "AgX"
scene.render.image_settings.file_format = "PNG"
scene.render.filepath = out_png
bpy.ops.render.render(write_still=True)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_BLEND_DIR, "Fixiki_Stage3_Stations_Showcase.blend"))
result = {"exported": ["Station_TeleportUrn.fbx", "Station_StarChest.fbx"], "preview": out_png}
