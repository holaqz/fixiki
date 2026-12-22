import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix, Euler

OUT_FBX_DIR = r"D:\fixiki-visuals\Assets\Models\HeroTools"
OUT_BLEND_DIR = r"D:\fixiki-visuals\BlenderSource\HeroTools"
PREVIEW_DIR = r"C:\Users\fairs\.gemini\antigravity\brain\7721dc1e-2ef8-40d4-abfa-14b3a16d4bfa\scratch\previews"
os.makedirs(OUT_FBX_DIR, exist_ok=True)
os.makedirs(OUT_BLEND_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)

# ---------------------------------------------------------------------------
# Coordinate convention (verified for Blender -> Unity FBX):
# Export uses axis_forward='-Z', axis_up='Y', bake_space_transform=True
# Mapping:
#   Blender +X -> Unity +X (Right)
#   Blender +Y -> Unity +Z (Forward / Tool Axis)
#   Blender +Z -> Unity +Y (Up)
# ---------------------------------------------------------------------------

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
        if "Transmission Weight" in bsdf.inputs:
            bsdf.inputs["Transmission Weight"].default_value = 0.65
    if emission_hex and emission_strength > 0.0:
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = srgb_to_linear(emission_hex)
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def build_palette():
    return {
        "ceramic_white":  get_mat("M_Hero_CeramicWhite",   "#E9EFF5", metallic=0.04, roughness=0.34),
        "slate_dark":     get_mat("M_Hero_SlateDark",      "#252D38", metallic=0.18, roughness=0.44),
        "rubber_grip":    get_mat("M_Hero_RubberGrip",     "#181C22", metallic=0.00, roughness=0.78),
        "cyan_accent":    get_mat("M_Hero_CyanAccent",     "#18BFE8", metallic=0.10, roughness=0.30),
        "cyan_emissive":  get_mat("M_Hero_CyanGlow",       "#24DCFF", metallic=0.00, roughness=0.20, emission_hex="#24DCFF", emission_strength=2.6),
        "orange_accent":  get_mat("M_Hero_OrangeAccent",   "#F2681A", metallic=0.05, roughness=0.34),
        "blue_accent":    get_mat("M_Hero_BlueAccent",     "#1F6FE5", metallic=0.05, roughness=0.34),
        "yellow_accent":  get_mat("M_Hero_YellowAccent",   "#F5C024", metallic=0.08, roughness=0.36),
        "copper":         get_mat("M_Hero_Copper",         "#DC7A3C", metallic=0.92, roughness=0.28),
        "brass":          get_mat("M_Hero_Brass",          "#DFB145", metallic=0.92, roughness=0.30),
        "brushed_steel":  get_mat("M_Hero_BrushedSteel",   "#C6CFD9", metallic=0.92, roughness=0.26),
        "chrome_mirror":  get_mat("M_Hero_ChromeMirror",   "#E6EDF5", metallic=0.98, roughness=0.08),
        "dark_oxide":     get_mat("M_Hero_DarkOxideMetal", "#3B424D", metallic=0.88, roughness=0.34),
        "oled_glass":     get_mat("M_Hero_OledGlass",      "#08111A", metallic=0.10, roughness=0.06),
        "clear_canister": get_mat("M_Hero_ClearAcrylic",   "#B8E2F4", metallic=0.02, roughness=0.10, alpha=0.36),
        "bristle_cyan":   get_mat("M_Hero_BristleCyan",    "#6EDAF2", metallic=0.00, roughness=0.62),
        "iron_tip_hot":   get_mat("M_Hero_IronTipHot",     "#D49B6A", metallic=0.90, roughness=0.24),
        "lens_emissive":  get_mat("M_Hero_FlashlightLens", "#FFF5D6", metallic=0.00, roughness=0.12, emission_hex="#FFEFA8", emission_strength=1.8),
        "antenna_orb":    get_mat("M_Hero_AntennaOrb",     "#30E2FF", metallic=0.05, roughness=0.15, emission_hex="#30E2FF", emission_strength=2.5),
        "amber_led":      get_mat("M_Hero_AmberLED",       "#FF9822", metallic=0.00, roughness=0.18, emission_hex="#FF9822", emission_strength=2.4),
        "green_led":      get_mat("M_Hero_GreenLED",       "#2CE870", metallic=0.00, roughness=0.18, emission_hex="#2CE870", emission_strength=2.2),
        "holo_puck":      get_mat("M_Hero_HoloPuck",       "#24AEE8", metallic=0.15, roughness=0.28, emission_hex="#1898D8", emission_strength=0.6),
    }


def make_collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def link_to_col(obj, col):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    col.objects.link(obj)


def set_smooth_with_bevel(obj, bevel_width=0.003, bevel_segs=2, auto_angle_deg=42.0):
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


def apply_modifiers_and_uv(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    uv_layer = bm.loops.layers.uv.verify()
    uv_scale = 4.0
    bm.normal_update()
    for f in bm.faces:
        f.smooth = True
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
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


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


def bm_lathe(profile_rz, segments=32, axis="Y", cap_start=True, cap_end=True):
    """Revolve list of (radius, axial_coord) points around axis ('Y' or 'Z')."""
    bm = bmesh.new()
    rings = []
    for r, a in profile_rz:
        ring = []
        for i in range(segments):
            ang = 2.0 * math.pi * i / segments
            c, s = math.cos(ang), math.sin(ang)
            if axis == "Y":
                v = bm.verts.new((r * c, a, r * s))
            else:
                v = bm.verts.new((r * c, r * s, a))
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


def bm_sphere(rx, ry, rz, segs=32, rings=20, center=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=1.0)
    bmesh.ops.scale(bm, vec=(rx, ry, rz), verts=bm.verts)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    return bm


def bm_rounded_rect_prism(w, h, depth, corner_r, corner_segs=6, axis="Y", center=(0, 0, 0)):
    """Create extruded rounded rectangle centered at center, extruded along axis."""
    bm = bmesh.new()
    hw, hh = w * 0.5 - corner_r, h * 0.5 - corner_r
    pts_2d = []
    corners = [
        (hw, hh, 0.0),
        (-hw, hh, math.pi * 0.5),
        (-hw, -hh, math.pi),
        (hw, -hh, math.pi * 1.5),
    ]
    for cx, cy, a0 in corners:
        for s in range(corner_segs + 1):
            ang = a0 + (math.pi * 0.5) * (s / corner_segs)
            pts_2d.append((cx + corner_r * math.cos(ang), cy + corner_r * math.sin(ang)))
    hd = depth * 0.5
    front_v, back_v = [], []
    for px, py in pts_2d:
        if axis == "Y":
            front_v.append(bm.verts.new((px, -hd, py)))
            back_v.append(bm.verts.new((px, hd, py)))
        else:
            front_v.append(bm.verts.new((px, py, -hd)))
            back_v.append(bm.verts.new((px, py, hd)))
    n = len(pts_2d)
    for i in range(n):
        ni = (i + 1) % n
        bm.faces.new((front_v[i], front_v[ni], back_v[ni], back_v[i]))
    bm.faces.new(list(reversed(front_v)))
    bm.faces.new(back_v)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def join_objects(objs, target_name, col):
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
    uv_scale = 4.0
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
# 1. POMOGATOR DRONE (VR_Pomogator_Drone)
# Front faces Blender -Y (= Unity -Z). Up is Blender +Z (= Unity +Y).
# Screen_Canvas sits at Unity (0, 0, -0.122) => Blender (0, -0.122, 0), size 0.187x0.102
# Antenna_Tip sits at Unity (0, 0.22, 0) => Blender (0, 0, 0.22)
# ===========================================================================
def build_pomogator(mats):
    col = make_collection("Pomogator_Drone")
    body_parts = []

    # Main Pixar rounded squircle shell (sculpted egg-pod)
    bm = bm_sphere(0.128, 0.104, 0.116, segs=40, rings=26, center=(0, 0.008, 0.002))
    # Subtle squircle puffing + slightly flattened chin & crown for charming Fixiki silhouette
    for v in bm.verts:
        nx = v.co.x / 0.128
        ny = (v.co.y - 0.008) / 0.104
        nz = (v.co.z - 0.002) / 0.116
        # Soft superellipsoid fullness on sides
        blend = 1.0 + 0.08 * (1.0 - min(1.0, abs(nz)))
        v.co.x *= blend
        if v.co.y < -0.06:
            # Slightly flatten front face behind visor bezel
            v.co.y = -0.06 + (v.co.y + 0.06) * 0.72
    shell = create_mesh_obj("Pomo_Shell", bm, mats["ceramic_white"], col)
    set_smooth_with_bevel(shell, 0.0)
    body_parts.append(shell)

    # Dark slate equatorial chassis band wrapping the waist
    bm = bm_sphere(0.132, 0.108, 0.022, segs=40, rings=12, center=(0, 0.008, -0.006))
    band = create_mesh_obj("Pomo_WaistBand", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(band, 0.0)
    body_parts.append(band)

    # Copper accent trim collar around upper crown
    bm = bm_cylinder(0.068, 0.012, segments=32, axis="Z", center=(0, 0.008, 0.110))
    crown_ring = create_mesh_obj("Pomo_CrownRing", bm, mats["copper"], col)
    set_smooth_with_bevel(crown_ring, 0.0025, 2)
    body_parts.append(crown_ring)

    # Top recessed service plate + 4 micro hex bolts
    bm = bm_cylinder(0.056, 0.010, segments=28, axis="Z", center=(0, 0.008, 0.115))
    crown_cap = create_mesh_obj("Pomo_CrownCap", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(crown_cap, 0.002, 2)
    body_parts.append(crown_cap)

    for a_deg in (45, 135, 225, 315):
        ang = math.radians(a_deg)
        bx, by = 0.042 * math.cos(ang), 0.008 + 0.042 * math.sin(ang)
        bm = bm_cylinder(0.0055, 0.006, segments=6, axis="Z", center=(bx, by, 0.121))
        bolt = create_mesh_obj(f"Pomo_Bolt_{a_deg}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(bolt, 0.001, 1)
        body_parts.append(bolt)

    # Front OLED Visor Hood (beveled rounded frame around Screen_Canvas at y=-0.122)
    # Outer bezel sits around y=-0.097 (front face at -0.115)
    bm = bm_rounded_rect_prism(0.208, 0.128, 0.036, 0.030, 8, axis="Y", center=(0, -0.097, 0.002))
    hood = create_mesh_obj("Pomo_VisorHood", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(hood, 0.006, 3)
    body_parts.append(hood)

    # Electric Cyan visor rim accent frame (front face at y=-0.1165, strictly BEHIND dark OLED glass!)
    bm = bm_rounded_rect_prism(0.196, 0.116, 0.015, 0.025, 8, axis="Y", center=(0, -0.109, 0.002))
    rim = create_mesh_obj("Pomo_VisorCyanRim", bm, mats["cyan_emissive"], col)
    set_smooth_with_bevel(rim, 0.002, 2)
    body_parts.append(rim)

    # Glossy dark OLED screen plate (front face at y=-0.1190, 2.5mm proud of cyan rim -> ZERO Z-fighting, 3mm behind Screen_Canvas at -0.122!)
    bm = bm_rounded_rect_prism(0.184, 0.104, 0.014, 0.020, 8, axis="Y", center=(0, -0.112, 0.002))
    screen = create_mesh_obj("Pomo_VisorGlass", bm, mats["oled_glass"], col)
    set_smooth_with_bevel(screen, 0.0018, 2)
    body_parts.append(screen)

    # Cute Pixar "cheek" copper vent studs beside the visor
    for side in (-1, 1):
        bm = bm_cylinder(0.016, 0.024, segments=20, axis="X", center=(side * 0.118, -0.038, -0.028))
        stud = create_mesh_obj(f"Pomo_CheekStud_{side}", bm, mats["orange_accent"], col)
        set_smooth_with_bevel(stud, 0.003, 2)
        body_parts.append(stud)

        bm = bm_cylinder(0.009, 0.028, segments=16, axis="X", center=(side * 0.120, -0.038, -0.028))
        stud_in = create_mesh_obj(f"Pomo_CheekCore_{side}", bm, mats["brass"], col)
        set_smooth_with_bevel(stud_in, 0.0015, 2)
        body_parts.append(stud_in)

    # Bottom chin tool-emitter nozzle (aimed forward-down toward Launch_Point (0,-0.22,-0.06))
    bm = bm_lathe([
        (0.036, -0.020),
        (0.038, -0.004),
        (0.030,  0.016),
        (0.024,  0.024),
        (0.018,  0.024),
        (0.018,  0.010),
    ], segments=24, axis="Y", cap_start=True, cap_end=False)
    chin_nozzle = create_mesh_obj(
        "Pomo_EmitterNozzle", bm, mats["slate_dark"], col,
        location=(0, -0.088, -0.082), rotation=(math.radians(24), 0, math.radians(180))
    )
    set_smooth_with_bevel(chin_nozzle, 0.0015, 2)
    body_parts.append(chin_nozzle)

    bm = bm_cylinder(0.020, 0.006, segments=24, axis="Y", center=(0, -0.106, -0.090))
    chin_glow = create_mesh_obj("Pomo_EmitterRing", bm, mats["cyan_emissive"], col)
    set_smooth_with_bevel(chin_glow, 0.001, 1)
    body_parts.append(chin_glow)

    # Rear Fixiki Mini-Backpack Battery Pack (+Y in Blender = +Z rear in Unity)
    bm = bm_rounded_rect_prism(0.118, 0.118, 0.048, 0.020, 6, axis="Y", center=(0, 0.104, 0.004))
    pack = create_mesh_obj("Pomo_Backpack", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(pack, 0.005, 2)
    body_parts.append(pack)

    # Dual vertical copper power cells on backpack + amber status bar
    for side in (-1, 1):
        bm = bm_cylinder(0.018, 0.078, segments=20, axis="Z", center=(side * 0.030, 0.124, 0.004))
        cell = create_mesh_obj(f"Pomo_Cell_{side}", bm, mats["copper"], col)
        set_smooth_with_bevel(cell, 0.003, 2)
        body_parts.append(cell)
        for cap_z in (-0.038, 0.046):
            bm = bm_cylinder(0.020, 0.010, segments=20, axis="Z", center=(side * 0.030, 0.124, cap_z))
            ccap = create_mesh_obj(f"Pomo_CellCap_{side}_{cap_z}", bm, mats["brushed_steel"], col)
            set_smooth_with_bevel(ccap, 0.002, 2)
            body_parts.append(ccap)

    bm = bm_box(0.042, 0.010, 0.010, center=(0, 0.130, 0.052))
    rear_led = create_mesh_obj("Pomo_RearAmberLED", bm, mats["amber_led"], col)
    set_smooth_with_bevel(rear_led, 0.002, 2)
    body_parts.append(rear_led)

    # Antenna socket + helical spring stalk (stops cleanly at z=0.194 where Antenna_Orb starts)
    bm = bm_lathe([
        (0.022, 0.116),
        (0.020, 0.128),
        (0.012, 0.134),
        (0.008, 0.196),
    ], segments=20, axis="Z")
    stalk = create_mesh_obj("Pomo_AntennaStalk", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(stalk, 0.001, 2)
    body_parts.append(stalk)

    # 3 copper spring rings around antenna stalk
    for rz in (0.145, 0.160, 0.175):
        bm = bm_cylinder(0.013, 0.006, segments=20, axis="Z", center=(0, 0, rz))
        ring = create_mesh_obj(f"Pomo_AntRing_{rz}", bm, mats["copper"], col)
        set_smooth_with_bevel(ring, 0.0015, 2)
        body_parts.append(ring)

    # Shoulder ball joints for the two hover-thruster wings
    for side in (-1, 1):
        bm = bm_sphere(0.022, 0.022, 0.022, segs=20, rings=14, center=(side * 0.128, 0.008, 0.018))
        joint = create_mesh_obj(f"Pomo_WingJoint_{side}", bm, mats["copper"], col)
        set_smooth_with_bevel(joint, 0.0)
        body_parts.append(joint)

    body_mesh = join_objects(body_parts, "Pomogator_Body", col)

    # Separate Antenna_Orb sub-mesh (centered at its own pivot (0, 0, 0.22) so VRPomogator can pulse its material!)
    ant_parts = []
    bm = bm_sphere(0.025, 0.025, 0.025, segs=28, rings=18, center=(0, 0, 0))
    orb = create_mesh_obj("Pomo_OrbCore", bm, mats["antenna_orb"], col)
    set_smooth_with_bevel(orb, 0.0)
    ant_parts.append(orb)
    orb_obj = join_objects(ant_parts, "Pomogator_AntennaOrb", col)
    orb_obj.location = (0.0, 0.0, 0.220)

    # Separate Left & Right Articulated Hover-Thruster Wing Pods (so runtime script can bob/tilt them!)
    for side_name, sx in (("Pomogator_WingLeft", -1.0), ("Pomogator_WingRight", 1.0)):
        w_parts = []
        # Arm strut connecting shoulder joint (local 0,0,0) to outer aero-duct
        bm = bm_cylinder(0.011, 0.036, segments=16, axis="X", center=(sx * 0.016, 0, 0))
        strut = create_mesh_obj(f"{side_name}_Strut", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(strut, 0.002, 2)
        w_parts.append(strut)

        # Chunky Pixar aerodynamic wing shroud
        bm = bm_rounded_rect_prism(0.038, 0.092, 0.088, 0.014, 6, axis="Y", center=(sx * 0.038, 0.004, -0.006))
        shroud = create_mesh_obj(f"{side_name}_Shroud", bm, mats["ceramic_white"], col)
        set_smooth_with_bevel(shroud, 0.005, 2)
        w_parts.append(shroud)

        # Orange racing stripe fin on outer wing face
        bm = bm_rounded_rect_prism(0.010, 0.056, 0.062, 0.004, 4, axis="Y", center=(sx * 0.057, 0.008, 0.002))
        fin = create_mesh_obj(f"{side_name}_AccentFin", bm, mats["orange_accent"], col)
        set_smooth_with_bevel(fin, 0.002, 2)
        w_parts.append(fin)

        # Lower circular hover-thruster nozzle + glowing cyan ring
        bm = bm_lathe([
            (0.022, -0.044),
            (0.026, -0.056),
            (0.020, -0.064),
            (0.015, -0.064),
            (0.015, -0.048),
        ], segments=24, axis="Z", cap_start=True, cap_end=False)
        noz = create_mesh_obj(f"{side_name}_Thruster", bm, mats["slate_dark"], col, location=(sx * 0.038, 0.004, 0))
        set_smooth_with_bevel(noz, 0.0015, 2)
        w_parts.append(noz)

        bm = bm_cylinder(0.016, 0.006, segments=20, axis="Z", center=(sx * 0.038, 0.004, -0.062))
        glow = create_mesh_obj(f"{side_name}_Glow", bm, mats["cyan_emissive"], col)
        set_smooth_with_bevel(glow, 0.001, 1)
        w_parts.append(glow)

        wing_obj = join_objects(w_parts, side_name, col)
        wing_obj.location = (sx * 0.130, 0.008, 0.018)

    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Pomogator_Drone.fbx"))

    # Also build sleek Radial Menu Holo-Puck mesh (replaces flat Unity cylinder on Radial_Slot_*/Disc)
    puck_col = make_collection("Pomogator_SlotDisc")
    p_parts = []
    # Unit-scaled disc oriented along Unity Y (so existing Disc rot=(90,0,0) & scl=(0.16,0.015,0.16) or reset scl=(1,1,1) works)
    # Build at real-world size: radius 0.082m, thickness 0.018m, facing Blender -Y (Unity -Z)
    bm = bm_lathe([
        (0.068, -0.009),
        (0.082, -0.004),
        (0.082,  0.004),
        (0.068,  0.009),
    ], segments=8, axis="Y", cap_start=True, cap_end=True)
    puck = create_mesh_obj("SlotPuck_Main", bm, mats["holo_puck"], puck_col)
    set_smooth_with_bevel(puck, 0.002, 2)
    p_parts.append(puck)
    join_objects(p_parts, "Pomogator_SlotPuck", puck_col)
    export_collection_fbx(puck_col, os.path.join(OUT_FBX_DIR, "Pomogator_SlotPuck.fbx"))
    return col


# ===========================================================================
# 2. SOLDERING IRON (VR_Tool_SolderingIron)
# Axis along Blender +Y (= Unity +Z). Grip centered at (0,0,0), Tip at y=+0.445.
# ===========================================================================
def build_soldering_iron(mats):
    col = make_collection("Tool_SolderingIron")
    body_parts = []

    # Ergonomic contoured main handle (Orange workshop body, y in [-0.125, +0.128])
    grip_profile = [
        (0.015, -0.128),
        (0.022, -0.118),
        (0.027, -0.085),
        (0.029, -0.030),
        (0.026,  0.030),
        (0.028,  0.085),
        (0.035,  0.112),  # Flared safety heat-guard flange!
        (0.036,  0.124),
        (0.024,  0.132),
    ]
    bm = bm_lathe(grip_profile, segments=32, axis="Y")
    handle = create_mesh_obj("Iron_HandleShell", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(handle, 0.0015, 2)
    body_parts.append(handle)

    # Soft-touch rubberized ribbed finger grip sleeve (y in [-0.075, +0.085])
    rubber_profile = [
        (0.0285, -0.075),
        (0.0310, -0.065),
        (0.0305, -0.030),
        (0.0282,  0.030),
        (0.0302,  0.078),
        (0.0285,  0.088),
    ]
    bm = bm_lathe(rubber_profile, segments=32, axis="Y")
    rubber = create_mesh_obj("Iron_RubberSleeve", bm, mats["rubber_grip"], col)
    set_smooth_with_bevel(rubber, 0.0015, 2)
    body_parts.append(rubber)

    # Tactile grip rings along rubber sleeve
    for ry in (-0.052, -0.028, -0.004, 0.020, 0.044, 0.068):
        bm = bm_cylinder(0.0318, 0.007, segments=28, axis="Y", center=(0, ry, 0))
        rib = create_mesh_obj(f"Iron_Rib_{ry}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(rib, 0.0015, 2)
        body_parts.append(rib)

    # Rear flexible rubber cord strain-relief boot (y in [-0.175, -0.125])
    boot_prof = [
        (0.007, -0.178),
        (0.009, -0.165),
        (0.008, -0.158),
        (0.011, -0.150),
        (0.010, -0.143),
        (0.014, -0.135),
        (0.016, -0.124),
    ]
    bm = bm_lathe(boot_prof, segments=20, axis="Y")
    boot = create_mesh_obj("Iron_StrainRelief", bm, mats["rubber_grip"], col)
    set_smooth_with_bevel(boot, 0.001, 2)
    body_parts.append(boot)

    # Recessed temperature control dial + glowing power LED on top (+Z) of handle
    bm = bm_cylinder(0.012, 0.010, segments=16, axis="Z", center=(0, -0.040, 0.028))
    dial = create_mesh_obj("Iron_TempDial", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(dial, 0.0018, 2)
    body_parts.append(dial)

    bm = bm_cylinder(0.0055, 0.008, segments=16, axis="Z", center=(0, 0.088, 0.029))
    led_ring = create_mesh_obj("Iron_LedBezel", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(led_ring, 0.001, 1)
    body_parts.append(led_ring)

    bm = bm_sphere(0.0042, 0.0042, 0.0032, segs=14, rings=10, center=(0, 0.088, 0.033))
    led = create_mesh_obj("Iron_PowerLED", bm, mats["green_led"], col)
    set_smooth_with_bevel(led, 0.0)
    body_parts.append(led)

    # Brass hex coupling nut at base of heater barrel (y in [0.130, 0.155])
    bm = bm_cylinder(0.023, 0.026, segments=6, axis="Y", center=(0, 0.143, 0))
    hex_nut = create_mesh_obj("Iron_BrassHexNut", bm, mats["brass"], col)
    set_smooth_with_bevel(hex_nut, 0.002, 2)
    body_parts.append(hex_nut)

    # Brushed steel heater barrel (y in [0.154, 0.376])
    barrel_prof = [
        (0.0175, 0.154),
        (0.0170, 0.200),
        (0.0155, 0.206),
        (0.0150, 0.338),
        (0.0175, 0.344),
        (0.0175, 0.362),
        (0.0135, 0.376),
    ]
    bm = bm_lathe(barrel_prof, segments=28, axis="Y")
    barrel = create_mesh_obj("Iron_HeaterBarrel", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(barrel, 0.001, 2)
    body_parts.append(barrel)

    # Sculpted dark ventilation slots / copper heat-sink fins along barrel
    for vy in (0.185, 0.225, 0.248, 0.271, 0.294):
        bm = bm_cylinder(0.0168, 0.008, segments=24, axis="Y", center=(0, vy, 0))
        vring = create_mesh_obj(f"Iron_VentRing_{vy}", bm, mats["dark_oxide"], col)
        set_smooth_with_bevel(vring, 0.0012, 2)
        body_parts.append(vring)

    # Copper accent heat-band near tip collar
    bm = bm_cylinder(0.0182, 0.012, segments=24, axis="Y", center=(0, 0.353, 0))
    cband = create_mesh_obj("Iron_CopperBand", bm, mats["copper"], col)
    set_smooth_with_bevel(cband, 0.0015, 2)
    body_parts.append(cband)

    join_objects(body_parts, "SolderingIron_Body", col)

    # Separate Iron_Hot_Tip sub-mesh (pivoted at y=0.42 matching Unity Iron_Hot_Tip!)
    tip_prof = [
        (0.0125, -0.048),
        (0.0120, -0.032),
        (0.0105, -0.010),
        (0.0068,  0.016),
        (0.0022,  0.036),
        (0.0005,  0.042),
    ]
    bm = bm_lathe(tip_prof, segments=24, axis="Y", cap_start=True, cap_end=True)
    tip_obj = create_mesh_obj("SolderingIron_HotTip", bm, mats["iron_tip_hot"], col)
    set_smooth_with_bevel(tip_obj, 0.0)
    tip_obj = join_objects([tip_obj], "SolderingIron_HotTip", col)
    tip_obj.location = (0.0, 0.420, 0.0)

    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Tool_SolderingIron.fbx"))
    return col


# ===========================================================================
# 3. VACUUM BRUSH (VR_Tool_VacuumBrush)
# Axis along Blender +Y (= Unity +Z). Handle at (0,0,0), Motor at (0, 0.14, 0.03),
# Nozzle at (0, 0.28, 0.01), Bristles at (0, 0.35, -0.02), Nozzle_Trigger at (0, 0.36, 0).
# ===========================================================================
def build_vacuum_brush(mats):
    col = make_collection("Tool_VacuumBrush")
    parts = []

    # Sculpted ergonomic wand handle (y in [-0.11, +0.085])
    handle_prof = [
        (0.022, -0.115),
        (0.029, -0.100),
        (0.031, -0.040),
        (0.029,  0.035),
        (0.033,  0.085),
    ]
    bm = bm_lathe(handle_prof, segments=28, axis="Y")
    # Slight ergonomic oval cross-section (taller in Z than X)
    for v in bm.verts:
        v.co.x *= 0.90
        v.co.z *= 1.06
    handle = create_mesh_obj("Vac_Handle", bm, mats["rubber_grip"], col)
    set_smooth_with_bevel(handle, 0.002, 2)
    parts.append(handle)

    # Rear battery cap + cyan charge indicator bar
    bm = bm_cylinder(0.030, 0.018, segments=24, axis="Y", center=(0, -0.116, 0))
    bcap = create_mesh_obj("Vac_RearCap", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(bcap, 0.003, 2)
    parts.append(bcap)

    # Top thumb trigger button on handle
    bm = bm_rounded_rect_prism(0.022, 0.014, 0.044, 0.005, 4, axis="Y", center=(0, 0.028, 0.031))
    trig = create_mesh_obj("Vac_TriggerBtn", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(trig, 0.0025, 2)
    parts.append(trig)

    # Rounded Pixar Cobalt-Blue Cyclone Motor Shroud (centered around y=0.125, z=0.024)
    motor_prof = [
        (0.036, 0.068),
        (0.056, 0.082),
        (0.060, 0.125),
        (0.058, 0.168),
        (0.048, 0.180),
    ]
    bm = bm_lathe(motor_prof, segments=32, axis="Y")
    bmesh.ops.translate(bm, vec=(0, 0, 0.022), verts=bm.verts)
    motor = create_mesh_obj("Vac_MotorBody", bm, mats["blue_accent"], col)
    set_smooth_with_bevel(motor, 0.0025, 2)
    parts.append(motor)

    # Side exhaust vent louver strips on motor housing
    for side in (-1, 1):
        for vy in (0.095, 0.115, 0.135, 0.155):
            bm = bm_box(0.008, 0.010, 0.044, center=(side * 0.059, vy, 0.022))
            louver = create_mesh_obj(f"Vac_Louver_{side}_{vy}", bm, mats["slate_dark"], col)
            set_smooth_with_bevel(louver, 0.0018, 2)
            parts.append(louver)

    # Glowing Cyan power collar ring between motor and cyclone canister
    bm = bm_cylinder(0.056, 0.012, segments=32, axis="Y", center=(0, 0.178, 0.022))
    glow_ring = create_mesh_obj("Vac_CyanCollar", bm, mats["cyan_emissive"], col)
    set_smooth_with_bevel(glow_ring, 0.002, 2)
    parts.append(glow_ring)

    # Inner Copper/Brushed-Steel HEPA Cyclone Filter Cone (visible inside clear dust cup!)
    hepa_prof = [
        (0.034, 0.182),
        (0.028, 0.215),
        (0.022, 0.242),
        (0.016, 0.252),
    ]
    bm = bm_lathe(hepa_prof, segments=20, axis="Y")
    bmesh.ops.translate(bm, vec=(0, 0, 0.020), verts=bm.verts)
    hepa = create_mesh_obj("Vac_InnerFilter", bm, mats["copper"], col)
    set_smooth_with_bevel(hepa, 0.001, 2)
    parts.append(hepa)

    # Translucent Tinted Cyclone Dust Canister (y in [0.184, 0.262])
    cup_prof = [
        (0.054, 0.184),
        (0.052, 0.236),
        (0.044, 0.258),
        (0.036, 0.266),
    ]
    bm = bm_lathe(cup_prof, segments=32, axis="Y")
    bmesh.ops.translate(bm, vec=(0, 0, 0.020), verts=bm.verts)
    cup = create_mesh_obj("Vac_DustCanister", bm, mats["clear_canister"], col)
    set_smooth_with_bevel(cup, 0.002, 2)
    parts.append(cup)

    # Brushed steel clamp ring at front of canister
    bm = bm_cylinder(0.040, 0.012, segments=28, axis="Y", center=(0, 0.266, 0.018))
    clamp = create_mesh_obj("Vac_NozzleCollar", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(clamp, 0.002, 2)
    parts.append(clamp)

    # Lofted Tapered Flat-Wide Suction Nozzle (y from 0.268 to 0.352, curving slightly down to z=-0.005)
    bm = bmesh.new()
    segs = 28
    # (y, z_center, rx, rz)
    loft = [
        (0.268,  0.018, 0.034, 0.030),
        (0.295,  0.014, 0.042, 0.024),
        (0.325,  0.006, 0.052, 0.020),
        (0.352, -0.002, 0.056, 0.018),
        (0.352, -0.002, 0.048, 0.012),  # inner lip
        (0.322,  0.006, 0.042, 0.014),
    ]
    rings = []
    for y, zc, rx, rz in loft:
        ring = []
        for i in range(segs):
            a = 2.0 * math.pi * i / segs
            ring.append(bm.verts.new((rx * math.cos(a), y, zc + rz * math.sin(a))))
        rings.append(ring)
    for k in range(len(rings) - 1):
        r0, r1 = rings[k], rings[k + 1]
        for i in range(segs):
            ni = (i + 1) % segs
            bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    nozzle = create_mesh_obj("Vac_SuctionNozzle", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(nozzle, 0.0015, 2)
    parts.append(nozzle)

    # Stylized Multi-Tuft Brush Bristle Skirt along nozzle mouth (y in [0.348, 0.376], z around -0.015)
    tuft_count = 14
    for i in range(tuft_count):
        ang = 2.0 * math.pi * i / tuft_count
        tx = 0.050 * math.cos(ang)
        tz = -0.003 + 0.016 * math.sin(ang)
        # Sculpted tapered bristle tuft
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=8, radius1=0.0075, radius2=0.0045, depth=0.032)
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "X"), verts=bm.verts)
        # Slight outward flare
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(-8 * math.cos(ang)), 3, "Z"), verts=bm.verts)
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(12), 3, "X"), verts=bm.verts)
        bmesh.ops.translate(bm, vec=(tx, 0.362, tz - 0.006), verts=bm.verts)
        tuft = create_mesh_obj(f"Vac_Bristle_{i}", bm, mats["bristle_cyan"], col)
        set_smooth_with_bevel(tuft, 0.001, 1)
        parts.append(tuft)

    # Top ceramic-white branding saddle over motor
    bm = bm_rounded_rect_prism(0.052, 0.018, 0.078, 0.008, 4, axis="Y", center=(0, 0.126, 0.080))
    saddle = create_mesh_obj("Vac_TopBadge", bm, mats["ceramic_white"], col)
    set_smooth_with_bevel(saddle, 0.003, 2)
    parts.append(saddle)

    join_objects(parts, "VacuumBrush_Visual", col)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Tool_VacuumBrush.fbx"))
    return col


# ===========================================================================
# 4. TACTICAL WORKSHOP FLASHLIGHT (VR_Tool_Flashlight)
# Axis along Blender +Y (= Unity +Z).
# Handle y in [-0.21, +0.09], Head y in [+0.09, +0.195], Lens at y=+0.192, SpotLight at +0.22.
# ===========================================================================
def build_flashlight(mats):
    col = make_collection("Tool_Flashlight")
    body_parts = []

    # Main machined slate-aluminum torch body (y in [-0.205, +0.198])
    torch_prof = [
        (0.030, -0.208),
        (0.040, -0.198),
        (0.042, -0.165),
        (0.038, -0.158),
        (0.038,  0.070),
        (0.045,  0.084),
        (0.056,  0.102),
        (0.066,  0.128),
        (0.068,  0.184),
        (0.064,  0.198),  # Front protective bezel lip
        (0.056,  0.198),
        (0.054,  0.186),  # Recess for lens
    ]
    bm = bm_lathe(torch_prof, segments=36, axis="Y", cap_start=True, cap_end=False)
    body = create_mesh_obj("Flash_MainBody", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(body, 0.0018, 2)
    body_parts.append(body)

    # Knurled soft-touch rubber grip sleeve around barrel (y in [-0.145, +0.042])
    bm = bm_cylinder(0.0405, 0.180, segments=32, axis="Y", center=(0, -0.052, 0))
    grip = create_mesh_obj("Flash_RubberGrip", bm, mats["rubber_grip"], col)
    set_smooth_with_bevel(grip, 0.0025, 2)
    body_parts.append(grip)

    # Chunky longitudinal rubber grip ribs (8 around circumference)
    for i in range(8):
        ang = 2.0 * math.pi * i / 8
        rx = 0.0405 * math.cos(ang)
        rz = 0.0405 * math.sin(ang)
        bm = bm_box(0.007, 0.155, 0.007, center=(0, 0, 0))
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(ang, 3, "Y"), verts=bm.verts)
        bmesh.ops.translate(bm, vec=(rx, -0.052, rz), verts=bm.verts)
        rib = create_mesh_obj(f"Flash_GripRib_{i}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(rib, 0.0015, 2)
        body_parts.append(rib)

    # Hexagonal anti-roll collar + Safety Yellow accent band near neck
    bm = bm_cylinder(0.047, 0.018, segments=6, axis="Y", center=(0, 0.064, 0))
    antiroll = create_mesh_obj("Flash_AntiRollHex", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(antiroll, 0.0025, 2)
    body_parts.append(antiroll)

    bm = bm_cylinder(0.0688, 0.014, segments=36, axis="Y", center=(0, 0.172, 0))
    yband = create_mesh_obj("Flash_YellowRing", bm, mats["yellow_accent"], col)
    set_smooth_with_bevel(yband, 0.002, 2)
    body_parts.append(yband)

    # Machined aluminum heat-dissipation cooling fins on flared head
    for fy in (0.118, 0.132, 0.146, 0.160):
        r_fin = 0.063 + (fy - 0.118) * 0.14
        bm = bm_cylinder(r_fin, 0.006, segments=36, axis="Y", center=(0, fy, 0))
        fin = create_mesh_obj(f"Flash_CoolFin_{fy}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(fin, 0.0012, 2)
        body_parts.append(fin)

    # Tactical thumb click-switch button on top (+Z) of neck
    bm = bm_rounded_rect_prism(0.022, 0.014, 0.032, 0.006, 4, axis="Y", center=(0, 0.064, 0.045))
    sw_base = create_mesh_obj("Flash_SwitchHousing", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(sw_base, 0.002, 2)
    body_parts.append(sw_base)

    bm = bm_cylinder(0.0085, 0.010, segments=18, axis="Z", center=(0, 0.064, 0.052))
    sw_btn = create_mesh_obj("Flash_SwitchBtn", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(sw_btn, 0.002, 2)
    body_parts.append(sw_btn)

    # Rear brushed-steel tail-cap ring (cleanly proud at r=0.044 over r=0.041 body -> zero Z-fighting!)
    bm = bm_cylinder(0.044, 0.014, segments=32, axis="Y", center=(0, -0.182, 0))
    tcap = create_mesh_obj("Flash_TailRing", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(tcap, 0.0025, 2)
    body_parts.append(tcap)

    bm = bm_cylinder(0.020, 0.010, segments=20, axis="Y", center=(0, -0.209, 0))
    tbtn = create_mesh_obj("Flash_TailBtn", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(tbtn, 0.0025, 2)
    body_parts.append(tbtn)

    # Deep mirror-chrome parabolic reflector dish inside front head
    ref_prof = [
        (0.012, 0.138),
        (0.026, 0.150),
        (0.042, 0.168),
        (0.055, 0.187),
    ]
    bm = bm_lathe(ref_prof, segments=32, axis="Y", cap_start=True, cap_end=False)
    ref = create_mesh_obj("Flash_Reflector", bm, mats["chrome_mirror"], col)
    set_smooth_with_bevel(ref, 0.0)
    body_parts.append(ref)

    # Copper LED emitter die at reflector focal point
    bm = bm_box(0.014, 0.008, 0.014, center=(0, 0.142, 0))
    led_die = create_mesh_obj("Flash_EmitterDie", bm, mats["copper"], col)
    set_smooth_with_bevel(led_die, 0.0015, 2)
    body_parts.append(led_die)

    join_objects(body_parts, "Flashlight_Body", col)

    # Separate Flashlight_Lens sub-mesh (pivoted at y=0.190 for VRFlashlightTool.lensRenderer!)
    lens_prof = [
        (0.055, -0.003),
        (0.055,  0.002),
        (0.044,  0.006),
        (0.024,  0.0085),
        (0.002,  0.0095),
    ]
    bm = bm_lathe(lens_prof, segments=32, axis="Y", cap_start=True, cap_end=True)
    lens_obj = create_mesh_obj("Flashlight_LensMesh", bm, mats["lens_emissive"], col)
    set_smooth_with_bevel(lens_obj, 0.0)
    lens_obj = join_objects([lens_obj], "Flashlight_LensMesh", col)
    lens_obj.location = (0.0, 0.190, 0.0)

    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Tool_Flashlight.fbx"))
    return col


# ===========================================================================
# STUDIO SHOWCASE LAYOUT & EEVEE RENDER
# ===========================================================================
def setup_studio_and_render(cols, out_png):
    # Offset collections side by side ONLY for the preview render (FBX already exported at origin!)
    # Hide SlotPuck from Batch A hero showcase so it doesn't float behind the soldering iron
    puck_col = bpy.data.collections.get("Pomogator_SlotDisc")
    if puck_col:
        for o in puck_col.objects:
            o.hide_render = True
            o.hide_viewport = True

    offsets = [
        (-0.56,  0.00, 0.02),  # Pomogator
        (-0.15, -0.10, 0.00),  # Soldering Iron
        ( 0.22, -0.08, 0.00),  # Vacuum Brush
        ( 0.56,  0.00, 0.02),  # Flashlight
    ]
    rotations = [
        (0, 0, math.radians(22)),
        (math.radians(30), 0, math.radians(-35)),
        (math.radians(22), 0, math.radians(-30)),
        (math.radians(-18), 0, math.radians(-132)),  # Show flashlight front bezel & parabolic reflector!
    ]
    for col, off, rot in zip(cols, offsets, rotations):
        parent = bpy.data.objects.new(col.name + "_PreviewRoot", None)
        bpy.context.scene.collection.objects.link(parent)
        parent.location = off
        parent.rotation_euler = rot
        for obj in list(col.objects):
            if obj.parent is None:
                obj.parent = parent

    # Studio backdrop floor
    studio_col = make_collection("Studio")
    bm = bm_box(4.0, 4.0, 0.02, center=(0, 0, -0.19))
    floor = create_mesh_obj("Studio_Floor", bm, get_mat("M_StudioFloor", "#1A202B", 0.05, 0.55), studio_col)
    apply_modifiers_and_uv(floor)

    # World dark neutral studio ambient
    world = bpy.data.worlds.new("StudioWorld")
    bpy.context.scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.06, 0.08, 0.12, 1.0)
        bg.inputs["Strength"].default_value = 0.85

    # 3-point Pixar studio lighting: warm key, cool fill, crisp cyan/warm rim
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

    add_area_light("KeyLight",  (-1.1, -1.6, 1.4), (0.04, 0.0, 0.05), 110.0, 1.2, "#FFF2DF")
    add_area_light("FillLight", ( 1.4, -1.3, 0.8), (0.04, 0.0, 0.05),  45.0, 1.6, "#C4DEFF")
    add_area_light("RimLight",  ( 0.1,  1.5, 1.1), (0.04, 0.0, 0.05),  95.0, 1.4, "#DDF4FF")

    # Camera framing all 4 hero models cleanly
    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 45.0
    cam = bpy.data.objects.new("PreviewCam", cam_data)
    cam.location = (0.0, -2.05, 0.50)
    direction = Vector((0.0, 0.0, 0.03)) - cam.location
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
c_pomo = build_pomogator(mats)
c_iron = build_soldering_iron(mats)
c_vac  = build_vacuum_brush(mats)
c_fl   = build_flashlight(mats)

# Save master blend before studio preview offset (re-exporting is clean; save preview scene as showcase)
preview_png = os.path.join(PREVIEW_DIR, "batch_a_showcase.png")
setup_studio_and_render([c_pomo, c_iron, c_vac, c_fl], preview_png)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_BLEND_DIR, "HeroTools_BatchA_Showcase.blend"))

stats = {}
for c in (c_pomo, c_iron, c_vac, c_fl):
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in c.objects if o.type == "MESH")
    stats[c.name] = {"objects": [o.name for o in c.objects], "tris": tris}
result = {"exported": os.listdir(OUT_FBX_DIR), "preview": preview_png, "stats": stats}
print("BATCH_A_DONE:", stats)
