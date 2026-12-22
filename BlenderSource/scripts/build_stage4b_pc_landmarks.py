"""
Build Stage 4B Hero PC Hardware Landmarks in Blender 5.3.1:
  1. Landmark_GPUGraphicsCard.fbx   (Dual-fan RTX-inspired Pixar GPU with 2 open circular fan bores around
                                     Fan_Rotors at Unity (-18,21,-22.5) and (24,21,-22.5), 32 aluminum fins,
                                     5 copper heatpipes, walkable flat dark-titanium top deck below y=38.7,
                                     brushed backplate with louver vents, PCIe gold fingers & stainless I/O bracket!)
  2. Landmark_VRMPowerSection.fbx   (L-shaped finned VRM heatsinks linked by copper heatpipe, 8 ferrite power chokes,
                                     8 metallic solid-state polymer capacitors with blue top rings!)
  3. Landmark_BackIOPanel.fbx       (Brushed stainless I/O shield + dark motherboard armor shroud, USB 3.0 blue/red
                                     stacks, RJ45 Ethernet with amber/green LEDs, HDMI/DP cages, 6 audio jacks!)
  4. Landmark_HardDrive35.fbx       (Die-cast aluminum 3.5" HDD chassis, stamped steel platter lid with circular
                                     spindle hub & Torx screws, stylized orange/white Fixiki drive label, SATA ports!)

Uses zero-rotation baked 180-deg Z FBX export => Unity(X, Y, Z) = Blender(+X, +Z, +Y), localRotation = (0,0,0).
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
        "gold_24k":      get_mat("M_Hero_Gold24K",       "#FFCE38", 0.96, 0.16, "#FFB81C", 0.2),
        "pcb_dark":      get_mat("M_Hero_RamPcbDark",    "#183E30", 0.12, 0.38),
        "cyan_accent":   get_mat("M_Hero_CyanAccent",    "#18BFE8", 0.12, 0.34),
        "cyan_glow":     get_mat("M_Hero_CyanGlow",      "#24DCFF", 0.00, 0.20, "#24DCFF", 2.0),
        "orange_accent": get_mat("M_Hero_OrangeAccent",  "#F2681A", 0.05, 0.36),
        "blue_accent":   get_mat("M_Hero_BlueAccent",    "#1F6FE5", 0.05, 0.36),
        "red_accent":    get_mat("M_Hero_RedAccent",     "#E63228", 0.08, 0.36),
        "green_led":     get_mat("M_Hero_GreenLED",      "#2CE870", 0.00, 0.20, "#2CE870", 1.8),
        "amber_led":     get_mat("M_Hero_AmberLED",      "#FF9822", 0.00, 0.20, "#FF9822", 2.0),
    }


def make_collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def link_to_col(obj, col):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    col.objects.link(obj)


def set_smooth_with_bevel(obj, bevel_width=0.15, bevel_segs=2, flat_axis=None):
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


def bm_tube_along_points(pts, radius, segs=14, cap_ends=True):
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
        up = Vector((0, 0, 1)) if abs(tan.z) < 0.9 else Vector((1, 0, 0))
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


def bm_hollow_fan_cowl_xz(cx, cz, y_center, thickness, half_w, half_h, inner_radius, segs=36):
    """Build a GPU fan cowl lying in Blender XZ plane (= Unity XY plane) at y=y_center with circular bore."""
    bm = bmesh.new()
    y0 = y_center - thickness * 0.5
    y1 = y_center + thickness * 0.5

    in_f, in_b, out_f, out_b = [], [], [], []
    for k in range(segs):
        a = 2.0 * math.pi * k / segs
        ca, sa = math.cos(a), math.sin(a)
        ix = cx + inner_radius * ca
        iz = cz + inner_radius * sa
        # Ray to outer rectangle [-half_w..half_w, -half_h..half_h]
        tx = half_w / max(abs(ca), 1e-6)
        tz = half_h / max(abs(sa), 1e-6)
        t = min(tx, tz)
        ox = cx + ca * t
        oz = cz + sa * t
        in_f.append(bm.verts.new((ix, y0, iz)))
        in_b.append(bm.verts.new((ix, y1, iz)))
        out_f.append(bm.verts.new((ox, y0, oz)))
        out_b.append(bm.verts.new((ox, y1, oz)))

    for k in range(segs):
        nk = (k + 1) % segs
        bm.faces.new((in_f[k], out_f[k], out_f[nk], in_f[nk]))
        bm.faces.new((in_b[nk], out_b[nk], out_b[k], in_b[k]))
        bm.faces.new((in_f[nk], in_b[nk], in_b[k], in_f[k]))
        bm.faces.new((out_f[k], out_b[k], out_b[nk], out_f[nk]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def bm_ring_xz(cx, cz, y_center, thickness, r_in, r_out, segs=36):
    bm = bmesh.new()
    y0 = y_center - thickness * 0.5
    y1 = y_center + thickness * 0.5
    in_f, in_b, out_f, out_b = [], [], [], []
    for k in range(segs):
        a = 2.0 * math.pi * k / segs
        ca, sa = math.cos(a), math.sin(a)
        in_f.append(bm.verts.new((cx + r_in * ca, y0, cz + r_in * sa)))
        in_b.append(bm.verts.new((cx + r_in * ca, y1, cz + r_in * sa)))
        out_f.append(bm.verts.new((cx + r_out * ca, y0, cz + r_out * sa)))
        out_b.append(bm.verts.new((cx + r_out * ca, y1, cz + r_out * sa)))
    for k in range(segs):
        nk = (k + 1) % segs
        bm.faces.new((in_f[k], out_f[k], out_f[nk], in_f[nk]))
        bm.faces.new((in_b[nk], out_b[nk], out_b[k], in_b[k]))
        bm.faces.new((in_f[nk], in_b[nk], in_b[k], in_f[k]))
        bm.faces.new((out_f[k], out_b[k], out_b[nk], out_f[nk]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def join_objects(objs, target_name, col, uv_scale=0.06):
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
# 1. HERO DUAL-FAN GPU GRAPHICS CARD (Blender X=Unity X, Blender Y=Unity Z, Blender Z=Unity Y up!)
# Exact Unity bounds: x in [-53.4, +74.4], y_up in [0, 42.75], z_fwd in [-26.0, +2.25]
# Two spinning Fan_Rotors at Unity (-18, 21, -22.5) and (+24, 21, -22.5) -> Blender (-18, -22.5, 21) & (+24, -22.5, 21)!
# Walkable top balcony at Unity y=38.8 -> Blender z=38.8 (keep top plate flat at z=38.55!)
# ===========================================================================
def build_gpu_graphics_card(mats):
    col = make_collection("Landmark_GPUGraphicsCard")
    parts = []

    # 1. PCIe x16 Gold Edge Connector (z in [0.4, 3.8], x in [-36, +36], y=0)
    bm = bm_box(72.0, 1.0, 3.2, center=(0, 0, 2.0))
    pcie_pcb = create_mesh_obj("GPU_PCIe_Tab", bm, mats["pcb_dark"], col)
    set_smooth_with_bevel(pcie_pcb, 0.12, 1)
    parts.append(pcie_pcb)

    for px in range(-34, 35, 3):
        if -17 <= px <= -13:
            continue
        bm = bm_box(1.7, 1.25, 2.4, center=(px, 0, 1.7))
        pin = create_mesh_obj(f"GPU_PCIePin_{px}", bm, mats["gold_24k"], col)
        set_smooth_with_bevel(pin, 0.08, 1)
        parts.append(pin)

    # 2. Main GPU PCB Board + Brushed Dark-Titanium Backplate (+Y in Blender = +Z in Unity)
    bm = bm_box(123.5, 1.5, 34.0, center=(9.5, 0.0, 21.0))
    pcb = create_mesh_obj("GPU_PCB", bm, mats["pcb_dark"], col)
    set_smooth_with_bevel(pcb, 0.25, 1)
    parts.append(pcb)

    bm = bm_box(122.5, 1.1, 33.4, center=(9.5, 1.25, 21.0))
    backplate = create_mesh_obj("GPU_Backplate", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(backplate, 0.35, 2, flat_axis="Y")
    parts.append(backplate)

    # Backplate brushed-steel ventilation ribs & copper accent stripe on back (+Y)
    for vx in range(41, 66, 5):
        bm = bm_box(2.4, 0.55, 22.0, center=(vx, 1.85, 21.0))
        vrib = create_mesh_obj(f"GPU_BackVent_{vx}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(vrib, 0.14, 1)
        parts.append(vrib)

    bm = bm_box(84.0, 0.45, 2.2, center=(-6.0, 1.85, 32.5))
    bstrip = create_mesh_obj("GPU_BackCopperBar", bm, mats["copper"], col)
    set_smooth_with_bevel(bstrip, 0.12, 1)
    parts.append(bstrip)

    # 3. 32 Crisp Brushed-Aluminum Vertical Radiator Fins inside shroud (x in [-46..+65], y in [-18.5..-1.4], z in [5.5..36.4])
    for fi in range(32):
        fx = -46.0 + fi * (111.0 / 31.0)
        bm = bm_box(1.15, 16.8, 30.8, center=(fx, -10.0, 21.0))
        fin = create_mesh_obj(f"GPU_Fin_{fi}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(fin, 0.12, 1)
        parts.append(fin)

    # 5 Sweeping Gleaming Copper Heatpipes running through the fin array and curving cleanly out the +X right exhaust!
    for idx, hz in enumerate((9.8, 15.4, 21.0, 26.6, 32.2)):
        pts = [
            (-47.0, -9.5, hz),
            ( 65.5, -9.5, hz),
            ( 68.5, -10.8, hz),
            ( 69.2, -13.0, hz),
            ( 68.0, -15.2, hz),
            ( 64.5, -16.0, hz),
        ]
        bm = bm_tube_along_points(pts, radius=1.22, segs=12, cap_ends=True)
        hp = create_mesh_obj(f"GPU_Heatpipe_{idx}", bm, mats["copper"], col)
        set_smooth_with_bevel(hp, 0.0)
        parts.append(hp)

    # 4. Walkable Flat Top Deck & Bottom Guard Rails (top deck sits cleanly at z=38.55, flush under GPU_Balcony_Walkway at 38.8!)
    bm = bm_box(124.0, 25.0, 1.9, center=(9.5, -12.3, 37.6))
    top_deck = create_mesh_obj("GPU_TopDeck", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(top_deck, 0.35, 2, flat_axis="Z")
    parts.append(top_deck)

    # Front chamfered aluminum edge trim along top lip (facing -Y)
    bm = bm_box(122.0, 1.6, 2.2, center=(9.5, -24.4, 37.2))
    top_trim = create_mesh_obj("GPU_TopFrontTrim", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(top_trim, 0.28, 2)
    parts.append(top_trim)

    bm = bm_box(123.0, 23.5, 1.6, center=(9.5, -12.6, 4.4))
    bot_deck = create_mesh_obj("GPU_BottomDeck", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(bot_deck, 0.32, 2, flat_axis="Z")
    parts.append(bot_deck)

    # 5. Sculpted Dual-Fan Front Armor Shroud (-Y face = Unity -Z, spanning y in [-25.0, -20.2])
    # Two TRUE CIRCULAR OPEN FAN COWLS centered at (-18, 21) and (+24, 21) with r=13.25!
    for f_idx, fcx in enumerate((-18.0, 24.0)):
        bm = bm_hollow_fan_cowl_xz(cx=fcx, cz=21.0, y_center=-22.6, thickness=4.6, half_w=17.5, half_h=16.0, inner_radius=13.25, segs=36)
        cowl = create_mesh_obj(f"GPU_FanCowl_{f_idx}", bm, mats["ceramic_white"], col)
        set_smooth_with_bevel(cowl, 0.32, 2, flat_axis="Y")
        parts.append(cowl)

        # Machined copper chamfered intake accent ring framing each spinning fan!
        bm = bm_ring_xz(cx=fcx, cz=21.0, y_center=-24.95, thickness=0.65, r_in=13.20, r_out=14.35, segs=36)
        ring = create_mesh_obj(f"GPU_FanRing_{f_idx}", bm, mats["copper"], col)
        set_smooth_with_bevel(ring, 0.15, 1, flat_axis="Y")
        parts.append(ring)

        # 4 dark stator cross-struts safely behind the fan rotor (y=-19.0)
        for a_deg in (45, 135, 225, 315):
            a = math.radians(a_deg)
            pts = [(fcx, -19.0, 21.0), (fcx + 13.4 * math.cos(a), -19.0, 21.0 + 13.4 * math.sin(a))]
            bm = bm_tube_along_points(pts, radius=0.52, segs=8, cap_ends=True)
            st = create_mesh_obj(f"GPU_FanStrut_{f_idx}_{a_deg}", bm, mats["dark_oxide"], col)
            set_smooth_with_bevel(st, 0.0)
            parts.append(st)

    # Center bridge armor bar between the two fans (x in [-0.8, +6.8], y=-22.8)
    bm = bm_box(7.8, 5.2, 32.2, center=(3.0, -22.6, 21.0))
    mid_bar = create_mesh_obj("GPU_CenterBridge", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(mid_bar, 0.38, 2, flat_axis="Y")
    parts.append(mid_bar)

    bm = bm_box(1.6, 0.8, 22.0, center=(3.0, -25.15, 21.0))
    mid_accent = create_mesh_obj("GPU_CenterCyanAccent", bm, mats["cyan_accent"], col)
    set_smooth_with_bevel(mid_accent, 0.16, 1)
    parts.append(mid_accent)

    # Left armor cheek (-X end, x in [-51.5, -35.2], y=-22.6)
    bm = bm_box(16.4, 4.8, 32.0, center=(-43.4, -22.6, 21.0))
    left_cheek = create_mesh_obj("GPU_LeftCheek", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(left_cheek, 0.42, 2, flat_axis="Y")
    parts.append(left_cheek)

    for lz in (12.0, 21.0, 30.0):
        bm = bm_box(10.0, 0.8, 2.2, center=(-43.4, -25.0, lz))
        lrib = create_mesh_obj(f"GPU_LeftVent_{lz}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(lrib, 0.18, 1)
        parts.append(lrib)

    # Right sculpted nose fairing (+X end, x in [+41.2, +68.0], y=-22.6) — replaces huge flat white slab!
    bm = bm_box(26.8, 4.8, 32.0, center=(54.6, -22.6, 21.0))
    right_nose = create_mesh_obj("GPU_RightFairing", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(right_nose, 0.48, 2, flat_axis="Y")
    parts.append(right_nose)

    # Ceramic-white sculpted angled inset emblem panel + orange Fixiki gaming stripes on right fairing!
    bm = bm_box(19.0, 0.9, 20.0, center=(54.6, -25.05, 21.0))
    nose_inset = create_mesh_obj("GPU_RightInset", bm, mats["ceramic_white"], col)
    set_smooth_with_bevel(nose_inset, 0.35, 2, flat_axis="Y")
    parts.append(nose_inset)

    for rz in (15.5, 21.0, 26.5):
        bm = bm_box(13.5, 0.7, 2.0, center=(54.6, -25.55, rz))
        rstripe = create_mesh_obj(f"GPU_NoseStripe_{rz}", bm, mats["orange_accent"] if rz == 21.0 else mats["dark_oxide"], col)
        set_smooth_with_bevel(rstripe, 0.16, 1)
        parts.append(rstripe)

    # 6. Rear Stainless-Steel PCIe I/O Bracket (-X face, x=-52.8) + DisplayPort/HDMI cages
    bm = bm_box(1.4, 26.5, 36.5, center=(-52.8, -12.5, 21.0))
    io_brk = create_mesh_obj("GPU_RearBracket", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(io_brk, 0.25, 1)
    parts.append(io_brk)

    for py in (-19.5, -14.5, -9.5):
        bm = bm_box(1.2, 3.0, 4.6, center=(-53.3, py, 13.0))
        dp = create_mesh_obj(f"GPU_DPPort_{py}", bm, mats["dark_oxide"], col)
        set_smooth_with_bevel(dp, 0.14, 1)
        parts.append(dp)

    # 7. Right-End Sculpted Anti-Sag Support Column & 8-Pin Cable Collar (x in [64, 73], z in [0, 41.8], y in [-11.5, +1.0])
    # Matches blocks 73..79 of Combined_GPU_Graphics_Card.asset 1:1!
    bm = bm_box(8.8, 12.2, 41.2, center=(68.6, -5.8, 20.8))
    pillar = create_mesh_obj("GPU_SupportTower", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(pillar, 0.55, 2)
    parts.append(pillar)

    bm = bm_box(10.0, 13.4, 3.0, center=(68.6, -5.8, 40.6))
    pcap = create_mesh_obj("GPU_SupportCap", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(pcap, 0.35, 2)
    parts.append(pcap)

    bm = bm_box(9.4, 2.2, 32.0, center=(68.6, -11.6, 20.5))
    pstrip = create_mesh_obj("GPU_SupportCopperStrip", bm, mats["copper"], col)
    set_smooth_with_bevel(pstrip, 0.22, 1)
    parts.append(pstrip)

    join_objects(parts, "GPUGraphicsCard_Visual", col, uv_scale=0.05)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Landmark_GPUGraphicsCard.fbx"))
    return col


# ===========================================================================
# 2. VRM POWER SECTION (Blender X=Unity X, Blender Y=Unity Z, Blender Z=Unity Y up)
# Exact bounds: x in [-39, +11], y in [-19, +37], z in [0, 11.0]
# ===========================================================================
def build_vrm_power_section(mats):
    col = make_collection("Landmark_VRMPowerSection")
    parts = []

    # Main Left VRM Heatsink Bank (x in [-39, -30], y in [-19, +36], z in [0, 10.8])
    bm = bm_box(8.6, 54.0, 2.6, center=(-34.5, 8.5, 1.3))
    vbase = create_mesh_obj("VRM_LeftBase", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(vbase, 0.3, 2)
    parts.append(vbase)

    for i in range(14):
        py = -16.5 + i * 3.85
        bm = bm_box(8.2, 1.35, 8.2, center=(-34.5, py, 6.4))
        fin = create_mesh_obj(f"VRM_LFin_{i}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(fin, 0.14, 1)
        parts.append(fin)

    bm = bm_box(5.0, 52.0, 1.8, center=(-34.5, 8.5, 9.9))
    lcap = create_mesh_obj("VRM_LeftArmorCap", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(lcap, 0.35, 2)
    parts.append(lcap)

    # Upper VRM Heatsink Bank (x in [-32, +10], y in [26, 36], z in [0, 7.6])
    bm = bm_box(41.0, 9.6, 2.2, center=(-11.0, 31.0, 1.1))
    tbase = create_mesh_obj("VRM_TopBase", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(tbase, 0.3, 2)
    parts.append(tbase)

    for i in range(11):
        px = -28.0 + i * 3.65
        bm = bm_box(1.35, 9.2, 5.4, center=(px, 31.0, 4.8))
        fin = create_mesh_obj(f"VRM_TFin_{i}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(fin, 0.14, 1)
        parts.append(fin)

    bm = bm_box(39.0, 5.0, 1.4, center=(-11.0, 31.0, 7.1))
    tcap = create_mesh_obj("VRM_TopArmorCap", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(tcap, 0.28, 2)
    parts.append(tcap)

    # Sweeping Copper Heatpipe linking Left & Top VRM Heatsinks!
    hp_pts = [
        (-34.5, -15.0, 7.2),
        (-34.5,  24.0, 7.2),
        (-33.5,  29.5, 6.4),
        (-28.0,  31.0, 5.4),
        (  8.5,  31.0, 5.4),
    ]
    bm = bm_tube_along_points(hp_pts, radius=1.05, segs=12, cap_ends=True)
    hp = create_mesh_obj("VRM_CopperHeatpipe", bm, mats["copper"], col)
    set_smooth_with_bevel(hp, 0.0)
    parts.append(hp)

    # 8 Beveled Ferrite Power Chokes along x=-25.5, y in [-15..+20] + 8 Solid-State Capacitors along x=-19.5!
    for i in range(8):
        py = -15.5 + i * 5.0
        bm = bm_box(4.2, 3.8, 3.8, center=(-25.5, py, 1.9))
        choke = create_mesh_obj(f"VRM_Choke_{i}", bm, mats["dark_oxide"], col)
        set_smooth_with_bevel(choke, 0.32, 2)
        parts.append(choke)

        bm = bm_box(3.0, 2.6, 0.35, center=(-25.5, py, 3.88))
        ccap = create_mesh_obj(f"VRM_ChokeCap_{i}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(ccap, 0.08, 1)
        parts.append(ccap)

        # Solid-state aluminum polymer capacitor with blue top band
        bm = bm_cylinder(1.55, 4.4, segments=16, axis="Z", center=(-19.5, py, 2.2))
        cap = create_mesh_obj(f"VRM_Cap_{i}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(cap, 0.2, 1)
        parts.append(cap)

        bm = bm_cylinder(1.62, 0.75, segments=16, axis="Z", center=(-19.5, py, 4.1))
        ctop = create_mesh_obj(f"VRM_CapBlue_{i}", bm, mats["blue_accent"], col)
        set_smooth_with_bevel(ctop, 0.14, 1)
        parts.append(ctop)

    # Top row of 5 chokes under upper VRM bank
    for i in range(5):
        px = -13.0 + i * 5.2
        bm = bm_box(3.8, 4.2, 3.6, center=(px, 22.0, 1.8))
        ch = create_mesh_obj(f"VRM_TopChoke_{i}", bm, mats["dark_oxide"], col)
        set_smooth_with_bevel(ch, 0.3, 2)
        parts.append(ch)

    join_objects(parts, "VRMPowerSection_Visual", col, uv_scale=0.08)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Landmark_VRMPowerSection.fbx"))
    return col


# ===========================================================================
# 3. BACK I/O PANEL (x in [-4.5, +4.5], y in [-39, +39], z in [0, 15.0])
# ===========================================================================
def build_back_io_panel(mats):
    col = make_collection("Landmark_BackIOPanel")
    parts = []

    # Sleek Dark-Slate Motherboard-Side I/O Armor Shroud (+X face)
    bm = bm_box(7.8, 77.2, 14.2, center=(0.4, 0, 7.1))
    shroud = create_mesh_obj("IO_ArmorShroud", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(shroud, 0.55, 2)
    parts.append(shroud)

    # Brushed steel decorative top ridge + copper accent bar + cyan LED strip on top/front
    bm = bm_box(5.6, 68.0, 0.9, center=(0.5, 0, 14.35))
    top_bar = create_mesh_obj("IO_TopRidge", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(top_bar, 0.22, 1)
    parts.append(top_bar)

    bm = bm_box(1.0, 58.0, 1.8, center=(4.25, 0, 10.5))
    cstrip = create_mesh_obj("IO_CopperStripe", bm, mats["copper"], col)
    set_smooth_with_bevel(cstrip, 0.18, 1)
    parts.append(cstrip)

    bm = bm_box(0.8, 22.0, 1.1, center=(4.28, 0, 6.2))
    glow = create_mesh_obj("IO_CyanAccent", bm, mats["cyan_glow"], col)
    set_smooth_with_bevel(glow, 0.14, 1)
    parts.append(glow)

    # Brushed Steel Rear Port Shield Plate (-X face)
    bm = bm_box(1.2, 75.5, 13.4, center=(-3.8, 0, 6.9))
    plate = create_mesh_obj("IO_SteelPlate", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(plate, 0.22, 1)
    parts.append(plate)

    # Stacked USB 3.0 (Blue), USB 3.2 (Red), RJ45 Ethernet (Amber/Green LEDs), and 6 Audio Jacks!
    for idx, py in enumerate((-28.0, -18.0, -8.0, 2.0)):
        bm = bm_box(2.2, 7.2, 9.6, center=(-3.5, py, 6.4))
        cage = create_mesh_obj(f"IO_USBCage_{idx}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(cage, 0.16, 1)
        parts.append(cage)
        tongue_mat = mats["blue_accent"] if idx < 2 else mats["red_accent"]
        for pz in (4.2, 8.4):
            bm = bm_box(1.4, 5.2, 1.2, center=(-4.1, py, pz))
            tng = create_mesh_obj(f"IO_USBTongue_{idx}_{pz}", bm, tongue_mat, col)
            set_smooth_with_bevel(tng, 0.08, 1)
            parts.append(tng)

    # RJ45 Ethernet Port + Amber/Green Activity LEDs
    bm = bm_box(2.4, 9.2, 9.8, center=(-3.5, 14.0, 6.6))
    eth = create_mesh_obj("IO_RJ45", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(eth, 0.18, 1)
    parts.append(eth)
    bm = bm_box(0.8, 1.4, 1.4, center=(-4.4, 10.8, 10.2))
    parts.append(create_mesh_obj("IO_EthGreen", bm, mats["green_led"], col))
    bm = bm_box(0.8, 1.4, 1.4, center=(-4.4, 17.2, 10.2))
    parts.append(create_mesh_obj("IO_EthAmber", bm, mats["amber_led"], col))

    # 6 Color-Coded Audio 3.5mm Jacks (2x3 cluster at y=24..34)
    audio_mats = [mats["green_led"], mats["blue_accent"], mats["red_accent"], mats["orange_accent"], mats["slate_dark"], mats["brushed_steel"]]
    k = 0
    for ay in (24.5, 29.5, 34.5):
        for az in (4.6, 9.2):
            bm = bm_cylinder(1.55, 1.8, segments=14, axis="X", center=(-4.0, ay, az))
            jk = create_mesh_obj(f"IO_Audio_{k}", bm, audio_mats[k], col)
            set_smooth_with_bevel(jk, 0.14, 1)
            parts.append(jk)
            k += 1

    join_objects(parts, "BackIOPanel_Visual", col, uv_scale=0.07)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Landmark_BackIOPanel.fbx"))
    return col


# ===========================================================================
# 4. 3.5" HARD DRIVE (x in [-16.25, +16.25], y in [-24.7, +24.0], z in [-4.7, +5.0])
# ===========================================================================
def build_hard_drive_35(mats):
    col = make_collection("Landmark_HardDrive35")
    parts = []

    # Die-cast dark-oxide aluminum lower body chassis
    bm = bm_box(32.0, 47.6, 6.8, center=(0, -0.3, -1.2))
    body = create_mesh_obj("HDD_Chassis", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(body, 0.45, 2)
    parts.append(body)

    # Stamped brushed-steel top cover lid with chamfered rim
    bm = bm_box(30.4, 45.8, 2.2, center=(0, -0.3, 3.5))
    lid = create_mesh_obj("HDD_TopLid", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(lid, 0.38, 2, flat_axis="Z")
    parts.append(lid)

    # Recessed circular platter motor spindle hub boss + concentric copper ring!
    bm = bm_cylinder(11.8, 0.65, segments=32, axis="Z", center=(0, 6.0, 4.7))
    platter_emboss = create_mesh_obj("HDD_PlatterBoss", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(platter_emboss, 0.18, 2, flat_axis="Z")
    parts.append(platter_emboss)

    bm = bm_cylinder(3.4, 0.95, segments=24, axis="Z", center=(0, 6.0, 4.95))
    spindle = create_mesh_obj("HDD_SpindleHub", bm, mats["copper"], col)
    set_smooth_with_bevel(spindle, 0.2, 2)
    parts.append(spindle)

    # Stylized ceramic-white & orange Fixiki Drive Info Label on lower half (y in [-20..-6])
    bm = bm_box(22.0, 14.0, 0.35, center=(0, -13.0, 4.72))
    lbl = create_mesh_obj("HDD_Label", bm, mats["ceramic_white"], col)
    set_smooth_with_bevel(lbl, 0.12, 1)
    parts.append(lbl)

    bm = bm_box(20.0, 3.0, 0.42, center=(0, -8.5, 4.80))
    lbl_bar = create_mesh_obj("HDD_LabelStripe", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(lbl_bar, 0.08, 1)
    parts.append(lbl_bar)

    # 6 Torx lid screws around perimeter
    for sx in (-13.2, 13.2):
        for sy in (-20.0, 0.0, 19.5):
            bm = bm_cylinder(1.05, 0.65, segments=6, axis="Z", center=(sx, sy, 4.75))
            sc = create_mesh_obj(f"HDD_Screw_{sx}_{sy}", bm, mats["dark_oxide"], col)
            set_smooth_with_bevel(sc, 0.12, 1)
            parts.append(sc)

    # Rear SATA Data + Power Connectors (-Y face)
    bm = bm_box(16.0, 2.0, 2.2, center=(-4.0, -24.1, -1.8))
    sata_p = create_mesh_obj("HDD_SATAPower", bm, mats["rubber_grip"], col)
    set_smooth_with_bevel(sata_p, 0.15, 1)
    parts.append(sata_p)

    bm = bm_box(8.5, 2.0, 2.2, center=(9.5, -24.1, -1.8))
    sata_d = create_mesh_obj("HDD_SATAData", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(sata_d, 0.15, 1)
    parts.append(sata_d)

    join_objects(parts, "HardDrive35_Visual", col, uv_scale=0.06)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Landmark_HardDrive35.fbx"))
    return col


clear_scene()
mats = build_palette()
c_gpu = build_gpu_graphics_card(mats)
c_vrm = build_vrm_power_section(mats)
c_io  = build_back_io_panel(mats)
c_hdd = build_hard_drive_35(mats)

sc = make_collection("Studio")
for col_i, loc, rot in [
    (c_gpu, (-10.0,  0.0, 0.0), (0, 0, math.radians(-16))),
    (c_vrm, ( 85.0, -10.0, 0.0), (0, 0, math.radians(-18))),
    (c_io,  (-90.0, -15.0, 0.0), (0, 0, math.radians(-22))),
    (c_hdd, ( 82.0, -68.0, 5.0), (0, 0, math.radians(-24))),
]:
    p = bpy.data.objects.new(col_i.name + "_Prev", None)
    bpy.context.scene.collection.objects.link(p)
    p.location = loc
    p.rotation_euler = rot
    for o in col_i.objects:
        o.parent = p

bm = bm_box(420.0, 320.0, 2.0, center=(0, 0, -1.0))
fl = create_mesh_obj("Studio_Floor", bm, get_mat("M_Floor4B", "#18202B", 0.05, 0.50), sc)
join_objects([fl], "Studio_Floor", sc, uv_scale=0.02)

world = bpy.context.scene.world or bpy.data.worlds.new("StudioWorld")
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

add_light("Key",  (-90.0, -170.0, 140.0), (10.0, -10.0, 18.0), 800000.0, 90.0, "#FFF2DF")
add_light("Fill", (140.0, -140.0,  80.0), (10.0, -10.0, 18.0), 350000.0, 110.0, "#B8DAFF")
add_light("Rim",  (  0.0,  150.0, 110.0), (10.0, -10.0, 18.0), 550000.0, 100.0, "#DDF2FF")

cd = bpy.data.cameras.new("S4BCam")
cd.lens = 40.0
cd.clip_end = 1000.0
cam = bpy.data.objects.new("S4BCam", cd)
cam.location = (8.0, -230.0, 95.0)
cam.rotation_euler = (Vector((4.0, -12.0, 18.0)) - cam.location).to_track_quat("-Z", "Y").to_euler()
link_to_col(cam, sc)
bpy.context.scene.camera = cam

out_png = os.path.join(PREVIEW_DIR, "stage4b_pc_landmarks.png")
scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x = 1440
scene.render.resolution_y = 810
scene.view_settings.view_transform = "AgX"
scene.render.image_settings.file_format = "PNG"
scene.render.filepath = out_png
bpy.ops.render.render(write_still=True)
result = {
    "exported": [
        "Landmark_GPUGraphicsCard.fbx",
        "Landmark_VRMPowerSection.fbx",
        "Landmark_BackIOPanel.fbx",
        "Landmark_HardDrive35.fbx",
    ],
    "preview": out_png,
}
