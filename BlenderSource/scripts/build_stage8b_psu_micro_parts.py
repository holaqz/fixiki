"""
Build Stage 8B PSU Stabilizer Puzzle Micro-Models in Blender 5.3.1:
  1. Part_PsuResistor.fbx      (Axial ceramic resistor with copper end caps, gold bands + separate PsuPart_ColorBody!)
  2. Part_PsuCapacitor.fbx     (Screw-in electrolytic cap with knurled ribs, threaded brass base + separate PsuPart_ColorBody!)
  3. Part_PsuResistorSlot.fbx  (Dual spring-copper jaw cradle on bolted ceramic base for Slot_Res_Main / Slot_Res_A!)
  4. Part_PsuCapacitorSlot.fbx (Machined brass threaded screw-in cup socket for Slot_Cap_1 / Slot_Cap_B!)
  5. Part_PsuTestButton.fbx    (Shrouded octagonal industrial push-button housing for East_Test_Button!)
  6. Part_PsuElectroLock.fbx   (Armored solenoid lock housing with copper coil window for PSU_Shield_ElectroLock!)
  7. Part_PsuZipDock.fbx       (Chamfered landing pad + glowing cyan perimeter frame for PSU_Zip_Dock!)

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


def get_mat(name, hex_color, metallic=0.0, roughness=0.45, emission_hex=None, emission_strength=0.0):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = srgb_to_linear(hex_color)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if emission_hex and emission_strength > 0:
        bsdf.inputs["Emission Color"].default_value = srgb_to_linear(emission_hex)
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def build_palette():
    return {
        "ceramic_white": get_mat("M_Hero_CeramicWhite",  "#E9EFF5", 0.04, 0.34),
        "slate_dark":    get_mat("M_Hero_SlateDark",     "#252D38", 0.22, 0.44),
        "rubber_grip":   get_mat("M_Hero_RubberGrip",    "#1A1F26", 0.00, 0.74),
        "brushed_steel": get_mat("M_Hero_BrushedSteel",  "#C8D2DC", 0.92, 0.24),
        "dark_oxide":    get_mat("M_Hero_DarkOxideMetal","#3C4450", 0.86, 0.36),
        "copper":        get_mat("M_Hero_Copper",        "#DC7A3C", 0.92, 0.26),
        "brass":         get_mat("M_Hero_Brass",         "#DFB145", 0.92, 0.28),
        "gold_24k":      get_mat("M_Hero_Gold24K",       "#FFCE38", 0.96, 0.16, "#FFB81C", 0.2),
        "orange_accent": get_mat("M_Hero_OrangeAccent",  "#F2681A", 0.05, 0.36),
        "yellow_accent": get_mat("M_Hero_YellowAccent",  "#F5C024", 0.08, 0.36),
        "cyan_glow":     get_mat("M_Hero_CyanGlow",      "#24DCFF", 0.00, 0.20, "#24DCFF", 2.0),
        "green_led":     get_mat("M_Hero_GreenLED",      "#2CE870", 0.05, 0.22, "#2CE870", 1.4),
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


def bm_hollow_ring(r_in, r_out, z0, z1, segs=28):
    bm = bmesh.new()
    ib, it, ob, ot = [], [], [], []
    for k in range(segs):
        a = 2.0 * math.pi * k / segs
        ca, sa = math.cos(a), math.sin(a)
        ib.append(bm.verts.new((r_in * ca, r_in * sa, z0)))
        it.append(bm.verts.new((r_in * ca, r_in * sa, z1)))
        ob.append(bm.verts.new((r_out * ca, r_out * sa, z0)))
        ot.append(bm.verts.new((r_out * ca, r_out * sa, z1)))
    for k in range(segs):
        nk = (k + 1) % segs
        bm.faces.new((ob[k], ob[nk], ot[nk], ot[k]))
        bm.faces.new((ib[nk], ib[k], it[k], it[nk]))
        bm.faces.new((it[k], ot[k], ot[nk], it[nk]))
        bm.faces.new((ob[k], ib[k], ib[nk], ob[nk]))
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
# 1. PSU AXIAL CERAMIC RESISTOR (PSU_Part_R0..R2: x in [-0.16..+0.16], dia ~0.10m)
# Separate child PsuPart_ColorBody wired to VRPsuComponentPart.bodyRenderer (MPB Green/Yellow/Red!)
# ===========================================================================
def build_psu_resistor(mats):
    col = make_collection("Part_PsuResistor")

    # Sculpted peanut/dog-bone axial ceramic resistor body (axis = X!)
    prof = [
        (0.036, -0.112),
        (0.052, -0.102),
        (0.054, -0.068),
        (0.044, -0.050),
        (0.044,  0.050),
        (0.054,  0.068),
        (0.052,  0.102),
        (0.036,  0.112),
    ]
    bm = bm_lathe(prof, segments=28, axis="X", cap_start=True, cap_end=True)
    body = create_mesh_obj("Res_ColorBodyRaw", bm, mats["ceramic_white"], col)
    set_smooth_with_bevel(body, 0.0, flat_axis="X")
    join_objects([body], "PsuPart_ColorBody", col, uv_scale=6.0)

    # Metallic Hardware: gold precision stripe rings + copper end ferrules + tinned steel contact caps at x=+-0.14!
    hw = []
    for bx in (-0.032, 0.0, 0.032):
        bm = bm_cylinder(0.0462, 0.014, segments=28, axis="X", center=(bx, 0, 0))
        b = create_mesh_obj(f"Res_Stripe_{bx}", bm, mats["gold_24k"] if bx > 0 else mats["slate_dark"], col)
        set_smooth_with_bevel(b, 0.002, 1, flat_axis="X")
        hw.append(b)

    for sx in (-1.0, 1.0):
        # Copper end cap ferrule
        bm = bm_cylinder(0.055, 0.030, segments=28, axis="X", center=(sx * 0.118, 0, 0))
        fer = create_mesh_obj(f"Res_Ferrule_{sx}", bm, mats["copper"], col)
        set_smooth_with_bevel(fer, 0.006, 2, flat_axis="X")
        hw.append(fer)
        # Machined probe contact collar + terminal stud at x=+-0.145
        bm = bm_cylinder(0.042, 0.036, segments=24, axis="X", center=(sx * 0.146, 0, 0))
        cap = create_mesh_obj(f"Res_Contact_{sx}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(cap, 0.008, 2, flat_axis="X")
        hw.append(cap)

    join_objects(hw, "PsuResistor_Hardware", col, uv_scale=6.0)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_PsuResistor.fbx"))
    return col


# ===========================================================================
# 2. PSU SCREW-IN ELECTROLYTIC CAPACITOR (PSU_Part_C0..C2: z in [-0.13..+0.14], dia ~0.15m)
# Separate child PsuPart_ColorBody wired to VRPsuComponentPart.bodyRenderer (MPB Cyan/Blue/Violet!)
# ===========================================================================
def build_psu_capacitor(mats):
    col = make_collection("Part_PsuCapacitor")

    # Separate colored jacket sleeve with subtle chamfered top/bottom shoulders (z in [-0.085..+0.115])
    prof = [
        (0.068, -0.088),
        (0.077, -0.076),
        (0.077,  0.104),
        (0.070,  0.116),
    ]
    bm = bm_lathe(prof, segments=28, axis="Z", cap_start=True, cap_end=True)
    body = create_mesh_obj("Cap_ColorBodyRaw", bm, mats["ceramic_white"], col)
    set_smooth_with_bevel(body, 0.0, flat_axis="Z")
    join_objects([body], "PsuPart_ColorBody", col, uv_scale=5.0)

    # Hardware: threaded brass screw-in base + 10 tactile grip ribs + scored steel top vent + twin copper probe studs!
    hw = []
    # Machined threaded brass base stem (z in [-0.132..-0.085])
    bm = bm_cylinder(0.056, 0.048, segments=24, axis="Z", center=(0, 0, -0.108))
    stem = create_mesh_obj("Cap_BrassStem", bm, mats["brass"], col)
    set_smooth_with_bevel(stem, 0.005, 1, flat_axis="Z")
    hw.append(stem)
    for tz in (-0.122, -0.108, -0.094):
        bm = bm_cylinder(0.064, 0.007, segments=24, axis="Z", center=(0, 0, tz))
        tr = create_mesh_obj(f"Cap_Thread_{tz}", bm, mats["gold_24k"], col)
        set_smooth_with_bevel(tr, 0.002, 1, flat_axis="Z")
        hw.append(tr)

    # Dark polarity grip stripe & metallic collar ring
    bm = bm_cylinder(0.079, 0.012, segments=28, axis="Z", center=(0, 0, -0.078))
    colr = create_mesh_obj("Cap_BotCollar", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(colr, 0.003, 1, flat_axis="Z")
    hw.append(colr)

    for k in range(8):
        a = k * (math.pi * 2.0 / 8.0)
        bm = bm_cylinder(0.006, 0.165, segments=8, axis="Z", center=(0.077 * math.cos(a), 0.077 * math.sin(a), 0.014))
        rib = create_mesh_obj(f"Cap_Rib_{k}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(rib, 0.0)
        hw.append(rib)

    # Brushed steel top safety cap disc + K-vent cross groove
    bm = bm_cylinder(0.068, 0.016, segments=28, axis="Z", center=(0, 0, 0.122))
    top = create_mesh_obj("Cap_TopVent", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(top, 0.004, 2, flat_axis="Z")
    hw.append(top)

    # Twin copper probe contact studs at x=+-0.045, z=+0.142 (matching Contact_A / Contact_B!)
    for sx in (-0.045, 0.045):
        bm = bm_cylinder(0.020, 0.024, segments=18, axis="Z", center=(sx, 0, 0.138))
        pin = create_mesh_obj(f"Cap_Contact_{sx}", bm, mats["copper"], col)
        set_smooth_with_bevel(pin, 0.005, 2, flat_axis="Z")
        hw.append(pin)

    join_objects(hw, "PsuCapacitor_Hardware", col, uv_scale=5.0)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_PsuCapacitor.fbx"))
    return col


# ===========================================================================
# 3. PSU RESISTOR CLIP SLOT (Slot_Res_Main / Slot_Res_A)
# ===========================================================================
def build_psu_resistor_slot(mats):
    col = make_collection("Part_PsuResistorSlot")
    parts = []

    # Insulated ceramic dark-slate socket cradle base (0.37 x 0.17 x 0.032m at z=-0.04)
    bm = bm_box(0.37, 0.17, 0.032, center=(0, 0, -0.04))
    base = create_mesh_obj("ResSlot_Base", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(base, 0.006, 2)
    parts.append(base)

    # 4 corner brass bolts
    for sx in (-0.16, 0.16):
        for sy in (-0.065, 0.065):
            bm = bm_cylinder(0.012, 0.014, segments=12, axis="Z", center=(sx, sy, -0.020))
            b = create_mesh_obj(f"ResSlot_Bolt_{sx}_{sy}", bm, mats["brass"], col)
            set_smooth_with_bevel(b, 0.002, 1, flat_axis="Z")
            parts.append(b)

    # Dual spring-copper U-clamp contact cradles at x=+-0.14, z in [-0.025..+0.075]
    for sx in (-0.14, 0.14):
        bm = bm_box(0.056, 0.135, 0.022, center=(sx, 0, -0.018))
        foot = create_mesh_obj(f"ResSlot_Foot_{sx}", bm, mats["copper"], col)
        set_smooth_with_bevel(foot, 0.004, 1)
        parts.append(foot)
        for sy in (-0.055, 0.055):
            bm = bm_box(0.048, 0.020, 0.102, center=(sx, sy, 0.035))
            jaw = create_mesh_obj(f"ResSlot_Jaw_{sx}_{sy}", bm, mats["copper"], col)
            set_smooth_with_bevel(jaw, 0.005, 2)
            parts.append(jaw)

    join_objects(parts, "PsuResistorSlot_Visual", col, uv_scale=4.0)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_PsuResistorSlot.fbx"))
    return col


# ===========================================================================
# 4. PSU CAPACITOR SCREW-IN SOCKET (Slot_Cap_1 / Slot_Cap_B)
# ===========================================================================
def build_psu_capacitor_slot(mats):
    col = make_collection("Part_PsuCapacitorSlot")
    parts = []

    # Heavy octagonal bolted base flange + hollow machined brass threaded collar!
    bm = bm_cylinder(0.135, 0.026, segments=8, axis="Z", center=(0, 0, -0.015))
    fl = create_mesh_obj("CapSlot_Flange", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(fl, 0.005, 2, flat_axis="Z")
    parts.append(fl)

    bm = bm_hollow_ring(0.082, 0.118, -0.005, 0.052, segs=28)
    collar = create_mesh_obj("CapSlot_BrassCollar", bm, mats["brass"], col)
    set_smooth_with_bevel(collar, 0.004, 1, flat_axis="Z")
    parts.append(collar)

    # Inner recessed dark-oxide socket well floor + copper center contact pad
    bm = bm_cylinder(0.084, 0.020, segments=24, axis="Z", center=(0, 0, -0.002))
    well = create_mesh_obj("CapSlot_Well", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(well, 0.003, 1, flat_axis="Z")
    parts.append(well)

    bm = bm_cylinder(0.048, 0.012, segments=20, axis="Z", center=(0, 0, 0.010))
    pad = create_mesh_obj("CapSlot_CenterPad", bm, mats["copper"], col)
    set_smooth_with_bevel(pad, 0.003, 1, flat_axis="Z")
    parts.append(pad)

    join_objects(parts, "PsuCapacitorSlot_Visual", col, uv_scale=4.0)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_PsuCapacitorSlot.fbx"))
    return col


# ===========================================================================
# 5. PSU INDUSTRIAL SHROUDED TEST BUTTON (East_Test_Button: Base r=0.15, Cap r=0.10)
# Leaves Play_Icon at z=+0.076 clearly visible above green cap (z=+0.066)!
# ===========================================================================
def build_psu_test_button(mats):
    col = make_collection("Part_PsuTestButton")
    parts = []

    # Heavy octagonal cast dark-oxide base flange (z in [-0.040..0.005])
    bm = bm_cylinder(0.165, 0.044, segments=8, axis="Z", center=(0, 0, -0.018))
    base = create_mesh_obj("Btn_BaseFlange", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(base, 0.008, 2, flat_axis="Z")
    parts.append(base)

    # Protective safety shroud ring collar (z in [0.002..0.068], hollow r_in=0.112, r_out=0.148)
    bm = bm_hollow_ring(0.112, 0.148, 0.002, 0.068, segs=16)
    shroud = create_mesh_obj("Btn_ShroudCollar", bm, mats["yellow_accent"], col)
    set_smooth_with_bevel(shroud, 0.006, 2, flat_axis="Z")
    parts.append(shroud)

    # 4 brushed-steel flange bolts
    for k in range(4):
        a = math.radians(45 + k * 90)
        bm = bm_cylinder(0.014, 0.016, segments=12, axis="Z", center=(0.142 * math.cos(a), 0.142 * math.sin(a), 0.008))
        bt = create_mesh_obj(f"Btn_Bolt_{k}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(bt, 0.003, 1, flat_axis="Z")
        parts.append(bt)

    # Glowing rounded emerald-green push-button plunger cap (top at z=+0.068 so Play_Icon at +0.076 floats cleanly!)
    bm = bm_cylinder(0.102, 0.064, segments=28, axis="Z", center=(0, 0, 0.034))
    cap = create_mesh_obj("Btn_GreenCap", bm, mats["green_led"], col)
    set_smooth_with_bevel(cap, 0.012, 2, flat_axis="Z")
    parts.append(cap)

    join_objects(parts, "PsuTestButton_Visual", col, uv_scale=4.0)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_PsuTestButton.fbx"))
    return col


# ===========================================================================
# 6. PSU SHIELD ELECTRO-LOCK SOLENOID HOUSING (PSU_Shield_ElectroLock)
# Matches Lock_Body (0.28 W x 0.56 H x 0.24 D); leaves Lock_Bolt & Lock_LED moving/glowing cleanly!
# ===========================================================================
def build_psu_electrolock(mats):
    col = make_collection("Part_PsuElectroLock")
    parts = []

    # Main chamfered armored dark-slate solenoid body (0.28 x 0.24 x 0.56m)
    bm = bm_box(0.28, 0.23, 0.56, center=(0, 0, 0))
    body = create_mesh_obj("ELock_Housing", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(body, 0.022, 2)
    parts.append(body)

    # Top & bottom brushed-steel mounting brackets + brass bolts
    for sz in (-0.26, 0.26):
        bm = bm_box(0.34, 0.18, 0.045, center=(0, -0.02, sz))
        br = create_mesh_obj(f"ELock_Bracket_{sz}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(br, 0.008, 2)
        parts.append(br)

    # Visible copper electromagnet coil drum recessed into lower front face (+Y = Unity +Z front!)
    bm = bm_cylinder(0.088, 0.18, segments=24, axis="Z", center=(0, 0.065, -0.10))
    coil = create_mesh_obj("ELock_CopperCoil", bm, mats["copper"], col)
    set_smooth_with_bevel(coil, 0.008, 1, flat_axis="Z")
    parts.append(coil)
    for cz in (-0.16, -0.10, -0.04):
        bm = bm_cylinder(0.094, 0.014, segments=24, axis="Z", center=(0, 0.068, cz))
        cr = create_mesh_obj(f"ELock_CoilBand_{cz}", bm, mats["yellow_accent"], col)
        set_smooth_with_bevel(cr, 0.003, 1, flat_axis="Z")
        parts.append(cr)

    # Machined chrome bezel ring framing Lock_LED at (0, +0.125, +0.14)
    bm = bm_hollow_ring(0.052, 0.072, -0.018, 0.018, segs=24)
    bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "X"), verts=bm.verts)
    bmesh.ops.translate(bm, vec=(0, 0.120, 0.14), verts=bm.verts)
    bez = create_mesh_obj("ELock_LedBezel", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(bez, 0.004, 1)
    parts.append(bez)

    # Bolt guide collar on left (-X) side around Lock_Bolt
    bm = bm_box(0.04, 0.15, 0.18, center=(-0.145, -0.02, 0))
    guide = create_mesh_obj("ELock_BoltGuide", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(guide, 0.008, 2)
    parts.append(guide)

    join_objects(parts, "PsuElectroLock_Body", col, uv_scale=3.0)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_PsuElectroLock.fbx"))
    return col


# ===========================================================================
# 7. PSU ZIP PACK DOCKING CRADLE (PSU_Zip_Dock: 0.50 x 0.36m landing pad!)
# Separate child ZipDock_GlowRing wired to VRSupplyContainerController.psuDockRingRenderer!
# ===========================================================================
def build_psu_zip_dock(mats):
    col = make_collection("Part_PsuZipDock")
    base_parts = []

    # Heavy chamfered dark-slate dock base plate (z in [-0.025..+0.015])
    bm = bm_box(0.52, 0.38, 0.036, center=(0, 0, -0.005))
    pad = create_mesh_obj("Dock_Pad", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(pad, 0.008, 2, flat_axis="Z")
    base_parts.append(pad)

    # 4 signal-orange corner guide brackets guiding VR_PSU_Supply_Pack cleanly into place!
    for sx in (-0.25, 0.25):
        for sy in (-0.18, 0.18):
            bm = bm_box(0.055, 0.055, 0.068, center=(sx, sy, 0.022))
            cb = create_mesh_obj(f"Dock_Corner_{sx}_{sy}", bm, mats["orange_accent"], col)
            set_smooth_with_bevel(cb, 0.008, 2)
            base_parts.append(cb)

    join_objects(base_parts, "PsuZipDock_Base", col, uv_scale=3.0)

    # Separate pulsing cyan perimeter docking frame (wired to psuDockRingRenderer!)
    glow_parts = []
    for sx, sy, cx, cy in [
        (0.46, 0.024,  0.0,  0.175),
        (0.46, 0.024,  0.0, -0.175),
        (0.024, 0.32, -0.24,  0.0),
        (0.024, 0.32,  0.24,  0.0),
    ]:
        bm = bm_box(sx, sy, 0.022, center=(cx, cy, 0.022))
        g = create_mesh_obj(f"Dock_Glow_{cx}_{cy}", bm, mats["cyan_glow"], col)
        set_smooth_with_bevel(g, 0.004, 1)
        glow_parts.append(g)

    join_objects(glow_parts, "ZipDock_GlowRing", col, uv_scale=3.0)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_PsuZipDock.fbx"))
    return col


clear_scene()
mats = build_palette()
c_res  = build_psu_resistor(mats)
c_cap  = build_psu_capacitor(mats)
c_rsl  = build_psu_resistor_slot(mats)
c_csl  = build_psu_capacitor_slot(mats)
c_btn  = build_psu_test_button(mats)
c_elck = build_psu_electrolock(mats)
c_dock = build_psu_zip_dock(mats)

sc = make_collection("Studio8B")
for col_i, loc, rot in [
    (c_res,  (-0.75, -0.15, 0.07), (0, 0, math.radians(-12))),
    (c_cap,  (-0.35, -0.15, 0.14), (0, 0, 0)),
    (c_rsl,  (-0.75,  0.30, 0.06), (0, 0, 0)),
    (c_csl,  (-0.30,  0.30, 0.04), (0, 0, 0)),
    (c_btn,  ( 0.12,  0.22, 0.05), (0, 0, 0)),
    (c_elck, ( 0.60,  0.20, 0.28), (0, 0, math.radians(-20))),
    (c_dock, ( 0.22, -0.22, 0.03), (0, 0, math.radians(10))),
]:
    p = bpy.data.objects.new(col_i.name + "_Prev", None)
    bpy.context.scene.collection.objects.link(p)
    p.location = loc
    p.rotation_euler = rot
    for o in col_i.objects:
        o.parent = p

bm = bm_box(4.0, 3.0, 0.04, center=(0, 0, -0.02))
fl = create_mesh_obj("Floor8B", bm, get_mat("M_Floor8B", "#1A222E", 0.05, 0.50), sc)
join_objects([fl], "Floor8B", sc, uv_scale=1.0)

world = bpy.context.scene.world or bpy.data.worlds.new("W8B")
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

add_light("Key",  (-1.8, -2.5, 2.2), (0.0, 0.05, 0.15), 140.0, 1.8, "#FFF2DF")
add_light("Fill", ( 2.2, -2.0, 1.6), (0.0, 0.05, 0.15), 80.0, 2.0, "#B8DAFF")
add_light("Rim",  ( 0.0,  2.2, 2.0), (0.0, 0.05, 0.15), 110.0, 2.0, "#DDF2FF")

cd = bpy.data.cameras.new("Cam8B")
cd.lens = 50.0
cam = bpy.data.objects.new("Cam8B", cd)
cam.location = (0.0, -2.15, 0.95)
cam.rotation_euler = (Vector((0.0, 0.05, 0.12)) - cam.location).to_track_quat("-Z", "Y").to_euler()
link_to_col(cam, sc)
bpy.context.scene.camera = cam

out_png = os.path.join(PREVIEW_DIR, "stage8b_psu_micro_parts.png")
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
        "Part_PsuResistor.fbx", "Part_PsuCapacitor.fbx",
        "Part_PsuResistorSlot.fbx", "Part_PsuCapacitorSlot.fbx",
        "Part_PsuTestButton.fbx", "Part_PsuElectroLock.fbx",
        "Part_PsuZipDock.fbx",
    ],
    "preview": out_png,
}
