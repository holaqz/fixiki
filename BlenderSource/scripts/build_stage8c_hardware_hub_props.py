"""
Build Stage 8C Remaining PC Hardware & HubScene Props in Blender 5.3.1:
  1. Part_MachineScrew.fbx      (Sculpted hex-flange Phillips machine screw for all 8 VRScrew!)
  2. Part_CapsuleLatch.fbx      (Sculpted curved draw-latch lever Latch_LeverGrip for Latch_Top / Latch_Bottom!)
  3. Part_CapsuleLatchBase.fbx  (Bolted mounting plate with chrome LED bezel for Latch Base_Plate!)
  4. Part_GrappleAnchor.fbx     (Forged copper/steel eye-ring anchor for all 3 Grapple_Anchor_*!)
  5. Part_OverheadPulley.fbx    (Industrial steel U-yoke + grooved bronze cable sheave for Overhead_Pulley!)
  6. Part_HubShowcasePC.fbx     (Detailed Pixar desktop PC tower with tempered glass & glowing interior for HubScene!)
  7. Part_HubTrophyStand.fbx    (Stepped museum-grade brass/slate trophy plinth with 3 sockets at z=-0.26, 0, +0.26!)
  8. Part_HubStorageCrate.fbx   (Reinforced workshop parts crate for HubScene Spare_Box_Top1/2 & Workshop shelves!)
  9. Part_HubPedestal.fbx       (Beveled VR Service Center console desk with warm oak top & cyan plinth strip!)

Zero-rotation baked 180-deg Z FBX export => Unity(X, Y, Z) = Blender(+X, +Z, +Y), localRotation=(0,0,0).
"""
import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

OUT_DIR     = r"D:\fixiki-visuals\Assets\Models\Stage2Parts"
PREVIEW_DIR = r"C:\Users\fairs\.gemini\antigravity\brain\7721dc1e-2ef8-40d4-abfa-14b3a16d4bfa\scratch\previews"
os.makedirs(OUT_DIR, exist_ok=True)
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


def get_mat(name, hex_color, metallic=0.0, roughness=0.45, emission_hex=None, emission_strength=0.0, alpha=1.0):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = srgb_to_linear(hex_color)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if alpha < 0.99:
        bsdf.inputs["Alpha"].default_value = alpha
    if emission_hex and emission_strength > 0:
        bsdf.inputs["Emission Color"].default_value = srgb_to_linear(emission_hex)
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def build_palette():
    return {
        "slate_dark":    get_mat("M_Hero_SlateDark",     "#252D38", 0.22, 0.44),
        "rubber_grip":   get_mat("M_Hero_RubberGrip",    "#1A1F26", 0.00, 0.74),
        "brushed_steel": get_mat("M_Hero_BrushedSteel",  "#C8D2DC", 0.92, 0.24),
        "dark_oxide":    get_mat("M_Hero_DarkOxideMetal","#3C4450", 0.86, 0.36),
        "copper":        get_mat("M_Hero_Copper",        "#DC7A3C", 0.92, 0.26),
        "brass":         get_mat("M_Hero_Brass",         "#DFB145", 0.92, 0.28),
        "gold_24k":      get_mat("M_Hero_Gold24K",       "#FFCE38", 0.96, 0.16, "#FFB81C", 0.2),
        "orange_accent": get_mat("M_Hero_OrangeAccent",  "#F2681A", 0.05, 0.36),
        "cyan_glow":     get_mat("M_Hero_CyanGlow",      "#24DCFF", 0.00, 0.20, "#24DCFF", 2.0),
        "clear_acrylic": get_mat("M_Hero_ClearAcrylic",  "#B8E6FA", 0.04, 0.08, alpha=0.26),
        "wood_oak":      get_mat("M_Env_WorkshopWood",   "#B47744", 0.00, 0.52),
        "kraft":         get_mat("M_Hero_KraftCardboard","#BA9263", 0.00, 0.82),
    }


def make_collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def link_to_col(obj, col):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    col.objects.link(obj)


def set_smooth_with_bevel(obj, bevel_width=0.0, bevel_segs=2, flat_axis=None):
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
    if flat_axis is not None:
        idx = {"X": 0, "Y": 1, "Z": 2}[flat_axis]
        for p in obj.data.polygons:
            if abs(p.normal[idx]) > 0.95:
                p.use_smooth = False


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


def bm_cylinder(radius, depth, segments=24, axis="Z", center=(0, 0, 0), r2=None):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments,
                          radius1=radius, radius2=(r2 if r2 is not None else radius), depth=depth)
    if axis == "Y":
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "X"), verts=bm.verts)
    elif axis == "X":
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "Y"), verts=bm.verts)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    return bm


def bm_torus(R, r, segs_m=32, segs_t=14, axis="Z", center=(0, 0, 0)):
    bm = bmesh.new()
    rings = []
    for i in range(segs_m):
        a = 2.0 * math.pi * i / segs_m
        ca, sa = math.cos(a), math.sin(a)
        ring = []
        for j in range(segs_t):
            b = 2.0 * math.pi * j / segs_t
            rr = R + r * math.cos(b)
            ring.append(bm.verts.new((rr * ca, rr * sa, r * math.sin(b))))
        rings.append(ring)
    for i in range(segs_m):
        ni = (i + 1) % segs_m
        for j in range(segs_t):
            nj = (j + 1) % segs_t
            bm.faces.new((rings[i][j], rings[ni][j], rings[ni][nj], rings[i][nj]))
    if axis == "Y":
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "X"), verts=bm.verts)
    elif axis == "X":
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "Y"), verts=bm.verts)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def bm_lathe(profile_rz, segments=28, axis="Z", cap_start=True, cap_end=True):
    bm = bmesh.new()
    rings = []
    for r, z in profile_rz:
        ring = []
        for k in range(segments):
            a = 2.0 * math.pi * k / segments
            ring.append(bm.verts.new((r * math.cos(a), r * math.sin(a), z)))
        rings.append(ring)
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(segments):
            nk = (k + 1) % segments
            bm.faces.new((r0[k], r0[nk], r1[nk], r1[k]))
    if cap_start and profile_rz[0][0] > 1e-4:
        bm.faces.new(list(reversed(rings[0])))
    if cap_end and profile_rz[-1][0] > 1e-4:
        bm.faces.new(rings[-1])
    if axis == "X":
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "Y"), verts=bm.verts)
    elif axis == "Y":
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "X"), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def join_objects(objs, target_name, col, uv_scale=3.0):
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
                nf.smooth = f.smooth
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
# 1. MACHINE SCREW (VRScrew/Screw_Visual: axis = Unity +Y = Blender +Z!)
# Washer flange r=0.095, hex-domed brass/orange-accented screw head + deep Phillips '+' drive!
# ===========================================================================
def build_machine_screw(mats):
    col = make_collection("Part_MachineScrew")
    parts = []

    # Captive brushed-steel washer flange at z=0.004
    bm = bm_cylinder(0.096, 0.016, segments=28, axis="Z", center=(0, 0, 0.008))
    w = create_mesh_obj("Screw_Washer", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(w, 0.003, 1, flat_axis="Z")
    parts.append(w)

    # Hex-flange machined brass/copper industrial screw head (z in [0.014..0.056])
    bm = bm_cylinder(0.076, 0.036, segments=6, axis="Z", center=(0, 0, 0.032))
    hx = create_mesh_obj("Screw_HexHead", bm, mats["copper"], col)
    set_smooth_with_bevel(hx, 0.006, 2, flat_axis="Z")
    parts.append(hx)

    # Domed top crown ring
    bm = bm_cylinder(0.056, 0.014, segments=24, axis="Z", center=(0, 0, 0.052), r2=0.048)
    cr = create_mesh_obj("Screw_Crown", bm, mats["brass"], col)
    set_smooth_with_bevel(cr, 0.003, 1, flat_axis="Z")
    parts.append(cr)

    # Crisp dark Phillips '+' cross drive bars on top so spin rotation is 100% visible in VR!
    bm = bm_box(0.072, 0.016, 0.008, center=(0, 0, 0.058))
    s1 = create_mesh_obj("Screw_Slot1", bm, mats["rubber_grip"], col)
    set_smooth_with_bevel(s1, 0.002, 1)
    parts.append(s1)
    bm = bm_box(0.016, 0.072, 0.008, center=(0, 0, 0.058))
    s2 = create_mesh_obj("Screw_Slot2", bm, mats["rubber_grip"], col)
    set_smooth_with_bevel(s2, 0.002, 1)
    parts.append(s2)

    # Threaded steel shank underneath (visible as screw backs out during unscrewing!)
    bm = bm_cylinder(0.034, 0.14, segments=18, axis="Z", center=(0, 0, -0.070))
    sh = create_mesh_obj("Screw_Shank", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(sh, 0.003, 1, flat_axis="Z")
    parts.append(sh)
    for tz in (-0.025, -0.055, -0.085, -0.115):
        bm = bm_cylinder(0.040, 0.009, segments=18, axis="Z", center=(0, 0, tz))
        tr = create_mesh_obj(f"Screw_Thread_{tz}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(tr, 0.002, 1, flat_axis="Z")
        parts.append(tr)

    join_objects(parts, "MachineScrew_Visual", col, uv_scale=6.0)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_MachineScrew.fbx"))
    return col


# ===========================================================================
# 2. SUPPLY CAPSULE SNAP-LATCH LEVER & BASE (Giant_Supply_Container/Latch_Top & Bottom)
# Mounted on Latch_Lever_Pivot (0.06, 0, -0.055): lever extends -X [-0.14..+0.02], faces -Y!
# ===========================================================================
def build_capsule_latch(mats):
    col = make_collection("Part_CapsuleLatch")

    # Separate Latch_LeverGrip wired to VRSupplyLatch.leverRenderer (MPB orange -> green when unlatched!)
    lparts = []
    bm = bm_box(0.155, 0.032, 0.082, center=(-0.068, -0.018, 0.0))
    bar = create_mesh_obj("Latch_Arm", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(bar, 0.008, 2)
    lparts.append(bar)

    # Sculpted curved ergonomic thumb pull lip on left tip (-X = -0.145)
    bm = bm_box(0.034, 0.055, 0.095, center=(-0.142, -0.036, 0.0))
    lip = create_mesh_obj("Latch_ThumbLip", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(lip, 0.009, 2)
    lparts.append(lip)

    join_objects(lparts, "Latch_LeverGrip", col, uv_scale=5.0)

    # Brushed-steel hinge knuckle cylinder at pivot (0, 0, 0)
    bm = bm_cylinder(0.024, 0.105, segments=18, axis="Z", center=(0, -0.010, 0))
    pin = create_mesh_obj("Latch_HingePin", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(pin, 0.005, 1, flat_axis="Z")
    join_objects([pin], "Latch_HingeHardware", col, uv_scale=5.0)

    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_CapsuleLatch.fbx"))
    return col


def build_capsule_latch_base(mats):
    col = make_collection("Part_CapsuleLatchBase")
    parts = []

    # Chamfered dark-slate mounting housing at (0, -0.025, -0.02) matching Base_Plate (0.18 x 0.22 x 0.04)
    bm = bm_box(0.185, 0.044, 0.225, center=(0, -0.025, -0.02))
    pl = create_mesh_obj("LatchBase_Plate", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(pl, 0.009, 2)
    parts.append(pl)

    # 4 corner steel rivets
    for sx in (-0.070, 0.070):
        for sz in (-0.108, 0.068):
            bm = bm_cylinder(0.010, 0.012, segments=12, axis="Y", center=(sx, -0.048, sz))
            rv = create_mesh_obj(f"LatchBase_Bolt_{sx}_{sz}", bm, mats["brushed_steel"], col)
            set_smooth_with_bevel(rv, 0.002, 1, flat_axis="Y")
            parts.append(rv)

    # Chrome LED bezel ring around Latch_LED at (0, -0.055, -0.10)
    bm = bm_torus(0.032, 0.007, segs_m=20, segs_t=10, axis="Y", center=(0, -0.052, -0.10))
    bez = create_mesh_obj("LatchBase_LedBezel", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(bez, 0.0)
    parts.append(bez)

    join_objects(parts, "CapsuleLatchBase_Visual", col, uv_scale=5.0)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_CapsuleLatchBase.fbx"))
    return col


# ===========================================================================
# 3. GRAPPLE HOOK EYE-RING ANCHOR (Grapple_Anchor_CPU_Cooler_Top / GPU_Balcony / Upper_LBoard)
# Ring dia ~0.82m centered at (0, 0, 0) facing +/-Y (Unity +/-Z) so it stands upright as a climb ring!
# ===========================================================================
def build_grapple_anchor(mats):
    col = make_collection("Part_GrappleAnchor")
    parts = []

    # Forged copper grappling eye-ring (R=0.35m, r=0.062m)
    bm = bm_torus(0.35, 0.062, segs_m=36, segs_t=16, axis="Y", center=(0, 0, 0))
    ring = create_mesh_obj("Grapple_EyeRing", bm, mats["copper"], col)
    set_smooth_with_bevel(ring, 0.0)
    parts.append(ring)

    # Heavy bolted dark-oxide clevis mounting clamp at bottom of ring (z=-0.38)
    bm = bm_box(0.24, 0.22, 0.16, center=(0, 0, -0.39))
    cl = create_mesh_obj("Grapple_Clevis", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(cl, 0.018, 2)
    parts.append(cl)

    bm = bm_cylinder(0.036, 0.26, segments=16, axis="Y", center=(0, 0, -0.37))
    ax = create_mesh_obj("Grapple_BoltPin", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(ax, 0.008, 1, flat_axis="Y")
    parts.append(ax)

    join_objects(parts, "GrappleAnchor_Body", col, uv_scale=2.0)

    # Separate glowing cyan inner target halo ring so VRGrappleAnchor.ringRenderer shifts Cyan -> Green -> Gold!
    bm = bm_torus(0.285, 0.022, segs_m=32, segs_t=10, axis="Y", center=(0, 0, 0))
    halo = create_mesh_obj("Grapple_CyanHalo", bm, mats["cyan_glow"], col)
    set_smooth_with_bevel(halo, 0.0)
    join_objects([halo], "GrappleAnchor_GlowHalo", col, uv_scale=2.0)

    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_GrappleAnchor.fbx"))
    return col


# ===========================================================================
# 4. OVERHEAD PULLEY BLOCK (VR_RAM_Winch_Station/Overhead_Pulley)
# Matches Pulley_Wheel at (0,0,0) axis X, Pulley_Housing at (0, 0, 0.25)!
# ===========================================================================
def build_overhead_pulley(mats):
    col = make_collection("Part_OverheadPulley")
    parts = []

    # Grooved machined bronze cable sheave wheel centered at (0, 0, 0), axis = X!
    prof = [
        (0.055, -0.068),
        (0.190, -0.068),
        (0.190, -0.042),
        (0.140, -0.015),
        (0.140,  0.015),
        (0.190,  0.042),
        (0.190,  0.068),
        (0.055,  0.068),
    ]
    bm = bm_lathe(prof, segments=32, axis="X", cap_start=True, cap_end=True)
    wheel = create_mesh_obj("Pulley_SheaveWheel", bm, mats["brass"], col)
    set_smooth_with_bevel(wheel, 0.0, flat_axis="X")
    parts.append(wheel)

    # Brushed-steel axle bolt through center of wheel
    bm = bm_cylinder(0.044, 0.26, segments=18, axis="X", center=(0, 0, 0))
    axle = create_mesh_obj("Pulley_Axle", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(axle, 0.008, 2, flat_axis="X")
    parts.append(axle)

    # Heavy dark-slate U-shaped cheek plates & top clevis hood (z in [-0.08..+0.42])
    for sx in (-0.098, 0.098):
        bm = bm_box(0.042, 0.34, 0.44, center=(sx, 0, 0.14))
        ch = create_mesh_obj(f"Pulley_Cheek_{sx}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(ch, 0.012, 2)
        parts.append(ch)

    bm = bm_box(0.24, 0.36, 0.12, center=(0, 0, 0.36))
    top = create_mesh_obj("Pulley_TopCrown", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(top, 0.016, 2)
    parts.append(top)

    join_objects(parts, "OverheadPulley_Visual", col, uv_scale=2.5)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_OverheadPulley.fbx"))
    return col


# ===========================================================================
# 5. HUB SCENE DETAILED SHOWCASE PC TOWER (Showcase_PC & Spare_Tower_1/2: 0.48 x 0.26 x 0.54m!)
# Glass window faces -X (into Hub room toward player!)
# ===========================================================================
def build_hub_showcase_pc(mats):
    col = make_collection("Part_HubShowcasePC")
    parts = []

    # Main chamfered dark-oxide PC tower chassis (sx=0.46, sy=0.25, sz=0.52m, centered at 0)
    # Hollow left window side (-X = -0.23) framed by top/bottom/front/rear bezels!
    bm = bm_box(0.46, 0.25, 0.045, center=(0, 0, -0.235))
    bot = create_mesh_obj("PC_Bottom", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(bot, 0.008, 2)
    parts.append(bot)
    bm = bm_box(0.46, 0.25, 0.042, center=(0, 0, 0.240))
    top = create_mesh_obj("PC_Top", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(top, 0.008, 2)
    parts.append(top)
    # Right solid back panel (+X) & rear (+Y) & front (-Y) panels
    bm = bm_box(0.035, 0.25, 0.48, center=(0.212, 0, 0.0))
    back = create_mesh_obj("PC_RightWall", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(back, 0.006, 1)
    parts.append(back)
    bm = bm_box(0.45, 0.04, 0.48, center=(0, 0.105, 0.0))
    rear = create_mesh_obj("PC_RearWall", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(rear, 0.006, 1)
    parts.append(rear)
    bm = bm_box(0.45, 0.042, 0.48, center=(0, -0.105, 0.0))
    front = create_mesh_obj("PC_FrontBezel", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(front, 0.010, 2)
    parts.append(front)

    # 4 rubber case feet
    for sx in (-0.18, 0.18):
        for sy in (-0.08, 0.08):
            bm = bm_cylinder(0.022, 0.024, segments=14, axis="Z", center=(sx, sy, -0.262))
            ft = create_mesh_obj(f"PC_Foot_{sx}_{sy}", bm, mats["rubber_grip"], col)
            set_smooth_with_bevel(ft, 0.004, 1, flat_axis="Z")
            parts.append(ft)

    # Glowing cyan front power LED bar + 3 front brushed-steel airflow louvers
    bm = bm_box(0.28, 0.016, 0.016, center=(-0.02, -0.128, 0.195))
    parts.append(create_mesh_obj("PC_CyanAccent", bm, mats["cyan_glow"], col))
    for lz in (-0.10, 0.0, 0.10):
        bm = bm_box(0.32, 0.012, 0.028, center=(0.0, -0.126, lz))
        lv = create_mesh_obj(f"PC_Louver_{lz}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(lv, 0.003, 1)
        parts.append(lv)

    # Miniature interior GPU & glowing cyan CPU cooler visible through tempered glass!
    bm = bm_box(0.24, 0.14, 0.045, center=(0.02, -0.01, -0.05))
    mgpu = create_mesh_obj("PC_MiniGPU", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(mgpu, 0.005, 1)
    parts.append(mgpu)
    bm = bm_box(0.22, 0.015, 0.012, center=(0.02, -0.082, -0.045))
    parts.append(create_mesh_obj("PC_MiniGpuLed", bm, mats["orange_accent"], col))
    bm = bm_cylinder(0.052, 0.055, segments=18, axis="X", center=(0.12, 0.02, 0.10))
    mcpu = create_mesh_obj("PC_MiniCPU", bm, mats["copper"], col)
    set_smooth_with_bevel(mcpu, 0.006, 1, flat_axis="X")
    parts.append(mcpu)

    # Tempered clear acrylic side panel on -X face
    bm = bm_box(0.012, 0.21, 0.43, center=(-0.224, 0, 0.0))
    gl = create_mesh_obj("PC_GlassSide", bm, mats["clear_acrylic"], col)
    set_smooth_with_bevel(gl, 0.002, 1)
    parts.append(gl)

    join_objects(parts, "HubShowcasePC_Visual", col, uv_scale=2.5)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_HubShowcasePC.fbx"))
    return col


# ===========================================================================
# 6. HUB MUSEUM TROPHY STAND (Trophy_Transistor_Stand/Stand_Base: 0.32 x 0.92 x 0.06m!)
# 3 recessed golden circular trophy sockets at Blender y = -0.26, 0.0, +0.26!
# ===========================================================================
def build_hub_trophy_stand(mats):
    col = make_collection("Part_HubTrophyStand")
    parts = []

    # Stepped chamfered dark-slate award plinth (0.34 x 0.94 x 0.048m)
    bm = bm_box(0.34, 0.94, 0.036, center=(0, 0, -0.012))
    b1 = create_mesh_obj("Stand_Step1", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(b1, 0.008, 2)
    parts.append(b1)

    bm = bm_box(0.28, 0.88, 0.026, center=(0, 0, 0.018))
    b2 = create_mesh_obj("Stand_Step2", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(b2, 0.006, 2)
    parts.append(b2)

    # Front brushed-brass nameplate trim & glowing cyan accent strip facing -X (into Hub room!)
    bm = bm_box(0.014, 0.82, 0.012, center=(-0.172, 0, -0.012))
    parts.append(create_mesh_obj("Stand_CyanStrip", bm, mats["cyan_glow"], col))

    # 3 golden circular transistor trophy sockets at y = -0.26, 0.0, +0.26 (z = +0.032)
    for ty in (-0.26, 0.0, 0.26):
        bm = bm_cylinder(0.068, 0.010, segments=28, axis="Z", center=(0, ty, 0.032))
        sk = create_mesh_obj(f"Stand_Socket_{ty}", bm, mats["brass"], col)
        set_smooth_with_bevel(sk, 0.003, 1, flat_axis="Z")
        parts.append(sk)
        bm = bm_cylinder(0.052, 0.006, segments=24, axis="Z", center=(0, ty, 0.036))
        ins = create_mesh_obj(f"Stand_Insert_{ty}", bm, mats["rubber_grip"], col)
        set_smooth_with_bevel(ins, 0.002, 1, flat_axis="Z")
        parts.append(ins)

    join_objects(parts, "HubTrophyStand_Visual", col, uv_scale=3.0)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_HubTrophyStand.fbx"))
    return col


# ===========================================================================
# 7. WORKSHOP / HUB REINFORCED PARTS CRATE (unit 1x1x1m -> scales cleanly to Spare_Box_Top1/2!)
# ===========================================================================
def build_hub_storage_crate(mats):
    col = make_collection("Part_HubStorageCrate")
    parts = []

    # Main chamfered reinforced crate box (0.96 x 0.96 x 0.96m)
    bm = bm_box(0.94, 0.94, 0.92, center=(0, 0, 0))
    body = create_mesh_obj("Crate_Body", bm, mats["kraft"], col)
    set_smooth_with_bevel(body, 0.03, 2)
    parts.append(body)

    # Reinforced dark-slate corner armor rails + lid rim
    bm = bm_box(1.00, 1.00, 0.14, center=(0, 0, 0.43))
    lid = create_mesh_obj("Crate_Lid", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(lid, 0.025, 2)
    parts.append(lid)
    bm = bm_box(0.98, 0.98, 0.10, center=(0, 0, -0.45))
    bot = create_mesh_obj("Crate_Foot", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(bot, 0.02, 2)
    parts.append(bot)

    # Orange front/side inventory label placard + brass clasp
    for sx in (-0.48, 0.48):
        bm = bm_box(0.025, 0.36, 0.18, center=(sx, 0, 0.08))
        lb = create_mesh_obj(f"Crate_Label_{sx}", bm, mats["orange_accent"], col)
        set_smooth_with_bevel(lb, 0.008, 1)
        parts.append(lb)

    join_objects(parts, "HubStorageCrate_Visual", col, uv_scale=1.5)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_HubStorageCrate.fbx"))
    return col


# ===========================================================================
# 8. HUB VR CONSOLE PEDESTAL (VR_Hub_Pedestal: Base 2.8x0.62, Desk y=0.72 2.6x0.44!)
# ===========================================================================
def build_hub_pedestal(mats):
    col = make_collection("Part_HubPedestal")
    parts = []

    # Sculpted dark-steel stepped base platform (z in [0.0..0.10])
    bm = bm_box(2.82, 0.64, 0.095, center=(0, 0, 0.048))
    base = create_mesh_obj("Ped_BasePlinth", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(base, 0.018, 2, flat_axis="Z")
    parts.append(base)

    # Glowing cyan front trim strip (y=-0.315, z=0.102)
    bm = bm_box(2.48, 0.024, 0.022, center=(0, -0.312, 0.102))
    parts.append(create_mesh_obj("Ped_CyanTrim", bm, mats["cyan_glow"], col))

    # Twin angled industrial brushed-steel pedestal columns + copper collars at x=+-0.95
    for sx in (-0.95, 0.95):
        bm = bm_box(0.14, 0.16, 0.61, center=(sx, 0.08, 0.39))
        leg = create_mesh_obj(f"Ped_Leg_{sx}", bm, mats["dark_oxide"], col)
        set_smooth_with_bevel(leg, 0.018, 2)
        parts.append(leg)
        for cz in (0.12, 0.66):
            bm = bm_box(0.18, 0.20, 0.036, center=(sx, 0.08, cz))
            fl = create_mesh_obj(f"Ped_Collar_{sx}_{cz}", bm, mats["brushed_steel"], col)
            set_smooth_with_bevel(fl, 0.008, 1)
            parts.append(fl)

    # Warm oak chamfered console desktop (z=0.72, 2.62 x 0.46 x 0.065m) + front brushed edge rail
    bm = bm_box(2.62, 0.46, 0.062, center=(0, 0.06, 0.72))
    desk = create_mesh_obj("Ped_OakDesk", bm, mats["wood_oak"], col)
    set_smooth_with_bevel(desk, 0.014, 2, flat_axis="Z")
    parts.append(desk)

    bm = bm_box(2.58, 0.022, 0.022, center=(0, -0.172, 0.72))
    rail = create_mesh_obj("Ped_FrontEdge", bm, mats["copper"], col)
    set_smooth_with_bevel(rail, 0.005, 1)
    parts.append(rail)

    join_objects(parts, "HubPedestal_Visual", col, uv_scale=1.2)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_HubPedestal.fbx"))
    return col


clear_scene()
mats = build_palette()
c_scr  = build_machine_screw(mats)
c_lat  = build_capsule_latch(mats)
c_lbas = build_capsule_latch_base(mats)
c_grp  = build_grapple_anchor(mats)
c_pul  = build_overhead_pulley(mats)
c_hpc  = build_hub_showcase_pc(mats)
c_hst  = build_hub_trophy_stand(mats)
c_hcr  = build_hub_storage_crate(mats)
c_hpd  = build_hub_pedestal(mats)

sc = make_collection("Studio8C")
for col_i, loc, rot, scale in [
    (c_scr,  (-1.35, -0.45, 0.14), (math.radians(-35), 0, 0), 2.2),
    (c_lat,  (-0.75, -0.45, 0.25), (0, 0, 0), 1.6),
    (c_lbas, (-0.75, -0.40, 0.25), (0, 0, 0), 1.6),
    (c_grp,  (-0.10, -0.35, 0.45), (0, 0, math.radians(-18)), 0.75),
    (c_pul,  ( 0.55, -0.35, 0.22), (0, 0, math.radians(-25)), 1.0),
    (c_hpc,  ( 1.25, -0.20, 0.28), (0, 0, math.radians(-65)), 1.0),
    (c_hst,  ( 0.05,  0.35, 0.05), (0, 0, math.radians(90)), 1.0),
    (c_hcr,  (-1.10,  0.40, 0.24), (0, 0, math.radians(15)), 0.48),
    (c_hpd,  ( 0.00,  1.25, 0.00), (0, 0, 0), 0.72),
]:
    p = bpy.data.objects.new(col_i.name + "_Prev", None)
    bpy.context.scene.collection.objects.link(p)
    p.location = loc
    p.rotation_euler = rot
    p.scale = (scale, scale, scale)
    for o in col_i.objects:
        o.parent = p

bm = bm_box(6.0, 5.0, 0.04, center=(0, 0, -0.02))
fl = create_mesh_obj("Floor8C", bm, get_mat("M_Floor8C", "#1A222E", 0.05, 0.50), sc)
join_objects([fl], "Floor8C", sc, uv_scale=1.0)

world = bpy.context.scene.world or bpy.data.worlds.new("W8C")
bpy.context.scene.world = world
world.use_nodes = True
if world.node_tree.nodes.get("Background"):
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.05, 0.07, 0.11, 1.0)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.95

def add_light(name, loc, target, energy, size, hex_c):
    ld = bpy.data.lights.new(name, type="AREA")
    ld.energy = energy
    ld.size = size
    ld.color = srgb_to_linear(hex_c)[:3]
    lo = bpy.data.objects.new(name, ld)
    lo.location = loc
    lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    link_to_col(lo, sc)

add_light("Key",  (-2.5, -3.5, 3.0), (0.0, 0.2, 0.35), 260.0, 2.2, "#FFF2DF")
add_light("Fill", ( 3.0, -3.0, 2.0), (0.0, 0.2, 0.35), 140.0, 2.5, "#B8DAFF")
add_light("Rim",  ( 0.0,  3.2, 2.8), (0.0, 0.2, 0.35), 200.0, 2.4, "#DDF2FF")

cd = bpy.data.cameras.new("Cam8C")
cd.lens = 45.0
cam = bpy.data.objects.new("Cam8C", cd)
cam.location = (0.0, -3.8, 1.45)
cam.rotation_euler = (Vector((0.0, 0.15, 0.30)) - cam.location).to_track_quat("-Z", "Y").to_euler()
link_to_col(cam, sc)
bpy.context.scene.camera = cam

out_png = os.path.join(PREVIEW_DIR, "stage8c_hardware_hub_props.png")
scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x = 1440
scene.render.resolution_y = 720
scene.view_settings.view_transform = "AgX"
scene.render.image_settings.file_format = "PNG"
scene.render.filepath = out_png
bpy.ops.render.render(write_still=True)

result = {
    "exported": [
        "Part_MachineScrew.fbx", "Part_CapsuleLatch.fbx", "Part_CapsuleLatchBase.fbx",
        "Part_GrappleAnchor.fbx", "Part_OverheadPulley.fbx",
        "Part_HubShowcasePC.fbx", "Part_HubTrophyStand.fbx",
        "Part_HubStorageCrate.fbx", "Part_HubPedestal.fbx",
    ],
    "preview": out_png,
}
