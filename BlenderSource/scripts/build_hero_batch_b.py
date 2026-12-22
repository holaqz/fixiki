import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

OUT_FBX_DIR = r"D:\fixiki-visuals\Assets\Models\HeroTools"
OUT_BLEND_DIR = r"D:\fixiki-visuals\BlenderSource\HeroTools"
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
    r = int(hex_str[0:2], 16) / 255.0
    g = int(hex_str[2:4], 16) / 255.0
    b = int(hex_str[4:6], 16) / 255.0
    def conv(c):
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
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
        "ceramic_white":  get_mat("M_Hero_CeramicWhite",   "#E9EFF5", metallic=0.04, roughness=0.34),
        "slate_dark":     get_mat("M_Hero_SlateDark",      "#252D38", metallic=0.18, roughness=0.44),
        "rubber_grip":    get_mat("M_Hero_RubberGrip",     "#181C22", metallic=0.00, roughness=0.78),
        "cyan_emissive":  get_mat("M_Hero_CyanGlow",       "#24DCFF", metallic=0.00, roughness=0.20, emission_hex="#24DCFF", emission_strength=2.6),
        "orange_accent":  get_mat("M_Hero_OrangeAccent",   "#F2681A", metallic=0.05, roughness=0.34),
        "blue_accent":    get_mat("M_Hero_BlueAccent",     "#1F6FE5", metallic=0.05, roughness=0.34),
        "yellow_accent":  get_mat("M_Hero_YellowAccent",   "#F5C024", metallic=0.08, roughness=0.36),
        "copper":         get_mat("M_Hero_Copper",         "#DC7A3C", metallic=0.92, roughness=0.28),
        "brass":          get_mat("M_Hero_Brass",          "#DFB145", metallic=0.92, roughness=0.30),
        "brushed_steel":  get_mat("M_Hero_BrushedSteel",   "#C6CFD9", metallic=0.92, roughness=0.26),
        "dark_oxide":     get_mat("M_Hero_DarkOxideMetal", "#3B424D", metallic=0.88, roughness=0.34),
        "tape_vinyl":     get_mat("M_Hero_TapeVinylBlue",  "#185BD6", metallic=0.02, roughness=0.26),
        "kraft_core":     get_mat("M_Hero_KraftCardboard", "#B89060", metallic=0.00, roughness=0.84),
        "flag_banner":    get_mat("M_Hero_FlagBanner",     "#FA841A", metallic=0.02, roughness=0.52, emission_hex="#FA841A", emission_strength=1.2),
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
        angle_rad = math.radians(32.0)
        sharp_edges = [
            e for e in bm.edges
            if len(e.link_faces) == 2 and e.calc_face_angle(0.0) >= angle_rad
        ]
        if sharp_edges:
            try:
                bmesh.ops.bevel(
                    bm, geom=sharp_edges, offset=bevel_width, offset_type="OFFSET",
                    segments=bevel_segs, profile=0.5, affect="EDGES", clamp_overlap=True
                )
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


def bm_lathe(profile_rz, segments=32, axis="Y", cap_start=True, cap_end=True, flute_count=0, flute_amp=0.0, flute_range=None):
    bm = bmesh.new()
    rings = []
    for r, a in profile_rz:
        ring = []
        in_flute = flute_count > 0 and (flute_range is None or (flute_range[0] <= a <= flute_range[1]))
        # Smoothly taper flutes near range ends
        flute_w = 1.0
        if in_flute and flute_range is not None:
            span = flute_range[1] - flute_range[0]
            edge_dist = min(a - flute_range[0], flute_range[1] - a)
            flute_w = min(1.0, edge_dist / max(0.012, span * 0.14))
        for i in range(segments):
            ang = 2.0 * math.pi * i / segments
            rr = r
            if in_flute:
                rr = r + flute_amp * flute_w * math.cos(flute_count * ang)
            c, s = math.cos(ang), math.sin(ang)
            if axis == "Y":
                v = bm.verts.new((rr * c, a, rr * s))
            else:
                v = bm.verts.new((rr * c, rr * s, a))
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
    bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segments,
        radius1=radius, radius2=radius, depth=depth
    )
    if axis == "Y":
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "X"), verts=bm.verts)
    elif axis == "X":
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "Y"), verts=bm.verts)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    return bm


def bm_sphere(rx, ry, rz, segs=24, rings=16, center=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=1.0)
    bmesh.ops.scale(bm, vec=(rx, ry, rz), verts=bm.verts)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    return bm


def join_objects(objs, target_name, col, uv_scale=4.0):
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
    """Export collection so Unity imports EVERY node (1-mesh or multi-mesh) with localRotation=(0,0,0)
    and exact coordinate map Unity(X, Y, Z) = Blender(+X, +Z, +Y)."""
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
                filepath=filepath,
                use_selection=True,
                global_scale=1.0,
                apply_unit_scale=True,
                apply_scale_options="FBX_SCALE_ALL",
                axis_forward="-Z",
                axis_up="Y",
                bake_space_transform=True,
                object_types={"MESH", "EMPTY"},
                mesh_smooth_type="FACE",
                use_tspace=True,
                path_mode="AUTO",
            )
    finally:
        for o, loc in saved_locs:
            o.location = loc
            if o.type == "MESH" and o.data is not None:
                o.data.transform(rot180)
                o.data.update()
        bpy.context.view_layer.update()


# ===========================================================================
# 5 & 6. SCREWDRIVERS (Cross PH = Cobalt Blue, Star Torx = Signal Orange)
# Handle static on root (y in [-0.24, +0.01]);
# SpinShaft separate object pivoted at (0,0,0) (y in [0.005, +0.305]) for Spin_Pivot!
# ===========================================================================
def build_screwdriver(mats, is_star=False):
    label = "Star" if is_star else "Cross"
    accent_mat = mats["orange_accent"] if is_star else mats["blue_accent"]
    badge_mat  = mats["brass"] if is_star else mats["ceramic_white"]
    col = make_collection(f"Tool_Screwdriver_{label}")

    # --- HANDLE (static) ---
    h_parts = []
    # Ergonomic contoured Pixar Kraftform-style fluted core (y in [-0.238, -0.010])
    # Smooth waist before clean stepped hex bolster at y=-0.024 -> zero jagged intersections!
    grip_prof = [
        (0.018, -0.240),
        (0.032, -0.230),
        (0.041, -0.205),
        (0.044, -0.168),
        (0.040, -0.120),
        (0.030, -0.078),  # Finger waist pinch
        (0.031, -0.048),  # Clean neck entering hex bolster
        (0.034, -0.036),
        (0.034, -0.012),
        (0.023,  0.002),
    ]
    bm = bm_lathe(grip_prof, segments=48, axis="Y", flute_count=6, flute_amp=0.0032, flute_range=(-0.212, -0.072))
    core = create_mesh_obj(f"SD_{label}_Core", bm, accent_mat, col)
    set_smooth_with_bevel(core, 0.0)
    h_parts.append(core)

    # 6 sleek soft-touch charcoal rubberized grip pads curving smoothly along handle belly!
    for i in range(6):
        ang = 2.0 * math.pi * (i + 0.5) / 6.0
        # Curved pillow bar following handle profile cleanly in the 6 valleys
        pad_bm = bmesh.new()
        steps = 10
        segs_c = 10
        rings = []
        for s in range(steps + 1):
            t = s / steps
            y = -0.202 + t * 0.112  # y in [-0.202, -0.090]
            # Smoothly track handle belly radius (max ~0.0415 at mid)
            profile_r = 0.039 + 0.004 * math.sin(t * math.pi) - 0.006 * (t ** 2)
            pad_r = 0.0085 * math.sin(t * math.pi) + 0.0025
            ring = []
            for k in range(segs_c):
                a = 2.0 * math.pi * k / segs_c
                px = (pad_r * 1.15) * math.cos(a)
                pz = profile_r + (pad_r * 0.65) * math.sin(a)
                ring.append(pad_bm.verts.new((px, y, pz)))
            rings.append(ring)
        for s in range(steps):
            r0, r1 = rings[s], rings[s + 1]
            for k in range(segs_c):
                nk = (k + 1) % segs_c
                pad_bm.faces.new((r0[k], r0[nk], r1[nk], r1[k]))
        pad_bm.faces.new(list(reversed(rings[0])))
        pad_bm.faces.new(rings[-1])
        bmesh.ops.rotate(pad_bm, cent=(0, 0, 0), matrix=Matrix.Rotation(ang, 3, "Y"), verts=pad_bm.verts)
        bmesh.ops.recalc_face_normals(pad_bm, faces=pad_bm.faces)
        inlay = create_mesh_obj(f"SD_{label}_RubberInlay_{i}", pad_bm, mats["rubber_grip"], col)
        set_smooth_with_bevel(inlay, 0.0)
        h_parts.append(inlay)

    # Clean stepped Hex anti-roll bolster collar (r=0.046 clearly proud of 0.034 neck -> crisp silhouette!)
    bm = bm_cylinder(0.045, 0.026, segments=6, axis="Y", center=(0, -0.025, 0))
    bolster = create_mesh_obj(f"SD_{label}_AntiRollHex", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(bolster, 0.0035, 2)
    h_parts.append(bolster)

    # Matching accent trim ring on front of bolster
    bm = bm_cylinder(0.034, 0.008, segments=24, axis="Y", center=(0, -0.010, 0))
    trim_r = create_mesh_obj(f"SD_{label}_BolsterTrim", bm, accent_mat, col)
    set_smooth_with_bevel(trim_r, 0.002, 2)
    h_parts.append(trim_r)

    bm = bm_cylinder(0.024, 0.016, segments=24, axis="Y", center=(0, 0.000, 0))
    ferrule = create_mesh_obj(f"SD_{label}_Ferrule", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(ferrule, 0.002, 2)
    h_parts.append(ferrule)

    # Pommel end-cap dark recess disc + bold sculpted '+' or 6-point '★' icon!
    bm = bm_cylinder(0.028, 0.008, segments=24, axis="Y", center=(0, -0.239, 0))
    pcap = create_mesh_obj(f"SD_{label}_PommelCap", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(pcap, 0.002, 2)
    h_parts.append(pcap)

    n_arms = 3 if is_star else 2
    for k in range(n_arms):
        ang = math.radians(k * (180.0 / n_arms))
        bm = bm_box(0.036, 0.008, 0.0085, center=(0, 0, 0))
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(ang, 3, "Y"), verts=bm.verts)
        bmesh.ops.translate(bm, vec=(0, -0.244, 0), verts=bm.verts)
        icon = create_mesh_obj(f"SD_{label}_Badge_{k}", bm, badge_mat, col)
        set_smooth_with_bevel(icon, 0.0015, 2)
        h_parts.append(icon)

    join_objects(h_parts, f"Screwdriver_{label}_Grip", col)

    # --- SPINNING SHAFT + MACHINED TIP (mounted under Spin_Pivot at origin!) ---
    s_parts = []
    # Main chrome-vanadium shaft (y in [0.004, 0.238]) with decorative knurl band near grip
    shaft_prof = [
        (0.016, 0.004),
        (0.018, 0.012),
        (0.018, 0.042),  # Finger-twirl collar
        (0.014, 0.050),
        (0.014, 0.232),
        (0.012, 0.242),
    ]
    bm = bm_lathe(shaft_prof, segments=28, axis="Y")
    shaft = create_mesh_obj(f"SD_{label}_Shaft", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(shaft, 0.001, 2)
    s_parts.append(shaft)

    # Magnetic dark-oxide precision bit head (y in [0.238, 0.304])
    bit_core = bm_lathe([
        (0.0135, 0.236),
        (0.0135, 0.258),
        (0.0095, 0.285),
        (0.0045, 0.304),
    ], segments=24, axis="Y")
    core_tip = create_mesh_obj(f"SD_{label}_BitCore", bit_core, mats["dark_oxide"], col)
    set_smooth_with_bevel(core_tip, 0.001, 2)
    s_parts.append(core_tip)

    # Sculpted precision flutes (4-wing Phillips cross OR 6-lobe Torx star!)
    if not is_star:
        # 2 intersecting tapered cross wings = 4 bold Phillips flutes
        for ang_deg in (0.0, 90.0):
            bm = bmesh.new()
            # Build tapered trapezoidal cross blade (wide at y=0.252, tapering to tip at y=0.304)
            v0 = bm.verts.new((-0.028, 0.252, -0.0055))
            v1 = bm.verts.new(( 0.028, 0.252, -0.0055))
            v2 = bm.verts.new(( 0.028, 0.252,  0.0055))
            v3 = bm.verts.new((-0.028, 0.252,  0.0055))
            v4 = bm.verts.new((-0.012, 0.304, -0.0032))
            v5 = bm.verts.new(( 0.012, 0.304, -0.0032))
            v6 = bm.verts.new(( 0.012, 0.304,  0.0032))
            v7 = bm.verts.new((-0.012, 0.304,  0.0032))
            bm.faces.new((v0, v1, v2, v3))
            bm.faces.new((v7, v6, v5, v4))
            bm.faces.new((v0, v4, v5, v1))
            bm.faces.new((v1, v5, v6, v2))
            bm.faces.new((v2, v6, v7, v3))
            bm.faces.new((v3, v7, v4, v0))
            bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(ang_deg), 3, "Y"), verts=bm.verts)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            wing = create_mesh_obj(f"SD_Cross_Wing_{ang_deg}", bm, mats["dark_oxide"], col)
            set_smooth_with_bevel(wing, 0.0014, 2)
            s_parts.append(wing)
    else:
        # 6-lobe Torx star fluted head (true Torx hexalobular silhouette!)
        torx_prof = [
            (0.016, 0.246),
            (0.021, 0.256),
            (0.022, 0.296),
            (0.016, 0.304),
        ]
        bm = bm_lathe(torx_prof, segments=48, axis="Y", flute_count=6, flute_amp=0.0065, flute_range=(0.252, 0.304))
        torx = create_mesh_obj("SD_Star_TorxHead", bm, mats["dark_oxide"], col)
        set_smooth_with_bevel(torx, 0.0)
        s_parts.append(torx)

        # Copper indicator ring on shaft to visually differentiate Star Torx even at tip!
        bm = bm_cylinder(0.0155, 0.010, segments=24, axis="Y", center=(0, 0.224, 0))
        ring = create_mesh_obj("SD_Star_CopperBand", bm, mats["brass"], col)
        set_smooth_with_bevel(ring, 0.0015, 2)
        s_parts.append(ring)

    join_objects(s_parts, f"Screwdriver_{label}_SpinShaft", col)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, f"Tool_Screwdriver_{label}.fbx"))
    return col


# ===========================================================================
# 7. ELECTRICAL TAPE ROLL (VR_Tool_Tape)
# Upright along Blender Z (= Unity Y). Outer dia 0.162m, inner bore 0.076m, height 0.055m.
# ===========================================================================
def build_electrical_tape(mats):
    col = make_collection("Tool_ElectricalTape")
    parts = []

    # True hollow PVC vinyl tape roll with beveled rims + subtle concentric winding ridges!
    # Cross-section revolved around Z: outer wall -> top face (with gentle ridges) -> inner wall -> bottom face
    r_in = 0.0435
    r_out = 0.0815
    hh = 0.0275
    loop_pts = [
        (r_out, -hh + 0.003),
        (r_out,  hh - 0.003),
        (r_out - 0.003, hh),
        (0.070, hh + 0.0005),
        (0.060, hh - 0.0004),
        (0.052, hh + 0.0004),
        (r_in + 0.002, hh),
        (r_in,  hh - 0.002),
        (r_in, -hh + 0.002),
        (r_in + 0.002, -hh),
        (0.052, -hh - 0.0004),
        (0.060, -hh + 0.0004),
        (0.070, -hh - 0.0005),
        (r_out - 0.003, -hh),
        (r_out, -hh + 0.003),  # close loop
    ]
    bm = bm_lathe(loop_pts, segments=48, axis="Z", cap_start=False, cap_end=False)
    roll = create_mesh_obj("Tape_VinylRoll", bm, mats["tape_vinyl"], col)
    set_smooth_with_bevel(roll, 0.0)
    parts.append(roll)

    # Kraft cardboard hollow inner core (slightly proud by 0.8mm so cardboard rim catches light!)
    ch = hh + 0.0012
    cr_in = 0.0365
    cr_out = r_in + 0.0005
    core_pts = [
        (cr_out, -ch + 0.0015),
        (cr_out,  ch - 0.0015),
        (cr_out - 0.0015, ch),
        (cr_in + 0.0015,  ch),
        (cr_in,  ch - 0.0015),
        (cr_in, -ch + 0.0015),
        (cr_in + 0.0015, -ch),
        (cr_out - 0.0015, -ch),
        (cr_out, -ch + 0.0015),
    ]
    bm = bm_lathe(core_pts, segments=40, axis="Z", cap_start=False, cap_end=False)
    core = create_mesh_obj("Tape_CardboardCore", bm, mats["kraft_core"], col)
    set_smooth_with_bevel(core, 0.0)
    parts.append(core)

    # Dark printed tech stripe band inside cardboard bore
    bm = bm_lathe([
        (cr_in - 0.0004, -0.008),
        (cr_in - 0.0004,  0.008),
    ], segments=36, axis="Z", cap_start=False, cap_end=False)
    # Flip normals inward for inside bore band
    bmesh.ops.reverse_faces(bm, faces=bm.faces)
    stripe = create_mesh_obj("Tape_CoreStripe", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(stripe, 0.0)
    parts.append(stripe)

    # Naturally peeling glossy blue PVC tape tail curving smoothly off tangent of roll!
    bm = bmesh.new()
    tail_steps = 12
    tail_thk = 0.0026
    th = hh - 0.0015
    # Start tangent at angle = 0 deg (x=r_out, y=0), peel gently outward into +X/+Y with slight end curl
    prev_ring = None
    for i in range(tail_steps + 1):
        t = i / tail_steps
        # Smooth peeling curve
        cx = r_out + 0.002 + 0.032 * t + 0.012 * (t ** 2)
        cy = 0.004 + 0.042 * t - 0.010 * (t ** 3)
        # Normal perpendicular to curve
        dx = 0.032 + 0.024 * t
        dy = 0.042 - 0.030 * (t ** 2)
        L = math.hypot(dx, dy)
        nx, ny = dy / L, -dx / L
        # Outer & inner thickness vertices at top & bottom Z
        v0 = bm.verts.new((cx + nx * tail_thk * 0.5, cy + ny * tail_thk * 0.5, -th))
        v1 = bm.verts.new((cx + nx * tail_thk * 0.5, cy + ny * tail_thk * 0.5,  th))
        v2 = bm.verts.new((cx - nx * tail_thk * 0.5, cy - ny * tail_thk * 0.5,  th))
        v3 = bm.verts.new((cx - nx * tail_thk * 0.5, cy - ny * tail_thk * 0.5, -th))
        ring = (v0, v1, v2, v3)
        if prev_ring is not None:
            for k in range(4):
                nk = (k + 1) % 4
                bm.faces.new((prev_ring[k], prev_ring[nk], ring[nk], ring[k]))
        else:
            bm.faces.new((v3, v2, v1, v0))
        prev_ring = ring
    bm.faces.new(prev_ring)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    tail = create_mesh_obj("Tape_PeeledTail", bm, mats["tape_vinyl"], col)
    set_smooth_with_bevel(tail, 0.0006, 1)
    parts.append(tail)

    join_objects(parts, "ElectricalTape_Visual", col, uv_scale=6.0)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Tool_ElectricalTape.fbx"))
    return col


# ===========================================================================
# 8. TELEPORT BEACON FLAG (VR_Teleport_Beacon_Flag)
# Upright along Blender Z (= Unity Y). Base at z=0, pole to z=1.18, banner at x in [0.03,0.46], z in [0.85,1.11].
# ===========================================================================
def build_beacon_flag(mats):
    col = make_collection("Tool_BeaconFlag")
    stand_parts = []

    # Heavy chamfered hexagonal magnetic anchor base (z in [0.0, 0.076])
    bm = bm_lathe([
        (0.158, 0.000),
        (0.168, 0.012),
        (0.168, 0.044),
        (0.140, 0.068),
        (0.088, 0.078),
    ], segments=6, axis="Z")
    base = create_mesh_obj("Flag_HexBase", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(base, 0.006, 2)
    stand_parts.append(base)

    # 3 chunky rubber stabilizer bumper feet + yellow safety tabs around base
    for i in range(3):
        ang = math.radians(i * 120.0 + 30.0)
        fx, fy = 0.148 * math.cos(ang), 0.148 * math.sin(ang)
        bm = bm_box(0.056, 0.082, 0.034, center=(0, 0, 0))
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(ang, 3, "Z"), verts=bm.verts)
        bmesh.ops.translate(bm, vec=(fx, fy, 0.018), verts=bm.verts)
        foot = create_mesh_obj(f"Flag_Foot_{i}", bm, mats["rubber_grip"], col)
        set_smooth_with_bevel(foot, 0.005, 2)
        stand_parts.append(foot)

        yx, yy = 0.118 * math.cos(ang + math.radians(60)), 0.118 * math.sin(ang + math.radians(60))
        bm = bm_box(0.032, 0.064, 0.022, center=(0, 0, 0))
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(ang + math.radians(60), 3, "Z"), verts=bm.verts)
        bmesh.ops.translate(bm, vec=(yx, yy, 0.054), verts=bm.verts)
        ytab = create_mesh_obj(f"Flag_YellowTab_{i}", bm, mats["yellow_accent"], col)
        set_smooth_with_bevel(ytab, 0.003, 2)
        stand_parts.append(ytab)

    # Glowing Cyan beacon telemetry ring collar at base of mast
    bm = bm_cylinder(0.068, 0.018, segments=28, axis="Z", center=(0, 0, 0.084))
    glow_collar = create_mesh_obj("Flag_BaseGlow", bm, mats["cyan_emissive"], col)
    set_smooth_with_bevel(glow_collar, 0.003, 2)
    stand_parts.append(glow_collar)

    # Stepped telescoping brushed steel mast (z in [0.085, 1.15])
    mast_prof = [
        (0.048, 0.088),
        (0.044, 0.125),
        (0.030, 0.140),
        (0.030, 0.500),
        (0.036, 0.510),  # Mid locking collar
        (0.036, 0.540),
        (0.024, 0.550),
        (0.024, 1.135),
        (0.030, 1.148),
    ]
    bm = bm_lathe(mast_prof, segments=24, axis="Z")
    mast = create_mesh_obj("Flag_Mast", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(mast, 0.002, 2)
    stand_parts.append(mast)

    # Rubber grip sleeve midway up pole (nice handle where Fixik grabs it!)
    bm = bm_cylinder(0.034, 0.220, segments=24, axis="Z", center=(0, 0, 0.340))
    pole_grip = create_mesh_obj("Flag_PoleGrip", bm, mats["rubber_grip"], col)
    set_smooth_with_bevel(pole_grip, 0.004, 2)
    stand_parts.append(pole_grip)

    # Top copper beacon finial + glowing cyan signal jewel (z in [1.145, 1.23])
    bm = bm_cylinder(0.034, 0.028, segments=20, axis="Z", center=(0, 0, 1.160))
    finial = create_mesh_obj("Flag_TopFinial", bm, mats["copper"], col)
    set_smooth_with_bevel(finial, 0.004, 2)
    stand_parts.append(finial)

    bm = bm_sphere(0.026, 0.026, 0.030, segs=22, rings=14, center=(0, 0, 1.198))
    jewel = create_mesh_obj("Flag_TopBeacon", bm, mats["cyan_emissive"], col)
    set_smooth_with_bevel(jewel, 0.0)
    stand_parts.append(jewel)

    # 3 brass grommet mounting rings clamping pennant onto mast
    for rz in (0.865, 0.980, 1.095):
        bm = bm_cylinder(0.030, 0.016, segments=20, axis="Z", center=(0, 0, rz))
        grom = create_mesh_obj(f"Flag_Ring_{rz}", bm, mats["brass"], col)
        set_smooth_with_bevel(grom, 0.0025, 2)
        stand_parts.append(grom)

    join_objects(stand_parts, "BeaconFlag_Stand", col, uv_scale=2.5)

    # --- SEPARATE WAVING PENNANT BANNER (for VRTeleportBeaconFlag.bannerRenderer!) ---
    # Centered relative to root (0,0,0) at x in [0.024, 0.470], z in [0.85, 1.11]
    bm = bmesh.new()
    nx, nz = 18, 8
    x0, x1 = 0.024, 0.470
    z_mid = 0.980
    thk = 0.012
    front_grid = []
    back_grid = []
    for ix in range(nx + 1):
        u = ix / nx
        x = x0 + (x1 - x0) * u
        # Stylized slightly tapered swallow-pennant height profile
        half_h = 0.132 * (1.0 - 0.24 * u)
        # Gentle heroic Pixar wind wave along Y (amplitude grows smoothly away from pole)
        wave_y = 0.032 * (u ** 1.25) * math.sin(u * math.pi * 1.85)
        # Subtle upward wind lift near tail
        lift_z = 0.014 * (u ** 1.5) * math.cos(u * math.pi * 1.1)
        f_col, b_col = [], []
        for iz in range(nz + 1):
            v = iz / nz
            z = z_mid + lift_z + (v * 2.0 - 1.0) * half_h
            # Slight notch at tail center for iconic tech-pennant silhouette!
            notch_x = x
            if ix == nx:
                center_dist = abs(v - 0.5) * 2.0
                notch_x = x - 0.055 * (1.0 - center_dist)
            f_col.append(bm.verts.new((notch_x, wave_y - thk * 0.5, z)))
            b_col.append(bm.verts.new((notch_x, wave_y + thk * 0.5, z)))
        front_grid.append(f_col)
        back_grid.append(b_col)

    for ix in range(nx):
        for iz in range(nz):
            bm.faces.new((front_grid[ix][iz], front_grid[ix + 1][iz], front_grid[ix + 1][iz + 1], front_grid[ix][iz + 1]))
            bm.faces.new((back_grid[ix][iz], back_grid[ix][iz + 1], back_grid[ix + 1][iz + 1], back_grid[ix + 1][iz]))
    # Stitch outer border edges
    for ix in range(nx):
        bm.faces.new((front_grid[ix][0], back_grid[ix][0], back_grid[ix + 1][0], front_grid[ix + 1][0]))
        bm.faces.new((front_grid[ix][nz], front_grid[ix + 1][nz], back_grid[ix + 1][nz], back_grid[ix][nz]))
    for iz in range(nz):
        bm.faces.new((front_grid[0][iz], front_grid[0][iz + 1], back_grid[0][iz + 1], back_grid[0][iz]))
        bm.faces.new((front_grid[nx][iz], back_grid[nx][iz], back_grid[nx][iz + 1], front_grid[nx][iz + 1]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    banner = create_mesh_obj("BeaconFlag_Banner", bm, mats["flag_banner"], col)
    set_smooth_with_bevel(banner, 0.0)
    join_objects([banner], "BeaconFlag_Banner", col, uv_scale=3.0)

    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Tool_BeaconFlag.fbx"))
    return col


# ===========================================================================
# STUDIO SHOWCASE LAYOUT & EEVEE RENDER
# ===========================================================================
def setup_studio_and_render(cols, out_png):
    offsets = [
        (-0.56,  0.0,  0.18),  # Cross Screwdriver
        (-0.20,  0.0,  0.18),  # Star Screwdriver
        ( 0.16,  0.0,  0.03),  # Electrical Tape
        ( 0.56,  0.08, 0.00),  # Beacon Flag (scaled 0.42 ONLY for showcase comparison)
    ]
    rotations = [
        (math.radians(38), 0, math.radians(-30)),
        (math.radians(38), 0, math.radians(-30)),
        (math.radians(16), 0, math.radians(-22)),
        (0, 0, math.radians(-18)),
    ]
    scales = [
        (1.0, 1.0, 1.0),
        (1.0, 1.0, 1.0),
        (1.0, 1.0, 1.0),
        (0.45, 0.45, 0.45),
    ]
    for col, off, rot, scl in zip(cols, offsets, rotations, scales):
        parent = bpy.data.objects.new(col.name + "_PreviewRoot", None)
        bpy.context.scene.collection.objects.link(parent)
        parent.location = off
        parent.rotation_euler = rot
        parent.scale = scl
        for obj in list(col.objects):
            if obj.parent is None:
                obj.parent = parent

    studio_col = make_collection("Studio")
    bm = bm_box(4.5, 4.5, 0.02, center=(0, 0, -0.01))
    floor = create_mesh_obj("Studio_Floor", bm, get_mat("M_StudioFloor", "#1A202B", 0.05, 0.55), studio_col)
    join_objects([floor], "Studio_Floor", studio_col)

    world = bpy.data.worlds.new("StudioWorld")
    bpy.context.scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.06, 0.08, 0.12, 1.0)
        bg.inputs["Strength"].default_value = 0.85

    def add_area_light(name, loc, target, energy, size, hex_col):
        ldata = bpy.data.lights.new(name, type="AREA")
        ldata.energy = energy
        ldata.size = size
        ldata.color = srgb_to_linear(hex_col)[:3]
        lobj = bpy.data.objects.new(name, ldata)
        lobj.location = loc
        direction = Vector(target) - Vector(loc)
        lobj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        link_to_col(lobj, studio_col)

    add_area_light("KeyLight",  (-1.1, -1.6, 1.5), (0.04, 0.0, 0.22), 115.0, 1.2, "#FFF2DF")
    add_area_light("FillLight", ( 1.5, -1.3, 0.9), (0.04, 0.0, 0.22),  48.0, 1.6, "#C4DEFF")
    add_area_light("RimLight",  ( 0.1,  1.6, 1.2), (0.04, 0.0, 0.22),  95.0, 1.4, "#DDF4FF")

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 42.0
    cam = bpy.data.objects.new("PreviewCam", cam_data)
    cam.location = (0.06, -2.05, 0.65)
    direction = Vector((0.06, 0.0, 0.22)) - cam.location
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    link_to_col(cam, studio_col)
    bpy.context.scene.camera = cam

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1440
    scene.render.resolution_y = 760
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "AgX"
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = out_png
    bpy.ops.render.render(write_still=True)


clear_scene()
mats = build_palette()
c_cross = build_screwdriver(mats, is_star=False)
c_star  = build_screwdriver(mats, is_star=True)
c_tape  = build_electrical_tape(mats)
c_flag  = build_beacon_flag(mats)

preview_png = os.path.join(PREVIEW_DIR, "batch_b_showcase.png")
setup_studio_and_render([c_cross, c_star, c_tape, c_flag], preview_png)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_BLEND_DIR, "HeroTools_BatchB_Showcase.blend"))

stats = {}
for c in (c_cross, c_star, c_tape, c_flag):
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in c.objects if o.type == "MESH")
    stats[c.name] = {"objects": [o.name for o in c.objects], "tris": tris}
result = {"exported": os.listdir(OUT_FBX_DIR), "preview": preview_png, "stats": stats}
print("BATCH_B_DONE:", stats)
