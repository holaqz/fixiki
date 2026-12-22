"""
Build Stage 2 Stylized PBR models for Fixiki (main branch) in Blender 5.3.1:
  1. Part_Capacitor_Healthy.fbx & Part_Capacitor_Broken.fbx  (exact center offset X=+1.02, R=2.0, H=5.34 local units)
  2. Part_Fuse_5A.fbx, Part_Fuse_10A.fbx, Part_Fuse_16A.fbx  (separate Fuse_Glass + chrome caps + internal filament)
  3. Part_GoldenTransistor.fbx                               (24K gold TO-92 collectible trophy + 3 gleaming pins)
  4. Part_RAM_Stick_Giant.fbx & Part_RAM_Stick_Macro.fbx     (gaming heatspreader + PCB + gold contact teeth + notch)
  5. Part_GPU_8Pin_Plug.fbx & Part_Upper_4Pin_Plug.fbx       (keyed Molex/PCIe housings + latches + wire boots)
  6. Part_FanRotor_120mm.fbx                                 (curved 7-blade twisted airfoil rotor for all 10 fans!)
  7. Station_Workbench.fbx, Station_ReversePortal.fbx, Station_TeleportUrn.fbx

Coordinate convention (FBX axis_forward='-Z', axis_up='Y', bake_space_transform=True):
  Blender +X -> Unity +X
  Blender +Y -> Unity +Z
  Blender +Z -> Unity +Y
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
            bsdf.inputs["Transmission Weight"].default_value = 0.72
    if emission_hex and emission_strength > 0.0 and "Emission Color" in bsdf.inputs:
        bsdf.inputs["Emission Color"].default_value = srgb_to_linear(emission_hex)
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def build_palette():
    return {
        "ceramic_white":   get_mat("M_Hero_CeramicWhite",    "#E9EFF5", 0.04, 0.34),
        "slate_dark":      get_mat("M_Hero_SlateDark",       "#252D38", 0.18, 0.44),
        "rubber_grip":     get_mat("M_Hero_RubberGrip",      "#181C22", 0.00, 0.78),
        "cyan_emissive":   get_mat("M_Hero_CyanGlow",        "#24DCFF", 0.00, 0.20, "#24DCFF", 2.6),
        "orange_accent":   get_mat("M_Hero_OrangeAccent",    "#F2681A", 0.05, 0.34),
        "blue_accent":     get_mat("M_Hero_BlueAccent",      "#1F6FE5", 0.05, 0.34),
        "yellow_accent":   get_mat("M_Hero_YellowAccent",    "#F5C024", 0.08, 0.36),
        "red_accent":      get_mat("M_Hero_RedAccent",       "#E63228", 0.08, 0.34),
        "copper":          get_mat("M_Hero_Copper",          "#DC7A3C", 0.92, 0.28),
        "brass":           get_mat("M_Hero_Brass",           "#DFB145", 0.92, 0.30),
        "gold_24k":        get_mat("M_Hero_Gold24K",         "#FFCC33", 0.98, 0.16, "#FFB81C", 0.35),
        "brushed_steel":   get_mat("M_Hero_BrushedSteel",    "#C6CFD9", 0.92, 0.26),
        "fan_blade":       get_mat("M_Hero_FanBlade",        "#46566A", 0.42, 0.34),
        "chrome_mirror":   get_mat("M_Hero_ChromeMirror",    "#E8EFF6", 0.98, 0.08),
        "dark_oxide":      get_mat("M_Hero_DarkOxideMetal",  "#3B424D", 0.88, 0.34),
        "cap_blue_sleeve": get_mat("M_Hero_CapSleeveBlue",   "#184B9E", 0.32, 0.28),
        "cap_charred":     get_mat("M_Hero_CapCharred",      "#20232A", 0.22, 0.56),
        "cap_ooze":        get_mat("M_Hero_CapOozeCrust",    "#6B411E", 0.04, 0.76),
        "pcb_dark":        get_mat("M_Hero_RamPcbDark",      "#16382B", 0.08, 0.34),
        "fuse_glass":      get_mat("M_Hero_FuseGlass",       "#C6ECFA", 0.02, 0.08, alpha=0.40),
        "portal_orange":   get_mat("M_Hero_PortalOrange",    "#FF7B1C", 0.05, 0.20, "#FF6E12", 2.4),
        "esd_mat_teal":    get_mat("M_Hero_EsdMatTeal",      "#1E6B7A", 0.00, 0.68),
        "wood_warm":       get_mat("M_Hero_WoodWarm",        "#9C6D44", 0.00, 0.56),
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
        sharp = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) >= angle_rad]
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
# 1. ELECTROLYTIC CAPACITORS (Healthy & Broken/Bulged)
# Exact local Unity coordinates: cylinder center at x=+1.02, z(Unity Y) in [-2.65, +2.69], radius=2.0
# Polarity minus stripe at Blender y = -2.01 (= Unity z = -2.01)!
# ===========================================================================
def build_capacitor(mats, broken=False):
    tag = "Broken" if broken else "Healthy"
    col = make_collection(f"Part_Capacitor_{tag}")
    parts = []
    cx = 1.02

    # Shrink-wrap electrolytic aluminum sleeve with authentic bottom rubber crimp groove!
    sleeve_prof = [
        (1.62, -2.62),
        (1.94, -2.56),
        (2.00, -2.35),
        (1.88, -2.05),  # Authentic radial crimp groove near base!
        (2.00, -1.78),
        (2.00,  2.42),
        (1.94,  2.60),
        (1.76,  2.66),  # Rolled top lip
    ]
    bm = bm_lathe(sleeve_prof, segments=36, axis="Z")
    bmesh.ops.translate(bm, vec=(cx, 0, 0), verts=bm.verts)
    sleeve = create_mesh_obj(f"Cap_{tag}_Sleeve", bm, mats["cap_charred"] if broken else mats["cap_blue_sleeve"], col)
    set_smooth_with_bevel(sleeve, 0.0)
    parts.append(sleeve)

    # Bottom dark rubber bung
    bm = bm_cylinder(1.70, 0.16, segments=28, axis="Z", center=(cx, 0, -2.60))
    bung = create_mesh_obj(f"Cap_{tag}_Bung", bm, mats["rubber_grip"], col)
    set_smooth_with_bevel(bung, 0.04, 2)
    parts.append(bung)

    # Bold White Polarity Negative Stripe along Blender -Y (= Unity -Z) with crisp dark '-' dashes!
    # Built as a smooth curved arc band hugging the cylinder surface (r=2.035)
    bm = bmesh.new()
    segs_a = 8
    ang_half = math.radians(13.5)
    z0, z1 = -1.70, 2.38
    r_in_s, r_out_s = 1.99, 2.045
    front_top, front_bot, back_top, back_bot = [], [], [], []
    for i in range(segs_a + 1):
        a = -math.pi * 0.5 - ang_half + (2.0 * ang_half) * (i / segs_a)
        ca, sa = math.cos(a), math.sin(a)
        front_bot.append(bm.verts.new((cx + r_out_s * ca, r_out_s * sa, z0)))
        front_top.append(bm.verts.new((cx + r_out_s * ca, r_out_s * sa, z1)))
        back_bot.append(bm.verts.new((cx + r_in_s * ca, r_in_s * sa, z0)))
        back_top.append(bm.verts.new((cx + r_in_s * ca, r_in_s * sa, z1)))
    for i in range(segs_a):
        bm.faces.new((front_bot[i], front_bot[i+1], front_top[i+1], front_top[i]))
        bm.faces.new((back_bot[i], back_top[i], back_top[i+1], back_bot[i+1]))
        bm.faces.new((front_top[i], front_top[i+1], back_top[i+1], back_top[i]))
        bm.faces.new((front_bot[i], back_bot[i], back_bot[i+1], front_bot[i+1]))
    bm.faces.new((front_bot[0], front_top[0], back_top[0], back_bot[0]))
    bm.faces.new((front_bot[-1], back_bot[-1], back_top[-1], front_top[-1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    stripe = create_mesh_obj(f"Cap_{tag}_MinusStripe", bm, mats["ceramic_white"], col)
    set_smooth_with_bevel(stripe, 0.015, 1)
    parts.append(stripe)

    # Crisp bold '-' minus dashes vertically stacked on the polarity stripe (matching gameplay clarity!)
    for dz in (-1.20, -0.35, 0.50, 1.35):
        bm = bm_box(0.22, 0.06, 0.44, center=(cx, -2.065, dz))
        dash = create_mesh_obj(f"Cap_{tag}_Dash_{dz}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(dash, 0.012, 1)
        parts.append(dash)

    # Gold decorative capacitance collar ring near top on healthy capacitor
    if not broken:
        bm = bm_cylinder(2.035, 0.24, segments=36, axis="Z", center=(cx, 0, 2.02))
        gring = create_mesh_obj("Cap_Healthy_GoldBand", bm, mats["brass"], col)
        set_smooth_with_bevel(gring, 0.03, 2)
        parts.append(gring)

    # Dual tinned copper leads exiting bottom aligned with SolderPad_0 (y=-2.35) & SolderPad_1 (y=+2.35)
    # Wait: SolderPads are at x=0 (world relative to RepairStation), Broken_Capacitor is at x=-1.02 so center is x=+1.02 => x=0 in RepairStation!
    for sy in (-1.35, 1.35):
        bm = bm_cylinder(0.18, 0.65, segments=16, axis="Z", center=(cx, sy, -2.75))
        lead = create_mesh_obj(f"Cap_{tag}_Lead_{sy}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(lead, 0.03, 2)
        parts.append(lead)

    # Top brushed aluminum safety vent lid: flat scored cross (healthy) OR swollen ruptured dome + brown ooze (broken)!
    if not broken:
        bm = bm_cylinder(1.78, 0.14, segments=32, axis="Z", center=(cx, 0, 2.66))
        lid = create_mesh_obj("Cap_Healthy_Lid", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(lid, 0.03, 2)
        parts.append(lid)
        # Scored X-vent groove bars
        for ang_d in (45.0, 135.0):
            bm = bm_box(2.90, 0.14, 0.05, center=(0, 0, 0))
            bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(ang_d), 3, "Z"), verts=bm.verts)
            bmesh.ops.translate(bm, vec=(cx, 0, 2.74), verts=bm.verts)
            vg = create_mesh_obj(f"Cap_Healthy_Vent_{ang_d}", bm, mats["dark_oxide"], col)
            set_smooth_with_bevel(vg, 0.012, 1)
            parts.append(vg)
    else:
        # Swollen bulged metallic dome top
        dome_prof = [
            (1.80, 2.60),
            (1.70, 2.86),
            (1.30, 3.08),
            (0.65, 3.20),
            (0.05, 3.24),
        ]
        bm = bm_lathe(dome_prof, segments=32, axis="Z")
        bmesh.ops.translate(bm, vec=(cx, 0, 0), verts=bm.verts)
        dome = create_mesh_obj("Cap_Broken_BulgeDome", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(dome, 0.0)
        parts.append(dome)

        # 4 upturned ruptured aluminum vent petals + charred electrolytic crust ooze!
        for k in range(4):
            ang = math.radians(k * 90.0 + 45.0)
            bm = bm_box(0.85, 0.85, 0.09, center=(0.45, 0, 0))
            bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(-24), 3, "Y"), verts=bm.verts)
            bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(ang, 3, "Z"), verts=bm.verts)
            bmesh.ops.translate(bm, vec=(cx, 0, 3.06), verts=bm.verts)
            petal = create_mesh_obj(f"Cap_Broken_Petal_{k}", bm, mats["dark_oxide"], col)
            set_smooth_with_bevel(petal, 0.02, 1)
            parts.append(petal)

        # Dried crusted brown electrolyte blowout mound in center crack
        for i, (ox, oy, oz, rx, ry, rz) in enumerate([
            (0.00, 0.00, 3.22, 0.62, 0.55, 0.24),
            (0.38, 0.25, 3.12, 0.36, 0.32, 0.16),
            (-0.32, -0.28, 3.14, 0.38, 0.28, 0.16),
            (-0.18, 0.42, 3.10, 0.28, 0.34, 0.14),
        ]):
            bm = bmesh.new()
            bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
            bmesh.ops.scale(bm, vec=(rx, ry, rz), verts=bm.verts)
            bmesh.ops.translate(bm, vec=(cx + ox, oy, oz), verts=bm.verts)
            crust = create_mesh_obj(f"Cap_Broken_Ooze_{i}", bm, mats["cap_ooze"], col)
            set_smooth_with_bevel(crust, 0.0)
            parts.append(crust)

    join_objects(parts, f"Capacitor_{tag}_Visual", col, uv_scale=0.35)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, f"Part_Capacitor_{tag}.fbx"))
    return col


# ===========================================================================
# 2. GLASS CARTRIDGE FUSES (5A / 10A / 16A)
# Separate Fuse_Glass mesh (so VRFuseItem.ApplyBlownVisual() darkens it cleanly!)
# Upright along Blender Z (= Unity Y). Radius ~0.082m.
# ===========================================================================
def build_fuse(mats, amps, cap_y, color_mat):
    col = make_collection(f"Part_Fuse_{amps}A")
    hw_parts = []
    # Top & bottom chamfered chrome end-caps with amperage color-coding ring!
    for sign in (-1.0, 1.0):
        z_outer = sign * (cap_y + 0.052)
        z_inner = sign * (cap_y - 0.052)
        z_mid = (z_outer + z_inner) * 0.5
        bm = bm_cylinder(0.084, 0.104, segments=28, axis="Z", center=(0, 0, z_mid))
        cap = create_mesh_obj(f"Fuse_{amps}A_Cap_{sign}", bm, mats["chrome_mirror"], col)
        set_smooth_with_bevel(cap, 0.008, 2)
        hw_parts.append(cap)

        # Color-coded amperage ring collar on inner rim of each cap
        bm = bm_cylinder(0.087, 0.018, segments=28, axis="Z", center=(0, 0, z_inner + sign * 0.012))
        ring = create_mesh_obj(f"Fuse_{amps}A_Ring_{sign}", bm, color_mat, col)
        set_smooth_with_bevel(ring, 0.003, 2)
        hw_parts.append(ring)

        # Inner brass solder cone holding filament wire
        cone_bm = bmesh.new()
        bmesh.ops.create_cone(cone_bm, cap_ends=True, cap_tris=False, segments=16,
                              radius1=0.032 if sign < 0 else 0.010,
                              radius2=0.010 if sign < 0 else 0.032, depth=0.034)
        bmesh.ops.translate(cone_bm, vec=(0, 0, z_inner - sign * 0.016), verts=cone_bm.verts)
        cone = create_mesh_obj(f"Fuse_{amps}A_Cone_{sign}", cone_bm, mats["brass"], col)
        set_smooth_with_bevel(cone, 0.002, 1)
        hw_parts.append(cone)

    # Internal zig-zag copper/tungsten filament wire visible through crystal glass!
    fil_span = (cap_y - 0.062) * 2.0
    fil_r = 0.0085 if amps == 16 else (0.0065 if amps == 10 else 0.0048)
    segs_f = 16
    bm = bmesh.new()
    prev_ring = None
    for i in range(segs_f + 1):
        t = i / segs_f
        z = -fil_span * 0.5 + fil_span * t
        wiggle = 0.018 * math.sin(t * math.pi * 4.0) * math.sin(t * math.pi)
        ring = []
        for k in range(8):
            a = 2.0 * math.pi * k / 8
            ring.append(bm.verts.new((wiggle + fil_r * math.cos(a), fil_r * math.sin(a), z)))
        if prev_ring is not None:
            for k in range(8):
                nk = (k + 1) % 8
                bm.faces.new((prev_ring[k], prev_ring[nk], ring[nk], ring[k]))
        prev_ring = ring
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    fil = create_mesh_obj(f"Fuse_{amps}A_Filament", bm, mats["copper"], col)
    set_smooth_with_bevel(fil, 0.0)
    hw_parts.append(fil)

    join_objects(hw_parts, f"Fuse_{amps}A_Hardware", col, uv_scale=4.0)

    # Separate hollow crystal-clear glass tube mesh (for VRFuseItem blown tinting!)
    glass_h = (cap_y - 0.044) * 2.0
    bm = bm_cylinder(0.072, glass_h, segments=28, axis="Z", center=(0, 0, 0))
    glass = create_mesh_obj(f"Fuse_{amps}A_Glass", bm, mats["fuse_glass"], col)
    set_smooth_with_bevel(glass, 0.003, 2)
    join_objects([glass], f"Fuse_{amps}A_Glass", col, uv_scale=4.0)

    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, f"Part_Fuse_{amps}A.fbx"))
    return col


# ===========================================================================
# 3. GOLDEN COLLECTIBLE TRANSISTOR (TO-92 24K Gold Trophy)
# Exact bounds: Body around z=+0.18 (0.28x0.24x0.16), 3 legs at x=-0.075,0,+0.075 down to z=-0.16
# ===========================================================================
def build_golden_transistor(mats):
    col = make_collection("Part_GoldenTransistor")
    parts = []

    # Iconic D-shaped TO-92 transistor package sculpted in gleaming 24K Gold!
    bm = bmesh.new()
    segs = 24
    r = 0.145
    h = 0.21
    z_bot, z_top = 0.08, 0.08 + h
    # D-profile in XY: semicircular back (+Y) and flat chamfered face (-Y at y=-0.085)
    pts = []
    for i in range(segs + 1):
        a = -math.radians(34) + (math.pi + math.radians(68)) * (i / segs)
        x = r * math.cos(a)
        y = r * math.sin(a)
        if y < -0.085:
            y = -0.085
        pts.append((x, y))
    bot_v = [bm.verts.new((px, py, z_bot)) for px, py in pts]
    top_v = [bm.verts.new((px, py, z_top)) for px, py in pts]
    n = len(pts)
    for i in range(n):
        ni = (i + 1) % n
        bm.faces.new((bot_v[i], bot_v[ni], top_v[ni], top_v[i]))
    bm.faces.new(list(reversed(bot_v)))
    bm.faces.new(top_v)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    body = create_mesh_obj("Trans_GoldBody", bm, mats["gold_24k"], col)
    set_smooth_with_bevel(body, 0.016, 3)
    parts.append(body)

    # Sharp sculpted Fixiki lightning-bolt relief polygon on flat front face (-Y)!
    bolt_pts = [
        ( 0.014,  0.242),
        (-0.044,  0.184),
        (-0.004,  0.184),
        (-0.024,  0.126),
        ( 0.044,  0.194),
        ( 0.004,  0.194),
    ]
    bm = bmesh.new()
    f_v = [bm.verts.new((px, -0.098, pz)) for px, pz in bolt_pts]
    b_v = [bm.verts.new((px, -0.082, pz)) for px, pz in bolt_pts]
    nb = len(bolt_pts)
    for i in range(nb):
        ni = (i + 1) % nb
        bm.faces.new((f_v[i], f_v[ni], b_v[ni], b_v[i]))
    bm.faces.new(f_v)
    bm.faces.new(list(reversed(b_v)))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    crest = create_mesh_obj("Trans_BoltCrest", bm, mats["cyan_emissive"], col)
    set_smooth_with_bevel(crest, 0.0025, 1)
    parts.append(crest)

    # Dark base insulation collar + 3 gleaming stepped silver-gold pins (E-B-C)
    bm = bm_box(0.21, 0.11, 0.026, center=(0, 0.0, 0.074))
    collar = create_mesh_obj("Trans_Collar", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(collar, 0.008, 2)
    parts.append(collar)

    for idx, lx in enumerate((-0.075, 0.0, 0.075)):
        # Upper pin shoulder + slim lower pin leg
        bm = bm_box(0.032, 0.022, 0.055, center=(lx, 0.0, 0.045))
        sh = create_mesh_obj(f"Trans_Shoulder_{idx}", bm, mats["brass"], col)
        set_smooth_with_bevel(sh, 0.004, 2)
        parts.append(sh)

        bm = bm_box(0.022, 0.016, 0.21, center=(lx, 0.0, -0.065))
        leg = create_mesh_obj(f"Trans_Leg_{idx}", bm, mats["chrome_mirror"], col)
        set_smooth_with_bevel(leg, 0.004, 2)
        parts.append(leg)

    join_objects(parts, "GoldenTransistor_Visual", col, uv_scale=4.0)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Part_GoldenTransistor.fbx"))
    return col


# ===========================================================================
# 4. RAM STICK (Giant 18.15m Fixik Scale + 1:1 Macro Scale!)
# Exact Small RAM AABB: center=(0, 0.965, 0), extent=(0.2075, 1.125, 9.075)
# -> X in [-0.20, +0.20], Unity Y (=Blender Z) in [-0.16, +2.09], Unity Z (=Blender Y) in [-9.07, +9.07]
# ===========================================================================
def build_ram_sticks(mats):
    def build_ram_mesh(col_name, fbx_name, scale_xyz=(1.0, 1.0, 1.0), rot_euler=(0, 0, 0), offset=(0, 0, 0)):
        col = make_collection(col_name)
        parts = []
        # Build canonical Giant RAM in local coords (center=(0,0,0.965), length along Blender Y = 18.15m, height along Z = 2.25m, thickness along X = 0.36m)
        z_base = -0.16
        # Dark green/midnight PCB card core
        bm = bm_box(0.14, 18.0, 0.52, center=(0, 0, z_base + 0.28))
        pcb = create_mesh_obj("RAM_PCB", bm, mats["pcb_dark"], col)
        set_smooth_with_bevel(pcb, 0.02, 1)
        parts.append(pcb)

        # Gold edge-connector contact finger teeth along bottom edge (with authentic off-center DDR key notch at y=+1.15!)
        for k in range(-28, 29):
            fy = k * 0.305
            if 0.65 <= fy <= 1.65:  # DDR alignment key notch gap!
                continue
            bm = bm_box(0.165, 0.19, 0.24, center=(0, fy, z_base + 0.12))
            pin = create_mesh_obj(f"RAM_Pin_{k}", bm, mats["gold_24k"], col)
            set_smooth_with_bevel(pin, 0.01, 1)
            parts.append(pin)

        # Sculpted two-sided dark-slate brushed aluminum gaming heatspreader
        bm = bm_box(0.32, 18.10, 1.56, center=(0, 0, z_base + 1.24))
        hs = create_mesh_obj("RAM_Heatspreader", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(hs, 0.055, 2)
        parts.append(hs)

        # Bold metallic brushed-steel diagonal louver ribs on both faces
        for side in (-1.0, 1.0):
            for rx_idx in range(-5, 6):
                ry = rx_idx * 1.45
                bm = bm_box(0.055, 0.85, 0.92, center=(side * 0.17, ry, z_base + 1.24))
                rib = create_mesh_obj(f"RAM_Rib_{side}_{rx_idx}", bm, mats["brushed_steel"], col)
                set_smooth_with_bevel(rib, 0.02, 2)
                parts.append(rib)
            # Center emblem badge plate
            bm = bm_box(0.06, 3.60, 0.72, center=(side * 0.18, 0.0, z_base + 1.24))
            badge = create_mesh_obj(f"RAM_Badge_{side}", bm, mats["orange_accent"], col)
            set_smooth_with_bevel(badge, 0.025, 2)
            parts.append(badge)

        # Signature Signal-Red/Orange anodized top spine bar with subtle cyan LED accent strips
        bm = bm_box(0.35, 18.14, 0.24, center=(0, 0, z_base + 2.08))
        spine = create_mesh_obj("RAM_TopSpine", bm, mats["red_accent"], col)
        set_smooth_with_bevel(spine, 0.045, 2)
        parts.append(spine)

        bm = bm_box(0.20, 16.4, 0.10, center=(0, 0, z_base + 2.21))
        led = create_mesh_obj("RAM_TopLightBar", bm, mats["cyan_emissive"], col)
        set_smooth_with_bevel(led, 0.025, 2)
        parts.append(led)

        res = join_objects(parts, col_name + "_Visual", col, uv_scale=0.35)
        if scale_xyz != (1.0, 1.0, 1.0) or rot_euler != (0, 0, 0) or offset != (0, 0, 0):
            bm = bmesh.new()
            bm.from_mesh(res.data)
            # First center around (0,0,0.965) before scaling for Macro
            bmesh.ops.translate(bm, vec=(0, 0, -0.965), verts=bm.verts)
            bmesh.ops.scale(bm, vec=scale_xyz, verts=bm.verts)
            if rot_euler != (0, 0, 0):
                bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(rot_euler[0], 3, "X") @ Matrix.Rotation(rot_euler[1], 3, "Y") @ Matrix.Rotation(rot_euler[2], 3, "Z"), verts=bm.verts)
            bmesh.ops.translate(bm, vec=offset, verts=bm.verts)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            bm.to_mesh(res.data)
            bm.free()
            res.data.update()
        export_collection_fbx(col, os.path.join(OUT_FBX_DIR, fbx_name))
        return col

    c_giant = build_ram_mesh("Part_RAM_Stick_Giant", "Part_RAM_Stick_Giant.fbx")
    # Macro_RAM_Stick AABB: Unity X ext 0.01625 (thickness/height=0.0325), Unity Y ext 0.064 (length=0.128), Unity Z ext 0.0047 (thickness=0.0094)
    # Our canonical Giant RAM: X=0.36 (thickness), Blender Y=18.15 (length), Blender Z=2.25 (height)
    # To map Giant -> Macro (Blender X=Unity X=height 0.032, Blender Y=Unity Z=thickness 0.0094, Blender Z=Unity Y=length 0.128):
    # Scale (0.0094/0.36, 0.128/18.15, 0.032/2.25) then rotate so length(Y)->Z, height(Z)->X, thickness(X)->Y!
    c_macro = build_ram_mesh(
        "Part_RAM_Stick_Macro", "Part_RAM_Stick_Macro.fbx",
        scale_xyz=(0.025, 0.00705, 0.0140),
        rot_euler=(math.radians(90), math.radians(90), 0.0),
        offset=(-0.001, 0.0, 0.0),
    )
    return c_giant, c_macro


# ===========================================================================
# 5. GPU 8-PIN & UPPER 4-PIN POWER PLUGS
# GPU 8-Pin: 0.85 x 0.55 x 0.45 (Unity X,Z,Y) + Latch at Unity Y=+0.26
# Upper 4-Pin: 0.72 x 0.72 x 0.48 (Unity X,Z,Y) + Latch at Unity Y=+0.12, Z=-0.38
# ===========================================================================
def build_power_plug(mats, is_8pin=True):
    name = "Part_GPU_8Pin_Plug" if is_8pin else "Part_Upper_4Pin_Plug"
    col = make_collection(name)
    parts = []

    sx, sy, sz = (0.86, 0.56, 0.46) if is_8pin else (0.72, 0.72, 0.48)
    # Main chamfered Molex/PCIe black polymer plug body
    bm = bm_box(sx, sy, sz, center=(0, 0, 0))
    body = create_mesh_obj(f"{name}_Body", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(body, 0.038, 2)
    parts.append(body)

    # Pin chamber grid on mating face (bottom -Z in Blender = -Y in Unity) + wire boots on top (+Z)
    cols_n = 4 if is_8pin else 2
    rows_n = 2
    step_x = (sx * 0.76) / cols_n
    step_y = (sy * 0.68) / rows_n
    for ix in range(cols_n):
        for iy in range(rows_n):
            px = (ix - (cols_n - 1) * 0.5) * step_x
            py = (iy - (rows_n - 1) * 0.5) * step_y
            # Keyed bottom pin collar + gleaming brass female contact pin
            bm = bm_box(step_x * 0.76, step_y * 0.76, 0.08, center=(px, py, -sz * 0.5 - 0.02))
            ch = create_mesh_obj(f"{name}_Ch_{ix}_{iy}", bm, mats["rubber_grip"], col)
            set_smooth_with_bevel(ch, 0.012, 1)
            parts.append(ch)

            bm = bm_cylinder(0.038, 0.09, segments=12, axis="Z", center=(px, py, -sz * 0.5 - 0.015))
            pin = create_mesh_obj(f"{name}_Pin_{ix}_{iy}", bm, mats["brass"], col)
            set_smooth_with_bevel(pin, 0.008, 1)
            parts.append(pin)

            # Rear braided cable entry boot (yellow 12V on one row, charcoal GND on other!)
            wmat = mats["yellow_accent"] if iy == 0 else mats["rubber_grip"]
            bm = bm_cylinder(0.055, 0.14, segments=14, axis="Z", center=(px, py, sz * 0.5 + 0.055))
            wire = create_mesh_obj(f"{name}_Wire_{ix}_{iy}", bm, wmat, col)
            set_smooth_with_bevel(wire, 0.012, 2)
            parts.append(wire)

    # Retention clip latch lever (Orange accent so player immediately spots mating orientation!)
    if is_8pin:
        bm = bm_box(0.32, 0.36, 0.13, center=(0, 0, sz * 0.5 + 0.05))
        latch = create_mesh_obj(f"{name}_Latch", bm, mats["orange_accent"], col)
        set_smooth_with_bevel(latch, 0.025, 2)
        parts.append(latch)
    else:
        bm = bm_box(0.28, 0.14, 0.34, center=(0, -sy * 0.5 - 0.06, 0.08))
        latch = create_mesh_obj(f"{name}_Latch", bm, mats["orange_accent"], col)
        set_smooth_with_bevel(latch, 0.025, 2)
        parts.append(latch)

    # Side grip ribs for VR hands
    for side in (-1.0, 1.0):
        for rz in (-0.08, 0.0, 0.08):
            bm = bm_box(0.04, sy * 0.72, 0.032, center=(side * (sx * 0.5 + 0.01), 0, rz))
            gr = create_mesh_obj(f"{name}_Grip_{side}_{rz}", bm, mats["rubber_grip"], col)
            set_smooth_with_bevel(gr, 0.008, 1)
            parts.append(gr)

    join_objects(parts, f"{name}_Visual", col, uv_scale=2.0)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, f"{name}.fbx"))
    return col


# ===========================================================================
# 6. CURVED 7-BLADE PC FAN ROTOR (Replaces ALL 10 flat-blade Fan_Rotors!)
# Exact local AABB of FanRotor_0..4: center=(0.085, 0.002, 0.20), extent=(12.81, 12.70, 3.00)
# Spins around Unity +Z (= Blender +Y)!
# ===========================================================================
def build_fan_rotor_120mm(mats):
    col = make_collection("Part_FanRotor_120mm")
    parts = []

    # Central sculpted rotor hub drum (r=3.6, thickness along Blender Y = 4.2, centered at y=0.20)
    hub_prof = [
        (3.45, -1.90),
        (3.65, -1.65),
        (3.65,  1.85),
        (3.35,  2.20),
        (2.80,  2.35),
    ]
    bm = bm_lathe(hub_prof, segments=32, axis="Y")
    hub = create_mesh_obj("Fan_HubDrum", bm, mats["fan_blade"], col)
    set_smooth_with_bevel(hub, 0.0)
    parts.append(hub)

    # Brushed steel decorative spinner center medallion + Fixiki copper ring
    bm = bm_cylinder(2.45, 0.28, segments=28, axis="Y", center=(0, 2.38, 0))
    cap = create_mesh_obj("Fan_CenterCap", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(cap, 0.08, 2)
    parts.append(cap)

    bm = bm_cylinder(2.85, 0.18, segments=28, axis="Y", center=(0, 2.26, 0))
    cring = create_mesh_obj("Fan_CopperRing", bm, mats["copper"], col)
    set_smooth_with_bevel(cring, 0.05, 2)
    parts.append(cring)

    # 7 true aerodynamically swept & twisted curved airfoil fan blades (radius 3.4 -> 12.55!)
    n_blades = 7
    r_steps = 8
    c_steps = 4
    for b_idx in range(n_blades):
        base_ang = 2.0 * math.pi * b_idx / n_blades
        bm = bmesh.new()
        rings = []
        for ir in range(r_steps + 1):
            u = ir / r_steps
            rad = 3.35 + (12.55 - 3.35) * u
            # Blade chord widens smoothly mid-blade and rounds neatly at outer tip
            chord = (3.4 + 2.4 * math.sin(u * math.pi * 0.85)) * (1.0 - 0.16 * (u ** 4))
            # Aerodynamic twist angle decreases from root (42 deg) to tip (24 deg)
            pitch = math.radians(42.0 - 18.0 * u)
            # Forward aerodynamic sweep curve
            sweep_ang = 0.28 * (u ** 1.4)
            thk = 0.34 * (1.0 - 0.45 * u)
            # Airfoil cross-section loop (top + bottom surface around blade chord)
            top_pts, bot_pts = [], []
            for ic in range(c_steps + 1):
                s = (ic / c_steps) - 0.5  # -0.5 .. +0.5 along chord
                camber = 0.38 * (1.0 - 4.0 * s * s)
                # Local blade coordinates: along_chord = s*chord, thick = camber +- thk/2
                # Rotate by pitch into tangential & axial (Y)
                t_off = (s * chord) * math.cos(pitch) - camber * math.sin(pitch)
                y_off = (s * chord) * math.sin(pitch) + camber * math.cos(pitch) + 0.20
                a_pt = base_ang + sweep_ang + (t_off / max(rad, 1.0))
                ca, sa = math.cos(a_pt), math.sin(a_pt)
                ny_t = thk * 0.5 * math.cos(pitch)
                top_pts.append(bm.verts.new((rad * ca, y_off + ny_t, rad * sa)))
                bot_pts.append(bm.verts.new((rad * ca, y_off - ny_t, rad * sa)))
            ring = top_pts + list(reversed(bot_pts))
            rings.append(ring)

        m = len(rings[0])
        for ir in range(r_steps):
            r0, r1 = rings[ir], rings[ir + 1]
            for j in range(m):
                nj = (j + 1) % m
                bm.faces.new((r0[j], r0[nj], r1[nj], r1[j]))
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        blade = create_mesh_obj(f"Fan_Blade_{b_idx}", bm, mats["fan_blade"], col)
        set_smooth_with_bevel(blade, 0.0)
        parts.append(blade)

    join_objects(parts, "FanRotor_120mm_Visual", col, uv_scale=0.18)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Part_FanRotor_120mm.fbx"))
    return col


# ===========================================================================
# 7. ENGINEER'S WORKBENCH (VR_Repair_Workbench)
# Exact AABB of Combined_Workbench_Frame: center=(0.005, 0.42, 0), extent=(0.455, 0.42, 0.975)
# -> X in [-0.45, +0.46], Unity Y (=Blender Z) in [0.0, 0.84], Unity Z (=Blender Y) in [-0.975, +0.975]
# ===========================================================================
def build_workbench(mats):
    col = make_collection("Station_Workbench")
    parts = []

    # Thick chamfered warm workshop tabletop (z in [0.77, 0.84], 0.92m x 1.96m)
    bm = bm_box(0.92, 1.96, 0.072, center=(0, 0, 0.804))
    top = create_mesh_obj("WB_TableTop", bm, mats["wood_warm"], col)
    set_smooth_with_bevel(top, 0.014, 2)
    parts.append(top)

    # Anti-static teal ESD repair mat recessed nicely on top surface (z=0.844)
    bm = bm_box(0.74, 1.62, 0.012, center=(0, 0, 0.844))
    esd = create_mesh_obj("WB_EsdMat", bm, mats["esd_mat_teal"], col)
    set_smooth_with_bevel(esd, 0.005, 2)
    parts.append(esd)

    # Front & back Signal Orange safety bumper rails along tabletop edge
    for sx in (-0.465, 0.465):
        bm = bm_box(0.028, 1.94, 0.048, center=(sx, 0, 0.804))
        rail = create_mesh_obj(f"WB_Rail_{sx}", bm, mats["orange_accent"], col)
        set_smooth_with_bevel(rail, 0.008, 2)
        parts.append(rail)

    # 4 heavy industrial slate-steel square legs + rubber leveling feet
    for sx in (-0.39, 0.39):
        for sy in (-0.88, 0.88):
            bm = bm_box(0.072, 0.072, 0.74, center=(sx, sy, 0.40))
            leg = create_mesh_obj(f"WB_Leg_{sx}_{sy}", bm, mats["slate_dark"], col)
            set_smooth_with_bevel(leg, 0.012, 2)
            parts.append(leg)

            bm = bm_cylinder(0.054, 0.036, segments=16, axis="Z", center=(sx, sy, 0.018))
            foot = create_mesh_obj(f"WB_Foot_{sx}_{sy}", bm, mats["rubber_grip"], col)
            set_smooth_with_bevel(foot, 0.006, 2)
            parts.append(foot)

    # Lower structural steel shelf + crossbars (z=0.22)
    bm = bm_box(0.80, 1.76, 0.036, center=(0, 0, 0.22))
    shelf = create_mesh_obj("WB_LowerShelf", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(shelf, 0.008, 2)
    parts.append(shelf)

    # Under-desk brushed steel drawer face with copper pull handle!
    bm = bm_box(0.68, 0.76, 0.13, center=(0.06, -0.42, 0.69))
    drawer = create_mesh_obj("WB_Drawer", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(drawer, 0.012, 2)
    parts.append(drawer)

    bm = bm_cylinder(0.014, 0.26, segments=14, axis="Y", center=(0.42, -0.42, 0.69))
    pull = create_mesh_obj("WB_DrawerPull", bm, mats["copper"], col)
    set_smooth_with_bevel(pull, 0.004, 2)
    parts.append(pull)

    join_objects(parts, "Workbench_Visual", col, uv_scale=1.2)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Station_Workbench.fbx"))
    return col


# ===========================================================================
# 8. REVERSE TELEPORT PORTAL (VR_Reverse_Teleport_Portal) & MACRO TELEPORT URN
# Reverse Portal: Base r=0.58, h=0.24, glowing orange ring at z=0.28
# ===========================================================================
def build_reverse_portal(mats):
    col = make_collection("Station_ReversePortal")
    parts = []

    # Heavy beveled octagonal Fixiki vortex pad resting on z=0
    bm = bm_lathe([
        (0.62, 0.00),
        (0.65, 0.04),
        (0.60, 0.18),
        (0.52, 0.25),
        (0.46, 0.25),
        (0.44, 0.14),
    ], segments=8, axis="Z", cap_start=True, cap_end=True)
    pad = create_mesh_obj("Portal_OctBase", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(pad, 0.016, 2)
    parts.append(pad)

    # 4 industrial copper induction pylons clamping the portal ring
    for i in range(4):
        ang = math.radians(i * 90.0 + 45.0)
        px, py = 0.54 * math.cos(ang), 0.54 * math.sin(ang)
        bm = bm_box(0.14, 0.16, 0.22, center=(0, 0, 0))
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(ang, 3, "Z"), verts=bm.verts)
        bmesh.ops.translate(bm, vec=(px, py, 0.22), verts=bm.verts)
        pylon = create_mesh_obj(f"Portal_Clamp_{i}", bm, mats["copper"], col)
        set_smooth_with_bevel(pylon, 0.018, 2)
        parts.append(pylon)

    join_objects(parts, "ReversePortal_Base", col, uv_scale=1.5)

    # Separate Glowing vortex emitter ring + core disc (wired to VRReverseTeleportPortal.portalRingRenderer!)
    ring_parts = []
    bm = bmesh.new()
    segs_m, segs_t = 36, 14
    R, r = 0.49, 0.044
    rings = []
    for i in range(segs_m):
        a = 2.0 * math.pi * i / segs_m
        ca, sa = math.cos(a), math.sin(a)
        ring = []
        for j in range(segs_t):
            b = 2.0 * math.pi * j / segs_t
            rr = R + r * math.cos(b)
            ring.append(bm.verts.new((rr * ca, rr * sa, 0.275 + r * math.sin(b))))
        rings.append(ring)
    for i in range(segs_m):
        ni = (i + 1) % segs_m
        for j in range(segs_t):
            nj = (j + 1) % segs_t
            bm.faces.new((rings[i][j], rings[ni][j], rings[ni][nj], rings[i][nj]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    torus = create_mesh_obj("Portal_GlowTorus", bm, mats["cyan_emissive"], col)
    set_smooth_with_bevel(torus, 0.0)
    ring_parts.append(torus)

    bm = bm_cylinder(0.44, 0.03, segments=32, axis="Z", center=(0, 0, 0.155))
    core = create_mesh_obj("Portal_Core", bm, mats["cyan_emissive"], col)
    set_smooth_with_bevel(core, 0.008, 1)
    ring_parts.append(core)

    join_objects(ring_parts, "ReversePortal_Ring", col, uv_scale=1.5)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Station_ReversePortal.fbx"))
    return col


# ===========================================================================
# STUDIO SHOWCASE RENDER OF ALL STAGE 2 ASSETS!
# ===========================================================================
def render_stage2_showcase(cols_and_layout, out_png):
    for col, loc, rot, scl in cols_and_layout:
        p = bpy.data.objects.new(col.name + "_Prev", None)
        bpy.context.scene.collection.objects.link(p)
        p.location = loc
        p.rotation_euler = rot
        p.scale = (scl, scl, scl)
        for o in list(col.objects):
            if o.parent is None:
                o.parent = p

    sc = make_collection("Studio")
    bm = bm_box(7.0, 6.0, 0.02, center=(0.0, 0.0, -0.01))
    fl = create_mesh_obj("Studio_Floor", bm, get_mat("M_FloorS2", "#1A202B", 0.05, 0.52), sc)
    join_objects([fl], "Studio_Floor", sc)

    world = bpy.context.scene.world or bpy.data.worlds.new("StudioWorld")
    bpy.context.scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.05, 0.07, 0.11, 1.0)
        bg.inputs["Strength"].default_value = 0.85

    def add_light(name, loc, target, energy, size, hex_c):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy = energy
        ld.size = size
        ld.color = srgb_to_linear(hex_c)[:3]
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        link_to_col(lo, sc)

    add_light("Key",  (-1.8, -2.5, 2.4), (0.0, 0.0, 0.30), 260.0, 2.0, "#FFF2DF")
    add_light("Fill", ( 2.2, -2.0, 1.4), (0.0, 0.0, 0.30), 100.0, 2.4, "#B8DAFF")
    add_light("Rim",  ( 0.0,  2.5, 1.8), (0.0, 0.0, 0.30), 210.0, 2.2, "#DDF2FF")

    cd = bpy.data.cameras.new("S2Cam")
    cd.lens = 46.0
    cam = bpy.data.objects.new("S2Cam", cd)
    cam.location = (0.0, -3.45, 1.15)
    cam.rotation_euler = (Vector((0.0, 0.0, 0.28)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    link_to_col(cam, sc)
    bpy.context.scene.camera = cam

    for area in bpy.context.screen.areas:
        if area.type == "VIEW_3D":
            for sp in area.spaces:
                if sp.type == "VIEW_3D":
                    sp.shading.type = "MATERIAL"
                    sp.region_3d.view_perspective = "CAMERA"

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 820
    scene.view_settings.view_transform = "AgX"
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = out_png
    bpy.ops.render.render(write_still=True)


clear_scene()
mats = build_palette()

c_cap_ok   = build_capacitor(mats, broken=False)
c_cap_bad  = build_capacitor(mats, broken=True)
c_fuse_5   = build_fuse(mats, 5,  0.15, mats["yellow_accent"])
c_fuse_10  = build_fuse(mats, 10, 0.24, mats["red_accent"])
c_fuse_16  = build_fuse(mats, 16, 0.35, mats["cyan_emissive"])
c_trans    = build_golden_transistor(mats)
c_ram_g, c_ram_m = build_ram_sticks(mats)
c_plug8    = build_power_plug(mats, is_8pin=True)
c_plug4    = build_power_plug(mats, is_8pin=False)
c_fan      = build_fan_rotor_120mm(mats)
c_wb       = build_workbench(mats)
c_portal   = build_reverse_portal(mats)

# Hide Macro RAM from showcase (identical to giant RAM)
for o in c_ram_m.objects:
    o.hide_render = True
    o.hide_viewport = True

layout = [
    # Front row: capacitors, fuses, golden transistor, plugs
    (c_cap_ok,  (-1.28, -0.35, 0.22), (0, 0, math.radians(18)),  0.08),
    (c_cap_bad, (-0.86, -0.35, 0.22), (0, 0, math.radians(-12)), 0.08),
    (c_fuse_5,  (-0.48, -0.40, 0.14), (math.radians(12), 0, 0),  0.55),
    (c_fuse_10, (-0.28, -0.40, 0.18), (math.radians(12), 0, 0),  0.55),
    (c_fuse_16, (-0.08, -0.40, 0.23), (math.radians(12), 0, 0),  0.55),
    (c_trans,   ( 0.24, -0.40, 0.16), (0, 0, math.radians(-20)), 0.95),
    (c_plug8,   ( 0.68, -0.35, 0.14), (math.radians(18), 0, math.radians(-28)), 0.36),
    (c_plug4,   ( 1.08, -0.35, 0.14), (math.radians(18), 0, math.radians(-24)), 0.36),
    # Back row: Giant RAM, 7-blade Fan Rotor, Workbench, Reverse Portal
    (c_fan,     (-1.05,  0.55, 0.44), (math.radians(-16), 0, math.radians(18)), 0.032),
    (c_ram_g,   (-0.18,  0.65, 0.14), (0, 0, math.radians(78)),  0.072),
    (c_wb,      ( 0.45,  0.65, 0.00), (0, 0, math.radians(-22)), 0.48),
    (c_portal,  ( 1.18,  0.55, 0.00), (0, 0, math.radians(22)),  0.48),
]

out_png = os.path.join(PREVIEW_DIR, "stage2_parts_showcase.png")
render_stage2_showcase(layout, out_png)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_BLEND_DIR, "Fixiki_Stage2_Parts_Showcase.blend"))

result = {"exported": sorted(os.listdir(OUT_FBX_DIR)), "preview": out_png}
print("STAGE2_DONE:", result["exported"])
