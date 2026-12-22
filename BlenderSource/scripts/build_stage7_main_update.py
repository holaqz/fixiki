"""
Build Stage 7 High-Craft Models for the latest origin/main (3bb926a) features in Blender 5.3.1:
  1. Assets/Models/Stage2Parts/Station_SupplyCapsule.fbx     (Giant_Supply_Container: sci-fi ribbed vertical ceramic/copper/steel pod!)
  2. Assets/Models/Stage2Parts/Part_PSUSupplyPack.fbx        (VR_PSU_Supply_Pack: armored engineer ZIP parts briefcase with clear window!)
  3. Assets/Resources/Models/Character_SaboteurBot.fbx       (VRSaboteurBot: Pixar rival cyber-beetle drone with separate Visor, 4 Legs & 2 Claws!)
  4. Assets/Models/Stage2Parts/Landmark_ExpansionSlotsArea.fbx (Complete 5-slot steel-armored PCIe bank + 6 gold/navy board capacitors!)

Zero-rotation baked 180-deg Z FBX export => Unity(X, Y, Z) = Blender(+X, +Z, +Y), localRotation=(0,0,0).
"""
import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

OUT_STAGE2_DIR = r"D:\fixiki-visuals\Assets\Models\Stage2Parts"
OUT_RES_DIR    = r"D:\fixiki-visuals\Assets\Resources\Models"
PREVIEW_DIR    = r"C:\Users\fairs\.gemini\antigravity\brain\7721dc1e-2ef8-40d4-abfa-14b3a16d4bfa\scratch\previews"
os.makedirs(OUT_STAGE2_DIR, exist_ok=True)
os.makedirs(OUT_RES_DIR, exist_ok=True)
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
        "ceramic_white": get_mat("M_Hero_CeramicWhite",  "#E9EFF5", 0.04, 0.34),
        "slate_dark":    get_mat("M_Hero_SlateDark",     "#252D38", 0.22, 0.44),
        "rubber_grip":   get_mat("M_Hero_RubberGrip",    "#1A1F26", 0.00, 0.74),
        "brushed_steel": get_mat("M_Hero_BrushedSteel",  "#C8D2DC", 0.92, 0.24),
        "dark_oxide":    get_mat("M_Hero_DarkOxideMetal","#3C4450", 0.86, 0.36),
        "copper":        get_mat("M_Hero_Copper",        "#DC7A3C", 0.92, 0.26),
        "brass":         get_mat("M_Hero_Brass",         "#DFB145", 0.92, 0.28),
        "gold_24k":      get_mat("M_Hero_Gold24K",       "#FFCE38", 0.96, 0.16, "#FFB81C", 0.2),
        "cap_blue":      get_mat("M_Hero_CapSleeveBlue", "#1A4FA8", 0.36, 0.30),
        "cyan_glow":     get_mat("M_Hero_CyanGlow",      "#24DCFF", 0.00, 0.20, "#24DCFF", 2.2),
        "orange_accent": get_mat("M_Hero_OrangeAccent",  "#F2681A", 0.05, 0.36),
        "yellow_accent": get_mat("M_Hero_YellowAccent",  "#F5C024", 0.08, 0.36),
        "red_accent":    get_mat("M_Hero_RedAccent",     "#E63228", 0.08, 0.24, "#FF2618", 2.4),
        "clear_acrylic": get_mat("M_Hero_ClearAcrylic",  "#B8E6FA", 0.04, 0.08, alpha=0.35),
    }


def make_collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def link_to_col(obj, col):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    col.objects.link(obj)


def set_smooth_with_bevel(obj, bevel_width=0.012, bevel_segs=2, flat_axis=None):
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


def bm_cylinder(radius, depth, segments=28, axis="Z", center=(0, 0, 0), r2=None):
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


def bm_sphere(rx, ry, rz, segs=24, rings=16, center=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=1.0)
    bmesh.ops.scale(bm, vec=(rx, ry, rz), verts=bm.verts)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    return bm


def bm_curved_wall_arc(r_in, r_out, z0, z1, ang_start_deg, ang_end_deg, segs=24, cx=0.0, cy=0.0):
    """Build a thick smooth cylindrical arc shell in Blender XY plane centered at (cx, cy) spanning [z0..z1]."""
    bm = bmesh.new()
    in_b, in_t, out_b, out_t = [], [], [], []
    for k in range(segs + 1):
        a = math.radians(ang_start_deg + (ang_end_deg - ang_start_deg) * (k / segs))
        ca, sa = math.cos(a), math.sin(a)
        in_b.append(bm.verts.new((cx + r_in * ca, cy + r_in * sa, z0)))
        in_t.append(bm.verts.new((cx + r_in * ca, cy + r_in * sa, z1)))
        out_b.append(bm.verts.new((cx + r_out * ca, cy + r_out * sa, z0)))
        out_t.append(bm.verts.new((cx + r_out * ca, cy + r_out * sa, z1)))
    for k in range(segs):
        bm.faces.new((out_b[k], out_b[k+1], out_t[k+1], out_t[k]))
        bm.faces.new((in_b[k+1], in_b[k], in_t[k], in_t[k+1]))
        bm.faces.new((in_t[k], out_t[k], out_t[k+1], in_t[k+1]))
        bm.faces.new((out_b[k], in_b[k], in_b[k+1], out_b[k+1]))
    # End caps
    bm.faces.new((in_b[0], out_b[0], out_t[0], in_t[0]))
    bm.faces.new((out_b[-1], in_b[-1], in_t[-1], out_t[-1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def bm_tube_along_points(pts, radius, segs=12, cap_ends=True):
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
            ring.append(bm.verts.new(p + (binorm * math.cos(a) + norm * math.sin(a)) * radius))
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


def join_objects(objs, target_name, col, uv_scale=1.5):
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
# 1. VERTICAL SCI-FI SUPPLY CAPSULE (Giant_Supply_Container: r=0.98m, h=2.02m, front opening -Y = Unity -Z!)
# ===========================================================================
def build_supply_capsule(mats):
    col = make_collection("Station_SupplyCapsule")
    parts = []

    # Heavy Sculpted Docking Base Pedestal (z in [0.00, 0.145], r=0.99m) + Hollow Glowing Cyan Rim Ring!
    bm = bm_cylinder(1.01, 0.08, segments=36, axis="Z", center=(0, 0, 0.04))
    bfoot = create_mesh_obj("Cap_BaseFoot", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(bfoot, 0.015, 2, flat_axis="Z")
    parts.append(bfoot)

    bm = bm_cylinder(0.97, 0.075, segments=36, axis="Z", center=(0, 0, 0.112))
    bdeck = create_mesh_obj("Cap_BaseDeck", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(bdeck, 0.012, 2, flat_axis="Z")
    parts.append(bdeck)

    bm = bm_curved_wall_arc(r_in=0.955, r_out=1.012, z0=0.130, z1=0.156, ang_start_deg=0.0, ang_end_deg=360.0, segs=40)
    bring = create_mesh_obj("Cap_BaseCyanRing", bm, mats["cyan_glow"], col)
    set_smooth_with_bevel(bring, 0.0)
    parts.append(bring)

    # Top Pressurized Cap Dome (z in [1.875, 2.04], r=0.99m) + Copper Halo + Hollow Cyan Rim Ring!
    bm = bm_curved_wall_arc(r_in=0.955, r_out=1.012, z0=1.862, z1=1.888, ang_start_deg=0.0, ang_end_deg=360.0, segs=40)
    tring = create_mesh_obj("Cap_TopCyanRing", bm, mats["cyan_glow"], col)
    set_smooth_with_bevel(tring, 0.0)
    parts.append(tring)

    bm = bm_cylinder(0.99, 0.10, segments=36, axis="Z", center=(0, 0, 1.935), r2=0.90)
    tcap = create_mesh_obj("Cap_TopCrown", bm, mats["ceramic_white"], col)
    set_smooth_with_bevel(tcap, 0.016, 2, flat_axis="Z")
    parts.append(tcap)

    bm = bm_cylinder(0.76, 0.055, segments=32, axis="Z", center=(0, 0, 2.01), r2=0.68)
    tdome = create_mesh_obj("Cap_TopCapCenter", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(tdome, 0.012, 2, flat_axis="Z")
    parts.append(tdome)

    bm = bm_cylinder(0.82, 0.025, segments=32, axis="Z", center=(0, 0, 1.988))
    tcring = create_mesh_obj("Cap_TopCopperRing", bm, mats["copper"], col)
    set_smooth_with_bevel(tcring, 0.005, 1)
    parts.append(tcring)

    # Smooth Curved C-Shaped Back Pressure Shell (outer Fixiki ceramic white + dark gunmetal interior liner!)
    # Dark interior prevents white glare blowouts when shining VR flashlight inside and pops cargo contrast!
    bm = bm_curved_wall_arc(r_in=0.932, r_out=0.970, z0=0.145, z1=1.875, ang_start_deg=-23.0, ang_end_deg=203.0, segs=36)
    shell = create_mesh_obj("Cap_BackShellOuter", bm, mats["ceramic_white"], col)
    set_smooth_with_bevel(shell, 0.0, flat_axis="Z")
    parts.append(shell)

    bm = bm_curved_wall_arc(r_in=0.892, r_out=0.934, z0=0.148, z1=1.872, ang_start_deg=-22.5, ang_end_deg=202.5, segs=36)
    liner = create_mesh_obj("Cap_BackShellInner", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(liner, 0.0, flat_axis="Z")
    parts.append(liner)

    # Interior Dark-Slate Ceiling Liner so upper roof doesn't wash out under flashlight!
    bm = bm_cylinder(0.92, 0.025, segments=36, axis="Z", center=(0, 0, 1.872))
    ceil_lin = create_mesh_obj("Cap_InteriorCeiling", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(ceil_lin, 0.0, flat_axis="Z")
    parts.append(ceil_lin)

    # Horizontal Copper Pressure Ribs wrapping around outer curved back shell!
    for rz in (0.48, 1.01, 1.54):
        bm = bm_curved_wall_arc(r_in=0.955, r_out=0.995, z0=rz - 0.032, z1=rz + 0.032, ang_start_deg=-23.0, ang_end_deg=203.0, segs=32)
        rib = create_mesh_obj(f"Cap_OuterRib_{rz}", bm, mats["copper"], col)
        set_smooth_with_bevel(rib, 0.006, 1)
        parts.append(rib)

    # Vertical Dark-Slate Door Jamb Posts at x=+-0.88, y=-0.38 (framing the curved glass door!)
    for sx in (-0.88, 0.88):
        bm = bm_box(0.11, 0.12, 1.76, center=(sx, -0.38, 1.01))
        post = create_mesh_obj(f"Cap_Post_{sx}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(post, 0.015, 2)
        parts.append(post)
        for hz in (0.42, 1.60):
            bm = bm_cylinder(0.032, 0.14, segments=14, axis="Z", center=(sx * 1.04, -0.41, hz))
            hinge = create_mesh_obj(f"Cap_Hinge_{sx}_{hz}", bm, mats["brushed_steel"], col)
            set_smooth_with_bevel(hinge, 0.006, 1)
            parts.append(hinge)

    # Internal Brushed-Steel Upper Cargo Shelf (-0.08, 0.14, 1.27) + Orange Front Safety Lip!
    bm = bm_box(1.36, 0.90, 0.055, center=(-0.08, 0.14, 1.27))
    shelf = create_mesh_obj("Cap_UpperShelf", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(shelf, 0.01, 2)
    parts.append(shelf)

    bm = bm_box(1.36, 0.035, 0.072, center=(-0.08, -0.32, 1.275))
    slip = create_mesh_obj("Cap_ShelfLip", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(slip, 0.006, 1)
    parts.append(slip)

    # Twin Rubber-Padded Capacitor Cradles on lower deck (x=+-0.56, y=-0.04, z=0.19)
    for sx in (-0.56, 0.56):
        bm = bm_box(0.09, 0.88, 0.10, center=(sx, -0.04, 0.19))
        cr = create_mesh_obj(f"Cap_Cradle_{sx}", bm, mats["rubber_grip"], col)
        set_smooth_with_bevel(cr, 0.014, 2)
        parts.append(cr)

    # Flag Clip Holder at (0.72, -0.05, 0.85)
    bm = bm_box(0.14, 0.14, 0.08, center=(0.72, -0.05, 0.85))
    fclip = create_mesh_obj("Cap_FlagClip", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(fclip, 0.012, 2)
    parts.append(fclip)

    join_objects(parts, "SupplyCapsule_Body", col, uv_scale=1.2)
    export_collection_fbx(col, os.path.join(OUT_STAGE2_DIR, "Station_SupplyCapsule.fbx"))
    return col


# ===========================================================================
# 1B. CURVED SWINGING DOOR FOR Lid_Pivot (Part_SupplyCapsuleDoor.fbx!)
# Mounted on Giant_Supply_Container/Lid_Pivot at Unity(-0.88, 0, -0.40) -> Blender(-0.88, -0.40, 0)
# So capsule cylinder center in Lid_Pivot local space is (cx=+0.88, cy=+0.40), R=0.9666m!
# Separate child mesh Door_HandleGrip wired to VRHingedDoor.handleRenderer for hover highlight!
# ===========================================================================
def build_supply_capsule_door(mats):
    col = make_collection("Part_SupplyCapsuleDoor")
    frame_parts = []
    cx, cy = 0.88, 0.40
    a0, a1 = -153.5, -26.5

    # Silky-smooth curved clear acrylic glass door arc (ZERO flat facet seams!)
    bm = bm_curved_wall_arc(r_in=0.946, r_out=0.968, z0=0.195, z1=1.825, ang_start_deg=a0, ang_end_deg=a1, segs=28, cx=cx, cy=cy)
    glass = create_mesh_obj("Door_CurvedGlass", bm, mats["clear_acrylic"], col)
    set_smooth_with_bevel(glass, 0.0, flat_axis="Z")
    frame_parts.append(glass)

    # Curved brushed-steel top & bottom door frame rails matching exact cylinder arc (ZERO sticking-out bars!)
    for z0, z1, nm in ((0.156, 0.206, "Door_BotRail"), (1.814, 1.864, "Door_TopRail")):
        bm = bm_curved_wall_arc(r_in=0.930, r_out=0.982, z0=z0, z1=z1, ang_start_deg=a0 - 1.5, ang_end_deg=a1 + 1.5, segs=28, cx=cx, cy=cy)
        rail = create_mesh_obj(nm, bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(rail, 0.005, 1, flat_axis="Z")
        frame_parts.append(rail)

    # Left & Right vertical brushed-steel stiles along door edges
    for ang_deg, nm in ((a0 - 0.5, "Door_StileL"), (a1 + 0.5, "Door_StileR")):
        bm = bm_curved_wall_arc(r_in=0.934, r_out=0.980, z0=0.195, z1=1.825, ang_start_deg=ang_deg - 1.8, ang_end_deg=ang_deg + 1.8, segs=4, cx=cx, cy=cy)
        stile = create_mesh_obj(nm, bm, mats["slate_dark"], col)
        set_smooth_with_bevel(stile, 0.006, 1, flat_axis="Z")
        frame_parts.append(stile)

    # Twin copper hinge knuckles at pivot (0, 0)
    for hz in (0.42, 1.60):
        bm = bm_cylinder(0.042, 0.12, segments=18, axis="Z", center=(0.0, 0.0, hz))
        kn = create_mesh_obj(f"Door_HingeKnuckle_{hz}", bm, mats["copper"], col)
        set_smooth_with_bevel(kn, 0.008, 1, flat_axis="Z")
        frame_parts.append(kn)

    # Brushed-steel standoff posts connecting curved right edge (1.62, -0.22) to pull handle at (1.62, -0.44, 1.15)
    for dz in (-0.22, 0.22):
        pts = [(1.62, -0.21, 1.15 + dz), (1.62, -0.43, 1.15 + dz)]
        bm = bm_tube_along_points(pts, radius=0.022, segs=14, cap_ends=True)
        post = create_mesh_obj(f"Door_HandlePost_{dz}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(post, 0.0)
        frame_parts.append(post)
        bm = bm_cylinder(0.036, 0.025, segments=16, axis="Y", center=(1.62, -0.22, 1.15 + dz))
        fl = create_mesh_obj(f"Door_HandleFlange_{dz}", bm, mats["dark_oxide"], col)
        set_smooth_with_bevel(fl, 0.004, 1, flat_axis="Y")
        frame_parts.append(fl)

    join_objects(frame_parts, "CapsuleDoor_Frame", col, uv_scale=1.5)

    # Separate Ergonomic Signal-Orange U-Grip Handle (Door_HandleGrip -> bound to VRHingedDoor.handleRenderer!)
    grip_parts = []
    bm = bm_cylinder(0.032, 0.54, segments=20, axis="Z", center=(1.62, -0.44, 1.15))
    gr = create_mesh_obj("Grip_Bar", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(gr, 0.012, 2)
    grip_parts.append(gr)
    for dz in (-0.27, 0.27):
        bm = bm_sphere(0.033, 0.033, 0.033, segs=18, rings=12, center=(1.62, -0.44, 1.15 + dz))
        cap = create_mesh_obj(f"Grip_Cap_{dz}", bm, mats["orange_accent"], col)
        set_smooth_with_bevel(cap, 0.0)
        grip_parts.append(cap)
    join_objects(grip_parts, "Door_HandleGrip", col, uv_scale=3.0)

    export_collection_fbx(col, os.path.join(OUT_STAGE2_DIR, "Part_SupplyCapsuleDoor.fbx"))
    return col


# ===========================================================================
# 1C. 1:1 WORKSHOP MINI SUPPLY CAPSULE (Macro_Supply_Container: Ø 0.041m x H 0.072m!)
# Miniature matching sibling of Giant_Supply_Container — front window faces -X (Big Human)!
# ===========================================================================
def build_macro_supply_capsule(mats):
    col = make_collection("Part_MacroSupplyCapsule")
    parts = []

    # Base & Top End Caps (z in [-0.034..+0.034], radius ~0.020m)
    for cz, nm in ((-0.029, "MCap_Base"), (0.029, "MCap_Top")):
        bm = bm_cylinder(0.0205, 0.011, segments=24, axis="Z", center=(0, 0, cz))
        o = create_mesh_obj(nm, bm, mats["slate_dark"], col)
        set_smooth_with_bevel(o, 0.0022, 2, flat_axis="Z")
        parts.append(o)

    # Cyan Glow Docking Rim Rings at bottom & top
    for cz, nm in ((-0.022, "MCap_CyanB"), (0.022, "MCap_CyanT")):
        bm = bm_curved_wall_arc(r_in=0.0185, r_out=0.0212, z0=cz - 0.002, z1=cz + 0.002, ang_start_deg=0, ang_end_deg=360, segs=28)
        o = create_mesh_obj(nm, bm, mats["cyan_glow"], col)
        set_smooth_with_bevel(o, 0.0, flat_axis="Z")
        parts.append(o)

    # Back Ceramic-White Curved Shell (+X side: -115..+115 deg, leaving -X front clear!) + Dark Interior Liner
    bm = bm_curved_wall_arc(r_in=0.0168, r_out=0.0195, z0=-0.022, z1=0.022, ang_start_deg=-112, ang_end_deg=112, segs=24)
    sh = create_mesh_obj("MCap_OuterShell", bm, mats["ceramic_white"], col)
    set_smooth_with_bevel(sh, 0.0, flat_axis="Z")
    parts.append(sh)

    bm = bm_curved_wall_arc(r_in=0.0145, r_out=0.0170, z0=-0.021, z1=0.021, ang_start_deg=-111, ang_end_deg=111, segs=24)
    ln = create_mesh_obj("MCap_InnerLiner", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(ln, 0.0, flat_axis="Z")
    parts.append(ln)

    # Twin Copper Outer Pressure Ribs
    for rz in (-0.009, 0.009):
        bm = bm_curved_wall_arc(r_in=0.0190, r_out=0.0208, z0=rz - 0.0018, z1=rz + 0.0018, ang_start_deg=-112, ang_end_deg=112, segs=24)
        rb = create_mesh_obj(f"MCap_Rib_{rz}", bm, mats["copper"], col)
        set_smooth_with_bevel(rb, 0.0, flat_axis="Z")
        parts.append(rb)

    # Clear Front Acrylic Curved Window facing -X (112..248 deg)
    bm = bm_curved_wall_arc(r_in=0.0175, r_out=0.0192, z0=-0.021, z1=0.021, ang_start_deg=112, ang_end_deg=248, segs=18)
    gl = create_mesh_obj("MCap_FrontGlass", bm, mats["clear_acrylic"], col)
    set_smooth_with_bevel(gl, 0.0, flat_axis="Z")
    parts.append(gl)

    # Twin Miniature Orange Side Latches along front edge + Top Arch Carry Handle
    for lz in (-0.010, 0.010):
        bm = bm_box(0.0055, 0.006, 0.009, center=(-0.0165, -0.012, lz))
        lt = create_mesh_obj(f"MCap_Latch_{lz}", bm, mats["orange_accent"], col)
        set_smooth_with_bevel(lt, 0.0012, 1)
        parts.append(lt)

    h_pts = [(0, -0.009, 0.034), (0, -0.009, 0.041), (0, 0.009, 0.041), (0, 0.009, 0.034)]
    bm = bm_tube_along_points(h_pts, radius=0.0024, segs=10, cap_ends=True)
    hd = create_mesh_obj("MCap_TopHandle", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(hd, 0.0)
    parts.append(hd)

    # Mini Stacked Cargo visible inside clear window!
    bm = bm_cylinder(0.0075, 0.014, segments=16, axis="Z", center=(-0.002, 0.0, -0.011))
    mc = create_mesh_obj("MCap_MiniCap", bm, mats["cap_blue"], col)
    set_smooth_with_bevel(mc, 0.001, 1, flat_axis="Z")
    parts.append(mc)

    bm = bm_box(0.012, 0.014, 0.009, center=(-0.002, 0.0, 0.009))
    mp = create_mesh_obj("MCap_MiniPack", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(mp, 0.0015, 1)
    parts.append(mp)

    join_objects(parts, "MacroSupplyCapsule_Visual", col, uv_scale=25.0)
    export_collection_fbx(col, os.path.join(OUT_STAGE2_DIR, "Part_MacroSupplyCapsule.fbx"))
    return col


# ===========================================================================
# 1D. WORKSHOP ESD RECYCLE / TRASH TRAY (Workshop_Trash_Tray: 0.42 x 0.34 x 0.07m!)
# Leaves top floor surface at z=+0.020 so CreateFlatRecycleIcon at y=+0.022 sits crisply above!
# ===========================================================================
def build_workshop_trash_tray(mats):
    col = make_collection("Part_WorkshopTrashTray")
    parts = []

    # Chamfered Dark-Slate ESD Tray Base (z in [-0.020..+0.019])
    bm = bm_box(0.42, 0.34, 0.038, center=(0, 0, 0.0))
    base = create_mesh_obj("Tray_SteelBase", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(base, 0.008, 2, flat_axis="Z")
    parts.append(base)

    # Beveled Fixiki-Orange Safety Perimeter Walls (z in [0.010..0.072])
    wall_specs = [
        (0.425, 0.024, 0.062, (0,  0.160, 0.041)),
        (0.425, 0.024, 0.062, (0, -0.160, 0.041)),
        (0.024, 0.305, 0.062, (-0.200, 0, 0.041)),
        (0.024, 0.305, 0.062, ( 0.200, 0, 0.041)),
    ]
    for i, (sx, sy, sz, ctr) in enumerate(wall_specs):
        bm = bm_box(sx, sy, sz, center=ctr)
        w = create_mesh_obj(f"Tray_OrangeWall_{i}", bm, mats["orange_accent"], col)
        set_smooth_with_bevel(w, 0.006, 2)
        parts.append(w)

    # 4 Molded Dark-Rubber Corner Bumpers + Brushed-Steel Corner Bolts
    for sx in (-0.204, 0.204):
        for sy in (-0.164, 0.164):
            bm = bm_box(0.036, 0.036, 0.088, center=(sx, sy, 0.028))
            cb = create_mesh_obj(f"Tray_Bumper_{sx}_{sy}", bm, mats["rubber_grip"], col)
            set_smooth_with_bevel(cb, 0.008, 2)
            parts.append(cb)
            bm = bm_cylinder(0.006, 0.006, segments=12, axis="Z", center=(sx * 0.96, sy * 0.96, 0.073))
            bt = create_mesh_obj(f"Tray_Bolt_{sx}_{sy}", bm, mats["brushed_steel"], col)
            set_smooth_with_bevel(bt, 0.001, 1, flat_axis="Z")
            parts.append(bt)

    # Side Recessed Brushed-Steel Grab Handle Trim Bars
    for sx in (-0.214, 0.214):
        bm = bm_box(0.010, 0.14, 0.018, center=(sx, 0, 0.044))
        hd = create_mesh_obj(f"Tray_HandleTrim_{sx}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(hd, 0.003, 1)
        parts.append(hd)

    join_objects(parts, "WorkshopTrashTray_Visual", col, uv_scale=4.0)
    export_collection_fbx(col, os.path.join(OUT_STAGE2_DIR, "Part_WorkshopTrashTray.fbx"))
    return col


# ===========================================================================
# 2. PORTABLE PSU SUPPLY PACK CASE (VR_PSU_Supply_Pack: 0.46 x 0.32 x 0.22m!)
# ===========================================================================
def build_psu_supply_pack(mats):
    col = make_collection("Part_PSUSupplyPack")
    parts = []

    # Armored dark-slate hard-shell ZIP case body
    bm = bm_box(0.44, 0.30, 0.15, center=(0, 0, -0.015))
    base = create_mesh_obj("Pack_Shell", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(base, 0.016, 2)
    parts.append(base)

    # Orange industrial rubberized corner bumpers
    for sx in (-0.21, 0.21):
        for sy in (-0.14, 0.14):
            bm = bm_box(0.05, 0.05, 0.16, center=(sx, sy, -0.015))
            bmp = create_mesh_obj(f"Pack_Bumper_{sx}_{sy}", bm, mats["orange_accent"], col)
            set_smooth_with_bevel(bmp, 0.01, 2)
            parts.append(bmp)

    # Brushed steel rim collar + 2 front latch clasps + ergonomic top carry handle
    bm = bm_box(0.45, 0.31, 0.025, center=(0, 0, 0.065))
    rim = create_mesh_obj("Pack_Rim", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(rim, 0.005, 1)
    parts.append(rim)

    for lx in (-0.12, 0.12):
        bm = bm_box(0.045, 0.03, 0.065, center=(lx, -0.158, 0.04))
        lt = create_mesh_obj(f"Pack_Clasp_{lx}", bm, mats["copper"], col)
        set_smooth_with_bevel(lt, 0.005, 1)
        parts.append(lt)

    # Arch carry handle on top (z=0.125)
    h_pts = [(-0.11, 0, 0.075), (-0.11, 0, 0.128), (0.11, 0, 0.128), (0.11, 0, 0.075)]
    bm = bm_tube_along_points(h_pts, radius=0.014, segs=12, cap_ends=True)
    parts.append(create_mesh_obj("Pack_CarryHandle", bm, mats["rubber_grip"], col))

    # Visible miniature electronic parts nestled inside top bay under clear acrylic cover!
    bm = bm_cylinder(0.026, 0.06, segments=16, axis="Y", center=(-0.10, -0.04, 0.072))
    parts.append(create_mesh_obj("Pack_MiniRes", bm, mats["copper"], col))
    bm = bm_cylinder(0.032, 0.04, segments=16, axis="Z", center=(0.10, -0.03, 0.070))
    parts.append(create_mesh_obj("Pack_MiniCap", bm, mats["cap_blue"], col))
    bm = bm_cylinder(0.020, 0.085, segments=16, axis="Y", center=(0.0, 0.05, 0.072))
    parts.append(create_mesh_obj("Pack_MiniFuse", bm, mats["gold_24k"], col))

    bm = bm_box(0.39, 0.25, 0.022, center=(0, 0, 0.086))
    glass = create_mesh_obj("Pack_Window", bm, mats["clear_acrylic"], col)
    set_smooth_with_bevel(glass, 0.004, 1)
    parts.append(glass)

    join_objects(parts, "PSUSupplyPack_Visual", col, uv_scale=3.0)
    export_collection_fbx(col, os.path.join(OUT_STAGE2_DIR, "Part_PSUSupplyPack.fbx"))
    return col


# ===========================================================================
# 3. PIXAR SABOTEUR MICRO-BOT (Assets/Resources/Models/Character_SaboteurBot.fbx!)
# Exact runtime pivots matching VRSaboteurBot.cs:
#   - Saboteur_Body   at (0,0,0), carapace centered at Unity (0, 0.24, 0) -> Blender (0, 0, 0.24)
#                     two copper probe antennae at Unity (+-0.14, 0.47, -0.06) -> Blender (+-0.14, -0.06, 0.47)
#   - Saboteur_Visor  pivoted at Unity (0, 0.26, +0.265) -> separate Renderer for dynamic patrol/sabotage/stun color!
#   - Saboteur_Leg_0..3 pivoted at Unity (-0.26,0.12,+0.14), (-0.26,0.12,-0.14), (+0.26,0.12,+0.14), (+0.26,0.12,-0.14)
#   - Saboteur_Claw_L/R pivoted at Unity (-0.17,0.19,+0.34), (+0.17,0.19,+0.34)
# ===========================================================================
def build_saboteur_bot(mats):
    col = make_collection("Character_SaboteurBot")

    # 1. Main Armored Cyber-Beetle Body + Twin Copper Probe Antennae
    b_parts = []
    bm = bm_sphere(0.24, 0.27, 0.145, segs=32, rings=20, center=(0, 0.0, 0.245))
    # Slightly flatten belly & taper nose for mischievous Pixar spider-drone silhouette!
    for v in bm.verts:
        if v.co.z < 0.20:
            v.co.z = 0.20 - (0.20 - v.co.z) * 0.48
        if v.co.y > 0.12:
            v.co.x *= 0.88
    shell = create_mesh_obj("Sab_Carapace", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(shell, 0.0)
    b_parts.append(shell)

    # Bold Signal-Orange Armored Dorsal Fin Stripe & Shoulder Guards
    bm = bm_box(0.14, 0.34, 0.055, center=(0, -0.02, 0.375))
    ridge = create_mesh_obj("Sab_DorsalStripe", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(ridge, 0.018, 2)
    b_parts.append(ridge)

    bm = bm_box(0.46, 0.18, 0.055, center=(0, -0.02, 0.24))
    waist = create_mesh_obj("Sab_WaistArmor", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(waist, 0.014, 2)
    b_parts.append(waist)

    # Twin Rear Brass Exhaust Thruster Nozzles (y=-0.25)
    for sx in (-0.09, 0.09):
        bm = bm_cylinder(0.042, 0.08, segments=16, axis="Y", center=(sx, -0.25, 0.24), r2=0.032)
        exh = create_mesh_obj(f"Sab_Exhaust_{sx}", bm, mats["brass"], col)
        set_smooth_with_bevel(exh, 0.006, 1)
        b_parts.append(exh)

    # Twin Copper Finger-Multimeter Probe Antennae at x=+-0.14, y=-0.06, z=0.36..0.58!
    for sx in (-0.14, 0.14):
        bm = bm_cylinder(0.028, 0.035, segments=16, axis="Z", center=(sx, -0.06, 0.365))
        bse = create_mesh_obj(f"Sab_AntBase_{sx}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(bse, 0.005, 1)
        b_parts.append(bse)

        bm = bm_cylinder(0.014, 0.18, segments=14, axis="Z", center=(sx, -0.06, 0.465))
        stalk = create_mesh_obj(f"Sab_AntStalk_{sx}", bm, mats["copper"], col)
        set_smooth_with_bevel(stalk, 0.003, 1)
        b_parts.append(stalk)

        # Conductive glowing copper coil rings + spherical probe orb tip at z=0.56!
        for cz in (0.43, 0.48, 0.52):
            bm = bm_cylinder(0.022, 0.012, segments=20, axis="Z", center=(sx, -0.06, cz))
            ring_o = create_mesh_obj(f"Sab_AntRing_{sx}_{cz}", bm, mats["gold_24k"], col)
            set_smooth_with_bevel(ring_o, 0.002, 1, flat_axis="Z")
            b_parts.append(ring_o)
        bm = bm_sphere(0.026, 0.026, 0.026, segs=24, rings=16, center=(sx, -0.06, 0.565))
        tip_o = create_mesh_obj(f"Sab_AntTip_{sx}", bm, mats["copper"], col)
        set_smooth_with_bevel(tip_o, 0.0)
        b_parts.append(tip_o)

    # Recessed Visor Bezel Housing framing front (+Y = Unity +Z)
    bm = bm_box(0.35, 0.06, 0.125, center=(0, 0.235, 0.258))
    vframe = create_mesh_obj("Sab_VisorFrame", bm, mats["rubber_grip"], col)
    set_smooth_with_bevel(vframe, 0.016, 2)
    b_parts.append(vframe)

    join_objects(b_parts, "Saboteur_Body", col, uv_scale=3.0)

    # 2. Separate Glowing Visor Mesh (pivoted cleanly at Unity (0, 0.26, +0.265) -> Blender (0, 0.265, 0.26))
    bm = bm_box(0.31, 0.036, 0.088, center=(0, 0, 0))
    v_obj = create_mesh_obj("Sab_VisorRaw", bm, mats["red_accent"], col)
    set_smooth_with_bevel(v_obj, 0.012, 2)
    visor = join_objects([v_obj], "Saboteur_Visor", col, uv_scale=3.0)
    visor.location = (0.0, 0.262, 0.258)

    # 3. 4 Articulated Mechanical Spider Legs pivoted at exact hip positions!
    leg_locs = [
        (-0.23,  0.14, 0.16),
        (-0.23, -0.14, 0.16),
        ( 0.23,  0.14, 0.16),
        ( 0.23, -0.14, 0.16),
    ]
    for i, (lx, ly, lz) in enumerate(leg_locs):
        side = -1.0 if lx < 0 else 1.0
        lp = []
        # Silky smooth chrome hip ball joint
        bm = bm_sphere(0.038, 0.038, 0.038, segs=22, rings=14, center=(0, 0, 0))
        hip_o = create_mesh_obj(f"LegHip_{i}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(hip_o, 0.0)
        lp.append(hip_o)
        # Curved articulated spider leg segment reaching ground (z=-0.16)
        pts = [(0, 0, 0), (side * 0.075, 0, 0.025), (side * 0.105, 0, -0.055), (side * 0.085, 0, -0.155)]
        bm = bm_tube_along_points(pts, radius=0.022, segs=16, cap_ends=True)
        seg_o = create_mesh_obj(f"LegSeg_{i}", bm, mats["dark_oxide"], col)
        set_smooth_with_bevel(seg_o, 0.0)
        lp.append(seg_o)
        # Smooth rubber claw foot pad
        bm = bm_sphere(0.028, 0.028, 0.020, segs=20, rings=12, center=(side * 0.085, 0, -0.155))
        ft_o = create_mesh_obj(f"LegFoot_{i}", bm, mats["orange_accent"], col)
        set_smooth_with_bevel(ft_o, 0.0)
        lp.append(ft_o)
        leg_obj = join_objects(lp, f"Saboteur_Leg_{i}", col, uv_scale=4.0)
        leg_obj.location = (lx, ly, lz)

    # 4. Twin Curved Copper Manipulator Claws pivoted at (+-0.17, 0.26, 0.19)
    for cname, sx in (("Saboteur_Claw_L", -0.17), ("Saboteur_Claw_R", 0.17)):
        side = -1.0 if sx < 0 else 1.0
        cp = []
        bm = bm_sphere(0.034, 0.034, 0.034, segs=22, rings=14, center=(0, 0, 0))
        jt_o = create_mesh_obj(f"{cname}_Joint", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(jt_o, 0.0)
        cp.append(jt_o)
        # Pincer arm + twin curved copper jaws
        arm_pts = [(0, 0, 0), (side * 0.03, 0.08, 0.0), (side * 0.01, 0.15, 0.0)]
        bm = bm_tube_along_points(arm_pts, radius=0.018, segs=14, cap_ends=True)
        arm_o = create_mesh_obj(f"{cname}_Arm", bm, mats["copper"], col)
        set_smooth_with_bevel(arm_o, 0.0)
        cp.append(arm_o)
        jaw_pts = [(side * 0.01, 0.14, 0.0), (side * 0.05, 0.19, 0.0), (-side * 0.01, 0.23, 0.0)]
        bm = bm_tube_along_points(jaw_pts, radius=0.013, segs=14, cap_ends=True)
        jaw_o = create_mesh_obj(f"{cname}_JawOut", bm, mats["gold_24k"], col)
        set_smooth_with_bevel(jaw_o, 0.0)
        cp.append(jaw_o)
        claw_obj = join_objects(cp, cname, col, uv_scale=4.0)
        claw_obj.location = (sx, 0.26, 0.19)

    export_collection_fbx(col, os.path.join(OUT_RES_DIR, "Character_SaboteurBot.fbx"))
    return col


# ===========================================================================
# 4. COMPLETE 5-SLOT ARMORED EXPANSION SLOTS AREA (PCIe x16 at y=-4, -34, -50, -66 + x4 at -18 + 6 caps!)
# ===========================================================================
def build_expansion_slots_complete(mats):
    col = make_collection("Landmark_ExpansionSlotsArea")
    parts = []

    # 4 Full-Length Armored PCIe x16 Slots (y = -4, -34, -50, -66)
    for idx, py in enumerate((-4.0, -34.0, -50.0, -66.0)):
        bm = bm_box(74.8, 6.2, 6.6, center=(0, py, 3.3))
        p16 = create_mesh_obj(f"PCIe16_Core_{idx}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(p16, 0.3, 2)
        parts.append(p16)

        for sy in (py - 3.15, py + 3.15):
            bm = bm_box(74.2, 0.65, 5.8, center=(0, sy, 3.5))
            sh = create_mesh_obj(f"PCIe16_Steel_{idx}_{sy}", bm, mats["brushed_steel"], col)
            set_smooth_with_bevel(sh, 0.14, 1)
            parts.append(sh)

        bm = bm_box(69.0, 1.4, 0.55, center=(0, py, 6.72))
        parts.append(create_mesh_obj(f"PCIe16_Gold_{idx}", bm, mats["gold_24k"], col))

        # Signal-Orange PCIe Retention Latch on right end (+X)
        bm = bm_box(3.2, 7.6, 8.6, center=(37.5, py, 4.8))
        lt = create_mesh_obj(f"PCIe16_Latch_{idx}", bm, mats["orange_accent"], col)
        set_smooth_with_bevel(lt, 0.3, 2)
        parts.append(lt)

    # Secondary PCIe x4 Slot at y=-18
    bm = bm_box(27.8, 5.8, 6.4, center=(-20.0, -18.0, 3.2))
    p4 = create_mesh_obj("PCIe4_Core", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(p4, 0.28, 2)
    parts.append(p4)
    for sy in (-20.85, -15.15):
        bm = bm_box(27.0, 0.55, 5.4, center=(-20.0, sy, 3.4))
        parts.append(create_mesh_obj(f"PCIe4_Steel_{sy}", bm, mats["brushed_steel"], col))
    bm = bm_box(23.5, 1.3, 0.5, center=(-20.0, -18.0, 6.52))
    parts.append(create_mesh_obj("PCIe4_Gold", bm, mats["gold_24k"], col))

    # 6 Gold-Banded Board Capacitors matching all cylindrical pods in Combined_Expansion_Slots_Area.asset!
    for idx, (cx, cy) in enumerate(((-39.0, -4.0), (-39.0, -22.0), (-39.0, -40.0), (-39.0, -58.0), (36.2, -18.0), (41.0, -50.0))):
        bm = bm_cylinder(1.95, 5.0, segments=20, axis="Z", center=(cx, cy, 2.5))
        can = create_mesh_obj(f"ExpCap_Can_{idx}", bm, mats["cap_blue"], col)
        set_smooth_with_bevel(can, 0.22, 2)
        parts.append(can)
        bm = bm_cylinder(1.88, 0.45, segments=20, axis="Z", center=(cx, cy, 5.15))
        parts.append(create_mesh_obj(f"ExpCap_Top_{idx}", bm, mats["brushed_steel"], col))
        bm = bm_cylinder(2.04, 0.42, segments=20, axis="Z", center=(cx, cy, 4.45))
        parts.append(create_mesh_obj(f"ExpCap_Gold_{idx}", bm, mats["gold_24k"], col))

    join_objects(parts, "ExpansionSlotsArea_Visual", col, uv_scale=0.06)
    export_collection_fbx(col, os.path.join(OUT_STAGE2_DIR, "Landmark_ExpansionSlotsArea.fbx"))
    return col


clear_scene()
mats = build_palette()
c_cap  = build_supply_capsule(mats)
c_door = build_supply_capsule_door(mats)
c_mcap = build_macro_supply_capsule(mats)
c_tray = build_workshop_trash_tray(mats)
c_pck  = build_psu_supply_pack(mats)
c_sab  = build_saboteur_bot(mats)
c_exp  = build_expansion_slots_complete(mats)

sc = make_collection("Studio")
for c_hide in (c_exp, c_mcap, c_tray):
    for o in c_hide.objects:
        o.hide_render = True
        o.hide_viewport = True

# Parent door to capsule at its exact Lid_Pivot offset (-0.88, -0.40, 0) for preview!
cap_root = bpy.data.objects.new("CapPreviewRoot", None)
bpy.context.scene.collection.objects.link(cap_root)
cap_root.location = (-1.15, 0.15, 0.0)
cap_root.rotation_euler = (0, 0, math.radians(-20))
for o in c_cap.objects:
    o.parent = cap_root
door_pivot = bpy.data.objects.new("DoorPreviewPivot", None)
bpy.context.scene.collection.objects.link(door_pivot)
door_pivot.parent = cap_root
door_pivot.location = (-0.88, -0.40, 0.0)
for o in c_door.objects:
    o.parent = door_pivot

for col_i, loc, rot, scale in [
    (c_pck, ( 0.65, -0.35, 0.09), (0, 0, math.radians(-18)), 1.4),
    (c_sab, ( 1.45, -0.25, 0.0), (0, 0, math.radians(155)), 1.55),
]:
    p = bpy.data.objects.new(col_i.name + "_Prev", None)
    bpy.context.scene.collection.objects.link(p)
    p.location = loc
    p.rotation_euler = rot
    p.scale = (scale, scale, scale)
    for o in col_i.objects:
        o.parent = p

bm = bm_box(10.0, 8.0, 0.04, center=(0, 0, -0.02))
fl = create_mesh_obj("Studio_Floor7", bm, get_mat("M_Floor7", "#18202B", 0.05, 0.50), sc)
join_objects([fl], "Studio_Floor7", sc, uv_scale=0.5)

world = bpy.context.scene.world or bpy.data.worlds.new("W7")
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

add_light("Key",  (-3.2, -5.2, 4.5), (0.1, 0.0, 0.9), 520.0, 3.0, "#FFF2DF")
add_light("Fill", ( 4.2, -4.5, 2.5), (0.1, 0.0, 0.9), 260.0, 3.5, "#B8DAFF")
add_light("Rim",  ( 0.0,  4.2, 3.8), (0.1, 0.0, 0.9), 380.0, 3.2, "#DDF2FF")

cd = bpy.data.cameras.new("S7Cam")
cd.lens = 40.0
cam = bpy.data.objects.new("S7Cam", cd)
cam.location = (0.2, -5.5, 1.85)
cam.rotation_euler = (Vector((0.1, 0.0, 0.85)) - cam.location).to_track_quat("-Z", "Y").to_euler()
link_to_col(cam, sc)
bpy.context.scene.camera = cam

out_png = os.path.join(PREVIEW_DIR, "stage7_main_update.png")
scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x = 1440
scene.render.resolution_y = 780
scene.view_settings.view_transform = "AgX"
scene.render.image_settings.file_format = "PNG"
scene.render.filepath = out_png
bpy.ops.render.render(write_still=True)
result = {
    "exported": [
        "Station_SupplyCapsule.fbx",
        "Part_SupplyCapsuleDoor.fbx",
        "Part_MacroSupplyCapsule.fbx",
        "Part_WorkshopTrashTray.fbx",
        "Part_PSUSupplyPack.fbx",
        "Character_SaboteurBot.fbx",
        "Landmark_ExpansionSlotsArea.fbx",
    ],
    "preview": out_png,
}
