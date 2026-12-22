"""
Build Stage 6A (PC Interior Detail) & Stage 6B (PSU Walk-In Industrial Internals) in Blender 5.3.1:
  Stage 6A:
    1. Landmark_RamSlotsArea.fbx       (4 steel-armored DDR DIMM slots + 8 latches + 1 pre-installed RAM stick + 24-pin ATX header!)
    2. Landmark_ExpansionSlotsArea.fbx (Steel-armored PCIe x16 + x4 slots + orange latch + 4 gold/black board capacitors!)
    3. Landmark_MotherboardICs.fbx     (2 matte-black QFP microchips with gull-wing metallic pins + 6 solid-state caps!)
    4. Part_BoardCap_Decorative.fbx    (Crisp stylized polymer capacitor replacing Southbridge_Cap_0/1!)
  Stage 6B:
    5. Landmark_PSUTransformer.fbx     (Giant E-I laminated ferrite HV transformer + thick wound copper coils + Kapton bands + ceramic bushings!)
    6. Part_PSUBulkCap.fbx             (Giant 450V snap-in PSU bulk capacitor with gold polarity stripe & brass screw terminals!)
    7. Station_FuseCabinet.fbx         (Industrial steel fuse cabinet + gleaming horizontal copper busbars + hazard frame!)

Zero-rotation baked 180-deg Z FBX export => Unity(X, Y, Z) = Blender(+X, +Z, +Y), localRotation=(0,0,0).
"""
import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

OUT_FBX_DIR = r"D:\fixiki-visuals\Assets\Models\Stage2Parts"
PREVIEW_DIR = r"C:\Users\fairs\.gemini\antigravity\brain\7721dc1e-2ef8-40d4-abfa-14b3a16d4bfa\scratch\previews"
os.makedirs(OUT_FBX_DIR, exist_ok=True)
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
        "cap_blue":      get_mat("M_Hero_CapSleeveBlue", "#1A4FA8", 0.36, 0.30),
        "pcb_dark":      get_mat("M_Hero_RamPcbDark",    "#183E30", 0.12, 0.38),
        "cyan_glow":     get_mat("M_Hero_CyanGlow",      "#24DCFF", 0.00, 0.20, "#24DCFF", 2.0),
        "orange_accent": get_mat("M_Hero_OrangeAccent",  "#F2681A", 0.05, 0.36),
        "yellow_accent": get_mat("M_Hero_YellowAccent",  "#F5C024", 0.08, 0.36),
        "blue_accent":   get_mat("M_Hero_BlueAccent",    "#1F6FE5", 0.05, 0.36),
        "red_accent":    get_mat("M_Hero_RedAccent",     "#E63228", 0.08, 0.36),
    }


def make_collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def link_to_col(obj, col):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    col.objects.link(obj)


def set_smooth_with_bevel(obj, bevel_width=0.12, bevel_segs=2, flat_axis=None):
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


def join_objects(objs, target_name, col, uv_scale=0.08):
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
# 1. RAM SLOTS AREA (4 steel-armored DIMM slots + 1 seated RAM stick + 24-pin ATX header!)
# ===========================================================================
def build_ram_slots_area(mats):
    col = make_collection("Landmark_RamSlotsArea")
    parts = []

    # 4 Armored DDR DIMM slots at x = -7, -1, +5, +11, y in [-42.5, +42.5], z in [0, 4.0]
    for s_idx, sx in enumerate((-7.0, -1.0, 5.0, 11.0)):
        bm = bm_box(4.6, 84.0, 3.8, center=(sx, 0, 1.9))
        slot = create_mesh_obj(f"DIMM_Body_{s_idx}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(slot, 0.25, 2)
        parts.append(slot)

        # Brushed steel side armor plates flanking each DIMM slot!
        for side in (-2.42, 2.42):
            bm = bm_box(0.45, 81.0, 3.3, center=(sx + side, 0, 1.9))
            arm = create_mesh_obj(f"DIMM_Armor_{s_idx}_{side}", bm, mats["brushed_steel"], col)
            set_smooth_with_bevel(arm, 0.08, 1)
            parts.append(arm)

        # Recessed gold pin contact channel inside top of slot
        bm = bm_box(1.3, 79.0, 0.35, center=(sx, 0, 3.92))
        ch = create_mesh_obj(f"DIMM_GoldStrip_{s_idx}", bm, mats["gold_24k"], col)
        set_smooth_with_bevel(ch, 0.06, 1)
        parts.append(ch)

        # Articulated retention latches at y = +-42.6 (alternate ceramic white & orange like flagship boards!)
        latch_mat = mats["orange_accent"] if s_idx in (0, 2) else mats["ceramic_white"]
        for sy in (-42.6, 42.6):
            bm = bm_box(3.8, 2.8, 5.2, center=(sx, sy, 4.2))
            lt = create_mesh_obj(f"DIMM_Latch_{s_idx}_{sy}", bm, latch_mat, col)
            set_smooth_with_bevel(lt, 0.25, 2)
            parts.append(lt)

    # Pre-installed Gaming RAM Stick seated cleanly in Slot 0 (x=-7.0, z in [3.5, 17.5], y in [-40, +40])
    bm = bm_box(1.2, 79.5, 11.2, center=(-7.0, 0, 10.2))
    rbody = create_mesh_obj("SeatedRAM_Body", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(rbody, 0.22, 2)
    parts.append(rbody)

    for rx in (-7.65, -6.35):
        for k in range(-4, 5):
            bm = bm_box(0.28, 4.2, 7.0, center=(rx, k * 8.2, 10.2))
            rib = create_mesh_obj(f"SeatedRAM_Rib_{rx}_{k}", bm, mats["brushed_steel"], col)
            set_smooth_with_bevel(rib, 0.08, 1)
            parts.append(rib)

    bm = bm_box(1.45, 79.8, 1.5, center=(-7.0, 0, 16.2))
    rspine = create_mesh_obj("SeatedRAM_Spine", bm, mats["red_accent"], col)
    set_smooth_with_bevel(rspine, 0.18, 2)
    parts.append(rspine)

    bm = bm_box(0.85, 74.0, 0.7, center=(-7.0, 0, 17.15))
    rled = create_mesh_obj("SeatedRAM_Glow", bm, mats["cyan_glow"], col)
    set_smooth_with_bevel(rled, 0.1, 1)
    parts.append(rled)

    # 24-Pin ATX Main Motherboard Power Header (x in [22, 30], y in [-34, +2], z in [0, 7.5])
    bm = bm_box(7.8, 35.8, 7.2, center=(26.0, -16.0, 3.6))
    atx = create_mesh_obj("ATX_24Pin_Body", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(atx, 0.35, 2)
    parts.append(atx)

    # 2x12 Brass Pin Wells visible along top of 24-pin header!
    for ix in (24.1, 27.9):
        for iy in range(12):
            py = -32.0 + iy * 2.9
            bm = bm_box(1.6, 1.6, 1.1, center=(ix, py, 7.25))
            pin = create_mesh_obj(f"ATX_Pin_{ix}_{iy}", bm, mats["brass"], col)
            set_smooth_with_bevel(pin, 0.12, 1)
            parts.append(pin)

    # Side USB 3.0 / Front Panel Header Block (x in [22.5, 29.5], y in [13, 35], z in [0, 6.5])
    bm = bm_box(6.8, 21.8, 6.2, center=(26.0, 24.0, 3.1))
    usb_hdr = create_mesh_obj("Front_USB_Header", bm, mats["blue_accent"], col)
    set_smooth_with_bevel(usb_hdr, 0.32, 2)
    parts.append(usb_hdr)

    join_objects(parts, "RamSlotsArea_Visual", col, uv_scale=0.06)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Landmark_RamSlotsArea.fbx"))
    return col


# ===========================================================================
# 2. EXPANSION SLOTS AREA (Steel-armored PCIe x16 & x4 + 4 gold/navy capacitors!)
# ===========================================================================
def build_expansion_slots_area(mats):
    col = make_collection("Landmark_ExpansionSlotsArea")
    parts = []

    # Primary Armored PCIe x16 Slot (x in [-37.5, +37.5], y in [-7.25, -0.75], z in [0, 7.0])
    bm = bm_box(74.8, 6.2, 6.6, center=(0, -4.0, 3.3))
    p16 = create_mesh_obj("PCIe16_Core", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(p16, 0.3, 2)
    parts.append(p16)

    for sy in (-7.15, -0.85):
        bm = bm_box(74.2, 0.65, 5.8, center=(0, sy, 3.5))
        sh = create_mesh_obj(f"PCIe16_SteelShield_{sy}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(sh, 0.14, 1)
        parts.append(sh)

    bm = bm_box(69.0, 1.4, 0.55, center=(0, -4.0, 6.72))
    g16 = create_mesh_obj("PCIe16_GoldSlot", bm, mats["gold_24k"], col)
    set_smooth_with_bevel(g16, 0.08, 1)
    parts.append(g16)

    # Bold Signal-Orange PCIe Retention Latch at x=+37.5
    bm = bm_box(3.2, 7.8, 8.8, center=(37.5, -4.0, 4.9))
    platch = create_mesh_obj("PCIe16_Latch", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(platch, 0.3, 2)
    parts.append(platch)

    # Secondary PCIe x4 Slot (x in [-34, -6], y in [-21, -15], z in [0, 7.0])
    bm = bm_box(27.8, 5.8, 6.4, center=(-20.0, -18.0, 3.2))
    p4 = create_mesh_obj("PCIe4_Core", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(p4, 0.28, 2)
    parts.append(p4)

    for sy in (-20.85, -15.15):
        bm = bm_box(27.0, 0.55, 5.4, center=(-20.0, sy, 3.4))
        sh = create_mesh_obj(f"PCIe4_Shield_{sy}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(sh, 0.12, 1)
        parts.append(sh)

    bm = bm_box(23.5, 1.3, 0.5, center=(-20.0, -18.0, 6.52))
    parts.append(create_mesh_obj("PCIe4_GoldSlot", bm, mats["gold_24k"], col))

    # 4 Sculpted Audio/Filter Aluminum Capacitors at x=-39, y=-4, -22, -40, -58 (replaces plain blue cylinders!)
    for idx, cy in enumerate((-4.0, -22.0, -40.0, -58.0)):
        bm = bm_cylinder(1.95, 5.0, segments=20, axis="Z", center=(-39.0, cy, 2.5))
        can = create_mesh_obj(f"AudioCap_Can_{idx}", bm, mats["cap_blue"], col)
        set_smooth_with_bevel(can, 0.22, 2)
        parts.append(can)

        bm = bm_cylinder(1.88, 0.45, segments=20, axis="Z", center=(-39.0, cy, 5.15))
        top = create_mesh_obj(f"AudioCap_Top_{idx}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(top, 0.1, 1)
        parts.append(top)

        bm = bm_cylinder(2.04, 0.42, segments=20, axis="Z", center=(-39.0, cy, 4.45))
        gring = create_mesh_obj(f"AudioCap_GoldBand_{idx}", bm, mats["gold_24k"], col)
        set_smooth_with_bevel(gring, 0.08, 1)
        parts.append(gring)

    join_objects(parts, "ExpansionSlotsArea_Visual", col, uv_scale=0.06)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Landmark_ExpansionSlotsArea.fbx"))
    return col


# ===========================================================================
# 3. INTEGRATED CIRCUITS ICs (QFP Microchips with gull-wing metallic pins + board caps)
# ===========================================================================
def build_motherboard_ics(mats):
    col = make_collection("Landmark_MotherboardICs")
    parts = []

    def add_qfp_chip(tag, cx, cy, size):
        bm = bm_box(size, size, 0.85, center=(cx, cy, 0.48))
        pkg = create_mesh_obj(f"IC_{tag}_Pkg", bm, mats["rubber_grip"], col)
        set_smooth_with_bevel(pkg, 0.16, 2)
        parts.append(pkg)

        # Copper stylized micro-emblem + Pin-1 ceramic dot on top
        bm = bm_box(size * 0.42, size * 0.16, 0.14, center=(cx, cy, 0.94))
        parts.append(create_mesh_obj(f"IC_{tag}_Mark", bm, mats["copper"], col))
        bm = bm_cylinder(size * 0.06, 0.14, segments=12, axis="Z", center=(cx - size * 0.32, cy - size * 0.32, 0.94))
        parts.append(create_mesh_obj(f"IC_{tag}_Pin1", bm, mats["ceramic_white"], col))

        # Metallic gull-wing leads along all 4 sides!
        n_pins = max(6, int(size * 0.7))
        span = size * 0.78
        for k in range(n_pins):
            off = -span * 0.5 + span * (k / max(1, n_pins - 1))
            for s in (-1.0, 1.0):
                bm = bm_box(1.1, 0.35, 0.32, center=(cx + s * (size * 0.5 + 0.45), cy + off, 0.22))
                parts.append(create_mesh_obj(f"IC_{tag}_LX_{k}_{s}", bm, mats["brushed_steel"], col))
                bm = bm_box(0.35, 1.1, 0.32, center=(cx + off, cy + s * (size * 0.5 + 0.45), 0.22))
                parts.append(create_mesh_obj(f"IC_{tag}_LY_{k}_{s}", bm, mats["brushed_steel"], col))

    add_qfp_chip("Audio", -65.0, -82.0, 9.0)
    add_qfp_chip("SuperIO", -20.0, -85.0, 16.0)

    for idx, (cx, cy) in enumerate(((-54.0, -76.0), (-54.0, -84.0), (-54.0, -92.0), (-47.0, -76.0), (-47.0, -84.0), (-47.0, -92.0))):
        bm = bm_cylinder(1.85, 4.8, segments=18, axis="Z", center=(cx, cy, 2.4))
        can = create_mesh_obj(f"IC_Cap_{idx}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(can, 0.2, 1)
        parts.append(can)
        bm = bm_cylinder(1.92, 0.65, segments=18, axis="Z", center=(cx, cy, 4.55))
        parts.append(create_mesh_obj(f"IC_CapRing_{idx}", bm, mats["blue_accent"], col))

    join_objects(parts, "MotherboardICs_Visual", col, uv_scale=0.10)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Landmark_MotherboardICs.fbx"))
    return col


# ===========================================================================
# 4. DECORATIVE BOARD CAPACITOR (Southbridge_Cap_0/1: r=2.0, h=5.3, centered at 0)
# ===========================================================================
def build_board_cap_decorative(mats):
    col = make_collection("Part_BoardCap_Decorative")
    parts = []
    bm = bm_cylinder(1.95, 5.1, segments=24, axis="Z", center=(0, 0, 0))
    can = create_mesh_obj("BoardCap_Body", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(can, 0.22, 2)
    parts.append(can)
    bm = bm_cylinder(2.04, 0.55, segments=24, axis="Z", center=(0, 0, 1.85))
    band = create_mesh_obj("BoardCap_GoldBand", bm, mats["gold_24k"], col)
    set_smooth_with_bevel(band, 0.1, 1)
    parts.append(band)
    bm = bm_cylinder(1.85, 0.35, segments=24, axis="Z", center=(0, 0, 2.65))
    top = create_mesh_obj("BoardCap_Top", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(top, 0.1, 1)
    parts.append(top)
    join_objects(parts, "BoardCap_Visual", col, uv_scale=0.25)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Part_BoardCap_Decorative.fbx"))
    return col


# ===========================================================================
# 5. STAGE 6B: GIANT PSU HIGH-VOLTAGE TRANSFORMER (World 1:1 = 2.8 x 3.4 x 4.2m centered at origin!)
# ===========================================================================
def build_psu_transformer(mats):
    col = make_collection("Landmark_PSUTransformer")
    parts = []

    # Heavy Laminated E-I Steel Core Frames (Outer U-legs + top/bottom yokes, 2.75 x 3.35 x 4.15m)
    # Bottom heavy steel mounting plinth
    bm = bm_box(2.90, 3.45, 0.42, center=(0, 0, -1.90))
    foot = create_mesh_obj("Xfm_BasePlinth", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(foot, 0.06, 2)
    parts.append(foot)

    # Top & Bottom laminated ferrite core yokes
    for sz in (-1.45, 1.45):
        bm = bm_box(2.65, 3.25, 0.58, center=(0, 0, sz))
        yk = create_mesh_obj(f"Xfm_Yoke_{sz}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(yk, 0.08, 2)
        parts.append(yk)

    # Front/Back outer laminated core columns (leaving open center window for glowing copper windings!)
    for sy in (-1.32, 1.32):
        bm = bm_box(2.55, 0.56, 2.40, center=(0, sy, 0))
        leg = create_mesh_obj(f"Xfm_Leg_{sy}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(leg, 0.07, 2)
        parts.append(leg)

    # 4 Brushed-Steel Clamping Tie-Rods with hex nuts at corners!
    for sx in (-1.18, 1.18):
        for sy in (-1.48, 1.48):
            bm = bm_cylinder(0.085, 3.75, segments=12, axis="Z", center=(sx, sy, 0.05))
            rod = create_mesh_obj(f"Xfm_Rod_{sx}_{sy}", bm, mats["brushed_steel"], col)
            set_smooth_with_bevel(rod, 0.015, 1)
            parts.append(rod)
            bm = bm_cylinder(0.145, 0.14, segments=6, axis="Z", center=(sx, sy, 1.85))
            nut = create_mesh_obj(f"Xfm_Nut_{sx}_{sy}", bm, mats["brass"], col)
            set_smooth_with_bevel(nut, 0.02, 1)
            parts.append(nut)

    # Giant Stacked Thick Copper Winding Coils filling the transformer core window (x=3.05 wide, y=2.15, z in [-1.15..+1.15])!
    for ci in range(9):
        cz = -1.00 + ci * 0.25
        bm = bm_box(3.08, 2.08, 0.18, center=(0, 0, cz))
        turn = create_mesh_obj(f"Xfm_CopperTurn_{ci}", bm, mats["copper"], col)
        set_smooth_with_bevel(turn, 0.055, 2)
        parts.append(turn)

    # Iconic Amber/Yellow Kapton Insulating Tape Bands wrapping around upper & lower copper coil banks!
    for kz in (-0.65, 0.65):
        bm = bm_box(3.16, 2.16, 0.24, center=(0, 0, kz))
        kap = create_mesh_obj(f"Xfm_KaptonBand_{kz}", bm, mats["yellow_accent"], col)
        set_smooth_with_bevel(kap, 0.04, 2)
        parts.append(kap)

    # 3 Ceramic White High-Voltage Ribbed Insulator Bushings + Brass Terminal Studs on top (z in [1.74..2.22])!
    for by in (-0.75, 0.0, 0.75):
        for rz, rr in ((1.82, 0.22), (1.94, 0.18), (2.05, 0.20), (2.15, 0.14)):
            bm = bm_cylinder(rr, 0.10, segments=16, axis="Z", center=(0, by, rz))
            rib = create_mesh_obj(f"Xfm_Bushing_{by}_{rz}", bm, mats["ceramic_white"], col)
            set_smooth_with_bevel(rib, 0.025, 1)
            parts.append(rib)
        bm = bm_cylinder(0.065, 0.24, segments=12, axis="Z", center=(0, by, 2.26))
        stud = create_mesh_obj(f"Xfm_Stud_{by}", bm, mats["brass"], col)
        set_smooth_with_bevel(stud, 0.015, 1)
        parts.append(stud)

    join_objects(parts, "PSUTransformer_Visual", col, uv_scale=0.6)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Landmark_PSUTransformer.fbx"))
    return col


# ===========================================================================
# 6. STAGE 6B: GIANT 450V PSU BULK ELECTROLYTIC CAPACITOR (World 1:1 = r=0.72, h=3.8m centered at 0!)
# ===========================================================================
def build_psu_bulk_cap(mats):
    col = make_collection("Part_PSUBulkCap")
    parts = []

    bm = bm_cylinder(0.71, 3.65, segments=32, axis="Z", center=(0, 0, -0.05))
    body = create_mesh_obj("BulkCap_Body", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(body, 0.07, 2)
    parts.append(body)

    # Golden High-Voltage Band + Negative Polarity Vertical Stripe
    bm = bm_cylinder(0.735, 0.28, segments=32, axis="Z", center=(0, 0, 1.32))
    gband = create_mesh_obj("BulkCap_GoldBand", bm, mats["yellow_accent"], col)
    set_smooth_with_bevel(gband, 0.035, 2)
    parts.append(gband)

    bm = bm_box(0.24, 0.08, 3.10, center=(0, 0.70, -0.05))
    stripe = create_mesh_obj("BulkCap_PolStripe", bm, mats["ceramic_white"], col)
    set_smooth_with_bevel(stripe, 0.02, 1)
    parts.append(stripe)

    # Scored Brushed-Steel Pressure Relief Top Lid + Twin Brass High-Voltage Screw Terminals!
    bm = bm_cylinder(0.64, 0.16, segments=32, axis="Z", center=(0, 0, 1.80))
    lid = create_mesh_obj("BulkCap_TopLid", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(lid, 0.03, 2)
    parts.append(lid)

    for tx in (-0.26, 0.26):
        bm = bm_cylinder(0.14, 0.12, segments=16, axis="Z", center=(tx, 0, 1.90))
        ins = create_mesh_obj(f"BulkCap_TermBase_{tx}", bm, mats["orange_accent"], col)
        set_smooth_with_bevel(ins, 0.02, 1)
        parts.append(ins)
        bm = bm_cylinder(0.085, 0.22, segments=6, axis="Z", center=(tx, 0, 2.02))
        nut = create_mesh_obj(f"BulkCap_TermNut_{tx}", bm, mats["brass"], col)
        set_smooth_with_bevel(nut, 0.015, 1)
        parts.append(nut)

    join_objects(parts, "PSUBulkCap_Visual", col, uv_scale=0.8)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Part_PSUBulkCap.fbx"))
    return col


# ===========================================================================
# 7. STAGE 6B: INDUSTRIAL FUSE CABINET FRAME (4.6 x 2.4m, fits Fuse_Cabinet_Static!)
# ===========================================================================
def build_fuse_cabinet(mats):
    col = make_collection("Station_FuseCabinet")
    parts = []

    # Recessed industrial backplate (x in [-2.3, +2.3], z in [-1.2, +1.2], y in [-0.14, +0.12])
    bm = bm_box(4.62, 0.24, 2.42, center=(0, 0, 0))
    back = create_mesh_obj("FuseCab_Back", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(back, 0.04, 2)
    parts.append(back)

    # Armored beveled outer cabinet frame rails + safety-yellow corner accents!
    for sz in (-1.16, 1.16):
        bm = bm_box(4.72, 0.50, 0.16, center=(0, 0.22, sz))
        r = create_mesh_obj(f"FuseCab_Horiz_{sz}", bm, mats["dark_oxide"], col)
        set_smooth_with_bevel(r, 0.03, 2)
        parts.append(r)
        bm = bm_box(4.50, 0.06, 0.08, center=(0, 0.48, sz))
        y = create_mesh_obj(f"FuseCab_YTrim_{sz}", bm, mats["yellow_accent"], col)
        set_smooth_with_bevel(y, 0.015, 1)
        parts.append(y)

    for sx in (-2.28, 2.28):
        bm = bm_box(0.16, 0.50, 2.44, center=(sx, 0.22, 0))
        v = create_mesh_obj(f"FuseCab_Vert_{sx}", bm, mats["dark_oxide"], col)
        set_smooth_with_bevel(v, 0.03, 2)
        parts.append(v)

    # Twin Gleaming Horizontal Heavy Copper Power Busbars running behind the 3 fuse bays!
    for bz in (-0.52, 0.52):
        bm = bm_box(4.10, 0.08, 0.14, center=(0, 0.14, bz))
        bus = create_mesh_obj(f"FuseCab_CopperBus_{bz}", bm, mats["copper"], col)
        set_smooth_with_bevel(bus, 0.02, 1)
        parts.append(bus)

    # Subtle steel divider fins separating Fuse Bays F1 (-1.4), F2 (0), F3 (+1.4)
    for dx in (-0.70, 0.70):
        bm = bm_box(0.06, 0.34, 2.10, center=(dx, 0.18, 0))
        div = create_mesh_obj(f"FuseCab_Div_{dx}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(div, 0.015, 1)
        parts.append(div)

    join_objects(parts, "FuseCabinet_Visual", col, uv_scale=0.8)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Station_FuseCabinet.fbx"))
    return col


clear_scene()
mats = build_palette()
c_ram = build_ram_slots_area(mats)
c_exp = build_expansion_slots_area(mats)
c_ics = build_motherboard_ics(mats)
c_bcp = build_board_cap_decorative(mats)
c_xfm = build_psu_transformer(mats)
c_blk = build_psu_bulk_cap(mats)
c_fcb = build_fuse_cabinet(mats)

# Render crisp showcase of Stage 6B PSU Transformer, Bulk Capacitor & Fuse Cabinet!
sc = make_collection("Studio")
for col_i in (c_ram, c_exp, c_ics, c_bcp):
    for o in col_i.objects:
        o.hide_render = True
        o.hide_viewport = True

for col_i, loc, rot in [
    (c_xfm, (-2.8,  0.0, 2.1), (0, 0, math.radians(-22))),
    (c_blk, ( 0.4, -0.4, 1.9), (0, 0, math.radians(15))),
    (c_fcb, ( 3.8,  0.2, 1.4), (0, 0, math.radians(-16))),
]:
    p = bpy.data.objects.new(col_i.name + "_Prev", None)
    bpy.context.scene.collection.objects.link(p)
    p.location = loc
    p.rotation_euler = rot
    for o in col_i.objects:
        o.parent = p

bm = bm_box(22.0, 16.0, 0.1, center=(0.5, 0, -0.05))
fl = create_mesh_obj("Studio_Floor6", bm, get_mat("M_Floor6", "#18202B", 0.05, 0.50), sc)
join_objects([fl], "Studio_Floor6", sc, uv_scale=0.3)

world = bpy.context.scene.world or bpy.data.worlds.new("W6")
bpy.context.scene.world = world
world.use_nodes = True
if world.node_tree.nodes.get("Background"):
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.04, 0.06, 0.10, 1.0)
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

add_light("Key",  (-4.5, -8.5, 7.5), (0.8, 0.0, 1.8), 1600.0, 5.0, "#FFF2DF")
add_light("Fill", ( 7.5, -7.0, 4.5), (0.8, 0.0, 1.8),  750.0, 6.0, "#B8DAFF")
add_light("Rim",  ( 0.8,  7.0, 6.0), (0.8, 0.0, 1.8), 1100.0, 5.5, "#DDF2FF")

cd = bpy.data.cameras.new("S6Cam")
cd.lens = 38.0
cam = bpy.data.objects.new("S6Cam", cd)
cam.location = (0.8, -12.0, 4.2)
cam.rotation_euler = (Vector((0.8, 0.0, 1.9)) - cam.location).to_track_quat("-Z", "Y").to_euler()
link_to_col(cam, sc)
bpy.context.scene.camera = cam

out_png = os.path.join(PREVIEW_DIR, "stage6_psu_internals.png")
scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x = 1440
scene.render.resolution_y = 760
scene.view_settings.view_transform = "AgX"
scene.render.image_settings.file_format = "PNG"
scene.render.filepath = out_png
bpy.ops.render.render(write_still=True)
result = {
    "exported": [
        "Landmark_RamSlotsArea.fbx",
        "Landmark_ExpansionSlotsArea.fbx",
        "Landmark_MotherboardICs.fbx",
        "Part_BoardCap_Decorative.fbx",
        "Landmark_PSUTransformer.fbx",
        "Part_PSUBulkCap.fbx",
        "Station_FuseCabinet.fbx",
    ],
    "preview": out_png,
}
